using Godot;
using System;

/// <summary>
/// Motocicleta Urbana importada desde D:\accionCity\public\models\motorcycle.glb
/// adaptada al caos y destrucción de Sector 5 / La Coromoto:
/// - Conducción ágil estilo accionCity: inclinación dinámica en curvas, giro de manubrio,
///   rotación real de ruedas F_Tire / B_Tire y caballito en turbo.
/// - Faro delantero blanco (SpotLight3D + óptica brillante) y luz roja trasera (OmniLight3D + stop de freno)
///   que se encienden y apagan automáticamente con la oscuridad / lluvia de Maracay.
/// - Subida automática de brocales y escalones de asfalto (cero atoros).
/// - Disparo en marcha (Clic Izq: subfusil, Clic Der: granada en movimiento) y atropello de NPCs.
/// </summary>
public partial class MotoUrbana : CharacterBody3D
{
	public enum ModoTransmision
	{
		Auto6Vel = 0,
		Manual6Vel = 1,
		TresModos = 2
	}

	public enum RangoConduccion
	{
		Ciudad = 0,    // 0–55 km/h
		Carretera = 1, // 0–115 km/h
		Sport = 2      // 0–188 km/h
	}

	// Velocidades tope por marcha (m/s) calibradas para conducción urbana ágil y controlable en calles de Maracay (~59 km/h normal, ~85 km/h turbo)
	private static readonly float[] VelMaxPorMarcha = { 0.0f, 5.5f, 9.5f, 13.5f, 17.5f, 21.0f, 24.5f };
	private static readonly float[] TorquePorMarcha = { 0.0f, 1.15f, 1.08f, 1.02f, 0.96f, 0.90f, 0.85f };

	public ModoTransmision TransmisionActual { get; private set; } = ModoTransmision.Auto6Vel;
	public RangoConduccion RangoActual { get; private set; } = RangoConduccion.Ciudad;
	public int MarchaActual { get; private set; } = 1; // 0 = N, 1..6 = 1ª..6ª, -1 = R
	public float RpmActual { get; private set; } = 1400.0f; // 1400..12000 RPM
	public string EtiquetaMarcha => MarchaActual == -1 ? "R" : "AUTO";
	public string EtiquetaTransmision => "AUTO";

	public enum TipoDanoMoto
	{
		BalaLigera,
		BalaCalibreMedio,
		BalaPesada,
		Motosierra,
		Lanzallamas,
		Explosion,
		Choque,
		Bache,
		Arrastre
	}

	public const float SaludMaxima = 160.0f;

	public bool Ocupada { get; private set; } = false;
	public bool Aplastada { get; private set; } = false;
	public bool Desintegrada { get; private set; } = false;
	public bool EnSaltoRampa { get; private set; } = false;
	public bool EnAireSalto => !IsOnFloor() && (EnSaltoRampa || Velocity.Y > 1.2f || Velocity.Y < -2.2f);
	public float GravedadActual => _gravedad;
	public float Salud { get; private set; } = SaludMaxima;
	public float SaludPorcentaje => Mathf.Clamp(Salud / SaludMaxima, 0.0f, 1.0f);
	public bool Destruida => Aplastada || Salud <= 0.0f;
	public bool EnFuego { get; private set; } = false;
	public bool TumbadaEnSuelo { get; private set; } = false;
	public float TemperaturaChasis { get; private set; } = 28.0f;
	public bool EstaSobrecalentada => TemperaturaChasis >= 85.0f;
	public bool DemasiadoCalienteParaSubir => TemperaturaChasis >= 155.0f;
	public float SegundosParaEnfriar => TemperaturaChasis <= 85.0f ? 0.0f : Mathf.Ceil((TemperaturaChasis - 85.0f) / 14.0f);
	public bool PuedeSubir => !Destruida && !Ocupada;
	public long DuenoPeerId { get; set; } = 0;
	public string NombreDueno { get; set; } = "";
	public int MotoNetId { get; set; } = 0;
	public float VelocidadActual => new Vector2(Velocity.X, Velocity.Z).Length();
	public float Combustible { get; private set; } = 100.0f;
	public bool LucesEncendidas { get; private set; } = false;
	public bool TurboActivo { get; private set; } = false;
	public AmbientacionMaracay.InfoSuperficie SuperficieActual { get; private set; } = new(AmbientacionMaracay.TipoSuperficiePeligro.Ninguna, 1.0f, 0.0f, 1.0f, "");
	public bool EnColeo => Mathf.Abs(_velDerrapeLateral) > 2.2f || Mathf.Abs(_coleoYaw) > 0.08f;
	public float PendienteActualGrados => Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(_pendienteMoto, -1.0f, 1.0f)));
	public Camera3D CamaraMoto => _camara;

	public event Action<MotoUrbana> MotoDestruida;
	public event Action<Vector3, TipoDanoMoto, float> MotoImpactada;

	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Jugador _piloto;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private CollisionShape3D _colisionMoto;
	private float _hpChatarra = 110.0f;
	private Node3D _cuerpoVisual;
	private Node3D _pivoteCaballito;
	private Node3D _pivoteInclinacion;
	private Node3D _anclaCamara1P;
	private Node3D _gripManubrioIzq;
	private Node3D _gripManubrioDer;
	private Node3D _footpegIzq;
	private Node3D _footpegDer;
	private AvatarRigController _rigPiloto;
	private Node3D _nodoManubrio;
	private Node3D _ruedaDelantera;
	private Node3D _ruedaTrasera;
	private Camera3D _camara;
	private float _zoomOffsetFov = 0.0f;
	public bool VistaPrimeraPersona { get; private set; } = true;

	// Luces automáticas (faro blanco delantero + luz roja trasera / freno)
	private SpotLight3D _faroDelantero;
	private MeshInstance3D _lenteFaro;
	private StandardMaterial3D _matFaroOn;
	private StandardMaterial3D _matFaroOff;

	private OmniLight3D _luzTrasera;
	private MeshInstance3D _lenteTrasera;
	private MeshInstance3D _haloRojoSuelo;
	private ShaderMaterial _matHaloRojo;
	private StandardMaterial3D _matRojaOn;
	private StandardMaterial3D _matRojaFreno;
	private StandardMaterial3D _matRojaOff;
	private bool _esMovil = false;
	private int _estadoFaroAplicado = -1;
	private int _estadoRojoAplicado = -1;

	// Tablero digital 3D en el cuadrito gris del carenado (Velocímetro + Combustible)
	private Label3D _lblTableroVel;
	private Label3D _lblTableroComb;
	private MeshInstance3D _barraCombustible3D;
	private StandardMaterial3D _matBarraComb;
	private float _acumTablero = 0.0f;

	private float _camYaw = 0.0f;
	private float _camPitch = -0.14f;
	private float _yawRelCam = 0.0f;
	private float _sinInputCamTimer = 0.0f;
	private float _velocidadLineal = 0.0f;
	private float _inclinacionActual = 0.0f;
	private float _pitchCaballito = 0.0f;
	private float _tiempoCaballitoArranque = 0.0f;
	private bool _listoParaCaballitoArranque = true;
	private float _cooldownDisparo = 0.0f;
	private float _cooldownGranada = 0.0f;
	private float _cooldownChoqueArbol = 0.0f;
	private float _cooldownImpactoChoque = 0.0f;
	private float _cooldownBache = 0.0f;
	private float _acumPolvo = 0.0f;
	private float _acumHumoDano = 0.0f;
	private float _acumChispasArrastre = 0.0f;
	private Vector3 _velCaidaHoriz = Vector3.Zero;
	private float _rollCaida = 0.0f;
	private float _rollObjetivoCaida = 0.0f;
	private float _wobbleRoll = 0.0f;
	private float _suspPitch = 0.0f;
	private float _prevVelY = 0.0f;
	private float _syncNetTimer = 0.0f;
	private float _tiempoEnIncendio = 0.0f;
	private float _acumVaporCalor = 0.0f;
	private float _cooldownAtropelloJugador = 0.0f;
	private float _velDerrapeLateral = 0.0f;
	private float _coleoYaw = 0.0f;
	private float _pendienteMoto = 0.0f;
	private float _cooldownAlertaColeo = 0.0f;
	private float _faseOscColeo = 0.0f;
	private float _acumSpraySuperficie = 0.0f;
	private float _acumSplashCanal = 0.0f;
	private float _cooldownAudioSplashCanal = 0.0f;
	private float _cooldownCambioAuto = 0.0f;
	private float _cooldownAlertaAhogo = 0.0f;
	private int _tickLucesMoto = 0;
	private int _tickCheckSueloEstacionada = 0;
	private bool _gravedadDespiertaForzada = false;

	/// <summary>
	/// Despierta la física gravitacional de la moto estacionada (ej. cuando se abre un cráter/grieta o se derrumba el suelo debajo).
	/// </summary>
	public void DespertarGravedad(Vector3 impulsoInicial = default)
	{
		if (Desintegrada) return;
		_gravedadDespiertaForzada = true;
		Vector3 v = Velocity;
		v.X += impulsoInicial.X;
		v.Y = Mathf.Min(v.Y, -0.8f) + impulsoInicial.Y;
		v.Z += impulsoInicial.Z;
		Velocity = v;
		if (impulsoInicial.X * impulsoInicial.X + impulsoInicial.Z * impulsoInicial.Z > 0.04f)
		{
			_velCaidaHoriz += new Vector3(impulsoInicial.X, 0.0f, impulsoInicial.Z);
		}
	}

	public void EstablecerModoTransmision(ModoTransmision modo)
	{
		// Moto siempre en transmisión automática continua (sin cambios manuales)
		TransmisionActual = ModoTransmision.Auto6Vel;
	}

	public void SubirMarchaOModo() { }

	public void BajarMarchaOModo() { }

	public void Inicializar(Mundo mundo, GestorDestruccion gestor, GestorCombate combate, Vector3 pos, float yawRad)
	{
		_mundo = mundo;
		_gestor = gestor;
		_combate = combate;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		Name = "MotoUrbana";
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		FloorSnapLength = 0.65f;
		FloorMaxAngle = Mathf.DegToRad(50.0f);
		MaxSlides = 6;

		ConstruirColision();
		ConstruirModeloYLuces();
		ConstruirCamara();
		_camYaw = yawRad;
	}

	private void ConstruirColision()
	{
		// Casco delgado biselado ajustado a escala real de motocicleta urbana (0.84x -> 2.12m largo, 0.63m rueda)
		var hullPts = new Vector3[]
		{
			// Contacto real de llantas en Y = 0.00 (cero cauchos hundidos en aceras/asfalto) + rampa frontal/trasera en Y = 0.09 para brocales
			new Vector3(-0.08f, 0.00f, -0.62f),
			new Vector3( 0.08f, 0.00f, -0.62f),
			new Vector3(-0.08f, 0.00f,  0.58f),
			new Vector3( 0.08f, 0.00f,  0.58f),
			new Vector3(-0.10f, 0.09f, -0.82f),
			new Vector3( 0.10f, 0.09f, -0.82f),
			new Vector3(-0.10f, 0.09f,  0.76f),
			new Vector3( 0.10f, 0.09f,  0.76f),
			// Cintura media (y = 0.34) con nariz y cola afiladas
			new Vector3( 0.00f, 0.35f, -0.94f),
			new Vector3(-0.20f, 0.34f, -0.55f),
			new Vector3( 0.20f, 0.34f, -0.55f),
			new Vector3(-0.20f, 0.34f,  0.55f),
			new Vector3( 0.20f, 0.34f,  0.55f),
			new Vector3( 0.00f, 0.35f,  0.90f),
			// Parte superior (y = 1.06)
			new Vector3( 0.00f, 1.00f, -0.84f),
			new Vector3(-0.18f, 1.06f, -0.47f),
			new Vector3( 0.18f, 1.06f, -0.47f),
			new Vector3(-0.18f, 1.06f,  0.47f),
			new Vector3( 0.18f, 1.06f,  0.47f),
			new Vector3( 0.00f, 0.96f,  0.82f),
		};
		_colisionMoto = new CollisionShape3D
		{
			Name = "ColisionMoto",
			Shape = new ConvexPolygonShape3D { Points = hullPts }
		};
		AddChild(_colisionMoto);
	}

	private void SincronizarColisionCaida(float rollRad)
	{
		if (_colisionMoto == null || !IsInstanceValid(_colisionMoto)) return;
		_colisionMoto.Rotation = new Vector3(0.0f, 0.0f, rollRad);
		// Al rotar el convex hull ±78°, el vértice más bajo baja ~0.125m; elevar 0.13m lo deja al ras exacto del asfalto
		_colisionMoto.Position = new Vector3(0.0f, Mathf.Abs(Mathf.Sin(rollRad)) * 0.13f, 0.0f);
	}

	private void ConstruirModeloYLuces()
	{
		_cuerpoVisual = new Node3D { Name = "CuerpoVisual" };
		AddChild(_cuerpoVisual);

		// Pivote de caballito en el contacto exacto de la llanta trasera (Z = +0.59m a escala real 0.84x)
		_pivoteCaballito = new Node3D
		{
			Name = "PivoteCaballitoTrasero",
			Position = new Vector3(0.0f, 0.0f, 0.59f)
		};
		_cuerpoVisual.AddChild(_pivoteCaballito);

		_pivoteInclinacion = new Node3D
		{
			Name = "PivoteInclinacion",
			Position = new Vector3(0.0f, 0.0f, -0.59f)
		};
		_pivoteCaballito.AddChild(_pivoteInclinacion);

		// Punto exacto de los ojos del piloto sobre moto a escala real 0.84x:
		// despejado por delante del cuello/chaleco/capucha de los 7 avatares y enmarcando manubrio + antebrazos + vía
		_anclaCamara1P = new Node3D
		{
			Name = "AnclaCamaraPiloto1P",
			Position = new Vector3(0.0f, 1.26f, -0.43f)
		};
		_pivoteInclinacion.AddChild(_anclaCamara1P);

		// Marcadores exactos de los puños del manubrio y estribos (medidos sobre motorcycle.glb a escala real 0.84x)
		_gripManubrioIzq = new Node3D
		{
			Name = "GripManubrioIzq",
			Position = new Vector3(-0.252f, 0.942f, -0.688f)
		};
		_pivoteInclinacion.AddChild(_gripManubrioIzq);

		_gripManubrioDer = new Node3D
		{
			Name = "GripManubrioDer",
			Position = new Vector3(0.252f, 0.942f, -0.688f)
		};
		_pivoteInclinacion.AddChild(_gripManubrioDer);

		// Estribos delanteros reales del piloto (bloque plateado en Z=-0.24, Y=0.25 -> tobillo en Z=-0.16, Y=0.31 apoya la suela encima)
		_footpegIzq = new Node3D
		{
			Name = "FootpegIzq",
			Position = new Vector3(-0.235f, 0.31f, -0.15f)
		};
		_pivoteInclinacion.AddChild(_footpegIzq);

		_footpegDer = new Node3D
		{
			Name = "FootpegDer",
			Position = new Vector3(0.235f, 0.31f, -0.15f)
		};
		_pivoteInclinacion.AddChild(_footpegDer);

		_rigPiloto = new AvatarRigController
		{
			Name = "RigPilotoMoto",
			Position = new Vector3(0.0f, -0.14f, 0.0f),
			Scale = Vector3.One * 1.04f,
			Visible = false
		};
		_pivoteInclinacion.AddChild(_rigPiloto);

		var packed = ResourceLoader.Load<PackedScene>("res://assets/models/motorcycle.glb");
		if (packed != null)
		{
			Node3D modelo = packed.Instantiate<Node3D>();
			modelo.Name = "ModeloMoto";
			// En motorcycle.glb el frente apunta a +Z -> 180° en Y alinea frente con -Z de Godot
			// Escala 0.84x da proporciones reales de moto deportiva (largo 2.12m, rueda 0.63m, sillín 0.76m)
			modelo.RotationDegrees = new Vector3(0.0f, 180.0f, 0.0f);
			modelo.Scale = Vector3.One * 0.84f;
			modelo.Position = new Vector3(0.0f, 0.012f, 0.0f);
			_pivoteInclinacion.AddChild(modelo);

			_nodoManubrio = BuscarNodo(modelo, "manubrio");
			_ruedaDelantera = BuscarNodo(modelo, "F_Tire");
			_ruedaTrasera = BuscarNodo(modelo, "B_Tire");
			// Fusionar sub-mallas estáticas de motorcycle.glb (16 draw calls -> ~4) manteniendo ruedas giratorias y manubrio
			var exclMoto = new System.Collections.Generic.HashSet<Node>();
			if (_nodoManubrio != null) exclMoto.Add(_nodoManubrio);
			if (_ruedaDelantera != null) exclMoto.Add(_ruedaDelantera);
			if (_ruedaTrasera != null) exclMoto.Add(_ruedaTrasera);
			float visMoto = _esMovil ? 165.0f : 0.0f;
			ConsolidarSubarbolMoto(modelo, exclMoto, "ChasisMoto_Batch", visMoto);
			if (_nodoManubrio != null) ConsolidarSubarbolMoto(_nodoManubrio, null, "Manubrio_Batch", visMoto);
			if (_ruedaDelantera != null) ConsolidarSubarbolMoto(_ruedaDelantera, null, "RuedaDel_Batch", visMoto);
			if (_ruedaTrasera != null) ConsolidarSubarbolMoto(_ruedaTrasera, null, "RuedaTras_Batch", visMoto);
			DesactivarSombrasRecursivo(modelo);
		}
		else
		{
			TelemetriaLive.Error("MOTO", "No se pudo cargar res://assets/models/motorcycle.glb — creando fallback.");
			var box = new BoxMesh { Size = new Vector3(0.55f, 0.78f, 2.2f) };
			_pivoteInclinacion.AddChild(new MeshInstance3D
			{
				Mesh = box,
				Position = new Vector3(0, 0.65f, 0),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.38f, 0.88f), Roughness = 0.4f }
			});
		}

		// Materiales de luces delantera y trasera
		_matFaroOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.98f, 0.88f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.96f, 0.82f),
			EmissionEnergyMultiplier = 4.2f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matFaroOff = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.78f, 0.82f), Roughness = 0.25f };

		_matRojaOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.10f, 0.08f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.08f, 0.05f),
			EmissionEnergyMultiplier = 3.2f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matRojaFreno = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.16f, 0.10f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.06f, 0.04f),
			EmissionEnergyMultiplier = 6.2f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matRojaOff = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.06f, 0.05f), Roughness = 0.35f };

		// 1. Faro delantero blanco proyectado (delante del carenado a escala 0.84x: Y=0.88, Z=-0.86)
		_lenteFaro = new MeshInstance3D
		{
			Name = "LenteFaroDelantero",
			Mesh = new SphereMesh { Radius = 0.066f, Height = 0.11f, RadialSegments = 10, Rings = 6 },
			Position = new Vector3(0.0f, 0.88f, -0.86f),
			MaterialOverride = _matFaroOff
		};
		_pivoteInclinacion.AddChild(_lenteFaro);

		_faroDelantero = new SpotLight3D
		{
			Name = "FaroDelanteroSpot",
			Position = new Vector3(0.0f, 0.89f, -0.90f),
			RotationDegrees = new Vector3(-7.0f, 0.0f, 0.0f),
			LightColor = new Color(1.0f, 0.96f, 0.84f),
			LightEnergy = 5.4f,
			SpotRange = (_esMovil || GestorGraficosMaracay.EsGpuIntegradaActual) ? 26.0f : 46.0f,
			SpotAngle = 38.0f,
			SpotAttenuation = 1.35f,
			ShadowEnabled = false,
			Visible = false
		};
		_pivoteInclinacion.AddChild(_faroDelantero);

		// 2. Luz roja trasera / freno (en la cola de la moto a escala 0.84x: Y=0.73, Z=+0.86)
		_lenteTrasera = new MeshInstance3D
		{
			Name = "LenteRojaTrasera",
			Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.062f, 0.05f) },
			Position = new Vector3(0.0f, 0.73f, 0.86f),
			MaterialOverride = _matRojaOff
		};
		_pivoteInclinacion.AddChild(_lenteTrasera);

		_luzTrasera = new OmniLight3D
		{
			Name = "LuzRojaTraseraOmni",
			Position = new Vector3(0.0f, 0.73f, 1.00f),
			LightColor = new Color(1.0f, 0.09f, 0.06f),
			LightEnergy = 1.6f,
			OmniRange = 5.8f,
			OmniAttenuation = 1.5f,
			ShadowEnabled = false,
			Visible = false
		};
		_pivoteInclinacion.AddChild(_luzTrasera);

		// Resplandor rojo radial ultra-suave en el pavimento detrás de la moto (cero bordes duros, 0 costo de pase de luz)
		var shRojo = new Shader
		{
			Code = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
uniform float intensidad = 0.65;
void fragment() {
	float d = length(UV * 2.0 - vec2(1.0));
	float g = pow(max(0.0, 1.0 - d), 2.7);
	ALBEDO = vec3(1.0, 0.09, 0.05) * g * intensidad;
	ALPHA = g * intensidad;
}"
		};
		_matHaloRojo = new ShaderMaterial { Shader = shRojo };
		_haloRojoSuelo = new MeshInstance3D
		{
			Name = "HaloRojoSueloMoto",
			Mesh = new PlaneMesh { Size = new Vector2(3.8f, 3.8f), SubdivideWidth = 1, SubdivideDepth = 1 },
			Position = new Vector3(0.0f, 0.14f, 1.50f),
			Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = _matHaloRojo
		};
		_pivoteInclinacion.AddChild(_haloRojoSuelo);
		ConstruirTableroDigitalMoto();
	}

	private void ConstruirTableroDigitalMoto()
	{
		// Montado EXACTAMENTE sobre la cara frontal del octágono gris de motorcycle.glb (vértices reales: centro Y=0.987, Z=-0.656, ancho 0.093m x alto 0.072m, normal inclinada -19°).
		// Al adelantarlo +10mm a Z=-0.646 queda 100% visible delante del cuadrito gris sin quedar tapado ni flotar por encima!
		var tablero = new Node3D
		{
			Name = "TableroDigitalMoto",
			Position = new Vector3(0.0f, 0.990f, -0.646f),
			RotationDegrees = new Vector3(-22.0f, 0.0f, 0.0f)
		};
		_pivoteInclinacion.AddChild(tablero);

		var matMarco = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.09f, 0.12f), Roughness = 0.35f, Metallic = 0.50f };
		var matPantalla = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.03f, 0.08f, 0.13f),
			EmissionEnabled = true,
			Emission = new Color(0.02f, 0.11f, 0.17f),
			EmissionEnergyMultiplier = 1.25f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		// Marco y pantalla ajustados dentro del octágono gris (0.076m x 0.056m)
		tablero.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.076f, 0.056f, 0.004f) },
			MaterialOverride = matMarco,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		tablero.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.070f, 0.050f, 0.002f) },
			Position = new Vector3(0.0f, 0.0f, 0.0022f),
			MaterialOverride = matPantalla,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		_lblTableroVel = new Label3D
		{
			Text = "0 km/h",
			FontSize = 36,
			OutlineSize = 4,
			PixelSize = 0.00042f,
			Modulate = new Color(0.32f, 0.96f, 1.0f),
			Shaded = false,
			Position = new Vector3(0.0f, 0.0115f, 0.0042f)
		};
		tablero.AddChild(_lblTableroVel);

		_lblTableroComb = new Label3D
		{
			Text = "COMB 100%",
			FontSize = 24,
			OutlineSize = 3,
			PixelSize = 0.00033f,
			Modulate = new Color(0.45f, 1.0f, 0.55f),
			Shaded = false,
			Position = new Vector3(0.0f, -0.0045f, 0.0042f)
		};
		tablero.AddChild(_lblTableroComb);

		// Fondo oscuro de la barra de combustible + barra dinámica coloreada (100% visible dentro del cuadrito gris)
		tablero.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.058f, 0.0075f, 0.0014f) },
			Position = new Vector3(0.0f, -0.0165f, 0.0036f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.14f, 0.16f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_matBarraComb = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.22f, 0.96f, 0.44f),
			EmissionEnabled = true,
			Emission = new Color(0.20f, 0.92f, 0.40f),
			EmissionEnergyMultiplier = 1.85f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_barraCombustible3D = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.055f, 0.0056f, 0.0018f) },
			Position = new Vector3(0.0f, -0.0165f, 0.0044f),
			MaterialOverride = _matBarraComb,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		tablero.AddChild(_barraCombustible3D);
	}

	private void ActualizarTableroDigital(float dt, float acelerador, bool turbo)
	{
		// Consumo realista proporcional al acelerador y turbo (mantiene reserva mínima 1% hasta implementar recarga en bomba)
		float absVel = Mathf.Abs(_velocidadLineal);
		if (Ocupada && !Destruida)
		{
			float tasa = 0.012f; // ralentí muy suave
			if (Mathf.Abs(acelerador) > 0.08f || absVel > 1.2f)
			{
				tasa += 0.14f + Mathf.Clamp(absVel / 30.0f, 0.0f, 1.0f) * 0.22f;
				if (turbo) tasa *= 1.75f;
			}
			Combustible = Mathf.Max(1.0f, Combustible - tasa * dt);
		}

		_acumTablero += dt;
		if (_acumTablero < 0.08f) return;
		_acumTablero = 0.0f;

		int kmh = Mathf.RoundToInt(absVel * 3.6f);
		int combPct = Mathf.RoundToInt(Combustible);
		if (_lblTableroVel != null)
		{
			_lblTableroVel.Text = $"{kmh} km/h";
			_lblTableroVel.Modulate = turbo
				? new Color(1.0f, 0.78f, 0.24f)
				: (kmh >= 70 ? new Color(1.0f, 0.42f, 0.28f) : new Color(0.32f, 0.96f, 1.0f));
		}
		if (_lblTableroComb != null)
		{
			_lblTableroComb.Text = combPct <= 15 ? $"RESERVA {combPct}%" : $"COMB {combPct}%";
			Color colFuel = combPct > 45
				? new Color(0.32f, 0.96f, 0.48f)
				: (combPct > 18 ? new Color(1.0f, 0.80f, 0.22f) : new Color(1.0f, 0.26f, 0.22f));
			_lblTableroComb.Modulate = colFuel;
			if (_matBarraComb != null)
			{
				_matBarraComb.AlbedoColor = colFuel;
				_matBarraComb.Emission = colFuel;
			}
		}
		if (_barraCombustible3D != null)
		{
			float frac = Mathf.Clamp(Combustible / 100.0f, 0.02f, 1.0f);
			_barraCombustible3D.Scale = new Vector3(frac, 1.0f, 1.0f);
			_barraCombustible3D.Position = new Vector3(-0.0275f * (1.0f - frac), -0.0165f, 0.0044f);
		}
	}

	private static Node3D BuscarNodo(Node raiz, string nombreExacto)
	{
		if (raiz == null) return null;
		if (raiz is Node3D n3 && string.Equals(n3.Name, nombreExacto, StringComparison.OrdinalIgnoreCase)) return n3;
		foreach (Node h in raiz.GetChildren())
		{
			var r = BuscarNodo(h, nombreExacto);
			if (r != null) return r;
		}
		return null;
	}

	private static void ConsolidarSubarbolMoto(Node3D raiz, System.Collections.Generic.HashSet<Node> excluidos, string nombreBatch, float visRangeEnd)
	{
		if (raiz == null) return;
		var instancias = new System.Collections.Generic.List<(MeshInstance3D mi, Transform3D xform)>();
		void Recolectar(Node n, Transform3D acum)
		{
			if (excluidos != null && excluidos.Contains(n)) return;
			Transform3D cur = acum;
			if (n != raiz && n is Node3D n3) cur = acum * n3.Transform;
			if (n is MeshInstance3D mi && mi.Mesh != null && mi.Visible) instancias.Add((mi, cur));
			foreach (Node h in n.GetChildren()) Recolectar(h, cur);
		}
		Recolectar(raiz, Transform3D.Identity);
		if (instancias.Count <= 1) return;

		var grupos = new System.Collections.Generic.Dictionary<Material, SurfaceTool>();
		var orden = new System.Collections.Generic.List<Material>();
		Material fallback = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.22f, 0.28f), Roughness = 0.45f };
		foreach (var (mi, xform) in instancias)
		{
			for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
			{
				Material mat = mi.GetActiveMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s) ?? fallback;
				if (!grupos.TryGetValue(mat, out var st))
				{
					st = new SurfaceTool();
					st.Begin(Mesh.PrimitiveType.Triangles);
					grupos[mat] = st;
					orden.Add(mat);
				}
				st.AppendFrom(mi.Mesh, s, xform);
			}
		}
		if (orden.Count == 0) return;

		var merged = new ArrayMesh();
		for (int i = 0; i < orden.Count; i++)
		{
			grupos[orden[i]].Commit(merged);
			merged.SurfaceSetMaterial(i, orden[i]);
		}
		foreach (var (mi, _) in instancias)
		{
			mi.Mesh = null;
			mi.Visible = false;
			if (mi.GetChildCount() == 0) mi.QueueFree();
		}
		raiz.AddChild(new MeshInstance3D
		{
			Name = nombreBatch,
			Mesh = merged,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visRangeEnd
		});
	}

	private static void DesactivarSombrasRecursivo(Node n)
	{
		if (n is GeometryInstance3D gi) gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (Node h in n.GetChildren()) DesactivarSombrasRecursivo(h);
	}

	private void ConstruirCamara()
	{
		_camara = new Camera3D
		{
			Name = "CamaraMoto",
			Fov = 78.0f,
			Far = _esMovil ? 210.0f : 2500.0f,
			Current = false
		};
		AddChild(_camara);
	}

	public void ReubicarParaSpawn(Vector3 nuevaPos, float nuevoYaw)
	{
		if (Destruida) return;
		GlobalPosition = nuevaPos;
		Rotation = new Vector3(0.0f, nuevoYaw, 0.0f);
		Velocity = Vector3.Zero;
		_velocidadLineal = 0.0f;
		_inclinacionActual = 0.0f;
		_pitchCaballito = 0.0f;
		_velCaidaHoriz = Vector3.Zero;
		_rollCaida = 0.0f;
		_rollObjetivoCaida = 0.0f;
		_wobbleRoll = 0.0f;
		_suspPitch = 0.0f;
		_velDerrapeLateral = 0.0f;
		_coleoYaw = 0.0f;
		TumbadaEnSuelo = false;
		SincronizarColisionCaida(0.0f);
		_camYaw = nuevoYaw;
		_yawRelCam = 0.0f;
	}

	public void Entrar(Jugador piloto)
	{
		if (Destruida) return;
		_piloto = piloto;
		Ocupada = true;
		TumbadaEnSuelo = false;
		_velCaidaHoriz = Vector3.Zero;
		_rollCaida = 0.0f;
		_rollObjetivoCaida = 0.0f;
		SincronizarColisionCaida(0.0f);
		_wobbleRoll = 0.0f;
		_suspPitch = 0.0f;
		_prevVelY = 0.0f;
		VistaPrimeraPersona = !(piloto?.EnTerceraPersona ?? true);
		_camYaw = Rotation.Y;
		_camPitch = VistaPrimeraPersona ? -0.21f : -0.15f;
		_yawRelCam = 0.0f;
		_sinInputCamTimer = 0.0f;
		_tiempoCaballitoArranque = 0.0f;
		_listoParaCaballitoArranque = true;

		if (_rigPiloto != null)
		{
			int avId = AvatarCatalog.PerfilActual?.AvatarId ?? 0;
			if (_rigPiloto.AvatarId != avId || !_rigPiloto.Cargado)
			{
				_rigPiloto.CargarAvatar(avId, modoPreview: false, cargarArmas: false);
			}
			// Aplicar SIEMPRE la personalización completa del jugador (cabello 3D, colores, accesorios y proporciones)
			_rigPiloto.AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual?.Custom);
			// Sentar la cadera SOBRE el sillín negro (Y=0.76 + 0.125 = 0.885m, Z=0.00m justo detrás del tanque)
			_rigPiloto.Position = new Vector3(0.0f, 0.885f - _rigPiloto.HipsRestY * 1.04f, 0.0f);
			_rigPiloto.EstablecerModoMoto(true, _gripManubrioIzq, _gripManubrioDer, _footpegIzq, _footpegDer);
			_rigPiloto.EstablecerModoPrimeraPersona(VistaPrimeraPersona);
			_rigPiloto.Visible = true;
			_rigPiloto.ActualizarMovimiento(Vector2.Zero, true, true, false, 0.0f, false);
		}

		if (_camara != null)
		{
			_camara.Near = VistaPrimeraPersona ? 0.06f : 0.08f;
			_camara.Fov = VistaPrimeraPersona ? 86.0f : 76.0f;
			_camara.Current = true;
		}
		ActualizarCamara(0.016f);
		TelemetriaLive.Info("MOTO", $"Jugador subió a la Moto ({(VistaPrimeraPersona ? "1ª" : "3ª")} persona) en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public void Salir()
	{
		Ocupada = false;
		TurboActivo = false;
		_piloto = null;
		_tiempoCaballitoArranque = 0.0f;
		if (_rigPiloto != null)
		{
			_rigPiloto.EstablecerModoMoto(false, null, null, null, null);
			_rigPiloto.Visible = false;
		}
		if (_camara != null) _camara.Current = false;
		_gestor?.Audio?.ActualizarAudioMoto(false, 0.0f);
		SincronizarRedInmediato();
		TelemetriaLive.Info("MOTO", $"Jugador bajó de la Moto en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public void EstablecerSaludDirecta(float nuevaSalud, bool enFuego = false)
	{
		Salud = Mathf.Clamp(nuevaSalud, 0.0f, SaludMaxima);
		EnFuego = enFuego && Salud > 0.0f;
		if (Salud <= 0.0f && !Aplastada)
		{
			ExplotarYDestruir(GlobalPosition, Vector3.Up);
		}
	}

	public void AplicarEstadoDesdeRed(Vector3 pos, float yaw, float salud, bool ocupada, bool destruida, bool tumbada, bool enFuego)
	{
		GlobalPosition = GlobalPosition.DistanceTo(pos) > 12.0f ? pos : GlobalPosition.Lerp(pos, 0.45f);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, 0.45f), 0.0f);
		Salud = Mathf.Clamp(salud, 0.0f, SaludMaxima);
		Ocupada = ocupada;
		TumbadaEnSuelo = tumbada;
		if (tumbada && Mathf.Abs(_rollObjetivoCaida) < 0.35f)
		{
			_rollObjetivoCaida = Mathf.DegToRad(78.0f);
		}
		else if (!tumbada)
		{
			_rollCaida = 0.0f;
			_rollObjetivoCaida = 0.0f;
			SincronizarColisionCaida(0.0f);
		}
		EnFuego = enFuego;
		if (destruida && !Aplastada)
		{
			ExplotarYDestruir(GlobalPosition, Vector3.Zero, desdeRed: true);
		}
	}

	private void SincronizarRedInmediato()
	{
		if (MotoNetId > 0 && RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
		{
			RedMultijugador.Instancia.NotificarMotoEstado(
				MotoNetId, DuenoPeerId, GlobalPosition, Rotation.Y, Salud, Ocupada, Destruida, TumbadaEnSuelo, EnFuego, confiable: true);
		}
	}

	public float VelocidadKmh => Mathf.Abs(_velocidadLineal) * 3.6f;

	public void ImpulsarSaltoRampa(float velVertical, float boostAdelante = 5.0f)
	{
		if (Destruida || Aplastada || TumbadaEnSuelo) return;
		_velocidadLineal = Mathf.Max(_velocidadLineal + boostAdelante, 24.5f);
		Vector3 frente = -GlobalTransform.Basis.Z;
		frente.Y = 0.0f;
		frente = frente.LengthSquared() > 0.001f ? frente.Normalized() : Vector3.Forward;
		FloorSnapLength = 0.0f;
		EnSaltoRampa = true;
		_pitchCaballito = Mathf.DegToRad(26.0f);
		Velocity = new Vector3(frente.X * _velocidadLineal, Mathf.Max(Velocity.Y, velVertical), frente.Z * _velocidadLineal);
		GlobalPosition += Vector3.Up * 0.16f;
		_gestor?.Audio?.ReproducirArranqueMoto(true);
	}

	public void AplicarFuerzaClima(Vector3 deltaVel, float giroRad)
	{
		if (Destruida || Aplastada) return;
		if (!Ocupada)
		{
			_velCaidaHoriz += new Vector3(deltaVel.X, 0.0f, deltaVel.Z);
			if (_velCaidaHoriz.Length() > 18.0f) _velCaidaHoriz = _velCaidaHoriz.Normalized() * 18.0f;
			Vector3 v = Velocity;
			v.Y = Mathf.Clamp(v.Y + deltaVel.Y, -25.0f, 14.0f);
			Velocity = v;
			RotateY(giroRad);
		}
		else
		{
			Vector3 frente = -GlobalTransform.Basis.Z;
			frente.Y = 0.0f;
			if (frente.LengthSquared() > 0.001f) frente = frente.Normalized();
			Vector3 der = GlobalTransform.Basis.X;
			der.Y = 0.0f;
			if (der.LengthSquared() > 0.001f) der = der.Normalized();
			Vector3 h = new Vector3(deltaVel.X, 0.0f, deltaVel.Z);
			_velocidadLineal = Mathf.Clamp(_velocidadLineal + h.Dot(frente) * 0.65f, -15.0f, 48.0f);
			_velDerrapeLateral = Mathf.Clamp(_velDerrapeLateral + h.Dot(der) * 0.75f, -14.0f, 14.0f);
			Vector3 v = Velocity;
			v.Y = Mathf.Clamp(v.Y + deltaVel.Y * 0.75f, -25.0f, 11.5f);
			Velocity = v;
			RotateY(giroRad * 0.35f);
		}
	}

	public void AlternarCamara()
	{
		VistaPrimeraPersona = !VistaPrimeraPersona;
		_yawRelCam = 0.0f;
		_zoomOffsetFov = 0.0f;
		_camYaw = Rotation.Y;
		_camPitch = VistaPrimeraPersona ? -0.21f : -0.15f;
		if (_camara != null)
		{
			_camara.Near = VistaPrimeraPersona ? 0.06f : 0.08f;
			_camara.Fov = VistaPrimeraPersona ? 86.0f : 76.0f;
		}
		_rigPiloto?.EstablecerModoPrimeraPersona(VistaPrimeraPersona);
		ActualizarCamara(0.016f);
		_combate?.MostrarAlerta(
			VistaPrimeraPersona
				? "MOTO: VISTA DE PILOTO (1ª PERSONA)"
				: "MOTO: VISTA EXTERIOR (3ª PERSONA)",
			1.9f);
	}

	public void EstablecerModoInspector(bool activo)
	{
		if (_rigPiloto == null || !GodotObject.IsInstanceValid(_rigPiloto)) return;
		if (activo)
		{
			_rigPiloto.AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual?.Custom);
			_rigPiloto.Visible = true;
			_rigPiloto.EstablecerModoPrimeraPersona(false);
		}
		else
		{
			_rigPiloto.Visible = Ocupada;
			_rigPiloto.EstablecerModoPrimeraPersona(VistaPrimeraPersona);
		}
	}

	public void AjustarZoom(float deltaFov)
	{
		_zoomOffsetFov = Mathf.Clamp(_zoomOffsetFov + deltaFov, -58.0f, 0.0f);
	}

	public void ResetearZoom()
	{
		_zoomOffsetFov = 0.0f;
	}

	public float ObtenerFactorZoom() => _camara != null ? Mathf.Clamp(_camara.Fov / 80.0f, 0.22f, 1.0f) : 1.0f;
	public float ObtenerMultiplicadorZoom() => _camara != null ? (VistaPrimeraPersona ? 86.0f : 76.0f) / Mathf.Max(18.0f, _camara.Fov) : 1.0f;

	public void RotarCamara(Vector2 deltaPx, float sensibilidad)
	{
		_sinInputCamTimer = 0.0f;
		if (VistaPrimeraPersona)
		{
			_yawRelCam = Mathf.Clamp(_yawRelCam - deltaPx.X * sensibilidad, Mathf.DegToRad(-115.0f), Mathf.DegToRad(115.0f));
			_camPitch = Mathf.Clamp(_camPitch - deltaPx.Y * sensibilidad, Mathf.DegToRad(-38.0f), Mathf.DegToRad(34.0f));
			return;
		}
		_camYaw -= deltaPx.X * sensibilidad;
		_camPitch = Mathf.Clamp(_camPitch - deltaPx.Y * sensibilidad, Mathf.DegToRad(-38.0f), Mathf.DegToRad(24.0f));
	}

	public Vector3 ObtenerPuntoDesembarque()
	{
		Vector3 izq = -GlobalTransform.Basis.X;
		Vector3 der = GlobalTransform.Basis.X;
		var space = GetWorld3D().DirectSpaceState;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };
		foreach (Vector3 off in new[] { izq * 1.9f, der * 1.9f, GlobalTransform.Basis.Z * 2.4f })
		{
			Vector3 ori = GlobalPosition + Vector3.Up * 1.2f;
			var q = PhysicsRayQueryParameters3D.Create(ori, ori + off);
			q.Exclude = excl;
			if (space.IntersectRay(q).Count == 0)
			{
				Vector3 d = ori + off;
				float yS = _mundo != null ? _mundo.ObtenerAlturaSuelo(d.X, d.Z) + 0.3f : GlobalPosition.Y + 0.25f;
				bool enHueco = _mundo != null && (_mundo.EstaDentroDeAberturaSuelo(d.X, d.Z, 0.5f) || GlobalPosition.Y < yS - 1.2f);
				float yDest = enHueco ? (GlobalPosition.Y + 0.25f) : Mathf.Max(GlobalPosition.Y + 0.2f, yS);
				return new Vector3(d.X, yDest, d.Z);
			}
		}
		return GlobalPosition + Vector3.Up * 1.8f;
	}

	public void ProcesarEntradaConductor(Vector2 inputDir, bool turbo, bool disparar, bool lanzarGranada, float dt, bool frenandoBoton = false)
	{
		if (Destruida) return;
		if (_cooldownAlertaColeo > 0.0f) _cooldownAlertaColeo -= dt;
		if (_cooldownCambioAuto > 0.0f) _cooldownCambioAuto -= dt;
		if (_cooldownAlertaAhogo > 0.0f) _cooldownAlertaAhogo -= dt;

		Vector3 frenteBase = -GlobalTransform.Basis.Z;
		frenteBase.Y = 0.0f;
		if (frenteBase.LengthSquared() > 0.001f) frenteBase = frenteBase.Normalized();

		// 1. Física real de superficie (asfalto mojado, charco, grasa/aceite, lodo) y pendiente del terreno
		float humedad = _mundo?.Clima?.HumedadSuperficie ?? 0.0f;
		SuperficieActual = (IsOnFloor() && _mundo?.Ambientacion != null)
			? _mundo.Ambientacion.EvaluarSuperficieEn(GlobalPosition, humedad)
			: new AmbientacionMaracay.InfoSuperficie(AmbientacionMaracay.TipoSuperficiePeligro.Ninguna, 1.0f, 0.0f, 1.0f, "");

		Vector3 floorN = IsOnFloor() ? GetFloorNormal() : Vector3.Up;
		float sinPend = IsOnFloor() ? Mathf.Clamp(-frenteBase.Dot(new Vector3(floorN.X, 0.0f, floorN.Z)), -0.80f, 0.80f) : 0.0f;
		_pendienteMoto = Mathf.Lerp(_pendienteMoto, sinPend, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));

		float factorPendMax = _pendienteMoto > 0.05f
			? Mathf.Clamp(1.0f - (_pendienteMoto - 0.04f) * 1.15f, 0.52f, 1.0f)
			: 1.0f;
		float factorPendAcel = _pendienteMoto > 0.05f
			? Mathf.Clamp(1.0f - (_pendienteMoto - 0.04f) * 1.45f, 0.44f, 1.0f)
			: 1.0f;

		float agarre = SuperficieActual.CoefAgarre;
		// Hidroplaneo progresivo a alta velocidad (> 58 km/h) sobre mojado o charco
		if (Mathf.Abs(_velocidadLineal) > 16.0f && agarre < 0.85f)
		{
			float hidro = Mathf.Clamp((Mathf.Abs(_velocidadLineal) - 16.0f) / 36.0f, 0.0f, 1.0f) * 0.22f;
			agarre = Mathf.Max(0.16f, agarre - hidro);
		}

		float factorMotor = SaludPorcentaje > 0.60f ? 1.0f : (SaludPorcentaje > 0.30f ? 0.85f : 0.64f);
		// Velocidad urbana controlada y maniobrable: ~59 km/h normal (16.5 m/s) y ~85 km/h con turbo (23.5 m/s)
		float maxVelBase = turbo ? 23.5f : 16.5f;

		// Caja 100% automática suave (sin cambios manuales ni ahogo de motor)
		if (_velocidadLineal < -0.35f)
		{
			MarchaActual = -1;
			RpmActual = Mathf.Lerp(RpmActual, 2200.0f + Mathf.Abs(_velocidadLineal) * 380.0f, dt * 8.0f);
		}
		else
		{
			if (MarchaActual <= 0) MarchaActual = 1;
			int gIdx = Mathf.Clamp(MarchaActual, 1, 6);
			float velTopeMarcha = VelMaxPorMarcha[gIdx];
			float velMinMarcha = gIdx == 1 ? 0.0f : VelMaxPorMarcha[gIdx - 1] * 0.56f;
			float ratioRpm = Mathf.Clamp((Mathf.Abs(_velocidadLineal) - velMinMarcha * 0.35f) / Mathf.Max(2.5f, velTopeMarcha - velMinMarcha * 0.35f), 0.0f, 1.12f);
			float rpmObj = Mathf.Clamp(1450.0f + ratioRpm * 9200.0f + (frenandoBoton ? 0.0f : Mathf.Max(0.0f, -inputDir.Y) * 700.0f), 1400.0f, 11400.0f);
			RpmActual = Mathf.Lerp(RpmActual, rpmObj, dt * 10.0f);

			if (_cooldownCambioAuto <= 0.0f)
			{
				float umbralSubir = _pendienteMoto > 0.12f ? 9600.0f : 8800.0f;
				float umbralBajar = _pendienteMoto > 0.12f ? 5000.0f : 3800.0f;
				if (RpmActual >= umbralSubir && MarchaActual < 6 && _velocidadLineal > VelMaxPorMarcha[gIdx] * 0.78f)
				{
					MarchaActual++;
					_cooldownCambioAuto = 0.25f;
				}
				else if (RpmActual <= umbralBajar && MarchaActual > 1)
				{
					MarchaActual--;
					_cooldownCambioAuto = 0.25f;
				}
			}
		}

		int gActivo = Mathf.Clamp(MarchaActual, 1, 6);
		float torqueMarcha = TorquePorMarcha[gActivo];

		float maxVel = maxVelBase * factorMotor * factorPendMax * SuperficieActual.ResistenciaRodadura;
		TurboActivo = turbo && !frenandoBoton && Mathf.Abs(_velocidadLineal) > 5.0f;
		float throttle = frenandoBoton ? 0.0f : -inputDir.Y; // W = +1 adelante, S = -1 freno/reversa
		bool frenando = frenandoBoton || (throttle < -0.1f && _velocidadLineal > 1.5f) || (Mathf.Abs(throttle) < 0.05f && _velocidadLineal > 6.0f);

		_tiempoCaballitoArranque = Mathf.Max(0.0f, _tiempoCaballitoArranque - dt);
		if (_velocidadLineal < 3.5f && _tiempoCaballitoArranque <= 0.05f)
		{
			_listoParaCaballitoArranque = true;
		}

		// Cada vez que arranca desde baja velocidad: tirón de torque en caballito + rugido fuerte + humo en llanta trasera
		if (throttle > 0.20f && _velocidadLineal < 5.5f && _listoParaCaballitoArranque)
		{
			_listoParaCaballitoArranque = false;
			_tiempoCaballitoArranque = (turbo ? 1.25f : 1.02f) * Mathf.Lerp(0.45f, 1.0f, agarre);
			_gestor?.Audio?.ReproducirArranqueMoto(turbo);
			_piloto?.AplicarSacudida(turbo ? 0.38f : 0.28f);

			if (IsOnFloor())
			{
				Vector3 goma = GlobalPosition - frenteBase * 0.85f + Vector3.Up * 0.20f;
				_gestor?.CrearPuffVfx(goma, Vector3.Up * 1.1f - frenteBase * 3.8f, 0.24f, 0.98f, 0.45f, new Color(0.84f, 0.84f, 0.86f, 0.52f), false);
			}
		}

		// Fuerza gravitacional real en pendientes (cuesta arriba frena, cuesta abajo empuja)
		if (IsOnFloor() && Mathf.Abs(_pendienteMoto) > 0.05f)
		{
			_velocidadLineal -= _pendienteMoto * 9.2f * dt;
		}

		float factorFrenoSup = Mathf.Lerp(0.32f, 1.0f, agarre);
		float factorAcelSup = Mathf.Lerp(0.48f, 1.0f, agarre) * factorPendAcel * torqueMarcha;
		if (frenandoBoton)
		{
			// Botón dedicado FRENO: detiene la moto firmemente a 0 km/h (distancia de frenado más larga si está mojado/grasa)
			_velocidadLineal = Mathf.MoveToward(_velocidadLineal, 0.0f, 48.0f * factorFrenoSup * dt);
		}
		else if (Mathf.Abs(throttle) > 0.05f)
		{
			float targetV = throttle >= 0.0f ? throttle * maxVel : throttle * 6.5f;
			float tasaArr = (_velocidadLineal < 11.0f ? (turbo ? 19.5f : 13.5f) : (turbo ? 14.0f : 9.5f)) * factorAcelSup;
			float tasa = (throttle < 0.0f && _velocidadLineal > 0.0f) ? (36.0f * factorFrenoSup) : tasaArr;
			_velocidadLineal = Mathf.MoveToward(_velocidadLineal, targetV, tasa * dt);
		}
		else
		{
			float dragNatural = 17.5f * (SuperficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo ? 1.65f : 1.0f);
			_velocidadLineal = Mathf.MoveToward(_velocidadLineal, 0.0f, dragNatural * dt);
		}

		// 2. Coleo físico real (fishtail / oversteer / derrape de rueda trasera) en asfalto mojado, charcos, lodo o grasa/aceite
		float absVel = Mathf.Abs(_velocidadLineal);
		if (IsOnFloor() && absVel > 7.5f && agarre < 0.88f)
		{
			float excesoVel = Mathf.Clamp((absVel - 7.5f) / 28.0f, 0.0f, 1.5f);
			float demandaTraccion = Mathf.Abs(inputDir.X) * 1.45f + (turbo ? 0.55f : 0.0f) + (frenando ? 0.65f : 0.0f) + (SuperficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite ? 0.85f : 0.0f);
			if (demandaTraccion > 0.25f || SuperficieActual.RiesgoResbalon >= 0.48f)
			{
				_faseOscColeo += dt * (4.5f + excesoVel * 3.5f);
				float dirColeo = Mathf.Abs(inputDir.X) > 0.12f ? -Mathf.Sign(inputDir.X) : Mathf.Sign(Mathf.Sin(_faseOscColeo));
				float empujeLateral = (1.0f - agarre) * excesoVel * (1.25f + demandaTraccion) * 14.0f;
				_velDerrapeLateral = Mathf.Clamp(_velDerrapeLateral + dirColeo * empujeLateral * dt, -14.5f, 14.5f);
				_coleoYaw = Mathf.Lerp(_coleoYaw, Mathf.Clamp(-_velDerrapeLateral * 0.042f, -0.44f, 0.44f), dt * 7.5f);
				_wobbleRoll += dirColeo * (1.0f - agarre) * 0.65f * dt;

				if (Mathf.Abs(_velDerrapeLateral) > 3.2f && _cooldownAlertaColeo <= 0.0f)
				{
					_cooldownAlertaColeo = 2.6f;
					_piloto?.AplicarSacudida(0.22f);
					_combate?.MostrarAlerta($"⚠ ¡MOTO COLEANDO EN {SuperficieActual.Etiqueta}! Suelta acelerador / contravolantea", 2.0f);
				}

				// Caída real por pérdida total de tracción (lowside) si vas muy rápido doblando en grasa/charco/mojado
				bool lowsideGrasa = SuperficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite && absVel >= 18.5f && Mathf.Abs(inputDir.X) > 0.45f;
				bool lowsideExtremo = Mathf.Abs(_velDerrapeLateral) >= 12.2f && absVel >= 22.0f;
				if (lowsideGrasa || lowsideExtremo)
				{
					Vector3 derechaLow = GlobalTransform.Basis.X;
					Vector3 velSalida = frenteBase * _velocidadLineal + derechaLow * _velDerrapeLateral;
					float danoCaida = Mathf.Clamp(absVel * 0.95f, 14.0f, 44.0f);
					string nomSup = SuperficieActual.Etiqueta;
					_velDerrapeLateral = 0.0f;
					_coleoYaw = 0.0f;
					var pilotoRef = _piloto;
					pilotoRef?.SalirDeMoto(porDerriboOChoque: true);
					TumbarYRodarPorSuelo(velSalida * 0.78f + Vector3.Up * 1.4f, dirColeo);
					RecibirDano(Mathf.Clamp(absVel * 1.1f, 12.0f, 38.0f), GlobalPosition, Vector3.Up, TipoDanoMoto.Arrastre);
					pilotoRef?.EyectorPorChoque(velSalida * 0.68f + Vector3.Up * 3.8f, danoCaida, $"🛢 ¡LA MOTO SE COLEÓ EN {nomSup}! Caída al asfalto");
					return;
				}
			}
			else
			{
				_velDerrapeLateral = Mathf.MoveToward(_velDerrapeLateral, 0.0f, Mathf.Lerp(4.0f, 18.0f, agarre) * dt);
				_coleoYaw = Mathf.Lerp(_coleoYaw, 0.0f, dt * 6.0f);
			}
		}
		else
		{
			_velDerrapeLateral = Mathf.MoveToward(_velDerrapeLateral, 0.0f, Mathf.Lerp(5.5f, 22.0f, agarre) * dt);
			_coleoYaw = Mathf.Lerp(_coleoYaw, 0.0f, dt * 8.0f);
		}

		// Giro ágil con dirección adaptada a alta velocidad (y respuesta ligeramente suavizada cuando colea)
		float velGiro = Mathf.Abs(_velocidadLineal) > 0.35f ? Mathf.Lerp(2.45f, 1.75f, Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 50.0f, 0.0f, 1.0f)) : 1.15f;
		velGiro *= Mathf.Lerp(0.72f, 1.0f, agarre);
		float sentido = _velocidadLineal < -0.3f ? -1.0f : 1.0f;
		float deltaYaw = -inputDir.X * sentido * velGiro * dt + (_coleoYaw * 0.45f * dt);
		RotateY(deltaYaw);
		if (_sinInputCamTimer > 0.15f)
		{
			_camYaw += deltaYaw; // Acompañamiento 100% en curvas cuando no rotas cámara manualmente
		}

		// Inclinación dinámica en curvas (hasta 30°) + wobble por baches/estorbos + caballito + coleo visual
		float ratioVel = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 28.0f, 0.0f, 1.0f);
		float targetLean = -inputDir.X * ratioVel * Mathf.DegToRad(30.0f);
		_inclinacionActual = Mathf.Lerp(_inclinacionActual, targetLean, dt * 8.2f);
		_wobbleRoll = Mathf.Lerp(_wobbleRoll, 0.0f, dt * 9.5f);
		_suspPitch = Mathf.Lerp(_suspPitch, 0.0f, dt * 11.0f);

		float targetWheelie = 0.0f;
		if (frenando)
		{
			targetWheelie = Mathf.DegToRad(-6.0f); // Clavada de horquilla delantera al frenar
		}
		else if (_tiempoCaballitoArranque > 0.0f && throttle > 0.15f)
		{
			float empuje = _tiempoCaballitoArranque > 0.40f ? (turbo ? 29.0f : 25.0f) : (turbo ? 21.0f : 16.0f);
			targetWheelie = Mathf.DegToRad(empuje);
		}
		else if (turbo && throttle > 0.45f && _velocidadLineal > 4.0f && _velocidadLineal < 42.0f && agarre > 0.65f)
		{
			targetWheelie = Mathf.DegToRad(18.0f);
		}
		float velCab = targetWheelie > _pitchCaballito ? 14.5f : 7.2f;
		_pitchCaballito = Mathf.Lerp(_pitchCaballito, targetWheelie, dt * velCab);

		if (_pivoteCaballito != null)
		{
			_pivoteCaballito.Rotation = new Vector3(_pitchCaballito + _suspPitch, _coleoYaw, 0.0f);
		}
		if (_pivoteInclinacion != null)
		{
			_pivoteInclinacion.Rotation = new Vector3(0.0f, 0.0f, _inclinacionActual + _wobbleRoll);
		}

		// Rotación real de ruedas (F_Tire y B_Tire)
		float rotRueda = (_velocidadLineal * dt) / 0.37f;
		if (_ruedaDelantera != null) _ruedaDelantera.RotateX(rotRueda);
		if (_ruedaTrasera != null) _ruedaTrasera.RotateX(rotRueda);

		// Movimiento físico con subida automática de escalones/bordes de calles + velocidad lateral de derrape/coleo
		Vector3 frente = -GlobalTransform.Basis.Z;
		frente.Y = 0.0f;
		if (frente.LengthSquared() > 0.001f) frente = frente.Normalized();
		Vector3 derecha = GlobalTransform.Basis.X;
		derecha.Y = 0.0f;
		if (derecha.LengthSquared() > 0.001f) derecha = derecha.Normalized();

		Vector3 vel = Velocity;
		vel.X = frente.X * _velocidadLineal + derecha.X * _velDerrapeLateral;
		vel.Z = frente.Z * _velocidadLineal + derecha.Z * _velDerrapeLateral;
		if (vel.Y > 0.4f)
		{
			FloorSnapLength = 0.0f;
			vel.Y -= _gravedad * dt;
		}
		else if (!IsOnFloor())
		{
			FloorSnapLength = EnSaltoRampa ? 0.12f : 0.65f;
			vel.Y -= _gravedad * dt;
		}
		else
		{
			FloorSnapLength = 0.65f;
			vel.Y = Mathf.Min(vel.Y, 0.0f);
			EnSaltoRampa = false;
		}

		Velocity = vel;

		// Spray de agua / lodo / humo de goma tras rueda trasera en superficie mojada o coleando
		if (IsOnFloor() && absVel > 5.0f && SuperficieActual.Tipo != AmbientacionMaracay.TipoSuperficiePeligro.Ninguna)
		{
			_acumSpraySuperficie += dt;
			if (_acumSpraySuperficie >= (EnColeo ? 0.06f : 0.12f))
			{
				_acumSpraySuperficie = 0.0f;
				Vector3 ruedaTras = GlobalPosition - frente * 0.95f + Vector3.Up * 0.18f;
				Color colSp = SuperficieActual.Tipo switch
				{
					AmbientacionMaracay.TipoSuperficiePeligro.Lodo => new Color(0.28f, 0.19f, 0.10f, 0.72f),
					AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite => new Color(0.10f, 0.11f, 0.14f, 0.68f),
					_ => new Color(0.75f, 0.88f, 1.0f, 0.58f)
				};
				_gestor?.CrearPuffVfx(ruedaTras, Vector3.Up * 1.4f - frente * (absVel * 0.18f), 0.16f, 0.72f, 0.34f, colSp, false);
			}
		}

		// Salpicaduras espectaculares de agua cuando la moto atraviesa el Canal Río Güey o calles inundadas (Extreme Weather)
		_cooldownAudioSplashCanal = Mathf.Max(0.0f, _cooldownAudioSplashCanal - dt);
		float yAguaCanal = GlobalPosition.Y;
		bool enAguaCanal = _mundo?.ParqueSantos != null && _mundo.ParqueSantos.EstaEnAguaCanal(GlobalPosition, out yAguaCanal);
		bool enCalleInundada = !enAguaCanal &&
			(_mundo?.Clima?.NivelInundacion ?? 0.0f) > 0.22f &&
			IsOnFloor() &&
			_mundo != null &&
			Mathf.Abs(GlobalPosition.Y - _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z)) <= 1.6f;
		if (enCalleInundada) yAguaCanal = GlobalPosition.Y + 0.08f;
		if (absVel > 1.2f && (enAguaCanal || enCalleInundada))
		{
			_acumSplashCanal += dt;
			float factorVel = Mathf.Clamp((absVel - 1.0f) / 16.0f, 0.15f, 1.0f);
			float intervalo = Mathf.Lerp(0.12f, 0.032f, factorVel);
			if (_acumSplashCanal >= intervalo)
			{
				_acumSplashCanal = 0.0f;
				Vector3 der = GlobalTransform.Basis.X;
				der.Y = 0.0f;
				if (der.LengthSquared() > 0.001f) der = der.Normalized();
				float ySurf = Mathf.Max(GlobalPosition.Y + 0.06f, yAguaCanal + 0.04f);
				Vector3 ruedaDel = new Vector3(GlobalPosition.X + frente.X * 0.78f, ySurf, GlobalPosition.Z + frente.Z * 0.78f);
				Vector3 ruedaTras = new Vector3(GlobalPosition.X - frente.X * 0.78f, ySurf, GlobalPosition.Z - frente.Z * 0.78f);
				Color colEspuma = new Color(0.84f, 0.96f, 1.0f, 0.82f);
				Color colChorro = new Color(0.45f, 0.86f, 0.96f, 0.76f);

				// Abanicos de agua izq/der desde la rueda delantera (se ven clarito por ambos lados del carenado en 1ª persona!)
				float vLat = Mathf.Lerp(1.6f, 4.6f, factorVel);
				float vUp = Mathf.Lerp(1.5f, 4.2f, factorVel);
				float rIni = Mathf.Lerp(0.10f, 0.22f, factorVel);
				float rFin = Mathf.Lerp(0.45f, 1.15f, factorVel);
				_gestor?.CrearPuffVfx(ruedaDel + der * 0.18f, der * vLat + Vector3.Up * vUp + frente * (absVel * 0.12f), rIni, rFin, 0.36f, colEspuma, false);
				_gestor?.CrearPuffVfx(ruedaDel - der * 0.18f, -der * vLat + Vector3.Up * vUp + frente * (absVel * 0.12f), rIni, rFin, 0.36f, colEspuma, false);

				// Estela espumosa y chorro vertical desde la rueda trasera
				_gestor?.CrearPuffVfx(ruedaTras, Vector3.Up * (vUp * 0.85f) - frente * (absVel * 0.24f), rIni * 1.1f, rFin * 1.15f, 0.42f, colChorro, false);
				if (!_esMovil && factorVel > 0.35f)
				{
					float signo = GD.Randf() > 0.5f ? 1.0f : -1.0f;
					_gestor?.CrearPuffVfx(ruedaTras + der * (signo * 0.25f), der * (signo * vLat * 0.75f) + Vector3.Up * (vUp * 0.65f), 0.12f, 0.78f, 0.32f, colEspuma, false);
				}

				if (_cooldownAudioSplashCanal <= 0.0f)
				{
					_gestor?.Audio?.ReproducirSalpicaduraAgua(factorVel, GlobalPosition);
					_cooldownAudioSplashCanal = Mathf.Lerp(0.32f, 0.13f, factorVel);
				}
			}
		}

		// Portones de garaje y santamarías se abren solos al llegar de frente en moto
		if (Mathf.Abs(_velocidadLineal) > 2.0f && _velocidadLineal > 0.0f)
		{
			_mundo?.Interiores?.AbrirPortonCercanoParaMoto(GlobalPosition, frente);
		}
		bool eyectado = MoverConSubidaEscalon(frente, _velocidadLineal, dt, maxAlturaEscalon: 0.90f);
		if (eyectado || !Ocupada) return;

		// Chequeo OBB directo contra vehículos urbanos activos (tráfico en marcha de frente/lateral o estacionados)
		if (_cooldownImpactoChoque <= 0.0f && VerificarChoqueConVehiculosUrbanos())
		{
			if (!Ocupada || Destruida) return;
		}

		// Alinear con la pendiente del terreno y actualizar tablero digital (velocímetro + combustible)
		AjustarPendiente(dt);
		ActualizarTableroDigital(dt, inputDir.Y, turbo);

		// Atropello de NPCs y civiles a alta velocidad
		if (Mathf.Abs(_velocidadLineal) > 3.8f)
		{
			if (_combate != null)
			{
				var npcs = _combate.ObtenerEnemigosVivos();
				for (int i = npcs.Count - 1; i >= 0; i--)
				{
					var en = npcs[i];
					if (en == null || !IsInstanceValid(en) || en.Muerto) continue;
					if (en.GlobalPosition.DistanceSquaredTo(GlobalPosition) < 2.2f * 2.2f)
					{
						en.RecibirDano(150.0f, en.GlobalPosition, (frente + Vector3.Up * 0.55f) * Mathf.Abs(_velocidadLineal) * 0.9f, esExplosion: true);
						_piloto?.AplicarSacudida(0.22f);
					}
				}
			}
			var civiles = _mundo?.Ambientacion?.ObtenerCivilesPanico();
			if (civiles != null)
			{
				for (int i = civiles.Count - 1; i >= 0; i--)
				{
					var cv = civiles[i];
					if (cv == null || !IsInstanceValid(cv) || cv.Muerto) continue;
					if (cv.GlobalPosition.DistanceSquaredTo(GlobalPosition) < 2.1f * 2.1f)
					{
						cv.RecibirDano(140.0f, cv.GlobalPosition, (frente + Vector3.Up * 0.55f) * Mathf.Abs(_velocidadLineal) * 0.9f, esExplosion: true);
						_piloto?.AplicarSacudida(0.18f);
					}
				}
			}
		}

		// Polvo / escape / goma al acelerar fuerte o hacer caballito
		if ((Mathf.Abs(_velocidadLineal) > 8.0f || _tiempoCaballitoArranque > 0.1f) && IsOnFloor())
		{
			_acumPolvo += dt;
			if (_acumPolvo >= (_tiempoCaballitoArranque > 0.1f ? 0.07f : 0.12f))
			{
				_acumPolvo = 0.0f;
				Vector3 cola = GlobalPosition - frente * 1.15f + Vector3.Up * 0.24f;
				_gestor?.CrearPuffVfx(cola, Vector3.Up * 0.85f - frente * 2.4f, 0.17f, 0.78f, 0.42f, new Color(0.70f, 0.68f, 0.65f, 0.38f), false);
			}
		}

		// Disparo en marcha (Subfusil con Clic Izq / Granada con Clic Der)
		if (disparar && _cooldownDisparo <= 0.0f && _camara != null && _gestor != null)
		{
			_cooldownDisparo = 0.11f;
			Vector3 dirTiro = -_camara.GlobalTransform.Basis.Z;
			_gestor.ProcesarDisparoFusil(_camara.GlobalPosition + dirTiro * 1.35f, dirTiro, GetRid());
		}
		if (lanzarGranada && _cooldownGranada <= 0.0f && _camara != null && _gestor != null)
		{
			_cooldownGranada = 0.70f;
			Vector3 dirG = -_camara.GlobalTransform.Basis.Z;
			_gestor.LanzarGranada(GlobalPosition + Vector3.Up * 1.55f + dirG * 1.25f, dirG);
		}

		// Intensidad de luz roja trasera al frenar y audio potente de motor + torque
		ActualizarLuces(frenando);
		float velNorm = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 48.0f, 0.0f, 1.0f);
		float esfuerzoTorque = throttle > 0.1f
			? Mathf.Clamp((turbo ? 0.92f : 0.62f) + (_tiempoCaballitoArranque > 0.0f ? 0.36f : 0.0f), 0.0f, 1.0f)
			: 0.0f;
		_gestor?.Audio?.ActualizarAudioMoto(true, velNorm, esfuerzoTorque);
		_rigPiloto?.ActualizarMovimiento(Vector2.Zero, true, true, false, 0.0f, false);
		ActualizarCamara(dt);

		if (MotoNetId > 0 && RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
		{
			_syncNetTimer += dt;
			if (_syncNetTimer >= 0.06f)
			{
				_syncNetTimer = 0.0f;
				RedMultijugador.Instancia.NotificarMotoEstado(
					MotoNetId, DuenoPeerId, GlobalPosition, Rotation.Y, Salud, Ocupada, Destruida, TumbadaEnSuelo, EnFuego, confiable: false);
			}
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_cooldownDisparo = Mathf.Max(0.0f, _cooldownDisparo - dt);
		_cooldownGranada = Mathf.Max(0.0f, _cooldownGranada - dt);
		_cooldownChoqueArbol = Mathf.Max(0.0f, _cooldownChoqueArbol - dt);
		_cooldownImpactoChoque = Mathf.Max(0.0f, _cooldownImpactoChoque - dt);
		_cooldownBache = Mathf.Max(0.0f, _cooldownBache - dt);
		if (_cooldownAtropelloJugador > 0.0f) _cooldownAtropelloJugador -= dt;

		// Salida ultra-rápida para motos estacionadas intactas, quietas y sin fuego (ahorra CPU Jolt y térmica cada tick)
		// PERO verificando periódicamente que siga existiendo suelo sólido real bajo las ruedas (jamás flotar sobre un cráter/grieta!)
		if (!Ocupada && !Destruida && !EnFuego && !TumbadaEnSuelo && !Aplastada && !_gravedadDespiertaForzada &&
			SaludPorcentaje >= 0.62f && TemperaturaChasis < 40.0f &&
			Mathf.Abs(_velocidadLineal) < 0.05f && _velCaidaHoriz.LengthSquared() < 0.01f &&
			Velocity.LengthSquared() < 0.004f && IsOnFloor())
		{
			bool sueloSigueFirme = true;
			if ((++_tickCheckSueloEstacionada & 7) == 0)
			{
				if (_mundo != null && _mundo.EstaDentroDeAberturaSuelo(GlobalPosition.X, GlobalPosition.Z, 0.6f))
				{
					sueloSigueFirme = false;
				}
				else
				{
					var sp = GetWorld3D()?.DirectSpaceState;
					if (sp != null)
					{
						var qS = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.35f, GlobalPosition + Vector3.Down * 0.48f);
						qS.CollisionMask = 1;
						qS.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
						if (sp.IntersectRay(qS).Count == 0) sueloSigueFirme = false;
					}
				}
			}
			if (sueloSigueFirme)
			{
				if ((++_tickLucesMoto & 7) == 0)
				{
					ActualizarLuces(frenando: false);
					ActualizarTermicaIncendio(dt * 8.0f);
				}
				return;
			}
			// El suelo desapareció debajo (cráter, grieta o edificio derrumbado): despertar caída por gravedad!
			_gravedadDespiertaForzada = true;
			Velocity = new Vector3(0.0f, -1.2f, 0.0f);
		}

		if (Ocupada || ((++_tickLucesMoto & 3) == 0))
		{
			ActualizarLuces(frenando: false);
		}

		// Fuego activo en motor/tanque -> consume vida gradualmente hasta explotar
		ActualizarTermicaIncendio(dt);
		if (Destruida) return;

		if (EnFuego && !Destruida)
		{
			RecibirDano(7.5f * dt, GlobalPosition + Vector3.Up * 0.55f, Vector3.Up, TipoDanoMoto.Lanzallamas, desdeRed: false);
			if (Destruida) return;
		}

		// VFX de humo/llamas según salud mecánica
		if (!Destruida && (SaludPorcentaje < 0.62f || EnFuego))
		{
			_acumHumoDano += dt;
			float intervalo = (EnFuego || SaludPorcentaje < 0.30f) ? 0.13f : 0.28f;
			if (_acumHumoDano >= intervalo)
			{
				_acumHumoDano = 0.0f;
				Vector3 posMotor = GlobalPosition + Vector3.Up * 0.55f - GlobalTransform.Basis.Z * 0.25f;
				if (EnFuego)
				{
					_gestor?.CrearPuffVfx(posMotor, Vector3.Up * 2.4f, 0.22f, 0.85f, 0.36f, new Color(1.0f, 0.44f, 0.08f, 0.92f), true);
				}
				Color colHumo = SaludPorcentaje < 0.30f ? new Color(0.14f, 0.14f, 0.16f, 0.78f) : new Color(0.55f, 0.55f, 0.58f, 0.52f);
				_gestor?.CrearPuffVfx(posMotor + Vector3.Up * 0.15f, Vector3.Up * 2.1f, 0.20f, 0.95f, 0.68f, colHumo, false);
			}
		}

		if (!Ocupada)
		{
			if (!Aplastada)
			{
				if (TumbadaEnSuelo || _velCaidaHoriz.LengthSquared() > 0.16f)
				{
					if (TumbadaEnSuelo && Mathf.Abs(_rollObjetivoCaida) < 0.35f)
					{
						_rollObjetivoCaida = Mathf.DegToRad(78.0f * (_rollCaida < 0.0f ? -1.0f : 1.0f));
					}
					_rollCaida = Mathf.Lerp(_rollCaida, _rollObjetivoCaida, dt * 8.5f);
					if (_pivoteInclinacion != null)
					{
						_pivoteInclinacion.Rotation = new Vector3(0.0f, 0.0f, _rollCaida);
					}
					SincronizarColisionCaida(_rollCaida);
					if (_pivoteCaballito != null)
					{
						_pivoteCaballito.Rotation = Vector3.Zero;
					}
					float spdSlide = _velCaidaHoriz.Length();
					if (spdSlide > 0.4f)
					{
						float rotR = (spdSlide * dt) / 0.37f;
						if (_ruedaDelantera != null) _ruedaDelantera.RotateX(rotR);
						if (_ruedaTrasera != null) _ruedaTrasera.RotateX(rotR);
						// Daño realista por arrastre sobre el asfalto
						RecibirDano(spdSlide * 0.65f * dt, GlobalPosition + Vector3.Up * 0.3f, Vector3.Up, TipoDanoMoto.Arrastre);
						if (spdSlide > 2.8f)
						{
							_acumChispasArrastre += dt;
							if (_acumChispasArrastre >= 0.11f)
							{
								_acumChispasArrastre = 0.0f;
								_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.22f, -_velCaidaHoriz.Normalized() * 2.5f + Vector3.Up * 1.4f, 0.14f, 0.48f, 0.24f, new Color(1.0f, 0.80f, 0.24f, 0.92f), true);
							}
						}
					}
					_velCaidaHoriz = _velCaidaHoriz.MoveToward(Vector3.Zero, 7.8f * dt);
				}
				else
				{
					_wobbleRoll = Mathf.MoveToward(_wobbleRoll, 0.0f, dt * 3.8f);
					_inclinacionActual = Mathf.Lerp(_inclinacionActual, Mathf.DegToRad(-8.0f), dt * 4.0f); // Apoyada en pata de cabra
					_pitchCaballito = Mathf.Lerp(_pitchCaballito, 0.0f, dt * 5.0f);
					if (_pivoteCaballito != null)
					{
						_pivoteCaballito.Rotation = new Vector3(_pitchCaballito, 0.0f, 0.0f);
					}
					if (_pivoteInclinacion != null)
					{
						_pivoteInclinacion.Rotation = new Vector3(0.0f, 0.0f, _inclinacionActual + _wobbleRoll);
					}
					SincronizarColisionCaida(0.0f);
				}
			}
			else
			{
				_velCaidaHoriz = _velCaidaHoriz.MoveToward(Vector3.Zero, 9.5f * dt);
			}

			_velocidadLineal = Mathf.MoveToward(_velocidadLineal, 0.0f, 22.0f * dt);

			Vector3 v = Velocity;
			if (!IsOnFloor()) v.Y -= _gravedad * dt;
			else v.Y = Mathf.Min(v.Y, 0.0f);

			if (_velCaidaHoriz.LengthSquared() > 0.04f)
			{
				v.X = _velCaidaHoriz.X;
				v.Z = _velCaidaHoriz.Z;
			}
			else
			{
				v.X = Mathf.MoveToward(v.X, 0.0f, 20.0f * dt);
				v.Z = Mathf.MoveToward(v.Z, 0.0f, 20.0f * dt);
			}

			// Verificar soporte bajo el centro incluso en motos tumbadas/destruidas que antes quedaron quietas sobre suelo que se abrió
			if (IsOnFloor() && v.LengthSquared() <= 0.001f && !_gravedadDespiertaForzada && (++_tickCheckSueloEstacionada & 7) == 0)
			{
				bool sinSoporte = _mundo != null && _mundo.EstaDentroDeAberturaSuelo(GlobalPosition.X, GlobalPosition.Z, 0.45f);
				if (!sinSoporte)
				{
					var sp = GetWorld3D()?.DirectSpaceState;
					if (sp != null)
					{
						var qS = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.42f, GlobalPosition + Vector3.Down * 0.55f);
						qS.CollisionMask = 1;
						qS.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
						if (sp.IntersectRay(qS).Count == 0) sinSoporte = true;
					}
				}
				if (sinSoporte)
				{
					_gravedadDespiertaForzada = true;
					v.Y = Mathf.Min(v.Y, -1.6f);
				}
			}

			Velocity = v;
			if (v.LengthSquared() > 0.001f || !IsOnFloor() || _gravedadDespiertaForzada)
			{
				// Al caer por una abertura, desactivar FloorSnap para que un borde no enganche la moto en el aire
				FloorSnapLength = _gravedadDespiertaForzada ? 0.0f : 0.65f;
				MoveAndSlide();
				if (IsOnFloor() && Mathf.Abs(Velocity.Y) < 0.3f)
				{
					_gravedadDespiertaForzada = false;
					FloorSnapLength = 0.65f;
				}
				if (TumbadaEnSuelo && !Destruida)
				{
					for (int ci = 0; ci < GetSlideCollisionCount(); ci++)
					{
						var col = GetSlideCollision(ci);
						Vector3 n = col.GetNormal();
						if (Mathf.Abs(n.Y) < 0.55f)
						{
							float vNorm = Mathf.Max(0.0f, -_velCaidaHoriz.Dot(n));
							if (vNorm > 3.5f)
							{
								_velCaidaHoriz = _velCaidaHoriz.Bounce(new Vector3(n.X, 0, n.Z).Normalized()) * 0.35f;
								RecibirDano(vNorm * 1.8f, col.GetPosition(), n, TipoDanoMoto.Choque);
							}
						}
					}
				}
			}

			// Atropello físico real si una moto descontrolada/tumbada rueda rápido contra el jugador a pie
			if (!Destruida && _cooldownAtropelloJugador <= 0.0f && _mundo != null)
			{
				float spd = new Vector2(Velocity.X, Velocity.Z).Length();
				if (spd >= 3.8f)
				{
					var jug = _mundo.GetNodeOrNull<Jugador>("Jugador");
					if (jug != null && GodotObject.IsInstanceValid(jug) && !jug.EstaMuerto && !jug.EnVehiculo && !jug.EnModoDron)
					{
						Vector3 diff = jug.GlobalPosition - GlobalPosition;
						if (Mathf.Abs(diff.Y) < 1.8f && (diff.X * diff.X + diff.Z * diff.Z) < 1.48f * 1.48f)
						{
							float dano = Mathf.Clamp(spd * 2.5f, 10.0f, 52.0f);
							Vector3 dirEmp = new Vector3(Velocity.X, 0.0f, Velocity.Z);
							dirEmp = dirEmp.LengthSquared() > 0.05f ? dirEmp.Normalized() : Vector3.Right;
							jug.RecibirAtropello(dano, GlobalPosition, dirEmp * Mathf.Clamp(spd * 0.85f, 4.0f, 14.0f) + Vector3.Up * 3.0f, "UNA MOTO SIN CONTROL");
							_cooldownAtropelloJugador = 1.20f;
						}
					}
				}
			}
		}
	}

	/// <summary>
	/// Termodinámica real de la motocicleta:
	/// - Cruzar o estacionar dentro de un incendio calienta el chasis, daña la moto (y al piloto si va encima),
	///   la prende en llamas y tras ~11.5s / 340°C hace explotar el tanque de gasolina.
	/// - Al salir del fuego, enfría por Ley de Enfriamiento de Newton (más rápido con velocidad del viento y lluvia).
	/// - Mientras sigue caliente (>= 85°C), desprende vapor/humo y quema al intentar subir o montarla.
	/// </summary>
	private void ActualizarTermicaIncendio(float dt)
	{
		if (Destruida || _gestor == null) return;

		float calor = _gestor.EvaluarCalorEnPunto(GlobalPosition + Vector3.Up * 0.55f, out Vector3 oriFuego, out string fuenteFuego, excluirMoto: this);
		float tempAmb = _mundo?.Clima?.TemperaturaC ?? 28.0f;

		if (calor > 0.08f)
		{
			_tiempoEnIncendio += dt * Mathf.Clamp(calor, 0.45f, 1.85f);
			TemperaturaChasis = Mathf.Min(480.0f, TemperaturaChasis + (34.0f * calor + 8.0f) * dt);

			// Daño mecánico progresivo al motor/cableado/neumáticos dentro de las llamas
			RecibirDano((11.5f + 16.5f * calor) * dt, GlobalPosition + Vector3.Up * 0.55f, Vector3.Up, TipoDanoMoto.Lanzallamas, desdeRed: false, origenAtacante: oriFuego);
			if (Destruida) return;

			if (!EnFuego && (TemperaturaChasis >= 175.0f || _tiempoEnIncendio >= 4.2f))
			{
				EnFuego = true;
			}

			// Si el piloto cruza el incendio montado en la moto, sufre quemaduras directas por radiación/llamas
			if (Ocupada && _piloto != null && GodotObject.IsInstanceValid(_piloto))
			{
				_piloto.AplicarCalorFuego(calor * 0.88f, dt, oriFuego, fuenteFuego);
			}

			// Explosión lógica del tanque de gasolina tras permanecer demasiado tiempo dentro del incendio
			if (_tiempoEnIncendio >= 11.5f || TemperaturaChasis >= 340.0f)
			{
				Vector3 posExp = GlobalPosition + Vector3.Up * 0.65f;
				ExplotarYDestruir(posExp, Vector3.Up * 6.0f, desdeRed: false, detonarTanqueCombustible: false);
				_gestor?.DetonarExplosion(posExp, radio: 7.8f, danoMax: 175.0f, fuerzaImpulso: 14.5f, GestorDestruccion.OrigenExplosion.Carro);
				return;
			}
		}
		else
		{
			_tiempoEnIncendio = Mathf.MoveToward(_tiempoEnIncendio, 0.0f, dt * 0.45f);
			if (EnFuego)
			{
				TemperaturaChasis = Mathf.Min(360.0f, TemperaturaChasis + 18.0f * dt);
			}
			else if (TemperaturaChasis > tempAmb)
			{
				float vientoVel = Mathf.Clamp(VelocidadActual * 0.48f, 0.0f, 13.0f);
				float lluviaBonus = (_mundo?.Clima?.IntensidadLluvia ?? 0.0f) * 14.0f;
				float tasa = 13.5f + vientoVel + lluviaBonus;
				TemperaturaChasis = Mathf.MoveToward(TemperaturaChasis, tempAmb, tasa * dt);
			}

			// Si el piloto sigue encima con chasis recalentado tras sacar la moto del fuego, sufre quemaduras leves
			if (Ocupada && _piloto != null && GodotObject.IsInstanceValid(_piloto) && TemperaturaChasis >= 92.0f)
			{
				_piloto.RecibirDanoQuemadura(5.5f * dt, GlobalPosition, "chasis ardiente de la moto", silencioso: true);
			}
		}

		// Vapor / humo chisporroteante visible mientras el metal sigue caliente (>= 85°C) para saber cuándo enfrió
		if (!EnFuego && TemperaturaChasis >= 85.0f)
		{
			_acumVaporCalor += dt;
			float lluvia = _mundo?.Clima?.IntensidadLluvia ?? 0.0f;
			float interv = lluvia > 0.25f ? 0.14f : 0.24f;
			if (_acumVaporCalor >= interv)
			{
				_acumVaporCalor = 0.0f;
				Vector3 posChasis = GlobalPosition + new Vector3((float)GD.RandRange(-0.22, 0.22), 0.72f, (float)GD.RandRange(-0.45, 0.45));
				float intensidadT = Mathf.Clamp((TemperaturaChasis - 85.0f) / 140.0f, 0.25f, 1.0f);
				Color colVapor = TemperaturaChasis >= 155.0f
					? new Color(0.92f, 0.86f, 0.80f, 0.52f * intensidadT)
					: new Color(0.84f, 0.88f, 0.92f, 0.36f * intensidadT);
				_gestor.CrearPuffVfx(posChasis, Vector3.Up * (1.4f + intensidadT), 0.14f, 0.62f, 0.55f, colVapor, false);
			}
		}
	}

	private void ActualizarLuces(bool frenando)
	{
		bool autoOn = !Aplastada && (_mundo?.Clima?.LucesAutomaticasActivas ?? false);
		LucesEncendidas = autoOn;
		var camAct = GetViewport()?.GetCamera3D();
		bool cerca = !_esMovil && camAct != null && camAct.GlobalPosition.DistanceSquaredTo(GlobalPosition) < 22.0f * 22.0f;

		if (_faroDelantero != null) _faroDelantero.Visible = autoOn && (Ocupada || cerca);
		int estadoFaro = autoOn ? 1 : 0;
		if (_estadoFaroAplicado != estadoFaro)
		{
			_estadoFaroAplicado = estadoFaro;
			if (_lenteFaro != null) _lenteFaro.MaterialOverride = autoOn ? _matFaroOn : _matFaroOff;
		}

		bool rojaActiva = autoOn || (Ocupada && frenando);
		if (_luzTrasera != null)
		{
			// En PC usa OmniLight3D real + halo; en Android el halo radial suave evita un 2do pase de luz por frame
			_luzTrasera.Visible = rojaActiva && Ocupada && !_esMovil;
			_luzTrasera.LightEnergy = (Ocupada && frenando) ? 3.2f : 1.8f;
		}
		if (_haloRojoSuelo != null) _haloRojoSuelo.Visible = rojaActiva;
		int estadoRojo = (Ocupada && frenando) ? 2 : (autoOn ? 1 : 0);
		if (_estadoRojoAplicado != estadoRojo)
		{
			_estadoRojoAplicado = estadoRojo;
			_matHaloRojo?.SetShaderParameter("intensidad", estadoRojo == 2 ? 1.15f : 0.68f);
			if (_lenteTrasera != null)
			{
				_lenteTrasera.MaterialOverride = estadoRojo == 2 ? _matRojaFreno : (estadoRojo == 1 ? _matRojaOn : _matRojaOff);
			}
		}
	}

	public bool RecibirDano(float danoBase, Vector3 puntoImpacto, Vector3 direccionOImpulso, TipoDanoMoto tipo, bool desdeRed = false, Vector3? origenAtacante = null)
	{
		if (Desintegrada) return true;
		if (Destruida)
		{
			// Chatarra ya tumbada/destruida: balas pesadas o explosiones la hacen chispear y eventualmente estallar en pedazos (NUNCA la levantan!)
			if (tipo == TipoDanoMoto.BalaPesada || tipo == TipoDanoMoto.Explosion || tipo == TipoDanoMoto.Lanzallamas || tipo == TipoDanoMoto.Motosierra)
			{
				_hpChatarra -= danoBase;
				if (_hpChatarra <= 0.0f)
				{
					VolarEnPedazosPorExplosivo(puntoImpacto, direccionOImpulso);
					return true;
				}
			}
			return true;
		}

		Vector3 localImpacto = ToLocal(puntoImpacto);
		bool enMotor = localImpacto.Y > 0.25f && localImpacto.Z < 0.35f;

		float danoFinal = tipo switch
		{
			TipoDanoMoto.BalaLigera => Mathf.Min(danoBase * (enMotor ? 0.85f : 0.62f), 20.0f),
			TipoDanoMoto.BalaCalibreMedio => Mathf.Min(danoBase * (enMotor ? 0.95f : 0.72f), 32.0f),
			TipoDanoMoto.BalaPesada => Mathf.Min(danoBase * (enMotor ? 1.0f : 0.75f), 55.0f),
			TipoDanoMoto.Motosierra => danoBase * 1.10f,
			TipoDanoMoto.Lanzallamas => danoBase * 1.20f,
			TipoDanoMoto.Explosion => danoBase * 1.25f,
			_ => danoBase
		};

		Salud = Mathf.Max(0.0f, Salud - danoFinal);

		bool esArmaFuego = tipo == TipoDanoMoto.BalaLigera || tipo == TipoDanoMoto.BalaCalibreMedio || tipo == TipoDanoMoto.BalaPesada;
		if (esArmaFuego || tipo == TipoDanoMoto.Explosion || tipo == TipoDanoMoto.Lanzallamas || tipo == TipoDanoMoto.Motosierra)
		{
			Vector3 src = origenAtacante ?? (direccionOImpulso.LengthSquared() > 0.01f
				? puntoImpacto - direccionOImpulso.Normalized() * 16.0f
				: puntoImpacto);
			MotoImpactada?.Invoke(src, tipo, danoFinal);

			// Reacción física visible en cada disparo/impacto: sacudida, deslizamiento en suelo o derribo desde pata de cabra
			Vector3 dirHoriz = new Vector3(direccionOImpulso.X, 0.0f, direccionOImpulso.Z);
			if (dirHoriz.LengthSquared() > 0.001f) dirHoriz = dirHoriz.Normalized();
			else dirHoriz = GlobalTransform.Basis.X;

			float ladoImp = GlobalTransform.Basis.X.Dot(dirHoriz) >= 0.0f ? 1.0f : -1.0f;
			if (!Ocupada && Salud > 0.0f)
			{
				if (TumbadaEnSuelo)
				{
					// Ya tumbada en el piso: se sacude/desliza un poco por el impacto pero JAMÁS se levanta
					float empujeSuelo = tipo == TipoDanoMoto.BalaPesada ? 2.4f : (tipo == TipoDanoMoto.BalaCalibreMedio ? 1.4f : 0.75f);
					_velCaidaHoriz += dirHoriz * empujeSuelo;
				}
				else
				{
					_wobbleRoll = Mathf.Clamp(_wobbleRoll + ladoImp * (tipo == TipoDanoMoto.BalaPesada ? 0.28f : 0.14f), -0.45f, 0.45f);
					if (tipo == TipoDanoMoto.BalaPesada || tipo == TipoDanoMoto.BalaCalibreMedio || Salud <= SaludMaxima * 0.62f)
					{
						TumbarYRodarPorSuelo(dirHoriz * (tipo == TipoDanoMoto.BalaPesada ? 3.8f : 2.1f) + Vector3.Up * 0.6f, ladoImp);
					}
				}
			}
			else if (Ocupada && esArmaFuego)
			{
				_wobbleRoll = Mathf.Clamp(_wobbleRoll + ladoImp * (tipo == TipoDanoMoto.BalaPesada ? 0.18f : 0.08f), -0.35f, 0.35f);
			}

			// Humo/vapor visible de impacto desde el primer daño real
			if (Salud < SaludMaxima * 0.85f && _gestor != null)
			{
				_gestor.CrearPuffVfx(puntoImpacto + Vector3.Up * 0.12f, Vector3.Up * 1.8f + dirHoriz * 0.8f, 0.14f, 0.56f, 0.38f, new Color(0.45f, 0.45f, 0.48f, 0.52f), false);
			}
		}

		// Realismo: balas estándar perforan/apagan el motor y tumban la moto sin hacerla explotar de 1 tiro;
		// solo llamas, explosiones o disparos pesados AP/API con baja probabilidad inician incendio progresivo.
		if (Salud > 0.0f && ((tipo == TipoDanoMoto.Lanzallamas && (Salud < SaludMaxima * 0.78f || GD.Randf() < 0.38f)) ||
							 (Salud <= SaludMaxima * 0.32f && (tipo == TipoDanoMoto.Explosion || tipo == TipoDanoMoto.Choque || tipo == TipoDanoMoto.Motosierra)) ||
							 (Salud <= SaludMaxima * 0.25f && tipo == TipoDanoMoto.BalaPesada && GD.Randf() < 0.16f)))
		{
			EnFuego = true;
		}

		// Explosiones fuertes hacen volar/rodar la moto y eyectan al piloto
		if (tipo == TipoDanoMoto.Explosion && danoFinal > 45.0f && Salud > 0.0f)
		{
			Vector3 imp = direccionOImpulso.LengthSquared() > 0.1f ? direccionOImpulso : (GlobalPosition - puntoImpacto).Normalized() * 9.0f;
			if (Ocupada && _piloto != null)
			{
				var pilotoRef = _piloto;
				pilotoRef.SalirDeMoto(porDerriboOChoque: true);
				pilotoRef.EyectorPorChoque(imp * 0.75f + Vector3.Up * 4.5f, Mathf.Clamp(danoFinal * 0.35f, 10.0f, 45.0f), "¡ONDA EXPANSIVA DERRIBÓ TU MOTO!");
			}
			TumbarYRodarPorSuelo(imp + Vector3.Up * 2.2f, GD.Randf() > 0.5f ? 1.0f : -1.0f);
		}

		// Si un arma pega en la parte alta con piloto encima, salpica daño al piloto
		if (Ocupada && _piloto != null &&
			(tipo == TipoDanoMoto.BalaLigera || tipo == TipoDanoMoto.BalaCalibreMedio || tipo == TipoDanoMoto.BalaPesada || tipo == TipoDanoMoto.Lanzallamas || tipo == TipoDanoMoto.Motosierra))
		{
			_piloto.AplicarSacudida(Mathf.Clamp(danoFinal * 0.01f, 0.08f, 0.35f));
			if (localImpacto.Y > 0.85f)
			{
				float frac = tipo == TipoDanoMoto.Lanzallamas ? 0.45f : 0.25f;
				_piloto.RecibirDano(danoFinal * frac, puntoImpacto);
			}
		}

		if (Salud <= 0.0f)
		{
			// Realismo: balas estándar inutilizan/tumban la moto sin detonar el tanque de combustible;
			// solo explosivos, lanzallamas o fuego ya encendido generan bola de fuego.
			bool detonarTanque = tipo == TipoDanoMoto.Lanzallamas || tipo == TipoDanoMoto.Choque || EnFuego;
			if (!detonarTanque && esArmaFuego && tipo == TipoDanoMoto.BalaPesada && GD.Randf() < 0.16f)
			{
				EnFuego = true;
			}
			ExplotarYDestruir(puntoImpacto, direccionOImpulso, desdeRed, detonarTanqueCombustible: detonarTanque);
			return true;
		}

		if (!desdeRed) SincronizarRedInmediato();
		return false;
	}

	public void TumbarYRodarPorSuelo(Vector3 velocidadInicial, float ladoSign = 1.0f)
	{
		if (Destruida) return;
		TumbadaEnSuelo = true;
		_velocidadLineal = 0.0f;
		_velCaidaHoriz = new Vector3(velocidadInicial.X, 0.0f, velocidadInicial.Z);
		_rollObjetivoCaida = Mathf.DegToRad(78.0f * (ladoSign >= 0.0f ? 1.0f : -1.0f));
		Velocity = new Vector3(velocidadInicial.X, Mathf.Max(Velocity.Y, velocidadInicial.Y), velocidadInicial.Z);
		SincronizarRedInmediato();
	}

	public void ExplotarYDestruir(Vector3 punto, Vector3 impulsoDir, bool desdeRed = false, bool detonarTanqueCombustible = true)
	{
		if (Aplastada) return;
		Aplastada = true;
		Salud = 0.0f;
		EnFuego = true;
		TumbadaEnSuelo = true;
		_velocidadLineal = 0.0f;

		if (Ocupada && _piloto != null)
		{
			Vector3 empuje = impulsoDir.LengthSquared() > 0.05f ? new Vector3(impulsoDir.X, 0.0f, impulsoDir.Z).Normalized() : GlobalTransform.Basis.X;
			var pilotoRef = _piloto;
			pilotoRef.SalirDeMoto(porDerriboOChoque: true);
			pilotoRef.EyectorPorChoque(empuje * 8.5f + Vector3.Up * 6.0f, 65.0f, "¡TU MOTO EXPLOTÓ!");
		}

		_velCaidaHoriz = new Vector3(impulsoDir.X, 0.0f, impulsoDir.Z);
		if (_velCaidaHoriz.Length() > 10.0f) _velCaidaHoriz = _velCaidaHoriz.Normalized() * 10.0f;

		float ladoFinal = Mathf.Abs(_rollCaida) > 0.25f
			? Mathf.Sign(_rollCaida)
			: (Mathf.Abs(_rollObjetivoCaida) > 0.25f ? Mathf.Sign(_rollObjetivoCaida) : 1.0f);
		float rollDest = Mathf.DegToRad(80.0f * ladoFinal);
		_rollCaida = rollDest;
		_rollObjetivoCaida = rollDest;
		if (_pivoteInclinacion != null) _pivoteInclinacion.Rotation = Vector3.Zero;
		if (_pivoteCaballito != null) _pivoteCaballito.Rotation = Vector3.Zero;
		if (_cuerpoVisual != null)
		{
			_cuerpoVisual.Rotation = new Vector3(0.0f, 0.0f, rollDest);
		}
		SincronizarColisionCaida(rollDest);
		if (_faroDelantero != null) _faroDelantero.Visible = false;
		if (_luzTrasera != null) _luzTrasera.Visible = false;
		if (_haloRojoSuelo != null) _haloRojoSuelo.Visible = false;
		if (_lenteFaro != null) _lenteFaro.MaterialOverride = _matFaroOff;
		if (_lenteTrasera != null) _lenteTrasera.MaterialOverride = _matRojaOff;

		_gestor?.Audio?.ReproducirAplastamientoTanque(GlobalPosition);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.50f, Vector3.Up * 3.0f, 0.45f, 2.1f, 0.55f, new Color(1.0f, 0.58f, 0.14f, 0.96f), true);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.70f, Vector3.Up * 3.6f, 0.65f, 2.8f, 1.15f, new Color(0.14f, 0.14f, 0.16f, 0.80f), false);
		_gestor?.RegistrarZonaFuego(GlobalPosition + Vector3.Up * 0.35f, radio: 3.1f, duracion: 26.0f, intensidad: 1.20f, fuente: "moto incendiada");
		if (detonarTanqueCombustible && !desdeRed)
		{
			_gestor?.DetonarExplosion(GlobalPosition + Vector3.Up * 0.55f, radio: 5.8f, danoMax: 135.0f, fuerzaImpulso: 11.5f, GestorDestruccion.OrigenExplosion.Carro);
		}

		bool enRed = RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo;
		if (!desdeRed)
		{
			_combate?.MostrarAlerta(enRed
				? "¡MOTO DESTRUIDA! Sin respawn — quítale una moto a otro jugador"
				: "¡MOTO DESTRUIDA! (Pulsa [Y] / MOTO para pedir otra)", 3.5f);
			SincronizarRedInmediato();
		}

		MotoDestruida?.Invoke(this);
		TelemetriaLive.Info("MOTO", $"Moto destruida en ({GlobalPosition.X:F1},{GlobalPosition.Z:F1})");
	}

	/// <summary>
	/// Voladura total en pedazos por RPG, ATGM, C4, granada o cañonazo de tanque (tanto intacta como ya destruida).
	/// </summary>
	public void VolarEnPedazosPorExplosivo(Vector3 punto, Vector3 impulsoDir)
	{
		if (Desintegrada) return;
		if (!Destruida)
		{
			ExplotarYDestruir(punto, impulsoDir, desdeRed: false, detonarTanqueCombustible: false);
		}
		Desintegrada = true;
		CollisionLayer = 0;
		CollisionMask = 0;
		if (_cuerpoVisual != null && IsInstanceValid(_cuerpoVisual))
		{
			_cuerpoVisual.Visible = false;
		}
		Vector3 epi = GlobalPosition + Vector3.Up * 0.55f;
		_gestor?.CrearEscombrosExplosionCarro(epi, new Color(0.86f, 0.16f, 0.14f), esAutobus: false, voladuraTotal: false);
		_gestor?.CrearOndaChoqueHorizontal(GlobalPosition + Vector3.Up * 0.35f, 7.5f, 0.32f);
		_gestor?.CrearFlashLuzTemporal(epi + Vector3.Up * 0.6f, 16.0f, 8.5f, 0.28f);
	}

	/// <summary>
	/// Golpe cuerpo a cuerpo (cuchillo o palanca):
	/// - Cuchillo: jamás incendia ni hace explotar la moto (solo golpea/raya).
	/// - Palanca: abolla y tumba tras varios golpes fuertes, inutilizando la moto sin explosión de bomba.
	/// </summary>
	public bool RecibirGolpeMelee(bool esPalanca, Vector3 puntoImpacto, Vector3 impulsoDir, GestorDestruccion gestor)
	{
		if (Destruida || Desintegrada) return true;
		_gestor = gestor ?? _gestor;

		if (!esPalanca)
		{
			// Cuchillo táctico: raja cauchos/asiento/mangueras y sacude la moto con daño moderado real
			Salud = Mathf.Max(0.0f, Salud - 14.0f);
			if (!Ocupada && !TumbadaEnSuelo)
			{
				_wobbleRoll = Mathf.Clamp(_wobbleRoll + (GD.Randf() > 0.5f ? 0.16f : -0.16f), -0.40f, 0.40f);
			}
			if (Salud <= 0.0f)
			{
				ExplotarYDestruir(puntoImpacto, impulsoDir, desdeRed: false, detonarTanqueCombustible: false);
				return true;
			}
			SincronizarRedInmediato();
			return false;
		}

		Salud = Mathf.Max(0.0f, Salud - 38.0f);
		float ladoGolpe = GlobalTransform.Basis.X.Dot(impulsoDir) >= 0.0f ? 1.0f : -1.0f;
		if (Salud <= SaludMaxima * 0.65f && !TumbadaEnSuelo)
		{
			TumbadaEnSuelo = true;
			_rollObjetivoCaida = Mathf.DegToRad(78.0f * ladoGolpe);
			_velCaidaHoriz = new Vector3(impulsoDir.X, 0.0f, impulsoDir.Z).LimitLength(2.6f);
			_velocidadLineal *= 0.25f;
			if (Ocupada && _piloto != null)
			{
				Vector3 dirEject = (impulsoDir.LengthSquared() > 0.01f ? impulsoDir.Normalized() : GlobalTransform.Basis.X);
				var pRef = _piloto;
				pRef.SalirDeMoto(porDerriboOChoque: true);
				pRef.EyectorPorChoque(dirEject * 3.8f + Vector3.Up * 2.0f, 12.0f, "¡TE TUMBARON DE LA MOTO!");
			}
		}

		if (Salud <= 0.0f)
		{
			ExplotarYDestruir(puntoImpacto, impulsoDir, desdeRed: false, detonarTanqueCombustible: false);
			return true;
		}
		SincronizarRedInmediato();
		return false;
	}

	/// <summary>
	/// Realismo físico: cuando un tanque blindado T-72/T-90 pasa por encima de la moto, la aplasta al instante.
	/// </summary>
	public void SerAplastadaPorTanque(Vector3 posTanque, Vector3 dirTanque)
	{
		if (Aplastada) return;
		Aplastada = true;
		Salud = 0.0f;
		EnFuego = false;
		TumbadaEnSuelo = true;
		_velocidadLineal = 0.0f;

		if (Ocupada && _piloto != null)
		{
			Vector3 empuje = (GlobalPosition - posTanque);
			empuje.Y = 0.0f;
			if (empuje.LengthSquared() < 0.05f) empuje = GlobalTransform.Basis.X;
			empuje = empuje.Normalized();
			var pilotoRef = _piloto;
			pilotoRef.SalirDeMoto(porDerriboOChoque: true);
			pilotoRef.EyectorPorChoque(empuje * 6.5f + Vector3.Up * 3.5f, 75.0f, "¡TANQUE APLASTÓ LA MOTOCICLETA!");
		}

		float ladoApl = Mathf.Abs(_rollCaida) > 0.25f ? Mathf.Sign(_rollCaida) : 1.0f;
		float rollApl = Mathf.DegToRad(82.0f * ladoApl);
		_rollCaida = rollApl;
		_rollObjetivoCaida = rollApl;
		if (_pivoteInclinacion != null) _pivoteInclinacion.Rotation = Vector3.Zero;
		if (_pivoteCaballito != null) _pivoteCaballito.Rotation = Vector3.Zero;
		if (_cuerpoVisual != null)
		{
			_cuerpoVisual.Scale = new Vector3(1.24f, 0.22f, 1.08f);
			_cuerpoVisual.Rotation = new Vector3(0.0f, 0.0f, rollApl);
		}
		SincronizarColisionCaida(rollApl);
		if (_faroDelantero != null) _faroDelantero.Visible = false;
		if (_luzTrasera != null) _luzTrasera.Visible = false;
		if (_haloRojoSuelo != null) _haloRojoSuelo.Visible = false;

		_gestor?.Audio?.ReproducirAplastamientoTanque(GlobalPosition);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.45f, Vector3.Up * 2.2f, 0.35f, 1.65f, 0.45f, new Color(1.0f, 0.65f, 0.16f, 0.94f), true);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.65f, Vector3.Up * 2.8f, 0.55f, 2.4f, 0.95f, new Color(0.16f, 0.16f, 0.18f, 0.72f), false);

		bool enRed = RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo;
		_combate?.MostrarAlerta(enRed
			? "¡TANQUE APLASTÓ LA MOTO! Sin respawn — quítale una moto a otro jugador"
			: "¡TANQUE APLASTÓ MOTOCICLETA! (Pulsa [Y] / MOTO para pedir otra)", 3.2f);
		SincronizarRedInmediato();
		MotoDestruida?.Invoke(this);
		TelemetriaLive.Info("MOTO", $"Moto aplastada por tanque en ({GlobalPosition.X:F1},{GlobalPosition.Z:F1})");
	}

	/// <summary>
	/// Servicio completo en Clínica del Rin: cambia cauchos, endereza rines, repara chasis/motor al 100%,
	/// apaga llamas y enfría el metal a temperatura ambiente.
	/// </summary>
	public void RepararEnTaller()
	{
		if (Aplastada) return;
		Salud = SaludMaxima;
		EnFuego = false;
		TumbadaEnSuelo = false;
		_rollCaida = 0.0f;
		_rollObjetivoCaida = 0.0f;
		_hpChatarra = 110.0f;
		SincronizarColisionCaida(0.0f);
		TemperaturaChasis = _mundo?.Clima?.TemperaturaC ?? 28.0f;
		_tiempoEnIncendio = 0.0f;
		_velDerrapeLateral = 0.0f;
		_coleoYaw = 0.0f;
		SincronizarRedInmediato();
	}

	public void RestaurarMoto()
	{
		Aplastada = false;
		EnFuego = false;
		TumbadaEnSuelo = false;
		_hpChatarra = 110.0f;
		TemperaturaChasis = 28.0f;
		_tiempoEnIncendio = 0.0f;
		_velDerrapeLateral = 0.0f;
		_coleoYaw = 0.0f;
		_velCaidaHoriz = Vector3.Zero;
		_rollCaida = 0.0f;
		_rollObjetivoCaida = 0.0f;
		SincronizarColisionCaida(0.0f);
		Salud = SaludMaxima;
		_velocidadLineal = 0.0f;
		if (_pivoteInclinacion != null) _pivoteInclinacion.Rotation = Vector3.Zero;
		if (_pivoteCaballito != null) _pivoteCaballito.Rotation = Vector3.Zero;
		if (_cuerpoVisual != null)
		{
			_cuerpoVisual.Scale = Vector3.One;
			_cuerpoVisual.Rotation = Vector3.Zero;
		}
	}

	private bool MoverConSubidaEscalon(Vector3 dirHoriz, float velLin, float dt, float maxAlturaEscalon)
	{
		Vector3 posAntes = GlobalPosition;
		Vector3 velHorizPre = new Vector3(Velocity.X, 0.0f, Velocity.Z);
		float prevVelY = _prevVelY;
		bool estabaEnAire = !IsOnFloor();
		MoveAndSlide();
		_prevVelY = Velocity.Y;

		// 1. Aterrizaje brusco o bache vertical pronunciado
		if (estabaEnAire && IsOnFloor() && prevVelY < -6.0f)
		{
			float impactoVert = -prevVelY;
			_suspPitch = Mathf.Clamp(impactoVert * 0.028f, 0.08f, 0.34f);
			_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * Mathf.Clamp(impactoVert * 0.015f, 0.04f, 0.24f);
			_piloto?.AplicarSacudida(Mathf.Clamp(impactoVert * 0.03f, 0.12f, 0.55f));
			if (impactoVert >= 9.5f)
			{
				float danoBache = Mathf.Clamp((impactoVert - 8.5f) * 3.0f, 6.0f, 36.0f);
				RecibirDano(danoBache, GlobalPosition, Vector3.Down, TipoDanoMoto.Bache);
				if (impactoVert >= 16.5f && Ocupada && _piloto != null)
				{
					var pilotoRef = _piloto;
					Vector3 emp = velHorizPre * 0.72f + Vector3.Up * 4.8f;
					pilotoRef.SalirDeMoto(porDerriboOChoque: true);
					TumbarYRodarPorSuelo(velHorizPre * 0.75f + Vector3.Up * 1.6f, GD.Randf() > 0.5f ? 1f : -1f);
					pilotoRef.EyectorPorChoque(emp, 32.0f, "¡GOLPE EXTREMO DE SUSPENSIÓN! Piloto despedido");
					return true;
				}
			}
		}

		float deltaY = GlobalPosition.Y - posAntes.Y;
		if (Mathf.Abs(deltaY) > 0.16f && Mathf.Abs(velLin) > 12.0f && _cooldownBache <= 0.0f)
		{
			_cooldownBache = 0.25f;
			_suspPitch = Mathf.Clamp(-deltaY * 0.65f, -0.25f, 0.25f);
			_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * 0.14f;
			_piloto?.AplicarSacudida(0.18f);
			if (Mathf.Abs(velLin) > 22.0f)
			{
				RecibirDano(Mathf.Clamp(Mathf.Abs(velLin) * 0.35f, 5.0f, 16.0f), GlobalPosition, Vector3.Up, TipoDanoMoto.Bache);
			}
		}

		// 2. Embestir corotos, puertas, vidrios y estorbos/escombros físicos en la vía
		if (Mathf.Abs(velLin) > 3.5f)
		{
			for (int ci = 0; ci < GetSlideCollisionCount(); ci++)
			{
				var cs = GetSlideCollision(ci);
				var colN = cs.GetCollider() as Node;
				if (colN is VehiculoUrbano vehSlide)
				{
					if (_cooldownImpactoChoque <= 0.0f)
					{
						Vector3 velVehH = new Vector3(vehSlide.LinearVelocity.X, 0.0f, vehSlide.LinearVelocity.Z);
						Vector3 nSlide = cs.GetNormal();
						nSlide.Y = 0.0f;
						if (nSlide.LengthSquared() < 0.001f)
						{
							nSlide = GlobalPosition - vehSlide.GlobalPosition;
							nSlide.Y = 0.0f;
						}
						nSlide = nSlide.LengthSquared() > 0.001f ? nSlide.Normalized() : -dirHoriz;
						Vector3 vRel = velHorizPre - velVehH;
						float vImpactoRel = Mathf.Max(-vRel.Dot(nSlide), vRel.Length() * 0.65f);
						if (vImpactoRel >= 3.8f)
						{
							if (RecibirImpactoVehiculo(vehSlide, cs.GetPosition(), nSlide, vImpactoRel))
							{
								return true;
							}
						}
					}
					continue;
				}
				if (colN is CorotoReactivo cor)
				{
					cor.RecibirImpacto(Mathf.Abs(velLin) * 1.1f, cs.GetPosition(), dirHoriz * Mathf.Sign(velLin), _gestor);
					if (Mathf.Abs(velLin) > 9.0f && _cooldownBache <= 0.0f)
					{
						_cooldownBache = 0.22f;
						_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * 0.18f;
						_velocidadLineal *= 0.88f;
						RecibirDano(Mathf.Clamp(Mathf.Abs(velLin) * 0.40f, 3.0f, 14.0f), cs.GetPosition(), cs.GetNormal(), TipoDanoMoto.Bache);
					}
				}
				else if (colN is RigidBody3D rb)
				{
					rb.Freeze = false;
					rb.ApplyCentralImpulse((dirHoriz * Mathf.Sign(velLin) + Vector3.Up * 0.35f).Normalized() * Mathf.Clamp(Mathf.Abs(velLin) * 1.2f, 5.0f, 40.0f) * Mathf.Min(rb.Mass, 35.0f) * 0.35f);
					if (Mathf.Abs(velLin) > 5.0f && _cooldownBache <= 0.0f)
					{
						_cooldownBache = 0.28f;
						float speedAbs = Mathf.Abs(velLin);
						_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * Mathf.Clamp(speedAbs * 0.012f, 0.10f, 0.35f);
						_velocidadLineal *= 0.82f;
						_piloto?.AplicarSacudida(0.24f);
						RecibirDano(Mathf.Clamp(speedAbs * 0.55f, 4.0f, 24.0f), cs.GetPosition(), cs.GetNormal(), TipoDanoMoto.Bache);
						if (rb.Mass > 25.0f && speedAbs > 24.0f && Ocupada && _piloto != null)
						{
							var pilotoRef = _piloto;
							Vector3 emp = velHorizPre * 0.68f + Vector3.Up * 5.2f;
							pilotoRef.SalirDeMoto(porDerriboOChoque: true);
							TumbarYRodarPorSuelo(velHorizPre * 0.65f + Vector3.Up * 1.8f, GD.Randf() > 0.5f ? 1f : -1f);
							pilotoRef.EyectorPorChoque(emp, 36.0f, "¡TROPIEZO VIOLENTO CON ESCOMBRO! Piloto despedido");
							return true;
						}
					}
				}
				else if (colN is VidrioRompible vid)
				{
					vid.Romper(cs.GetPosition(), dirHoriz * Mathf.Sign(velLin), _gestor);
				}
				else
				{
					var pu = PuertaInteractiva.ResolverDesdeCollider(colN);
					if (pu != null && Mathf.Abs(velLin) > 8.0f)
					{
						pu.RecibirDano(Mathf.Abs(velLin) * 3.2f, cs.GetPosition(), dirHoriz * Mathf.Sign(velLin) * 10.0f, _gestor);
					}
				}
			}
		}

		// 3. Choques físicos reales contra árboles, carros, edificios, muros, postes y vehículos
		if (Mathf.Abs(velLin) > 5.2f && _cooldownImpactoChoque <= 0.0f)
		{
			for (int i = 0; i < GetSlideCollisionCount(); i++)
			{
				var col = GetSlideCollision(i);
				Vector3 normal = col.GetNormal();
				if (Mathf.Abs(normal.Y) >= 0.58f) continue;

				Node nodeCol = col.GetCollider() as Node;
				if (nodeCol == null) continue;
				if (nodeCol is VehiculoUrbano) continue; // Ya resuelto con velocidad relativa real en RecibirImpactoVehiculo
				if (nodeCol.HasMeta("is_road_surface") || nodeCol is VidrioRompible || nodeCol is CorotoReactivo ||
					nodeCol is RigidBody3D || nodeCol is EnemigoIA || PuertaInteractiva.ResolverDesdeCollider(nodeCol) != null)
				{
					continue;
				}

				float vImpacto = Mathf.Max(0.0f, -velHorizPre.Dot(normal));
				if (vImpacto < 6.0f) continue;

				Vector3 hp = col.GetPosition();

				// Regla especial Árboles (25% derriba el árbol, 75% pierde moto/piloto con física proporcional)
				if (nodeCol.HasMeta("is_arboles_ambient") && _cooldownChoqueArbol <= 0.0f)
				{
					_cooldownChoqueArbol = 0.65f;
					_cooldownImpactoChoque = 0.45f;
					if (GD.Randf() < 0.25f)
					{
						_mundo?.Ambientacion?.DanarArbolEnPunto(hp, 140.0f, _gestor);
						_velocidadLineal *= 0.52f;
						_piloto?.AplicarSacudida(0.32f);
						_gestor?.Audio?.ReproducirAplastamientoTanque(GlobalPosition);
						_combate?.MostrarAlerta("¡IMPACTO CONTRA ÁRBOL (25%) — ÁRBOL DERRIBADO!", 2.4f);
						return false;
					}
				}

				_cooldownImpactoChoque = 0.45f;

				if (nodeCol.HasMeta("is_carros_ambient"))
				{
					_mundo?.Ambientacion?.DanarCarroEnPunto(hp, vImpacto * 2.5f, _gestor);
				}

				_gestor?.Audio?.ReproducirAplastamientoTanque(GlobalPosition);
				_gestor?.CrearPuffVfx(hp + Vector3.Up * 0.5f, normal * 2.5f + Vector3.Up * 1.4f, 0.26f, 1.15f, 0.40f, new Color(1.0f, 0.78f, 0.34f, 0.88f), true);

				if (vImpacto < 14.5f)
				{
					// Choque moderado: daña moto y sacude/raspa al piloto sin botarlo
					float danoMoto = Mathf.Clamp((vImpacto - 4.8f) * 3.1f, 6.0f, 34.0f);
					float danoPil = Mathf.Clamp((vImpacto - 5.5f) * 1.4f, 3.0f, 16.0f);
					_velocidadLineal = -Mathf.Sign(velLin) * Mathf.Clamp(vImpacto * 0.22f, 1.5f, 4.0f);
					_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * 0.28f;
					_piloto?.AplicarSacudida(0.42f);
					_piloto?.RecibirDano(danoPil, hp);
					RecibirDano(danoMoto, hp, normal, TipoDanoMoto.Choque);
					return Destruida;
				}
				else
				{
					// Choque violento (> 52 km/h): energía cinética real, eyección proporcional y moto rodando
					float danoMoto = Mathf.Clamp(34.0f + (vImpacto - 14.5f) * 4.2f, 34.0f, 160.0f);
					float danoPil = Mathf.Clamp(16.0f + (vImpacto - 13.0f) * 2.5f, 16.0f, 84.0f);
					Vector3 velTang = velHorizPre - normal * velHorizPre.Dot(normal);
					Vector3 dirVuelo = (velTang * 0.60f + normal * Mathf.Clamp(vImpacto * 0.28f, 3.5f, 9.0f));
					dirVuelo.Y = Mathf.Clamp(vImpacto * 0.26f, 3.8f, 10.5f);
					if (dirVuelo.Length() > 24.0f) dirVuelo = dirVuelo.Normalized() * 24.0f;

					float lado = GlobalTransform.Basis.X.Dot(normal) >= 0.0f ? 1.0f : -1.0f;
					Vector3 velMotoRodar = velTang * 0.55f + normal * 3.5f + Vector3.Up * 1.8f;
					int kmhChoque = Mathf.RoundToInt(vImpacto * 3.6f);

					if (Ocupada && _piloto != null)
					{
						var pilotoRef = _piloto;
						pilotoRef.SalirDeMoto(porDerriboOChoque: true);
						bool exploto = RecibirDano(danoMoto, hp, normal, TipoDanoMoto.Choque);
						if (!exploto) TumbarYRodarPorSuelo(velMotoRodar, lado);
						pilotoRef.EyectorPorChoque(dirVuelo, danoPil, $"¡IMPACTO A {kmhChoque} KM/H! Piloto despedido");
						return true;
					}
					else
					{
						bool exploto = RecibirDano(danoMoto, hp, normal, TipoDanoMoto.Choque);
						if (!exploto) TumbarYRodarPorSuelo(velMotoRodar, lado);
						return false;
					}
				}
			}
		}

		if (Mathf.Abs(velLin) < 0.4f) return false;
		Vector3 avanceReal = GlobalPosition - posAntes;
		avanceReal.Y = 0.0f;
		float esperado = Mathf.Abs(velLin) * dt;
		if (esperado < 0.01f || avanceReal.Length() >= esperado * 0.72f) return false;

		bool tocoCalleOEscalon = false;
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var col = GetSlideCollision(i);
			if (col.GetCollider() is Node n && n.HasMeta("is_road_surface"))
			{
				tocoCalleOEscalon = true;
				break;
			}
			if (Mathf.Abs(col.GetNormal().Y) < 0.6f) tocoCalleOEscalon = true;
		}
		if (!tocoCalleOEscalon) return false;

		Vector3 pasoHoriz = dirHoriz * Mathf.Sign(velLin) * Mathf.Max(esperado, 0.35f);
		foreach (float h in new[] { 0.40f, maxAlturaEscalon })
		{
			Transform3D tArriba = GlobalTransform;
			tArriba.Origin = posAntes + Vector3.Up * h;
			if (!TestMove(tArriba, pasoHoriz))
			{
				Vector3 posSobre = tArriba.Origin + pasoHoriz;
				var space = GetWorld3D().DirectSpaceState;
				var q = PhysicsRayQueryParameters3D.Create(posSobre + Vector3.Up * 0.3f, posSobre + Vector3.Down * (h + 0.7f));
				q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
				var hit = space.IntersectRay(q);
				if (hit.Count > 0)
				{
					Vector3 hp = hit["position"].AsVector3();
					if (hp.Y - posAntes.Y <= maxAlturaEscalon + 0.15f)
					{
						GlobalPosition = new Vector3(posSobre.X, hp.Y + 0.04f, posSobre.Z);
						return false;
					}
				}
			}
		}
		return false;
	}

	private bool VerificarChoqueConVehiculosUrbanos()
	{
		if (Destruida || _mundo?.Vehiculos == null) return false;
		var vehs = _mundo.Vehiculos.ObtenerVehiculosActivos();
		if (vehs == null || vehs.Count == 0) return false;

		Vector3 velMotoH = new Vector3(Velocity.X, 0.0f, Velocity.Z);
		for (int i = 0; i < vehs.Count; i++)
		{
			var v = vehs[i];
			if (v == null || !IsInstanceValid(v) || v.Destruido) continue;
			float radioBroad = (v.Spec.Dim.Z * 0.5f) + 2.2f;
			Vector3 dPos = GlobalPosition - v.GlobalPosition;
			if (dPos.X * dPos.X + dPos.Z * dPos.Z > radioBroad * radioBroad) continue;
			if (Mathf.Abs(dPos.Y) > v.Spec.Dim.Y + 1.2f) continue;

			Vector3 localMoto = v.GlobalTransform.AffineInverse() * (GlobalPosition + Vector3.Up * 0.55f);
			float limX = v.Spec.Dim.X * 0.5f + 0.48f;
			float limZ = v.Spec.Dim.Z * 0.5f + 0.92f;
			if (Mathf.Abs(localMoto.X) <= limX && Mathf.Abs(localMoto.Z) <= limZ && localMoto.Y >= -0.5f && localMoto.Y <= v.Spec.Dim.Y + 0.8f)
			{
				Vector3 velVehH = new Vector3(v.LinearVelocity.X, 0.0f, v.LinearVelocity.Z);
				Vector3 normal = dPos;
				normal.Y = 0.0f;
				normal = normal.LengthSquared() > 0.001f ? normal.Normalized() : -GlobalTransform.Basis.Z;
				Vector3 vRel = velMotoH - velVehH;
				float vCierre = -vRel.Dot(normal);
				float vImpacto = Mathf.Max(vCierre, vRel.Length() * 0.72f);
				if (vImpacto >= 3.8f)
				{
					return RecibirImpactoVehiculo(v, (GlobalPosition + v.GlobalPosition) * 0.5f + Vector3.Up * 0.6f, normal, vImpacto);
				}
			}
		}
		return false;
	}

	/// <summary>
	/// Resuelve un choque físico real entre esta motocicleta y un VehiculoUrbano (carro o autobús),
	/// usando la velocidad relativa real de ambos vehículos (ej. moto 30 km/h + carro de frente 35 km/h = 65 km/h).
	/// </summary>
	public bool RecibirImpactoVehiculo(VehiculoUrbano veh, Vector3 puntoImpacto, Vector3 normalDesdeVeh, float vRelImpacto)
	{
		if (Destruida || veh == null || !IsInstanceValid(veh) || _cooldownImpactoChoque > 0.0f) return false;
		if (vRelImpacto < 3.6f) return false;

		_cooldownImpactoChoque = 0.65f;
		Vector3 n = normalDesdeVeh;
		n.Y = 0.0f;
		if (n.LengthSquared() < 0.001f) n = (GlobalPosition - veh.GlobalPosition);
		n.Y = 0.0f;
		n = n.LengthSquared() > 0.001f ? n.Normalized() : Vector3.Right;

		float multMasa = veh.EsAutobus ? 1.48f : 1.15f;
		float vEff = vRelImpacto * multMasa;
		int kmhRel = Mathf.RoundToInt(vRelImpacto * 3.6f);
		float intenAudio = Mathf.Clamp((vRelImpacto - 3.5f) / 14.0f, 0.35f, 1.0f);

		_gestor?.Audio?.ReproducirChoqueVehiculo(intenAudio, puntoImpacto);
		_gestor?.CrearPuffVfx(puntoImpacto + Vector3.Up * 0.35f, n * 3.2f + Vector3.Up * 2.0f, 0.32f, 1.45f, 0.46f, new Color(1.0f, 0.80f, 0.32f, 0.92f), true);

		// El vehículo urbano también siente el golpe y sufre daño frontal proporcional
		float danoAuto = Mathf.Clamp(vRelImpacto * 1.65f, 6.0f, 34.0f);
		veh.RecibirDano(danoAuto, puntoImpacto, -n * 2.5f, VehiculoUrbano.TipoDanoVehiculo.Choque, _gestor);
		veh.LinearVelocity *= veh.EsAutobus ? 0.92f : 0.72f;

		Vector3 velVehH = new Vector3(veh.LinearVelocity.X, 0.0f, veh.LinearVelocity.Z);
		if (vEff < 10.5f)
		{
			// Choque moderado (14-35 km/h relativo): sacude, daña moto y piloto, rebota la moto hacia atrás/costado
			float danoMoto = Mathf.Clamp(12.0f + (vEff - 3.6f) * 3.4f, 12.0f, 38.0f);
			float danoPil = Mathf.Clamp(7.0f + (vEff - 3.6f) * 1.9f, 7.0f, 22.0f);
			_velocidadLineal = -Mathf.Sign(_velocidadLineal == 0.0f ? 1.0f : _velocidadLineal) * Mathf.Clamp(vRelImpacto * 0.35f, 2.5f, 6.5f);
			GlobalPosition += n * 0.55f;
			_wobbleRoll += (GD.Randf() > 0.5f ? 1f : -1f) * 0.42f;
			_piloto?.AplicarSacudida(0.55f);
			_piloto?.RecibirDano(danoPil, puntoImpacto);
			_combate?.MostrarAlerta($"⚠ ¡CHOQUE CONTRA {veh.Spec.Nombre} ({kmhRel} KM/H)! (-{danoPil:F0} HP)", 2.2f);
			RecibirDano(danoMoto, puntoImpacto, n, TipoDanoMoto.Choque);
			return Destruida;
		}
		else
		{
			// Choque frontal/fuerte (>= ~35 km/h relativos): eyección real del piloto + moto tumbada rodando
			float danoMoto = Mathf.Clamp(38.0f + (vEff - 10.5f) * 4.8f, 38.0f, 175.0f);
			float danoPil = Mathf.Clamp(22.0f + (vEff - 10.5f) * 3.0f, 22.0f, 88.0f);
			Vector3 dirEmp = (n * Mathf.Clamp(vRelImpacto * 0.52f, 5.5f, 13.5f) + velVehH * 0.55f);
			dirEmp.Y = Mathf.Clamp(vRelImpacto * 0.28f + 3.2f, 4.2f, 9.8f);
			if (dirEmp.Length() > 24.0f) dirEmp = dirEmp.Normalized() * 24.0f;

			float lado = GlobalTransform.Basis.X.Dot(n) >= 0.0f ? 1.0f : -1.0f;
			Vector3 velMotoRodar = n * Mathf.Clamp(vRelImpacto * 0.45f, 4.5f, 11.0f) + velVehH * 0.45f + Vector3.Up * 2.2f;
			GlobalPosition += n * 0.65f;

			if (Ocupada && _piloto != null)
			{
				var pilotoRef = _piloto;
				pilotoRef.SalirDeMoto(porDerriboOChoque: true);
				bool exploto = RecibirDano(danoMoto, puntoImpacto, n, TipoDanoMoto.Choque);
				if (!exploto) TumbarYRodarPorSuelo(velMotoRodar, lado);
				pilotoRef.EyectorPorChoque(dirEmp, danoPil, $"💥 ¡CHOQUE FRONTAL CON {veh.Spec.Nombre} A {kmhRel} KM/H!");
				return true;
			}
			else
			{
				bool exploto = RecibirDano(danoMoto, puntoImpacto, n, TipoDanoMoto.Choque);
				if (!exploto) TumbarYRodarPorSuelo(velMotoRodar, lado);
				return false;
			}
		}
	}

	private void AjustarPendiente(float dt)
	{
		if (_cuerpoVisual == null) return;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 p0 = GlobalPosition + Vector3.Up * 1.0f;
		var q = PhysicsRayQueryParameters3D.Create(p0, p0 + Vector3.Down * 2.4f);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		float targetPitch = 0.0f;
		if (hit.Count > 0)
		{
			Vector3 localN = GlobalTransform.Basis.Inverse() * hit["normal"].AsVector3();
			targetPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(localN.Z, -0.45f, 0.45f)), -0.35f, 0.35f);
		}
		Vector3 r = _cuerpoVisual.Rotation;
		r.X = Mathf.LerpAngle(r.X, targetPitch, dt * 8.0f);
		_cuerpoVisual.Rotation = r;
	}

	private void ActualizarCamara(float dt)
	{
		if (_camara == null) return;
		float velRatio = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 48.0f, 0.0f, 1.0f);

		if (VistaPrimeraPersona)
		{
			_sinInputCamTimer += dt;
			if (_sinInputCamTimer > 1.5f && Mathf.Abs(_velocidadLineal) > 3.5f)
			{
				_yawRelCam = Mathf.Lerp(_yawRelCam, 0.0f, Mathf.Clamp(dt * 2.4f, 0.0f, 1.0f));
			}

			// Al girar la cabeza hacia los lados, elevar y adelantar suavemente el punto de ojos
			// para despejar hombros, cuello SWAT o capucha incluso en pantallas ultrawide 20:9 sin alterar la vista frontal
			float factorGiroLat = Mathf.Clamp(Mathf.Abs(_yawRelCam) / Mathf.DegToRad(85.0f), 0.0f, 1.0f);
			float factorSuave = factorGiroLat * factorGiroLat * (3.0f - 2.0f * factorGiroLat);
			Vector3 posOjos;
			if (_anclaCamara1P != null)
			{
				Vector3 offLat = new Vector3(0.0f, 0.18f * factorSuave, -0.06f * factorSuave);
				posOjos = _anclaCamara1P.GlobalTransform * offLat;
			}
			else
			{
				posOjos = GlobalPosition + Vector3.Up * (1.26f + 0.18f * factorSuave);
			}
			_camara.GlobalPosition = posOjos;

			Basis baseMoto = GlobalTransform.Basis;
			Basis inclPiloto = Basis.FromEuler(new Vector3(_pitchCaballito * 0.42f, 0.0f, _inclinacionActual * 0.45f));
			Basis mirada = Basis.FromEuler(new Vector3(_camPitch, _yawRelCam, 0.0f));
			_camara.GlobalBasis = (baseMoto * inclPiloto * mirada).Orthonormalized();

			float fov1P = Mathf.Clamp(Mathf.Lerp(86.0f, 102.0f, velRatio) + _zoomOffsetFov, 18.0f, 102.0f);
			_camara.Fov = Mathf.Lerp(_camara.Fov, fov1P, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
			return;
		}

		_sinInputCamTimer += dt;
		if (Mathf.Abs(_velocidadLineal) > 2.5f && _sinInputCamTimer > 0.70f && _cooldownDisparo <= 0.0f)
		{
			_camYaw = Mathf.LerpAngle(_camYaw, Rotation.Y, Mathf.Clamp(dt * 3.8f, 0.0f, 1.0f));
			_camPitch = Mathf.Lerp(_camPitch, -0.18f, Mathf.Clamp(dt * 2.2f, 0.0f, 1.0f));
		}

		Basis orb = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
		Vector3 pivote = GlobalPosition + Vector3.Up * 1.65f;
		Vector3 deseado = pivote + orb.Z * 4.6f + Vector3.Up * 0.45f;

		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(pivote, deseado);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			deseado = hit["position"].AsVector3() - (deseado - pivote).Normalized() * 0.35f;
		}

		_camara.GlobalPosition = _camara.GlobalPosition.DistanceTo(deseado) > 20.0f
			? deseado
			: _camara.GlobalPosition.Lerp(deseado, Mathf.Clamp(dt * 15.0f, 0.0f, 1.0f));
		_camara.LookAt(pivote - orb.Z * 16.0f, Vector3.Up);

		float fov3P = Mathf.Clamp(Mathf.Lerp(76.0f, 90.0f, velRatio) + _zoomOffsetFov, 18.0f, 90.0f);
		_camara.Fov = Mathf.Lerp(_camara.Fov, fov3P, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
	}
}

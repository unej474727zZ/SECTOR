using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Vehículo urbano real y completamente físico (8 modelos de autos + Autobús Único SECTOR ZERO LA COROMOTO).
/// - Física Jolt real (RigidBody3D + suspensión 4 ruedas por raycast + transmisión 100% automática + Hill-Hold).
/// - Shader PBR con máscara de pintura real: conserva parrillas cromadas, defensas negras, emblemas e interior carbón,
///   más rayones, raspaduras y abolladuras visibles desde el primer impacto.
/// - Colisiones realistas pre-impacto: derriba árboles, postes, semáforos y surtidores, transfiere momento real a otros carros,
///   fractura muros a alta velocidad, daña al conductor en choques violentos y genera humo/fuego/explosión progresivos.
/// - Cabina 1ª persona ([V]) iluminada y despejada con tablero, velocímetro/HP y volante 3D giratorio en los 9 vehículos.
/// </summary>
public partial class VehiculoUrbano : RigidBody3D
{
	public enum TipoVehiculoUrbano
	{
		Sedan = 0,
		Pickup = 1,
		SUV = 2,
		Hatchback = 3,
		Compact = 4,
		Offroad = 5,
		Minivan = 6,
		Sport = 7,
		AutobusSectorZero = 8,
		SuperFerrariSF90 = 9,
		SuperMcLaren650S = 10,
	}

	public enum TipoDanoVehiculo
	{
		BalaLigera,
		BalaPesada,
		Explosion,
		Choque,
		Lanzallamas,
		Motosierra,
		Escombro,
		Tanque,
	}

	public readonly struct SpecVehiculo
	{
		public readonly string Nombre;
		public readonly string RutaGlb;
		public readonly Vector3 Dim;
		public readonly float Masa;
		public readonly float VelocidadMax;
		public readonly float Aceleracion;
		public readonly float GiroRad;
		public readonly float SaludMax;
		public readonly float RadioExplosion;

		public SpecVehiculo(string nombre, string ruta, Vector3 dim, float masa, float vmax, float acel, float giro, float hp, float radExp)
		{
			Nombre = nombre;
			RutaGlb = ruta;
			Dim = dim;
			Masa = masa;
			VelocidadMax = vmax;
			Aceleracion = acel;
			GiroRad = giro;
			SaludMax = hp;
			RadioExplosion = radExp;
		}
	}

	public static SpecVehiculo ObtenerSpec(TipoVehiculoUrbano tipo) => tipo switch
	{
		TipoVehiculoUrbano.Pickup => new("CAMIONETA PICKUP", "res://assets/models/vehicles/car_pickup.glb", new Vector3(2.07f, 1.70f, 5.18f), 2100f, 16.8f, 11.2f, 1.65f, 210f, 11.5f),
		TipoVehiculoUrbano.SUV => new("CAMIONETA SUV", "res://assets/models/vehicles/car_suv.glb", new Vector3(2.07f, 1.73f, 4.61f), 1920f, 17.0f, 11.5f, 1.72f, 195f, 11.0f),
		TipoVehiculoUrbano.Hatchback => new("COMPACTO HATCHBACK", "res://assets/models/vehicles/car_hatchback.glb", new Vector3(1.74f, 1.35f, 3.96f), 1160f, 17.4f, 12.6f, 1.95f, 145f, 9.5f),
		TipoVehiculoUrbano.Compact => new("CARRO COMPACTO", "res://assets/models/vehicles/car_compact.glb", new Vector3(1.61f, 1.32f, 3.26f), 960f, 16.2f, 12.2f, 2.05f, 130f, 9.0f),
		TipoVehiculoUrbano.Offroad => new("RUSTICO 4x4", "res://assets/models/vehicles/car_offroad.glb", new Vector3(1.96f, 1.57f, 3.94f), 1820f, 16.8f, 11.6f, 1.80f, 195f, 10.8f),
		TipoVehiculoUrbano.Minivan => new("MINIVAN FAMILIAR", "res://assets/models/vehicles/car_minivan.glb", new Vector3(1.87f, 1.76f, 4.61f), 1680f, 15.8f, 10.6f, 1.72f, 175f, 10.5f),
		TipoVehiculoUrbano.Sport => new("DEPORTIVO COUPÉ", "res://assets/models/vehicles/car_sport.glb", new Vector3(1.77f, 1.04f, 3.91f), 1240f, 21.5f, 15.0f, 1.92f, 140f, 10.0f),
		TipoVehiculoUrbano.AutobusSectorZero => new("AUTOBÚS SECTOR ZERO LA COROMOTO", "res://assets/models/vehicles/bus_sector_zero.glb", new Vector3(3.07f, 3.31f, 10.39f), 9200f, 12.6f, 8.2f, 1.52f, 440f, 17.5f),
		TipoVehiculoUrbano.SuperFerrariSF90 => new("SF90 XX STRADALE", "res://assets/models/vehicles/super_ferrari_sf90.glb", new Vector3(2.29f, 1.12f, 4.82f), 1560f, 45.0f, 26.0f, 2.38f, 340f, 11.5f),
		TipoVehiculoUrbano.SuperMcLaren650S => new("650S GT3", "res://assets/models/vehicles/super_mclaren_650s.glb", new Vector3(2.08f, 1.55f, 4.64f), 1280f, 43.0f, 25.5f, 2.66f, 330f, 11.0f),
		_ => new("SEDÁN URBANO", "res://assets/models/vehicles/car_sedan.glb", new Vector3(1.94f, 1.34f, 4.36f), 1320f, 18.2f, 12.8f, 1.86f, 155f, 10.0f),
	};

	// Paleta automotriz variada y realista (10 tonos bien diferenciados, solo 1 azul)
	public static readonly Color[] ColoresPintura =
	{
		new Color(0.88f, 0.13f, 0.13f), // 0 Rojo deportivo
		new Color(0.95f, 0.95f, 0.93f), // 1 Blanco perla
		new Color(0.96f, 0.75f, 0.08f), // 2 Amarillo taxi
		new Color(0.74f, 0.76f, 0.78f), // 3 Gris plata
		new Color(0.14f, 0.58f, 0.28f), // 4 Verde esmeralda
		new Color(0.94f, 0.40f, 0.09f), // 5 Naranja cobrizo
		new Color(0.58f, 0.10f, 0.18f), // 6 Vinotinto
		new Color(0.13f, 0.35f, 0.78f), // 7 Azul marino
		new Color(0.84f, 0.73f, 0.50f), // 8 Dorado champaña
		new Color(0.28f, 0.30f, 0.34f), // 9 Gris grafito
	};

	private static Shader _shaderCarroceria;
	private static Shader _shaderParabrisasRojo;
	private static BoxMesh _sharedBox;
	private static BoxMesh _sharedStopMesh;
	private static TorusMesh _sharedVolNpcMesh;
	private static StandardMaterial3D _sharedMatFrenoOff;
	private static StandardMaterial3D _sharedMatFrenoOn;
	private static StandardMaterial3D _sharedMatPeloNpc;
	private static StandardMaterial3D _sharedMatVolNpc;
	private static StandardMaterial3D[] _sharedMatsCamisa;
	private static StandardMaterial3D[] _sharedMatsPiel;
	private static StandardMaterial3D _sharedMatRueda;

	private static void AsegurarRecursosVehiculoCompartidos()
	{
		if (_sharedBox != null) return;
		_sharedBox = new BoxMesh { Size = Vector3.One };
		_sharedStopMesh = new BoxMesh { Size = new Vector3(0.24f, 0.11f, 0.04f) };
		_sharedVolNpcMesh = new TorusMesh { InnerRadius = 0.13f, OuterRadius = 0.16f, Rings = 10, RingSegments = 6 };
		_sharedMatFrenoOff = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.04f, 0.04f), Roughness = 0.4f };
		_sharedMatFrenoOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.14f, 0.10f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.15f, 0.08f),
			EmissionEnergyMultiplier = 2.4f
		};
		_sharedMatPeloNpc = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.10f, 0.09f), Roughness = 0.88f };
		_sharedMatVolNpc = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.19f), Roughness = 0.60f };

		Color[] camisas =
		{
			new(0.86f, 0.22f, 0.20f),
			new(0.95f, 0.78f, 0.16f),
			new(0.18f, 0.54f, 0.88f),
			new(0.92f, 0.92f, 0.94f),
			new(0.18f, 0.68f, 0.36f),
			new(0.92f, 0.48f, 0.14f),
			new(0.16f, 0.42f, 0.80f), // 6: Chofer autobús
		};
		_sharedMatsCamisa = new StandardMaterial3D[camisas.Length];
		for (int i = 0; i < camisas.Length; i++)
			_sharedMatsCamisa[i] = new StandardMaterial3D { AlbedoColor = camisas[i], Roughness = 0.80f };

		Color[] pieles = { new(0.84f, 0.64f, 0.48f), new(0.72f, 0.50f, 0.36f), new(0.56f, 0.37f, 0.25f) };
		_sharedMatsPiel = new StandardMaterial3D[pieles.Length];
		for (int i = 0; i < pieles.Length; i++)
			_sharedMatsPiel[i] = new StandardMaterial3D { AlbedoColor = pieles[i], Roughness = 0.74f };
	}

	private static Shader ObtenerShaderParabrisasRojo()
	{
		if (_shaderParabrisasRojo != null) return _shaderParabrisasRojo;
		_shaderParabrisasRojo = new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never;

uniform float impact_red : hint_range(0.0, 1.0) = 0.0;
uniform vec2 impact_uv = vec2(0.42, 0.48);

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}

float noise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
	           mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x), f.y);
}

void fragment() {
	float mag = clamp(impact_red, 0.0, 1.0);

	// Centro del parabrisas SIEMPRE 100% despejado para ver la vía: el tinte rojo y grietas rodean solo los bordes
	vec2 pCenter = (UV - vec2(0.5)) * vec2(1.88, 1.96);
	float distBorde = length(pCenter);
	float distCaja = max(abs(UV.x - 0.5) * 2.0, abs(UV.y - 0.5) * 2.0);
	float bordeMetric = mix(distBorde, distCaja, 0.45);

	// Ventana central limpia (cierra levemente según intensidad del choque pero siempre deja ver claramente)
	float radioLimpio = mix(0.68, 0.50, mag);
	float maskBorde = smoothstep(radioLimpio, 1.02, bordeMetric);

	float n1 = noise2(UV * 10.0 + vec2(0.0, -mag * 0.35));
	float n2 = noise2(UV * 24.0);
	float ang = atan(pCenter.y, pCenter.x);

	// Grietas finas exclusivamente en el marco/esquinas periféricas en choques fuertes
	float rays = abs(sin(ang * 11.0 + n1 * 2.6));
	float crackBorde = smoothstep(0.96, 0.996, rays) * smoothstep(radioLimpio + 0.04, 0.98, bordeMetric) * smoothstep(0.32, 0.78, mag);

	// Tinte rojo degradado SOLO por los alrededores proporcional a la intensidad del choque
	float edgeOrganic = clamp(maskBorde + (n1 - 0.5) * 0.16 * maskBorde, 0.0, 1.0);
	float alpha = clamp(edgeOrganic * mag * 0.76 + crackBorde * 0.38, 0.0, 0.80);

	vec3 colSangre = mix(vec3(0.58, 0.02, 0.02), vec3(0.92, 0.06, 0.04), n2 * 0.55 + edgeOrganic * 0.45);
	vec3 colFinal = mix(colSangre, vec3(0.98, 0.76, 0.74), clamp(crackBorde * 0.70, 0.0, 0.75));
	ALBEDO = colFinal;
	ALPHA = alpha;
}
"
		};
		return _shaderParabrisasRojo;
	}

	private static Shader ObtenerShaderCarroceria()
	{
		if (_shaderCarroceria != null) return _shaderCarroceria;
		_shaderCarroceria = new Shader
		{
			Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D tex_body : source_color, filter_linear_mipmap;
uniform vec4 paint_color : source_color = vec4(0.88, 0.13, 0.13, 1.0);
uniform float damage_amount : hint_range(0.0, 1.0) = 0.0;
uniform float charred : hint_range(0.0, 1.0) = 0.0;
uniform float ember_heat : hint_range(0.0, 1.0) = 0.0;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void fragment() {
	vec4 tex = texture(tex_body, UV);
	vec3 base_col = mix(tex.rgb, tex.rgb * paint_color.rgb, tex.a);
	float dmg = clamp(damage_amount, 0.0, 1.0);

	// Rayones metálicos, impactos de bala y raspaduras SIN pintar el auto de negro!
	float n1 = noise2(UV * 24.0);
	float n2 = noise2(UV * vec2(84.0, 16.0));
	float scrape = smoothstep(0.90 - dmg * 0.52, 0.97 - dmg * 0.42, n1 * 0.55 + n2 * 0.45) * step(0.03, dmg);
	float scuff = smoothstep(0.86 - dmg * 0.44, 0.96 - dmg * 0.36, n1) * step(0.05, dmg);

	vec3 primer_metal = vec3(0.62, 0.64, 0.67);
	vec3 dent_grime = base_col * 0.52 + vec3(0.10, 0.09, 0.08);
	vec3 col = mix(base_col, dent_grime, scuff * 0.55 * tex.a);
	col = mix(col, primer_metal, scrape * 0.85 * tex.a);
	col *= mix(1.0, 0.88, dmg * 0.45);

	// Chatarra post-explosión realista: acero oxidado/ceniza, restos quemados de pintura y brasas incandescentes (NO negro plano!)
	float ch = clamp(charred, 0.0, 1.0);
	vec3 emi = vec3(0.0);
	if (ch > 0.01) {
		float nb = noise2(UV * 11.0);
		float nf = noise2(UV * 36.0);
		vec3 rust_steel = vec3(0.30, 0.21, 0.15);
		vec3 ash_metal = vec3(0.34, 0.33, 0.32);
		vec3 soot = vec3(0.15, 0.14, 0.14);
		vec3 burnt_paint = base_col * 0.38 + vec3(0.08, 0.06, 0.05);
		vec3 wreck = mix(soot, rust_steel, smoothstep(0.28, 0.65, nb));
		wreck = mix(wreck, ash_metal, smoothstep(0.58, 0.86, nf));
		wreck = mix(wreck, burnt_paint, smoothstep(0.68, 0.92, 1.0 - nb) * 0.55 * tex.a);
		col = mix(col, wreck, ch);

		float ember_mask = smoothstep(0.72, 0.90, nb * 0.55 + nf * 0.45) * clamp(ember_heat, 0.0, 1.0) * ch;
		emi = vec3(1.0, 0.36, 0.06) * ember_mask * 3.2;
	}

	ALBEDO = col;
	EMISSION = emi;
	METALLIC = mix(mix(0.14, 0.22, tex.a), 0.24, max(scrape * 0.6, ch * 0.7));
	ROUGHNESS = mix(mix(0.60, 0.27, tex.a), 0.88, clamp(max(dmg * 0.55, ch * 0.92), 0.0, 1.0));
}
"
		};
		return _shaderCarroceria;
	}

	public TipoVehiculoUrbano Tipo { get; private set; }
	public SpecVehiculo Spec { get; private set; }
	public string NombreDisplay => Spec.Nombre;
	public bool EsAutobus => Tipo == TipoVehiculoUrbano.AutobusSectorZero;
	public bool EsSuperdeportivo => Tipo == TipoVehiculoUrbano.SuperFerrariSF90 || Tipo == TipoVehiculoUrbano.SuperMcLaren650S;

	public bool ModoCarrera { get; set; } = false;
	public bool BloquearSalidaCarrera { get; set; } = false;
	public float NitroEnergia { get; private set; } = 100.0f;
	public bool NitroActivo { get; private set; } = false;
	public bool Derrapando { get; private set; } = false;
	public bool HaciendoDonut { get; private set; } = false;
	public float AnguloDerrapeDeg { get; private set; } = 0.0f;
	public float AgarreSuperficieActual { get; private set; } = 1.0f;
	public int MarchaActual { get; private set; } = 1;
	public float PuntajeDriftTick { get; private set; } = 0.0f;

	public void RecargarNitro(float cant) => NitroEnergia = Mathf.Clamp(NitroEnergia + cant, 0.0f, 100.0f);

	public float Salud { get; private set; }
	public float SaludMax => Spec.SaludMax;
	public float SaludPorcentaje => Mathf.Clamp(Salud / Mathf.Max(1.0f, SaludMax), 0.0f, 1.0f);
	public bool Destruido { get; private set; } = false;
	public bool Desintegrado { get; private set; } = false;
	public bool Ardiendo { get; private set; } = false;
	public bool VidriosRotos { get; private set; } = false;
	private float _hpChatarra = 110.0f;

	public bool OcupadoPorJugador => _piloto != null && IsInstanceValid(_piloto);
	public Jugador Piloto => _piloto;
	public bool TieneConductorNpc { get; private set; } = false;
	public bool EsDeTraficoNpc { get; set; } = false;
	public bool EsConductorLoco { get; set; } = false;

	/// <summary>
	/// Devuelve true si un nodo (jugador) está parado encima del techo/capó de este vehículo.
	/// </summary>
	public bool JugadorEstaSobreTecho(Node3D jug)
	{
		if (jug == null || !IsInstanceValid(jug) || Destruido || Desintegrado) return false;
		Vector3 rel = GlobalTransform.AffineInverse() * jug.GlobalPosition;
		float hw = Spec.Dim.X * 0.5f + 0.50f;
		float hl = Spec.Dim.Z * 0.5f + 0.50f;
		float yMinEncima = Tipo == TipoVehiculoUrbano.Pickup ? 0.52f : Spec.Dim.Y * 0.44f;
		return Mathf.Abs(rel.X) <= hw
			&& Mathf.Abs(rel.Z) <= hl
			&& rel.Y >= yMinEncima
			&& rel.Y <= Spec.Dim.Y + 1.85f;
	}
	public int IndiceParqueoOrigen { get; set; } = -1;
	public int EdificioCocheraId { get; set; } = -1;
	public bool DesvinculadoDeCochera { get; private set; } = false;
	public Vector3 PosicionInicialSpawn { get; private set; }
	public Vector3 VelocidadPreFisica => _velPreFisica;

	public bool VistaPrimeraPersona { get; private set; } = false;
	public bool LucesEncendidas { get; private set; } = false;
	public float VelocidadKmh => Mathf.Abs(_velAdelante) * 3.6f;
	public float VelocidadLineal => _velAdelante;

	public Action<Jugador> AlTomarControlJugador;
	public Action AlDestruirse;

	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Jugador _piloto;
	private Node3D _modeloRaiz;
	private MeshInstance3D _bodyMesh;
	private ShaderMaterial _matCarroceriaShader;
	private StandardMaterial3D _matCarroceriaFallback;
	private StandardMaterial3D _matVidrio;
	private Color _colorBasePintura = Colors.White;
	private Node3D[] _ruedas = new Node3D[4];
	private Vector3[] _ruedasPosLocal = new Vector3[4];
	private bool[] _cauchoPonchado = new bool[4];
	private int _cauchosPonchadosCount = 0;
	private Node3D _conductorVisual;
	private float _visRangeVehBase = 0.0f;
	private bool _enfoqueOpticoActivo = false;
	private bool _vidrioPrevGuardado = false;
	private Color _vidrioColorPrev;
	private float _vidrioRoughPrev = 0.10f;
	private float _vidrioMetalPrev = 0.12f;
	private readonly List<(MeshInstance3D Mesh, Material MatBase, float VisBase, int Rol)> _partesConductor = new();
	private MeshInstance3D _lentesNpcOptica;
	private StandardMaterial3D _matCamisaOptica;
	private StandardMaterial3D _matPielOptica;
	private StandardMaterial3D _matPeloOptica;
	private Node3D _cabina1P;
	private bool _cabina1PConstruida = false;
	private Node3D _soporteVolante1P;
	private Node3D _volante1P;
	private MeshInstance3D _barraVel1P;
	private MeshInstance3D _barraHp1P;
	private StandardMaterial3D _matBarraHp1P;
	private MeshInstance3D _parabrisasRojo1P;
	private ShaderMaterial _matParabrisasRojo1P;
	private float _intensidadRojoParabrisas = 0.0f;
	private Vector2 _uvGolpeParabrisas = new Vector2(0.42f, 0.48f);
	private SpotLight3D _faroIzq;
	private SpotLight3D _faroDer;
	private StandardMaterial3D _matOptics;
	private MeshInstance3D _luzFrenoIzq;
	private MeshInstance3D _luzFrenoDer;
	private readonly List<StandardMaterial3D> _matsFaroSuper = new();
	private readonly List<StandardMaterial3D> _matsFrenoSuper = new();
	private MeshInstance3D _llamaNitroIzq;
	private MeshInstance3D _llamaNitroDer;
	private float _pulsoNitro = 0.0f;
	private float _acumHumoDrift = 0.0f;
	private bool _entradaFrenoPie = false;
	private CollisionShape3D _colChasis;
	private StaticBody3D _puertaIzqBody;
	private StaticBody3D _puertaDerBody;
	private static readonly bool _esMovilVeh = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
	private Godot.Collections.Array<Rid> _exclSelf;

	// Cámara al conducir
	private Camera3D _camara;
	private float _camYaw = 0.0f;
	private float _camPitch = -0.22f;
	private float _yawRelCam = 0.0f;
	private float _sinInputCamTimer = 0.0f;
	private float _fovBase = 75.0f;
	private float _zoomOffsetFov = 0.0f;
	private float _sacudidaChoque = 0.0f;

	// Dinámica, colisiones y deformación visual
	private Vector2 _entradaConduccion = Vector2.Zero;
	private bool _entradaFreno = false;
	private bool _entradaTurbo = false;
	private bool _tieneEntradaNpc = false;
	private bool _pilotoAutobusSuaveActivo = false;
	private float _velAdelante = 0.0f;
	private Vector3 _velPreFisica = Vector3.Zero;
	private float _anguloDireccion = 0.0f;
	private float _giroRuedasVisual = 0.0f;
	private float _deformRoll = 0.0f;
	private float _deformPitch = 0.0f;
	private float _deformCompresionZ = 0.0f;
	private float _recoilVisual = 0.0f;
	private float _recoilLado = 0.0f;
	private float _mechaIncendio = 0.0f;
	private float _tiempoFuegoPostExplosion = 0.0f;
	private float _edadDestruido = 0.0f;
	private int _rebotesSueloDestruido = 0;
	private float _cooldownBocina = 0.0f;
	private float _acumHumo = 0.0f;
	private float _tiempoVolcado = 0.0f;
	private float _tiempoDormirInactivo = 0.0f;
	private float _cooldownChoque = 0.0f;
	private float _cooldownAtropello = 0.0f;
	private float _cooldownAtropelloJugador = 0.0f;
	private float _timerEstabilizarSalida = 0.0f;
	private Jugador _exPilotoExcepcion;
	private float _timerExcepcionPiloto = 0.0f;
	private float _faseIdleNpc = 0.0f;
	private float _gravedad = 9.8f;
	private bool _esMovil = false;
	private bool _esGpuIntegrada = false;
	private int _tickFisica = 0;

	public void Inicializar(
		TipoVehiculoUrbano tipo,
		PackedScene escenaCacheada,
		Mundo mundo,
		GestorDestruccion gestor,
		GestorCombate combate,
		Vector3 posSpawn,
		float yawRad,
		Color colorPintura,
		bool iniciarDormido,
		bool tieneConductorNpc,
		bool esMovil)
	{
		AsegurarRecursosVehiculoCompartidos();
		Tipo = tipo;
		Spec = ObtenerSpec(tipo);
		_mundo = mundo;
		_gestor = gestor;
		_combate = combate;
		_esMovil = esMovil;
		_esGpuIntegrada = esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		_colorBasePintura = colorPintura;
		_gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
		if (_gravedad < 5.0f) _gravedad = 9.8f;
		Salud = Spec.SaludMax;
		PosicionInicialSpawn = posSpawn;
		TieneConductorNpc = tieneConductorNpc;
		_faseIdleNpc = (float)GD.RandRange(0.0, Mathf.Tau);
		_exclSelf = new Godot.Collections.Array<Rid> { GetRid() };

		Name = EsAutobus ? "Autobus_SectorZero" : $"Vehiculo_{tipo}_{GD.Randi() % 100000}";
		Mass = Spec.Masa;
		GravityScale = 1.0f;
		LinearDamp = EsSuperdeportivo ? 0.06f : 0.18f;
		AngularDamp = EsSuperdeportivo ? 2.6f : 2.4f;
		ContinuousCd = false;
		ContactMonitor = true;
		MaxContactsReported = 4;
		CanSleep = !(EsAutobus || tieneConductorNpc || EsSuperdeportivo);
		CollisionLayer = 1;
		CollisionMask = 1;
		PhysicsMaterialOverride = new PhysicsMaterial { Friction = EsSuperdeportivo ? 0.02f : 0.04f, Bounce = EsSuperdeportivo ? 0.08f : 0.06f };

		CenterOfMassMode = CenterOfMassModeEnum.Custom;
		CenterOfMass = new Vector3(0.0f, Spec.Dim.Y * (EsAutobus ? 0.21f : (EsSuperdeportivo ? 0.22f : 0.27f)), 0.0f);

		GlobalPosition = posSpawn;
		GlobalRotation = new Vector3(0.0f, yawRad, 0.0f);
		_camYaw = yawRad;

		// Colisionadores compuestos ajustados a la silueta real de cada vehículo (.glb):
		// - Chasis inferior biselado en quilla (sube aceras/brocales sin engancharse)
		// - Cabina, capó, maletero y (en Pickup) zona de carga/platón ABIERTA con piso real a Y=0.68m y barandas laterales!
		ConstruirColisionadoresCarroceria();

		ConstruirModelo(escenaCacheada, colorPintura);
		ConstruirCollidersPuertas();
		ConstruirConductorVisual();
		// Cabina 1P y faros SpotLight3D se construyen bajo demanda (ahorra ~800 nodos y cientos de draw calls!)
		if (EsAutobus) AsegurarFarosSpotlight();
		ActualizarVisibilidadConductor();
		ActualizarVisibilidadCabina1P();

		if (iniciarDormido)
		{
			// Blindaje anti-flotación para autos parqueados en exterior (no tocar cocheras dentro de edificios)
			if (_mundo != null && EdificioCocheraId < 0 && !_mundo.ObbIntersectaEdificio(new Vector2(GlobalPosition.X, GlobalPosition.Z), GlobalRotation.Y, 0.35f, 0.35f, 0.0f))
			{
				float sySuelo = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
				if (GlobalPosition.Y > sySuelo + 0.40f)
				{
					GlobalPosition = new Vector3(GlobalPosition.X, sySuelo + 0.16f, GlobalPosition.Z);
				}
			}
			FreezeMode = FreezeModeEnum.Static;
			Freeze = true;
		}
		else
		{
			Freeze = false;
		}
	}

	private void ConstruirColisionadoresCarroceria()
	{
		float yLow = EsAutobus ? 0.34f : 0.14f;
		float yBelt = EsAutobus ? 0.68f : 0.36f;
		float hx = Spec.Dim.X * 0.47f;
		float hz = Spec.Dim.Z * 0.475f;
		float hxIn = hx * 0.72f;
		float hzIn = hz * (EsAutobus ? 0.74f : 0.72f);

		void AgregarCajaCol(string nombre, float x0, float x1, float y0, float y1, float z0, float z1)
		{
			Vector3 sz = new Vector3(Mathf.Max(0.05f, x1 - x0), Mathf.Max(0.05f, y1 - y0), Mathf.Max(0.05f, z1 - z0));
			Vector3 cen = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
			AddChild(new CollisionShape3D
			{
				Name = nombre,
				Position = cen,
				Shape = new BoxShape3D { Size = sz }
			});
		}

		void CrearBaseBiselada(float yBaseTop)
		{
			var hullPts = new Vector3[]
			{
				new(-hxIn, yLow,     -hzIn), new( hxIn, yLow,     -hzIn),
				new(-hxIn, yLow,      hzIn), new( hxIn, yLow,      hzIn),
				new(-hx,   yBelt,    -hz),   new( hx,   yBelt,    -hz),
				new(-hx,   yBelt,     hz),   new( hx,   yBelt,     hz),
				new(-hx,   yBaseTop, -hz),   new( hx,   yBaseTop, -hz),
				new(-hx,   yBaseTop,  hz),   new( hx,   yBaseTop,  hz),
			};
			_colChasis = new CollisionShape3D
			{
				Name = "ColChasis",
				Position = Vector3.Zero,
				Shape = new ConvexPolygonShape3D { Points = hullPts }
			};
			AddChild(_colChasis);
		}

		if (EsAutobus)
		{
			CrearBaseBiselada(Mathf.Max(yBelt + 0.35f, Spec.Dim.Y - 0.04f));
			return;
		}
		if (EsSuperdeportivo)
		{
			float yTopBase = 0.72f;
			var ptsSuper = new Vector3[]
			{
				new(-hxIn, 0.16f,    -hzIn), new( hxIn, 0.16f,    -hzIn),
				new(-hxIn, 0.16f,     hzIn), new( hxIn, 0.16f,     hzIn),
				new(-hx,   0.38f,    -hz),   new( hx,   0.38f,    -hz),
				new(-hx,   0.38f,     hz),   new( hx,   0.38f,     hz),
				new(-hx,   yTopBase, -hz),   new( hx,   yTopBase, -hz),
				new(-hx,   yTopBase,  hz),   new( hx,   yTopBase,  hz),
			};
			_colChasis = new CollisionShape3D
			{
				Name = "ColChasis",
				Position = Vector3.Zero,
				Shape = new ConvexPolygonShape3D { Points = ptsSuper }
			};
			AddChild(_colChasis);
			AgregarCajaCol("ColCabina", -hx * 0.84f, hx * 0.84f, yTopBase - 0.04f, Mathf.Max(yTopBase + 0.18f, Spec.Dim.Y * 0.94f), -hz * 0.34f, hz * 0.44f);
			return;
		}

		switch (Tipo)
		{
			case TipoVehiculoUrbano.Pickup:
			{
				// Perfil exacto de car_pickup.glb (W=2.07, H=1.70, L=5.18):
				// - Piso de la zona de carga / platón a Y=0.68m -> al pararte atrás pisas REALMENTE dentro del platón!
				CrearBaseBiselada(0.68f);
				// Capó delantero (Z=-2.50..-1.24, tope Y=1.13m)
				AgregarCajaCol("ColCapo", -hx * 0.96f, hx * 0.96f, 0.66f, 1.13f, -hz, -1.24f);
				// Cabina principal con parabrisas biselado (Z=-1.26..+0.64, tope techo Y=1.67m)
				float hxCab = hx * 0.92f;
				var cabPts = new Vector3[]
				{
					new(-hxCab, 0.66f, -1.26f), new( hxCab, 0.66f, -1.26f),
					new(-hxCab, 0.66f,  0.64f), new( hxCab, 0.66f,  0.64f),
					new(-hxCab, 1.13f, -1.26f), new( hxCab, 1.13f, -1.26f),
					new(-hxCab * 0.88f, 1.67f, -0.78f), new( hxCab * 0.88f, 1.67f, -0.78f),
					new(-hxCab * 0.90f, 1.67f,  0.60f), new( hxCab * 0.90f, 1.67f,  0.60f),
				};
				AddChild(new CollisionShape3D { Name = "ColCabina", Shape = new ConvexPolygonShape3D { Points = cabPts } });
				// Barandas laterales del platón y compuerta trasera (Y=0.68..1.18m), dejando hueco central abierto a Y=0.68m
				AgregarCajaCol("ColPlatonIzq", -hx, -hx + 0.17f, 0.66f, 1.18f, 0.62f, hz);
				AgregarCajaCol("ColPlatonDer",  hx - 0.17f, hx, 0.66f, 1.18f, 0.62f, hz);
				AgregarCajaCol("ColCompuerta", -hx, hx, 0.66f, 1.18f, hz - 0.16f, hz);
				break;
			}
			case TipoVehiculoUrbano.Sedan:
			{
				// car_sedan.glb: capó Y=0.88 (Z<-0.75), cabina Y=1.33 (Z=-0.75..1.32), maletero Y=0.90 (Z>1.32)
				CrearBaseBiselada(0.88f);
				AgregarCajaCol("ColCabina", -hx * 0.88f, hx * 0.88f, 0.86f, 1.33f, -0.68f, 1.28f);
				break;
			}
			case TipoVehiculoUrbano.Sport:
			{
				// car_sport.glb: frente bajo Y=0.66, cabina Y=1.02 (Z=-0.65..1.12), trasera Y=0.80
				CrearBaseBiselada(0.68f);
				AgregarCajaCol("ColCabina", -hx * 0.86f, hx * 0.86f, 0.66f, 1.02f, -0.62f, 1.10f);
				AgregarCajaCol("ColTrasera", -hx * 0.94f, hx * 0.94f, 0.66f, 0.82f, 1.08f, hz);
				break;
			}
			case TipoVehiculoUrbano.SUV:
			{
				// car_suv.glb: capó Y=1.15 (Z<-1.08), techo cabina Y=1.71 (Z=-1.08..2.22)
				CrearBaseBiselada(1.15f);
				AgregarCajaCol("ColCabina", -hx * 0.90f, hx * 0.90f, 1.12f, 1.71f, -0.96f, hz * 0.96f);
				break;
			}
			case TipoVehiculoUrbano.Offroad:
			{
				// car_offroad.glb: capó Y=1.08 (Z<-0.58), techo cabina Y=1.56 (Z=-0.58..1.85)
				CrearBaseBiselada(1.08f);
				AgregarCajaCol("ColCabina", -hx * 0.90f, hx * 0.90f, 1.05f, 1.56f, -0.56f, hz * 0.94f);
				break;
			}
			case TipoVehiculoUrbano.Hatchback:
			{
				// car_hatchback.glb: capó Y=0.90 (Z<-0.85), techo Y=1.34 (Z=-0.75..1.72)
				CrearBaseBiselada(0.90f);
				AgregarCajaCol("ColCabina", -hx * 0.88f, hx * 0.88f, 0.88f, 1.34f, -0.72f, hz * 0.92f);
				break;
			}
			case TipoVehiculoUrbano.Compact:
			{
				// car_compact.glb: capó Y=0.84 (Z<-0.75), techo Y=1.30 (Z=-0.65..1.45)
				CrearBaseBiselada(0.84f);
				AgregarCajaCol("ColCabina", -hx * 0.88f, hx * 0.88f, 0.82f, 1.30f, -0.62f, hz * 0.92f);
				break;
			}
			case TipoVehiculoUrbano.Minivan:
			{
				// car_minivan.glb: trompa Y=1.12 (Z<-1.40), techo Y=1.75 (Z=-1.20..2.24)
				CrearBaseBiselada(1.12f);
				AgregarCajaCol("ColCabina", -hx * 0.90f, hx * 0.90f, 1.10f, 1.75f, -1.18f, hz * 0.96f);
				break;
			}
			default:
			{
				CrearBaseBiselada(Mathf.Max(yBelt + 0.35f, Spec.Dim.Y - 0.04f));
				break;
			}
		}
	}

	private Vector3 ObtenerOffsetCamara1P() => EsSuperdeportivo ? new Vector3(-0.30f, 0.98f, -0.32f) : Tipo switch
	{
		TipoVehiculoUrbano.AutobusSectorZero => new Vector3(-0.64f, 2.30f, -4.45f),
		TipoVehiculoUrbano.Pickup => new Vector3(-0.30f, 1.72f, -0.66f),
		TipoVehiculoUrbano.SUV => new Vector3(-0.30f, 1.74f, -0.44f),
		TipoVehiculoUrbano.Minivan => new Vector3(-0.28f, 1.74f, -0.82f),
		TipoVehiculoUrbano.Offroad => new Vector3(-0.28f, 1.58f, -0.18f),
		TipoVehiculoUrbano.Hatchback => new Vector3(-0.26f, 1.40f, -0.44f),
		TipoVehiculoUrbano.Compact => new Vector3(-0.24f, 1.36f, -0.48f),
		TipoVehiculoUrbano.Sport => new Vector3(-0.25f, 1.12f, -0.60f),
		_ => new Vector3(-0.28f, 1.38f, -0.42f), // Sedan
	};

	private Vector3 ObtenerPosicionAsientoNpc() => Tipo switch
	{
		TipoVehiculoUrbano.AutobusSectorZero => new Vector3(-0.74f, 1.62f, -Spec.Dim.Z * 0.39f),
		TipoVehiculoUrbano.Pickup => new Vector3(-0.42f, 0.72f, -0.35f),
		TipoVehiculoUrbano.SUV => new Vector3(-0.42f, 0.73f, -0.22f),
		TipoVehiculoUrbano.Minivan => new Vector3(-0.40f, 0.72f, -0.55f),
		TipoVehiculoUrbano.Offroad => new Vector3(-0.40f, 0.67f, -0.08f),
		TipoVehiculoUrbano.Hatchback => new Vector3(-0.36f, 0.47f, -0.18f),
		TipoVehiculoUrbano.Compact => new Vector3(-0.32f, 0.47f, -0.18f),
		TipoVehiculoUrbano.Sport => new Vector3(-0.32f, 0.26f, -0.15f),
		_ => new Vector3(-0.38f, 0.46f, -0.16f), // Sedan
	};

	private void ConfigurarMaterialesSuperdeportivoRecursivo(Node nodo, GeometryInstance3D.ShadowCastingSetting sombraVeh)
	{
		if (nodo is MeshInstance3D mi && mi.Mesh != null)
		{
			mi.VisibilityRangeEnd = 0.0f;
			mi.CastShadow = sombraVeh;
			for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
			{
				if (mi.Mesh.SurfaceGetMaterial(s) is StandardMaterial3D sm)
				{
					string mn = (sm.ResourceName ?? "").ToLowerInvariant();
					bool esFreno = mn.Contains("brake") || mn.Contains("tail") || mn.Contains("rear_light") || mn.Contains("rearlight") || mn.Contains("stop");
					bool esFaro = !esFreno && (mn.Contains("head") || mn.Contains("front_light") || mn.Contains("frontlight") || mn.Contains("drl") || mn.Contains("led_front"));
					if (esFreno || esFaro)
					{
						var dup = sm.Duplicate() as StandardMaterial3D;
						if (dup != null)
						{
							dup.EmissionEnabled = true;
							dup.Emission = esFreno ? new Color(1.0f, 0.08f, 0.06f) : new Color(0.95f, 0.97f, 1.0f);
							dup.EmissionEnergyMultiplier = esFreno ? 0.35f : 0.0f;
							mi.SetSurfaceOverrideMaterial(s, dup);
							if (esFreno) _matsFrenoSuper.Add(dup);
							else _matsFaroSuper.Add(dup);
						}
					}
				}
			}
		}
		foreach (Node ch in nodo.GetChildren())
		{
			ConfigurarMaterialesSuperdeportivoRecursivo(ch, sombraVeh);
		}
	}

	private void ConstruirModelo(PackedScene escena, Color colorPintura)
	{
		if (EsSuperdeportivo)
		{
			_matsFaroSuper.Clear();
			_matsFrenoSuper.Clear();
			if (escena != null)
			{
				_modeloRaiz = escena.Instantiate<Node3D>();
				AddChild(_modeloRaiz);
				var sombraSuper = (_esMovil || _esGpuIntegrada)
					? GeometryInstance3D.ShadowCastingSetting.Off
					: GeometryInstance3D.ShadowCastingSetting.On;
				ConfigurarMaterialesSuperdeportivoRecursivo(_modeloRaiz, sombraSuper);
			}
			for (int i = 0; i < 4; i++)
			{
				float sx = (i == 0 || i == 2) ? -Spec.Dim.X * 0.41f : Spec.Dim.X * 0.41f;
				float sz = (i < 2) ? -Spec.Dim.Z * 0.30f : Spec.Dim.Z * 0.30f;
				_ruedasPosLocal[i] = new Vector3(sx, 0.34f, sz);
			}

			// Dos llamas aditivas de escape Nitro en la zaga del superdeportivo
			var coneMesh = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.13f, Height = 0.92f, RadialSegments = 8, Rings = 1 };
			var matLlama = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.20f, 0.85f, 1.0f, 0.90f),
				EmissionEnabled = true,
				Emission = new Color(0.18f, 0.78f, 1.0f),
				EmissionEnergyMultiplier = 3.6f,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				BlendMode = BaseMaterial3D.BlendModeEnum.Add,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled
			};
			float zEsc = Spec.Dim.Z * 0.49f;
			_llamaNitroIzq = new MeshInstance3D { Mesh = coneMesh, Position = new Vector3(-0.38f, 0.30f, zEsc + 0.42f), Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f), MaterialOverride = matLlama, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
			_llamaNitroDer = new MeshInstance3D { Mesh = coneMesh, Position = new Vector3(0.38f, 0.30f, zEsc + 0.42f), Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f), MaterialOverride = matLlama, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
			AddChild(_llamaNitroIzq);
			AddChild(_llamaNitroDer);

			if (_matsFrenoSuper.Count == 0)
			{
				float zColaS = Spec.Dim.Z * 0.495f;
				float yColaS = Spec.Dim.Y * 0.52f;
				float xColaS = Spec.Dim.X * 0.34f;
				_luzFrenoIzq = new MeshInstance3D { Mesh = _sharedStopMesh, Position = new Vector3(-xColaS, yColaS, zColaS), MaterialOverride = _sharedMatFrenoOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 120.0f };
				_luzFrenoDer = new MeshInstance3D { Mesh = _sharedStopMesh, Position = new Vector3(xColaS, yColaS, zColaS), MaterialOverride = _sharedMatFrenoOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 120.0f };
				AddChild(_luzFrenoIzq);
				AddChild(_luzFrenoDer);
			}
			return;
		}
		if (escena != null)
		{
			_modeloRaiz = escena.Instantiate<Node3D>();
			AddChild(_modeloRaiz);

			Node rootVeh = _modeloRaiz.GetNodeOrNull("VehicleRoot") ?? _modeloRaiz;
			_bodyMesh = rootVeh.GetNodeOrNull<MeshInstance3D>("Body");
			string[] wNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
			for (int i = 0; i < 4; i++)
			{
				_ruedas[i] = rootVeh.GetNodeOrNull<Node3D>(wNames[i]);
				if (_ruedas[i] != null)
				{
					_ruedasPosLocal[i] = _ruedas[i].Position;
				}
			}

			float visRangeVeh = EsAutobus ? 0.0f : (_esMovil ? 92.0f : (_esGpuIntegrada ? 132.0f : 230.0f));
			_visRangeVehBase = visRangeVeh;
			var sombraVeh = (_esMovil || _esGpuIntegrada)
				? GeometryInstance3D.ShadowCastingSetting.Off
				: GeometryInstance3D.ShadowCastingSetting.On;

			if (_bodyMesh != null && _bodyMesh.Mesh != null)
			{
				_bodyMesh.VisibilityRangeEnd = visRangeVeh;
				_bodyMesh.CastShadow = sombraVeh;
				for (int s = 0; s < _bodyMesh.Mesh.GetSurfaceCount(); s++)
				{
					var matBase = _bodyMesh.Mesh.SurfaceGetMaterial(s);
					if (matBase == null) continue;
					string mName = matBase.ResourceName ?? "";
					if (!EsAutobus && mName == "Body")
					{
						Texture2D texBody = (matBase as StandardMaterial3D)?.AlbedoTexture;
						if (texBody != null)
						{
							_matCarroceriaShader = new ShaderMaterial { Shader = ObtenerShaderCarroceria() };
							_matCarroceriaShader.SetShaderParameter("tex_body", texBody);
							_matCarroceriaShader.SetShaderParameter("paint_color", colorPintura);
							_matCarroceriaShader.SetShaderParameter("damage_amount", 0.0f);
							_matCarroceriaShader.SetShaderParameter("charred", 0.0f);
							_matCarroceriaShader.SetShaderParameter("ember_heat", 0.0f);
							_bodyMesh.SetSurfaceOverrideMaterial(s, _matCarroceriaShader);
						}
						else
						{
							_matCarroceriaFallback = new StandardMaterial3D
							{
								AlbedoColor = colorPintura,
								Metallic = 0.20f,
								Roughness = 0.28f
							};
							_bodyMesh.SetSurfaceOverrideMaterial(s, _matCarroceriaFallback);
						}
					}
					else if (!EsAutobus && mName == "Glass")
					{
						_matVidrio = new StandardMaterial3D
						{
							AlbedoColor = new Color(0.28f, 0.42f, 0.54f, 0.24f),
							Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
							Metallic = 0.12f,
							Roughness = 0.10f,
							CullMode = BaseMaterial3D.CullModeEnum.Disabled
						};
						_bodyMesh.SetSurfaceOverrideMaterial(s, _matVidrio);
					}
					else if (EsAutobus && mName == "BusGlass")
					{
						_matVidrio = new StandardMaterial3D
						{
							AlbedoColor = new Color(0.22f, 0.34f, 0.44f, 0.28f),
							Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
							Metallic = 0.10f,
							Roughness = 0.12f,
							CullMode = BaseMaterial3D.CullModeEnum.Disabled
						};
						_bodyMesh.SetSurfaceOverrideMaterial(s, _matVidrio);
					}
					else if (!EsAutobus && mName == "Optics")
					{
						var dup = matBase.Duplicate() as StandardMaterial3D;
						if (dup != null)
						{
							dup.Metallic = 0.10f;
							dup.Roughness = 0.18f;
							dup.EmissionEnabled = true;
							dup.Emission = new Color(1.0f, 0.95f, 0.78f);
							dup.EmissionEnergyMultiplier = 0.0f;
							_matOptics = dup;
							_bodyMesh.SetSurfaceOverrideMaterial(s, dup);
						}
					}
					else if (EsAutobus && mName == "BusOpaque" && matBase is StandardMaterial3D busMat)
					{
						var dupB = busMat.Duplicate() as StandardMaterial3D;
						if (dupB != null)
						{
							dupB.Metallic = 0.14f;
							dupB.Roughness = 0.42f;
							_matCarroceriaFallback = dupB;
							_bodyMesh.SetSurfaceOverrideMaterial(s, dupB);
						}
					}
				}
			}

			// Ruedas: distancia LOD + material compartido (cero duplicados por rueda!)
			for (int i = 0; i < 4; i++)
			{
				if (_ruedas[i] is MeshInstance3D wMi && wMi.Mesh != null)
				{
					wMi.VisibilityRangeEnd = visRangeVeh;
					wMi.CastShadow = sombraVeh;
					if (!EsAutobus)
					{
						for (int s = 0; s < wMi.Mesh.GetSurfaceCount(); s++)
						{
							if (wMi.Mesh.SurfaceGetMaterial(s) is StandardMaterial3D wm)
							{
								if (_sharedMatRueda == null && wm.AlbedoTexture != null)
								{
									var dupW = wm.Duplicate() as StandardMaterial3D;
									if (dupW != null) { dupW.Metallic = 0.16f; dupW.Roughness = 0.65f; _sharedMatRueda = dupW; }
								}
								if (_sharedMatRueda != null) wMi.SetSurfaceOverrideMaterial(s, _sharedMatRueda);
							}
						}
					}
				}
			}
		}

		// Puntos de rueda fallback si faltara algún nodo
		for (int i = 0; i < 4; i++)
		{
			if (_ruedasPosLocal[i] == Vector3.Zero)
			{
				float sx = (i == 0 || i == 2) ? -Spec.Dim.X * 0.40f : Spec.Dim.X * 0.40f;
				float sz = (i < 2) ? -Spec.Dim.Z * 0.30f : Spec.Dim.Z * 0.30f;
				_ruedasPosLocal[i] = new Vector3(sx, EsAutobus ? 0.54f : 0.32f, sz);
			}
		}

		// Luces traseras de freno/noche (malla y materiales 100% compartidos!)
		float zCola = Spec.Dim.Z * 0.495f;
		float yCola = EsAutobus ? 1.05f : Spec.Dim.Y * 0.50f;
		float xCola = Spec.Dim.X * 0.35f;
		float visStop = _esMovil ? 58.0f : (_esGpuIntegrada ? 82.0f : 140.0f);
		_luzFrenoIzq = new MeshInstance3D { Mesh = _sharedStopMesh, Position = new Vector3(-xCola, yCola, zCola), MaterialOverride = _sharedMatFrenoOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visStop };
		_luzFrenoDer = new MeshInstance3D { Mesh = _sharedStopMesh, Position = new Vector3(xCola, yCola, zCola), MaterialOverride = _sharedMatFrenoOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visStop };
		AddChild(_luzFrenoIzq);
		AddChild(_luzFrenoDer);
	}

	private void AsegurarFarosSpotlight()
	{
		if (_faroIzq != null) return;
		float zFrente = -Spec.Dim.Z * 0.49f;
		float yFaro = EsAutobus ? 0.92f : Spec.Dim.Y * 0.44f;
		_faroIzq = CrearSpotlightFaro(new Vector3(-Spec.Dim.X * 0.34f, yFaro, zFrente));
		_faroDer = CrearSpotlightFaro(new Vector3(Spec.Dim.X * 0.34f, yFaro, zFrente));
		AddChild(_faroIzq);
		AddChild(_faroDer);
	}

	private static SpotLight3D CrearSpotlightFaro(Vector3 posLocal)
	{
		return new SpotLight3D
		{
			Position = posLocal,
			Rotation = new Vector3(Mathf.DegToRad(-8.0f), 0.0f, 0.0f),
			LightColor = new Color(1.0f, 0.95f, 0.80f),
			LightEnergy = 2.6f,
			SpotRange = 28.0f,
			SpotAngle = 36.0f,
			ShadowEnabled = false,
			Visible = false
		};
	}

	private void ConstruirCollidersPuertas()
	{
		float yPuerta = EsAutobus ? 1.45f : Mathf.Max(0.68f, Spec.Dim.Y * 0.52f);
		float hPuerta = EsAutobus ? 2.05f : Mathf.Max(0.85f, Spec.Dim.Y * 0.65f);
		float lPuerta = EsAutobus ? 1.45f : 1.35f;

		float zConductor = EsAutobus ? -Spec.Dim.Z * 0.34f : -0.15f;
		_puertaIzqBody = CrearColliderPuerta(-1, new Vector3(-Spec.Dim.X * 0.50f, yPuerta, zConductor), new Vector3(0.26f, hPuerta, lPuerta));
		float zDer = EsAutobus ? -Spec.Dim.Z * 0.36f : -0.15f;
		_puertaDerBody = CrearColliderPuerta(1, new Vector3(Spec.Dim.X * 0.50f, yPuerta, zDer), new Vector3(0.26f, hPuerta, lPuerta));
	}

	private StaticBody3D CrearColliderPuerta(int lado, Vector3 posLocal, Vector3 tam)
	{
		var sb = new StaticBody3D
		{
			Name = lado < 0 ? "PuertaIzq" : "PuertaDer",
			Position = posLocal,
			CollisionLayer = 8, // Capa 4 (bit 3): raycasts de mira/interacción/balas la ven; jugadores/vehículos no se traban
			CollisionMask = 0
		};
		sb.SetMeta("vehiculo_puerta_lado", lado);
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tam } });
		AddChild(sb);
		return sb;
	}

	private void ConstruirConductorVisual()
	{
		if (!TieneConductorNpc && !EsAutobus) return;
		float escalaNpc = Tipo == TipoVehiculoUrbano.Sport ? 0.85f : 1.0f;
		_conductorVisual = new Node3D
		{
			Name = "ConductorNpcSentado",
			Position = ObtenerPosicionAsientoNpc(),
			Scale = new Vector3(escalaNpc, escalaNpc, escalaNpc)
		};
		AddChild(_conductorVisual);

		var matCamisa = EsAutobus ? _sharedMatsCamisa[6] : _sharedMatsCamisa[(int)(GD.Randi() % 6)];
		var matPiel = _sharedMatsPiel[(int)(GD.Randi() % (uint)_sharedMatsPiel.Length)];
		var box = _sharedBox;
		// Solo mostrar el chofer NPC al acercarse o al mirarlo por mira/binoculares/zoom (EstablecerEnfoqueOptico desactiva el límite)
		float visNpc = EsAutobus
			? (_esMovil ? 36.0f : (_esGpuIntegrada ? 52.0f : 80.0f))
			: (_esMovil ? 18.0f : (_esGpuIntegrada ? 26.0f : 38.0f));
		_partesConductor.Clear();

		void AgregarParteNpc(Mesh mesh, Vector3 pos, Vector3 rot, Vector3 scale, Material mat, int rol)
		{
			var mi = new MeshInstance3D
			{
				Mesh = mesh,
				Position = pos,
				Rotation = rot,
				Scale = scale,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visNpc
			};
			_conductorVisual.AddChild(mi);
			_partesConductor.Add((mi, mat, visNpc, rol));
		}

		// Rol: 0=Camisa, 1=Piel, 2=Pelo, 3=Volante
		AgregarParteNpc(box, new Vector3(0.0f, 0.24f, 0.0f), Vector3.Zero, new Vector3(0.42f, 0.46f, 0.24f), matCamisa, 0);
		AgregarParteNpc(box, new Vector3(-0.18f, 0.26f, -0.20f), new Vector3(0.18f, 0.20f, 0.0f), new Vector3(0.11f, 0.11f, 0.36f), matCamisa, 0);
		AgregarParteNpc(box, new Vector3(0.18f, 0.26f, -0.20f), new Vector3(0.18f, -0.20f, 0.0f), new Vector3(0.11f, 0.11f, 0.36f), matCamisa, 0);
		AgregarParteNpc(box, new Vector3(0.0f, 0.58f, -0.02f), Vector3.Zero, new Vector3(0.24f, 0.25f, 0.23f), matPiel, 1);
		AgregarParteNpc(box, new Vector3(0.0f, 0.71f, -0.02f), Vector3.Zero, new Vector3(0.26f, 0.09f, 0.25f), _sharedMatPeloNpc, 2);
		AgregarParteNpc(_sharedVolNpcMesh, new Vector3(0.0f, 0.26f, -0.36f), new Vector3(Mathf.DegToRad(72.0f), 0.0f, 0.0f), Vector3.One, _sharedMatVolNpc, 3);

		// Detalle facial sutil (lentes oscuros mirando al frente) que solo se enciende al enfocar este carro en mira ojo de pez
		_lentesNpcOptica = new MeshInstance3D
		{
			Mesh = box,
			Position = new Vector3(0.0f, 0.60f, -0.145f),
			Scale = new Vector3(0.19f, 0.055f, 0.03f),
			MaterialOverride = _sharedMatVolNpc,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = 0.0f,
			Visible = false
		};
		_conductorVisual.AddChild(_lentesNpcOptica);
	}

	/// <summary>
	/// Activa nitidez óptica temporal del conductor NPC exclusivamente mientras el jugador enfoca este vehículo
	/// con la mira ojo de pez: aclara el parabrisas/ventanas, desactiva el culling por distancia del chofer
	/// y realza suavemente su iluminación interior (0 costo fuera de ese instante).
	/// </summary>
	public void EstablecerEnfoqueOptico(bool activo)
	{
		bool querer = activo && !Destruido && TieneConductorNpc && !OcupadoPorJugador && _conductorVisual != null && IsInstanceValid(_conductorVisual);
		if (_enfoqueOpticoActivo == querer) return;
		_enfoqueOpticoActivo = querer;

		if (querer)
		{
			if (_bodyMesh != null && IsInstanceValid(_bodyMesh)) _bodyMesh.VisibilityRangeEnd = 0.0f;
			for (int i = 0; i < 4; i++)
			{
				if (_ruedas[i] is MeshInstance3D wMi && IsInstanceValid(wMi)) wMi.VisibilityRangeEnd = 0.0f;
			}
			if (_matVidrio != null)
			{
				_vidrioColorPrev = _matVidrio.AlbedoColor;
				_vidrioRoughPrev = _matVidrio.Roughness;
				_vidrioMetalPrev = _matVidrio.Metallic;
				_vidrioPrevGuardado = true;
				_matVidrio.AlbedoColor = new Color(0.42f, 0.58f, 0.70f, 0.03f);
				_matVidrio.Roughness = 0.04f;
				_matVidrio.Metallic = 0.02f;
			}

			for (int i = 0; i < _partesConductor.Count; i++)
			{
				var parte = _partesConductor[i];
				if (parte.Mesh == null || !IsInstanceValid(parte.Mesh)) continue;
				parte.Mesh.VisibilityRangeEnd = 0.0f;
				if (parte.Rol == 0)
				{
					if (_matCamisaOptica == null && parte.MatBase is StandardMaterial3D sb)
					{
						_matCamisaOptica = (StandardMaterial3D)sb.Duplicate();
						_matCamisaOptica.EmissionEnabled = true;
						_matCamisaOptica.Emission = sb.AlbedoColor;
						_matCamisaOptica.EmissionEnergyMultiplier = 0.62f;
					}
					if (_matCamisaOptica != null) parte.Mesh.MaterialOverride = _matCamisaOptica;
				}
				else if (parte.Rol == 1)
				{
					if (_matPielOptica == null && parte.MatBase is StandardMaterial3D sb)
					{
						_matPielOptica = (StandardMaterial3D)sb.Duplicate();
						_matPielOptica.EmissionEnabled = true;
						_matPielOptica.Emission = sb.AlbedoColor;
						_matPielOptica.EmissionEnergyMultiplier = 0.75f;
					}
					if (_matPielOptica != null) parte.Mesh.MaterialOverride = _matPielOptica;
				}
				else if (parte.Rol == 2)
				{
					if (_matPeloOptica == null && parte.MatBase is StandardMaterial3D sb)
					{
						_matPeloOptica = (StandardMaterial3D)sb.Duplicate();
						_matPeloOptica.EmissionEnabled = true;
						_matPeloOptica.Emission = sb.AlbedoColor;
						_matPeloOptica.EmissionEnergyMultiplier = 0.35f;
					}
					if (_matPeloOptica != null) parte.Mesh.MaterialOverride = _matPeloOptica;
				}
			}
			if (_lentesNpcOptica != null && IsInstanceValid(_lentesNpcOptica)) _lentesNpcOptica.Visible = true;
		}
		else
		{
			if (_bodyMesh != null && IsInstanceValid(_bodyMesh)) _bodyMesh.VisibilityRangeEnd = _visRangeVehBase;
			for (int i = 0; i < 4; i++)
			{
				if (_ruedas[i] is MeshInstance3D wMi && IsInstanceValid(wMi)) wMi.VisibilityRangeEnd = _visRangeVehBase;
			}
			if (_matVidrio != null && _vidrioPrevGuardado && !Destruido)
			{
				_matVidrio.AlbedoColor = _vidrioColorPrev;
				_matVidrio.Roughness = _vidrioRoughPrev;
				_matVidrio.Metallic = _vidrioMetalPrev;
			}
			_vidrioPrevGuardado = false;

			for (int i = 0; i < _partesConductor.Count; i++)
			{
				var parte = _partesConductor[i];
				if (parte.Mesh == null || !IsInstanceValid(parte.Mesh)) continue;
				parte.Mesh.VisibilityRangeEnd = parte.VisBase;
				parte.Mesh.MaterialOverride = parte.MatBase;
			}
			if (_lentesNpcOptica != null && IsInstanceValid(_lentesNpcOptica)) _lentesNpcOptica.Visible = false;
		}
	}

	/// <summary>
	/// Cabina 1ª persona ([V]) iluminada, despejada y con volante 3D giratorio en los 8 carros y el autobús.
	/// Permite ver el volante girar con A/D, el tablero con indicadores vivos y el capó real pintado del vehículo.
	/// </summary>
	private void ConstruirCabina1P()
	{
		Vector3 camOff = ObtenerOffsetCamara1P();
		_cabina1P = new Node3D
		{
			Name = "CabinaPrimeraPersona",
			Position = camOff,
			Visible = false
		};
		AddChild(_cabina1P);

		var matTablero = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.22f, 0.26f), Roughness = 0.72f, Metallic = 0.08f };
		var matAcento = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.50f, 0.56f), Roughness = 0.36f, Metallic = 0.45f };
		var matCuero = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.18f), Roughness = 0.55f, Metallic = 0.10f };
		var matMarcaTop = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.18f, 0.14f),
			EmissionEnabled = true,
			Emission = new Color(0.95f, 0.16f, 0.12f),
			EmissionEnergyMultiplier = 0.55f,
			Roughness = 0.40f
		};
		var matPantalla = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.08f, 0.11f), Roughness = 0.30f };
		var matVel = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.16f, 0.86f, 0.98f),
			EmissionEnabled = true,
			Emission = new Color(0.14f, 0.84f, 1.0f),
			EmissionEnergyMultiplier = 1.6f
		};
		_matBarraHp1P = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.20f, 0.90f, 0.36f),
			EmissionEnabled = true,
			Emission = new Color(0.20f, 0.90f, 0.36f),
			EmissionEnergyMultiplier = 1.4f
		};
		var matMarco = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.20f, 0.23f), Roughness = 0.78f };
		var matEspejo = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.68f, 0.78f), Metallic = 0.75f, Roughness = 0.12f };

		float anchoDash = EsAutobus ? 2.25f : 1.44f;
		float offsetDer = EsAutobus ? 0.52f : 0.22f;
		float zDash = EsAutobus ? -0.86f : -0.66f;
		float yDash = EsAutobus ? -0.50f : -0.36f;

		// Cuerpo superior del tablero
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(anchoDash, 0.16f, 0.28f) },
			Position = new Vector3(offsetDer, yDash - 0.04f, zDash),
			MaterialOverride = matTablero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// Moldura cromada horizontal del tablero
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(anchoDash - 0.04f, 0.018f, 0.02f) },
			Position = new Vector3(offsetDer, yDash + 0.025f, zDash + 0.142f),
			MaterialOverride = matAcento,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		// Visera del cuadro de instrumentos (directamente frente al piloto X = 0)
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.125f, 0.15f) },
			Position = new Vector3(0.0f, yDash + 0.068f, zDash + 0.035f),
			MaterialOverride = matTablero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// Panel oscuro de instrumentos + barras luminosas vivas de Velocidad y Salud
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.090f, 0.014f) },
			Position = new Vector3(0.0f, yDash + 0.070f, zDash + 0.112f),
			MaterialOverride = matPantalla,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_barraVel1P = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.020f, 0.012f) },
			Position = new Vector3(0.0f, yDash + 0.088f, zDash + 0.120f),
			MaterialOverride = matVel,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_cabina1P.AddChild(_barraVel1P);

		_barraHp1P = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.018f, 0.012f) },
			Position = new Vector3(0.0f, yDash + 0.052f, zDash + 0.120f),
			MaterialOverride = _matBarraHp1P,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_cabina1P.AddChild(_barraHp1P);

		// Conjunto coaxial Soporte + Columna + Volante 3D (eje Z del soporte es exactamente el eje de giro del volante en TODOS los vehículos)
		float rVolOut = EsAutobus ? 0.205f : 0.165f;
		float rVolIn = EsAutobus ? 0.175f : 0.138f;
		float inclinaVolDeg = EsAutobus ? 32.0f : 18.0f;
		_soporteVolante1P = new Node3D
		{
			Name = "SoporteVolante1P",
			Position = new Vector3(0.0f, EsAutobus ? -0.30f : -0.205f, EsAutobus ? -0.50f : -0.43f),
			Rotation = new Vector3(Mathf.DegToRad(inclinaVolDeg), 0.0f, 0.0f)
		};
		_cabina1P.AddChild(_soporteVolante1P);

		// Eje/columna de dirección 100% coaxial detrás del centro del volante conectando limpio al tablero
		_soporteVolante1P.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.028f, BottomRadius = 0.036f, Height = 0.28f, RadialSegments = 12 },
			Position = new Vector3(0.0f, 0.0f, -0.15f),
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matCuero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// Collarín fijo de la columna de dirección (base de palancas detrás del volante)
		_soporteVolante1P.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.048f, BottomRadius = 0.052f, Height = 0.06f, RadialSegments = 12 },
			Position = new Vector3(0.0f, 0.0f, -0.055f),
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matTablero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		// Volante 3D giratorio montado exactamente en el origen (0,0,0) del eje de la columna: rota SOLO en Z puro sin bamboleo
		_volante1P = new Node3D
		{
			Name = "Volante1P",
			Position = Vector3.Zero,
			Rotation = Vector3.Zero
		};
		_soporteVolante1P.AddChild(_volante1P);

		// Aro principal del volante (TorusMesh en plano XZ -> rotado 90° en X queda vertical frente al conductor!)
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = rVolIn, OuterRadius = rVolOut, Rings = 24, RingSegments = 10 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matCuero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// Marca roja superior a las 12 en punto para notar al instante cada giro del volante
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.032f, 0.032f, 0.036f) },
			Position = new Vector3(0.0f, (rVolIn + rVolOut) * 0.5f, 0.0f),
			MaterialOverride = matMarcaTop,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// 3 radios metálicos (izquierdo, derecho, inferior)
		float largoRadio = rVolIn * 0.96f;
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(largoRadio * 2.0f, 0.028f, 0.018f) },
			Position = new Vector3(0.0f, -0.012f, -0.008f),
			MaterialOverride = matAcento,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.030f, largoRadio, 0.018f) },
			Position = new Vector3(0.0f, -largoRadio * 0.5f, -0.008f),
			MaterialOverride = matAcento,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		// Centro de la bocina + emblema plateado
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.052f, BottomRadius = 0.056f, Height = 0.036f, RadialSegments = 14 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			Position = new Vector3(0.0f, 0.0f, 0.004f),
			MaterialOverride = matCuero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_volante1P.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.008f, RadialSegments = 12 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			Position = new Vector3(0.0f, 0.0f, 0.024f),
			MaterialOverride = matAcento,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		// Parales delgados del parabrisas + espejo retrovisor (enmarcan la cabina panorámica sin tapar la calle ni oscurecer!)
		float xPilIzq = EsAutobus ? -0.76f : -0.58f;
		float xPilDer = EsAutobus ? 1.62f : 0.90f;
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.045f, EsAutobus ? 1.04f : 0.84f, 0.05f) },
			Position = new Vector3(xPilIzq, EsAutobus ? 0.06f : 0.08f, zDash + 0.04f),
			Rotation = new Vector3(Mathf.DegToRad(EsAutobus ? -6.0f : -26.0f), 0.0f, Mathf.DegToRad(EsAutobus ? -3.0f : -8.0f)),
			MaterialOverride = matMarco,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.045f, EsAutobus ? 1.04f : 0.84f, 0.05f) },
			Position = new Vector3(xPilDer, EsAutobus ? 0.06f : 0.08f, zDash + 0.04f),
			Rotation = new Vector3(Mathf.DegToRad(EsAutobus ? -6.0f : -26.0f), 0.0f, Mathf.DegToRad(EsAutobus ? 3.0f : 8.0f)),
			MaterialOverride = matMarco,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		if (EsAutobus)
		{
			// Visera superior panorámica del autobús (alta y limpia para visibilidad 100% despejada)
			_cabina1P.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3((xPilDer - xPilIzq) + 0.10f, 0.06f, 0.14f) },
				Position = new Vector3((xPilIzq + xPilDer) * 0.5f, 0.56f, zDash + 0.04f),
				MaterialOverride = matMarco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		// Espejo retrovisor superior derecho
		float xEsp = EsAutobus ? 0.44f : 0.24f;
		float yEsp = EsAutobus ? 0.46f : 0.33f;
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.20f, 0.055f, 0.022f) },
			Position = new Vector3(xEsp, yEsp, zDash + 0.10f),
			Rotation = new Vector3(0.0f, Mathf.DegToRad(-12.0f), 0.0f),
			MaterialOverride = matMarco,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabina1P.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.042f, 0.008f) },
			Position = new Vector3(xEsp, yEsp, zDash + 0.114f),
			Rotation = new Vector3(0.0f, Mathf.DegToRad(-12.0f), 0.0f),
			MaterialOverride = matEspejo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		// Parabrisas delantero 1ª persona que se tiñe de rojo / agrietado proporcionalmente al recibir choques fuertes
		_matParabrisasRojo1P = new ShaderMaterial { Shader = ObtenerShaderParabrisasRojo() };
		_matParabrisasRojo1P.SetShaderParameter("impact_red", _intensidadRojoParabrisas);
		_matParabrisasRojo1P.SetShaderParameter("impact_uv", _uvGolpeParabrisas);
		_parabrisasRojo1P = new MeshInstance3D
		{
			Name = "ParabrisasImpactoRojo1P",
			Mesh = new QuadMesh { Size = new Vector2((xPilDer - xPilIzq) + 0.06f, 0.88f) },
			Position = new Vector3((xPilIzq + xPilDer) * 0.5f, 0.08f, zDash + 0.055f),
			Rotation = new Vector3(Mathf.DegToRad(EsAutobus ? -8.0f : -26.0f), 0.0f, 0.0f),
			MaterialOverride = _matParabrisasRojo1P,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = _intensidadRojoParabrisas > 0.02f
		};
		_cabina1P.AddChild(_parabrisasRojo1P);
	}

	/// <summary>
	/// Tiñe el vidrio delantero del vehículo en rojo proporcionalmente a la magnitud del impacto cuando el jugador está adentro.
	/// Solo se activa si el golpe realmente lo amerita (impacto moderado-fuerte o violento).
	/// </summary>
	private void RegistrarGolpeParabrisas(float magnitud, float ladoX = 0.0f)
	{
		if (!OcupadoPorJugador || Destruido) return;
		float mag = Mathf.Clamp(magnitud, 0.0f, 1.0f);
		if (mag < 0.16f) return;

		// Acumula severidad si recibe varios choques fuertes seguidos (un choque leve jamás lo mancha)
		_intensidadRojoParabrisas = Mathf.Clamp(Mathf.Max(_intensidadRojoParabrisas, mag) + (_intensidadRojoParabrisas > 0.05f ? mag * 0.28f : 0.0f), 0.0f, 1.0f);
		float uX = Mathf.Clamp(0.42f + ladoX * 0.18f + (float)GD.RandRange(-0.07, 0.07), 0.18f, 0.82f);
		float uY = Mathf.Clamp(0.48f + (float)GD.RandRange(-0.10, 0.10), 0.25f, 0.72f);
		_uvGolpeParabrisas = new Vector2(uX, uY);
		ActualizarParabrisasRojo();
	}

	private void ActualizarParabrisasRojo()
	{
		if (_matParabrisasRojo1P != null)
		{
			_matParabrisasRojo1P.SetShaderParameter("impact_red", _intensidadRojoParabrisas);
			_matParabrisasRojo1P.SetShaderParameter("impact_uv", _uvGolpeParabrisas);
		}
		if (_parabrisasRojo1P != null)
		{
			_parabrisasRojo1P.Visible = OcupadoPorJugador && VistaPrimeraPersona && !Destruido && _intensidadRojoParabrisas > 0.02f;
		}
		ActualizarVisibilidadCabina1P();
	}

	private void ActualizarVisibilidadCabina1P()
	{
		bool mostrar1P = OcupadoPorJugador && VistaPrimeraPersona && !Destruido;
		if (mostrar1P && !_cabina1PConstruida)
		{
			_cabina1PConstruida = true;
			ConstruirCabina1P();
		}
		if (_cabina1P != null) _cabina1P.Visible = mostrar1P;
		// En 1ª persona del autobús o superdeportivo ocultar carrocería exterior para vista panorámica 100% limpia
		if (EsAutobus || EsSuperdeportivo)
		{
			if (EsSuperdeportivo && _modeloRaiz != null && IsInstanceValid(_modeloRaiz)) _modeloRaiz.Visible = !mostrar1P;
			if (_bodyMesh != null && IsInstanceValid(_bodyMesh)) _bodyMesh.Visible = !mostrar1P;
			var cajaLed = GetNodeOrNull<Node3D>("CajaLetreroRuta");
			if (cajaLed != null) cajaLed.Visible = !mostrar1P;
			var pantLed = GetNodeOrNull<Node3D>("LetreroRutaSectorZero");
			if (pantLed != null) pantLed.Visible = !mostrar1P;
		}
		// En 1ª persona quitar el tinte del parabrisas externo para visión 100% nítida y luminosa
		if (_matVidrio != null)
		{
			if (Destruido)
			{
				// Cristales reventados al explotar!
				_matVidrio.AlbedoColor = new Color(0.18f, 0.18f, 0.18f, 0.04f);
				_matVidrio.Roughness = 0.95f;
				return;
			}
			float dano = 1.0f - SaludPorcentaje;
			float alphaBase = EsAutobus ? 0.28f : 0.24f;
			float alphaCrack = dano > 0.25f ? Mathf.Clamp((dano - 0.25f) * 0.30f, 0.0f, 0.22f) : 0.0f;
			float rojo = Mathf.Clamp(_intensidadRojoParabrisas, 0.0f, 1.0f);
			if (mostrar1P)
			{
				_matVidrio.AlbedoColor = new Color(
					Mathf.Lerp(0.82f, 0.84f, rojo),
					Mathf.Lerp(0.88f, 0.08f, rojo),
					Mathf.Lerp(0.92f, 0.08f, rojo),
					Mathf.Clamp(alphaCrack * 0.35f + rojo * 0.26f, 0.0f, 0.52f)
				);
			}
			else
			{
				Color colNormal = new Color(0.28f + alphaCrack * 0.6f, 0.42f + alphaCrack * 0.4f, 0.54f + alphaCrack * 0.3f, Mathf.Clamp(alphaBase + alphaCrack, 0.20f, 0.55f));
				Color colRojoExt = new Color(0.76f, 0.04f, 0.04f, Mathf.Clamp(alphaBase + rojo * 0.48f, 0.24f, 0.78f));
				_matVidrio.AlbedoColor = colNormal.Lerp(colRojoExt, rojo);
			}
			_matVidrio.Roughness = Mathf.Lerp(0.10f, 0.58f, Mathf.Clamp(Mathf.Max(dano * 1.2f, rojo * 0.7f), 0.0f, 1.0f));
			if (_parabrisasRojo1P != null)
			{
				_parabrisasRojo1P.Visible = mostrar1P && rojo > 0.02f;
			}
		}
	}

	private void ActualizarVisibilidadConductor()
	{
		if (TieneConductorNpc && _conductorVisual == null && !Destruido)
		{
			ConstruirConductorVisual();
		}
		if (_conductorVisual != null)
		{
			_conductorVisual.Visible = !Destruido && !OcupadoPorJugador && TieneConductorNpc;
		}
	}

	private void ActualizarVisualesDano(float intensidadGolpe = 0.0f, float ladoX = 0.0f)
	{
		float dmg = Mathf.Clamp(1.0f - SaludPorcentaje, 0.0f, 1.0f);
		if (_matCarroceriaShader != null)
		{
			_matCarroceriaShader.SetShaderParameter("damage_amount", dmg);
			_matCarroceriaShader.SetShaderParameter("charred", Destruido ? 1.0f : 0.0f);
		}
		else if (_matCarroceriaFallback != null && !Destruido)
		{
			float osc = Mathf.Lerp(1.0f, 0.84f, dmg);
			_matCarroceriaFallback.AlbedoColor = EsAutobus
				? new Color(osc, osc, osc)
				: new Color(_colorBasePintura.R * osc, _colorBasePintura.G * osc, _colorBasePintura.B * osc);
			_matCarroceriaFallback.Roughness = Mathf.Lerp(0.32f, 0.82f, dmg);
		}

		// Abolladura / encogimiento progresivo visible en el chasis al chocar
		if (intensidadGolpe > 0.05f && _modeloRaiz != null && !Destruido)
		{
			_deformCompresionZ = Mathf.Clamp(_deformCompresionZ + intensidadGolpe * 0.028f, 0.0f, 0.085f);
			_deformPitch = Mathf.Clamp(_deformPitch + intensidadGolpe * 0.018f, -0.045f, 0.055f);
			float signoLado = Mathf.Abs(ladoX) > 0.15f ? Mathf.Sign(ladoX) : (GD.Randf() < 0.5f ? -1.0f : 1.0f);
			_deformRoll = Mathf.Clamp(_deformRoll + signoLado * intensidadGolpe * 0.022f, -0.055f, 0.055f);
			AplicarTransformVisualModelo();
		}

		ActualizarVisibilidadCabina1P();
	}

	private void AplicarTransformVisualModelo()
	{
		if (_modeloRaiz == null) return;
		float bajaCaucho = EsAutobus ? 0.11f : 0.075f;
		// Si está estacionado congelado, reflejar el leve descenso (~7.5cm) e inclinación exacta de los cauchos ponchados
		float dropY = 0.0f;
		float tiltCauchoX = 0.0f;
		float tiltCauchoZ = 0.0f;
		if (Freeze && _cauchosPonchadosCount > 0)
		{
			dropY = -bajaCaucho * (_cauchosPonchadosCount * 0.25f);
			float fl = _cauchoPonchado[0] ? 1.0f : 0.0f;
			float fr = _cauchoPonchado[1] ? 1.0f : 0.0f;
			float rl = _cauchoPonchado[2] ? 1.0f : 0.0f;
			float rr = _cauchoPonchado[3] ? 1.0f : 0.0f;
			tiltCauchoZ = ((fl + rl) - (fr + rr)) * 0.028f;
			tiltCauchoX = ((rl + rr) - (fl + fr)) * 0.018f;
		}
		_modeloRaiz.Position = new Vector3(0.0f, dropY, 0.0f);
		_modeloRaiz.Scale = new Vector3(1.0f + _deformCompresionZ * 0.25f, 1.0f - _deformCompresionZ * 0.16f, 1.0f - _deformCompresionZ);
		_modeloRaiz.Rotation = new Vector3(
			_deformPitch + tiltCauchoX + _recoilVisual * 0.018f,
			0.0f,
			_deformRoll + tiltCauchoZ + _recoilVisual * _recoilLado * 0.028f
		);
	}

	private bool ReventarCaucho(int idx, Vector3 puntoImpacto)
	{
		if (idx < 0 || idx >= 4 || _cauchoPonchado[idx]) return false;
		_cauchoPonchado[idx] = true;
		_cauchosPonchadosCount++;

		if (_ruedas[idx] != null && IsInstanceValid(_ruedas[idx]))
		{
			// Caucho desinflado apoyado en el rin (ligero aplastamiento visual)
			_ruedas[idx].Scale = new Vector3(1.06f, 0.84f, 0.84f);
			_ruedas[idx].Position = _ruedasPosLocal[idx] + new Vector3(0.0f, EsAutobus ? -0.05f : -0.035f, 0.0f);
		}

		// VFX de caucho reventado (nube oscura de caucho + chispas del rin) + audio específico
		_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.3f + (puntoImpacto - GlobalPosition).Normalized() * 1.2f, 0.16f, 0.72f, 0.42f, new Color(0.14f, 0.14f, 0.15f, 0.75f), false);
		_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.8f, 0.09f, 0.30f, 0.20f, new Color(1.0f, 0.82f, 0.28f, 0.92f), true);
		_gestor?.Audio?.ReproducirReventonCaucho(puntoImpacto);
		AplicarTransformVisualModelo();
		return true;
	}

	private int DetectarCauchoImpactado(Vector3 puntoImpacto)
	{
		Vector3 localHit = GlobalTransform.AffineInverse() * puntoImpacto;
		float radioRueda = EsAutobus ? 0.52f : 0.31f;
		if (localHit.Y > radioRueda * 2.25f) return -1;
		float radSq = (radioRueda * 1.55f) * (radioRueda * 1.55f);
		int mejor = -1;
		float bestSq = radSq;
		for (int i = 0; i < 4; i++)
		{
			if (_cauchoPonchado[i]) continue;
			Vector3 wp = _ruedasPosLocal[i];
			float dx = localHit.X - wp.X;
			float dy = localHit.Y - wp.Y;
			float dz = localHit.Z - wp.Z;
			float dSq = dx * dx + dy * dy + dz * dz;
			if (dSq < bestSq)
			{
				bestSq = dSq;
				mejor = i;
			}
		}
		return mejor;
	}

	public static VehiculoUrbano ResolverDesdeCollider(Node col, out int ladoPuerta, out bool esPuerta)
	{
		ladoPuerta = 0;
		esPuerta = false;
		if (col == null) return null;
		if (col is VehiculoUrbano vuDirecto) return vuDirecto;
		if (col.HasMeta("vehiculo_puerta_lado") && col.GetParent() is VehiculoUrbano vuPuerta)
		{
			ladoPuerta = (int)col.GetMeta("vehiculo_puerta_lado");
			esPuerta = true;
			return vuPuerta;
		}
		return null;
	}

	public Node3D ObtenerRaizModelo() => _modeloRaiz;

	/// <summary>
	/// Procesa un golpe cuerpo a cuerpo realista (cuchillo o palanca):
	/// - Vidrios/parabrisas se revientan al primer golpe.
	/// - Cauchos se ponchan si se golpea la rueda.
	/// - Cuchillo jamás hace explotar ni incendia un vehículo.
	/// - Palanca abolla, daña focos y tras múltiples golpes inutiliza mecánicamente el vehículo (sin explosión).
	/// </summary>
	public bool RecibirGolpeMelee(
		bool esPalanca,
		Vector3 puntoImpacto,
		Vector3 normalImpacto,
		Vector3 impulso,
		GestorDestruccion gestor,
		out bool rompioVidrio,
		out bool ponchCaucho)
	{
		rompioVidrio = false;
		ponchCaucho = false;
		if (Destruido || Desintegrado) return true;
		_gestor = gestor ?? _gestor;

		Transform3D inv = GlobalTransform.AffineInverse();
		Vector3 lp = inv * puntoImpacto;
		Vector3 ln = (inv.Basis * normalImpacto).Normalized();

		// 1. Impacto en vidrio / parabrisas / ventanilla (zona de ventanas sobre la cintura de puerta, no techo plano horizontal)
		float minYVidrio = Spec.Dim.Y * (EsAutobus ? 0.44f : 0.56f);
		float maxYVidrio = Spec.Dim.Y * 0.96f;
		float minZVidrio = EsAutobus ? -Spec.Dim.Z * 0.49f : -Spec.Dim.Z * 0.42f;
		float maxZVidrio = EsAutobus ? Spec.Dim.Z * 0.48f : Spec.Dim.Z * 0.38f;
		bool enCabinaY = lp.Y >= minYVidrio && lp.Y <= maxYVidrio && ln.Y < 0.82f;
		bool enCabinaZ = lp.Z >= minZVidrio && lp.Z <= maxZVidrio;
		if (enCabinaY && enCabinaZ && !VidriosRotos)
		{
			VidriosRotos = true;
			rompioVidrio = true;
			if (_matVidrio != null)
			{
				_matVidrio.AlbedoColor = new Color(0.14f, 0.16f, 0.18f, 0.06f);
				_matVidrio.Roughness = 0.94f;
			}
			_gestor?.Audio?.ReproducirVidrioRoto(puntoImpacto);
			Vector3 dirExp = (normalImpacto + Vector3.Up * 0.45f).Normalized();
			_gestor?.CrearPuffVfx(puntoImpacto, dirExp * 2.2f, 0.18f, 0.78f, 0.36f, new Color(0.80f, 0.92f, 1.0f, 0.80f), false);
			_gestor?.CrearPuffVfx(puntoImpacto, dirExp * 1.4f + Vector3.Up * 0.8f, 0.12f, 0.50f, 0.28f, new Color(0.92f, 0.96f, 1.0f, 0.85f), false);
			DespertarFisica();
			ApplyImpulse(impulso * (esPalanca ? 22.0f : 7.5f), puntoImpacto - GlobalPosition);
			return false;
		}

		// 2. Impacto directo en caucho
		int ruedaHit = DetectarCauchoImpactado(puntoImpacto);
		if (ruedaHit >= 0)
		{
			ponchCaucho = ReventarCaucho(ruedaHit, puntoImpacto);
			DespertarFisica();
			ApplyImpulse(impulso * (esPalanca ? 20.0f : 6.0f), puntoImpacto - GlobalPosition);
			return false;
		}

		float ladoLocal = Mathf.Clamp(lp.X / Mathf.Max(0.4f, Spec.Dim.X * 0.5f), -1.0f, 1.0f);

		// 3. Cuchillo en carrocería metálica: solo raya pintura + chispas leves, NUNCA destruye ni explota el carro
		if (!esPalanca)
		{
			DespertarFisica();
			ApplyImpulse(impulso * 4.5f, puntoImpacto - GlobalPosition);
			ActualizarVisualesDano(0.08f, ladoLocal);
			if (VidriosRotos && _matVidrio != null)
			{
				_matVidrio.AlbedoColor = new Color(0.14f, 0.16f, 0.18f, 0.06f);
				_matVidrio.Roughness = 0.94f;
			}
			return false;
		}

		// 4. Palanca (Crowbar) en carrocería / faros: abolla, daña motor progresivamente e inutiliza sin explotar
		DespertarFisica();
		ApplyImpulse(impulso * 32.0f, puntoImpacto - GlobalPosition);

		bool enZonaFocos = Mathf.Abs(lp.Z) >= Spec.Dim.Z * 0.39f && lp.Y >= 0.30f && lp.Y <= Spec.Dim.Y * 0.56f;
		if (enZonaFocos && _matOptics != null && _matOptics.EmissionEnergyMultiplier > 0.05f)
		{
			_matOptics.EmissionEnergyMultiplier = 0.0f;
			if (_faroIzq != null) _faroIzq.Visible = false;
			if (_faroDer != null) _faroDer.Visible = false;
			_gestor?.Audio?.ReproducirVidrioRoto(puntoImpacto);
			rompioVidrio = true;
		}

		float danoGolpe = EsAutobus ? 24.0f : 22.0f;
		Salud = Mathf.Max(0.0f, Salud - danoGolpe);
		ActualizarVisualesDano(0.45f, ladoLocal);
		if (VidriosRotos && _matVidrio != null)
		{
			_matVidrio.AlbedoColor = new Color(0.14f, 0.16f, 0.18f, 0.06f);
			_matVidrio.Roughness = 0.94f;
		}

		if (Salud <= SaludMax * 0.50f)
		{
			Vector3 capot = GlobalPosition + GlobalTransform.Basis.Z * (Spec.Dim.Z * 0.34f) + Vector3.Up * (Spec.Dim.Y * 0.58f);
			_gestor?.CrearPuffVfx(capot, Vector3.Up * 1.9f, 0.24f, 0.95f, 0.58f, new Color(0.24f, 0.24f, 0.26f, 0.66f), false);
		}

		if (Salud <= 0.0f)
		{
			InutilizarPorGolpes(puntoImpacto);
			return true;
		}
		return false;
	}

	private void InutilizarPorGolpes(Vector3 puntoImpacto)
	{
		if (Destruido) return;
		Destruido = true;
		Ardiendo = false;
		VidriosRotos = true;
		Salud = 0.0f;
		_velAdelante = 0.0f;

		if (_faroIzq != null) _faroIzq.Visible = false;
		if (_faroDer != null) _faroDer.Visible = false;
		if (_matOptics != null) _matOptics.EmissionEnergyMultiplier = 0.0f;
		if (_matVidrio != null)
		{
			_matVidrio.AlbedoColor = new Color(0.14f, 0.16f, 0.18f, 0.06f);
			_matVidrio.Roughness = 0.94f;
		}
		if (_matCarroceriaShader != null)
		{
			_matCarroceriaShader.SetShaderParameter("damage", 1.0f);
			_matCarroceriaShader.SetShaderParameter("charred", 0.42f);
		}

		TieneConductorNpc = false;
		if (_conductorVisual != null && IsInstanceValid(_conductorVisual)) _conductorVisual.Visible = false;
		ActualizarVisibilidadCabina1P();

		Vector3 humoMotor = GlobalPosition + GlobalTransform.Basis.Z * (Spec.Dim.Z * 0.34f) + Vector3.Up * (Spec.Dim.Y * 0.62f);
		_gestor?.CrearPuffVfx(humoMotor, Vector3.Up * 2.4f, 0.40f, 1.55f, 0.95f, new Color(0.18f, 0.18f, 0.20f, 0.78f), false);
		_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.6f, 0.16f, 0.55f, 0.26f, new Color(0.95f, 0.82f, 0.28f, 0.90f), true);
		AlDestruirse?.Invoke();
		_combate?.MostrarAlerta($"🔧 {Spec.Nombre} INUTILIZADO A GOLPES", 2.2f);
	}

	public void DespertarFisica()
	{
		if (Freeze)
		{
			Freeze = false;
			Sleeping = false;
		}
		_tiempoDormirInactivo = 0.0f;
		_rebotesSueloDestruido = 0;
	}

	public void EstablecerConductorNpcActivo(bool tieneNpc)
	{
		if (!tieneNpc && _enfoqueOpticoActivo) EstablecerEnfoqueOptico(false);
		TieneConductorNpc = tieneNpc;
		ActualizarVisibilidadConductor();
	}

	public void EstablecerCamara(Camera3D cam)
	{
		_camara = cam;
		if (_camara != null)
		{
			_camara.Fov = _fovBase;
			ActualizarCamara(0.016f);
		}
	}

	public void AlternarCamara()
	{
		VistaPrimeraPersona = !VistaPrimeraPersona;
		if (VistaPrimeraPersona)
		{
			_yawRelCam = 0.0f;
			_camPitch = -0.05f;
		}
		else
		{
			_camYaw = GlobalRotation.Y;
			_camPitch = -0.20f;
		}
		ActualizarVisibilidadCabina1P();
	}

	public void RotarCamara(Vector2 rel, float sens)
	{
		if (rel.LengthSquared() > 0.0001f) _sinInputCamTimer = 0.0f;
		if (VistaPrimeraPersona)
		{
			_yawRelCam = Mathf.Clamp(_yawRelCam - rel.X * sens, Mathf.DegToRad(-115.0f), Mathf.DegToRad(115.0f));
			_camPitch = Mathf.Clamp(_camPitch - rel.Y * sens, Mathf.DegToRad(-32.0f), Mathf.DegToRad(38.0f));
			return;
		}
		_camYaw -= rel.X * sens;
		_camPitch = Mathf.Clamp(_camPitch - rel.Y * sens, Mathf.DegToRad(-58.0f), Mathf.DegToRad(14.0f));
	}

	public void AjustarZoom(float deltaFov)
	{
		_zoomOffsetFov = Mathf.Clamp(_zoomOffsetFov + deltaFov, -54.0f, 0.0f);
	}

	public void ResetearZoom() => _zoomOffsetFov = 0.0f;

	public float ObtenerFactorZoom()
	{
		return Mathf.Clamp((_fovBase + _zoomOffsetFov) / Mathf.Max(1.0f, _fovBase), 0.24f, 1.0f);
	}

	public float ObtenerMultiplicadorZoom()
	{
		float fovActual = Mathf.Clamp(_fovBase + _zoomOffsetFov, 20.0f, _fovBase);
		return _fovBase / Mathf.Max(16.0f, fovActual);
	}

	public void ProcesarEntradaConductor(Vector2 inputDir, bool turbo, bool frenar, float dt, bool frenoPie = false)
	{
		_entradaConduccion = inputDir;
		_entradaTurbo = turbo;
		_entradaFreno = frenar;
		_entradaFrenoPie = frenoPie;
		_tieneEntradaNpc = false;
	}

	public void RecolocarEnPista(Vector3 pos, float yawRad)
	{
		DespertarFisica();
		LinearVelocity = Vector3.Zero;
		AngularVelocity = Vector3.Zero;
		_velPreFisica = Vector3.Zero;
		_velAdelante = 0.0f;
		Derrapando = false;
		HaciendoDonut = false;
		NitroActivo = false;
		PuntajeDriftTick = 0.0f;
		_tiempoVolcado = 0.0f;
		if (Salud < SaludMax * 0.65f) Salud = SaludMax;
		GlobalPosition = pos + Vector3.Up * 0.28f;
		GlobalRotation = new Vector3(0.0f, yawRad, 0.0f);
		_camYaw = yawRad;
	}

	public void AplicarPilotoSuperdeportivoIa(Vector2 puntoObjetivoXZ, float velObjetivoMs, bool usarNitro, float dt)
	{
		if (Freeze || Destruido || Ardiendo || OcupadoPorJugador) return;
		if (GlobalTransform.Basis.Y.Y < 0.60f) return;

		_tieneEntradaNpc = true;
		_pilotoAutobusSuaveActivo = false;
		_entradaFrenoPie = false;

		Vector3 frente3 = -GlobalTransform.Basis.Z;
		Vector2 frenteXZ = new Vector2(frente3.X, frente3.Z);
		frenteXZ = frenteXZ.LengthSquared() < 0.001f ? Vector2.Up : frenteXZ.Normalized();
		Vector2 posXZ = new Vector2(GlobalPosition.X, GlobalPosition.Z);
		Vector2 toTarget = puntoObjetivoXZ - posXZ;
		Vector2 dirObj = toTarget.LengthSquared() > 0.25f ? toTarget.Normalized() : frenteXZ;

		float cross = frenteXZ.X * dirObj.Y - frenteXZ.Y * dirObj.X;
		float dot = Mathf.Clamp(frenteXZ.Dot(dirObj), -1.0f, 1.0f);
		float errAng = Mathf.Atan2(cross, dot); // >0 derecha, <0 izquierda
		float steer = Mathf.Clamp(errAng * 1.45f, -1.0f, 1.0f);

		float factorCurva = Mathf.Clamp(1.0f - Mathf.Abs(errAng) * 0.62f, 0.34f, 1.0f);
		float vMeta = velObjetivoMs * factorCurva;
		float vAct = Mathf.Max(0.0f, _velAdelante);
		float throttle = vAct < vMeta ? Mathf.Clamp((vMeta - vAct) / 6.0f + 0.45f, 0.35f, 1.0f) : 0.12f;
		bool freno = vAct > vMeta + 6.5f || Mathf.Abs(errAng) > 1.25f;

		_entradaConduccion = new Vector2(steer, -throttle);
		_entradaFreno = false;
		_entradaFrenoPie = freno;
		_entradaTurbo = usarNitro && !freno && Mathf.Abs(errAng) < 0.24f && NitroEnergia > 15.0f;
	}

	public void TocarBocina()
	{
		if (Destruido || Desintegrado || _cooldownBocina > 0.0f) return;
		_cooldownBocina = 0.68f;
		_gestor?.Audio?.ReproducirBocinaCarro(OcupadoPorJugador ? (Vector3?)null : GlobalPosition, EsAutobus);
	}

	public void EstablecerEntradaIa(float acelerador, float direccion, bool freno, bool turbo = false)
	{
		_entradaConduccion = new Vector2(direccion, -acelerador);
		_entradaTurbo = turbo;
		_entradaFreno = freno;
		_tieneEntradaNpc = true;
		_pilotoAutobusSuaveActivo = false;
	}

	/// <summary>
	/// Piloto automático profesional y disciplinado para el autobús (en 100% física Jolt viva, sin Freeze):
	/// - Sigue suavemente el carril de asfalto con dirección críticamente amortiguada (cero bandazos ni aceras).
	/// - Aceleración y frenado progresivos y realistas (se detiene con suavidad en paradas y ante tráfico/peatones).
	/// - Sigue respondiendo al instante a balas, cauchos ponchados, explosiones, tanques y robo con [E].
	/// </summary>
	public void AplicarPilotoAutobusSuave(Vector2 puntoLookaheadXZ, float velObjetivoMs, bool frenarTotal, float dt)
	{
		if (Freeze || Destruido || Ardiendo || OcupadoPorJugador || !TieneConductorNpc) return;
		if (GlobalTransform.Basis.Y.Y < 0.72f) return; // Si volcó, dejar a física Jolt pura

		_tieneEntradaNpc = true;
		_pilotoAutobusSuaveActivo = true;
		_entradaFreno = frenarTotal || velObjetivoMs < 0.35f;
		_entradaTurbo = false;
		if (Sleeping && !_entradaFreno && velObjetivoMs > 0.2f) Sleeping = false;

		Vector3 frente3 = -GlobalTransform.Basis.Z;
		Vector2 frenteXZ = new Vector2(frente3.X, frente3.Z);
		if (frenteXZ.LengthSquared() < 0.001f) frenteXZ = Vector2.Up; else frenteXZ = frenteXZ.Normalized();

		Vector2 posXZ = new Vector2(GlobalPosition.X, GlobalPosition.Z);
		Vector2 toTarget = puntoLookaheadXZ - posXZ;
		float dist = toTarget.Length();
		Vector2 dirObj = dist > 0.25f ? (toTarget / dist) : frenteXZ;

		// Ángulo firmado desde frenteXZ hacia dirObj en plano XZ (en Godot +Yaw gira -Z hacia -X, por lo que cross > 0 = derecha -> -Yaw)
		float cross = frenteXZ.X * dirObj.Y - frenteXZ.Y * dirObj.X;
		float dot = Mathf.Clamp(frenteXZ.Dot(dirObj), -1.0f, 1.0f);
		float errAng = Mathf.Atan2(cross, dot); // >0 derecha, <0 izquierda

		float vActual = new Vector2(LinearVelocity.X, LinearVelocity.Z).Dot(frenteXZ);
		float factorCaucho = Mathf.Clamp(1.0f - _cauchosPonchadosCount * 0.16f, 0.35f, 1.0f);
		float vMeta = frenarTotal ? 0.0f : Mathf.Clamp(velObjetivoMs * factorCaucho, 0.0f, Spec.VelocidadMax * 0.85f);

		float tasa = (vMeta < vActual || frenarTotal) ? 9.5f : 3.2f;
		float vNueva = Mathf.MoveToward(Mathf.Max(0.0f, vActual), vMeta, tasa * dt);

		// Giro suave y realista proporcional a velocidad (cero zig-zag, cero inercia errática!)
		float velNormGiro = Mathf.Clamp(vNueva / 3.2f, 0.0f, 1.0f);
		float yawRateObjetivo = Mathf.Clamp(-errAng * 2.15f, -1.25f, 1.25f) * velNormGiro;

		Vector3 velH = new Vector3(frenteXZ.X, 0.0f, frenteXZ.Y) * vNueva;
		LinearVelocity = new Vector3(velH.X, LinearVelocity.Y, velH.Z);

		// Estabilización activa de balanceo/inclinación lateral con signo CORRECTO por regla de la mano derecha:
		// (+fwd) × right = (0,0,-1) × (1,0,0) = (0,-1,0) -> cuando right.Y > 0 (lado derecho levantado), +fwd baja el lado derecho!
		// (-right) × fwd = (-1,0,0) × (0,0,-1) = (0,-1,0) -> cuando fwd.Y > 0 (nariz levantada), -right baja la nariz!
		Vector3 rightBus = GlobalTransform.Basis.X;
		Vector3 fwdBus = -GlobalTransform.Basis.Z;
		float rollErr = Mathf.Clamp(rightBus.Y, -0.45f, 0.45f);
		float pitchErr = Mathf.Clamp(fwdBus.Y, -0.35f, 0.35f);
		Vector3 corrAng = (fwdBus * (rollErr * 4.8f)) + (-rightBus * (pitchErr * 1.8f));

		AngularVelocity = new Vector3(
			AngularVelocity.X * 0.65f + corrAng.X,
			Mathf.Lerp(AngularVelocity.Y, yawRateObjetivo, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f)),
			AngularVelocity.Z * 0.65f + corrAng.Z
		);

		// Actualizar volante y giro visual de ruedas delanteras + rodado
		float steerVis = Mathf.Clamp(-errAng * 1.4f, -1.0f, 1.0f);
		_anguloDireccion = Mathf.Lerp(_anguloDireccion, steerVis, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
		_giroRuedasVisual = Mathf.Lerp(_giroRuedasVisual, steerVis * 0.42f, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
		float dRoll = -(vNueva / 0.52f) * dt;
		for (int i = 0; i < 4; i++)
		{
			if (_ruedas[i] == null) continue;
			float rx = _ruedas[i].Rotation.X + dRoll;
			float ry = (i < 2) ? _giroRuedasVisual : 0.0f;
			_ruedas[i].Rotation = new Vector3(rx, ry, 0.0f);
		}
	}

	public bool IntentarAbrirPuertaYSubir(Jugador jugador, int ladoPuerta)
	{
		if (jugador == null) return false;
		if (Destruido || Ardiendo)
		{
			_combate?.MostrarAlerta("⚠ VEHÍCULO DESTRUIDO O EN LLAMAS — NO SE PUEDE CONDUCIR", 2.4f);
			return false;
		}
		if (OcupadoPorJugador && _piloto != jugador)
		{
			_combate?.MostrarAlerta("VEHÍCULO YA OCUPADO", 1.8f);
			return false;
		}

		DespertarFisica();
		// En móvil evitar ContinuousCd (LinearCast CCD sobre terreno ConcavePolygon 67k tris desploma FPS al conducir)
		ContinuousCd = !_esMovilVeh;
		DesvinculadoDeCochera = true;
		AsegurarFarosSpotlight();

		bool teniaChofer = TieneConductorNpc;
		if (teniaChofer)
		{
			TieneConductorNpc = false;
			EsDeTraficoNpc = false;
			ActualizarVisibilidadConductor();
			_combate?.DesatarCaos("robo de vehículo");

			int ladoEyeccion = ladoPuerta != 0 ? ladoPuerta : -1;
			Vector3 posSalida = GlobalPosition + GlobalTransform.Basis.X * (ladoEyeccion * (Spec.Dim.X * 0.5f + 1.05f));
			float sy = _mundo != null ? _mundo.ObtenerAlturaSuelo(posSalida.X, posSalida.Z) : GlobalPosition.Y;
			posSalida.Y = sy + 0.18f;
			_mundo?.Ambientacion?.SpawnearCivilPanicoEn(
				posSalida,
				GlobalPosition,
				CivilPanico.ModoComportamientoCivil.GritandoHuyendo,
				32.0f
			);
			// Escalonar golpe del cuerpo contra el asfalto 0.28s después de abrir la puerta (no encima del clic de la puerta!)
			_gestor?.Audio?.ReproducirGolpeNpcSuelo(posSalida, retrasoSeg: 0.28f);
			_combate?.MostrarAlerta(EsAutobus ? "🚌 ¡CHOFER SACADO! TOMASTE EL AUTOBÚS SECTOR ZERO" : $"🚗 ¡SACASTE AL CONDUCTOR! TOMASTE EL {Spec.Nombre}", 2.6f);
		}
		else
		{
			_gestor?.Audio?.ReproducirArranqueCarro(GlobalPosition, EsAutobus, retrasoSeg: 0.34f);
			_combate?.MostrarAlerta(EsAutobus ? "🚌 SUBISTE AL AUTOBÚS SECTOR ZERO" : $"🚗 SUBISTE AL {Spec.Nombre}", 2.0f);
		}

		LinearVelocity = Vector3.Zero;
		AngularVelocity = Vector3.Zero;
		_velPreFisica = Vector3.Zero;
		_gestor?.Audio?.ReproducirPuertaCarro(GlobalPosition);

		_piloto = jugador;
		_camYaw = GlobalRotation.Y;
		_camPitch = VistaPrimeraPersona ? -0.05f : -0.20f;
		_yawRelCam = 0.0f;
		_sinInputCamTimer = 2.0f;
		_zoomOffsetFov = 0.0f;
		ActualizarVisibilidadConductor();
		ActualizarVisibilidadCabina1P();
		AlTomarControlJugador?.Invoke(jugador);
		jugador.EntrarEnVehiculoUrbano(this);
		return true;
	}

	/// <summary>
	/// Monta al jugador directamente al volante durante el spawn/respawn aleatorio universal
	/// (sin activar alarma de robo ni expulsar civiles en pánico).
	/// </summary>
	public bool MontarJugadorDirectoSpawn(Jugador jugador)
	{
		if (jugador == null || Destruido || Ardiendo) return false;
		if (OcupadoPorJugador && _piloto != jugador) return false;

		DespertarFisica();
		// En móvil evitar ContinuousCd (LinearCast CCD sobre terreno ConcavePolygon 67k tris desploma FPS al conducir)
		ContinuousCd = !_esMovilVeh;
		DesvinculadoDeCochera = true;
		AsegurarFarosSpotlight();

		TieneConductorNpc = false;
		EsDeTraficoNpc = false;
		LinearVelocity = Vector3.Zero;
		AngularVelocity = Vector3.Zero;
		_velPreFisica = Vector3.Zero;

		_piloto = jugador;
		_camYaw = GlobalRotation.Y;
		_camPitch = VistaPrimeraPersona ? -0.05f : -0.20f;
		_yawRelCam = 0.0f;
		_sinInputCamTimer = 2.0f;
		_zoomOffsetFov = 0.0f;
		ActualizarVisibilidadConductor();
		ActualizarVisibilidadCabina1P();

		jugador.GlobalPosition = GlobalPosition + Vector3.Up * (EsAutobus ? 2.1f : 1.35f);
		jugador.EntrarEnVehiculoUrbano(this);
		return true;
	}

	public void DesmontarJugador()
	{
		ContinuousCd = false;
		var exPiloto = _piloto;
		_piloto = null;
		_entradaConduccion = Vector2.Zero;
		_entradaFreno = false;
		_entradaTurbo = false;
		_camara = null;
		_timerEstabilizarSalida = 1.4f;

		if (exPiloto != null && IsInstanceValid(exPiloto))
		{
			_exPilotoExcepcion = exPiloto;
			_timerExcepcionPiloto = 0.75f;
			AddCollisionExceptionWith(exPiloto);
			exPiloto.AddCollisionExceptionWith(this);
		}

		// Amortiguar rotación y velocidad residual para evitar vuelcos al bajarse
		AngularVelocity = new Vector3(0.0f, AngularVelocity.Y * 0.2f, 0.0f);
		if (LinearVelocity.Length() < 4.5f)
		{
			LinearVelocity = new Vector3(LinearVelocity.X * 0.25f, Mathf.Min(0.0f, LinearVelocity.Y), LinearVelocity.Z * 0.25f);
		}

		_gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, EsAutobus, 0.0f, false);
		_gestor?.Audio?.ReproducirPuertaCarro(GlobalPosition);
		ActualizarVisibilidadConductor();
		ActualizarVisibilidadCabina1P();
	}

	public Vector3 CalcularPuntoSalidaSeguro()
	{
		var space = GetWorld3D()?.DirectSpaceState;
		Vector3 origen = GlobalPosition + Vector3.Up * 1.1f;
		Vector3 ejeX = new Vector3(GlobalTransform.Basis.X.X, 0.0f, GlobalTransform.Basis.X.Z);
		if (ejeX.LengthSquared() < 0.001f) ejeX = Vector3.Right; else ejeX = ejeX.Normalized();
		Vector3 ejeZ = new Vector3(GlobalTransform.Basis.Z.X, 0.0f, GlobalTransform.Basis.Z.Z);
		if (ejeZ.LengthSquared() < 0.001f) ejeZ = Vector3.Back; else ejeZ = ejeZ.Normalized();

		float lat = Spec.Dim.X * 0.5f + 1.38f;
		float lon = Spec.Dim.Z * 0.5f + 1.55f;
		Vector3[] candidatos =
		{
			GlobalPosition - ejeX * lat,
			GlobalPosition + ejeX * lat,
			GlobalPosition + ejeZ * lon,
			GlobalPosition - ejeZ * lon,
			GlobalPosition - ejeX * (lat * 0.85f) + ejeZ * (lon * 0.72f),
			GlobalPosition + ejeX * (lat * 0.85f) + ejeZ * (lon * 0.72f),
			GlobalPosition + Vector3.Up * (Spec.Dim.Y + 0.55f),
		};

		var exclRay = new Godot.Collections.Array<Rid> { GetRid() };
		var exclCapsula = new Godot.Collections.Array<Rid>();
		if (_piloto != null && IsInstanceValid(_piloto))
		{
			exclRay.Add(_piloto.GetRid());
			exclCapsula.Add(_piloto.GetRid());
		}

		var capShape = new CapsuleShape3D { Radius = 0.34f, Height = 1.72f };
		foreach (var cand in candidatos)
		{
			if (space == null) return cand;

			// 1. Verificar que no haya pared/obstáculo bloqueando el camino desde el centro del vehículo
			var qH = PhysicsRayQueryParameters3D.Create(origen, cand + Vector3.Up * 0.9f);
			qH.CollisionMask = 1;
			qH.Exclude = exclRay;
			if (space.IntersectRay(qH).Count > 0) continue;

			// 2. Rayo vertical hacia abajo para obtener altura real del piso/acera/calle (incluso dentro de cocheras)
			var qV = PhysicsRayQueryParameters3D.Create(cand + Vector3.Up * 1.4f, cand - Vector3.Up * 2.5f);
			qV.CollisionMask = 1;
			qV.Exclude = exclRay;
			var hitV = space.IntersectRay(qV);
			float yBase = hitV.Count > 0
				? hitV["position"].AsVector3().Y
				: (_mundo != null ? _mundo.ObtenerAlturaSuelo(cand.X, cand.Z) : GlobalPosition.Y);
			Vector3 posSuelo = new Vector3(cand.X, yBase, cand.Z);

			// 3. Validar cápsula completa SIN excluir el vehículo para asegurar 0 solapamiento con chasis o muros
			var qCap = new PhysicsShapeQueryParameters3D
			{
				Shape = capShape,
				Transform = new Transform3D(Basis.Identity, posSuelo + Vector3.Up * 0.94f),
				CollisionMask = 1,
				Exclude = exclCapsula
			};
			if (space.IntersectShape(qCap, 1).Count == 0)
			{
				return posSuelo + Vector3.Up * 0.08f;
			}
		}
		return GlobalPosition + Vector3.Up * (Spec.Dim.Y + 0.55f);
	}

	/// <summary>
	/// Impacto explosivo directo o cercano (RPG, ATGM, C4, granada, cañonazo 125mm, gasolinera, satélite):
	/// vuela en pedazos TANTO a vehículos destruidos como a vehículos intactos sin daño previo.
	/// </summary>
	public bool RecibirImpactoExplosivo(
		float dano,
		Vector3 puntoImpacto,
		Vector3 impulso,
		bool voladuraDirecta,
		bool esExplosivoPesado,
		GestorDestruccion gestor = null)
	{
		if (Desintegrado) return false;
		if (gestor != null) _gestor = gestor;

		if (voladuraDirecta)
		{
			EstallarEnPedazos(puntoImpacto, esExplosivoDirecto: true);
			return true;
		}

		if (Destruido)
		{
			if (esExplosivoPesado)
			{
				_hpChatarra -= dano;
				if (_hpChatarra <= 0.0f || dano >= 55.0f)
				{
					EstallarEnPedazos(puntoImpacto, esExplosivoDirecto: true);
					return true;
				}
			}
			else if (_edadDestruido >= 0.45f)
			{
				_hpChatarra -= dano;
				if (_hpChatarra <= 0.0f)
				{
					EstallarEnPedazos(puntoImpacto, esExplosivoDirecto: false);
					return true;
				}
			}
			DespertarFisica();
			if (impulso.LengthSquared() > 0.05f)
			{
				ApplyCentralImpulse(impulso.LimitLength(30.0f) * (Mass * 0.05f));
			}
			return false;
		}

		return RecibirDano(dano, puntoImpacto, impulso, TipoDanoVehiculo.Explosion, gestor);
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, TipoDanoVehiculo tipo, GestorDestruccion gestor = null)
	{
		if (Desintegrado) return false;
		if (gestor != null) _gestor = gestor;

		// Vehículo ya destruido: si recibe un explosivo o impacto de tanque -> ¡ESTALLA EN PEDAZOS!
		if (Destruido)
		{
			if (tipo == TipoDanoVehiculo.Explosion || tipo == TipoDanoVehiculo.Tanque)
			{
				_hpChatarra -= dano;
				DespertarFisica();
				if (_hpChatarra <= 0.0f || dano >= 65.0f)
				{
					EstallarEnPedazos(puntoImpacto, esExplosivoDirecto: tipo == TipoDanoVehiculo.Explosion);
					return true;
				}
				if (impulso.LengthSquared() > 0.05f)
				{
					ApplyCentralImpulse(impulso.LimitLength(30.0f) * (Mass * 0.05f));
				}
			}
			return false;
		}

		bool esBala = tipo == TipoDanoVehiculo.BalaLigera || tipo == TipoDanoVehiculo.BalaPesada || tipo == TipoDanoVehiculo.Motosierra || tipo == TipoDanoVehiculo.Lanzallamas;
		if (ModoCarrera && (tipo == TipoDanoVehiculo.Choque || tipo == TipoDanoVehiculo.Escombro)) dano *= 0.15f;
		if (EsAutobus && tipo == TipoDanoVehiculo.BalaLigera) dano *= 0.45f;
		// El Conductor Loco lleva jaula antivuelco reforzada contra choques propios para no auto-explotarse en una esquina a los 10s
		// (las armas, balas, explosivos y tanque del jugador siguen haciéndole 100% de daño normal!).
		if (EsConductorLoco && (tipo == TipoDanoVehiculo.Choque || tipo == TipoDanoVehiculo.Escombro)) dano *= 0.06f;

		// Detectar impacto directo a un caucho con balas -> solo baja ~7.5 cm en esa esquina (jamás se hunde el carro!)
		if (tipo == TipoDanoVehiculo.BalaLigera || tipo == TipoDanoVehiculo.BalaPesada || tipo == TipoDanoVehiculo.Motosierra)
		{
			int ruedaHit = DetectarCauchoImpactado(puntoImpacto);
			if (ruedaHit >= 0)
			{
				ReventarCaucho(ruedaHit, puntoImpacto);
				dano *= 0.55f;
			}
		}

		// Solo despertar física rígida ante explosiones, choques, tanques o escombros:
		// Disparar balas a un auto estacionado NO lo suelta ni lo hunde en el asfalto (solo recibe vibración realista)!
		if (!esBala)
		{
			DespertarFisica();
			if (impulso.LengthSquared() > 0.05f)
			{
				Vector3 relPos = puntoImpacto - GlobalPosition;
				if (relPos.LengthSquared() > 25.0f) relPos = Vector3.Up * 0.5f;
				Vector3 impPlano = new Vector3(impulso.X, Mathf.Max(0.0f, impulso.Y), impulso.Z);
				float factorMasa = Mathf.Clamp(Mass * 0.36f, 220.0f, 3400.0f);
				ApplyImpulse(impPlano.LimitLength(38.0f) * (factorMasa * 0.07f), relPos);
			}
		}
		else
		{
			float ladoImp = (GlobalTransform.Basis.Inverse() * (puntoImpacto - GlobalPosition)).X;
			_recoilVisual = Mathf.Clamp(_recoilVisual + (tipo == TipoDanoVehiculo.BalaPesada ? 0.95f : 0.48f), 0.0f, 1.15f);
			_recoilLado = Mathf.Abs(ladoImp) > 0.1f ? Mathf.Sign(ladoImp) : 1.0f;
			AplicarTransformVisualModelo();
		}
		DesvinculadoDeCochera = true;

		Salud = Mathf.Max(0.0f, Salud - dano);
		float intenVisual = tipo == TipoDanoVehiculo.Choque || tipo == TipoDanoVehiculo.Explosion || tipo == TipoDanoVehiculo.Escombro || tipo == TipoDanoVehiculo.Tanque
			? Mathf.Clamp(dano / 40.0f, 0.15f, 1.0f)
			: Mathf.Clamp(dano / 130.0f, 0.0f, 0.22f);
		float ladoLocal = (GlobalTransform.Basis.Inverse() * (puntoImpacto - GlobalPosition)).X;
		ActualizarVisualesDano(intenVisual, ladoLocal);

		bool caosPermitido = _combate == null || _combate.CaosDesatado || OcupadoPorJugador || esBala || tipo == TipoDanoVehiculo.Explosion || tipo == TipoDanoVehiculo.Tanque;
		if (TieneConductorNpc && !EsConductorLoco && caosPermitido && (SaludPorcentaje < 0.78f || (tipo == TipoDanoVehiculo.Choque && dano >= 24.0f)))
		{
			ExpulsarConductorPorPanico();
		}

		// Realismo balístico: balas estándar no detonan el tanque de gasolina (solo apagan/ahúman el motor);
		// únicamente explosivos, fuego o baja prob. con .50 BMG / 12.7mm AP/API provocan incendio lento.
		if (ModoCarrera && Salud < SaludMax * 0.22f && !Ardiendo && !Destruido)
		{
			// En Carreras Caóticas el superdeportivo resiste toques fuertes sin explotar al instante
			Salud = SaludMax * 0.22f;
		}
		else if (esBala && tipo != TipoDanoVehiculo.Lanzallamas)
		{
			if (Salud <= 0.0f)
			{
				if (TieneConductorNpc) ExpulsarConductorPorPanico();
				if (!Ardiendo && tipo == TipoDanoVehiculo.BalaPesada && GD.Randf() < 0.20f)
				{
					IniciarIncendio((float)GD.RandRange(6.0, 9.5));
				}
			}
			else if (!Ardiendo && SaludPorcentaje <= 0.22f && tipo == TipoDanoVehiculo.BalaPesada && GD.Randf() < 0.14f)
			{
				IniciarIncendio((float)GD.RandRange(6.5, 10.0));
			}
		}
		else if (Salud <= 0.0f)
		{
			if (!Ardiendo) IniciarIncendio(0.08f);
			else _mechaIncendio = Mathf.Min(_mechaIncendio, 0.08f);
		}
		else if (!Ardiendo && SaludPorcentaje <= 0.28f)
		{
			IniciarIncendio((float)GD.RandRange(1.8, 3.0));
		}

		return Destruido || (Salud <= 0.0f);
	}

	public void ExpulsarConductorPorPanico()
	{
		if (!TieneConductorNpc) return;
		TieneConductorNpc = false;
		EsDeTraficoNpc = false;
		ActualizarVisibilidadConductor();

		// Si el caos aún no ha sido desatado por el jugador, el conductor baja sin armar estampida
		bool caosActivo = _combate != null && _combate.CaosDesatado;
		Vector3 pos = GlobalPosition - GlobalTransform.Basis.X * (Spec.Dim.X * 0.5f + 1.15f);
		float sy = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) : GlobalPosition.Y;
		pos.Y = sy + 0.18f;
		var modo = caosActivo ? CivilPanico.ModoComportamientoCivil.PanicoBrazosArriba : CivilPanico.ModoComportamientoCivil.CaminandoCalmado;
		_mundo?.Ambientacion?.SpawnearCivilPanicoEn(pos, GlobalPosition, modo, 26.0f);
	}

	private void IniciarIncendio(float mecha)
	{
		if (Ardiendo || Destruido) return;
		Ardiendo = true;
		_mechaIncendio = mecha;
		if (TieneConductorNpc) ExpulsarConductorPorPanico();
		if (OcupadoPorJugador && _piloto != null)
		{
			_combate?.MostrarAlerta("🔥 ¡MOTOR EN LLAMAS — SAL DEL VEHÍCULO!", 2.5f);
		}
	}

	public void DetonarVehiculo()
	{
		if (Destruido) return;
		Destruido = true;
		_rebotesSueloDestruido = 0;
		Ardiendo = false;
		_tiempoFuegoPostExplosion = 24.0f;
		TieneConductorNpc = false;
		EsDeTraficoNpc = false;
		ActualizarVisibilidadConductor();
		ActualizarVisibilidadCabina1P();

		if (_piloto != null && IsInstanceValid(_piloto))
		{
			var pil = _piloto;
			Vector3 posSal = CalcularPuntoSalidaSeguro();
			pil.SalirDeVehiculoUrbano(porDestruccion: true, posSalidaForzada: posSal);
			pil.EyectorPorChoque(Vector3.Up * 7.5f + (posSal - GlobalPosition).Normalized() * 6.0f, EsAutobus ? 65.0f : 55.0f, $"💥 ¡EXPLOTÓ EL {Spec.Nombre}!");
		}

		// Reventar cauchos restantes y volar 1-2 ruedas reales por los aires con la explosión!
		int ruedasVoladas = 0;
		for (int i = 0; i < 4; i++)
		{
			_cauchoPonchado[i] = true;
			if (_ruedas[i] != null && IsInstanceValid(_ruedas[i]))
			{
				if (ruedasVoladas < 2 && GD.Randf() < 0.55f)
				{
					_ruedas[i].Visible = false;
					ruedasVoladas++;
				}
				else
				{
					_ruedas[i].Scale = new Vector3(1.06f, 0.84f, 0.84f);
				}
			}
		}
		_cauchosPonchadosCount = 4;

		// Deformar ligeramente carrocería (techo/capó aplastados por la detonación) + material chatarra con brasas
		if (_modeloRaiz != null)
		{
			_modeloRaiz.Position = Vector3.Zero;
			_modeloRaiz.Scale = new Vector3(1.03f, 0.90f, 0.95f);
			_modeloRaiz.Rotation = new Vector3(0.03f, 0.0f, (float)GD.RandRange(-0.04, 0.04));
		}

		if (_matCarroceriaShader != null)
		{
			_matCarroceriaShader.SetShaderParameter("damage_amount", 1.0f);
			_matCarroceriaShader.SetShaderParameter("charred", 0.92f);
			_matCarroceriaShader.SetShaderParameter("ember_heat", 0.65f);
		}
		else if (_matCarroceriaFallback != null)
		{
			// Autobús / vehículos con textura GLB: carbonizar conservando su textura original y detalles (nunca pintarlo rojo sólido!)
			_matCarroceriaFallback.AlbedoColor = new Color(0.24f, 0.22f, 0.21f);
			_matCarroceriaFallback.Roughness = 0.94f;
			_matCarroceriaFallback.Metallic = 0.16f;
			_matCarroceriaFallback.EmissionEnabled = false;
			if (_matVidrio != null)
			{
				_matVidrio.AlbedoColor = new Color(0.08f, 0.09f, 0.11f, 0.58f);
				_matVidrio.Roughness = 0.85f;
			}
		}
		else if (_bodyMesh != null && _bodyMesh.Mesh != null)
		{
			var matChatarra = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.20f, 0.19f, 0.18f),
				Roughness = 0.94f,
				Metallic = 0.22f,
				EmissionEnabled = false
			};
			for (int s = 0; s < _bodyMesh.Mesh.GetSurfaceCount(); s++)
			{
				_bodyMesh.SetSurfaceOverrideMaterial(s, matChatarra);
			}
		}
		if (_faroIzq != null) _faroIzq.Visible = false;
		if (_faroDer != null) _faroDer.Visible = false;

		// Levantar ligeramente del suelo antes del impulso para que salte por la detonación y caiga sobre sus rines (¡NUNCA hundido!)
		DespertarFisica();
		GlobalPosition += Vector3.Up * 0.12f;
		ApplyCentralImpulse(new Vector3((float)GD.RandRange(-1.8, 1.8), EsAutobus ? 2.8f : 5.4f, (float)GD.RandRange(-1.8, 1.8)) * Mass * 0.48f);
		ApplyTorqueImpulse(new Vector3((float)GD.RandRange(-0.85, 0.85), (float)GD.RandRange(-0.75, 0.75), (float)GD.RandRange(-1.1, 1.1)) * Mass * 0.42f);

		Vector3 epicentro = GlobalPosition + Vector3.Up * (Spec.Dim.Y * 0.55f);
		_gestor?.CrearEscombrosExplosionCarro(epicentro, _colorBasePintura, EsAutobus);
		_gestor?.CrearOndaChoqueHorizontal(GlobalPosition + Vector3.Up * 0.45f, Spec.RadioExplosion * 1.15f, 0.42f);
		_gestor?.CrearFlashLuzTemporal(epicentro + Vector3.Up * 1.2f, Spec.RadioExplosion * 2.4f, EsAutobus ? 14.0f : 9.5f, 0.38f);
		_gestor?.DetonarExplosion(
			epicentro,
			radio: Spec.RadioExplosion,
			danoMax: EsAutobus ? 290.0f : 185.0f,
			fuerzaImpulso: EsAutobus ? 25.0f : 17.5f,
			GestorDestruccion.OrigenExplosion.Carro,
			vehiculoOrigen: this
		);
		AlDestruirse?.Invoke();
	}

	/// <summary>
	/// Voladura total en pedazos al recibir RPG, ATGM, C4, granada, cañonazo de tanque o explosión masiva
	/// (funciona tanto en vehículos completamente intactos con 0 daño como en chatarras ya destruidas).
	/// </summary>
	public void EstallarEnPedazos(Vector3 puntoImpacto, bool esExplosivoDirecto = true)
	{
		if (Desintegrado) return;
		Desintegrado = true;
		bool estabaIntacto = !Destruido;
		Destruido = true;
		Ardiendo = false;
		TieneConductorNpc = false;
		EsDeTraficoNpc = false;

		if (_piloto != null && IsInstanceValid(_piloto))
		{
			var pil = _piloto;
			Vector3 posSal = CalcularPuntoSalidaSeguro();
			pil.SalirDeVehiculoUrbano(porDestruccion: true, posSalidaForzada: posSal);
			pil.EyectorPorChoque(Vector3.Up * 8.5f + (posSal - GlobalPosition).Normalized() * 7.5f, EsAutobus ? 72.0f : 64.0f, $"💥 ¡VOLÓ EN PEDAZOS EL {Spec.Nombre}!");
		}

		Vector3 epicentro = GlobalPosition + Vector3.Up * (Spec.Dim.Y * 0.55f);
		_gestor?.CrearEscombrosExplosionCarro(epicentro, _colorBasePintura, EsAutobus, voladuraTotal: true);
		_gestor?.CrearOndaChoqueHorizontal(GlobalPosition + Vector3.Up * 0.45f, Spec.RadioExplosion * 1.25f, 0.44f);
		_gestor?.CrearFlashLuzTemporal(epicentro + Vector3.Up * 1.2f, Spec.RadioExplosion * 2.5f, EsAutobus ? 15.0f : 11.5f, 0.38f);
		_gestor?.RegistrarZonaFuego(GlobalPosition, radio: EsAutobus ? 4.8f : 3.8f, duracion: 22.0f, intensidad: 1.3f, fuente: "vehículo volado en pedazos");
		_combate?.DesatarCaos("vehículo volado con explosivo");

		if (estabaIntacto)
		{
			// Detonación secundaria real del tanque de combustible (propaga onda expansiva a carros/C4/enemigos cercanos sin duplicar audio si ya sonó el RPG/C4)
			_gestor?.DetonarExplosion(
				epicentro,
				radio: Spec.RadioExplosion * 0.94f,
				danoMax: EsAutobus ? 270.0f : 175.0f,
				fuerzaImpulso: EsAutobus ? 24.0f : 16.5f,
				GestorDestruccion.OrigenExplosion.Carro,
				silenciarAudio: esExplosivoDirecto,
				vehiculoOrigen: this
			);
			AlDestruirse?.Invoke();
		}
		else
		{
			_gestor?.Audio?.ReproducirExplosion(1.0f, EsAutobus ? 1.45f : 1.15f);
		}
		QueueFree();
	}

	public void DesintegrarChatarra(Vector3 puntoImpacto) => EstallarEnPedazos(puntoImpacto, esExplosivoDirecto: false);

	private void EmitirChispasChoque(Vector3 punto, Vector3 dirRebote, float intensidad)
	{
		if (_gestor == null) return;
		int n = Mathf.Clamp((int)(2 + intensidad * 4), 2, 6);
		for (int i = 0; i < n; i++)
		{
			Vector3 jitter = new Vector3((float)GD.RandRange(-2.4, 2.4), (float)GD.RandRange(0.8, 3.6), (float)GD.RandRange(-2.4, 2.4));
			Vector3 vel = dirRebote * (1.8f + intensidad * 3.0f) + jitter;
			Color col = (i % 2 == 0) ? new Color(1.0f, 0.88f, 0.35f, 0.96f) : new Color(1.0f, 0.52f, 0.14f, 0.94f);
			_gestor.CrearPuffVfx(punto, vel, 0.08f, 0.26f + intensidad * 0.18f, 0.22f + intensidad * 0.12f, col, true);
		}
		// Nube breve de polvo/humo del golpe
		_gestor.CrearPuffVfx(punto + Vector3.Up * 0.2f, Vector3.Up * 1.4f + dirRebote * 0.8f, 0.24f, 0.95f + intensidad * 0.7f, 0.55f, new Color(0.56f, 0.54f, 0.50f, 0.52f), false);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_tickFisica++;

		// Salida ultra-rápida para carros estacionados congelados e intactos (ahorra CPU masiva!)
		if (Freeze && !OcupadoPorJugador && !Ardiendo && !Destruido && Salud >= SaludMax * 0.99f && _recoilVisual <= 0.001f)
		{
			if ((_tickFisica & 15) == 0) ActualizarLuces();
			if (_conductorVisual != null && _conductorVisual.Visible && (_tickFisica & 3) == 0)
			{
				_faseIdleNpc += dt * 4.0f * 2.2f;
				_conductorVisual.Rotation = new Vector3(0.0f, Mathf.Sin(_faseIdleNpc * 0.6f) * 0.08f, Mathf.Sin(_faseIdleNpc) * 0.03f);
			}
			return;
		}

		if (_recoilVisual > 0.001f)
		{
			_recoilVisual = Mathf.MoveToward(_recoilVisual, 0.0f, dt * 6.5f);
			AplicarTransformVisualModelo();
		}

		if (_cooldownChoque > 0.0f) _cooldownChoque -= dt;
		if (_cooldownAtropello > 0.0f) _cooldownAtropello -= dt;
		if (_cooldownAtropelloJugador > 0.0f) _cooldownAtropelloJugador -= dt;

		if (_exPilotoExcepcion != null)
		{
			_timerExcepcionPiloto -= dt;
			if (!IsInstanceValid(_exPilotoExcepcion))
			{
				_exPilotoExcepcion = null;
				_timerExcepcionPiloto = 0.0f;
			}
			else
			{
				float distEx = GlobalPosition.DistanceTo(_exPilotoExcepcion.GlobalPosition);
				if ((_timerExcepcionPiloto <= 0.0f && distEx > Spec.Dim.X * 0.5f + 0.55f) || _timerExcepcionPiloto <= -0.75f)
				{
					RemoveCollisionExceptionWith(_exPilotoExcepcion);
					_exPilotoExcepcion.RemoveCollisionExceptionWith(this);
					_exPilotoExcepcion = null;
					_timerExcepcionPiloto = 0.0f;
				}
			}
		}
		if (_timerEstabilizarSalida > 0.0f)
		{
			_timerEstabilizarSalida -= dt;
			if (!Freeze)
			{
				AngularVelocity = new Vector3(AngularVelocity.X * 0.65f, AngularVelocity.Y * 0.85f, AngularVelocity.Z * 0.65f);
			}
		}
		if (_cooldownBocina > 0.0f) _cooldownBocina -= dt;
		if (Destruido) _edadDestruido += dt;
		if (_sacudidaChoque > 0.0f) _sacudidaChoque = Mathf.Max(0.0f, _sacudidaChoque - dt * 3.2f);

		// Animación sutil del conductor NPC detrás del volante
		if (_conductorVisual != null && _conductorVisual.Visible && (_tickFisica & 1) == 0)
		{
			_faseIdleNpc += dt * 2.0f * (Mathf.Abs(_velAdelante) > 1.0f ? 5.5f : 2.2f);
			_conductorVisual.Rotation = new Vector3(0.0f, Mathf.Sin(_faseIdleNpc * 0.6f) * 0.08f + _anguloDireccion * 0.14f, Mathf.Sin(_faseIdleNpc) * 0.03f);
		}

		// Mantener siempre sobre el asfalto usando la extensión vertical REAL según la orientación 3D,
		// EXCEPTO si el vehículo está dentro de un hueco real (grieta sísmica / cráter), donde DEBE caer por gravedad!
		if (!Freeze && _mundo != null && !_mundo.EstaDentroDeAberturaSuelo(GlobalPosition.X, GlobalPosition.Z, 0.4f))
		{
			float sy = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
			Basis b = GlobalTransform.Basis;
			float hx = Spec.Dim.X * 0.5f;
			float hy = Spec.Dim.Y * 0.5f;
			float hz = Spec.Dim.Z * 0.5f;
			float offsetMinY = b.Y.Y * hy - (Mathf.Abs(b.X.Y) * hx + Mathf.Abs(b.Y.Y) * hy + Mathf.Abs(b.Z.Y) * hz);
			float lowestY = GlobalPosition.Y + offsetMinY;
			float tolerancia = Destruido ? 0.14f : 1.35f;
			if (lowestY < sy - tolerancia)
			{
				float margenY = Destruido ? 0.04f : 0.08f;
				GlobalPosition = new Vector3(GlobalPosition.X, (sy + margenY) - offsetMinY, GlobalPosition.Z);
				if (Destruido)
				{
					LinearVelocity = new Vector3(LinearVelocity.X * 0.30f, Mathf.Max(0.0f, LinearVelocity.Y * 0.10f), LinearVelocity.Z * 0.30f);
					AngularVelocity *= 0.40f;
					_rebotesSueloDestruido++;
				}
				else
				{
					LinearVelocity = new Vector3(LinearVelocity.X * 0.65f, Mathf.Max(0.0f, LinearVelocity.Y), LinearVelocity.Z * 0.65f);
				}
			}
		}

		// Fuego y humo persistentes en la chatarra recién explotada (con enfriamiento gradual de brasas)
		if (Destruido && _tiempoFuegoPostExplosion > 0.0f)
		{
			_tiempoFuegoPostExplosion -= dt;
			_acumHumo += dt;
			float calor = Mathf.Clamp(_tiempoFuegoPostExplosion / 24.0f, 0.0f, 1.0f);
			if (_matCarroceriaShader != null && (_tickFisica & 7) == 0)
			{
				_matCarroceriaShader.SetShaderParameter("ember_heat", calor);
			}
			if (_acumHumo >= 0.28f && _gestor != null)
			{
				_acumHumo = 0.0f;
				Vector3 centroFuego = GlobalPosition + Vector3.Up * (Spec.Dim.Y * 0.45f) + new Vector3((float)GD.RandRange(-0.55, 0.55), 0.0f, (float)GD.RandRange(-0.85, 0.85));
				if (calor > 0.18f)
				{
					_gestor.CrearPuffVfx(centroFuego, Vector3.Up * 2.5f, 0.36f * calor + 0.14f, 1.25f * calor + 0.45f, 0.44f, new Color(1.0f, 0.42f, 0.06f, 0.85f * calor), true);
				}
				_gestor.CrearPuffVfx(centroFuego + Vector3.Up * 0.45f, Vector3.Up * 3.1f, 0.48f, 1.95f, 1.05f, new Color(0.15f, 0.15f, 0.16f, 0.52f * calor + 0.12f), false);
			}
		}
		// Vapor de radiador (<78% HP), humo oscuro (<50% HP) e incendio (<28% HP)
		else if (!Destruido && SaludPorcentaje < 0.78f)
		{
			_acumHumo += dt;
			float intervalo = Ardiendo ? 0.16f : (SaludPorcentaje < 0.50f ? 0.28f : 0.48f);
			if (_acumHumo >= intervalo && _gestor != null)
			{
				_acumHumo = 0.0f;
				Vector3 motor = GlobalPosition + GlobalTransform.Basis.Z * (-Spec.Dim.Z * 0.38f) + Vector3.Up * (Spec.Dim.Y * 0.60f);
				if (Ardiendo)
				{
					_gestor.CrearPuffVfx(motor, Vector3.Up * 2.8f, 0.38f, 1.40f, 0.42f, new Color(1.0f, 0.48f, 0.08f, 0.92f), true);
					_gestor.CrearPuffVfx(motor + Vector3.Up * 0.45f, Vector3.Up * 3.4f, 0.52f, 2.0f, 0.95f, new Color(0.14f, 0.14f, 0.15f, 0.65f), false);
				}
				else if (SaludPorcentaje < 0.50f)
				{
					_gestor.CrearPuffVfx(motor, Vector3.Up * 2.3f, 0.26f, 1.25f, 0.72f, new Color(0.20f, 0.20f, 0.21f, 0.48f), false);
				}
				else
				{
					_gestor.CrearPuffVfx(motor, Vector3.Up * 1.9f, 0.18f, 0.85f, 0.55f, new Color(0.76f, 0.78f, 0.80f, 0.34f), false);
				}
			}
		}

		if (Ardiendo && !Destruido)
		{
			_mechaIncendio -= dt;
			if (_mechaIncendio <= 0.0f)
			{
				DetonarVehiculo();
			}
		}

		if ((_tickFisica & 3) == 0) ActualizarLuces();

		if (Freeze)
		{
			_velPreFisica = Vector3.Zero;
			if (OcupadoPorJugador) ActualizarCamara(dt);
			return;
		}

		Vector3 frente = -GlobalTransform.Basis.Z;
		_velAdelante = LinearVelocity.Dot(frente);

		// Vuelco prolongado: expulsa e incendia si está patas arriba
		if (!Destruido && GlobalTransform.Basis.Y.Y < 0.28f && LinearVelocity.LengthSquared() < 6.0f)
		{
			_tiempoVolcado += dt;
			if (_tiempoVolcado > 2.2f && TieneConductorNpc) ExpulsarConductorPorPanico();
			if (_tiempoVolcado > 3.6f && !Ardiendo)
			{
				IniciarIncendio(3.5f);
			}
		}
		else
		{
			_tiempoVolcado = 0.0f;
		}

		if (!Destruido)
		{
			// Evaluar impactos ANTES de sobreescribir _velPreFisica para detectar choques reales contra muros/árboles/carros!
			ProcesarImpactosYAtropellos(dt);
			SimularSuspensionYTraccion(dt);
		}
		else
		{
			_velAdelante = 0.0f;
			// Chatarra ardiendo o lanzada por un tanque/explosión también causa daño físico proporcional al caer sobre árboles, postes, carros o techos!
			if (LinearVelocity.LengthSquared() > 6.25f || _velPreFisica.LengthSquared() > 6.25f)
			{
				ProcesarImpactosYAtropellos(dt);
			}
		}

		// Guardar velocidad actual como referencia pre-colisión para el próximo tick de Jolt
		_velPreFisica = LinearVelocity;

		// Volver a dormir carros destruidos (cualquier orientación, tras asentarse o >=3 rebotes de suelo) y carros libres estacionados
		if (Destruido)
		{
			bool casiQuieto = LinearVelocity.LengthSquared() < 0.45f && AngularVelocity.LengthSquared() < 0.45f;
			bool rebotandoEnSuelo = _rebotesSueloDestruido >= 3 && LinearVelocity.Y <= 2.8f;
			bool timeoutChatarra = _edadDestruido >= 5.5f && LinearVelocity.LengthSquared() < 28.0f;
			if (_edadDestruido >= 1.5f && (casiQuieto || rebotandoEnSuelo || timeoutChatarra))
			{
				_tiempoDormirInactivo += (rebotandoEnSuelo || timeoutChatarra) ? dt * 3.0f : dt;
				if (_tiempoDormirInactivo >= 0.85f)
				{
					if (_mundo != null && !_mundo.EstaDentroDeAberturaSuelo(GlobalPosition.X, GlobalPosition.Z, 0.4f))
					{
						float sySettle = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
						Basis bSet = GlobalTransform.Basis;
						float hyS = Spec.Dim.Y * 0.5f;
						float offMinS = bSet.Y.Y * hyS - (Mathf.Abs(bSet.X.Y) * (Spec.Dim.X * 0.5f) + Mathf.Abs(bSet.Y.Y) * hyS + Mathf.Abs(bSet.Z.Y) * (Spec.Dim.Z * 0.5f));
						if (GlobalPosition.Y + offMinS < sySettle + 0.02f)
						{
							GlobalPosition = new Vector3(GlobalPosition.X, (sySettle + 0.02f) - offMinS, GlobalPosition.Z);
						}
					}
					LinearVelocity = Vector3.Zero;
					AngularVelocity = Vector3.Zero;
					_velPreFisica = Vector3.Zero;
					FreezeMode = FreezeModeEnum.Static;
					Freeze = true;
				}
			}
			else
			{
				_tiempoDormirInactivo = 0.0f;
			}
		}
		else if (!OcupadoPorJugador && !EsDeTraficoNpc && !EsAutobus && !Ardiendo)
		{
			if (LinearVelocity.LengthSquared() < 0.08f && AngularVelocity.LengthSquared() < 0.06f && GlobalTransform.Basis.Y.Y > 0.85f)
			{
				// Verificar soporte real en el suelo antes de congelar (nunca dejar vehículos flotando en el aire)
				bool apoyadoEnSuelo = false;
				if (_mundo != null)
				{
					float syCheck = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
					apoyadoEnSuelo = GlobalPosition.Y <= syCheck + 0.48f;
				}
				if (!apoyadoEnSuelo)
				{
					var spChk = GetWorld3D()?.DirectSpaceState;
					if (spChk != null)
					{
						var qChk = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.40f, GlobalPosition + Vector3.Down * 0.45f);
						qChk.CollisionMask = 1;
						qChk.Exclude = _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });
						var hChk = spChk.IntersectRay(qChk);
						if (hChk.Count > 0 && hChk["collider"].Obj is not VehiculoUrbano && hChk["normal"].AsVector3().Y >= 0.78f)
							apoyadoEnSuelo = true;
					}
				}
				if (apoyadoEnSuelo)
				{
					_tiempoDormirInactivo += dt;
					if (_tiempoDormirInactivo >= 2.2f)
					{
						LinearVelocity = Vector3.Zero;
						AngularVelocity = Vector3.Zero;
						_velPreFisica = Vector3.Zero;
						FreezeMode = FreezeModeEnum.Static;
						Freeze = true;
					}
				}
				else
				{
					_tiempoDormirInactivo = 0.0f;
				}
			}
			else
			{
				_tiempoDormirInactivo = 0.0f;
			}
		}

		if (OcupadoPorJugador)
		{
			float velNorm = Mathf.Clamp(Mathf.Abs(_velAdelante) / Mathf.Max(8.0f, Spec.VelocidadMax), 0.0f, 1.0f);
			_gestor?.Audio?.ActualizarAudioVehiculoUrbano(true, EsAutobus, velNorm, Mathf.Abs(_entradaConduccion.Y) > 0.08f);
			ActualizarCabina1P();
			ActualizarCamara(dt);
		}
	}

	private void ActualizarCabina1P()
	{
		if (_cabina1P == null || !_cabina1P.Visible) return;
		if (_volante1P != null)
		{
			// Giro puro alrededor del eje Z coaxial de _soporteVolante1P (0 desalineación en los 9 vehículos!)
			_volante1P.Rotation = new Vector3(0.0f, 0.0f, _anguloDireccion * 2.25f);
		}
		if (_barraVel1P != null)
		{
			float ratioV = Mathf.Clamp(Mathf.Abs(_velAdelante) / Mathf.Max(8.0f, Spec.VelocidadMax), 0.04f, 1.0f);
			_barraVel1P.Scale = new Vector3(ratioV, 1.0f, 1.0f);
		}
		if (_barraHp1P != null && _matBarraHp1P != null)
		{
			float hp = Mathf.Clamp(SaludPorcentaje, 0.03f, 1.0f);
			_barraHp1P.Scale = new Vector3(hp, 1.0f, 1.0f);
			Color cHp = hp > 0.55f ? new Color(0.20f, 0.90f, 0.36f) : (hp > 0.28f ? new Color(0.98f, 0.72f, 0.14f) : new Color(0.98f, 0.18f, 0.14f));
			_matBarraHp1P.AlbedoColor = cHp;
			_matBarraHp1P.Emission = cHp;
		}
	}

	private void SimularSuspensionYTraccion(float dt)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		var excl = _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });
		float eqComp = EsAutobus ? 0.32f : 0.22f;
		float origY = EsAutobus ? 0.86f : 0.56f;
		float bajaCaucho = EsAutobus ? 0.12f : 0.075f;
		float stiffness = (Mass * _gravedad) / (4.0f * eqComp);
		float damping = 2.0f * Mathf.Sqrt(stiffness * (Mass * 0.25f)) * 0.92f;

		int ruedasEnSuelo = 0;
		Vector3 normalSueloSum = Vector3.Zero;
		// En móvil, los autos NPC alternan 2 ruedas diagonales por tick (50% menos raycasts contra el terreno 67k tris); el auto del jugador siempre usa 4/4
		bool alternarRuedasNpc = _esMovilVeh && !OcupadoPorJugador && !EsAutobus;
		int paridadTick = _tickFisica & 1;
		for (int i = 0; i < 4; i++)
		{
			if (alternarRuedasNpc && (((i == 0 || i == 3) ? 0 : 1) != paridadTick)) continue;
			float rayLen = (origY - (_cauchoPonchado[i] ? bajaCaucho : 0.0f)) + eqComp;
			Vector3 localOrigin = new Vector3(_ruedasPosLocal[i].X, origY, _ruedasPosLocal[i].Z);
			Vector3 worldOrigin = GlobalTransform * localOrigin;
			Vector3 worldEnd = worldOrigin - GlobalTransform.Basis.Y * rayLen;
			var q = PhysicsRayQueryParameters3D.Create(worldOrigin, worldEnd);
			q.CollisionMask = 1;
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count > 0 && hit["collider"].Obj is not Jugador)
			{
				ruedasEnSuelo += alternarRuedasNpc ? 2 : 1;
				normalSueloSum += hit["normal"].AsVector3();
				float hitDist = worldOrigin.DistanceTo(hit["position"].AsVector3());
				float compression = Mathf.Max(0.0f, rayLen - hitDist);
				Vector3 rRel = worldOrigin - GlobalPosition;
				Vector3 velEnRueda = LinearVelocity + AngularVelocity.Cross(rRel);
				float vVert = velEnRueda.Dot(GlobalTransform.Basis.Y);
				float multRueda = alternarRuedasNpc ? 2.0f : 1.0f;
				float maxWheelForce = Mass * _gravedad * 0.62f * multRueda;
				float forceY = Mathf.Clamp((compression * stiffness - vVert * damping) * multRueda, 0.0f, maxWheelForce);
				ApplyForce(GlobalTransform.Basis.Y * forceY, rRel);
			}
		}

		if (ruedasEnSuelo == 0) return;

		if (ruedasEnSuelo >= 2)
		{
			float rollDamp = 1.0f - Mathf.Clamp(dt * (EsAutobus ? 7.5f : 4.5f), 0.0f, 0.55f);
			Vector3 ang = new Vector3(AngularVelocity.X * rollDamp, AngularVelocity.Y, AngularVelocity.Z * rollDamp);
			if (EsAutobus && GlobalTransform.Basis.Y.Y > 0.70f)
			{
				// Barra estabilizadora anti-vuelco realista para el autobús al tomar curvas (con IA o conducido por el jugador)
				Vector3 fwdStab = -GlobalTransform.Basis.Z;
				float rollBus = Mathf.Clamp(GlobalTransform.Basis.X.Y, -0.40f, 0.40f);
				ang += fwdStab * (rollBus * 3.2f * dt * 10.0f);
			}
			AngularVelocity = ang;
		}

		// Si el piloto suave del autobús IA ya controló velocidad horizontal y dirección este tick, conservar la suspensión vertical y salir limpio
		if (_pilotoAutobusSuaveActivo)
		{
			_pilotoAutobusSuaveActivo = false;
			return;
		}

		if (BloquearSalidaCarrera)
		{
			Derrapando = false;
			HaciendoDonut = false;
			NitroActivo = false;
			PuntajeDriftTick = 0.0f;
			LinearVelocity = new Vector3(
				Mathf.MoveToward(LinearVelocity.X, 0.0f, 38.0f * dt),
				LinearVelocity.Y,
				Mathf.MoveToward(LinearVelocity.Z, 0.0f, 38.0f * dt)
			);
			AngularVelocity = new Vector3(AngularVelocity.X * 0.7f, Mathf.MoveToward(AngularVelocity.Y, 0.0f, 20.0f * dt), AngularVelocity.Z * 0.7f);
			return;
		}

		Vector3 normalSuelo = normalSueloSum.LengthSquared() > 0.01f ? normalSueloSum.Normalized() : Vector3.Up;
		float humedad = _mundo?.Clima?.HumedadSuperficie ?? 0.0f;
		float nieve = _mundo?.Clima?.CoberturaNieve ?? 0.0f;
		float granizo = _mundo?.Clima?.IntensidadGranizo ?? 0.0f;
		float penalCauchos = Mathf.Clamp(1.0f - _cauchosPonchadosCount * 0.16f, 0.38f, 1.0f);
		float agarreClima = Mathf.Clamp(1.0f - humedad * 0.16f - nieve * 0.34f - granizo * 0.22f, 0.42f, 1.0f);
		AgarreSuperficieActual = agarreClima;
		float agarre = agarreClima * penalCauchos;

		Vector3 frente = -GlobalTransform.Basis.Z;
		Vector3 derecha = GlobalTransform.Basis.X;
		Vector3 frenteH = new Vector3(frente.X, 0.0f, frente.Z);
		if (frenteH.LengthSquared() < 0.001f) frenteH = Vector3.Forward; else frenteH = frenteH.Normalized();
		Vector3 derechaH = new Vector3(derecha.X, 0.0f, derecha.Z);
		if (derechaH.LengthSquared() < 0.001f) derechaH = Vector3.Right; else derechaH = derechaH.Normalized();

		Vector3 velHoriz = new Vector3(LinearVelocity.X, 0.0f, LinearVelocity.Z);
		float vForward = velHoriz.Dot(frenteH);
		float vRight = velHoriz.Dot(derechaH);

		bool activo = OcupadoPorJugador || _tieneEntradaNpc;
		float throttle = activo ? -_entradaConduccion.Y : 0.0f;
		float steerInput = activo ? -_entradaConduccion.X : 0.0f;
		_anguloDireccion = Mathf.Lerp(_anguloDireccion, steerInput, Mathf.Clamp(dt * 10.5f, 0.0f, 1.0f));
		_giroRuedasVisual = Mathf.Lerp(_giroRuedasVisual, steerInput * 0.42f, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

		if (EsSuperdeportivo)
		{
			SimularTraccionSuperdeportivo(dt, normalSuelo, frenteH, derechaH, velHoriz, vForward, vRight, activo, throttle, steerInput, agarre, nieve);
			return;
		}

		float factorSalud = Mathf.Clamp(0.45f + 0.55f * SaludPorcentaje, 0.45f, 1.0f) * Mathf.Clamp(1.0f - _cauchosPonchadosCount * 0.14f, 0.42f, 1.0f);
		float multTurboVel = EsConductorLoco ? 1.48f : 1.24f;
		float multTurboAcel = EsConductorLoco ? 1.45f : 1.28f;
		float maxVel = Spec.VelocidadMax * (_entradaTurbo ? multTurboVel : 1.0f) * factorSalud;
		float acel = Spec.Aceleracion * (_entradaTurbo ? multTurboAcel : 1.0f) * factorSalud * agarre;
		if (Sleeping && activo && !_entradaFreno && Mathf.Abs(throttle) > 0.05f) Sleeping = false;
		bool sinAcelerar = !activo || Mathf.Abs(throttle) < 0.05f;

		Vector3 gravVec = Vector3.Down * _gravedad;
		Vector3 gravPendiente = gravVec - normalSuelo * gravVec.Dot(normalSuelo);

		if ((sinAcelerar && Mathf.Abs(vForward) < 2.2f) || (_entradaFreno && Mathf.Abs(vForward) < 2.2f))
		{
			ApplyCentralForce(-gravPendiente * Mass);
			LinearVelocity = new Vector3(
				Mathf.MoveToward(LinearVelocity.X, 0.0f, 22.0f * dt),
				LinearVelocity.Y,
				Mathf.MoveToward(LinearVelocity.Z, 0.0f, 22.0f * dt)
			);
			AngularVelocity = new Vector3(AngularVelocity.X * 0.85f, Mathf.MoveToward(AngularVelocity.Y, 0.0f, 14.0f * dt), AngularVelocity.Z * 0.85f);
			for (int i = 0; i < 2; i++)
			{
				if (_ruedas[i] != null) _ruedas[i].Rotation = new Vector3(_ruedas[i].Rotation.X, _giroRuedasVisual, 0.0f);
			}
			return;
		}

		float gripLat = (_entradaFreno ? 6.5f : (EsAutobus ? 20.0f : 15.0f)) * agarre;
		ApplyCentralForce(-derechaH * vRight * Mass * gripLat);
		ApplyCentralForce(-derechaH * gravPendiente.Dot(derechaH) * Mass);

		if (OcupadoPorJugador && !_entradaFreno && Mathf.Abs(vRight) > 4.2f && velHoriz.Length() > 7.5f && humedad < 0.72f)
		{
			_gestor?.Audio?.ReproducirChirridoCauchos(Mathf.Clamp((Mathf.Abs(vRight) - 3.6f) / 6.0f, 0.32f, 0.90f), GlobalPosition);
		}

		if (!activo || _entradaFreno)
		{
			float maxBrakeAccel = _entradaFreno ? (EsAutobus ? 11.5f : 15.5f) : 6.0f;
			float brakeAccel = Mathf.Clamp(vForward * (_entradaFreno ? 8.5f : 3.8f), -maxBrakeAccel, maxBrakeAccel);
			ApplyCentralForce(-frenteH * brakeAccel * Mass);
			if (_entradaFreno && !OcupadoPorJugador)
			{
				// Frenado progresivo firme para tráfico NPC (detiene el vehículo a tiempo detrás del autobús incluso a FPS bajos)
				LinearVelocity = new Vector3(
					Mathf.MoveToward(LinearVelocity.X, 0.0f, 18.0f * dt),
					LinearVelocity.Y,
					Mathf.MoveToward(LinearVelocity.Z, 0.0f, 18.0f * dt)
				);
			}
			if (_entradaFreno && OcupadoPorJugador && Mathf.Abs(vForward) > 7.5f && humedad < 0.72f)
			{
				float intChirrido = Mathf.Clamp((Mathf.Abs(vForward) - 6.5f) / 11.0f, 0.35f, 1.0f);
				_gestor?.Audio?.ReproducirChirridoCauchos(intChirrido, GlobalPosition);
			}
		}
		else if (Mathf.Abs(throttle) > 0.05f)
		{
			float targetV = throttle >= 0.0f ? throttle * maxVel : throttle * Mathf.Min(7.5f, maxVel * 0.46f);
			bool frenandoContraInercia = (throttle > 0.0f && vForward < -0.5f) || (throttle < 0.0f && vForward > 0.5f);
			float tasa = frenandoContraInercia ? 30.0f : acel;
			float diff = targetV - vForward;
			float fuerza = Mathf.Clamp(diff * 4.2f, -tasa, tasa) * Mass;
			ApplyCentralForce(frenteH * fuerza - frenteH * gravPendiente.Dot(frenteH) * Mass * 0.65f);
		}
		else
		{
			ApplyCentralForce(-frenteH * vForward * Mass * 3.8f);
		}

		float speedFactor = Mathf.Abs(vForward) > 0.25f ? Mathf.Clamp(Mathf.Abs(vForward) / 1.8f, 0.28f, 1.0f) : 0.0f;
		float sentido = vForward < -0.35f ? -1.0f : 1.0f;
		float targetYawRate = _anguloDireccion * Spec.GiroRad * speedFactor * sentido;
		float yawActual = AngularVelocity.Y;
		float multYawTorque = EsAutobus ? 18.0f : 5.5f;
		ApplyTorque(Vector3.Up * (targetYawRate - yawActual) * Mass * multYawTorque);

		float radioRueda = EsAutobus ? 0.52f : 0.31f;
		float dRoll = -(vForward / radioRueda) * dt;
		for (int i = 0; i < 4; i++)
		{
			if (_ruedas[i] == null) continue;
			float rx = _ruedas[i].Rotation.X + dRoll;
			float ry = (i < 2) ? _giroRuedasVisual : 0.0f;
			_ruedas[i].Rotation = new Vector3(rx, ry, 0.0f);
		}
	}

	private void SimularTraccionSuperdeportivo(
		float dt,
		Vector3 normalSuelo,
		Vector3 frenteH,
		Vector3 derechaH,
		Vector3 velHoriz,
		float vForward,
		float vRight,
		bool activo,
		float throttle,
		float steerInput,
		float agarre,
		float nieve)
	{
		if (Sleeping && activo && (Mathf.Abs(throttle) > 0.05f || _entradaTurbo)) Sleeping = false;

		// Carga aerodinámica real (downforce) para pegar el superdeportivo en cruces y lomas
		float speedSq = velHoriz.LengthSquared();
		if (speedSq > 225.0f)
		{
			ApplyCentralForce(-GlobalTransform.Basis.Y * Mathf.Min(speedSq * 0.42f, Mass * 9.5f));
		}

		// Nitro / Turbo
		bool quiereNitro = activo && _entradaTurbo && !_entradaFrenoPie && throttle > 0.05f && NitroEnergia > 1.5f;
		NitroActivo = quiereNitro;
		if (quiereNitro) NitroEnergia = Mathf.Max(0.0f, NitroEnergia - 24.0f * dt);

		// Marcha automática 1..7 / Reversa (0)
		if (vForward < -0.5f) MarchaActual = 0;
		else
		{
			float ratioV = Mathf.Clamp(Mathf.Abs(vForward) / Mathf.Max(10.0f, Spec.VelocidadMax), 0.0f, 1.0f);
			MarchaActual = Mathf.Clamp(1 + (int)(ratioV * 6.4f), 1, 7);
		}

		bool frenoPie = activo && _entradaFrenoPie;
		bool frenoMano = activo && _entradaFreno;

		// Detección de Donut 360° y Drift controlado
		HaciendoDonut = frenoMano && throttle > 0.25f && Mathf.Abs(steerInput) > 0.35f && Mathf.Abs(vForward) < 11.5f;
		Derrapando = !HaciendoDonut && (
			(frenoMano && Mathf.Abs(vForward) > 5.0f && (Mathf.Abs(steerInput) > 0.12f || Mathf.Abs(vRight) > 2.6f)) ||
			(Mathf.Abs(vRight) > 3.6f && velHoriz.Length() > 7.5f)
		);

		float slipRad = velHoriz.LengthSquared() > 2.0f ? Mathf.Abs(Mathf.Atan2(vRight, Mathf.Max(1.0f, Mathf.Abs(vForward)))) : 0.0f;
		AnguloDerrapeDeg = (Derrapando || HaciendoDonut) ? Mathf.RadToDeg(slipRad) : Mathf.Lerp(AnguloDerrapeDeg, 0.0f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));

		if (Derrapando || HaciendoDonut)
		{
			if (!quiereNitro) NitroEnergia = Mathf.Min(100.0f, NitroEnergia + 14.0f * dt);
			PuntajeDriftTick = HaciendoDonut
				? (240.0f + Mathf.Abs(AngularVelocity.Y) * 95.0f) * dt
				: (Mathf.Clamp(velHoriz.Length() * 6.2f, 20.0f, 420.0f) * Mathf.Clamp(AnguloDerrapeDeg / 22.0f, 0.35f, 2.2f)) * dt;
		}
		else
		{
			PuntajeDriftTick = 0.0f;
			if (!quiereNitro) NitroEnergia = Mathf.Min(100.0f, NitroEnergia + 5.5f * dt);
		}

		// Llamas de escape Nitro pulsantes
		_pulsoNitro += dt * 36.0f;
		bool mostrarLlama = NitroActivo && !Destruido;
		if (_llamaNitroIzq != null && _llamaNitroDer != null)
		{
			_llamaNitroIzq.Visible = mostrarLlama;
			_llamaNitroDer.Visible = mostrarLlama;
			if (mostrarLlama)
			{
				float scL = 0.78f + 0.32f * Mathf.Sin(_pulsoNitro);
				_llamaNitroIzq.Scale = new Vector3(1.0f, scL, 1.0f);
				_llamaNitroDer.Scale = new Vector3(1.0f, 0.80f + 0.30f * Mathf.Cos(_pulsoNitro * 1.15f), 1.0f);
			}
		}

		// Humo de cauchos traseros y chirrido al derrapar / donut
		if ((Derrapando || HaciendoDonut) && _gestor != null)
		{
			_acumHumoDrift += dt;
			if (_acumHumoDrift >= (_esMovilVeh ? 0.14f : 0.07f))
			{
				_acumHumoDrift = 0.0f;
				Vector3 pRL = GlobalTransform * new Vector3(-Spec.Dim.X * 0.40f, 0.18f, Spec.Dim.Z * 0.31f);
				Vector3 pRR = GlobalTransform * new Vector3(Spec.Dim.X * 0.40f, 0.18f, Spec.Dim.Z * 0.31f);
				Color colHumo = nieve > 0.25f ? new Color(0.88f, 0.94f, 1.0f, 0.56f) : new Color(0.82f, 0.82f, 0.84f, 0.50f);
				_gestor.CrearPuffVfx(pRL, Vector3.Up * 1.1f - frenteH * 1.2f, 0.22f, 0.95f, 0.52f, colHumo, false);
				_gestor.CrearPuffVfx(pRR, Vector3.Up * 1.1f - frenteH * 1.2f, 0.22f, 0.95f, 0.52f, colHumo, false);
			}
			if (OcupadoPorJugador && nieve < 0.45f)
			{
				_gestor.Audio?.ReproducirChirridoCauchos(HaciendoDonut ? 0.92f : Mathf.Clamp(AnguloDerrapeDeg / 45.0f, 0.38f, 0.92f), GlobalPosition);
			}
		}

		// Rodadas en nieve (0 draw calls extra, comparte MultiMesh de huellas)
		if (nieve >= 0.15f && velHoriz.Length() > 1.2f && _mundo?.Clima?.Nieve != null)
		{
			Vector3 rIzq = GlobalTransform * new Vector3(-Spec.Dim.X * 0.40f, 0.05f, Spec.Dim.Z * 0.30f);
			Vector3 rDer = GlobalTransform * new Vector3(Spec.Dim.X * 0.40f, 0.05f, Spec.Dim.Z * 0.30f);
			_mundo.Clima.Nieve.RegistrarRodadaVehiculo(GetInstanceId(), rIzq, rDer, frenteH, Derrapando || HaciendoDonut);
		}

		Vector3 gravVec = Vector3.Down * _gravedad;
		Vector3 gravPendiente = gravVec - normalSuelo * gravVec.Dot(normalSuelo);

		// Hill-hold al estar detenido o frenando con pie (NUNCA mete reversa)
		if (frenoPie && Mathf.Abs(vForward) < 2.4f && !HaciendoDonut)
		{
			ApplyCentralForce(-gravPendiente * Mass);
			LinearVelocity = new Vector3(
				Mathf.MoveToward(LinearVelocity.X, 0.0f, 34.0f * dt),
				LinearVelocity.Y,
				Mathf.MoveToward(LinearVelocity.Z, 0.0f, 34.0f * dt)
			);
			AngularVelocity = new Vector3(AngularVelocity.X * 0.8f, Mathf.MoveToward(AngularVelocity.Y, 0.0f, 18.0f * dt), AngularVelocity.Z * 0.8f);
			return;
		}
		if (!HaciendoDonut && (!activo || Mathf.Abs(throttle) < 0.05f) && Mathf.Abs(vForward) < 1.6f)
		{
			ApplyCentralForce(-gravPendiente * Mass);
			LinearVelocity = new Vector3(
				Mathf.MoveToward(LinearVelocity.X, 0.0f, 18.0f * dt),
				LinearVelocity.Y,
				Mathf.MoveToward(LinearVelocity.Z, 0.0f, 18.0f * dt)
			);
			AngularVelocity = new Vector3(AngularVelocity.X * 0.85f, Mathf.MoveToward(AngularVelocity.Y, 0.0f, 14.0f * dt), AngularVelocity.Z * 0.85f);
			return;
		}

		float gripBase = Tipo == TipoVehiculoUrbano.SuperMcLaren650S ? 18.0f : 15.5f;
		float gripLat = (HaciendoDonut ? 3.2f : (Derrapando ? 4.2f : gripBase)) * agarre;
		ApplyCentralForce(-derechaH * vRight * Mass * gripLat);
		ApplyCentralForce(-derechaH * gravPendiente.Dot(derechaH) * Mass);

		float factorSalud = ModoCarrera ? 1.0f : Mathf.Clamp(0.55f + 0.45f * SaludPorcentaje, 0.55f, 1.0f);
		float maxVel = Spec.VelocidadMax * (quiereNitro ? 1.32f : 1.0f) * factorSalud;
		float acel = Spec.Aceleracion * (quiereNitro ? 1.48f : 1.0f) * factorSalud * Mathf.Lerp(0.68f, 1.0f, agarre);

		if (frenoPie)
		{
			float brakeAccel = 28.0f * agarre;
			ApplyCentralForce(-frenteH * Mathf.Clamp(vForward * 7.5f, -brakeAccel, brakeAccel) * Mass);
		}
		else if (HaciendoDonut)
		{
			// Empuje suave adelante + rotación intensa 360° en el sitio
			float targetDonutV = 4.6f;
			ApplyCentralForce(frenteH * Mathf.Clamp((targetDonutV - vForward) * 5.0f, -12.0f, 16.0f) * Mass);
			float yawDonut = Mathf.Sign(_anguloDireccion != 0.0f ? _anguloDireccion : steerInput) * 3.65f;
			ApplyTorque(Vector3.Up * (yawDonut - AngularVelocity.Y) * Mass * 9.5f);
			return;
		}
		else if (Mathf.Abs(throttle) > 0.05f)
		{
			float targetV = throttle >= 0.0f ? throttle * maxVel : throttle * Mathf.Min(17.5f, maxVel * 0.45f);
			bool contra = (throttle > 0.0f && vForward < -0.5f) || (throttle < 0.0f && vForward > 0.5f);
			float tasa = contra ? 36.0f : acel;
			if (frenoMano && vForward > 8.0f) tasa *= 0.42f;
			float fuerza = Mathf.Clamp((targetV - vForward) * 4.5f, -tasa, tasa) * Mass;
			ApplyCentralForce(frenteH * fuerza - frenteH * gravPendiente.Dot(frenteH) * Mass * 0.65f);
		}
		else
		{
			// Freno motor ligero + arrastre aerodinámico
			ApplyCentralForce(-frenteH * vForward * Mass * 1.45f);
		}

		// Dirección ágil con asistencia de drift controlable (evita trompos bruscos)
		float speedFactor = Mathf.Abs(vForward) > 0.25f ? Mathf.Clamp(Mathf.Abs(vForward) / 2.2f, 0.28f, 1.0f) : 0.0f;
		float sentido = vForward < -0.35f ? -1.0f : 1.0f;
		float multDriftYaw = Derrapando ? 1.32f : 1.0f;
		float targetYawRate = _anguloDireccion * Spec.GiroRad * speedFactor * sentido * multDriftYaw;
		float yawTorqueMult = Derrapando ? 6.8f : 7.8f;
		ApplyTorque(Vector3.Up * (targetYawRate - AngularVelocity.Y) * Mass * yawTorqueMult);
	}

	private bool IntentarAtropellarJugador(Jugador jug, Vector3 dirMov, float velImpacto)
	{
		if (jug == null || !IsInstanceValid(jug) || jug == _piloto || _cooldownAtropelloJugador > 0.0f) return false;
		if (jug.EstaMuerto || jug.EnVehiculo || jug.EnModoDron || jug.EnInspectorSandbox) return false;

		_cooldownAtropelloJugador = 0.85f;
		float multMasa = EsAutobus ? 1.55f : 1.0f;
		float dano = Mathf.Clamp(velImpacto * 5.2f * multMasa, 12.0f, EsAutobus ? 92.0f : 72.0f);

		Vector3 haciaJug = jug.GlobalPosition - GlobalPosition;
		haciaJug.Y = 0.0f;
		Vector3 dirEmpuje = haciaJug.LengthSquared() > 0.04f
			? (haciaJug.Normalized() * 0.45f + dirMov * 0.55f).Normalized()
			: dirMov;

		float magHoriz = Mathf.Clamp(velImpacto * (EsAutobus ? 1.55f : 1.25f), 5.0f, 16.5f);
		float magVert = Mathf.Clamp(2.6f + velImpacto * 0.28f, 2.8f, 6.2f);
		Vector3 impulso = dirEmpuje * magHoriz + Vector3.Up * magVert;

		string alerta = EsAutobus
			? $"🚌 ¡TE ATROPELLÓ EL AUTOBÚS! (-{dano:F0} HP)"
			: $"🚗 ¡TE ATROPELLÓ UN {Spec.Nombre}! (-{dano:F0} HP)";
		jug.EyectorPorChoque(impulso, dano, alerta);
		_gestor?.Audio?.ReproducirGolpeNpcSuelo(jug.GlobalPosition);
		TocarBocina();
		LinearVelocity *= 0.42f;
		TelemetriaLive.Info("ATROPELLO", $"Jugador impactado por {Spec.Nombre} a {velImpacto * 3.6f:F0} km/h | daño={dano:F0} | impulso={magHoriz:F1}m/s");
		return true;
	}

	private void ProcesarImpactosYAtropellos(float dt)
	{
		Vector3 velPreH = new Vector3(_velPreFisica.X, 0.0f, _velPreFisica.Z);
		Vector3 velActH = new Vector3(LinearVelocity.X, 0.0f, LinearVelocity.Z);
		float rapPre = _velPreFisica.Length();
		float rapAct = LinearVelocity.Length();
		float deltaV = (LinearVelocity - _velPreFisica).Length();
		float velImpacto = Mathf.Max(rapPre, rapAct);
		float velCaidaMax = Mathf.Max(Mathf.Abs(_velPreFisica.Y), Mathf.Abs(LinearVelocity.Y));
		bool cayendoFuerte = velCaidaMax >= 2.6f;
		bool enLlamasVeh = Ardiendo || (Destruido && _tiempoFuegoPostExplosion > 0.0f);

		// 0. Chequeo sólido OBB contra postes de alumbrado para vehículos conducidos por el jugador (solo si el vehículo se está moviendo)
		if (OcupadoPorJugador && velImpacto > 0.35f && _mundo?.Ambientacion != null && _cooldownChoque <= 0.0f)
		{
			int resPoste = _mundo.Ambientacion.VerificarContactoPosteVehiculoObb(
				GlobalTransform, Spec.Dim * 0.5f, velImpacto, EsAutobus, _gestor, out Vector3 posPoste);
			if (resPoste == 1)
			{
				Vector3 dirReb = GlobalPosition - posPoste;
				dirReb.Y = 0.0f;
				dirReb = dirReb.LengthSquared() > 0.01f ? dirReb.Normalized() : GlobalTransform.Basis.Z;
				float inten = Mathf.Clamp((velImpacto - 1.5f) / 11.0f, 0.28f, 1.0f);
				float dmgAuto = EsAutobus
					? Mathf.Clamp(velImpacto * 0.65f, 4.0f, 14.0f)
					: Mathf.Clamp(7.0f + velImpacto * 1.45f, 9.0f, 36.0f);
				RecibirDano(dmgAuto, posPoste, dirReb * 2.4f, TipoDanoVehiculo.Choque, _gestor);
				LinearVelocity *= EsAutobus ? 0.88f : 0.66f;
				EmitirChispasChoque(posPoste, dirReb, inten);
				_gestor?.Audio?.ReproducirChoqueVehiculo(inten, posPoste);
				_gestor?.Audio?.ReproducirChispaElectrica(posPoste);
				_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.28f + inten * 0.40f);
				_cooldownChoque = 0.28f;
			}
			else if (resPoste == 2)
			{
				// Contacto lento: impedir físicamente que el poste atraviese la carrocería empujando suave hacia afuera
				Vector3 dirOut = GlobalPosition - posPoste;
				dirOut.Y = 0.0f;
				if (dirOut.LengthSquared() > 0.001f)
				{
					dirOut = dirOut.Normalized();
					float vHacia = LinearVelocity.Dot(-dirOut);
					if (vHacia > 0.0f) LinearVelocity += dirOut * (vHacia + 0.6f);
					GlobalPosition += dirOut * 0.06f;
				}
			}
		}

		if (velImpacto < 2.2f && deltaV < 2.6f) return;

		Vector3 dirMov = rapPre > 0.4f ? (_velPreFisica / rapPre)
			: (rapAct > 0.4f ? (LinearVelocity / rapAct) : -GlobalTransform.Basis.Z);
		if (dirMov.LengthSquared() < 0.001f) dirMov = Vector3.Forward; else dirMov = dirMov.Normalized();

		// 1B. Atropello real al jugador a pie si un vehículo en marcha (tráfico NPC o autobús) lo impacta!
		if (!OcupadoPorJugador && velImpacto >= 2.0f && _cooldownAtropelloJugador <= 0.0f)
		{
			var jug = _combate?.JugadorPrincipal;
			if (jug != null && IsInstanceValid(jug) && jug != _piloto && !jug.EstaMuerto && !jug.EnVehiculo && !jug.EnTolvaPickup && !jug.EnModoDron && !jug.EnInspectorSandbox && !JugadorEstaSobreTecho(jug))
			{
				Vector3 localPies = GlobalTransform.AffineInverse() * jug.GlobalPosition;
				Vector3 localJug = localPies + Vector3.Up * 0.9f;
				float limX = Spec.Dim.X * 0.5f + 0.55f;
				float limZ = Spec.Dim.Z * 0.5f + 0.65f;
				// Solo atropella si los pies del jugador están a nivel de calzada/parachoques (jamás sobre el capó o el techo)
				if (Mathf.Abs(localJug.X) <= limX && Mathf.Abs(localJug.Z) <= limZ &&
					localPies.Y >= -0.45f && localPies.Y < Spec.Dim.Y * 0.48f)
				{
					IntentarAtropellarJugador(jug, dirMov, velImpacto);
				}
			}
		}

		// 1C. Choque físico real contra Motocicleta Urbana (en movimiento o detenida, incluyendo choque frontal tráfico vs moto)
		if (velImpacto >= 2.2f && _mundo != null)
		{
			var motos = _mundo.ObtenerMotos();
			if (motos != null)
			{
				for (int mIdx = 0; mIdx < motos.Count; mIdx++)
				{
					var moto = motos[mIdx];
					if (moto == null || !IsInstanceValid(moto) || moto.Destruida) continue;
					float rBroad = Spec.Dim.Z * 0.5f + 2.2f;
					Vector3 dPos = moto.GlobalPosition - GlobalPosition;
					if (dPos.X * dPos.X + dPos.Z * dPos.Z > rBroad * rBroad) continue;
					Vector3 localM = GlobalTransform.AffineInverse() * (moto.GlobalPosition + Vector3.Up * 0.55f);
					if (Mathf.Abs(localM.X) <= Spec.Dim.X * 0.5f + 0.50f &&
						Mathf.Abs(localM.Z) <= Spec.Dim.Z * 0.5f + 0.95f &&
						localM.Y >= -0.5f && localM.Y <= Spec.Dim.Y + 0.8f)
					{
						Vector3 velMotoH = new Vector3(moto.Velocity.X, 0.0f, moto.Velocity.Z);
						Vector3 nOut = dPos;
						nOut.Y = 0.0f;
						nOut = nOut.LengthSquared() > 0.001f ? nOut.Normalized() : dirMov;
						Vector3 vRel = velMotoH - velPreH;
						float vImpactoRel = Mathf.Max(-vRel.Dot(nOut), vRel.Length() * 0.72f);
						if (vImpactoRel >= 3.8f)
						{
							moto.RecibirImpactoVehiculo(this, (GlobalPosition + moto.GlobalPosition) * 0.5f + Vector3.Up * 0.6f, nOut, vImpactoRel);
						}
					}
				}
			}
		}

		// 1D. Salpicadura de agua si el vehículo cruza el Canal Río Güey o una calle inundada (Extreme Weather)
		float yAguaVeh = GlobalPosition.Y;
		bool vehEnCanal = _mundo?.ParqueSantos != null && _mundo.ParqueSantos.EstaEnAguaCanal(GlobalPosition, out yAguaVeh);
		bool vehEnInund = !vehEnCanal &&
			(_mundo?.Clima?.NivelInundacion ?? 0.0f) > 0.22f &&
			_mundo != null &&
			Mathf.Abs(GlobalPosition.Y - _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z)) <= 1.8f;
		if (vehEnInund) yAguaVeh = GlobalPosition.Y + 0.08f;
		if (velImpacto > 2.2f && (_tickFisica % 3 == 0) && (vehEnCanal || vehEnInund))
		{
			float fVel = Mathf.Clamp(velImpacto / 16.0f, 0.25f, 1.0f);
			Vector3 derV = GlobalTransform.Basis.X;
			derV.Y = 0.0f;
			if (derV.LengthSquared() > 0.001f) derV = derV.Normalized();
			Vector3 posW = new Vector3(GlobalPosition.X, Mathf.Max(GlobalPosition.Y + 0.08f, yAguaVeh + 0.05f), GlobalPosition.Z);
			Color colSp = new Color(0.82f, 0.95f, 1.0f, 0.78f);
			_gestor?.CrearPuffVfx(posW + derV * (Spec.Dim.X * 0.45f), derV * (3.5f * fVel) + Vector3.Up * (3.2f * fVel), 0.18f, 1.1f * fVel + 0.35f, 0.38f, colSp, false);
			_gestor?.CrearPuffVfx(posW - derV * (Spec.Dim.X * 0.45f), -derV * (3.5f * fVel) + Vector3.Up * (3.2f * fVel), 0.18f, 1.1f * fVel + 0.35f, 0.38f, colSp, false);
			if ((_tickFisica % 9 == 0)) _gestor?.Audio?.ReproducirSalpicaduraAgua(fVel, GlobalPosition);
		}

		// 1. Atropello letal de enemigos y civiles en pánico
		if (velImpacto >= 3.2f && _cooldownAtropello <= 0.0f)
		{
			float radioHit = EsAutobus ? 2.55f : 1.85f;
			float rSq = radioHit * radioHit;
			Vector3 centroFrente = GlobalPosition + dirMov * (Spec.Dim.Z * 0.28f);

			var npcs = _combate?.ObtenerEnemigosVivos();
			if (npcs != null)
			{
				for (int i = npcs.Count - 1; i >= 0; i--)
				{
					var en = npcs[i];
					if (en == null || !IsInstanceValid(en) || en.Muerto) continue;
					if (en.GlobalPosition.DistanceSquaredTo(centroFrente) <= rSq)
					{
						en.RecibirDano(190.0f, en.GlobalPosition, (dirMov + Vector3.Up * 0.45f) * velImpacto * 1.25f, esExplosion: true);
						_cooldownAtropello = 0.14f;
						_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.20f);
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
					if (cv.GlobalPosition.DistanceSquaredTo(centroFrente) <= rSq)
					{
						cv.RecibirDano(180.0f, cv.GlobalPosition, (dirMov + Vector3.Up * 0.45f) * velImpacto * 1.25f, esExplosion: true);
						_cooldownAtropello = 0.14f;
						_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.16f);
					}
				}
			}
		}

		if (_cooldownChoque > 0.0f) return;

		// 2. Barrido frontal/trasero de 3 rayos en el parachoques ANTES de que Jolt detenga el vehículo!
		// Para tráfico NPC en calma, solo comprobar cada 2 ticks para ahorrar raycasts de CPU
		bool ejecutarBarrido = OcupadoPorJugador || EsAutobus || ((_tickFisica & 1) == 0);
		var space = GetWorld3D()?.DirectSpaceState;
		if (ejecutarBarrido && space != null && velImpacto >= 2.6f)
		{
			Vector3 latVec = new Vector3(-dirMov.Z, 0.0f, dirMov.X);
			float altRay = EsAutobus ? 1.12f : 0.64f;
			float alcance = Spec.Dim.Z * 0.50f + Mathf.Clamp(velImpacto * dt * 2.5f + 0.48f, 0.48f, 1.65f);
			float[] offsetsLat = { 0.0f, -Spec.Dim.X * 0.36f, Spec.Dim.X * 0.36f };
			var excl = _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });

			Node mejorCol = null;
			Vector3 mejorPos = Vector3.Zero;
			Vector3 mejorNorm = -dirMov;
			float mejorDistSq = float.MaxValue;
			float mejorLado = 0.0f;

			for (int r = 0; r < 3; r++)
			{
				Vector3 ori = GlobalPosition + Vector3.Up * altRay + latVec * offsetsLat[r];
				Vector3 fin = ori + dirMov * alcance;
				var q = PhysicsRayQueryParameters3D.Create(ori, fin);
				q.CollisionMask = 1;
				q.Exclude = excl;
				var hit = space.IntersectRay(q);
				if (hit.Count == 0) continue;
				if (hit["collider"].Obj is not Node col || col == _piloto) continue;
				if (col.HasMeta("is_road_surface")) continue;
				Vector3 n = hit["normal"].AsVector3();
				if (Mathf.Abs(n.Y) > 0.68f) continue; // Ignorar pendiente de asfalto / rampa suave

				Vector3 hp = hit["position"].AsVector3();
				float dSq = ori.DistanceSquaredTo(hp);
				if (dSq < mejorDistSq)
				{
					mejorDistSq = dSq;
					mejorCol = col;
					mejorPos = hp;
					mejorNorm = n;
					mejorLado = offsetsLat[r];
				}
			}

			if (mejorCol != null && ProcesarColisionContraObjetivo(mejorCol, mejorPos, mejorNorm, dirMov, velImpacto, deltaV, mejorLado))
			{
				return;
			}
		}

		// 2B. Barrido 3D vertical/diagonal cuando el auto cae o es lanzado por el tanque/explosión:
		// detecta árboles, postes, techos, casas u otros vehículos justo DEBAJO o en su trayectoria real!
		if (cayendoFuerte && space != null)
		{
			var exclV = _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });
			Vector3 dirCaida = _velPreFisica.LengthSquared() > 2.0f ? _velPreFisica.Normalized() : Vector3.Down;
			float alcCaida = Mathf.Clamp(Spec.Dim.Y * 0.72f + velCaidaMax * dt * 2.5f + 0.55f, 1.15f, 3.6f);
			Vector3[] origs =
			{
				GlobalPosition,
				GlobalPosition + GlobalTransform.Basis.Z * (Spec.Dim.Z * 0.34f),
				GlobalPosition - GlobalTransform.Basis.Z * (Spec.Dim.Z * 0.34f),
				GlobalPosition + GlobalTransform.Basis.X * (Spec.Dim.X * 0.34f),
				GlobalPosition - GlobalTransform.Basis.X * (Spec.Dim.X * 0.34f)
			};
			for (int k = 0; k < origs.Length; k++)
			{
				var qD = PhysicsRayQueryParameters3D.Create(origs[k], origs[k] + dirCaida * alcCaida);
				qD.CollisionMask = 1;
				qD.Exclude = exclV;
				var hitD = space.IntersectRay(qD);
				if (hitD.Count == 0) continue;
				if (hitD["collider"].Obj is not Node colD || colD == _piloto) continue;
				Vector3 posD = hitD["position"].AsVector3();
				Vector3 nD = hitD["normal"].AsVector3();
				if (colD.HasMeta("is_road_surface"))
				{
					if (deltaV >= 5.5f || velCaidaMax >= 6.5f)
					{
						float eKjSuelo = 0.5f * Mass * Mathf.Max(deltaV, velCaidaMax) * Mathf.Max(deltaV, velCaidaMax) * 0.001f;
						_gestor?.CrearMarcaImpactoVehiculo(posD, nD, enLlamas: enLlamasVeh, escala: Mathf.Clamp(1.1f + eKjSuelo / 160.0f, 1.1f, 2.8f), col: colD);
						_gestor?.CrearPuffVfx(posD + Vector3.Up * 0.15f, Vector3.Up * 2.2f, 0.35f, 1.45f, 0.65f, enLlamasVeh ? new Color(1.0f, 0.45f, 0.08f, 0.85f) : new Color(0.62f, 0.58f, 0.52f, 0.65f), enLlamasVeh);
						if (!Destruido) RecibirDano(Mathf.Clamp(eKjSuelo * 0.45f, 8.0f, 95.0f), posD, Vector3.Up * 2.0f, TipoDanoVehiculo.Choque, _gestor);
						if (enLlamasVeh)
						{
							_gestor?.RegistrarZonaFuego(posD + Vector3.Up * 0.15f, radio: 3.4f, duracion: 18.0f, intensidad: 1.15f, fuente: "auto en llamas impactando suelo");
							_mundo?.Ambientacion?.IncendiarArbolEnPunto(posD, 12.0f, _gestor, 4.6f);
						}
						_gestor?.Audio?.ReproducirChoqueVehiculo(Mathf.Clamp(velCaidaMax / 16.0f, 0.35f, 1.0f), posD);
						_cooldownChoque = 0.34f;
						return;
					}
					continue;
				}
				if (ProcesarColisionContraObjetivo(colD, posD, nD, dirCaida, Mathf.Max(velImpacto, velCaidaMax), Mathf.Max(deltaV, velCaidaMax), 0.0f))
				{
					return;
				}
			}
		}

		// 3. Contactos físicos directos reportados por Jolt (cubre choques laterales, muros tras frenazo instantáneo y escombros)
		foreach (Node body in GetCollidingBodies())
		{
			if (body == null || body == _piloto) continue;
			if (body.HasMeta("is_road_surface")) continue;

			// Escombros pesados cayendo encima
			if (body is RigidBody3D rbEscombro && rbEscombro is not VehiculoUrbano && !rbEscombro.Freeze)
			{
				float velImpEsc = (rbEscombro.LinearVelocity - _velPreFisica).Length();
				if (velImpEsc > 4.5f && rbEscombro.Mass >= 10.0f)
				{
					float dEsc = Mathf.Clamp(velImpEsc * (rbEscombro.Mass * 0.055f), 8.0f, 55.0f);
					RecibirDano(dEsc, rbEscombro.GlobalPosition, rbEscombro.LinearVelocity * 0.6f, TipoDanoVehiculo.Escombro, _gestor);
					_gestor?.Audio?.ReproducirChoqueVehiculo(Mathf.Clamp(dEsc / 45.0f, 0.3f, 0.95f), GlobalPosition);
					EmitirChispasChoque(rbEscombro.GlobalPosition, Vector3.Up, 0.6f);
					_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.45f);
					_cooldownChoque = 0.32f;
					return;
				}
			}

			Vector3 puntoAprox = GlobalPosition + dirMov * (Spec.Dim.Z * 0.46f) + Vector3.Up * 0.65f;
			if (body is Node3D n3 && !body.HasMeta("is_postes_ambient") && !body.HasMeta("is_arboles_ambient") && !body.HasMeta("is_building_chunk"))
			{
				Vector3 hacia = n3.GlobalPosition - GlobalPosition;
				hacia.Y = 0.0f;
				if (hacia.LengthSquared() > 0.04f && hacia.Length() < 12.0f)
				{
					puntoAprox = GlobalPosition + hacia.Normalized() * Mathf.Min(Spec.Dim.Z * 0.48f, hacia.Length() * 0.6f) + Vector3.Up * 0.65f;
				}
			}

			if (ProcesarColisionContraObjetivo(body, puntoAprox, -dirMov, dirMov, velImpacto, deltaV, 0.0f))
			{
				return;
			}
		}
	}

	private bool ProcesarColisionContraObjetivo(
		Node body,
		Vector3 puntoImpacto,
		Vector3 normalImpacto,
		Vector3 dirMov,
		float velImpacto,
		float deltaV,
		float ladoX)
	{
		if (body == null || body == _piloto || body.HasMeta("is_road_surface")) return false;

		if (body is Jugador jugImpactado && !OcupadoPorJugador && velImpacto >= 1.8f)
		{
			return IntentarAtropellarJugador(jugImpactado, dirMov, velImpacto);
		}

		// Solo suprimir roces suaves de tráfico NPC en calma; si el vehículo cae, arde o salió disparado por un tanque/explosión, SÍ causa daño real!
		bool enLlamasAhora = Ardiendo || (Destruido && _tiempoFuegoPostExplosion > 0.0f);
		bool lanzadoOCayendo = Math.Abs(_velPreFisica.Y) >= 2.2f || Math.Abs(LinearVelocity.Y) >= 2.2f || velImpacto >= 11.5f;
		if (!OcupadoPorJugador && TieneConductorNpc && !enLlamasAhora && !lanzadoOCayendo && !Destruido)
		{
			if (body.HasMeta("is_postes_ambient") || body.HasMeta("is_arboles_ambient") ||
				body.HasMeta("is_semaforos_ambient") || body.HasMeta("is_surtidor_gasolina") ||
				body.HasMeta("is_building_chunk") || body.HasMeta("interior_building_id") ||
				body is PiezaEstructural || body is VidrioRompible || body is CorotoReactivo ||
				body is VehiculoUrbano || PuertaInteractiva.ResolverDesdeCollider(body) != null)
			{
				LinearVelocity *= 0.20f;
				_cooldownChoque = 0.45f;
				return true;
			}
		}

		if (body is VidrioRompible vid && velImpacto >= 2.2f)
		{
			vid.Romper(puntoImpacto, dirMov, _gestor);
			RecibirDano(2.0f, puntoImpacto, Vector3.Zero, TipoDanoVehiculo.Choque, _gestor);
			return false;
		}

		if (body is CorotoReactivo cor && velImpacto >= 2.2f)
		{
			cor.RecibirImpacto(velImpacto * 5.0f, cor.GlobalPosition, dirMov * velImpacto * 1.2f, _gestor);
			return false;
		}

		if (PuertaInteractiva.ResolverDesdeCollider(body) is PuertaInteractiva pu && velImpacto >= 4.0f)
		{
			float inten = Mathf.Clamp((velImpacto - 3.0f) / 12.0f, 0.25f, 1.0f);
			pu.RecibirDano(velImpacto * (EsAutobus ? 16.0f : 8.5f), puntoImpacto, dirMov * velImpacto * 1.6f, _gestor);
			RecibirDano(EsAutobus ? 4.0f : Mathf.Clamp(velImpacto * 0.9f, 5.0f, 16.0f), puntoImpacto, -dirMov * 2.0f, TipoDanoVehiculo.Choque, _gestor);
			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.25f + inten * 0.35f);
			_cooldownChoque = 0.30f;
			return true;
		}

		// ÁRBOLES: daño proporcional a la energía cinética E = 0.5*m*v²; si el auto está en llamas lo incendia y los restos siguen ardiendo!
		if (body.HasMeta("is_arboles_ambient") && (velImpacto >= 2.8f || deltaV >= 2.8f))
		{
			float v = Mathf.Max(velImpacto, deltaV);
			float eKj = 0.5f * Mass * v * v * 0.001f;
			float inten = Mathf.Clamp((v - 2.2f) / 13.0f, 0.28f, 1.0f);
			float danoArbol = Mathf.Clamp(eKj * 1.65f, 18.0f, 420.0f);
			bool tumbo = _mundo?.Ambientacion?.DanarArbolEnPunto(puntoImpacto, danoArbol, _gestor, incendiar: enLlamasAhora, radioBusqueda: 3.2f) ?? false;
			if (enLlamasAhora && !tumbo)
			{
				_mundo?.Ambientacion?.IncendiarArbolEnPunto(puntoImpacto, 18.0f, _gestor, 3.6f);
			}
			_gestor?.CrearMarcaImpactoVehiculo(puntoImpacto, Vector3.Up, enLlamas: enLlamasAhora, escala: Mathf.Clamp(1.1f + eKj / 140.0f, 1.0f, 2.5f));

			float dmgAuto = EsAutobus
				? Mathf.Clamp(v * 0.85f, 5.0f, 18.0f)
				: Mathf.Clamp(8.0f + v * 1.85f, 10.0f, 48.0f);
			RecibirDano(dmgAuto, puntoImpacto, -dirMov * (tumbo ? 2.6f : 4.2f), TipoDanoVehiculo.Choque, _gestor);
			LinearVelocity *= tumbo ? (EsAutobus ? 0.86f : 0.62f) : 0.36f;
			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.32f + inten * 0.45f);
			if (OcupadoPorJugador && v >= 7.2f)
			{
				float magVidrio = Mathf.Clamp((v - 6.6f) / 10.0f * (EsAutobus ? 0.55f : 1.0f), 0.18f, 1.0f);
				RegistrarGolpeParabrisas(magVidrio, ladoX);
			}
			if (OcupadoPorJugador && v >= 10.5f && !EsAutobus)
			{
				_piloto.RecibirDano(Mathf.Clamp((v - 9.0f) * 1.8f, 4.0f, 16.0f), puntoImpacto);
			}
			_cooldownChoque = 0.34f;
			return true;
		}

		// POSTES ELÉCTRICOS: daño proporcional a la energía cinética E = 0.5*m*v² + chispas y marca de impacto!
		if (body.HasMeta("is_postes_ambient") && (velImpacto >= 2.8f || deltaV >= 2.8f))
		{
			float v = Mathf.Max(velImpacto, deltaV);
			float eKj = 0.5f * Mass * v * v * 0.001f;
			float inten = Mathf.Clamp((v - 2.0f) / 12.0f, 0.28f, 1.0f);
			float danoPoste = Mathf.Clamp(eKj * 1.45f, 16.0f, 380.0f);
			bool derribo = _mundo?.Ambientacion?.DanarPosteEnPunto(puntoImpacto, danoPoste, _gestor) ?? false;
			_gestor?.CrearMarcaImpactoVehiculo(puntoImpacto, normalImpacto, enLlamas: enLlamasAhora, escala: Mathf.Clamp(1.0f + eKj / 150.0f, 0.9f, 2.2f));

			float dmgAuto = EsAutobus
				? Mathf.Clamp(v * 0.65f, 4.0f, 14.0f)
				: Mathf.Clamp(7.0f + v * 1.45f, 9.0f, 36.0f);
			RecibirDano(dmgAuto, puntoImpacto, -dirMov * 2.4f, TipoDanoVehiculo.Choque, _gestor);
			LinearVelocity *= derribo ? (EsAutobus ? 0.90f : 0.68f) : 0.38f;
			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			if (derribo) _gestor?.Audio?.ReproducirChispaElectrica(puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.28f + inten * 0.42f);
			if (OcupadoPorJugador && v >= 7.4f)
			{
				float magVidrio = Mathf.Clamp((v - 6.8f) / 10.5f * (EsAutobus ? 0.48f : 0.90f), 0.16f, 0.95f);
				RegistrarGolpeParabrisas(magVidrio, ladoX);
			}
			_cooldownChoque = 0.34f;
			return true;
		}

		// SEMÁFOROS: daño proporcional a la energía cinética E = 0.5*m*v² + chispas y marca!
		if (body.HasMeta("is_semaforos_ambient") && (velImpacto >= 2.8f || deltaV >= 2.8f))
		{
			float v = Mathf.Max(velImpacto, deltaV);
			float eKj = 0.5f * Mass * v * v * 0.001f;
			float inten = Mathf.Clamp((v - 2.0f) / 12.0f, 0.28f, 1.0f);
			float danoSem = Mathf.Clamp(eKj * 1.55f, 18.0f, 360.0f);
			bool derribo = _mundo?.Ambientacion?.DanarSemaforoEnPunto(puntoImpacto, danoSem, _gestor) ?? false;
			_gestor?.CrearMarcaImpactoVehiculo(puntoImpacto, normalImpacto, enLlamas: enLlamasAhora, escala: Mathf.Clamp(0.95f + eKj / 150.0f, 0.9f, 2.0f));
			RecibirDano(EsAutobus ? 6.0f : Mathf.Clamp(7.0f + v * 1.4f, 9.0f, 34.0f), puntoImpacto, -dirMov * 2.2f, TipoDanoVehiculo.Choque, _gestor);
			LinearVelocity *= derribo ? (EsAutobus ? 0.90f : 0.68f) : 0.35f;
			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.28f + inten * 0.40f);
			_cooldownChoque = 0.34f;
			return true;
		}

		// SURTIDORES DE GASOLINA: chocar contra una bomba la revienta e inicia reacción en cadena!
		if (body.HasMeta("is_surtidor_gasolina") && (velImpacto >= 3.2f || deltaV >= 3.2f))
		{
			float v = Mathf.Max(velImpacto, deltaV);
			_mundo?.Ambientacion?.DanarSurtidorEnPunto(puntoImpacto, 150.0f, _gestor);
			RecibirDano(EsAutobus ? 12.0f : 24.0f, puntoImpacto, -dirMov * 3.0f, TipoDanoVehiculo.Choque, _gestor);
			EmitirChispasChoque(puntoImpacto, -dirMov, 0.90f);
			_gestor?.Audio?.ReproducirChoqueVehiculo(0.90f, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.65f);
			_cooldownChoque = 0.40f;
			return true;
		}

		// Si es tráfico NPC o bus IA en ciudad pacífica (sin caos del jugador), evitar que un roce NPC genere caos/daño espontáneo
		bool esTraficoCalmo = !OcupadoPorJugador && TieneConductorNpc && (_combate == null || !_combate.CaosDesatado);
		if (esTraficoCalmo)
		{
			if (body is VehiculoUrbano || body.HasMeta("is_building_chunk") || body.HasMeta("interior_building_id") || body is PiezaEstructural || body.HasMeta("is_arboles_ambient") || body.HasMeta("is_postes_ambient"))
			{
				LinearVelocity *= 0.25f;
				_cooldownChoque = 0.45f;
				return true;
			}
		}

		// CHOQUE CONTRA OTRO VEHÍCULO: transferencia de momento real según masas, daño a ambos, rayones y chispas!
		if (body is VehiculoUrbano otro && otro != this)
		{
			float velRel = Mathf.Max((_velPreFisica - otro.VelocidadPreFisica).Length(), Mathf.Max(velImpacto, deltaV));
			if (velRel < 2.6f) return false;

			otro.DespertarFisica();
			float inten = Mathf.Clamp((velRel - 2.0f) / 13.0f, 0.25f, 1.0f);
			float sumaMasas = Mathf.Max(500.0f, Mass + otro.Mass);
			float ratioOtro = Mass / sumaMasas;
			float ratioYo = otro.Mass / sumaMasas;

			// Empuje físico real (un SUV o Autobús desplaza y gira a un compacto!)
			Vector3 relPosOtro = puntoImpacto - otro.GlobalPosition;
			if (relPosOtro.LengthSquared() > 16.0f) relPosOtro = Vector3.Up * 0.5f;
			float impMag = Mathf.Clamp(velRel * ratioOtro * otro.Mass * 0.95f, 450.0f, 42000.0f);
			otro.ApplyImpulse(dirMov * impMag + Vector3.Up * (impMag * 0.06f), relPosOtro);

			float danoBase = Mathf.Clamp((velRel - 1.8f) * 3.8f, 7.0f, 76.0f);
			otro.RecibirDano(danoBase * Mathf.Clamp(ratioOtro * 2.1f, 0.55f, 2.3f), puntoImpacto, dirMov * velRel * 0.8f, TipoDanoVehiculo.Choque, _gestor);
			RecibirDano(danoBase * Mathf.Clamp(ratioYo * 1.75f, 0.32f, 1.55f), puntoImpacto, -dirMov * velRel * 0.35f, TipoDanoVehiculo.Choque, _gestor);

			// Reducción realista de velocidad del atacante según la masa del vehículo chocado
			LinearVelocity *= Mathf.Clamp(1.0f - ratioYo * 0.72f, 0.32f, 0.88f);

			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.26f + inten * 0.55f);
			if (OcupadoPorJugador && velRel >= 7.0f)
			{
				float magVidrio = Mathf.Clamp(((velRel - 6.2f) / 10.5f) * Mathf.Clamp(ratioYo * 1.85f, 0.42f, 1.35f), 0.18f, 1.0f);
				RegistrarGolpeParabrisas(magVidrio, ladoX);
			}
			if (OcupadoPorJugador && velRel >= 11.5f && !EsAutobus && !ModoCarrera)
			{
				_piloto.RecibirDano(Mathf.Clamp((velRel - 10.0f) * 2.0f, 4.0f, 18.0f), puntoImpacto);
			}
			if (OcupadoPorJugador && velRel >= 8.5f) _combate?.DesatarCaos("choque violento");
			_cooldownChoque = 0.34f;
			return true;
		}

		// CHOQUE CONTRA TANQUE T-72 (45 toneladas de acero!)
		if (body is TanqueT72)
		{
			float v = Mathf.Max(velImpacto, deltaV);
			if (v < 2.6f) return false;
			float inten = Mathf.Clamp(v / 12.0f, 0.35f, 1.0f);
			RecibirDano(Mathf.Clamp(v * 4.4f, 14.0f, 88.0f), puntoImpacto, -dirMov * 4.5f, TipoDanoVehiculo.Tanque, _gestor);
			EmitirChispasChoque(puntoImpacto, -dirMov, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.45f + inten * 0.50f);
			if (OcupadoPorJugador && v >= 5.2f)
			{
				float magVidrio = Mathf.Clamp((v - 4.4f) / 8.5f, 0.25f, 1.0f);
				RegistrarGolpeParabrisas(magVidrio, ladoX);
			}
			_cooldownChoque = 0.36f;
			return true;
		}

		// MUROS, CASAS Y EDIFICIOS (Física real basada en masa m y velocidad v: E = 0.5 * m * v² — daña a AMBOS!)
		int interiorEdId = -1;
		if (body.HasMeta("interior_building_id")) interiorEdId = (int)body.GetMeta("interior_building_id");
		else if (body.GetParent() is EdificioInterior ei1 && ei1.Registro != null) interiorEdId = ei1.Registro.Id;
		else if (body.GetParent()?.GetParent() is EdificioInterior ei2 && ei2.Registro != null) interiorEdId = ei2.Registro.Id;

		bool esMuroOEdificio = body is PiezaEstructural
			|| body.HasMeta("is_building_chunk")
			|| interiorEdId >= 0
			|| body.HasMeta("is_estructura_gasolinera")
			|| (body is StaticBody3D && deltaV >= 3.2f);

		if (esMuroOEdificio)
		{
			float vChoque = Mathf.Max(deltaV, velImpacto * 0.92f);
			if (vChoque < 2.8f) return false;

			// Energía cinética real en kilojoules: E_k = 0.5 * m * v² / 1000
			// Ej: Compacto 960kg @ 5m/s = 12 kJ | Sedán 1320kg @ 12m/s = 95 kJ | Pickup 2100kg @ 14m/s = 205 kJ | Bus 9200kg @ 10m/s = 460 kJ
			float energiaKJ = 0.5f * Mass * vChoque * vChoque * 0.001f;
			float factorMasaRigidez = Mathf.Clamp(Mathf.Sqrt(1450.0f / Mathf.Max(600.0f, Mass)), 0.42f, 1.30f);
			float inten = Mathf.Clamp((vChoque - 2.2f) / 12.0f + Mathf.Clamp(energiaKJ / 450.0f, 0.0f, 0.35f), 0.22f, 1.0f);

			// 1. DAÑO REAL A LA CASA / EDIFICIO proporcional a energía cinética (velocidad² × peso)!
			bool rompioMuro = false;
			if (energiaKJ >= 10.0f)
			{
				EdificioDestructible edDest = null;
				PiezaEstructural piezaDirecta = body as PiezaEstructural;
				if (piezaDirecta != null)
				{
					edDest = piezaDirecta.EdificioPadre;
				}
				else if (interiorEdId >= 0 && _mundo != null)
				{
					edDest = _mundo.ConvertirADestructiblePorId(interiorEdId);
				}
				else if (body.HasMeta("is_building_chunk") && _mundo != null)
				{
					edDest = _mundo.ConvertirADestructibleEnPunto(puntoImpacto, normalImpacto);
				}

				// Radio y potencia de impacto estructural proporcionales al ancho y energía cinética del vehículo (escala realista vs pared 480 HP)
				float danoMuro = Mathf.Clamp(energiaKJ * 2.4f, 40.0f, 720.0f);
				float radioImpactoMuro = Spec.Dim.X * 0.68f + Mathf.Clamp(energiaKJ / 180.0f, 0.35f, 2.4f);
				Vector3 impEscombros = dirMov * Mathf.Clamp(vChoque * 1.15f + Mass * 0.0012f, 4.0f, 22.0f) + Vector3.Up * 2.2f;

				if (piezaDirecta != null && IsInstanceValid(piezaDirecta) && !piezaDirecta.Destruida)
				{
					if (piezaDirecta.RecibirDano(danoMuro, puntoImpacto, impEscombros, _gestor, evaluarColapso: false))
					{
						rompioMuro = true;
					}
				}

				if (edDest != null && IsInstanceValid(edDest))
				{
					float rSq = radioImpactoMuro * radioImpactoMuro;
					var piezas = edDest.ObtenerPiezas();
					PiezaEstructural masCercana = null;
					float bestSq = (radioImpactoMuro + 3.2f) * (radioImpactoMuro + 3.2f);
					int danadas = 0;

					for (int i = 0; i < piezas.Count; i++)
					{
						var p = piezas[i];
						if (p == null || !IsInstanceValid(p) || p.Destruida || p == piezaDirecta) continue;
						float dSq = p.GlobalPosition.DistanceSquaredTo(puntoImpacto);
						if (dSq < bestSq) { bestSq = dSq; masCercana = p; }
						if (dSq <= rSq)
						{
							float dist = Mathf.Sqrt(dSq);
							float falloff = Mathf.Clamp(1.0f - (dist / (radioImpactoMuro + 0.5f)), 0.35f, 1.0f);
							// Columnas de concreto resisten más que paredes de bloque, pero sucumben ante vehículos pesados/rápidos
							float multTipo = p.Tipo == TipoPiezaEstructural.Columna ? 0.78f : 1.0f;
							if (p.RecibirDano(danoMuro * falloff * multTipo, puntoImpacto, impEscombros * falloff, _gestor, evaluarColapso: false))
							{
								rompioMuro = true;
							}
							danadas++;
						}
					}

					if (danadas == 0 && piezaDirecta == null && masCercana != null)
					{
						if (masCercana.RecibirDano(danoMuro, puntoImpacto, impEscombros, _gestor, evaluarColapso: false))
						{
							rompioMuro = true;
						}
					}

					// Evaluar colapso estructural real de la casa/edificio si se dañaron muros o columnas de soporte!
					edDest.EvaluarIntegridad(_gestor);
				}

				// Polvo de concreto/friso + cascajos + marca física de impacto/chamuscado en muro o techo no inflamable
				_gestor?.CrearMarcaImpactoVehiculo(puntoImpacto, normalImpacto, enLlamas: enLlamasAhora, escala: Mathf.Clamp(1.1f + energiaKJ / 130.0f, 1.1f, 2.9f), col: body);
				if (enLlamasAhora)
				{
					_gestor?.RegistrarZonaFuego(puntoImpacto, radio: 3.4f, duracion: 18.0f, intensidad: 1.15f, fuente: "auto en llamas impactando estructura");
					_mundo?.Ambientacion?.IncendiarArbolEnPunto(puntoImpacto, 12.0f, _gestor, 4.6f);
				}
				_gestor?.CrearPuffVfx(puntoImpacto, normalImpacto * 2.2f + Vector3.Up * 1.4f, 0.32f, 1.45f + inten * 1.2f, 0.72f, new Color(0.68f, 0.62f, 0.54f, 0.74f), false);
				if (rompioMuro)
				{
					_gestor?.Audio?.ReproducirDerrumbe(Mathf.Clamp(inten * 0.85f, 0.30f, 0.90f));
					// Conservación de energía: al atravesar un muro roto, el vehículo pierde la energía absorbida por la mampostería (~45 kJ) y conserva el resto!
					float energiaRestanteKJ = Mathf.Max(0.0f, energiaKJ - 42.0f);
					float vPost = Mathf.Sqrt(Mathf.Max(0.0f, energiaRestanteKJ * 2000.0f / Mathf.Max(500.0f, Mass)));
					LinearVelocity = dirMov * Mathf.Min(vChoque * 0.78f, vPost) + Vector3.Up * Mathf.Clamp(LinearVelocity.Y, -1.0f, 0.5f);
				}
			}

			// 2. DAÑO REAL AL VEHÍCULO según velocidad, peso y si atravesó o se estrelló en seco contra el muro
			float factorMuroCede = rompioMuro ? 0.68f : 1.0f;
			float dmgVeh = Mathf.Clamp((vChoque - 1.8f) * 3.9f * factorMasaRigidez * factorMuroCede, 5.0f, 96.0f);
			Vector3 impRebote = rompioMuro ? Vector3.Zero : (normalImpacto * Mathf.Clamp(vChoque * 0.30f * factorMasaRigidez, 1.0f, 4.8f));
			RecibirDano(dmgVeh, puntoImpacto, impRebote, TipoDanoVehiculo.Choque, _gestor);

			EmitirChispasChoque(puntoImpacto, normalImpacto, inten);
			_gestor?.Audio?.ReproducirChoqueVehiculo(inten, puntoImpacto);
			_sacudidaChoque = Mathf.Max(_sacudidaChoque, 0.24f + inten * 0.62f);

			if (OcupadoPorJugador && vChoque >= 6.8f)
			{
				float magVidrio = Mathf.Clamp(((vChoque - 6.0f) / 10.5f) * factorMasaRigidez * (rompioMuro ? 0.80f : 1.08f), 0.18f, 1.0f);
				RegistrarGolpeParabrisas(magVidrio, ladoX);
			}

			if (OcupadoPorJugador && vChoque >= 8.2f && !EsAutobus && !ModoCarrera)
			{
				float dmgPiloto = Mathf.Clamp((vChoque - 7.0f) * 2.0f * factorMuroCede, 4.0f, 24.0f);
				_piloto.RecibirDano(dmgPiloto, puntoImpacto);
				if (vChoque >= 11.5f)
				{
					_combate?.MostrarAlerta(rompioMuro
						? $"💥 ¡ATRAVESASTE LA PARED! (-{dmgPiloto:F0} HP)"
						: $"💥 ¡IMPACTO VIOLENTO! (-{dmgPiloto:F0} HP)", 2.2f);
				}
			}
			if (OcupadoPorJugador && (rompioMuro || vChoque >= 9.0f))
			{
				_combate?.DesatarCaos("choque contra edificio");
			}
			_cooldownChoque = 0.36f;
			return true;
		}

		return false;
	}

	private void ActualizarLuces()
	{
		bool lucesClima = _mundo?.Clima?.LucesAutomaticasActivas ?? false;
		bool encendidas = !Destruido && (lucesClima || (ModoCarrera && EsSuperdeportivo)) && (OcupadoPorJugador || TieneConductorNpc);
		bool frenandoVisual = !Destruido && (_entradaFreno || _entradaFrenoPie || _velAdelante < -0.5f || (TieneConductorNpc && !EsDeTraficoNpc && !ModoCarrera) || (encendidas && (OcupadoPorJugador || EsAutobus)));

		if (EsSuperdeportivo)
		{
			float emFaro = encendidas ? 2.4f : 0.0f;
			float emFreno = frenandoVisual ? 3.2f : (encendidas ? 0.85f : 0.15f);
			for (int i = 0; i < _matsFaroSuper.Count; i++) _matsFaroSuper[i].EmissionEnergyMultiplier = emFaro;
			for (int i = 0; i < _matsFrenoSuper.Count; i++) _matsFrenoSuper[i].EmissionEnergyMultiplier = emFreno;
			LucesEncendidas = encendidas;
			bool mostrarSpotS = encendidas && OcupadoPorJugador && lucesClima;
			if (_faroIzq != null && _faroIzq.Visible != mostrarSpotS) _faroIzq.Visible = mostrarSpotS;
			if (_faroDer != null && _faroDer.Visible != mostrarSpotS) _faroDer.Visible = mostrarSpotS;
		}
		else
		{
			if (encendidas != LucesEncendidas)
			{
				LucesEncendidas = encendidas;
				if (_matOptics != null) _matOptics.EmissionEnergyMultiplier = encendidas ? 1.8f : 0.0f;
			}
			bool mostrarSpot = encendidas && (OcupadoPorJugador || EsAutobus);
			if (_faroIzq != null && _faroIzq.Visible != mostrarSpot) _faroIzq.Visible = mostrarSpot;
			if (_faroDer != null && _faroDer.Visible != mostrarSpot) _faroDer.Visible = mostrarSpot;
		}

		var matFreno = frenandoVisual ? _sharedMatFrenoOn : _sharedMatFrenoOff;
		if (_luzFrenoIzq != null && _luzFrenoIzq.MaterialOverride != matFreno) _luzFrenoIzq.MaterialOverride = matFreno;
		if (_luzFrenoDer != null && _luzFrenoDer.MaterialOverride != matFreno) _luzFrenoDer.MaterialOverride = matFreno;
	}

	private void ActualizarCamara(float dt)
	{
		if (_camara == null) return;
		float velRatio = Mathf.Clamp(Mathf.Abs(_velAdelante) / Mathf.Max(8.0f, Spec.VelocidadMax), 0.0f, 1.0f);
		_sinInputCamTimer += dt;

		Vector3 joltPos = Vector3.Zero;
		Vector3 joltRot = Vector3.Zero;
		if (_sacudidaChoque > 0.005f)
		{
			float s = _sacudidaChoque * _sacudidaChoque;
			joltPos = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0)) * (s * 0.14f);
			joltRot = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0)) * (s * 0.065f);
		}

		if (VistaPrimeraPersona)
		{
			if (_sinInputCamTimer > 1.5f && Mathf.Abs(_velAdelante) > 2.5f)
			{
				_yawRelCam = Mathf.Lerp(_yawRelCam, 0.0f, Mathf.Clamp(dt * 2.8f, 0.0f, 1.0f));
			}
			Vector3 offCabina = ObtenerOffsetCamara1P();
			_camara.GlobalPosition = (GlobalTransform * offCabina) + joltPos;

			Basis mirada = Basis.FromEuler(new Vector3(_camPitch + joltRot.X, _yawRelCam + joltRot.Y, joltRot.Z));
			_camara.GlobalBasis = (GlobalTransform.Basis * mirada).Orthonormalized();

			float fov1P = Mathf.Clamp(Mathf.Lerp(78.0f, 89.0f, velRatio) + _zoomOffsetFov, 20.0f, 94.0f);
			_camara.Fov = Mathf.Lerp(_camara.Fov, fov1P, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
			return;
		}

		// En 3ª persona: la cámara sigue automáticamente detrás del vehículo al conducir y girar
		if (_sinInputCamTimer > 0.75f && (Mathf.Abs(_velAdelante) > 0.8f || _entradaConduccion.LengthSquared() > 0.04f))
		{
			_camYaw = Mathf.LerpAngle(_camYaw, GlobalRotation.Y, Mathf.Clamp(dt * 5.2f, 0.0f, 1.0f));
			_camPitch = Mathf.Lerp(_camPitch, -0.20f, Mathf.Clamp(dt * 3.0f, 0.0f, 1.0f));
		}

		float distOrb = EsAutobus ? 11.2f : Mathf.Clamp(Spec.Dim.Z * 1.48f, 5.2f, 7.0f);
		float altoPiv = EsAutobus ? 2.65f : Spec.Dim.Y * 1.15f;
		Basis orb = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
		Vector3 pivote = GlobalPosition + Vector3.Up * altoPiv;
		Vector3 deseado = pivote + orb.Z * distOrb + Vector3.Up * (EsAutobus ? 1.15f : 0.45f);

		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(pivote, deseado);
			q.CollisionMask = 1;
			q.Exclude = _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				Vector3 hp = hit["position"].AsVector3();
				Vector3 n = hit["normal"].AsVector3();
				deseado = hp + n * 0.35f;
			}
		}

		_camara.GlobalPosition = deseado + joltPos;
		_camara.LookAt(pivote + (-GlobalTransform.Basis.Z) * (EsAutobus ? 1.8f : 0.8f), Vector3.Up);
		float fov3P = Mathf.Clamp(Mathf.Lerp(74.0f, 84.0f, velRatio) + (NitroActivo ? 11.0f : 0.0f) + _zoomOffsetFov, 20.0f, 102.0f);
		_camara.Fov = Mathf.Lerp(_camara.Fov, fov3P, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
	}
}

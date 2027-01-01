using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

public partial class Mundo : Node3D
{
	[Export] public string RutaMapa = "res://mapa/sector_maracay.json";

	public string NombreSector { get; private set; } = "Maracay";
	public float AltitudBaseMsnm { get; private set; } = 440.0f;
	public float TamanoChunk { get; private set; } = 128.0f;
	public int TotalEdificios { get; private set; } = 0;
	public int TotalChunks { get; private set; } = 0;
	public int EdificiosDanados { get; private set; } = 0;
	public int EdificiosDerrumbados { get; private set; } = 0;
	public GestorDestruccion Gestor { get; private set; }
	public GestorCombate Combate { get; private set; }
	public AmbientacionMaracay Ambientacion { get; private set; }
	public ClimaMaracay Clima { get; private set; }
	public InterioresManager Interiores { get; private set; }
	public GestorVehiculosUrbanos Vehiculos { get; private set; }
	public SistemaTacticoMaracay Tactico { get; private set; }
	public ModoGeneralSatelite ModoGeneral { get; private set; }
	public ParqueSantosMichelena ParqueSantos { get; private set; }
	public EstadiosMaracay Estadios { get; private set; }
	public MinasGrillManager MinasGrill { get; private set; }
	public HitosCoromotoManager HitosCoromoto { get; private set; }
	public SenalizacionMaracay Senalizacion { get; private set; }
	public EstacionEspacialIss Iss { get; private set; }
	public CieloAstronomicoMaracay CieloAstronomico { get; private set; }
	public GestorMultitudProximidad MultitudProximidad { get; private set; }
	public MiniTanquePuma MiniTanqueActivo { get; set; }
	public EfectosCinematicosMision EfectosMision { get; private set; }
	public MisionPersecucionDirector DirectorMision { get; private set; }
	public MisionApocalipsisDirector DirectorApocalipsis { get; private set; }
	public MisionFrancoDirector DirectorFranco { get; private set; }
	public MisionParkourDirector DirectorParkour { get; private set; }
	public CarreraCaoticaDirector DirectorCarrera { get; private set; }
	public List<StaticBody3D> CuerposSuperficieSuelo { get; } = new();
	public MenuPausaStartUi MenuPausaStart { get; private set; }
	public ModoArManager ModoAr { get; private set; }
	public bool EsBootLigeroAr { get; private set; } = false;
	public Material MaterialEdificiosChunk => _matEdificios;
	public WorldEnvironment EntornoMundo => _worldEnv;
	public int ChunksVisiblesActivos { get; private set; } = 0;
	public int ChunksColisionActivos { get; private set; } = 0;
	private readonly Dictionary<int, EdificioRegistro> _registroPorId = new();
	private Jugador _jugador;
	public Jugador JugadorActual => _jugador;

	private DirectionalLight3D _sol;
	private bool _solVisibleAntesAr = true;
	private bool _solShadowAntesAr = false;
	private WorldEnvironment _worldEnv;
	private readonly List<Material> _materialesAsfalto = new();
	private Material _materialTerreno;
	private Material _materialCebra;

	private sealed class SuperficieColisionRecortable
	{
		public CollisionShape3D ColShape;
		public Vector3[] CarasOriginales;
		public float MinX, MaxX, MinZ, MaxZ;
		public bool EstaRecortada = false;
	}
	private readonly List<SuperficieColisionRecortable> _superficiesRecortables = new();
	private bool _aberturaGrietaActiva = false;
	private Vector2 _aberturaGrietaA = Vector2.Zero;
	private Vector2 _aberturaGrietaB = Vector2.Zero;
	private float _aberturaGrietaAncho = 0.0f;
	private bool _aberturaGrietaSinZigZag = false;
	private bool _aberturaCraterActiva = false;
	private Vector2 _aberturaCraterCentro = Vector2.Zero;
	private float _aberturaCraterRadio = 0.0f;
	private Node3D _contenedorChunks;
	private Node3D _contenedorDestructibles;
	private Node3D _casitaGiratoria;
	private float _casitaBaseY = 0.0f;
	private double _casitaTiempo = 0.0;
	private Material _matEdificios;

	// Registro espacial por chunk: 1 draw call por chunk (60 FPS en Intel HD 4600)
	// y búsqueda O(1) de cada edificio individual lista para Fase 3 (Destrucción)
	private sealed class ChunkEstado
	{
		public StaticBody3D Body;
		public MeshInstance3D Mesh;
		public CollisionShape3D Collision;
		public Vector3[] CarasColisionPendientes;
		public float MinX, MaxX, MinZ, MaxZ;
		public bool Construido = false;
		public bool ColisionConstruida = false;
		public bool VisibleActivo = false;
		public bool ColisionActiva = false;
	}

	private readonly Dictionary<Vector2I, List<EdificioRegistro>> _chunksEdificios = new();
	private readonly Dictionary<Vector2I, StaticBody3D> _nodosChunks = new();
	private readonly Dictionary<Vector2I, ChunkEstado> _estadosChunks = new();
	private float _acumCullingChunks = 0.0f;
	private readonly Dictionary<int, EdificioDestructible> _edificiosDestructibles = new();
	private readonly List<TramoCalleInfo> _callesNombradas = new();
	private readonly Dictionary<Vector2I, List<(string nombre, Vector2 a, Vector2 b)>> _callesGrid = new();
	private const float CallesCellSize = 48.0f;
	private bool _esMovil = false;
	private readonly List<Vector2[]> _todasLasViasRadar = new();
	private readonly List<WaypointInfo> _waypoints = new();
	private readonly List<LandmarkInfo> _landmarks = new();
	private readonly List<EdificioRegistro> _edificiosNombrados = new();
	private readonly List<TanqueT72> _tanques = new();
	private readonly List<MotoUrbana> _motos = new();
	private Vector3[] _terrenoVerts = Array.Empty<Vector3>();
	private readonly Dictionary<Vector2I, List<Vector3>> _terrenoGrid = new();
	private const float TerrenoCellSize = 16.0f;

	private struct TramoCalzada
	{
		public Vector2 A;
		public Vector2 B;
		public Vector2 Dir;
		public Vector2 Right;
		public float Largo;
		public float HalfWidthTotal;
		public float HalfWidthAsfalto;
		public bool EsMayor;
	}

	private struct QuadVereda
	{
		public Vector2 P0;
		public Vector2 P1;
		public Vector2 P2;
		public Vector2 P3;
		public float MinX;
		public float MaxX;
		public float MinZ;
		public float MaxZ;
	}

	private struct DiscoInterseccion
	{
		public Vector2 Centro;
		public float Radio;
	}

	private const float VialCellSize = 32.0f;
	private readonly List<TramoCalzada> _tramosCalzada = new();
	private readonly Dictionary<Vector2I, List<int>> _gridCalzada = new();
	private readonly List<QuadVereda> _quadsVereda = new();
	private readonly Dictionary<Vector2I, List<int>> _gridVereda = new();
	private readonly List<DiscoInterseccion> _discosInterseccion = new();

	private const double CentroLatMaracay = 10.259600;
	private const double CentroLonMaracay = -67.618725;
	private const double MetrosPorGradoLat = 110574.0;
	private static readonly double MetrosPorGradoLon = 111320.0 * Math.Cos(CentroLatMaracay * Math.PI / 180.0);

	public (double lat, double lon) LocalXZAGps(float x, float z)
	{
		double lat = CentroLatMaracay - (z / MetrosPorGradoLat);
		double lon = CentroLonMaracay + (x / MetrosPorGradoLon);
		return (lat, lon);
	}

	public Vector2 GpsALocalXZ(double lat, double lon)
	{
		float x = (float)((lon - CentroLonMaracay) * MetrosPorGradoLon);
		float z = (float)((CentroLatMaracay - lat) * MetrosPorGradoLat);
		return new Vector2(x, z);
	}

	/// <summary>
	/// Activa/desactiva la geometría y simulación pesada de la ciudad 3D para Modo AR / VR Mixta
	/// (45-60 FPS reales en Moto G15 manteniendo el suelo físico invisible para caminar y combatir).
	/// </summary>
	public void EstablecerModoArEntorno(bool activo)
	{
		bool verCiudad = !activo;
		void SetSistemaAr(Node n, bool habilitar)
		{
			if (n == null || !IsInstanceValid(n)) return;
			if (n is Node3D n3) n3.Visible = habilitar;
			n.ProcessMode = habilitar ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
		}

		if (_contenedorChunks != null) _contenedorChunks.Visible = verCiudad;
		if (_contenedorDestructibles != null) _contenedorDestructibles.Visible = verCiudad;
		if (_casitaGiratoria != null) _casitaGiratoria.Visible = verCiudad;

		if (Interiores != null)
		{
			if (activo) Interiores.DescargarTodosParaAr();
			SetSistemaAr(Interiores, verCiudad);
		}
		SetSistemaAr(Ambientacion, verCiudad);
		SetSistemaAr(ParqueSantos, verCiudad);
		SetSistemaAr(Estadios, verCiudad);
		SetSistemaAr(MinasGrill, verCiudad);
		SetSistemaAr(HitosCoromoto, verCiudad);
		SetSistemaAr(Vehiculos, verCiudad);
		SetSistemaAr(Senalizacion, verCiudad);
		SetSistemaAr(CieloAstronomico, verCiudad);
		SetSistemaAr(Iss, verCiudad);
		SetSistemaAr(Tactico, verCiudad);
		SetSistemaAr(MultitudProximidad, verCiudad);
		SetSistemaAr(MonopatinesNpc, verCiudad);
		SetSistemaAr(Clima, verCiudad);

		// Apagar el sol direccional de la ciudad y su shadow pass mientras _luzAr sin sombras ilumina la escena AR
		if (_sol != null && IsInstanceValid(_sol))
		{
			if (activo)
			{
				_solVisibleAntesAr = _sol.Visible;
				_solShadowAntesAr = _sol.ShadowEnabled;
				_sol.ShadowEnabled = false;
				_sol.Visible = false;
			}
			else
			{
				_sol.Visible = _solVisibleAntesAr;
				_sol.ShadowEnabled = _solShadowAntesAr;
			}
		}

		// Ocultar y pausar tanques/motos de mundo abierto en AR (se reactivan al instante si el jugador invoca T-72 o MOTO)
		foreach (var t in _tanques)
		{
			if (t == null || !IsInstanceValid(t)) continue;
			if (activo && !t.Ocupado) SetSistemaAr(t, false);
			else if (!activo) SetSistemaAr(t, true);
		}
		foreach (var m in _motos)
		{
			if (m == null || !IsInstanceValid(m)) continue;
			if (activo && !m.Ocupada) SetSistemaAr(m, false);
			else if (!activo) SetSistemaAr(m, true);
		}

		// Desactivar colisiones de edificios invisibles y superficies irregulares de la ciudad en AR:
		// ModoArManager provee un suelo físico plano infinito invisible uniforme para TODOS los modos AR!
		uint layerEdif = verCiudad ? 1u : 0u;
		foreach (var kv in _estadosChunks)
		{
			var est = kv.Value;
			if (est?.Body != null && GodotObject.IsInstanceValid(est.Body))
			{
				est.Body.CollisionLayer = layerEdif;
				est.Body.CollisionMask = layerEdif;
			}
		}
		for (int i = 0; i < CuerposSuperficieSuelo.Count; i++)
		{
			var cuerpoSuelo = CuerposSuperficieSuelo[i];
			if (cuerpoSuelo != null && GodotObject.IsInstanceValid(cuerpoSuelo))
			{
				cuerpoSuelo.CollisionLayer = layerEdif;
				cuerpoSuelo.CollisionMask = layerEdif;
			}
		}
		if (verCiudad)
		{
			ActualizarCullingChunks(forzar: true);
		}

		// Ocultar mallas visuales de terreno, calles y quebradas (manteniendo sus CollisionShape3D intactos) + corotos/botiquines sueltos
		foreach (Node child in GetChildren())
		{
			if (child is CorotoReactivo cor)
			{
				SetSistemaAr(cor, verCiudad);
				continue;
			}
			string nm = child.Name.ToString();
			if (nm.Contains("Terreno") || nm.Contains("Calles_") || nm.Contains("Quebradas") || nm.Contains("Vereda") || nm.Contains("Cebra") || nm.Contains("Borde") || nm.Contains("Intersecciones") || nm.Contains("Pasos_Peatonales"))
			{
				if (child is MeshInstance3D mi) mi.Visible = verCiudad;
				else
				{
					foreach (Node sub in child.GetChildren())
					{
						if (sub is MeshInstance3D smi) smi.Visible = verCiudad;
					}
				}
			}
		}
	}

	public sealed class WaypointInfo
	{
		public string Nombre { get; init; }
		public Vector3 Posicion { get; init; }
		public Vector3 MirarA { get; init; }
		public bool ModoDron { get; init; }
	}

	public sealed class LandmarkInfo
	{
		public string Nombre { get; init; }
		public Vector3 Posicion { get; init; }
		public string Tipo { get; init; }
	}

	public sealed class EdificioRegistro
	{
		public int Id { get; init; }
		public string Nombre { get; init; }
		public string Clase { get; init; }
		public Vector2 CentroXZ { get; init; }
		public float BaseY { get; init; }
		public float MaxGroundY { get; init; }
		public float TopY { get; init; }
		public float Alto { get; init; }
		public int Pisos { get; init; }
		public float Area { get; init; }
		public int ColorIdx { get; init; }
		public int RoofStyle { get; init; }
		public Vector2I Chunk { get; init; }
		public float MinX { get; init; }
		public float MinZ { get; init; }
		public float MaxX { get; init; }
		public float MaxZ { get; init; }
		public Vector2[] Footprint { get; init; }
		public int[] RoofTris { get; init; }
		public HashSet<int> BlindEdges { get; init; }
		public bool Destruido { get; set; }
		public bool InteriorActivo { get; set; }
		// Caché de AO geométrico por edificio para reconstrucciones de chunk instantáneas al hidratar/descargar interiores
		public bool AoCacheValido { get; set; }
		public float[] CacheAoMuros { get; set; }
		public bool[] CacheConAlero { get; set; }
		public float[] CacheAoTecho { get; set; }
	}

	public sealed class TramoCalleInfo
	{
		public string Nombre { get; init; }
		public Vector2[] Puntos { get; init; }
		public Vector3[] Puntos3D { get; init; }
	}

	// Paleta residencial maracayera (colores de vértice -> 0 draw calls extra)
	private static readonly Color[] PaletaParedes =
	{
		new Color(0.85f, 0.80f, 0.71f), // Friso crema cálido
		new Color(0.77f, 0.45f, 0.31f), // Bloque de arcilla / terracota
		new Color(0.88f, 0.87f, 0.84f), // Blanco concreto
		new Color(0.85f, 0.74f, 0.49f), // Ocre / amarillo Maracay
		new Color(0.72f, 0.76f, 0.79f), // Gris bloque cemento
		new Color(0.80f, 0.63f, 0.53f), // Arena / salmón suave
		new Color(0.70f, 0.79f, 0.73f), // Verde pastel residencial
		new Color(0.76f, 0.72f, 0.67f), // Piedra / concreto envejecido
	};

	private static readonly Color[] PaletaTechos =
	{
		new Color(0.45f, 0.44f, 0.42f), // 0: Platabanda concreto gris claro
		new Color(0.68f, 0.36f, 0.24f), // 1: Teja criolla / arcilla terracota viva
		new Color(0.64f, 0.67f, 0.71f), // 2: Zinc / acerolit metálico claro
		new Color(0.36f, 0.36f, 0.35f), // 3: Impermeabilizado oscuro
	};

	// DTOs JSON v5 (Google Open Buildings v3 + 2.5D 2023 0.5m + Overture/OSM + AWS Terrarium DEM z15)
	private sealed class SectorData
	{
		[JsonPropertyName("version")] public int Version { get; set; }
		[JsonPropertyName("sector_name")] public string SectorName { get; set; }
		[JsonPropertyName("base_altitude_msnm")] public float BaseAltitudeMsnm { get; set; }
		[JsonPropertyName("chunk_size")] public float ChunkSize { get; set; }
		[JsonPropertyName("spawn")] public float[] Spawn { get; set; }
		[JsonPropertyName("spawn_look_at")] public float[] SpawnLookAt { get; set; }
		[JsonPropertyName("user_house")] public UserHouseDto UserHouse { get; set; }
		[JsonPropertyName("waypoints")] public List<WaypointDto> Waypoints { get; set; }
		[JsonPropertyName("landmarks")] public List<LandmarkDto> Landmarks { get; set; }
		[JsonPropertyName("border_polygon")] public List<float[]> BorderPolygon { get; set; }
		[JsonPropertyName("terrain")] public TerrainData Terrain { get; set; }
		[JsonPropertyName("roads")] public RoadsData Roads { get; set; }
		[JsonPropertyName("water")] public SimpleMeshData Water { get; set; }
		[JsonPropertyName("streets")] public List<StreetDto> Streets { get; set; }
		[JsonPropertyName("all_roads")] public List<List<float[]>> AllRoads { get; set; }
		[JsonPropertyName("buildings")] public List<BuildingDto> Buildings { get; set; }
		[JsonPropertyName("ambient")] public AmbientData Ambient { get; set; }
	}

	private sealed class UserHouseDto
	{
		[JsonPropertyName("building_id")] public int BuildingId { get; set; }
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("pos")] public float[] Pos { get; set; }
		[JsonPropertyName("ground_y")] public float GroundY { get; set; }
		[JsonPropertyName("height")] public float Height { get; set; }
	}

	private sealed class LandmarkDto
	{
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("pos")] public float[] Pos { get; set; }
		[JsonPropertyName("kind")] public string Kind { get; set; }
	}

	public sealed class GasStationDto
	{
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("pos")] public float[] Pos { get; set; }
		[JsonPropertyName("yaw")] public float Yaw { get; set; }
		[JsonPropertyName("length")] public float Length { get; set; }
		[JsonPropertyName("width")] public float Width { get; set; }
		[JsonPropertyName("height")] public float Height { get; set; }
		[JsonPropertyName("sign_pos")] public float[] SignPos { get; set; }
		[JsonPropertyName("pumps")] public List<float[]> Pumps { get; set; }
	}

	private sealed class AmbientData
	{
		[JsonPropertyName("poles")] public List<float[]> Poles { get; set; }
		[JsonPropertyName("power_lines")] public List<int[]> PowerLines { get; set; }
		[JsonPropertyName("traffic_lights")] public List<float[]> TrafficLights { get; set; }
		[JsonPropertyName("gas_stations")] public List<GasStationDto> GasStations { get; set; }
		[JsonPropertyName("cars")] public List<float[]> Cars { get; set; }
		[JsonPropertyName("trees")] public List<float[]> Trees { get; set; }
		[JsonPropertyName("rooftanks")] public List<float[]> Rooftanks { get; set; }
		[JsonPropertyName("roofboxes")] public List<float[]> Roofboxes { get; set; }
	}

	private sealed class WaypointDto
	{
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("pos")] public float[] Pos { get; set; }
		[JsonPropertyName("look_at")] public float[] LookAt { get; set; }
		[JsonPropertyName("drone")] public bool Drone { get; set; }
	}

	private sealed class StreetDto
	{
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("pts")] public List<float[]> Pts { get; set; }
	}

	private sealed class TerrainData
	{
		[JsonPropertyName("vertices")] public List<float[]> Vertices { get; set; }
		[JsonPropertyName("colors")] public List<float[]> Colors { get; set; }
		[JsonPropertyName("indices")] public List<int> Indices { get; set; }
	}

	private sealed class RoadsData
	{
		[JsonPropertyName("major")] public SimpleMeshData Major { get; set; }
		[JsonPropertyName("minor")] public SimpleMeshData Minor { get; set; }
		[JsonPropertyName("paths")] public SimpleMeshData Paths { get; set; }
		[JsonPropertyName("intersections")] public SimpleMeshData Intersections { get; set; }
		[JsonPropertyName("crosswalks")] public SimpleMeshData Crosswalks { get; set; }
	}

	private sealed class SimpleMeshData
	{
		[JsonPropertyName("vertices")] public List<float[]> Vertices { get; set; }
		[JsonPropertyName("uvs")] public List<float[]> Uvs { get; set; }
		[JsonPropertyName("indices")] public List<int> Indices { get; set; }
	}

	private sealed class BuildingDto
	{
		[JsonPropertyName("id")] public int Id { get; set; }
		[JsonPropertyName("name")] public string Name { get; set; }
		[JsonPropertyName("b_class")] public string BClass { get; set; }
		[JsonPropertyName("cx")] public float Cx { get; set; }
		[JsonPropertyName("cz")] public float Cz { get; set; }
		[JsonPropertyName("base_y")] public float BaseY { get; set; }
		[JsonPropertyName("top_y")] public float TopY { get; set; }
		[JsonPropertyName("height")] public float Height { get; set; }
		[JsonPropertyName("floors")] public int Floors { get; set; }
		[JsonPropertyName("area")] public float Area { get; set; }
		[JsonPropertyName("color_idx")] public int ColorIdx { get; set; }
		[JsonPropertyName("roof_style")] public int? RoofStyle { get; set; }
		[JsonPropertyName("chunk")] public int[] Chunk { get; set; }
		[JsonPropertyName("aabb")] public float[] Aabb { get; set; }
		[JsonPropertyName("fp")] public List<float[]> Fp { get; set; }
		[JsonPropertyName("roof_tris")] public List<int> RoofTris { get; set; }
		[JsonPropertyName("blind_edges")] public List<int> BlindEdges { get; set; }
	}

	private static System.Threading.Tasks.Task<SectorData> _precargaMapa;
	private static string _precargaRuta;

	public static void DescartarPrecargaMapa()
	{
		_precargaMapa = null;
		_precargaRuta = null;
	}

	/// <summary>
	/// Lanza la lectura + deserialización del JSON del mapa (4 MB) en un hilo de fondo mientras corre la
	/// pantalla de transición, para que Mundo._Ready no bloquee el hilo principal parseando el mapa.
	/// </summary>
	public static void IniciarPrecargaMapa(string ruta = "res://mapa/sector_maracay.json")
	{
		if (_precargaMapa != null && _precargaRuta == ruta) return;
		if (!FileAccess.FileExists(ruta)) return;
		string texto;
		using (var f = FileAccess.Open(ruta, FileAccess.ModeFlags.Read))
		{
			if (f == null) return;
			texto = f.GetAsText();
		}
		_precargaRuta = ruta;
		_precargaMapa = System.Threading.Tasks.Task.Run(() =>
		{
			try { return JsonSerializer.Deserialize<SectorData>(texto); }
			catch { return null; }
		});
	}

	public override void _Ready()
	{
		TelemetriaLive.NuevaSesion();
		// Optimización móvil: 30 Hz Jolt + máx 2 pasos/frame elimina picos de 60-87 ms (death spiral) en Android
		bool esMovilBoot = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_esMovil = esMovilBoot;
		if (esMovilBoot)
		{
			Engine.PhysicsTicksPerSecond = 20;
			Engine.MaxPhysicsStepsPerFrame = 2;
		}
		else if (GestorGraficosMaracay.EsGpuIntegradaActual)
		{
			// Evita espirales de física (17-22ms) en PC con GPU integrada (Intel HD 4600)
			Engine.PhysicsTicksPerSecond = 45;
			Engine.MaxPhysicsStepsPerFrame = 2;
		}
		LimpiarGeometriaPrevia();
		_sol = GetNodeOrNull<DirectionalLight3D>("DirectionalLight3D");
		_worldEnv = GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
		_materialesAsfalto.Clear();

		// FAST-BOOT LIGERO UNIVERSAL PARA TODOS LOS MODOS AR (Visor AR Libre, COLISIÓN AR y Operación Perímetro Real):
		// Evita cargar 2,388 edificios, 129 autos, tanques, estadios, árboles e interiores (~850 MB RAM y 16s!)
		// que se ocultaban inmediatamente en AR, eliminando cierres LOW_MEMORY y tirones iniciales en Moto G15!
		if (SistemaMisiones.EsEntradaDirectaAr && DisplayServer.GetName() != "headless")
		{
			ulong tFast = Time.GetTicksMsec();
			EsBootLigeroAr = true;
			DescartarPrecargaMapa();

			bool esPerimetro = (SistemaMisiones.EnModoMision && SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdSideQuestArPerimetro)
				|| (SistemaMisiones.EnModoArMixta && SistemaMisiones.ArSubModo == 2);
			bool esColision = SistemaMisiones.EnModoArMixta && SistemaMisiones.ArSubModo == 1;
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.VisorArMixta;
			NombreSector = esColision ? "COLISIÓN AR" : (esPerimetro ? "PERÍMETRO REAL AR" : "VISOR AR MIXTA");
			AltitudBaseMsnm = 440.0f;

			// Suelo físico plano base de arranque (reemplazado y seguido infinitamente por ModoArManager.SueloFisicoArGlobal)
			var sueloArFast = new StaticBody3D
			{
				Name = "SueloArBaseFastBoot",
				Position = new Vector3(0.0f, -1.0f, 0.0f),
				CollisionLayer = 1,
				CollisionMask = 0,
			};
			sueloArFast.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000.0f, 2.0f, 4000.0f) } });
			AddChild(sueloArFast);

			var jugFast = GetNodeOrNull<Jugador>("Jugador");
			_jugador = jugFast;
			if (jugFast != null)
			{
				jugFast.GlobalPosition = new Vector3(0.0f, 0.04f, 0.0f);
				jugFast.Velocity = Vector3.Zero;
			}

			Gestor = new GestorDestruccion();
			AddChild(Gestor);
			Gestor.Inicializar(this, jugFast);

			Combate = new GestorCombate();
			AddChild(Combate);
			Combate.Inicializar(this, jugFast, Gestor);
			Gestor.AsignarCombate(Combate);

			if (jugFast != null)
			{
				jugFast.ConfigurarMundo(this, _waypoints, _sol, Gestor, Combate, null);
				MenuPausaStart = new MenuPausaStartUi();
				MenuPausaStart.Inicializar(this, jugFast);
				AddChild(MenuPausaStart);

				ModoAr = new ModoArManager();
				AddChild(ModoAr);
				ModoAr.Inicializar(this, jugFast);
				if (esColision)
					ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoArConColision);
				else if (esPerimetro)
					ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoArConSideQuest);
				else
					ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoAr, false);
			}

			GC.Collect();
			TelemetriaLive.Info("BOOT", $"[AR_FASTBOOT:{NombreSector}] Listo en {Time.GetTicksMsec() - tFast} ms (ciudad omitida -> RAM mínima, cero LOW_MEMORY)");
			return;
		}

		if (!FileAccess.FileExists(RutaMapa))
		{
			TelemetriaLive.Error("BOOT", $"No se encontró el archivo de mapa: {RutaMapa}.");
			return;
		}

		ulong t0 = Time.GetTicksMsec();
		ulong tFase = t0;
		var fasesBoot = new System.Text.StringBuilder();
		void MarcarFase(string n)
		{
			ulong ahora = Time.GetTicksMsec();
			fasesBoot.Append(n).Append('=').Append(ahora - tFase).Append("ms ");
			tFase = ahora;
		}

		SectorData datos = null;
		bool desdePrecarga = false;
		var pre = _precargaMapa;
		_precargaMapa = null;
		if (pre != null && _precargaRuta == RutaMapa)
		{
			try { datos = pre.Result; desdePrecarga = datos != null; }
			catch { datos = null; }
		}
		if (datos == null)
		{
			using var archivo = FileAccess.Open(RutaMapa, FileAccess.ModeFlags.Read);
			datos = JsonSerializer.Deserialize<SectorData>(archivo.GetAsText());
		}
		if (datos == null)
		{
			GD.PushError("Error al leer el JSON del sector.");
			return;
		}
		MarcarFase(desdePrecarga ? "json(precarga)" : "json");

		NombreSector = string.IsNullOrWhiteSpace(datos.SectorName) ? "Maracay" : datos.SectorName;
		AltitudBaseMsnm = datos.BaseAltitudeMsnm > 0 ? datos.BaseAltitudeMsnm : 440.0f;
		TamanoChunk = datos.ChunkSize > 10.0f ? datos.ChunkSize : 128.0f;

		// 1. Terreno 3D real
		if (datos.Terrain != null)
		{
			ConstruirTerreno(datos.Terrain);
		}
		MarcarFase("terreno");

		// 2. Calles reales con shader de asfalto, aceras, brocales, intersecciones sin Z-fighting y pasos de cebra
		if (datos.Roads != null)
		{
			Material matMayor = CrearMaterialAsfalto(2, new Color(0.14f, 0.15f, 0.17f));
			Material matMenor = CrearMaterialAsfalto(1, new Color(0.20f, 0.21f, 0.23f));
			Material matVereda = CrearMaterialAsfalto(0, new Color(0.56f, 0.55f, 0.52f));
			Material matIntersec = CrearMaterialAsfalto(3, new Color(0.15f, 0.16f, 0.18f));
			Material matCebra = CrearMaterialCebraConCorte();
			_materialCebra = matCebra;
			_materialesAsfalto.Add(matMayor);
			_materialesAsfalto.Add(matMenor);
			_materialesAsfalto.Add(matVereda);
			_materialesAsfalto.Add(matIntersec);

			ConstruirCapaEstatica("Calles_Principales", datos.Roads.Major, matMayor, true);
			ConstruirCapaEstatica("Calles_Secundarias", datos.Roads.Minor, matMenor, true);
			ConstruirCapaEstatica("Veredas", datos.Roads.Paths, matVereda, true);
			if (datos.Roads.Intersections != null && datos.Roads.Intersections.Indices != null && datos.Roads.Intersections.Indices.Count >= 3)
			{
				ConstruirCapaEstatica("Intersecciones_Limpias", datos.Roads.Intersections, matIntersec, false);
			}
			if (datos.Roads.Crosswalks != null && datos.Roads.Crosswalks.Indices != null && datos.Roads.Crosswalks.Indices.Count >= 3)
			{
				ConstruirCapaEstatica("Pasos_Peatonales", datos.Roads.Crosswalks, matCebra, false);
			}
			IndexarGeometriaVialParaVehiculos(datos.Roads);
		}
		MarcarFase("calles");

		// 3. Agua / Quebradas
		if (datos.Water != null && datos.Water.Indices != null && datos.Water.Indices.Count >= 3)
		{
			var matAgua = CrearMaterial(new Color(0.12f, 0.42f, 0.62f), 0.35f);
			matAgua.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
			ConstruirCapaEstatica("Quebradas", datos.Water, matAgua, false);
		}

		// 4. Perímetro visual de Zona Cero (línea roja sutil sobre el borde del sector)
		if (datos.BorderPolygon != null && datos.BorderPolygon.Count >= 3)
		{
			ConstruirBordeZonaCero(datos.BorderPolygon);
		}

		// 5. Calles nombradas (con altura Y exacta del asfalto) y red vial completa 100% para el Mini-Radar
		_callesNombradas.Clear();
		if (datos.Streets != null)
		{
			foreach (var st in datos.Streets)
			{
				if (string.IsNullOrWhiteSpace(st.Name) || st.Pts == null || st.Pts.Count < 2) continue;
				var pts2 = new Vector2[st.Pts.Count];
				var pts3 = new Vector3[st.Pts.Count];
				for (int i = 0; i < st.Pts.Count; i++)
				{
					var p = st.Pts[i];
					if (p.Length >= 3)
					{
						pts2[i] = new Vector2(p[0], p[2]);
						pts3[i] = new Vector3(p[0], p[1], p[2]);
					}
					else
					{
						pts2[i] = new Vector2(p[0], p[1]);
						pts3[i] = new Vector3(p[0], ObtenerAlturaSuelo(p[0], p[1]) + 0.20f, p[1]);
					}
				}
				_callesNombradas.Add(new TramoCalleInfo { Nombre = st.Name, Puntos = pts2, Puntos3D = pts3 });
			}
		}
		IndexarCallesNombradas();

		_todasLasViasRadar.Clear();
		if (datos.AllRoads != null)
		{
			foreach (var road in datos.AllRoads)
			{
				if (road == null || road.Count < 2) continue;
				var arr = new Vector2[road.Count];
				for (int i = 0; i < road.Count; i++)
				{
					arr[i] = new Vector2(road[i][0], road[i][1]);
				}
				_todasLasViasRadar.Add(arr);
			}
		}

		// 6. Edificios reales agrupados en chunks de 128m (1 draw call por chunk)
		ConstruirEdificiosPorChunks(datos.Buildings);
		MarcarFase("edificios");

		// 6B. Ambientación maracayera con MultiMesh (árboles, postes, tendido eléctrico, semáforos #15/#29, E/S gasolina, carros, tanques y casetas)
		if (datos.Ambient != null)
		{
			var arbolesCiudadJardin = EnriquecerArbolesCiudadJardin(datos);
			Ambientacion = new AmbientacionMaracay();
			AddChild(Ambientacion);
			Ambientacion.Construir(
				arbolesCiudadJardin,
				datos.Ambient.Poles,
				datos.Ambient.Cars,
				datos.Ambient.Rooftanks,
				datos.Ambient.Roofboxes,
				datos.Ambient.PowerLines,
				datos.Ambient.TrafficLights,
				datos.Ambient.GasStations);
		}
		MarcarFase("ambientacion");

		// 6C. Casita pequeña 3D girando encima de Tu Casa Real (#519 — portón negro + Carpintería al lado de la Panadería en Calle Aragua)
		var regCasaReal = ObtenerEdificioPorId(519);
		if (regCasaReal != null)
		{
			ConstruirCasitaGiratoria(new Vector3(regCasaReal.CentroXZ.X, regCasaReal.TopY + 2.4f, -382.5f));
		}
		else if (datos.UserHouse?.Pos != null && datos.UserHouse.Pos.Length >= 3)
		{
			ConstruirCasitaGiratoria(ToVec3(datos.UserHouse.Pos));
		}

		_contenedorDestructibles = new Node3D { Name = "Edificios_Destructibles" };
		AddChild(_contenedorDestructibles);

		// 7. Waypoints (teclas F1..F4) y Lugares clave (Landmarks)
		_waypoints.Clear();
		if (datos.Waypoints != null)
		{
			foreach (var wp in datos.Waypoints)
			{
				if (wp.Pos == null || wp.Pos.Length < 3) continue;
				Vector3 pos = ToVec3(wp.Pos);
				Vector3 look = (wp.LookAt != null && wp.LookAt.Length >= 3) ? ToVec3(wp.LookAt) : pos + Vector3.Forward * 20.0f;
				_waypoints.Add(new WaypointInfo
				{
					Nombre = wp.Name ?? "Punto",
					Posicion = pos,
					MirarA = look,
					ModoDron = wp.Drone
				});
			}
		}

		if (_waypoints.Count == 0 && datos.Spawn != null && datos.Spawn.Length >= 3)
		{
			Vector3 sp = ToVec3(datos.Spawn);
			Vector3 lk = (datos.SpawnLookAt != null && datos.SpawnLookAt.Length >= 3) ? ToVec3(datos.SpawnLookAt) : sp + Vector3.Forward * 20.0f;
			_waypoints.Add(new WaypointInfo { Nombre = "Inicio", Posicion = sp, MirarA = lk, ModoDron = false });
		}

		_landmarks.Clear();
		if (datos.Landmarks != null)
		{
			foreach (var lm in datos.Landmarks)
			{
				if (lm.Pos == null || lm.Pos.Length < 3) continue;
				if (!string.IsNullOrEmpty(lm.Name) && lm.Name.Contains("antena parab", StringComparison.OrdinalIgnoreCase)) continue;
				Vector3 lmPos = ToVec3(lm.Pos);
				string lmNom = lm.Name ?? "Lugar";
				// Alinear los 2 hitos reales de Calle Aragua a sus edificios exactos (#519 Tu Casa Real y #517 Panadería La Nueva Mansión del Trigo IV)
				if (lmNom.Contains("Casa #70", StringComparison.OrdinalIgnoreCase))
				{
					var r519 = ObtenerEdificioPorId(519);
					if (r519 != null) lmPos = new Vector3(r519.CentroXZ.X, ObtenerAlturaSuelo(r519.CentroXZ.X, -376.6f) + 1.2f, -376.6f);
				}
				else if (lmNom.Contains("Panadería (al lado)", StringComparison.OrdinalIgnoreCase))
				{
					var r517 = ObtenerEdificioPorId(517);
					if (r517 != null) lmPos = new Vector3(r517.CentroXZ.X, ObtenerAlturaSuelo(r517.CentroXZ.X, -377.4f) + 1.2f, -377.4f);
				}
				_landmarks.Add(new LandmarkInfo
				{
					Nombre = lmNom,
					Posicion = lmPos,
					Tipo = lm.Kind ?? "poi"
				});
			}
		}

		// 7B. Señalización 3D prioritaria: nombres grandes en asfalto + letreros azules + balizas de lugares
		Ambientacion?.ConstruirSuperficiesResbalosas(this);
		Ambientacion?.VincularTanquesAEdificios(this);
		var senales = new SenalizacionMaracay();
		AddChild(senales);
		senales.Construir(_callesNombradas, _landmarks);
		Senalizacion = senales;
		MarcarFase("senales");

		var jugador = GetNodeOrNull<Jugador>("Jugador");
		_jugador = jugador;
		bool esHeadlessServer = DisplayServer.GetName() == "headless";

		if (esHeadlessServer)
		{
			if (jugador != null)
			{
				jugador.QueueFree();
				jugador = null;
			}
			RedMultijugador.Instancia?.VincularMundo(this, null, null);
			TelemetriaLive.Info("SERVER", $"Servidor dedicado listo en '{NombreSector}' ({TotalEdificios} edificios registrados).");
			return;
		}

		// 8. Motor central de destrucción + Director de Combate (Puerta C)
		Gestor = new GestorDestruccion();
		AddChild(Gestor);
		Gestor.Inicializar(this, jugador);

		Combate = new GestorCombate();
		AddChild(Combate);
		Combate.Inicializar(this, jugador, Gestor);
		Gestor.AsignarCombate(Combate);
		MarcarFase("gestor+combate");

		// 8A. Burbuja Activa de interiores reales (puertas, ventanas, escaleras, ascensores, corotos reactivos)
		Interiores = new InterioresManager();
		AddChild(Interiores);
		Interiores.Inicializar(this, jugador, Gestor);
		MarcarFase("interiores");

		// 8B. Clima y ciclo solar 24h en tiempo real sincronizado con Maracay (VPS Open-Meteo gratuito)
		Clima = new ClimaMaracay();
		AddChild(Clima);
		foreach (var mAsf in _materialesAsfalto) Clima.RegistrarMaterialAsfalto(mAsf);
		if (_materialTerreno != null) Clima.RegistrarMaterialSuelo(_materialTerreno);
		if (_materialCebra != null) Clima.RegistrarMaterialSuelo(_materialCebra);
		Clima.RegistrarMaterialFachada(_matEdificios);
		var matsDest = Gestor.ObtenerMaterialesFachada();
		if (matsDest != null)
		{
			foreach (var mFac in matsDest) Clima.RegistrarMaterialFachada(mFac);
		}
		Clima.Inicializar(this, _sol, _worldEnv);
		MarcarFase("clima");

		// 8B2. Flota de vehículos reales (8 modelos GLB en calle/tráfico/cocheras + Autobús Único SECTOR ZERO LA COROMOTO)
		bool esMovilVeh = OS.GetName() == "Android" || OS.GetName() == "iOS";
		Vehiculos = new GestorVehiculosUrbanos();
		AddChild(Vehiculos);
		Vehiculos.Inicializar(
			this, Clima, Gestor, Combate, jugador,
			Ambientacion?.ObtenerPuntosCarrosIniciales(),
			ObtenerParesSegmentosCalles(),
			esMovilVeh
		);

		SpawnTanquesIniciales();
		SpawnMotosIniciales();
		MarcarFase("vehiculos");

		// 8B3. Fase 1 (Expansión Este): Parque Santos Michelena + Sector El Tiuna + Antena Parabólica Histórica
		ParqueSantos = new ParqueSantosMichelena();
		AddChild(ParqueSantos);
		ParqueSantos.Inicializar(this, jugador, _esMovil);

		// 8B3b. Fase 2 (Expansión Este hasta Av. Ayacucho): Estadios José Pérez Colmenares y Olímpico Hermanos Ghersi Páez
		Estadios = new EstadiosMaracay();
		AddChild(Estadios);
		Estadios.Inicializar(this, jugador, _esMovil);

		// 8B4. Restaurante Minas Grill (horarios 08:00 personal, 10:00-23:59 público, 00:00-07:59 2 vigilantes)
		MinasGrill = new MinasGrillManager();
		AddChild(MinasGrill);
		MinasGrill.Inicializar(this, jugador, _esMovil);

		// 8B5. Hitos fotorrealistas de La Coromoto (Iglesia, Panadería La Nueva Mansión del Trigo IV, Tu Casa #519 + Carpintería, Fetraragua, Casa SE VENDE y cuadra Calle Aragua)
		HitosCoromoto = new HitosCoromotoManager();
		AddChild(HitosCoromoto);
		HitosCoromoto.Inicializar(this, jugador, Clima, _esMovil);
		MarcarFase("parque+minas");

		// 8C. Sistema Táctico (Pulso de Sonar con Rayos X + POIs reales de barrio) y Modo General Satélite
		Tactico = new SistemaTacticoMaracay();
		AddChild(Tactico);
		Tactico.Inicializar(this, jugador, Combate, Gestor);

		ModoGeneral = new ModoGeneralSatelite();
		AddChild(ModoGeneral);
		ModoGeneral.Inicializar(this, jugador, Combate, Gestor, Tactico);

		// 8D. Grupos urbanos/nocturnos de NPCs en monopatín eléctrico (carreras, paseos y sustos reales)
		MonopatinesNpc = new GestorMonopatinesNpc();
		AddChild(MonopatinesNpc);
		MonopatinesNpc.Inicializar(this, jugador, Gestor, Combate);

		// 8E. Estación Espacial Internacional (ISS) + Bóveda Celeste Real de Maracay (PyEphem + Hipparcos/Messier vía VPS)
		Iss = new EstacionEspacialIss();
		AddChild(Iss);
		Iss.Inicializar(this, jugador);

		CieloAstronomico = new CieloAstronomicoMaracay();
		AddChild(CieloAstronomico);
		CieloAstronomico.Inicializar(this, jugador);

		// 8F. Botiquines de 1ros Auxilios escondidos en callejones, patios y azoteas (sin marcadores, para descubrir explorando)
		SpawnBotiquinesOcultosSector();

		// 8G. Streaming de peatones urbanos por proximidad (mantiene la ciudad viva cuidando FPS)
		MultitudProximidad = new GestorMultitudProximidad();
		AddChild(MultitudProximidad);
		MultitudProximidad.Inicializar(this, jugador, _esMovil);
		MarcarFase("tactico+npc+cielo");

		if (jugador != null)
		{
			jugador.ConfigurarMundo(this, _waypoints, _sol, Gestor, Combate, senales);
		}
		ActualizarCullingChunks(forzar: true);
		RedMultijugador.Instancia?.VincularMundo(this, jugador, Gestor);

		// 8H. Botón START permanente + Menú de Pausa (siempre activo en Misiones y en Mundo Abierto)
		if (jugador != null && DisplayServer.GetName() != "headless")
		{
			MenuPausaStart = new MenuPausaStartUi();
			MenuPausaStart.Inicializar(this, jugador);
			AddChild(MenuPausaStart);

			// 8H-AR. Gestor de Visor AR / Realidad Mixta + VR Box Passthrough + Captura Offline al VPS
			ModoAr = new ModoArManager();
			AddChild(ModoAr);
			ModoAr.Inicializar(this, jugador);
		}

		// 8I. Modo Misiones o Modo Visor AR Mixta
		if ((SistemaMisiones.EnModoMision || (RedMultijugador.Instancia != null && RedMultijugador.Instancia.SalaEnModoFranco)) && jugador != null)
		{
			if (SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdSideQuestArPerimetro && ModoAr != null)
			{
				SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.VisorArMixta;
				ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoArConSideQuest);
			}
			else if (SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdMision03Apocalipsis)
			{
				DirectorApocalipsis = new MisionApocalipsisDirector();
				AddChild(DirectorApocalipsis);
				DirectorApocalipsis.Inicializar(this, jugador);
			}
			else if (SistemaMisiones.EnCompetenciaParkour)
			{
				DirectorParkour = new MisionParkourDirector();
				AddChild(DirectorParkour);
				DirectorParkour.Inicializar(this, jugador);
			}
			else if (SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdMision04Franco || (RedMultijugador.Instancia != null && RedMultijugador.Instancia.SalaEnModoFranco))
			{
				DirectorFranco = new MisionFrancoDirector();
				AddChild(DirectorFranco);
				DirectorFranco.Inicializar(this, jugador);
			}
			else
			{
				EfectosMision = new EfectosCinematicosMision();
				AddChild(EfectosMision);

				DirectorMision = new MisionPersecucionDirector();
				AddChild(DirectorMision);
				DirectorMision.Inicializar(this, jugador, EfectosMision);
			}
		}
		else if (SistemaMisiones.EnModoCarreras && jugador != null)
		{
			DirectorCarrera = new CarreraCaoticaDirector();
			AddChild(DirectorCarrera);
			DirectorCarrera.Inicializar(this, jugador);
		}
		else if (SistemaMisiones.EnCompetenciaCorteAereo && jugador != null)
		{
			Vector3 arenaPos = Tactico != null && Tactico.PosicionArenaConcurso.LengthSquared() > 1.0f
				? Tactico.PosicionArenaConcurso
				: jugador.GlobalPosition;
			float yArena = ObtenerAlturaSuelo(arenaPos.X, arenaPos.Z);
			jugador.GlobalPosition = new Vector3(arenaPos.X, yArena + 0.08f, arenaPos.Z + 2.4f);
			jugador.ActivarModoSamuraiParaCompetencia();
			Tactico?.IniciarConcursoCorteAereo(arenaPos);
		}
		else if (SistemaMisiones.EnModoArMixta && ModoAr != null)
		{
			if (SistemaMisiones.ArSubModo == 1)
			{
				ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoArConColision);
			}
			else if (SistemaMisiones.ArSubModo == 2)
			{
				ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoArConSideQuest);
			}
			else
			{
				ModoAr.CallDeferred(ModoArManager.MethodName.ActivarModoAr, false);
			}
		}

		ulong elapsed = Time.GetTicksMsec() - t0;
		MarcarFase("jugador");
		TelemetriaLive.Info("BOOT_FASES", fasesBoot.ToString().Trim());
		TelemetriaLive.Info("BOOT",
			$"'{NombreSector}' cargado en {elapsed} ms | {TotalEdificios} edificios ({TotalChunks} chunks) | " +
			$"{_todasLasViasRadar.Count} vías radar | {senales.TotalRotulosAsfalto} rótulos asfalto | " +
			$"{senales.TotalPostesLetrero} letreros esquina | {senales.TotalHitos} hitos | " +
			$"{Ambientacion?.TotalPostes ?? 0} postes ({Ambientacion?.TotalCablesElectricos ?? 0} cables) | " +
			$"{Ambientacion?.TotalSemaforos ?? 0} semáforos | {Ambientacion?.TotalSurtidores ?? 0} surtidores | " +
			$"{_tanques.Count} tanques T-72 | {_motos.Count} motos.");

		// Director automatizado SOLO si se pasa --showcase-dir=<ruta> por línea de comandos (0 impacto en juego normal)
		foreach (string arg in OS.GetCmdlineUserArgs())
		{
			if (arg.StartsWith("--showcase-dir=", StringComparison.OrdinalIgnoreCase))
			{
				string dir = arg.Substring("--showcase-dir=".Length).Trim('"');
				if (!string.IsNullOrEmpty(dir))
				{
					var sc = new ShowcaseDirector();
					AddChild(sc);
					sc.Iniciar(this, jugador, dir);
				}
				break;
			}
		}
	}

	public IReadOnlyList<TramoCalleInfo> ObtenerTramosCalles() => _callesNombradas;
	public IReadOnlyList<Vector2[]> ObtenerTodasLasViasRadar() => _todasLasViasRadar;
	public IReadOnlyList<WaypointInfo> ObtenerWaypoints() => _waypoints;
	public IReadOnlyList<LandmarkInfo> ObtenerLandmarks() => _landmarks;
	public IReadOnlyList<TanqueT72> ObtenerTanques() => _tanques;
	public IReadOnlyList<MotoUrbana> ObtenerMotos() => _motos;
	public GestorMonopatinesNpc MonopatinesNpc { get; private set; }

	public MotoUrbana ObtenerMotoCercana(Vector3 pos, float maxDist)
	{
		MotoUrbana mejor = null;
		float mejorSq = maxDist * maxDist;
		foreach (var m in _motos)
		{
			if (m == null || !IsInstanceValid(m) || m.Destruida) continue;
			float dSq = m.GlobalPosition.DistanceSquaredTo(pos);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = m;
			}
		}
		return mejor;
	}

	public MotoUrbana BuscarMotoPorNetId(int motoNetId)
	{
		if (motoNetId <= 0) return null;
		foreach (var m in _motos)
		{
			if (m != null && IsInstanceValid(m) && m.MotoNetId == motoNetId) return m;
		}
		return null;
	}

	public MotoUrbana CrearMotoDinamicaEn(Vector3 pos, float yawRad, int motoNetId, long duenoPeerId, float salud, bool enFuego)
	{
		var moto = new MotoUrbana
		{
			MotoNetId = motoNetId,
			DuenoPeerId = duenoPeerId
		};
		AddChild(moto);
		moto.Inicializar(this, Gestor, Combate, pos, yawRad);
		moto.EstablecerSaludDirecta(salud, enFuego);
		_motos.Add(moto);
		return moto;
	}

	public void EliminarMotoDeMundo(MotoUrbana m)
	{
		if (m == null) return;
		_motos.Remove(m);
		if (IsInstanceValid(m)) m.QueueFree();
	}

	/// <summary>
	/// Coloca botiquines reales (CorotoReactivo.Botiquin) escondidos aleatoriamente en callejones traseros,
	/// rincones entre casas/edificios y azoteas planas de La Coromoto sin ningún marcador en el HUD.
	/// </summary>
	private void SpawnBotiquinesOcultosSector()
	{
		if (_registroPorId.Count == 0 || Gestor == null) return;
		var rng = new Random((int)(Time.GetTicksMsec() & 0x7FFFFFFF) ^ 0x5A17);
		var candidatos = new List<EdificioRegistro>(_registroPorId.Values);
		// Barajar lista para que cada partida esconda los botiquines en lugares distintos
		for (int i = candidatos.Count - 1; i > 0; i--)
		{
			int j = rng.Next(i + 1);
			(candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]);
		}

		int colocadosCallejon = 0;
		int colocadosAzotea = 0;
		const int maxCallejon = 16;
		const int maxAzotea = 10;
		var posicionesUsadas = new List<Vector2>();

		foreach (var ed in candidatos)
		{
			if (colocadosCallejon >= maxCallejon && colocadosAzotea >= maxAzotea) break;
			if (ed.Footprint == null || ed.Footprint.Length < 3 || ed.Area < 24.0f) continue;

			bool cercaOtro = false;
			foreach (var pU in posicionesUsadas)
			{
				if (pU.DistanceSquaredTo(ed.CentroXZ) < 34.0f * 34.0f) { cercaOtro = true; break; }
			}
			if (cercaOtro) continue;

			// Opción A: escondido en una esquina tranquila de azotea plana (edificios/casas con platabanda)
			if (colocadosAzotea < maxAzotea && ed.RoofStyle == 0 && ed.Area >= 48.0f && rng.NextDouble() < 0.40)
			{
				Vector2 pTecho = ed.CentroXZ + new Vector2((float)(rng.NextDouble() * 2.0 - 1.0) * 1.4f, (float)(rng.NextDouble() * 2.0 - 1.0) * 1.4f);
				if (EdificioInterior.PuntoEnPoligono(pTecho, ed.Footprint))
				{
					Vector3 posT = new Vector3(pTecho.X, ed.TopY + 0.12f, pTecho.Y);
					var bot = new CorotoReactivo();
					AddChild(bot);
					bot.Inicializar(ed.Id, 0, TipoCoroto.Botiquin, "BOTIQUÍN 1ROS AUXILIOS", "", posT, (float)(rng.NextDouble() * Math.PI * 2.0), new Vector3(0.28f, 0.15f, 0.22f), 1.1f, 12.0f, Gestor, 4);
					posicionesUsadas.Add(pTecho);
					colocadosAzotea++;
					continue;
				}
			}

			// Opción B: escondido en callejón / pared lateral o trasera de una casa o edificio (lejos de la vía vehicular)
			if (colocadosCallejon < maxCallejon)
			{
				float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
				Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				float rad = Mathf.Max(ed.MaxX - ed.MinX, ed.MaxZ - ed.MinZ) * 0.5f + 1.15f;
				Vector2 pCal = ed.CentroXZ + dir * rad;
				if (EdificioInterior.PuntoEnPoligono(pCal, ed.Footprint)) continue;
				if (!EstaLibreDeOtrosEdificios(pCal.X, pCal.Y, -1, 0.35f)) continue;
				if (PuntoEnInterseccion(pCal, 1.0f)) continue;
				if (ObtenerCalzadaCercana(pCal, 2.5f, out _, out _, out _, out float dLatCal, out float hwAsfCal, out _, out _) && Mathf.Abs(dLatCal) <= hwAsfCal + 0.35f) continue;

				float ySuelo = ObtenerAlturaSuelo(pCal.X, pCal.Y);
				Vector3 posC = new Vector3(pCal.X, ySuelo + 0.12f, pCal.Y);
				var bot = new CorotoReactivo();
				AddChild(bot);
				bot.Inicializar(0, 0, TipoCoroto.Botiquin, "BOTIQUÍN 1ROS AUXILIOS", "", posC, (float)(rng.NextDouble() * Math.PI * 2.0), new Vector3(0.28f, 0.15f, 0.22f), 1.1f, 12.0f, Gestor, 4);
				posicionesUsadas.Add(pCal);
				colocadosCallejon++;
			}
		}
		TelemetriaLive.Info("LOOT", $"Botiquines ocultos desplegados: {colocadosCallejon} en callejones/rincones + {colocadosAzotea} en azoteas (+ pipotes azules secretos).");
	}

	public bool BuscarPuntoDespejadoParaMoto(Vector3 posJugador, Vector3 frenteJugador, out Vector3 posFinal, out float yawFinal)
	{
		Vector3 frentePlano = new Vector3(frenteJugador.X, 0.0f, frenteJugador.Z);
		if (frentePlano.LengthSquared() < 0.01f) frentePlano = Vector3.Forward;
		frentePlano = frentePlano.Normalized();

		// En Modo AR desplegar la moto justo frente a la cámara real sobre el suelo físico plano AR
		if (ModoAr != null && ModoAr.ArActivo)
		{
			Vector3 cAr = posJugador + frentePlano * 4.2f;
			posFinal = new Vector3(cAr.X, ModoAr.AlturaSueloAr + 0.25f, cAr.Z);
			yawFinal = Mathf.Atan2(-frentePlano.X, -frentePlano.Z) + Mathf.DegToRad(32.0f);
			return true;
		}

		Vector3? posEl = null;
		foreach (float d in new[] { 4.8f, 6.8f, 9.0f, 3.6f })
		{
			Vector3 c = posJugador + frentePlano * d;
			if (EstaLibreDeEdificios(c.X, c.Z, 1.5f))
			{
				posEl = new Vector3(c.X, ObtenerAlturaSuelo(c.X, c.Z) + 0.30f, c.Z);
				break;
			}
		}
		posFinal = posEl ?? BuscarPuntoCalleDespejado(posJugador + frentePlano * 5.0f, 3.0f, 35.0f, 1.5f)
			?? new Vector3(posJugador.X + frentePlano.X * 4.5f, ObtenerAlturaSuelo(posJugador.X, posJugador.Z) + 0.35f, posJugador.Z + frentePlano.Z * 4.5f);
		yawFinal = Mathf.Atan2(-frentePlano.X, -frentePlano.Z) + Mathf.DegToRad(30.0f);
		return true;
	}

	public MotoUrbana LlamarMotoCercanaA(Vector3 posJugador, Vector3 frenteJugador, bool restaurarSalud = true)
	{
		MotoUrbana cand = null;
		float mejorSq = float.MaxValue;
		foreach (var m in _motos)
		{
			if (m == null || !IsInstanceValid(m) || m.Ocupada || m.Destruida) continue;
			float dSq = m.GlobalPosition.DistanceSquaredTo(posJugador);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				cand = m;
			}
		}

		BuscarPuntoDespejadoParaMoto(posJugador, frenteJugador, out Vector3 posFinal, out float yaw);

		// En modo Solo (restaurarSalud == true): si la moto se perdió/destruyó, recuperar una destruida o generar una nueva al instante
		if (cand == null && restaurarSalud)
		{
			foreach (var m in _motos)
			{
				if (m != null && IsInstanceValid(m) && !m.Ocupada)
				{
					cand = m;
					break;
				}
			}
			if (cand == null)
			{
				return CrearMotoDinamicaEn(posFinal, yaw, motoNetId: 0, duenoPeerId: 0, salud: MotoUrbana.SaludMaxima, enFuego: false);
			}
		}

		if (cand == null) return null;

		cand.Visible = true;
		cand.ProcessMode = ProcessModeEnum.Inherit;
		if (restaurarSalud) cand.RestaurarMoto();
		cand.GlobalPosition = posFinal;
		cand.Rotation = new Vector3(0, yaw, 0);
		cand.Velocity = Vector3.Zero;
		return cand;
	}

	private readonly List<Vector3> _posicionesVehiculosSpawn = new();

	private (Vector3 pos, float yaw)? BuscarPuntoCalleAleatorioSeparado(Vector3? focoRef, float minDistRef, float maxDistRef, float minSeparacionOtros, float margenEdificios)
	{
		var candidatos = new List<(Vector3 pos, float yaw)>();
		foreach (var tramo in _callesNombradas)
		{
			if (tramo.Puntos == null || tramo.Puntos.Length < 2) continue;
			for (int i = 0; i < tramo.Puntos.Length - 1; i++)
			{
				Vector2 a = tramo.Puntos[i];
				Vector2 b = tramo.Puntos[i + 1];
				Vector2 dir = b - a;
				if (dir.LengthSquared() < 1.0f) continue;
				float yaw = Mathf.Atan2(-dir.X, -dir.Y);
				Vector2 mid = a.Lerp(b, 0.5f);

				if (focoRef.HasValue)
				{
					float dRef = new Vector2(mid.X - focoRef.Value.X, mid.Y - focoRef.Value.Z).Length();
					if (dRef < minDistRef || dRef > maxDistRef) continue;
				}
				if (!EstaLibreDeEdificios(mid.X, mid.Y, margenEdificios)) continue;

				Vector3 cand = new Vector3(mid.X, ObtenerAlturaSuelo(mid.X, mid.Y) + 0.30f, mid.Y);
				bool muyCercaDeOtro = false;
				foreach (var otro in _posicionesVehiculosSpawn)
				{
					if (new Vector2(cand.X - otro.X, cand.Z - otro.Z).Length() < minSeparacionOtros)
					{
						muyCercaDeOtro = true;
						break;
					}
				}
				if (!muyCercaDeOtro) candidatos.Add((cand, yaw));
			}
		}

		if (candidatos.Count == 0) return null;
		int idx = (int)(GD.Randi() % (uint)candidatos.Count);
		var elegido = candidatos[idx];
		_posicionesVehiculosSpawn.Add(elegido.pos);
		return elegido;
	}

	private void SpawnMotosIniciales()
	{
		_motos.Clear();
		if (_waypoints.Count == 0) return;

		// En multijugador (VPS / LAN / Wi-Fi) cada jugador gestiona su propia flota desde [Y] / botón MOTO (1 propia + las que robe).
		if (RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
		{
			return;
		}

		// 1 sola Moto Urbana en calle aleatoria de La Coromoto (separada de los tanques!)
		Vector3 sp = _waypoints[0].Posicion;
		var slot = BuscarPuntoCalleAleatorioSeparado(sp, 22.0f, 165.0f, 80.0f, 2.0f)
				?? BuscarPuntoCalleAleatorioSeparado(null, 0.0f, 9999.0f, 65.0f, 1.8f);
		Vector3 posM = slot?.pos ?? (BuscarPuntoCalleDespejado(sp + new Vector3(14.0f, 0, -4.0f), 8.0f, 45.0f, 1.8f) ?? sp + new Vector3(6.8f, 0.3f, 0.4f));
		float yawM = slot?.yaw ?? (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
		CrearMotoEn(posM, yawM);
	}

	private void CrearMotoEn(Vector3 pos, float yawRad)
	{
		SpawnearMotoMision(pos, yawRad);
	}

	public MotoUrbana SpawnearMotoMision(Vector3 pos, float yawRad)
	{
		var moto = new MotoUrbana();
		AddChild(moto);
		moto.Inicializar(this, Gestor, Combate, pos + new Vector3(0, 0.25f, 0), yawRad);
		_motos.Add(moto);
		TelemetriaLive.Info("MOTO", $"Moto Urbana desplegada en ({pos.X:F1}, {pos.Y:F1}, {pos.Z:F1})");
		return moto;
	}

	public TanqueT72 ObtenerTanqueCercano(Vector3 pos, float maxDist)
	{
		TanqueT72 mejor = null;
		float mejorSq = maxDist * maxDist;
		foreach (var t in _tanques)
		{
			if (t == null || !IsInstanceValid(t) || t.EsHostil) continue;
			float dSq = t.GlobalPosition.DistanceSquaredTo(pos);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = t;
			}
		}
		return mejor;
	}

	public TanqueT72 LlamarTanqueCercanoA(Vector3 posJugador, Vector3 frenteJugador)
	{
		TanqueT72 candidato = null;
		float mejorSq = float.MaxValue;
		foreach (var t in _tanques)
		{
			if (t == null || !IsInstanceValid(t) || t.Ocupado || t.EsHostil) continue;
			float dSq = t.GlobalPosition.DistanceSquaredTo(posJugador);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				candidato = t;
			}
		}
		Vector3 frentePlano = new Vector3(frenteJugador.X, 0.0f, frenteJugador.Z);
		if (frentePlano.LengthSquared() < 0.01f) frentePlano = Vector3.Forward;
		frentePlano = frentePlano.Normalized();

		// En Modo AR Fast-Boot no se precargan tanques en boot: crear el T-72 bajo demanda frente al jugador sobre el suelo plano AR!
		if (candidato == null && ModoAr != null && ModoAr.ArActivo)
		{
			Vector3 posArNuevo = posJugador + frentePlano * 6.5f;
			posArNuevo.Y = ModoAr.AlturaSueloAr + 0.15f;
			float yawArNuevo = Mathf.Atan2(-frentePlano.X, -frentePlano.Z) + Mathf.DegToRad(24.0f);
			CrearTanqueEn(posArNuevo, yawArNuevo, esHostil: false, conJaula: true, cargasAps: 0, escotillaAbierta: true, conBarreminas: true);
			return _tanques.Count > 0 ? _tanques[_tanques.Count - 1] : null;
		}
		if (candidato == null) return null;

		// En Modo AR desplegar el T-72 justo frente a tu cámara real sobre el suelo físico plano AR (sin buscar calles lejanas!)
		if (ModoAr != null && ModoAr.ArActivo)
		{
			candidato.Visible = true;
			candidato.ProcessMode = ProcessModeEnum.Inherit;
			Vector3 posAr = posJugador + frentePlano * 6.5f;
			posAr.Y = ModoAr.AlturaSueloAr + 0.25f;
			float yawAr = Mathf.Atan2(-frentePlano.X, -frentePlano.Z) + Mathf.DegToRad(24.0f);
			candidato.GlobalPosition = posAr;
			candidato.Rotation = new Vector3(0.0f, yawAr, 0.0f);
			candidato.Velocity = Vector3.Zero;
			return candidato;
		}

		Vector3? posElegida = null;
		foreach (float d in new[] { 6.8f, 9.0f, 12.0f, 5.2f })
		{
			Vector3 cand = posJugador + frentePlano * d;
			if (EstaLibreDeEdificios(cand.X, cand.Z, 2.5f))
			{
				posElegida = new Vector3(cand.X, ObtenerAlturaSuelo(cand.X, cand.Z) + 0.30f, cand.Z);
				break;
			}
		}

		posElegida ??= BuscarPuntoCalleDespejado(posJugador + frentePlano * 7.5f, 4.5f, 45.0f, 2.5f)
			?? new Vector3(posJugador.X + frentePlano.X * 6.5f, ObtenerAlturaSuelo(posJugador.X, posJugador.Z) + 0.45f, posJugador.Z + frentePlano.Z * 6.5f);

		Vector3 posFinal = posElegida.Value;
		Vector3 dir = posFinal - posJugador;
		dir.Y = 0.0f;
		float yaw = dir.LengthSquared() > 0.1f ? Mathf.Atan2(-dir.X, -dir.Z) + Mathf.DegToRad(35.0f) : 0.0f;
		candidato.RepararYReplegar(posFinal, yaw);
		return candidato;
	}

	private void SpawnTanquesIniciales()
	{
		GD.Randomize();
		_tanques.Clear();
		_posicionesVehiculosSpawn.Clear();
		if (_waypoints.Count == 0) return;

		Vector3 sp = _waypoints[0].Posicion;
		_posicionesVehiculosSpawn.Add(sp);

		bool esVps = RedMultijugador.Instancia != null &&
					 (RedMultijugador.Instancia.ModoActual == RedMultijugador.ModoRed.ClienteVps ||
					  RedMultijugador.Instancia.ModoActual == RedMultijugador.ModoRed.ServidorDedicado);
		if (esVps)
		{
			// En partida por VPS: 1 único Tanque T-72 bien escondido en un sector lejano de La Coromoto (sin invocación libre ni MBT extra)
			var slotOculto = BuscarPuntoCalleAleatorioSeparado(sp, 210.0f, 420.0f, 90.0f, 2.8f)
						  ?? BuscarPuntoCalleAleatorioSeparado(sp, 140.0f, 500.0f, 70.0f, 2.6f);
			Vector3 posOculto = slotOculto?.pos ?? (BuscarPuntoCalleDespejado(sp + new Vector3(-230.0f, 0, 185.0f), 10.0f, 90.0f, 2.8f) ?? sp + new Vector3(-210.0f, 0.3f, 160.0f));
			float yawOculto = slotOculto?.yaw ?? (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
			CrearTanqueEn(posOculto, yawOculto, esHostil: false, conJaula: true, cargasAps: 0, escotillaAbierta: true, conBarreminas: true);
			return;
		}

		// 1 Tanque T-72 Ural Aliado en posición aleatoria del sector (mín. 90 m de distancia de la Moto y del Hostil)
		var slotAliado = BuscarPuntoCalleAleatorioSeparado(sp, 38.0f, 220.0f, 90.0f, 2.8f)
					  ?? BuscarPuntoCalleAleatorioSeparado(null, 0.0f, 9999.0f, 70.0f, 2.5f);
		Vector3 posT1 = slotAliado?.pos ?? (BuscarPuntoCalleDespejado(sp + new Vector3(24.0f, 0, -6.0f), 14.0f, 60.0f, 2.6f) ?? sp + new Vector3(12.0f, 0.3f, -2.0f));
		float yawT1 = slotAliado?.yaw ?? (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
		CrearTanqueEn(posT1, yawT1, esHostil: false, conJaula: true, cargasAps: 0, escotillaAbierta: true, conBarreminas: true);

		// 1 Blindado Hostil MBT (T-90M con ERA + Jaula + APS Trophy) en calle aleatoria lejana (mín. 115 m del jugador y vehículos)
		var slotHostil = BuscarPuntoCalleAleatorioSeparado(sp, 115.0f, 340.0f, 105.0f, 2.8f)
					  ?? BuscarPuntoCalleAleatorioSeparado(null, 0.0f, 9999.0f, 80.0f, 2.6f);
		Vector3 focoH = sp + new Vector3(145.0f, 0.0f, 95.0f);
		Vector3 posTH = slotHostil?.pos ?? (BuscarPuntoCalleDespejado(focoH, 0.0f, 65.0f, 2.8f) ?? focoH);
		float yawTH = slotHostil?.yaw ?? (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
		CrearTanqueEn(posTH, yawTH, esHostil: true, conJaula: true, cargasAps: 2, escotillaAbierta: true, conBarreminas: false);
	}

	private void CrearTanqueEn(Vector3 pos, float yawRad, bool esHostil = false, bool conJaula = false, int cargasAps = 0, bool escotillaAbierta = false, bool conBarreminas = false)
	{
		var tanque = new TanqueT72();
		AddChild(tanque);
		tanque.Inicializar(this, Gestor, Combate, pos + new Vector3(0, 0.2f, 0), yawRad, esHostil, conJaula, cargasAps, escotillaAbierta, conBarreminas);
		_tanques.Add(tanque);
		TelemetriaLive.Info("TANQUE", $"{(esHostil ? "MBT Hostil (ERA/APS/Jaula)" : "T-72 Ural")} desplegado en ({pos.X:F1}, {pos.Y:F1}, {pos.Z:F1})");
	}

	public Vector3? BuscarPuntoCalleDespejado(Vector3 referencia, float minDist, float maxDist, float margenEdificios)
	{
		Vector3? mejor = null;
		float mejorSq = float.MaxValue;
		foreach (var tramo in _callesNombradas)
		{
			if (tramo.Puntos == null) continue;
			for (int i = 0; i < tramo.Puntos.Length; i++)
			{
				Vector2 a = tramo.Puntos[i];
				EvaluarCand(a);
				if (i + 1 < tramo.Puntos.Length)
				{
					Vector2 b = tramo.Puntos[i + 1];
					float len = a.DistanceTo(b);
					int pasos = Mathf.Clamp(Mathf.CeilToInt(len / 4.5f), 1, 40);
					for (int k = 1; k < pasos; k++)
					{
						EvaluarCand(a.Lerp(b, k / (float)pasos));
					}
				}
			}
		}
		return mejor;

		bool EvaluarCand(Vector2 p)
		{
			float dx = p.X - referencia.X;
			float dz = p.Y - referencia.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < minDist * minDist || dSq > maxDist * maxDist || dSq >= mejorSq) return false;
			if (!EstaLibreDeEdificios(p.X, p.Y, margenEdificios)) return false;
			mejorSq = dSq;
			mejor = new Vector3(p.X, ObtenerAlturaSuelo(p.X, p.Y) + 0.25f, p.Y);
			return true;
		}
	}
	public IEnumerable<EdificioRegistro> ObtenerTodosLosEdificios()
	{
		foreach (var lista in _chunksEdificios.Values)
		{
			foreach (var ed in lista) yield return ed;
		}
	}

	/// <summary>
	/// Devuelve edificios intactos de 3+ pisos con azotea suficientemente amplia para desplegar Snipers de Azotea.
	/// </summary>
	public List<EdificioRegistro> ObtenerAzoteasAltas(Vector3 centro, float distMin, float distMax)
	{
		var res = new List<EdificioRegistro>();
		float dMinSq = distMin * distMin;
		float dMaxSq = distMax * distMax;
		foreach (var lista in _chunksEdificios.Values)
		{
			foreach (var ed in lista)
			{
				if (ed == null || ed.Destruido || ed.Clase == "muro_perimetral") continue;
				// Incluir todos los edificios y casas de 2+ pisos (>= 5m alto) para cientos de posiciones aleatorias de francotiradores!
				if (ed.Pisos < 2 || ed.Alto < 5.0f || ed.Area < 36.0f) continue;
				float dx = ed.CentroXZ.X - centro.X;
				float dz = ed.CentroXZ.Y - centro.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq >= dMinSq && dSq <= dMaxSq)
				{
					res.Add(ed);
				}
			}
		}
		return res;
	}

	public List<EdificioRegistro> ObtenerTodosEdificiosValidos(float areaMin = 28.0f)
	{
		var res = new List<EdificioRegistro>(512);
		foreach (var lista in _chunksEdificios.Values)
		{
			foreach (var ed in lista)
			{
				if (ed == null || ed.Destruido || ed.Clase == "muro_perimetral") continue;
				if (ed.Area < areaMin || ed.Footprint == null || ed.Footprint.Length < 3) continue;
				res.Add(ed);
			}
		}
		return res;
	}

	public Vector3 AjustarPuntoASuperficieExacta(Vector3 pos, float buscarArriba = 4.5f, float buscarAbajo = 12.0f, float margen = 0.02f)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(
				new Vector3(pos.X, pos.Y + buscarArriba, pos.Z),
				new Vector3(pos.X, pos.Y - buscarAbajo, pos.Z));
			q.CollisionMask = 1;
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				Vector3 n = hit["normal"].AsVector3();
				if (n.Y >= 0.45f)
				{
					return new Vector3(pos.X, hit["position"].AsVector3().Y + margen, pos.Z);
				}
			}
		}
		return new Vector3(pos.X, ObtenerAlturaSuelo(pos.X, pos.Z) + margen, pos.Z);
	}

	public float ObtenerAlturaSuelo(float x, float z)
	{
		if (ModoAr != null && ModoAr.ArActivo) return ModoAr.AlturaSueloAr;
		if (EsBootLigeroAr) return 0.0f;
		if (_terrenoVerts.Length == 0) return 5.0f;

		if (_terrenoGrid.Count > 0)
		{
			int cx = Mathf.FloorToInt(x / TerrenoCellSize);
			int cz = Mathf.FloorToInt(z / TerrenoCellSize);
			float sumW = 0.0f;
			float sumWY = 0.0f;
			float mejorSq = float.MaxValue;
			float mejorY = _terrenoVerts[0].Y;
			bool encontro = false;
			const float radioInterpSq = 13.5f * 13.5f;

			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!_terrenoGrid.TryGetValue(new Vector2I(cx + dx, cz + dz), out var pts)) continue;
					for (int i = 0; i < pts.Count; i++)
					{
						Vector3 v = pts[i];
						float ddx = v.X - x;
						float ddz = v.Z - z;
						float dSq = ddx * ddx + ddz * ddz;
						if (dSq < 0.04f) return v.Y;
						if (dSq < mejorSq)
						{
							mejorSq = dSq;
							mejorY = v.Y;
							encontro = true;
						}
						if (dSq <= radioInterpSq)
						{
							float w = 1.0f / dSq;
							sumW += w;
							sumWY += w * v.Y;
						}
					}
				}
			}
			if (sumW > 0.0001f) return sumWY / sumW;
			if (encontro) return mejorY;
		}

		float mejorSqFall = float.MaxValue;
		float mejorYFall = _terrenoVerts[0].Y;
		for (int i = 0; i < _terrenoVerts.Length; i++)
		{
			float dx = _terrenoVerts[i].X - x;
			float dz = _terrenoVerts[i].Z - z;
			float dSq = dx * dx + dz * dz;
			if (dSq < mejorSqFall)
			{
				mejorSqFall = dSq;
				mejorYFall = _terrenoVerts[i].Y;
			}
		}
		return mejorYFall;
	}

	public List<Vector3> ObtenerPuntosSpawnCalles()
	{
		var puntos = new List<Vector3>();
		foreach (var tramo in _callesNombradas)
		{
			if (tramo.Puntos == null) continue;
			for (int i = 0; i < tramo.Puntos.Length; i++)
			{
				Vector2 p = tramo.Puntos[i];
				if (EstaLibreDeEdificios(p.X, p.Y, 1.8f))
				{
					puntos.Add(new Vector3(p.X, ObtenerAlturaSuelo(p.X, p.Y) + 0.02f, p.Y));
				}
				if (i + 1 < tramo.Puntos.Length)
				{
					Vector2 mid = (p + tramo.Puntos[i + 1]) * 0.5f;
					if (p.DistanceTo(tramo.Puntos[i + 1]) > 14.0f && EstaLibreDeEdificios(mid.X, mid.Y, 1.8f))
					{
						puntos.Add(new Vector3(mid.X, ObtenerAlturaSuelo(mid.X, mid.Y) + 0.02f, mid.Y));
					}
				}
			}
		}
		return puntos;
	}

	public List<Vector3> ObtenerParesSegmentosCalles()
	{
		var pares = new List<Vector3>();
		foreach (var tramo in _callesNombradas)
		{
			if (tramo.Puntos == null || tramo.Puntos.Length < 2) continue;
			for (int i = 0; i + 1 < tramo.Puntos.Length; i++)
			{
				Vector2 a = tramo.Puntos[i];
				Vector2 b = tramo.Puntos[i + 1];
				if (a.DistanceSquaredTo(b) < 20.0f * 20.0f) continue;
				if (!EstaLibreDeEdificios(a.X, a.Y, 1.4f) || !EstaLibreDeEdificios(b.X, b.Y, 1.4f)) continue;
				pares.Add(new Vector3(a.X, ObtenerAlturaSuelo(a.X, a.Y) + 0.02f, a.Y));
				pares.Add(new Vector3(b.X, ObtenerAlturaSuelo(b.X, b.Y) + 0.02f, b.Y));
			}
		}
		return pares;
	}

	private bool EstaLibreDeEdificios(float x, float z, float margen)
	{
		int cx = Mathf.FloorToInt(x / TamanoChunk);
		int cz = Mathf.FloorToInt(z / TamanoChunk);
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (!_chunksEdificios.TryGetValue(new Vector2I(cx + dx, cz + dz), out var lista)) continue;
				foreach (var ed in lista)
				{
					if (x >= ed.MinX - margen && x <= ed.MaxX + margen && z >= ed.MinZ - margen && z <= ed.MaxZ + margen)
					{
						return false;
					}
				}
			}
		}
		return true;
	}

	/// <summary>
	/// Convierte al instante un edificio intacto del chunk estático en una estructura modular destructible.
	/// </summary>
	public EdificioDestructible ConvertirADestructibleEnPunto(Vector3 hitPos, Vector3 hitNormal)
	{
		var reg = BuscarEdificioEnPunto(hitPos, hitNormal);
		if (reg == null) return null;
		return ConvertirRegistroADestructible(reg, reconstruirChunk: true);
	}

	/// <summary>
	/// Convierte todos los edificios intactos tocados por el radio de una explosión y reconstruye cada chunk afectado solo 1 vez.
	/// Devuelve los edificios recién convertidos sin interior previo para poder revertir los que no reciban daño alguno
	/// (evita acumular cientos de StaticBody3D innecesarios en Jolt Physics y mantiene FPS altos).
	/// </summary>
	public List<EdificioDestructible> AsegurarEdificiosDestructiblesEnRadio(Vector3 centro, float radio)
	{
		int minCx = Mathf.FloorToInt((centro.X - radio) / TamanoChunk) - 1;
		int maxCx = Mathf.FloorToInt((centro.X + radio) / TamanoChunk) + 1;
		int minCz = Mathf.FloorToInt((centro.Z - radio) / TamanoChunk) - 1;
		int maxCz = Mathf.FloorToInt((centro.Z + radio) / TamanoChunk) + 1;

		var chunksSucios = new HashSet<Vector2I>();
		var recienConvertidos = new List<EdificioDestructible>();

		for (int cx = minCx; cx <= maxCx; cx++)
		{
			for (int cz = minCz; cz <= maxCz; cz++)
			{
				var key = new Vector2I(cx, cz);
				if (!_chunksEdificios.TryGetValue(key, out var lista)) continue;

				foreach (var ed in lista)
				{
					if (ed.Destruido) continue;
					// Comprobación rápida esfera vs AABB 3D del edificio
					float qx = Mathf.Clamp(centro.X, ed.MinX, ed.MaxX);
					float qy = Mathf.Clamp(centro.Y, ed.BaseY, ed.TopY);
					float qz = Mathf.Clamp(centro.Z, ed.MinZ, ed.MaxZ);
					float dx = centro.X - qx;
					float dy = centro.Y - qy;
					float dz = centro.Z - qz;
					if (dx * dx + dy * dy + dz * dz <= radio * radio)
					{
						bool teniaInterior = ed.InteriorActivo;
						bool yaExistia = _edificiosDestructibles.ContainsKey(ed.Id);
						var conv = ConvertirRegistroADestructible(ed, reconstruirChunk: false, esExplosion: true, puntoImpacto: centro);
						if (conv != null)
						{
							chunksSucios.Add(ed.Chunk);
							if (!yaExistia && !teniaInterior && ed.Id != 1) recienConvertidos.Add(conv);
						}
					}
				}
			}
		}

		foreach (var chunkKey in chunksSucios)
		{
			ReconstruirChunk(chunkKey);
		}
		return recienConvertidos;
	}

	/// <summary>
	/// Revierte al chunk estático cualquier edificio recién convertido cuyo borde AABB rozó el radio
	/// de la explosión pero cuyas piezas estructurales quedaron 100% intactas (libera cuerpos Jolt y draw calls).
	/// </summary>
	public void RevertirDestructiblesIntactos(List<EdificioDestructible> candidatos)
	{
		if (candidatos == null || candidatos.Count == 0) return;
		var chunksSucios = new HashSet<Vector2I>();

		for (int i = 0; i < candidatos.Count; i++)
		{
			var ed = candidatos[i];
			if (ed == null || !IsInstanceValid(ed) || ed.Registro == null) continue;
			if (ed.TieneDanoReal()) continue;

			var reg = ed.Registro;
			if (!_edificiosDestructibles.Remove(reg.Id)) continue;

			reg.Destruido = false;
			if (EdificiosDanados > 0) EdificiosDanados--;
			ed.GetParent()?.RemoveChild(ed);
			ed.QueueFree();
			InvalidarCacheAoVecindario(reg.Chunk);
			chunksSucios.Add(reg.Chunk);
		}

		foreach (var chunkKey in chunksSucios)
		{
			ReconstruirChunk(chunkKey);
		}
	}

	private EdificioDestructible ConvertirRegistroADestructible(EdificioRegistro reg, bool reconstruirChunk, bool esExplosion = false, Vector3? puntoImpacto = null)
	{
		if (reg == null || Gestor == null) return null;
		if (_edificiosDestructibles.TryGetValue(reg.Id, out var existente)) return existente;

		bool teniaInterior = reg.InteriorActivo;
		if (!teniaInterior && reg.Id == 1 && Interiores != null && Interiores.HidratarInmediato(reg.Id))
		{
			teniaInterior = reg.InteriorActivo;
		}
		EdificioInterior.HuecoVertical huecoPrev = default;
		if (teniaInterior)
		{
			var interPrev = Interiores?.ObtenerInteriorActivo(reg.Id);
			if (interPrev != null) huecoPrev = interPrev.Hueco;
			Vector3 pImp = puntoImpacto ?? new Vector3(reg.CentroXZ.X, reg.BaseY + 1.5f, reg.CentroXZ.Y);
			Interiores?.PromoverInteriorADestructible(reg.Id, pImp, esExplosion);
			reg.InteriorActivo = false;
		}

		reg.Destruido = true;
		EdificiosDanados++;
		InvalidarCacheAoVecindario(reg.Chunk);

		var edDest = new EdificioDestructible();
		_contenedorDestructibles.AddChild(edDest);
		var planAcc = Interiores?.ObtenerPlanAccesos(reg.Id);
		edDest.Inicializar(reg, this, Gestor, huecoPrev, planAcc, crearPuertasFaltantes: !teniaInterior);
		_edificiosDestructibles[reg.Id] = edDest;

		if (reconstruirChunk)
		{
			ReconstruirChunk(reg.Chunk);
		}
		return edDest;
	}

	public IEnumerable<EdificioDestructible> ObtenerEdificiosDestructibles() => _edificiosDestructibles.Values;
	public int EdificiosDestructiblesActivosCount => _edificiosDestructibles.Count;

	public EdificioDestructible ConvertirADestructiblePorId(int id)
	{
		if (!_registroPorId.TryGetValue(id, out var reg)) return null;
		return ConvertirRegistroADestructible(reg, reconstruirChunk: true);
	}

	public EdificioRegistro ObtenerEdificioPorId(int id)
	{
		return _registroPorId.TryGetValue(id, out var reg) ? reg : null;
	}

	public static Color ObtenerColorTecho(int roofStyle)
	{
		return PaletaTechos[Mathf.PosMod(roofStyle, PaletaTechos.Length)];
	}

	/// <summary>
	/// Edificios (intactos) cuyos chunks cubren el radio dado alrededor de un punto. Usado por la Burbuja Activa de interiores.
	/// </summary>
	public IEnumerable<EdificioRegistro> ObtenerEdificiosCercanosEnChunks(Vector3 pos, float radio)
	{
		int minCx = Mathf.FloorToInt((pos.X - radio) / TamanoChunk);
		int maxCx = Mathf.FloorToInt((pos.X + radio) / TamanoChunk);
		int minCz = Mathf.FloorToInt((pos.Z - radio) / TamanoChunk);
		int maxCz = Mathf.FloorToInt((pos.Z + radio) / TamanoChunk);
		for (int cx = minCx; cx <= maxCx; cx++)
		{
			for (int cz = minCz; cz <= maxCz; cz++)
			{
				if (!_chunksEdificios.TryGetValue(new Vector2I(cx, cz), out var lista)) continue;
				foreach (var ed in lista) yield return ed;
			}
		}
	}

	/// <summary>
	/// True si el punto XZ no cae dentro (ni a menos de 'margen') de ningún edificio distinto a idExcluir.
	/// </summary>
	public bool EstaLibreDeOtrosEdificios(float x, float z, int idExcluir, float margen)
	{
		int cx = Mathf.FloorToInt(x / TamanoChunk);
		int cz = Mathf.FloorToInt(z / TamanoChunk);
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (!_chunksEdificios.TryGetValue(new Vector2I(cx + dx, cz + dz), out var lista)) continue;
				foreach (var ed in lista)
				{
					if (ed.Id == idExcluir) continue;
					if (x >= ed.MinX - margen && x <= ed.MaxX + margen && z >= ed.MinZ - margen && z <= ed.MaxZ + margen)
					{
						if (PuntoEnPoligonoXZ(x, z, ed.Footprint) || DistanciaCuadradaAPerimetro(x, z, ed.Footprint) <= margen * margen)
						{
							return false;
						}
					}
				}
			}
		}
		return true;
	}

	private static float DistanciaCuadradaAPerimetro(float x, float z, Vector2[] poly)
	{
		float mejor = float.MaxValue;
		Vector2 p = new Vector2(x, z);
		for (int i = 0; i < poly.Length; i++)
		{
			float d = DistanciaCuadradaSegmento(p, poly[i], poly[(i + 1) % poly.Length]);
			if (d < mejor) mejor = d;
		}
		return mejor;
	}

	private void IndexarGeometriaVialParaVehiculos(RoadsData roads)
	{
		_tramosCalzada.Clear();
		_gridCalzada.Clear();
		_quadsVereda.Clear();
		_gridVereda.Clear();
		_discosInterseccion.Clear();
		if (roads == null) return;

		void RegistrarEnGrilla(Dictionary<Vector2I, List<int>> grid, float minX, float maxX, float minZ, float maxZ, int idx)
		{
			int x0 = Mathf.FloorToInt(minX / VialCellSize);
			int x1 = Mathf.FloorToInt(maxX / VialCellSize);
			int z0 = Mathf.FloorToInt(minZ / VialCellSize);
			int z1 = Mathf.FloorToInt(maxZ / VialCellSize);
			for (int cx = x0; cx <= x1; cx++)
			{
				for (int cz = z0; cz <= z1; cz++)
				{
					var k = new Vector2I(cx, cz);
					if (!grid.TryGetValue(k, out var lista))
					{
						lista = new List<int>();
						grid[k] = lista;
					}
					lista.Add(idx);
				}
			}
		}

		void IndexarCinta(SimpleMeshData data, bool esMayor)
		{
			if (data?.Vertices == null || data.Indices == null || data.Indices.Count < 6) return;
			float anchoAcera = esMayor ? 0.11f : 0.135f;
			var verts = data.Vertices;
			var idxs = data.Indices;
			for (int k = 0; k + 5 < idxs.Count; k += 6)
			{
				int l0 = idxs[k];
				int l1 = idxs[k + 1];
				int r1 = idxs[k + 2];
				int r0 = idxs[k + 5];
				if ((uint)l0 >= (uint)verts.Count || (uint)l1 >= (uint)verts.Count || (uint)r1 >= (uint)verts.Count || (uint)r0 >= (uint)verts.Count)
					continue;

				Vector2 vl0 = new Vector2(verts[l0][0], verts[l0][2]);
				Vector2 vr0 = new Vector2(verts[r0][0], verts[r0][2]);
				Vector2 vl1 = new Vector2(verts[l1][0], verts[l1][2]);
				Vector2 vr1 = new Vector2(verts[r1][0], verts[r1][2]);
				Vector2 a = (vl0 + vr0) * 0.5f;
				Vector2 b = (vl1 + vr1) * 0.5f;
				Vector2 ab = b - a;
				float largo = ab.Length();
				if (largo < 0.1f) continue;

				Vector2 dir = ab / largo;
				Vector2 right = new Vector2(-dir.Y, dir.X);
				float hwTotal = 0.25f * (vl0.DistanceTo(vr0) + vl1.DistanceTo(vr1));
				float hwAsfalto = hwTotal * (1.0f - 2.0f * anchoAcera);

				int idx = _tramosCalzada.Count;
				_tramosCalzada.Add(new TramoCalzada
				{
					A = a,
					B = b,
					Dir = dir,
					Right = right,
					Largo = largo,
					HalfWidthTotal = hwTotal,
					HalfWidthAsfalto = hwAsfalto,
					EsMayor = esMayor
				});

				float minX = Mathf.Min(Mathf.Min(vl0.X, vr0.X), Mathf.Min(vl1.X, vr1.X));
				float maxX = Mathf.Max(Mathf.Max(vl0.X, vr0.X), Mathf.Max(vl1.X, vr1.X));
				float minZ = Mathf.Min(Mathf.Min(vl0.Y, vr0.Y), Mathf.Min(vl1.Y, vr1.Y));
				float maxZ = Mathf.Max(Mathf.Max(vl0.Y, vr0.Y), Mathf.Max(vl1.Y, vr1.Y));
				RegistrarEnGrilla(_gridCalzada, minX, maxX, minZ, maxZ, idx);
			}
		}

		IndexarCinta(roads.Major, true);
		IndexarCinta(roads.Minor, false);

		if (roads.Paths?.Vertices != null && roads.Paths.Indices != null && roads.Paths.Indices.Count >= 6)
		{
			var verts = roads.Paths.Vertices;
			var idxs = roads.Paths.Indices;
			for (int k = 0; k + 5 < idxs.Count; k += 6)
			{
				int l0 = idxs[k];
				int l1 = idxs[k + 1];
				int r1 = idxs[k + 2];
				int r0 = idxs[k + 5];
				if ((uint)l0 >= (uint)verts.Count || (uint)l1 >= (uint)verts.Count || (uint)r1 >= (uint)verts.Count || (uint)r0 >= (uint)verts.Count)
					continue;

				Vector2 p0 = new Vector2(verts[l0][0], verts[l0][2]);
				Vector2 p1 = new Vector2(verts[r0][0], verts[r0][2]);
				Vector2 p2 = new Vector2(verts[r1][0], verts[r1][2]);
				Vector2 p3 = new Vector2(verts[l1][0], verts[l1][2]);
				float minX = Mathf.Min(Mathf.Min(p0.X, p1.X), Mathf.Min(p2.X, p3.X));
				float maxX = Mathf.Max(Mathf.Max(p0.X, p1.X), Mathf.Max(p2.X, p3.X));
				float minZ = Mathf.Min(Mathf.Min(p0.Y, p1.Y), Mathf.Min(p2.Y, p3.Y));
				float maxZ = Mathf.Max(Mathf.Max(p0.Y, p1.Y), Mathf.Max(p2.Y, p3.Y));
				int idx = _quadsVereda.Count;
				_quadsVereda.Add(new QuadVereda { P0 = p0, P1 = p1, P2 = p2, P3 = p3, MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ });
				RegistrarEnGrilla(_gridVereda, minX, maxX, minZ, maxZ, idx);
			}
		}

		if (roads.Intersections?.Vertices != null && roads.Intersections.Indices != null && roads.Intersections.Indices.Count >= 3)
		{
			var verts = roads.Intersections.Vertices;
			var idxs = roads.Intersections.Indices;
			var radiosPorCentro = new Dictionary<int, float>();
			for (int k = 0; k + 2 < idxs.Count; k += 3)
			{
				int cIdx = idxs[k];
				int i1 = idxs[k + 1];
				int i2 = idxs[k + 2];
				if ((uint)cIdx >= (uint)verts.Count || (uint)i1 >= (uint)verts.Count || (uint)i2 >= (uint)verts.Count)
					continue;
				Vector2 c = new Vector2(verts[cIdx][0], verts[cIdx][2]);
				float r1 = c.DistanceTo(new Vector2(verts[i1][0], verts[i1][2]));
				float r2 = c.DistanceTo(new Vector2(verts[i2][0], verts[i2][2]));
				float rMax = Mathf.Max(r1, r2);
				if (!radiosPorCentro.TryGetValue(cIdx, out float prev) || rMax > prev)
					radiosPorCentro[cIdx] = rMax;
			}
			foreach (var kv in radiosPorCentro)
			{
				Vector2 c = new Vector2(verts[kv.Key][0], verts[kv.Key][2]);
				_discosInterseccion.Add(new DiscoInterseccion { Centro = c, Radio = kv.Value });
			}
		}
	}

	public bool ObtenerCalzadaCercana(
		Vector2 p,
		float radioMax,
		out Vector2 projEnEje,
		out Vector2 dirVia,
		out Vector2 derVia,
		out float distLateralFirmada,
		out float halfWidthAsfalto,
		out float halfWidthTotal,
		out bool esMayor)
	{
		projEnEje = p;
		dirVia = Vector2.Up;
		derVia = Vector2.Right;
		distLateralFirmada = 0.0f;
		halfWidthAsfalto = 2.92f;
		halfWidthTotal = 4.0f;
		esMayor = false;

		if (_tramosCalzada.Count == 0) return false;
		int cx = Mathf.FloorToInt(p.X / VialCellSize);
		int cz = Mathf.FloorToInt(p.Y / VialCellSize);
		float bestSq = radioMax * radioMax;
		int bestIdx = -1;
		Vector2 bestProj = p;

		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (!_gridCalzada.TryGetValue(new Vector2I(cx + dx, cz + dz), out var lista)) continue;
				for (int i = 0; i < lista.Count; i++)
				{
					int idx = lista[i];
					var tr = _tramosCalzada[idx];
					Vector2 ab = tr.B - tr.A;
					float t = Mathf.Clamp((p - tr.A).Dot(ab) / (tr.Largo * tr.Largo), 0.0f, 1.0f);
					Vector2 proj = tr.A + ab * t;
					float dSq = p.DistanceSquaredTo(proj);
					if (dSq < bestSq)
					{
						bestSq = dSq;
						bestIdx = idx;
						bestProj = proj;
					}
				}
			}
		}

		if (bestIdx < 0) return false;
		var win = _tramosCalzada[bestIdx];
		projEnEje = bestProj;
		dirVia = win.Dir;
		derVia = win.Right;
		distLateralFirmada = (p - bestProj).Dot(win.Right);
		halfWidthAsfalto = win.HalfWidthAsfalto;
		halfWidthTotal = win.HalfWidthTotal;
		esMayor = win.EsMayor;
		return true;
	}

	public float ObtenerHalfWidthAsfaltoTramo(Vector2 a, Vector2 b)
	{
		Vector2 mid = (a + b) * 0.5f;
		if (ObtenerCalzadaCercana(mid, 6.0f, out _, out _, out _, out _, out float hwAsf, out _, out _))
		{
			return hwAsf;
		}
		return 2.92f;
	}

	public bool PuntoEnInterseccion(Vector2 p, float extraRadio = 0.0f)
	{
		for (int i = 0; i < _discosInterseccion.Count; i++)
		{
			var d = _discosInterseccion[i];
			float r = d.Radio + extraRadio;
			if (p.DistanceSquaredTo(d.Centro) <= r * r) return true;
		}
		return false;
	}

	public bool PuntoEnVereda(Vector2 p, float margen = 0.0f)
	{
		if (_quadsVereda.Count == 0) return false;
		int cx = Mathf.FloorToInt(p.X / VialCellSize);
		int cz = Mathf.FloorToInt(p.Y / VialCellSize);
		float mSq = margen * margen;
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (!_gridVereda.TryGetValue(new Vector2I(cx + dx, cz + dz), out var lista)) continue;
				for (int i = 0; i < lista.Count; i++)
				{
					var q = _quadsVereda[lista[i]];
					if (p.X < q.MinX - margen || p.X > q.MaxX + margen || p.Y < q.MinZ - margen || p.Y > q.MaxZ + margen)
						continue;
					if (PuntoEnTriangulo2D(p, q.P0, q.P1, q.P2) || PuntoEnTriangulo2D(p, q.P0, q.P2, q.P3))
						return true;
					if (margen > 0.0f && (
						DistanciaCuadradaSegmento(p, q.P0, q.P1) <= mSq ||
						DistanciaCuadradaSegmento(p, q.P1, q.P2) <= mSq ||
						DistanciaCuadradaSegmento(p, q.P2, q.P3) <= mSq ||
						DistanciaCuadradaSegmento(p, q.P3, q.P0) <= mSq))
						return true;
				}
			}
		}
		return false;
	}

	private static bool PuntoEnTriangulo2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
	{
		float s1 = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
		float s2 = (c.X - b.X) * (p.Y - b.Y) - (c.Y - b.Y) * (p.X - b.X);
		float s3 = (a.X - c.X) * (p.Y - c.Y) - (a.Y - c.Y) * (p.X - c.X);
		bool hasNeg = s1 < 0.0f || s2 < 0.0f || s3 < 0.0f;
		bool hasPos = s1 > 0.0f || s2 > 0.0f || s3 > 0.0f;
		return !(hasNeg && hasPos);
	}

	private static void LlenarMuestrasObb(Vector2 centro, float yaw, float halfW, float halfL, Span<Vector2> muestras)
	{
		Vector2 right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
		Vector2 back = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
		Vector2 rx = right * halfW;
		Vector2 bz = back * halfL;
		muestras[0] = centro;
		muestras[1] = centro - rx - bz;
		muestras[2] = centro + rx - bz;
		muestras[3] = centro + rx + bz;
		muestras[4] = centro - rx + bz;
		muestras[5] = centro - rx;
		muestras[6] = centro + rx;
		muestras[7] = centro - bz;
		muestras[8] = centro + bz;
	}

	public bool ObbIntersectaEdificio(Vector2 centro, float yaw, float halfW, float halfL, float margen = 0.25f)
	{
		Span<Vector2> pts = stackalloc Vector2[9];
		LlenarMuestrasObb(centro, yaw, halfW, halfL, pts);
		for (int i = 0; i < pts.Length; i++)
		{
			if (!EstaLibreDeOtrosEdificios(pts[i].X, pts[i].Y, -1, margen)) return true;
		}
		return false;
	}

	public bool ObbDentroDeCalzadaLibre(
		Vector2 centro,
		float yaw,
		float halfW,
		float halfL,
		float margenBrocal = 0.08f,
		bool permitirEnPatioGasolinera = false)
	{
		Span<Vector2> pts = stackalloc Vector2[9];
		LlenarMuestrasObb(centro, yaw, halfW, halfL, pts);

		if (Ambientacion != null && Ambientacion.ObbIntersectaObstaculoUrbano(centro, yaw, halfW, halfL, 0.22f))
			return false;

		for (int i = 0; i < pts.Length; i++)
		{
			Vector2 pt = pts[i];
			if (!EstaLibreDeOtrosEdificios(pt.X, pt.Y, -1, 0.25f)) return false;
			if (PuntoEnVereda(pt, 0.12f)) return false;

			bool enInter = PuntoEnInterseccion(pt, 0.20f);
			if (enInter) continue;

			bool hayVia = ObtenerCalzadaCercana(pt, 9.0f, out _, out _, out _, out float dLat, out float hwAsf, out float hwTot, out _);
			if (!permitirEnPatioGasolinera)
			{
				if (!hayVia || Mathf.Abs(dLat) > hwAsf - margenBrocal) return false;
			}
			else if (hayVia && Mathf.Abs(dLat) > hwAsf - 0.05f && Mathf.Abs(dLat) <= hwTot + 0.30f)
			{
				return false;
			}
		}
		return true;
	}

	public bool ValidarYAjustarSpotVehiculo(
		Vector2 posIni,
		float yawIni,
		float anchoVeh,
		float largoVeh,
		bool esGasolinera,
		out Vector2 posFinal,
		out float yawFinal)
	{
		posFinal = posIni;
		yawFinal = yawIni;
		float halfW = anchoVeh * 0.5f;
		float halfL = largoVeh * 0.5f;

		if (esGasolinera)
		{
			return ObbDentroDeCalzadaLibre(posIni, yawIni, halfW, halfL, 0.10f, permitirEnPatioGasolinera: true);
		}

		if (!ObtenerCalzadaCercana(posIni, 7.0f, out Vector2 proj, out Vector2 dirVia, out Vector2 derVia, out float distLat, out float hwAsf, out _, out _))
			return false;

		float maxLat = hwAsf - halfW - 0.14f;
		if (maxLat < 0.52f) return false;

		Vector2 carFwd = new Vector2(-Mathf.Sin(yawIni), -Mathf.Cos(yawIni));
		Vector2 dirObj = carFwd.Dot(dirVia) >= 0.0f ? dirVia : -dirVia;
		float yawAlineado = Mathf.Atan2(-dirObj.X, -dirObj.Y);

		float signo = distLat >= 0.0f ? 1.0f : -1.0f;
		float latAjustada = Mathf.Min(Mathf.Abs(distLat), maxLat);
		Vector2 cand = proj + derVia * (signo * latAjustada);

		if (ObbDentroDeCalzadaLibre(cand, yawAlineado, halfW, halfL, 0.08f, permitirEnPatioGasolinera: false))
		{
			posFinal = cand;
			yawFinal = yawAlineado;
			return true;
		}

		// Reintento ligeramente más hacia el centro de la calzada si rozó el brocal
		float latMenor = Mathf.Max(0.45f, maxLat - 0.22f);
		Vector2 cand2 = proj + derVia * (signo * latMenor);
		if (ObbDentroDeCalzadaLibre(cand2, yawAlineado, halfW, halfL, 0.08f, permitirEnPatioGasolinera: false))
		{
			posFinal = cand2;
			yawFinal = yawAlineado;
			return true;
		}

		return false;
	}

	public void RegistrarEdificioDerrumbado(EdificioRegistro reg)
	{
		EdificiosDerrumbados++;
		if (reg != null)
		{
			Vehiculos?.NotificarColapsoEdificioEnArea(
				new Vector3(reg.CentroXZ.X, reg.BaseY + 1.5f, reg.CentroXZ.Y),
				Mathf.Max(6.5f, Mathf.Sqrt(reg.Area))
			);
		}
	}

	/// <summary>
	/// Devuelve el edificio exacto en el punto de impacto de un raycast (base para HUD y destrucción en Fase 3).
	/// </summary>
	public EdificioRegistro BuscarEdificioEnPunto(Vector3 hitPos, Vector3 hitNormal)
	{
		// Empujamos ligeramente hacia adentro de la pared/techo para caer dentro de la huella 2D
		Vector3 pIn = hitPos - hitNormal * 0.25f;
		int cx = Mathf.FloorToInt(pIn.X / TamanoChunk);
		int cz = Mathf.FloorToInt(pIn.Z / TamanoChunk);

		// Revisar chunk actual y vecinos inmediatos por si el edificio cruza el borde de un chunk
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				var key = new Vector2I(cx + dx, cz + dz);
				if (!_chunksEdificios.TryGetValue(key, out var lista)) continue;

				foreach (var ed in lista)
				{
					if (ed.Destruido) continue;
					if (pIn.X < ed.MinX - 0.35f || pIn.X > ed.MaxX + 0.35f) continue;
					if (pIn.Z < ed.MinZ - 0.35f || pIn.Z > ed.MaxZ + 0.35f) continue;
					if (pIn.Y < ed.BaseY - 0.5f || pIn.Y > ed.TopY + 1.15f) continue;

					if (PuntoEnPoligonoXZ(pIn.X, pIn.Z, ed.Footprint))
					{
						return ed;
					}
				}
			}
		}
		return null;
	}

	private void IndexarCallesNombradas()
	{
		_callesGrid.Clear();
		foreach (var tramo in _callesNombradas)
		{
			var pts = tramo.Puntos;
			if (pts == null || pts.Length < 2) continue;
			for (int i = 0; i < pts.Length - 1; i++)
			{
				Vector2 a = pts[i];
				Vector2 b = pts[i + 1];
				int minCx = Mathf.FloorToInt(Mathf.Min(a.X, b.X) / CallesCellSize);
				int maxCx = Mathf.FloorToInt(Mathf.Max(a.X, b.X) / CallesCellSize);
				int minCz = Mathf.FloorToInt(Mathf.Min(a.Y, b.Y) / CallesCellSize);
				int maxCz = Mathf.FloorToInt(Mathf.Max(a.Y, b.Y) / CallesCellSize);
				for (int cx = minCx; cx <= maxCx; cx++)
				{
					for (int cz = minCz; cz <= maxCz; cz++)
					{
						var key = new Vector2I(cx, cz);
						if (!_callesGrid.TryGetValue(key, out var list))
						{
							list = new List<(string, Vector2, Vector2)>(8);
							_callesGrid[key] = list;
						}
						list.Add((tramo.Nombre, a, b));
					}
				}
			}
		}
	}

	/// <summary>
	/// Determina el nombre real del sector urbano de Maracay en la posición dada:
	/// - Residencias Coromoto: cuadrante delimitado por Prol. Rómulo Gallegos (calle atrás de Casa #70),
	///   Av. Ramón Narváez (hasta la Bomba), Av. Bolívar y Calle Colón (esquina de Casa #70).
	/// - La Coromoto: al Oeste de Calle Colón (Av. 101–107, Av. Los Jabillos, Porkis Burguer).
	/// - Sector El Tiuna: al Este de Av. Ramón Narváez, Sur del Parque (Transversales 1–3, Minas Grill, Don Divino).
	/// - Parque Santos Michelena: al Este de Av. Ramón Narváez (canchas y áreas verdes).
	/// - Estadios / Mercado Libre / Av. Ayacucho: extremo Este.
	/// </summary>
	public static string ObtenerSectorEnPosicion(Vector3 pos)
	{
		float x = pos.X;
		float z = pos.Z;

		// Polígono real de Residencias Coromoto:
		// NW (-176, -456) [Prol. Rómulo Gallegos x 1 cuadra atrás de Casa #70]
		// NE ( 352, -382) [Prol. Rómulo Gallegos x Av. Ramón Narváez]
		// SE ( 168,  476) [Av. Ramón Narváez x Av. Bolívar — Bomba E/S]
		// SW (-118,  422) [Calle Colón x Av. Bolívar]
		ReadOnlySpan<Vector2> polyResCoromoto = stackalloc Vector2[]
		{
			new Vector2(-176.0f, -456.0f),
			new Vector2( 352.0f, -382.0f),
			new Vector2( 168.0f,  476.0f),
			new Vector2(-118.0f,  422.0f),
		};
		bool enResCoromoto = false;
		for (int i = 0, j = polyResCoromoto.Length - 1; i < polyResCoromoto.Length; j = i++)
		{
			var a = polyResCoromoto[i];
			var b = polyResCoromoto[j];
			if (((a.Y > z) != (b.Y > z)) && (x < (b.X - a.X) * (z - a.Y) / ((b.Y - a.Y) + 1e-6f) + a.X))
			{
				enResCoromoto = !enResCoromoto;
			}
		}
		if (enResCoromoto) return "Residencias Coromoto";

		// Borde Este de Av. Ramón Narváez (interpolado en Z)
		float tZ = Mathf.Clamp((z - (-382.0f)) / (476.0f - (-382.0f)), 0.0f, 1.0f);
		float xNarvaez = Mathf.Lerp(352.0f, 168.0f, tZ);
		float xColon = Mathf.Lerp(-176.0f, -118.0f, tZ);

		if (x < xColon) return "La Coromoto";
		if (x >= 640.0f) return z < 110.0f ? "Estadios · Mercado Libre" : "Av. Ayacucho · Campo Elías";
		if (x >= xNarvaez)
		{
			if (z >= 250.0f) return "Sector El Tiuna";
			return "Parque Santos Michelena";
		}
		return "Residencias Coromoto";
	}

	/// <summary>
	/// Devuelve el nombre real de la calle más cercana a la posición actual del jugador (O(1) con hash espacial).
	/// </summary>
	public string ObtenerCalleCercana(Vector3 pos, float maxDist = 24.0f)
	{
		Vector2 p = new Vector2(pos.X, pos.Z);
		float mejorDistSq = maxDist * maxDist;
		string mejorNombre = "";

		if (_callesGrid.Count > 0)
		{
			int rango = Math.Max(1, Mathf.CeilToInt(maxDist / CallesCellSize));
			int cx0 = Mathf.FloorToInt(pos.X / CallesCellSize);
			int cz0 = Mathf.FloorToInt(pos.Z / CallesCellSize);
			for (int dx = -rango; dx <= rango; dx++)
			{
				for (int dz = -rango; dz <= rango; dz++)
				{
					if (!_callesGrid.TryGetValue(new Vector2I(cx0 + dx, cz0 + dz), out var segs)) continue;
					for (int i = 0; i < segs.Count; i++)
					{
						var s = segs[i];
						float dSq = DistanciaCuadradaSegmento(p, s.a, s.b);
						if (dSq < mejorDistSq)
						{
							mejorDistSq = dSq;
							mejorNombre = s.nombre;
						}
					}
				}
			}
			return mejorNombre;
		}

		foreach (var tramo in _callesNombradas)
		{
			var pts = tramo.Puntos;
			for (int i = 0; i < pts.Length - 1; i++)
			{
				float dSq = DistanciaCuadradaSegmento(p, pts[i], pts[i + 1]);
				if (dSq < mejorDistSq)
				{
					mejorDistSq = dSq;
					mejorNombre = tramo.Nombre;
				}
			}
		}
		return mejorNombre;
	}

	private void LimpiarGeometriaPrevia()
	{
		foreach (Node hijo in GetChildren())
		{
			if (hijo.Name != "WorldEnvironment" &&
				hijo.Name != "DirectionalLight3D" &&
				hijo.Name != "Jugador")
			{
				hijo.QueueFree();
			}
		}
	}

	private static StandardMaterial3D CrearMaterial(Color color, float roughness = 0.90f)
	{
		return new StandardMaterial3D
		{
			AlbedoColor = color,
			Roughness = roughness,
			Metallic = 0.0f
		};
	}

	private void ConstruirTerreno(TerrainData terreno)
	{
		if (terreno.Vertices == null || terreno.Indices == null || terreno.Indices.Count < 3) return;

		int vCount = terreno.Vertices.Count;
		_terrenoVerts = new Vector3[vCount];
		var terrenoCols = new Color[vCount];
		_terrenoGrid.Clear();
		bool tieneColores = terreno.Colors != null && terreno.Colors.Count == vCount;
		for (int i = 0; i < vCount; i++)
		{
			Vector3 v = ToVec3(terreno.Vertices[i]);
			Color colV = Colors.White;
			if (tieneColores)
			{
				var c = terreno.Colors[i];
				colV = new Color(c[0], c[1], c[2]);
				// Corregir parcela completa de césped de FETRARAGUA (borde sur de Calle Aragua hasta z=-238, entre Calle Colón y Calle Costanera)
				// Evita el faltante gris de concreto en la esquina noroeste bajo los árboles frente a Casa #70
				if (v.X >= -162.5f && v.X <= 4.0f && v.Z >= -374.0f && v.Z <= -234.0f)
				{
					float zCalleAragua = -372.5f + (v.X + 162.9f) * (14.2f / 160.2f);
					float xCalleColon = -162.9f + (v.Z + 372.5f) * (11.4f / 149.7f);
					float xCalleCostanera = -2.7f + (v.Z + 358.3f) * (6.4f / 75.0f);
					if (v.Z >= zCalleAragua + 1.5f && v.X >= xCalleColon + 1.5f && v.X <= xCalleCostanera - 1.5f)
					{
						colV = new Color(0.22f, 0.54f, 0.20f);
					}
				}
			}
			terrenoCols[i] = colV;
			_terrenoVerts[i] = v;
			var gKey = new Vector2I(Mathf.FloorToInt(v.X / TerrenoCellSize), Mathf.FloorToInt(v.Z / TerrenoCellSize));
			if (!_terrenoGrid.TryGetValue(gKey, out var gList))
			{
				gList = new List<Vector3>(16);
				_terrenoGrid[gKey] = gList;
			}
			gList.Add(v);
		}

		// Precalcular normales suaves globales antes de trocear por chunks (cero costuras de iluminación entre chunks!)
		var normalesTerreno = new Vector3[vCount];
		int triCount = terreno.Indices.Count / 3;
		for (int t = 0; t < triCount; t++)
		{
			int i0 = terreno.Indices[t * 3];
			int i1 = terreno.Indices[t * 3 + 1];
			int i2 = terreno.Indices[t * 3 + 2];
			Vector3 nTri = (_terrenoVerts[i2] - _terrenoVerts[i0]).Cross(_terrenoVerts[i1] - _terrenoVerts[i0]);
			normalesTerreno[i0] += nTri;
			normalesTerreno[i1] += nTri;
			normalesTerreno[i2] += nTri;
		}
		for (int i = 0; i < vCount; i++)
		{
			normalesTerreno[i] = normalesTerreno[i].LengthSquared() > 1e-6f ? normalesTerreno[i].Normalized() : Vector3.Up;
		}

		Material matTerreno;
		var shaderSuelo = ResourceLoader.Load<Shader>(_esMovil
			? "res://shaders/suelo_urbano_maracay_movil.gdshader"
			: "res://shaders/suelo_urbano_maracay.gdshader");
		if (shaderSuelo != null)
		{
			var sm = new ShaderMaterial { Shader = shaderSuelo };
			var texConc = ResourceLoader.Load<Texture2D>("res://texturas_pbr/acera_albedo.png");
			var texGrama = ResourceLoader.Load<Texture2D>("res://texturas_pbr/grama_albedo.png");
			if (texConc != null) sm.SetShaderParameter("tex_concreto", texConc);
			if (texGrama != null) sm.SetShaderParameter("tex_grama", texGrama);
			if (!_esMovil)
			{
				var normSuelo = ResourceLoader.Load<Texture2D>("res://texturas_pbr/suelo_normal.png");
				if (normSuelo != null) sm.SetShaderParameter("normal_tex", normSuelo);
			}
			sm.SetShaderParameter("modo_movil", _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual);
			matTerreno = sm;
		}
		else
		{
			matTerreno = new StandardMaterial3D
			{
				VertexColorUseAsAlbedo = true,
				Roughness = 0.96f,
				Metallic = 0.0f
			};
		}
		_materialTerreno = matTerreno;

		var body = new StaticBody3D { Name = "Terreno" };

		// Trocear visualmente el terreno en bloques de 256m para que frustum culling descarte ~80% de los 67,700 tris en móvil/integrada!
		const float terrenoChunkSz = 256.0f;
		var trisPorChunk = new Dictionary<Vector2I, List<int>>(48);
		for (int t = 0; t < triCount; t++)
		{
			int i0 = terreno.Indices[t * 3];
			int i1 = terreno.Indices[t * 3 + 1];
			int i2 = terreno.Indices[t * 3 + 2];
			Vector3 cTri = (_terrenoVerts[i0] + _terrenoVerts[i1] + _terrenoVerts[i2]) * (1.0f / 3.0f);
			var ck = new Vector2I(Mathf.FloorToInt(cTri.X / terrenoChunkSz), Mathf.FloorToInt(cTri.Z / terrenoChunkSz));
			if (!trisPorChunk.TryGetValue(ck, out var lst))
			{
				lst = new List<int>(2048);
				trisPorChunk[ck] = lst;
			}
			lst.Add(i0);
			lst.Add(i1);
			lst.Add(i2);
		}

		foreach (var kv in trisPorChunk)
		{
			var indicesC = kv.Value;
			if (indicesC.Count < 3) continue;
			var stC = new SurfaceTool();
			stC.Begin(Mesh.PrimitiveType.Triangles);
			var remap = new Dictionary<int, int>(indicesC.Count / 2);
			int nextV = 0;
			for (int k = 0; k < indicesC.Count; k++)
			{
				int gIdx = indicesC[k];
				if (!remap.TryGetValue(gIdx, out int locIdx))
				{
					locIdx = nextV++;
					remap[gIdx] = locIdx;
					if (tieneColores) stC.SetColor(terrenoCols[gIdx]);
					stC.SetNormal(normalesTerreno[gIdx]);
					stC.AddVertex(_terrenoVerts[gIdx]);
				}
				stC.AddIndex(locIdx);
			}
			ArrayMesh chunkTerMesh = stC.Commit();
			body.AddChild(new MeshInstance3D
			{
				Name = $"MallaTerreno_{kv.Key.X}_{kv.Key.Y}",
				Mesh = chunkTerMesh,
				MaterialOverride = matTerreno,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});

			// Colisión por chunk de 256m -> permite perforar/restaurar huecos reales de grietas y cráteres en <1ms!
			int nCarasC = indicesC.Count;
			var carasC = new Vector3[nCarasC];
			float cMinX = float.MaxValue, cMaxX = float.MinValue, cMinZ = float.MaxValue, cMaxZ = float.MinValue;
			for (int k = 0; k < nCarasC; k++)
			{
				Vector3 vp = _terrenoVerts[indicesC[k]];
				carasC[k] = vp;
				if (vp.X < cMinX) cMinX = vp.X;
				if (vp.X > cMaxX) cMaxX = vp.X;
				if (vp.Z < cMinZ) cMinZ = vp.Z;
				if (vp.Z > cMaxZ) cMaxZ = vp.Z;
			}
			var shapeC = new ConcavePolygonShape3D { BackfaceCollision = true };
			shapeC.SetFaces(carasC);
			var colC = new CollisionShape3D { Name = $"ColisionTerreno_{kv.Key.X}_{kv.Key.Y}", Shape = shapeC };
			body.AddChild(colC);
			_superficiesRecortables.Add(new SuperficieColisionRecortable
			{
				ColShape = colC,
				CarasOriginales = carasC,
				MinX = cMinX,
				MaxX = cMaxX,
				MinZ = cMinZ,
				MaxZ = cMaxZ
			});
		}

		AddChild(body);
		CuerposSuperficieSuelo.Add(body);
	}

	private static Material CrearMaterialCebraConCorte()
	{
		var sh = new Shader
		{
			Code = @"shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform float grieta_activa = 0.0;
uniform vec4 grieta_seg = vec4(0.0);
uniform float grieta_ancho = 0.0;
uniform float grieta_sin_zigzag = 0.0;
uniform vec4 crater_info = vec4(0.0);
varying vec2 v_wp;
void vertex() {
	v_wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}
void fragment() {
	if (grieta_activa > 0.5 && grieta_ancho > 0.12) {
		vec2 ab = grieta_seg.zw - grieta_seg.xy;
		float len_ab = max(length(ab), 0.01);
		vec2 dir_ab = ab / len_ab;
		vec2 rel = v_wp - grieta_seg.xy;
		float along = dot(rel, dir_ab);
		float t_seg = clamp(along / len_ab, 0.0, 1.0);
		vec2 perp = vec2(-dir_ab.y, dir_ab.x);
		float zig = (grieta_sin_zigzag > 0.5) ? 0.0 : (sin(along * 0.19) * 2.35 + sin(along * 0.53 + 1.4) * 0.95);
		vec2 closest = grieta_seg.xy + dir_ab * (t_seg * len_ab) + perp * zig;
		float d_g = length(v_wp - closest);
		float taper = sin(t_seg * 3.14159265);
		float half_w = (grieta_sin_zigzag > 0.5) ? (grieta_ancho * (0.86 + 0.14 * taper)) : (grieta_ancho * (0.28 + 0.72 * taper));
		if (d_g < half_w + 0.15) discard;
	}
	if (crater_info.z > 0.5) {
		vec2 dc = v_wp - crater_info.xy;
		float ang = atan(dc.y, dc.x);
		float r_c = crater_info.z + sin(ang * 7.0) * 1.45 + cos(ang * 13.0 + 0.9) * 0.75;
		if (length(dc) < r_c + 0.15) discard;
	}
	ALBEDO = vec3(0.90, 0.90, 0.88);
	ROUGHNESS = 0.84;
	METALLIC = 0.0;
}"
		};
		return new ShaderMaterial { Shader = sh };
	}

	public bool HayAberturaSueloActiva => (_aberturaGrietaActiva && _aberturaGrietaAncho > 0.45f) || (_aberturaCraterActiva && _aberturaCraterRadio > 0.8f);

	public bool EstaDentroDeAberturaSuelo(float x, float z, float margenExtra = 0.0f)
	{
		if (!HayAberturaSueloActiva) return false;
		Vector2 p = new Vector2(x, z);
		if (_aberturaGrietaActiva && _aberturaGrietaAncho > 0.45f)
		{
			Vector2 ab = _aberturaGrietaB - _aberturaGrietaA;
			float lenAb = Mathf.Max(ab.Length(), 0.01f);
			Vector2 dir = ab / lenAb;
			Vector2 rel = p - _aberturaGrietaA;
			float along = rel.Dot(dir);
			if (along >= -2.5f && along <= lenAb + 2.5f)
			{
				float tSeg = Mathf.Clamp(along / lenAb, 0.0f, 1.0f);
				Vector2 perp = new Vector2(-dir.Y, dir.X);
				float zig = _aberturaGrietaSinZigZag ? 0.0f : (Mathf.Sin(along * 0.19f) * 2.35f + Mathf.Sin(along * 0.53f + 1.4f) * 0.95f);
				Vector2 closest = _aberturaGrietaA + dir * (tSeg * lenAb) + perp * zig;
				float taper = Mathf.Sin(tSeg * Mathf.Pi);
				float halfW = _aberturaGrietaSinZigZag
					? _aberturaGrietaAncho * (0.86f + 0.14f * taper)
					: _aberturaGrietaAncho * (0.28f + 0.72f * taper);
				if (p.DistanceTo(closest) < Mathf.Max(0.35f, halfW + margenExtra))
					return true;
			}
		}
		if (_aberturaCraterActiva && _aberturaCraterRadio > 0.8f)
		{
			Vector2 dc = p - _aberturaCraterCentro;
			float ang = Mathf.Atan2(dc.Y, dc.X);
			float rC = _aberturaCraterRadio + Mathf.Sin(ang * 7.0f) * 1.45f + Mathf.Cos(ang * 13.0f + 0.9f) * 0.75f;
			if (dc.Length() < Mathf.Max(0.8f, rC + margenExtra))
				return true;
		}
		return false;
	}

	/// <summary>
	/// Recorta físicamente (o restaura) los triángulos de Jolt Physics de terreno, calles y aceras dentro
	/// de la grieta sísmica / cráter de meteorito para que jugador, motos, carros y civiles caigan y puedan bajar adentro.
	/// </summary>
	public void ActualizarColisionGrietaYCrater(
		bool grietaActiva, Vector2 grietaA, Vector2 grietaB, float grietaAncho, bool grietaSinZigZag,
		bool craterActivo, Vector2 craterCentroXZ, float craterRadio)
	{
		_aberturaGrietaActiva = grietaActiva && grietaAncho > 0.45f;
		_aberturaGrietaA = grietaA;
		_aberturaGrietaB = grietaB;
		_aberturaGrietaAncho = grietaAncho;
		_aberturaGrietaSinZigZag = grietaSinZigZag;
		_aberturaCraterActiva = craterActivo && craterRadio > 0.8f;
		_aberturaCraterCentro = craterCentroXZ;
		_aberturaCraterRadio = craterRadio;

		bool hayCorte = HayAberturaSueloActiva;

		// AABB combinado de la(s) abertura(s) para tocar ÚNICAMENTE los 1-2 chunks afectados (0ms en el resto!)
		float gMinX = float.MaxValue, gMaxX = float.MinValue, gMinZ = float.MaxValue, gMaxZ = float.MinValue;
		if (_aberturaGrietaActiva)
		{
			float padG = _aberturaGrietaAncho + 6.0f;
			gMinX = Mathf.Min(gMinX, Mathf.Min(grietaA.X, grietaB.X) - padG);
			gMaxX = Mathf.Max(gMaxX, Mathf.Max(grietaA.X, grietaB.X) + padG);
			gMinZ = Mathf.Min(gMinZ, Mathf.Min(grietaA.Y, grietaB.Y) - padG);
			gMaxZ = Mathf.Max(gMaxZ, Mathf.Max(grietaA.Y, grietaB.Y) + padG);
		}
		if (_aberturaCraterActiva)
		{
			float padC = craterRadio + 5.0f;
			gMinX = Mathf.Min(gMinX, craterCentroXZ.X - padC);
			gMaxX = Mathf.Max(gMaxX, craterCentroXZ.X + padC);
			gMinZ = Mathf.Min(gMinZ, craterCentroXZ.Y - padC);
			gMaxZ = Mathf.Max(gMaxZ, craterCentroXZ.Y + padC);
		}

		for (int i = 0; i < _superficiesRecortables.Count; i++)
		{
			var sup = _superficiesRecortables[i];
			if (sup.ColShape == null || !IsInstanceValid(sup.ColShape) || sup.CarasOriginales == null) continue;

			bool solapa = hayCorte && !(sup.MaxX < gMinX || sup.MinX > gMaxX || sup.MaxZ < gMinZ || sup.MinZ > gMaxZ);
			if (!solapa)
			{
				if (sup.EstaRecortada)
				{
					var shOrig = new ConcavePolygonShape3D { BackfaceCollision = true };
					shOrig.SetFaces(sup.CarasOriginales);
					sup.ColShape.Shape = shOrig;
					sup.EstaRecortada = false;
				}
				continue;
			}

			var filtradas = new List<Vector3>(sup.CarasOriginales.Length);
			void AgregarTriRecortado(Vector3 a, Vector3 b, Vector3 c, int nivel)
			{
				float tMinX = Mathf.Min(a.X, Mathf.Min(b.X, c.X));
				float tMaxX = Mathf.Max(a.X, Mathf.Max(b.X, c.X));
				float tMinZ = Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z));
				float tMaxZ = Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z));
				if (tMaxX < gMinX || tMinX > gMaxX || tMaxZ < gMinZ || tMinZ > gMaxZ)
				{
					filtradas.Add(a); filtradas.Add(b); filtradas.Add(c);
					return;
				}

				bool inA = EstaDentroDeAberturaSuelo(a.X, a.Z, -0.18f);
				bool inB = EstaDentroDeAberturaSuelo(b.X, b.Z, -0.18f);
				bool inC = EstaDentroDeAberturaSuelo(c.X, c.Z, -0.18f);
				Vector3 cen = (a + b + c) * (1.0f / 3.0f);
				bool inCen = EstaDentroDeAberturaSuelo(cen.X, cen.Z, -0.18f);

				if (inA && inB && inC && inCen) return; // Completamente dentro del hueco -> eliminar!

				float maxAristaSq = Mathf.Max((b - a).LengthSquared(), Mathf.Max((c - b).LengthSquared(), (a - c).LengthSquared()));
				bool enBorde = inA || inB || inC || inCen || (nivel == 0 && maxAristaSq > 36.0f);
				if (enBorde && nivel < 2 && maxAristaSq > 4.5f)
				{
					Vector3 ab = (a + b) * 0.5f;
					Vector3 bc = (b + c) * 0.5f;
					Vector3 ca = (c + a) * 0.5f;
					AgregarTriRecortado(a, ab, ca, nivel + 1);
					AgregarTriRecortado(ab, b, bc, nivel + 1);
					AgregarTriRecortado(ca, bc, c, nivel + 1);
					AgregarTriRecortado(ab, bc, ca, nivel + 1);
					return;
				}

				int dentroCnt = (inA ? 1 : 0) + (inB ? 1 : 0) + (inC ? 1 : 0);
				if (inCen || dentroCnt >= 2) return;

				filtradas.Add(a); filtradas.Add(b); filtradas.Add(c);
			}

			Vector3[] orig = sup.CarasOriginales;
			for (int t = 0; t + 2 < orig.Length; t += 3)
			{
				AgregarTriRecortado(orig[t], orig[t + 1], orig[t + 2], 0);
			}

			var shNuevo = new ConcavePolygonShape3D { BackfaceCollision = true };
			if (filtradas.Count >= 3)
			{
				shNuevo.SetFaces(filtradas.ToArray());
			}
			sup.ColShape.Shape = shNuevo;
			sup.EstaRecortada = true;
		}
	}

	private static Texture2D _texAsfPbr, _normAsfPbr, _texAceraPbr, _normAceraPbr;
	private static bool _pbrVialCargado = false;

	private static Material CrearMaterialAsfalto(int tipoVia, Color fallbackColor)
	{
		bool esMovilAsf = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		var shader = ResourceLoader.Load<Shader>(esMovilAsf
			? "res://shaders/asfalto_maracay_movil.gdshader"
			: "res://shaders/asfalto_maracay.gdshader");
		if (shader != null)
		{
			if (!_pbrVialCargado)
			{
				_pbrVialCargado = true;
				_texAsfPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/asfalto_albedo.png");
				_texAceraPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/acera_albedo.png");
				if (!esMovilAsf)
				{
					_normAsfPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/asfalto_normal.png");
					_normAceraPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/acera_normal.png");
				}
			}
			var mat = new ShaderMaterial { Shader = shader };
			mat.SetShaderParameter("tipo_via", tipoVia);
			bool esLigeroAsf = esMovilAsf || GestorGraficosMaracay.EsGpuIntegradaActual;
			mat.SetShaderParameter("modo_movil", esLigeroAsf);
			if (_texAsfPbr != null) mat.SetShaderParameter("tex_asfalto", _texAsfPbr);
			if (_texAceraPbr != null) mat.SetShaderParameter("tex_acera", _texAceraPbr);
			if (!esMovilAsf)
			{
				if (_normAsfPbr != null) mat.SetShaderParameter("normal_tex", _normAsfPbr);
				if (_normAceraPbr != null) mat.SetShaderParameter("norm_acera", _normAceraPbr);
			}
			return mat;
		}
		return CrearMaterial(fallbackColor, 0.92f);
	}

	private static Texture2D _texFrisoPbr, _normFrisoPbr, _texTejaPbr, _normTejaPbr;
	private static Texture2D _texZincPbr, _normZincPbr, _texPlatPbr, _normPlatPbr;
	private static bool _pbrFachadaCargado = false;

	public static void AsignarTexturasPbrFachada(ShaderMaterial sm)
	{
		if (sm == null) return;
		bool esMovilFach = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		if (!_pbrFachadaCargado)
		{
			_pbrFachadaCargado = true;
			_texFrisoPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/fachada_friso_albedo.png");
			_texTejaPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_teja_albedo.png");
			_texZincPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_zinc_albedo.png");
			_texPlatPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_platabanda_albedo.png");
			if (!esMovilFach)
			{
				_normFrisoPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/fachada_normal.png");
				_normTejaPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_teja_normal.png");
				_normZincPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_zinc_normal.png");
				_normPlatPbr = ResourceLoader.Load<Texture2D>("res://texturas_pbr/techo_platabanda_normal.png");
			}
		}
		if (_texFrisoPbr != null) sm.SetShaderParameter("tex_friso", _texFrisoPbr);
		if (_texTejaPbr != null) sm.SetShaderParameter("tex_teja", _texTejaPbr);
		if (_texZincPbr != null) sm.SetShaderParameter("tex_zinc", _texZincPbr);
		if (_texPlatPbr != null) sm.SetShaderParameter("tex_platabanda", _texPlatPbr);
		if (!esMovilFach)
		{
			if (_normFrisoPbr != null) sm.SetShaderParameter("normal_tex", _normFrisoPbr);
			if (_normTejaPbr != null) sm.SetShaderParameter("norm_teja", _normTejaPbr);
			if (_normZincPbr != null) sm.SetShaderParameter("norm_zinc", _normZincPbr);
			if (_normPlatPbr != null) sm.SetShaderParameter("norm_platabanda", _normPlatPbr);
		}
	}

	public struct TechoInclinadoInfo
	{
		public bool EsInclinado;
		public bool DosAguas;
		public Vector2 Centro;
		public Vector2 UDir;     // Eje de cumbrera (largo principal del techo)
		public Vector2 VDir;     // Eje de caída de agua (perpendicular a la cumbrera)
		public float RoofAng;    // Ángulo de UDir en [0, PI)
		public float StyleSeed;
		public float MinV;
		public float MaxV;
		public float MidV;
		public float SpanV;
		public float Rise;       // Elevación adicional sobre ed.TopY en la cumbrera (0.45..1.85m)
		public float DirSign;    // Para 1 agua: +1 sube hacia +VDir, -1 sube hacia -VDir
		public float BaseTopY;
		public float EaveOut;    // Proyección de alero en bordes libres (0.24..0.32m)
		public float SlopeTan;   // Pendiente = dy / dv
		public float CosPitch;

		public float AlturaEn(Vector2 p)
		{
			if (!EsInclinado) return BaseTopY;
			float lv = (p - Centro).Dot(VDir);
			if (DosAguas)
			{
				float half = Mathf.Max(0.45f, SpanV * 0.5f);
				float t = 1.0f - Mathf.Abs(lv - MidV) / half;
				return BaseTopY + Rise * t;
			}
			else
			{
				float t = (lv - MinV) / Mathf.Max(0.55f, SpanV);
				if (DirSign < 0.0f) t = 1.0f - t;
				return BaseTopY + Rise * t;
			}
		}

		public Vector3 NormalEnLado(bool ladoA)
		{
			if (!EsInclinado) return Vector3.Up;
			bool subeConV = DosAguas ? ladoA : (DirSign > 0.0f);
			float s = subeConV ? -SlopeTan : SlopeTan;
			return new Vector3(VDir.X * s, 1.0f, VDir.Y * s).Normalized();
		}

		public Vector2 UvEnLado(Vector2 p, bool ladoA)
		{
			Vector2 d = p - Centro;
			float lu = d.Dot(UDir);
			float lv = d.Dot(VDir);
			if (!EsInclinado) return new Vector2(lu, lv);
			float vSurf;
			if (DosAguas)
			{
				// UV.y crece cuesta abajo en ambas aguas (solapes de teja siempre caen hacia afuera)
				vSurf = ladoA ? (MidV - lv) : (lv - MidV);
			}
			else
			{
				vSurf = (DirSign > 0.0f) ? (MaxV - lv) : (lv - MinV);
			}
			return new Vector2(lu, vSurf / Mathf.Max(0.75f, CosPitch));
		}
	}

	public static float ObtenerAlturaParapeto(EdificioRegistro ed)
	{
		if (ed == null) return 0.0f;
		if (TieneTechoInclinado(ed)) return 0.0f;
		if (ed.Clase == "muro_perimetral") return 0.08f;
		return (ed.Pisos >= 2 || ed.RoofStyle == 0) ? 0.92f : 0.28f;
	}

	public static float ObtenerAlturaFiloBordeTecho(EdificioRegistro ed, Vector2 puntoBordeXZ)
	{
		if (ed == null) return 0.0f;
		var info = CalcularTechoInclinado(ed);
		if (info.EsInclinado) return info.AlturaEn(puntoBordeXZ);
		return ed.TopY + ObtenerAlturaParapeto(ed);
	}

	/// <summary>
	/// Oclusión analítica 3D exacta contra muros exteriores, parapetos (0.92m) y techos de TODOS los edificios
	/// reales del mapa (funciona a cualquier distancia aunque el chunk Jolt lejano esté descargado en GPU integrada/móvil!).
	/// </summary>
	public bool RayoBloqueadoPorEdificio(Vector3 origen, Vector3 destino, out Vector3 puntoImpacto)
	{
		puntoImpacto = destino;
		Vector3 delta = destino - origen;
		float lenSq = delta.LengthSquared();
		if (lenSq < 0.01f) return false;

		float minX = Mathf.Min(origen.X, destino.X) - 1.5f;
		float maxX = Mathf.Max(origen.X, destino.X) + 1.5f;
		float minZ = Mathf.Min(origen.Z, destino.Z) - 1.5f;
		float maxZ = Mathf.Max(origen.Z, destino.Z) + 1.5f;
		float minY = Mathf.Min(origen.Y, destino.Y);
		float maxY = Mathf.Max(origen.Y, destino.Y);

		int minCx = Mathf.FloorToInt(minX / TamanoChunk);
		int maxCx = Mathf.FloorToInt(maxX / TamanoChunk);
		int minCz = Mathf.FloorToInt(minZ / TamanoChunk);
		int maxCz = Mathf.FloorToInt(maxZ / TamanoChunk);

		Vector2 oXZ = new Vector2(origen.X, origen.Z);
		Vector2 dXZ = new Vector2(delta.X, delta.Z);
		float bestT = 2.0f;

		for (int cx = minCx; cx <= maxCx; cx++)
		{
			for (int cz = minCz; cz <= maxCz; cz++)
			{
				if (!_chunksEdificios.TryGetValue(new Vector2I(cx, cz), out var lista)) continue;
				for (int bi = 0; bi < lista.Count; bi++)
				{
					var ed = lista[bi];
					if (ed == null || ed.Destruido || ed.Footprint == null || ed.Footprint.Length < 3) continue;
					if (ed.MaxX < minX || ed.MinX > maxX || ed.MaxZ < minZ || ed.MinZ > maxZ) continue;

					var ti = CalcularTechoInclinado(ed);
					float topMax = ti.EsInclinado ? (ed.TopY + ti.Rise + 0.15f) : (ed.TopY + ObtenerAlturaParapeto(ed) + 0.04f);
					if (minY > topMax || maxY < ed.BaseY - 0.5f) continue;

					// 1. Intersección exacta contra cada muro exterior + parapeto del polígono Footprint
					var fp = ed.Footprint;
					for (int ei = 0; ei < fp.Length; ei++)
					{
						Vector2 a = fp[ei];
						Vector2 e = fp[(ei + 1) % fp.Length] - a;
						float denom = dXZ.X * e.Y - dXZ.Y * e.X;
						if (Mathf.Abs(denom) < 1e-6f) continue;
						Vector2 ao = a - oXZ;
						float t = (ao.X * e.Y - ao.Y * e.X) / denom;
						if (t <= 0.008f || t >= 0.992f || t >= bestT) continue;
						float u = (ao.X * dXZ.Y - ao.Y * dXZ.X) / denom;
						if (u < -0.005f || u > 1.005f) continue;

						float yHit = origen.Y + delta.Y * t;
						Vector2 pHitXZ = oXZ + dXZ * t;
						float yMuroTop = ti.EsInclinado ? (ti.AlturaEn(pHitXZ) + 0.08f) : topMax;
						if (yHit >= ed.BaseY - 0.5f && yHit <= yMuroTop)
						{
							bestT = t;
						}
					}

					// 2. Intersección contra la losa horizontal del techo (evita rayos atravesando una azotea desde abajo/arriba)
					if (Mathf.Abs(delta.Y) > 0.01f)
					{
						float tTecho = (ed.TopY - origen.Y) / delta.Y;
						if (tTecho > 0.008f && tTecho < 0.992f && tTecho < bestT)
						{
							Vector2 pRoof = oXZ + dXZ * tTecho;
							if (pRoof.X >= ed.MinX && pRoof.X <= ed.MaxX && pRoof.Y >= ed.MinZ && pRoof.Y <= ed.MaxZ &&
								EdificioInterior.PuntoEnPoligono(pRoof, fp))
							{
								bestT = tTecho;
							}
						}
					}
					else if (ti.EsInclinado)
					{
						// Muestreo en techo inclinado para rayos casi horizontales que rozan una cumbrera
						for (int si = 1; si <= 3; si++)
						{
							float tS = si * 0.25f;
							if (tS >= bestT) break;
							Vector2 pS = oXZ + dXZ * tS;
							if (pS.X < ed.MinX || pS.X > ed.MaxX || pS.Y < ed.MinZ || pS.Y > ed.MaxZ) continue;
							if (!EdificioInterior.PuntoEnPoligono(pS, fp)) continue;
							float yS = origen.Y + delta.Y * tS;
							if (yS <= ti.AlturaEn(pS) + 0.08f && yS >= ed.BaseY - 0.5f)
							{
								bestT = tS;
								break;
							}
						}
					}
				}
			}
		}

		if (bestT < 1.0f)
		{
			puntoImpacto = origen + delta * bestT;
			return true;
		}
		return false;
	}

	public static bool TieneTechoInclinado(EdificioRegistro ed)
	{
		if (ed == null || ed.Footprint == null || ed.Footprint.Length < 3) return false;
		if (ed.Clase == "muro_perimetral") return false;
		if (ed.Id == 1) return false; // Casa #70 mantiene su azotea plana accesible con escalera
		if (ed.Pisos > 2) return false;
		if (ed.RoofStyle != 1 && ed.RoofStyle != 2) return false; // Solo teja criolla (1) y zinc (2)
		return ed.Area >= 12.0f && ed.Area <= 420.0f;
	}

	public static void CalcularOrientacionTecho(EdificioRegistro ed, out float roofAng, out float styleSeed)
	{
		var info = CalcularTechoInclinado(ed);
		roofAng = info.RoofAng;
		styleSeed = info.StyleSeed;
	}

	public static TechoInclinadoInfo CalcularTechoInclinado(EdificioRegistro ed)
	{
		float styleSeed = ((ed.Id * 73 + ed.ColorIdx * 19) % 100) / 100.0f;
		float roofAng = 0.0f;
		var fp = ed.Footprint;
		if (fp != null && fp.Length >= 2)
		{
			float bestLenSq = -1.0f;
			Vector2 bestDir = new Vector2(1.0f, 0.0f);
			for (int i = 0; i < fp.Length; i++)
			{
				Vector2 e = fp[(i + 1) % fp.Length] - fp[i];
				float lsq = e.LengthSquared();
				if (lsq > bestLenSq)
				{
					bestLenSq = lsq;
					bestDir = e;
				}
			}
			if (bestLenSq > 1e-4f)
			{
				roofAng = Mathf.Atan2(bestDir.Y, bestDir.X);
				if (roofAng < 0.0f) roofAng += Mathf.Pi;
				if (roofAng >= Mathf.Pi) roofAng -= Mathf.Pi;
			}
		}

		bool esInclinado = TieneTechoInclinado(ed);
		Vector2 uDir = new Vector2(Mathf.Cos(roofAng), Mathf.Sin(roofAng));
		Vector2 vDir = new Vector2(-uDir.Y, uDir.X);

		// Proyectar huella en marco local (u = largo, v = ancho)
		float minU = float.MaxValue, maxU = float.MinValue;
		float minV = float.MaxValue, maxV = float.MinValue;
		if (fp != null && fp.Length >= 3)
		{
			for (int i = 0; i < fp.Length; i++)
			{
				Vector2 d = fp[i] - ed.CentroXZ;
				float lu = d.Dot(uDir);
				float lv = d.Dot(vDir);
				if (lu < minU) minU = lu;
				if (lu > maxU) maxU = lu;
				if (lv < minV) minV = lv;
				if (lv > maxV) maxV = lv;
			}
		}
		else
		{
			minU = -3.0f; maxU = 3.0f; minV = -3.0f; maxV = 3.0f;
		}

		float spanU = Mathf.Max(0.6f, maxU - minU);
		float spanV = Mathf.Max(0.6f, maxV - minV);

		// Asegurar que la cumbrera corra a lo largo del eje más largo (o alternar 90° en casas casi cuadradas / techos planos)
		bool casiCuadrada = (Mathf.Min(spanU, spanV) / Mathf.Max(spanU, spanV)) > 0.80f;
		if ((esInclinado && spanV > spanU * 1.05f) || ((!esInclinado || casiCuadrada) && (ed.Id % 3) == 0))
		{
			roofAng += Mathf.Pi * 0.5f;
			if (roofAng >= Mathf.Pi) roofAng -= Mathf.Pi;
			uDir = new Vector2(Mathf.Cos(roofAng), Mathf.Sin(roofAng));
			vDir = new Vector2(-uDir.Y, uDir.X);
			minV = float.MaxValue; maxV = float.MinValue;
			if (fp != null)
			{
				for (int i = 0; i < fp.Length; i++)
				{
					float lv = (fp[i] - ed.CentroXZ).Dot(vDir);
					if (lv < minV) minV = lv;
					if (lv > maxV) maxV = lv;
				}
			}
			spanV = Mathf.Max(0.6f, maxV - minV);
		}

		float midV = (minV + maxV) * 0.5f;
		if (!esInclinado)
		{
			return new TechoInclinadoInfo
			{
				EsInclinado = false,
				DosAguas = false,
				Centro = ed.CentroXZ,
				UDir = uDir,
				VDir = vDir,
				RoofAng = roofAng,
				StyleSeed = styleSeed,
				MinV = minV,
				MaxV = maxV,
				MidV = midV,
				SpanV = spanV,
				Rise = 0.0f,
				DirSign = 1.0f,
				BaseTopY = ed.TopY,
				EaveOut = 0.0f,
				SlopeTan = 0.0f,
				CosPitch = 1.0f
			};
		}

		bool esTeja = (ed.RoofStyle == 1);
		// ~72% de teja y ~45% de zinc con ancho >= 4.2m van a 2 aguas; el resto a 1 agua (muy criollo en Maracay!)
		int hMod = Mathf.PosMod(ed.Id * 31 + ed.ColorIdx * 7, 100);
		bool dosAguas = (spanV >= 4.2f) && (esTeja ? (hMod < 72) : (hMod < 45));
		float dirSign = ((ed.Id & 1) == 0) ? 1.0f : -1.0f;

		float rise;
		float slopeTan;
		if (dosAguas)
		{
			float halfSpan = Mathf.Max(1.0f, spanV * 0.5f);
			float targetSlope = esTeja
				? Mathf.Lerp(0.26f, 0.34f, styleSeed)
				: Mathf.Lerp(0.16f, 0.22f, styleSeed);
			rise = Mathf.Clamp(halfSpan * targetSlope, esTeja ? 0.68f : 0.44f, esTeja ? 1.75f : 1.18f);
			slopeTan = rise / halfSpan;
		}
		else
		{
			float targetSlope = esTeja
				? Mathf.Lerp(0.18f, 0.24f, styleSeed)
				: Mathf.Lerp(0.12f, 0.18f, styleSeed);
			rise = Mathf.Clamp(spanV * targetSlope, esTeja ? 0.55f : 0.42f, esTeja ? 1.42f : 1.05f);
			slopeTan = rise / Mathf.Max(1.0f, spanV);
		}

		return new TechoInclinadoInfo
		{
			EsInclinado = true,
			DosAguas = dosAguas,
			Centro = ed.CentroXZ,
			UDir = uDir,
			VDir = vDir,
			RoofAng = roofAng,
			StyleSeed = styleSeed,
			MinV = minV,
			MaxV = maxV,
			MidV = midV,
			SpanV = spanV,
			Rise = rise,
			DirSign = dirSign,
			BaseTopY = ed.TopY,
			EaveOut = esTeja ? 0.30f : 0.24f,
			SlopeTan = slopeTan,
			CosPitch = 1.0f / Mathf.Sqrt(1.0f + slopeTan * slopeTan)
		};
	}

	private static void EmitirTrianguloArriba(
		SurfaceTool st, List<Vector3> col,
		Vector3 v0, Vector3 v1, Vector3 v2,
		Vector3 normal, Color c0, Color c1, Color c2,
		Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv2Canal)
	{
		// Garantizar winding CW mirando desde +Y ((v1-v0) x_2d (v2-v0) > 0) para 0 caras invertidas
		float cross2d = (v1.X - v0.X) * (v2.Z - v0.Z) - (v1.Z - v0.Z) * (v2.X - v0.X);
		if (Mathf.Abs(cross2d) < 1e-6f) return;
		if (cross2d < 0.0f)
		{
			(v1, v2) = (v2, v1);
			(c1, c2) = (c2, c1);
			(uv1, uv2) = (uv2, uv1);
		}
		st.SetNormal(normal); st.SetColor(c0); st.SetUV(uv0); st.SetUV2(uv2Canal); st.AddVertex(v0);
		st.SetNormal(normal); st.SetColor(c1); st.SetUV(uv1); st.SetUV2(uv2Canal); st.AddVertex(v1);
		st.SetNormal(normal); st.SetColor(c2); st.SetUV(uv2); st.SetUV2(uv2Canal); st.AddVertex(v2);
		if (col != null)
		{
			col.Add(v0); col.Add(v1); col.Add(v2);
		}
	}

	private static List<(Vector2 pt, float ao)> RecortarPoligonoContraCumbrera(
		List<(Vector2 pt, float ao)> poly, Vector2 centro, Vector2 vDir, float midV, bool mantenerMenorIgual)
	{
		var res = new List<(Vector2 pt, float ao)>(poly.Count + 2);
		if (poly.Count == 0) return res;

		float Eval(Vector2 p) => (p - centro).Dot(vDir) - midV;
		bool Inside(float d) => mantenerMenorIgual ? (d <= 1e-4f) : (d >= -1e-4f);

		var prev = poly[poly.Count - 1];
		float dPrev = Eval(prev.pt);
		bool inPrev = Inside(dPrev);

		for (int i = 0; i < poly.Count; i++)
		{
			var curr = poly[i];
			float dCurr = Eval(curr.pt);
			bool inCurr = Inside(dCurr);

			if (inCurr)
			{
				if (!inPrev)
				{
					float denom = dCurr - dPrev;
					float t = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp(-dPrev / denom, 0.0f, 1.0f) : 0.5f;
					res.Add((prev.pt.Lerp(curr.pt, t), Mathf.Lerp(prev.ao, curr.ao, t)));
				}
				res.Add(curr);
			}
			else if (inPrev)
			{
				float denom = dCurr - dPrev;
				float t = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp(-dPrev / denom, 0.0f, 1.0f) : 0.5f;
				res.Add((prev.pt.Lerp(curr.pt, t), Mathf.Lerp(prev.ao, curr.ao, t)));
			}

			prev = curr;
			dPrev = dCurr;
			inPrev = inCurr;
		}
		return res;
	}

	/// <summary>
	/// Emite un techo inclinado completo (1 agua o 2 aguas con corte exacto en la cumbrera + caballete 3D).
	/// Compartido por Mundo (chunks estáticos) y EdificioInterior (casas hidratadas) para 0 pop visual.
	/// </summary>
	public static void EmitirTechoInclinado(
		SurfaceTool st, List<Vector3> carasColision,
		EdificioRegistro ed, TechoInclinadoInfo info, Color roofCol, float[] roofAo)
	{
		var fp = ed.Footprint;
		var rt = ed.RoofTris;
		Vector2 roofUv2 = new Vector2(info.StyleSeed, info.RoofAng + 1.0f);
		var triTmp = new List<(Vector2 pt, float ao)>(3);
		var ridgeSegs = info.DosAguas ? new List<(Vector2 a, Vector2 b)>() : null;

		for (int i = 0; i + 2 < rt.Length; i += 3)
		{
			int i0 = rt[i], i1 = rt[i + 1], i2 = rt[i + 2];
			Vector2 p0 = fp[i0], p1 = fp[i1], p2 = fp[i2];
			float ao0 = roofAo != null ? roofAo[i0] : 1.0f;
			float ao1 = roofAo != null ? roofAo[i1] : 1.0f;
			float ao2 = roofAo != null ? roofAo[i2] : 1.0f;

			if (!info.DosAguas)
			{
				Vector3 n1 = info.NormalEnLado(true);
				Vector3 v0 = new Vector3(p0.X, info.AlturaEn(p0), p0.Y);
				Vector3 v1 = new Vector3(p1.X, info.AlturaEn(p1), p1.Y);
				Vector3 v2 = new Vector3(p2.X, info.AlturaEn(p2), p2.Y);
				EmitirTrianguloArriba(st, carasColision, v0, v1, v2, n1,
					new Color(roofCol.R, roofCol.G, roofCol.B, ao0),
					new Color(roofCol.R, roofCol.G, roofCol.B, ao1),
					new Color(roofCol.R, roofCol.G, roofCol.B, ao2),
					info.UvEnLado(p0, true), info.UvEnLado(p1, true), info.UvEnLado(p2, true), roofUv2);
			}
			else
			{
				triTmp.Clear();
				triTmp.Add((p0, ao0));
				triTmp.Add((p1, ao1));
				triTmp.Add((p2, ao2));

				var ladoA = RecortarPoligonoContraCumbrera(triTmp, info.Centro, info.VDir, info.MidV, true);
				var ladoB = RecortarPoligonoContraCumbrera(triTmp, info.Centro, info.VDir, info.MidV, false);

				if (ladoA.Count >= 3)
				{
					Vector3 nA = info.NormalEnLado(true);
					for (int k = 1; k + 1 < ladoA.Count; k++)
					{
						var a = ladoA[0]; var b = ladoA[k]; var c = ladoA[k + 1];
						EmitirTrianguloArriba(st, carasColision,
							new Vector3(a.pt.X, info.AlturaEn(a.pt), a.pt.Y),
							new Vector3(b.pt.X, info.AlturaEn(b.pt), b.pt.Y),
							new Vector3(c.pt.X, info.AlturaEn(c.pt), c.pt.Y),
							nA,
							new Color(roofCol.R, roofCol.G, roofCol.B, a.ao),
							new Color(roofCol.R, roofCol.G, roofCol.B, b.ao),
							new Color(roofCol.R, roofCol.G, roofCol.B, c.ao),
							info.UvEnLado(a.pt, true), info.UvEnLado(b.pt, true), info.UvEnLado(c.pt, true), roofUv2);
					}
					// Detectar segmento de cumbrera para emitir caballete 3D
					for (int k = 0; k < ladoA.Count; k++)
					{
						var pa = ladoA[k].pt;
						var pb = ladoA[(k + 1) % ladoA.Count].pt;
						if (Mathf.Abs((pa - info.Centro).Dot(info.VDir) - info.MidV) < 0.03f &&
							Mathf.Abs((pb - info.Centro).Dot(info.VDir) - info.MidV) < 0.03f &&
							pa.DistanceSquaredTo(pb) > 0.06f)
						{
							ridgeSegs.Add((pa, pb));
						}
					}
				}

				if (ladoB.Count >= 3)
				{
					Vector3 nB = info.NormalEnLado(false);
					for (int k = 1; k + 1 < ladoB.Count; k++)
					{
						var a = ladoB[0]; var b = ladoB[k]; var c = ladoB[k + 1];
						EmitirTrianguloArriba(st, carasColision,
							new Vector3(a.pt.X, info.AlturaEn(a.pt), a.pt.Y),
							new Vector3(b.pt.X, info.AlturaEn(b.pt), b.pt.Y),
							new Vector3(c.pt.X, info.AlturaEn(c.pt), c.pt.Y),
							nB,
							new Color(roofCol.R, roofCol.G, roofCol.B, a.ao),
							new Color(roofCol.R, roofCol.G, roofCol.B, b.ao),
							new Color(roofCol.R, roofCol.G, roofCol.B, c.ao),
							info.UvEnLado(a.pt, false), info.UvEnLado(b.pt, false), info.UvEnLado(c.pt, false), roofUv2);
					}
				}
			}
		}

		// Caballete / cumbrera 3D sobre la línea pico de techos a 2 aguas
		if (ridgeSegs != null && ridgeSegs.Count > 0)
		{
			float capHalfW = (ed.RoofStyle == 1) ? 0.16f : 0.13f;
			float capPeakY = info.BaseTopY + info.Rise + 0.075f;
			float capEdgeY = info.BaseTopY + info.Rise - capHalfW * info.SlopeTan + 0.01f;
			Color capCol = (ed.RoofStyle == 1)
				? new Color(roofCol.R * 0.88f, roofCol.G * 0.84f, roofCol.B * 0.80f, 1.0f)
				: new Color(Mathf.Min(1.0f, roofCol.R * 1.05f), Mathf.Min(1.0f, roofCol.G * 1.05f), Mathf.Min(1.0f, roofCol.B * 1.06f), 1.0f);
			Vector3 nCapA = new Vector3(-info.VDir.X * 0.38f, 0.92f, -info.VDir.Y * 0.38f).Normalized();
			Vector3 nCapB = new Vector3(info.VDir.X * 0.38f, 0.92f, info.VDir.Y * 0.38f).Normalized();

			foreach (var (ra, rb) in ridgeSegs)
			{
				Vector2 aMinus = ra - info.VDir * capHalfW;
				Vector2 bMinus = rb - info.VDir * capHalfW;
				Vector2 aPlus = ra + info.VDir * capHalfW;
				Vector2 bPlus = rb + info.VDir * capHalfW;

				Vector3 pA = new Vector3(ra.X, capPeakY, ra.Y);
				Vector3 pB = new Vector3(rb.X, capPeakY, rb.Y);
				Vector3 eAm = new Vector3(aMinus.X, capEdgeY, aMinus.Y);
				Vector3 eBm = new Vector3(bMinus.X, capEdgeY, bMinus.Y);
				Vector3 eAp = new Vector3(aPlus.X, capEdgeY, aPlus.Y);
				Vector3 eBp = new Vector3(bPlus.X, capEdgeY, bPlus.Y);

				EmitirTrianguloArriba(st, null, eAm, pA, pB, nCapA, capCol, capCol, capCol,
					info.UvEnLado(aMinus, true), info.UvEnLado(ra, true), info.UvEnLado(rb, true), roofUv2);
				EmitirTrianguloArriba(st, null, eAm, pB, eBm, nCapA, capCol, capCol, capCol,
					info.UvEnLado(aMinus, true), info.UvEnLado(rb, true), info.UvEnLado(bMinus, true), roofUv2);

				EmitirTrianguloArriba(st, null, pA, eAp, eBp, nCapB, capCol, capCol, capCol,
					info.UvEnLado(ra, false), info.UvEnLado(aPlus, false), info.UvEnLado(bPlus, false), roofUv2);
				EmitirTrianguloArriba(st, null, pA, eBp, pB, nCapB, capCol, capCol, capCol,
					info.UvEnLado(ra, false), info.UvEnLado(bPlus, false), info.UvEnLado(rb, false), roofUv2);
			}
		}
	}

	/// <summary>
	/// Emite los hastiales triangulares (cerramiento hermético entre ed.TopY y el techo inclinado)
	/// y los aleros con cenefa y sofito sombreado en bordes libres (nunca invadiendo casas vecinas).
	/// </summary>
	public static void EmitirHastialYAleroBorde(
		SurfaceTool st, List<Vector3> carasColision,
		TechoInclinadoInfo info, Vector2 p0, Vector2 p1, Vector3 normal,
		Color colHastial, Color colCenefa, Color roofCol, float floorTop, float altoPiso,
		bool conAlero)
	{
		float d0 = (p0 - info.Centro).Dot(info.VDir) - info.MidV;
		float d1 = (p1 - info.Centro).Dot(info.VDir) - info.MidV;

		void EmitirTramo(Vector2 a, Vector2 b, bool ladoA)
		{
			float len = a.DistanceTo(b);
			if (len < 0.04f) return;

			float ya = info.AlturaEn(a);
			float yb = info.AlturaEn(b);
			float baseTop = info.BaseTopY;

			// 1. Hastial (pared de cierre desde baseTop hasta ya/yb con friso limpio sin ventanas falsas)
			if (ya > baseTop + 0.02f || yb > baseTop + 0.02f)
			{
				float yTopA = Mathf.Max(baseTop, ya);
				float yTopB = Mathf.Max(baseTop, yb);
				Vector3 ba = new Vector3(a.X, baseTop, a.Y);
				Vector3 bb = new Vector3(b.X, baseTop, b.Y);
				Vector3 ta = new Vector3(a.X, yTopA, a.Y);
				Vector3 tb = new Vector3(b.X, yTopB, b.Y);
				Vector2 uv2Blind = new Vector2(info.StyleSeed, -Mathf.Max(2.0f, len));
				float fa = floorTop + (yTopA - baseTop) / Mathf.Max(2.2f, altoPiso);
				float fb = floorTop + (yTopB - baseTop) / Mathf.Max(2.2f, altoPiso);

				if (yTopA > baseTop + 0.01f)
				{
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(len, fb)); st.SetUV2(uv2Blind); st.AddVertex(tb);
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(0.0f, fa)); st.SetUV2(uv2Blind); st.AddVertex(ta);
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(0.0f, floorTop)); st.SetUV2(uv2Blind); st.AddVertex(ba);
					carasColision?.Add(tb); carasColision?.Add(ta); carasColision?.Add(ba);
				}
				if (yTopB > baseTop + 0.01f)
				{
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(len, fb)); st.SetUV2(uv2Blind); st.AddVertex(tb);
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(0.0f, floorTop)); st.SetUV2(uv2Blind); st.AddVertex(ba);
					st.SetNormal(normal); st.SetColor(colHastial); st.SetUV(new Vector2(len, floorTop)); st.SetUV2(uv2Blind); st.AddVertex(bb);
					carasColision?.Add(tb); carasColision?.Add(ba); carasColision?.Add(bb);
				}
			}

			// 2. Alero volado (solo en bordes abiertos hacia calle o patio)
			if (conAlero && info.EaveOut > 0.05f)
			{
				Vector2 outXZ = new Vector2(normal.X, normal.Z);
				float oLen = outXZ.Length();
				if (oLen < 1e-4f) return;
				outXZ /= oLen;

				Vector2 ea = a + outXZ * info.EaveOut;
				Vector2 eb = b + outXZ * info.EaveOut;
				float yea = info.AlturaEn(ea);
				float yeb = info.AlturaEn(eb);
				const float grosor = 0.095f;

				Vector3 va = new Vector3(a.X, ya, a.Y);
				Vector3 vb = new Vector3(b.X, yb, b.Y);
				Vector3 vea = new Vector3(ea.X, yea, ea.Y);
				Vector3 veb = new Vector3(eb.X, yeb, eb.Y);

				Vector3 nTop = info.NormalEnLado(ladoA);
				Vector2 roofUv2 = new Vector2(info.StyleSeed, info.RoofAng + 1.0f);
				Color cRoof = new Color(roofCol.R, roofCol.G, roofCol.B, 1.0f);

				// Cara superior del alero (teja o zinc siguiendo la misma caída)
				EmitirTrianguloArriba(st, null, va, vea, veb, nTop, cRoof, cRoof, cRoof,
					info.UvEnLado(a, ladoA), info.UvEnLado(ea, ladoA), info.UvEnLado(eb, ladoA), roofUv2);
				EmitirTrianguloArriba(st, null, va, veb, vb, nTop, cRoof, cRoof, cRoof,
					info.UvEnLado(a, ladoA), info.UvEnLado(eb, ladoA), info.UvEnLado(b, ladoA), roofUv2);

				// Cenefa frontal vertical (0.095m de canto limpio)
				Vector3 veaBot = new Vector3(ea.X, yea - grosor, ea.Y);
				Vector3 vebBot = new Vector3(eb.X, yeb - grosor, eb.Y);
				Vector2 uvCen = new Vector2(0.1f, 1.95f);
				Vector2 uv2Cen = new Vector2(info.StyleSeed, -4.0f);
				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(veb);
				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vea);
				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(veaBot);

				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(veb);
				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(veaBot);
				st.SetNormal(normal); st.SetColor(colCenefa); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vebBot);

				// Sofito inferior sombreado (normal mirando hacia abajo -> rama 1B del shader)
				Vector3 vaBot = new Vector3(a.X, ya - grosor, a.Y);
				Vector3 vbBot = new Vector3(b.X, yb - grosor, b.Y);
				Vector3 nBot = -nTop;
				Color cSof = new Color(colCenefa.R, colCenefa.G, colCenefa.B, 0.72f);
				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vaBot);
				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vebBot);
				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(veaBot);

				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vaBot);
				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vbBot);
				st.SetNormal(nBot); st.SetColor(cSof); st.SetUV(uvCen); st.SetUV2(uv2Cen); st.AddVertex(vebBot);
			}
		}

		// Si el borde cruza la cumbrera en un techo a 2 aguas, dividir exactamente en el vértice pico del hastial!
		if (info.DosAguas && ((d0 < -0.02f && d1 > 0.02f) || (d0 > 0.02f && d1 < -0.02f)))
		{
			float t = Mathf.Clamp(-d0 / (d1 - d0), 0.01f, 0.99f);
			Vector2 pMid = p0.Lerp(p1, t);
			EmitirTramo(p0, pMid, d0 <= 0.0f);
			EmitirTramo(pMid, p1, d1 <= 0.0f);
		}
		else
		{
			bool ladoA = !info.DosAguas || ((d0 + d1) * 0.5f <= 0.0f);
			EmitirTramo(p0, p1, ladoA);
		}
	}

	private void ConstruirCapaEstatica(string nombre, SimpleMeshData data, Material material, bool conColision)
	{
		if (data == null || data.Vertices == null || data.Indices == null || data.Indices.Count < 3) return;

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		bool tieneUvs = data.Uvs != null && data.Uvs.Count == data.Vertices.Count;
		for (int i = 0; i < data.Vertices.Count; i++)
		{
			if (tieneUvs)
			{
				st.SetUV(new Vector2(data.Uvs[i][0], data.Uvs[i][1]));
			}
			st.AddVertex(ToVec3(data.Vertices[i]));
		}
		foreach (int idx in data.Indices)
		{
			st.AddIndex(idx);
		}
		st.GenerateNormals();
		ArrayMesh mesh = st.Commit();

		if (conColision)
		{
			var body = new StaticBody3D { Name = nombre };
			bool esSuperficieVial = nombre.StartsWith("Calles_", StringComparison.OrdinalIgnoreCase) || nombre == "Veredas";
			if (esSuperficieVial)
			{
				body.SetMeta("is_road_surface", true);
				CuerposSuperficieSuelo.Add(body);
			}
			else if (nombre.StartsWith("Quebradas", StringComparison.OrdinalIgnoreCase))
			{
				CuerposSuperficieSuelo.Add(body);
			}
			body.AddChild(new MeshInstance3D
			{
				Name = "Mesh",
				Mesh = mesh,
				MaterialOverride = material,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});

			if (esSuperficieVial)
			{
				// Trocear colisión vial en bloques de 256m para perforar grietas/cráteres físicos en <1ms
				const float vialChunkSz = 256.0f;
				var carasPorChunk = new Dictionary<Vector2I, List<Vector3>>(32);
				for (int i = 0; i + 2 < data.Indices.Count; i += 3)
				{
					Vector3 v0 = ToVec3(data.Vertices[data.Indices[i]]);
					Vector3 v1 = ToVec3(data.Vertices[data.Indices[i + 1]]);
					Vector3 v2 = ToVec3(data.Vertices[data.Indices[i + 2]]);
					Vector3 cTri = (v0 + v1 + v2) * (1.0f / 3.0f);
					var ck = new Vector2I(Mathf.FloorToInt(cTri.X / vialChunkSz), Mathf.FloorToInt(cTri.Z / vialChunkSz));
					if (!carasPorChunk.TryGetValue(ck, out var lst))
					{
						lst = new List<Vector3>(512);
						carasPorChunk[ck] = lst;
					}
					lst.Add(v0); lst.Add(v1); lst.Add(v2);
				}
				foreach (var kv in carasPorChunk)
				{
					var carasArr = kv.Value.ToArray();
					float cMinX = float.MaxValue, cMaxX = float.MinValue, cMinZ = float.MaxValue, cMaxZ = float.MinValue;
					for (int k = 0; k < carasArr.Length; k++)
					{
						Vector3 vp = carasArr[k];
						if (vp.X < cMinX) cMinX = vp.X;
						if (vp.X > cMaxX) cMaxX = vp.X;
						if (vp.Z < cMinZ) cMinZ = vp.Z;
						if (vp.Z > cMaxZ) cMaxZ = vp.Z;
					}
					var shapeC = new ConcavePolygonShape3D { BackfaceCollision = true };
					shapeC.SetFaces(carasArr);
					var colC = new CollisionShape3D { Name = $"Col_{kv.Key.X}_{kv.Key.Y}", Shape = shapeC };
					body.AddChild(colC);
					_superficiesRecortables.Add(new SuperficieColisionRecortable
					{
						ColShape = colC,
						CarasOriginales = carasArr,
						MinX = cMinX,
						MaxX = cMaxX,
						MinZ = cMinZ,
						MaxZ = cMaxZ
					});
				}
			}
			else
			{
				var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
				shape.SetFaces(ExtraerCarasColision(data.Vertices, data.Indices));
				body.AddChild(new CollisionShape3D { Name = "Collision", Shape = shape });
			}
			AddChild(body);
		}
		else
		{
			AddChild(new MeshInstance3D
			{
				Name = nombre,
				Mesh = mesh,
				MaterialOverride = material,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
	}

	private void ConstruirBordeZonaCero(List<float[]> borderPts)
	{
		var im = new ImmediateMesh();
		im.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
		for (int i = 0; i < borderPts.Count; i++)
		{
			im.SurfaceAddVertex(ToVec3(borderPts[i]));
		}
		im.SurfaceAddVertex(ToVec3(borderPts[0]));
		im.SurfaceEnd();

		var mat = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.18f, 0.18f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		AddChild(new MeshInstance3D
		{
			Name = "Perimetro_ZonaCero",
			Mesh = im,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
	}

	private void ConstruirEdificiosPorChunks(List<BuildingDto> edificios)
	{
		_chunksEdificios.Clear();
		_nodosChunks.Clear();
		TotalEdificios = 0;
		TotalChunks = 0;

		if (edificios == null || edificios.Count == 0) return;

		_contenedorChunks = new Node3D { Name = "Edificios_Chunks" };
		AddChild(_contenedorChunks);

		var shaderFachada = ResourceLoader.Load<Shader>(_esMovil
			? "res://shaders/fachada_maracay_movil.gdshader"
			: "res://shaders/fachada_maracay.gdshader");
		if (shaderFachada != null)
		{
			bool esLigeroMat = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile") || GestorGraficosMaracay.EsGpuIntegradaActual;
			var sm = new ShaderMaterial { Shader = shaderFachada };
			sm.SetShaderParameter("es_destructible", false);
			sm.SetShaderParameter("albedo_tint", Colors.White);
			sm.SetShaderParameter("modo_movil", esLigeroMat);
			AsignarTexturasPbrFachada(sm);
			_matEdificios = sm;
		}
		else
		{
			_matEdificios = new StandardMaterial3D
			{
				VertexColorUseAsAlbedo = true,
				Roughness = 0.90f,
				Metallic = 0.0f
			};
		}

		// Pre-escanear IDs duplicados en sector_maracay.json: conservar el ID original en el edificio canónico
		// (con nombre, Casa #70, Minas Grill, Torre Central 16P o el de mayor altura/área) y asignar IDs únicos
		// >= 10000 a los duplicados para que NINGÚN edificio bloquee la destrucción o el interior de otro!
		int maxIdJson = 0;
		var mejorPorId = new Dictionary<int, (BuildingDto dto, double score)>(edificios.Count);
		foreach (var d in edificios)
		{
			if (d.Fp == null || d.Fp.Count < 3 || d.RoofTris == null || d.RoofTris.Count < 3) continue;
			if (d.Id > maxIdJson) maxIdJson = d.Id;
			double sc = (!string.IsNullOrWhiteSpace(d.Name) ? 1_000_000.0 : 0.0)
				+ Math.Max(1, d.Floors) * 10_000.0 + d.Area;
			if (!mejorPorId.TryGetValue(d.Id, out var prev) || sc > prev.score)
			{
				mejorPorId[d.Id] = (d, sc);
			}
		}
		int siguienteIdUnico = Math.Max(10000, maxIdJson + 1);
		int duplicadosResueltos = 0;

		int filtradosFalsos = 0;
		foreach (var dto in edificios)
		{
			if (dto.Fp == null || dto.Fp.Count < 3 || dto.RoofTris == null || dto.RoofTris.Count < 3) continue;

			var fp = new Vector2[dto.Fp.Count];
			for (int i = 0; i < dto.Fp.Count; i++)
			{
				fp[i] = new Vector2(dto.Fp[i][0], dto.Fp[i][1]);
			}

			// Conservar TODOS los edificios reales y muros perimetrales soldados por soldar_casas_maracay.py (v3).
			// Descartar únicamente geometrías genuinamente degeneradas (< 0.08 m² en muros o < 4.0 m² en edificios)
			// para jamás excavar huecos ni grietas fantasmas en medio de las manzanas ya soldadas.
			bool esMuroDto = string.Equals(dto.BClass, "muro_perimetral", StringComparison.OrdinalIgnoreCase);
			float areaMinimaValida = esMuroDto ? 0.08f : 4.0f;
			if (dto.Id != 1 && string.IsNullOrWhiteSpace(dto.Name) && dto.Area < areaMinimaValida)
			{
				filtradosFalsos++;
				continue;
			}

			int idAsignado = dto.Id;
			if (mejorPorId.TryGetValue(dto.Id, out var canon) && !ReferenceEquals(canon.dto, dto))
			{
				idAsignado = siguienteIdUnico++;
				duplicadosResueltos++;
			}
			else if (_registroPorId.ContainsKey(idAsignado))
			{
				idAsignado = siguienteIdUnico++;
				duplicadosResueltos++;
			}

			// Calcular cimiento profundo (minGroundFp) y cota máxima real del terreno bajo TODA la huella (maxGroundFp)
			// para garantizar 0 edificios flotando en pendientes y 0 intrusiones de terreno a mitad del piso interior!
			float minGroundFp = ObtenerAlturaSuelo(dto.Cx, dto.Cz);
			float maxGroundFp = minGroundFp;
			for (int i = 0; i < fp.Length; i++)
			{
				float yg = ObtenerAlturaSuelo(fp[i].X, fp[i].Y);
				if (yg < minGroundFp) minGroundFp = yg;
				if (yg > maxGroundFp) maxGroundFp = yg;
				Vector2 midEdge = (fp[i] + fp[(i + 1) % fp.Length]) * 0.5f;
				float ym = ObtenerAlturaSuelo(midEdge.X, midEdge.Y);
				if (ym < minGroundFp) minGroundFp = ym;
				if (ym > maxGroundFp) maxGroundFp = ym;
			}
			float baseYCimentada = Mathf.Min(dto.BaseY, minGroundFp - 2.4f);

			Vector2I chunkKey = (dto.Chunk != null && dto.Chunk.Length >= 2)
				? new Vector2I(dto.Chunk[0], dto.Chunk[1])
				: new Vector2I(Mathf.FloorToInt(dto.Cx / TamanoChunk), Mathf.FloorToInt(dto.Cz / TamanoChunk));

			float minX = dto.Aabb != null && dto.Aabb.Length >= 4 ? dto.Aabb[0] : dto.Cx - 5.0f;
			float minZ = dto.Aabb != null && dto.Aabb.Length >= 4 ? dto.Aabb[1] : dto.Cz - 5.0f;
			float maxX = dto.Aabb != null && dto.Aabb.Length >= 4 ? dto.Aabb[2] : dto.Cx + 5.0f;
			float maxZ = dto.Aabb != null && dto.Aabb.Length >= 4 ? dto.Aabb[3] : dto.Cz + 5.0f;

			// Muestreo interior 3x3 dentro del polígono para edificios grandes sobre laderas (evita lomas brotando por la sala!)
			if (!esMuroDto && (maxX - minX) > 10.0f && (maxZ - minZ) > 10.0f)
			{
				for (int gx = 1; gx <= 3; gx++)
				{
					float sx = Mathf.Lerp(minX, maxX, gx * 0.25f);
					for (int gz = 1; gz <= 3; gz++)
					{
						float sz = Mathf.Lerp(minZ, maxZ, gz * 0.25f);
						if (EdificioInterior.PuntoEnPoligono(new Vector2(sx, sz), fp))
						{
							float yi = ObtenerAlturaSuelo(sx, sz);
							if (yi < minGroundFp) minGroundFp = yi;
							if (yi > maxGroundFp) maxGroundFp = yi;
						}
					}
				}
				baseYCimentada = Mathf.Min(baseYCimentada, minGroundFp - 2.4f);
			}

			int pisosReg = Math.Max(1, dto.Floors);
			float topYAjustada = dto.TopY;
			float altoAjustado = dto.Height;
			// Si el terreno en pendiente sube por encima del piso teórico (topY - height), elevar suavemente el techo
			// manteniendo la altura libre completa por piso para que NINGÚN interior quede medio enterrado!
			if (!esMuroDto && dto.Id != 517 && dto.Id != 519 && dto.Id != 521 && dto.Id != 4)
			{
				float pisoMinNecesario = maxGroundFp + 0.18f;
				float topMinNecesario = pisoMinNecesario + Mathf.Max(2.85f, pisosReg * 2.80f);
				if (topYAjustada < topMinNecesario)
				{
					topYAjustada = topMinNecesario;
					altoAjustado = Mathf.Max(altoAjustado, topYAjustada - maxGroundFp);
				}
			}

			var reg = new EdificioRegistro
			{
				Id = idAsignado,
				Nombre = dto.Name ?? "",
				Clase = dto.BClass ?? "residential",
				CentroXZ = new Vector2(dto.Cx, dto.Cz),
				BaseY = baseYCimentada,
				MaxGroundY = maxGroundFp,
				TopY = topYAjustada,
				Alto = altoAjustado,
				Pisos = pisosReg,
				Area = dto.Area,
				ColorIdx = dto.ColorIdx,
				RoofStyle = dto.RoofStyle ?? (dto.Id * 3 + Math.Max(1, dto.Floors)) % 4,
				Chunk = chunkKey,
				MinX = minX,
				MinZ = minZ,
				MaxX = maxX,
				MaxZ = maxZ,
				Footprint = fp,
				RoofTris = dto.RoofTris.ToArray(),
				BlindEdges = (dto.BlindEdges != null && dto.BlindEdges.Count > 0) ? new HashSet<int>(dto.BlindEdges) : null,
				Destruido = false
			};

			if (!_chunksEdificios.TryGetValue(chunkKey, out var lista))
			{
				lista = new List<EdificioRegistro>();
				_chunksEdificios[chunkKey] = lista;
			}
			lista.Add(reg);
			_registroPorId[reg.Id] = reg;
			if (!string.IsNullOrWhiteSpace(reg.Nombre))
			{
				_edificiosNombrados.Add(reg);
			}
			TotalEdificios++;
		}
		if (filtradosFalsos > 0 || duplicadosResueltos > 0)
		{
			TelemetriaLive.Info("MUNDO", $"Estructuras reales={TotalEdificios} | filtradas={filtradosFalsos} | IDs duplicados resueltos={duplicadosResueltos} (100% únicos)");
		}

		bool esHeadless = DisplayServer.GetName() == "headless";
		foreach (var kv in _chunksEdificios)
		{
			if (esHeadless)
			{
				ReconstruirChunk(kv.Key, construirColisionInmediata: true);
			}
			else
			{
				// Registrar AABB liviano del chunk sin construir todavía su malla/BVH: solo se construyen al instante los chunks
				// alrededor del spawn real (al final de _Ready) y el resto bajo demanda al acercarse -> ahorra ~5-7s de carga en Android!
				var listaCh = kv.Value;
				float cMinX = float.MaxValue, cMaxX = float.MinValue, cMinZ = float.MaxValue, cMaxZ = float.MinValue;
				for (int idxEd = 0; idxEd < listaCh.Count; idxEd++)
				{
					var edB = listaCh[idxEd];
					if (edB.Destruido || edB.InteriorActivo) continue;
					if (edB.MinX < cMinX) cMinX = edB.MinX;
					if (edB.MaxX > cMaxX) cMaxX = edB.MaxX;
					if (edB.MinZ < cMinZ) cMinZ = edB.MinZ;
					if (edB.MaxZ > cMaxZ) cMaxZ = edB.MaxZ;
				}
				if (cMinX > cMaxX)
				{
					cMinX = kv.Key.X * TamanoChunk; cMaxX = cMinX + TamanoChunk;
					cMinZ = kv.Key.Y * TamanoChunk; cMaxZ = cMinZ + TamanoChunk;
				}
				_estadosChunks[kv.Key] = new ChunkEstado
				{
					MinX = cMinX,
					MaxX = cMaxX,
					MinZ = cMinZ,
					MaxZ = cMaxZ,
					Construido = false,
					ColisionConstruida = false,
					VisibleActivo = false,
					ColisionActiva = false
				};
			}
		}
		TotalChunks = _chunksEdificios.Count;
		if (esHeadless) ActualizarCullingChunks(forzar: true);
	}

	private void InvalidarCacheAoVecindario(Vector2I chunkKey)
	{
		if (_esMovil) return;
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (_chunksEdificios.TryGetValue(new Vector2I(chunkKey.X + dx, chunkKey.Y + dz), out var lVec))
				{
					foreach (var v in lVec) v.AoCacheValido = false;
				}
			}
		}
	}

	/// <summary>
	/// Construye (o reconstruye tras destruir un edificio en Fase 3) un chunk de 128m en 1 solo draw call.
	/// </summary>
	public void ReconstruirChunk(Vector2I chunkKey, bool construirColisionInmediata = true)
	{
		if (_nodosChunks.TryGetValue(chunkKey, out var viejo) && GodotObject.IsInstanceValid(viejo))
		{
			viejo.GetParent()?.RemoveChild(viejo);
			viejo.QueueFree();
			_nodosChunks.Remove(chunkKey);
		}
		_estadosChunks.Remove(chunkKey);

		if (!_chunksEdificios.TryGetValue(chunkKey, out var lista) || lista.Count == 0) return;

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		var carasColision = new List<Vector3>(lista.Count * 36);

		// Solo construir lista de vecinos 3x3 si algún edificio del chunk aún necesita calcular su caché AO
		List<EdificioRegistro> vecinosAo = null;
		bool requiereCalculoAo = false;
		foreach (var ed in lista)
		{
			if (!ed.Destruido && !ed.InteriorActivo && !ed.AoCacheValido)
			{
				requiereCalculoAo = true;
				break;
			}
		}
		if (requiereCalculoAo)
		{
			vecinosAo = new List<EdificioRegistro>(lista.Count * 2);
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (_chunksEdificios.TryGetValue(new Vector2I(chunkKey.X + dx, chunkKey.Y + dz), out var lVec))
					{
						foreach (var v in lVec)
						{
							if (!v.Destruido) vecinosAo.Add(v);
						}
					}
				}
			}
		}

		Vector3 sunDir = new Vector3(0.45f, 0.72f, 0.52f).Normalized();

		foreach (var ed in lista)
		{
			if (ed.Destruido) continue;

			if (ed.InteriorActivo) continue; // Lo reemplaza su interior navegable (EdificioInterior)

			Color wallBase = PaletaParedes[Mathf.PosMod(ed.ColorIdx, PaletaParedes.Length)];
			Color roofCol = PaletaTechos[Mathf.PosMod(ed.RoofStyle, PaletaTechos.Length)];

			// Destacar hitos emblemáticos del sector con un tinte ligeramente más luminoso
			if (!string.IsNullOrEmpty(ed.Nombre))
			{
				wallBase = new Color(Mathf.Min(1.0f, wallBase.R + 0.08f), Mathf.Min(1.0f, wallBase.G + 0.08f), Mathf.Min(1.0f, wallBase.B + 0.08f));
			}

			var fp = ed.Footprint;
			int n = fp.Length;

			EdificioInterior.CalcularCotasPisos(ed, out float pisoBaseY, out float altoPiso, out _);
			float floorBot = (ed.BaseY - pisoBaseY) / altoPiso;
			float floorTop = ed.Pisos;
			TechoInclinadoInfo techoInfo = CalcularTechoInclinado(ed);
			float roofAng = techoInfo.RoofAng;
			float styleSeed = techoInfo.StyleSeed;
			float cosR = Mathf.Cos(roofAng);
			float sinR = Mathf.Sin(roofAng);

			bool esMuroPerimetral = ed.Clase == "muro_perimetral";
			bool esInclinado = techoInfo.EsInclinado;
			// Murete / parapeto arquitectónico solo en azoteas planas (platabandas y torres); altura 0.92m coherente con EdificioInterior para cobertura real cuerpo a tierra!
			float parapetH = esInclinado ? 0.0f : (esMuroPerimetral ? 0.08f : ((ed.Pisos >= 2 || ed.RoofStyle == 0) ? 0.92f : 0.28f));
			float wallTopY = ed.TopY + parapetH;
			Color corniceCol = new Color(
				Mathf.Min(1.0f, wallBase.R * 0.94f + 0.12f),
				Mathf.Min(1.0f, wallBase.G * 0.94f + 0.12f),
				Mathf.Min(1.0f, wallBase.B * 0.94f + 0.11f)
			);

			bool calcularAoEd = !ed.AoCacheValido || ed.CacheAoMuros == null || ed.CacheAoMuros.Length != n || ed.CacheAoTecho == null || ed.CacheAoTecho.Length != n;
			if (calcularAoEd)
			{
				ed.CacheAoMuros = new float[n];
				ed.CacheConAlero = new bool[n];
				ed.CacheAoTecho = new float[n];
			}

			// 1. Paredes exteriores (CW visto desde afuera) con sombreado direccional + AO geométrico horneado en COLOR.a
			for (int i = 0; i < n; i++)
			{
				Vector2 p0 = fp[i];
				Vector2 p1 = fp[(i + 1) % n];
				float wallLen = p0.DistanceTo(p1);
				if (wallLen < 0.05f) continue;

				Vector3 b0 = new Vector3(p0.X, ed.BaseY, p0.Y);
				Vector3 b1 = new Vector3(p1.X, ed.BaseY, p1.Y);
				Vector3 t0 = new Vector3(p0.X, ed.TopY, p0.Y);
				Vector3 t1 = new Vector3(p1.X, ed.TopY, p1.Y);

				Vector3 normal = (b0 - t1).Cross(t0 - t1);
				if (normal.LengthSquared() < 1e-8f) continue;
				normal = normal.Normalized();

				// Micro-contraste solar horneado por orientación de fachada
				float sunAmt = Mathf.Clamp(normal.Dot(sunDir) * 0.5f + 0.5f, 0.0f, 1.0f);
				float dirShade = Mathf.Lerp(0.84f, 1.05f, sunAmt);

				// AO geométrico cacheado según proximidad de muros vecinos (patios, callejones, medianeras)
				Vector2 midXZ = (p0 + p1) * 0.5f;
				Vector2 outXZ = new Vector2(normal.X, normal.Z);
				float aoEntorno;
				if (_esMovil)
				{
					aoEntorno = 0.90f;
					if (calcularAoEd) ed.CacheAoMuros[i] = aoEntorno;
				}
				else if (calcularAoEd)
				{
					aoEntorno = CalcularAoMuroExterior(ed, midXZ, outXZ, vecinosAo);
					ed.CacheAoMuros[i] = aoEntorno;
				}
				else
				{
					aoEntorno = ed.CacheAoMuros[i];
				}
				float aoBot = Mathf.Clamp(aoEntorno * 0.88f, 0.62f, 0.96f);
				float aoTop = Mathf.Clamp(Mathf.Lerp(aoEntorno, 1.0f, 0.58f), 0.62f, 1.0f);

				Color wallTop = new Color(
					Mathf.Min(1.0f, wallBase.R * dirShade),
					Mathf.Min(1.0f, wallBase.G * dirShade),
					Mathf.Min(1.0f, wallBase.B * dirShade),
					aoTop
				);
				Color wallBot = new Color(wallTop.R * 0.90f, wallTop.G * 0.90f, wallTop.B * 0.90f, aoBot);

				bool esMedianera = esMuroPerimetral || (ed.BlindEdges != null && ed.BlindEdges.Contains(i));
				Vector2 uv2 = new Vector2(styleSeed, esMedianera ? -wallLen : wallLen);
				Vector2 uvT0 = new Vector2(0.0f, floorTop);
				Vector2 uvT1 = new Vector2(wallLen, floorTop);
				Vector2 uvB0 = new Vector2(0.0f, floorBot);
				Vector2 uvB1 = new Vector2(wallLen, floorBot);

				// Cuerpo principal de fachada (b0..t0..t1..b1)
				st.SetNormal(normal); st.SetColor(wallTop); st.SetUV(uvT1); st.SetUV2(uv2); st.AddVertex(t1);
				st.SetNormal(normal); st.SetColor(wallTop); st.SetUV(uvT0); st.SetUV2(uv2); st.AddVertex(t0);
				st.SetNormal(normal); st.SetColor(wallBot); st.SetUV(uvB0); st.SetUV2(uv2); st.AddVertex(b0);

				st.SetNormal(normal); st.SetColor(wallTop); st.SetUV(uvT1); st.SetUV2(uv2); st.AddVertex(t1);
				st.SetNormal(normal); st.SetColor(wallBot); st.SetUV(uvB0); st.SetUV2(uv2); st.AddVertex(b0);
				st.SetNormal(normal); st.SetColor(wallBot); st.SetUV(uvB1); st.SetUV2(uv2); st.AddVertex(b1);

				Color cParapet = new Color(
					Mathf.Min(1.0f, corniceCol.R * dirShade),
					Mathf.Min(1.0f, corniceCol.G * dirShade),
					Mathf.Min(1.0f, corniceCol.B * dirShade),
					1.0f
				);

				if (esInclinado)
				{
					bool conAlero;
					if (_esMovil)
					{
						conAlero = !esMedianera;
						if (calcularAoEd) ed.CacheConAlero[i] = conAlero;
					}
					else if (calcularAoEd)
					{
						conAlero = !esMedianera && !HayVecinoCercaDeBordeLista(ed, midXZ, outXZ, 0.72f, vecinosAo);
						ed.CacheConAlero[i] = conAlero;
					}
					else
					{
						conAlero = ed.CacheConAlero[i];
					}
					EmitirHastialYAleroBorde(st, carasColision, techoInfo, p0, p1, normal, wallTop, cParapet, roofCol, floorTop, altoPiso, conAlero);
					carasColision.Add(t1); carasColision.Add(t0); carasColision.Add(b0);
					carasColision.Add(t1); carasColision.Add(b0); carasColision.Add(b1);
				}
				else
				{
					// Banda superior de parapeto / cornisa (t0..p0..p1..t1) + cara interior visible desde el aire
					Vector3 pt0 = new Vector3(p0.X, wallTopY, p0.Y);
					Vector3 pt1 = new Vector3(p1.X, wallTopY, p1.Y);
					Color cParapetIn = new Color(corniceCol.R * 0.64f, corniceCol.G * 0.64f, corniceCol.B * 0.64f, 0.78f);

					Vector2 uvParapet = new Vector2(0.05f, 1.95f);
					Vector2 uv2Parapet = new Vector2(0.0f, 1.0f);

					// Exterior del parapeto (cornisa limpia sin ventanas ni zócalo oscuro)
					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt1);
					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt0);
					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t0);

					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt1);
					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t0);
					st.SetNormal(normal); st.SetColor(cParapet); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t1);

					// Cara interior del parapeto (se ve espectacular en modo Dron!)
					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt0);
					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt1);
					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t1);

					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(pt0);
					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t1);
					st.SetNormal(-normal); st.SetColor(cParapetIn); st.SetUV(uvParapet); st.SetUV2(uv2Parapet); st.AddVertex(t0);

					carasColision.Add(pt1); carasColision.Add(pt0); carasColision.Add(b0);
					carasColision.Add(pt1); carasColision.Add(b0); carasColision.Add(b1);
				}
			}

			// 2. Techo PBR triangulado: inclinado a 1/2 aguas con cumbrera 3D para teja/zinc, o platabanda plana
			float[] roofAo = ed.CacheAoTecho;
			if (calcularAoEd)
			{
				for (int i = 0; i < n; i++)
				{
					roofAo[i] = _esMovil ? 0.92f : CalcularAoVerticeTecho(ed, fp[i], vecinosAo);
				}
				ed.AoCacheValido = true;
			}

			if (esInclinado)
			{
				EmitirTechoInclinado(st, carasColision, ed, techoInfo, roofCol, roofAo);
			}
			else
			{
				Vector2 roofUv2 = new Vector2(styleSeed, roofAng + 1.0f);
				var rt = ed.RoofTris;
				for (int i = 0; i + 2 < rt.Length; i += 3)
				{
					int i0 = rt[i], i1 = rt[i + 1], i2 = rt[i + 2];
					Vector2 p0 = fp[i0];
					Vector2 p1 = fp[i1];
					Vector2 p2 = fp[i2];

					Vector3 v0 = new Vector3(p0.X, ed.TopY, p0.Y);
					Vector3 v1 = new Vector3(p1.X, ed.TopY, p1.Y);
					Vector3 v2 = new Vector3(p2.X, ed.TopY, p2.Y);

					Vector2 uv0 = new Vector2((p0.X - ed.CentroXZ.X) * cosR + (p0.Y - ed.CentroXZ.Y) * sinR, -(p0.X - ed.CentroXZ.X) * sinR + (p0.Y - ed.CentroXZ.Y) * cosR);
					Vector2 uv1 = new Vector2((p1.X - ed.CentroXZ.X) * cosR + (p1.Y - ed.CentroXZ.Y) * sinR, -(p1.X - ed.CentroXZ.X) * sinR + (p1.Y - ed.CentroXZ.Y) * cosR);
					Vector2 uv2 = new Vector2((p2.X - ed.CentroXZ.X) * cosR + (p2.Y - ed.CentroXZ.Y) * sinR, -(p2.X - ed.CentroXZ.X) * sinR + (p2.Y - ed.CentroXZ.Y) * cosR);

					Color c0 = new Color(roofCol.R, roofCol.G, roofCol.B, roofAo[i0]);
					Color c1 = new Color(roofCol.R, roofCol.G, roofCol.B, roofAo[i1]);
					Color c2 = new Color(roofCol.R, roofCol.G, roofCol.B, roofAo[i2]);

					st.SetNormal(Vector3.Up); st.SetColor(c0); st.SetUV(uv0); st.SetUV2(roofUv2); st.AddVertex(v0);
					st.SetNormal(Vector3.Up); st.SetColor(c1); st.SetUV(uv1); st.SetUV2(roofUv2); st.AddVertex(v1);
					st.SetNormal(Vector3.Up); st.SetColor(c2); st.SetUV(uv2); st.SetUV2(roofUv2); st.AddVertex(v2);

					carasColision.Add(v0); carasColision.Add(v1); carasColision.Add(v2);
				}
			}
		}

		if (carasColision.Count < 3) return;

		ArrayMesh chunkMesh = st.Commit();

		float cMinX = float.MaxValue, cMaxX = float.MinValue, cMinZ = float.MaxValue, cMaxZ = float.MinValue;
		for (int idxEd = 0; idxEd < lista.Count; idxEd++)
		{
			var edB = lista[idxEd];
			if (edB.Destruido || edB.InteriorActivo) continue;
			if (edB.MinX < cMinX) cMinX = edB.MinX;
			if (edB.MaxX > cMaxX) cMaxX = edB.MaxX;
			if (edB.MinZ < cMinZ) cMinZ = edB.MinZ;
			if (edB.MaxZ > cMaxZ) cMaxZ = edB.MaxZ;
		}
		if (cMinX > cMaxX)
		{
			cMinX = chunkKey.X * TamanoChunk; cMaxX = cMinX + TamanoChunk;
			cMinZ = chunkKey.Y * TamanoChunk; cMaxZ = cMinZ + TamanoChunk;
		}

		var body = new StaticBody3D { Name = $"Chunk_{chunkKey.X}_{chunkKey.Y}" };
		body.SetMeta("is_building_chunk", true);
		var meshInst = new MeshInstance3D
		{
			Name = "Mesh",
			Mesh = chunkMesh,
			MaterialOverride = _matEdificios,
			VisibilityRangeEnd = 0.0f
		};
		body.AddChild(meshInst);

		var carasArr = carasColision.ToArray();
		var colShape = new CollisionShape3D { Name = "Collision", Disabled = !construirColisionInmediata };
		if (construirColisionInmediata)
		{
			var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
			shape.SetFaces(carasArr);
			colShape.Shape = shape;
		}
		body.AddChild(colShape);

		_contenedorChunks.AddChild(body);
		_nodosChunks[chunkKey] = body;
		_estadosChunks[chunkKey] = new ChunkEstado
		{
			Body = body,
			Mesh = meshInst,
			Collision = colShape,
			CarasColisionPendientes = construirColisionInmediata ? null : carasArr,
			MinX = cMinX,
			MaxX = cMaxX,
			MinZ = cMinZ,
			MaxZ = cMaxZ,
			Construido = true,
			ColisionConstruida = construirColisionInmediata,
			VisibleActivo = true,
			ColisionActiva = construirColisionInmediata
		};
	}

	public void ActualizarCullingChunks(bool forzar = false)
	{
		if (_estadosChunks.Count == 0) return;
		if (ModoAr != null && ModoAr.ArActivo) return;
		if (DisplayServer.GetName() == "headless")
		{
			ChunksVisiblesActivos = _estadosChunks.Count;
			ChunksColisionActivos = _estadosChunks.Count;
			return;
		}

		var cam = GetViewport()?.GetCamera3D();
		bool enSatelite = _jugador != null && IsInstanceValid(_jugador) && _jugador.EnModoGeneral;
		bool enBinoc = _jugador != null && IsInstanceValid(_jugador) && _jugador.BinocularesActivos;
		Vector3 foco3 = (cam != null && IsInstanceValid(cam))
			? cam.GlobalPosition
			: ((_jugador != null && IsInstanceValid(_jugador)) ? _jugador.GlobalPosition : Vector3.Zero);
		Vector2 focoXZ = new Vector2(foco3.X, foco3.Z);
		Vector2 jugXZ = (_jugador != null && IsInstanceValid(_jugador))
			? new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z)
			: focoXZ;

		bool tieneBus = Vehiculos?.Autobus?.Bus != null && GodotObject.IsInstanceValid(Vehiculos.Autobus.Bus);
		Vector2 busXZ = tieneBus
			? new Vector2(Vehiculos.Autobus.Bus.GlobalPosition.X, Vehiculos.Autobus.Bus.GlobalPosition.Z)
			: Vector2.Zero;
		// En móvil: no construir chunks/colisiones remotas para el autobús cuando está fuera de rango del jugador (>110m)
		if (_esMovil && tieneBus && busXZ.DistanceSquaredTo(jugXZ) > 110.0f * 110.0f)
		{
			tieneBus = false;
		}

		bool esIntegrada = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		bool enFranco = DirectorFranco != null && GodotObject.IsInstanceValid(DirectorFranco);
		float radioVisual = (enSatelite || enBinoc)
			? (_esMovil ? 420.0f : 780.0f)
			: (enFranco
				? (_esMovil ? 108.0f : (esIntegrada ? 152.0f : 760.0f))
				: (_esMovil ? 86.0f : (esIntegrada ? 118.0f : 760.0f)));
		float radioColisionJug = _esMovil ? 50.0f : (esIntegrada ? 82.0f : 225.0f);
		float radioColisionFoco = enSatelite ? (_esMovil ? 120.0f : 260.0f) : (_esMovil ? 46.0f : (esIntegrada ? 76.0f : 165.0f));
		float radioColisionBus = _esMovil ? 34.0f : (esIntegrada ? 56.0f : 115.0f);
		float radioJugVis = enFranco
			? (_esMovil ? 104.0f : (esIntegrada ? 148.0f : 260.0f))
			: (_esMovil ? 80.0f : (esIntegrada ? 112.0f : 240.0f));

		int visCount = 0;
		int colCount = 0;
		int maxColLazy = forzar ? int.MaxValue : (_esMovil ? 1 : 3);
		int colConstruidasTick = 0;
		List<(Vector2I Key, float Dist, bool NeedsVis, bool NeedsCol)> porConstruir = null;

		foreach (var kv in _estadosChunks)
		{
			var est = kv.Value;
			float dFoco = DistanciaPuntoAabb(focoXZ, est.MinX, est.MinZ, est.MaxX, est.MaxZ);
			float dJug = DistanciaPuntoAabb(jugXZ, est.MinX, est.MinZ, est.MaxX, est.MaxZ);

			// Histéresis de 18m para evitar parpadeo en borde exacto de chunk
			float umbralVis = est.VisibleActivo ? (radioVisual + 18.0f) : radioVisual;
			bool verChunk = dFoco <= umbralVis || dJug <= radioJugVis;

			bool colChunk = (dJug <= radioColisionJug) || (dFoco <= radioColisionFoco);
			if (!colChunk && tieneBus)
			{
				colChunk = DistanciaPuntoAabb(busXZ, est.MinX, est.MinZ, est.MaxX, est.MaxZ) <= radioColisionBus;
			}

			if (!est.Construido)
			{
				if (verChunk || colChunk)
				{
					porConstruir ??= new List<(Vector2I, float, bool, bool)>();
					porConstruir.Add((kv.Key, Mathf.Min(dJug, dFoco), verChunk, colChunk));
				}
				continue;
			}

			if (!GodotObject.IsInstanceValid(est.Body)) continue;

			if (forzar || est.VisibleActivo != verChunk)
			{
				est.VisibleActivo = verChunk;
				if (GodotObject.IsInstanceValid(est.Mesh)) est.Mesh.Visible = verChunk;
			}
			if (colChunk && !est.ColisionConstruida && est.CarasColisionPendientes != null && GodotObject.IsInstanceValid(est.Collision))
			{
				bool esMuyCercano = dJug < 26.0f || dFoco < 26.0f;
				if (esMuyCercano || colConstruidasTick < maxColLazy)
				{
					var lazyShape = new ConcavePolygonShape3D { BackfaceCollision = true };
					lazyShape.SetFaces(est.CarasColisionPendientes);
					est.Collision.Shape = lazyShape;
					est.CarasColisionPendientes = null;
					est.ColisionConstruida = true;
					colConstruidasTick++;
				}
			}
			if (forzar || est.ColisionActiva != colChunk)
			{
				est.ColisionActiva = colChunk;
				if (GodotObject.IsInstanceValid(est.Collision)) est.Collision.Disabled = !colChunk;
			}

			if (verChunk) visCount++;
			if (colChunk) colCount++;
		}

		if (porConstruir != null && porConstruir.Count > 0)
		{
			porConstruir.Sort((a, b) => a.Dist.CompareTo(b.Dist));
			int maxVisLazy = forzar ? int.MaxValue : (_esMovil ? 1 : 3);
			int construidosVis = 0;
			for (int i = 0; i < porConstruir.Count; i++)
			{
				var item = porConstruir[i];
				if (!item.NeedsCol && construidosVis >= maxVisLazy) continue;
				if (item.NeedsCol && item.Dist > 26.0f && colConstruidasTick >= maxColLazy) continue;
				// En móvil: desacoplar construcción de malla y colisión en frames distintos salvo emergencia (<22m) para evitar tirones de 350ms
				bool colInmediataItem = item.NeedsCol && (!_esMovil || forzar || item.Dist < 22.0f);
				ReconstruirChunk(item.Key, construirColisionInmediata: colInmediataItem);
				if (colInmediataItem) colConstruidasTick++;
				if (_estadosChunks.TryGetValue(item.Key, out var estNuevo) && estNuevo.Construido)
				{
					estNuevo.VisibleActivo = item.NeedsVis;
					if (GodotObject.IsInstanceValid(estNuevo.Mesh)) estNuevo.Mesh.Visible = item.NeedsVis;
					if (item.NeedsVis) visCount++;
					if (colInmediataItem) colCount++;
				}
				if (!colInmediataItem) construidosVis++;
			}
		}
		ChunksVisiblesActivos = visCount;
		ChunksColisionActivos = colCount;

		// Culling por distancia y purga de nodos residuales de edificios ya derrumbados (evita acumulación de 1800+ draw calls tras sesiones largas)
		if (_edificiosDestructibles.Count > 0)
		{
			bool sobrecargaDest = _edificiosDestructibles.Count > (_esMovil ? 5 : 16);
			float radioDestVis = enSatelite
				? (_esMovil ? 260.0f : 520.0f)
				: (_esMovil ? (sobrecargaDest ? 68.0f : 90.0f) : (esIntegrada ? (sobrecargaDest ? 120.0f : 175.0f) : 340.0f));
			float radioPurgaColapsado = _esMovil ? (sobrecargaDest ? 24.0f : 48.0f) : (esIntegrada ? 125.0f : 240.0f);
			List<int> purgarIds = null;

			foreach (var kv in _edificiosDestructibles)
			{
				var ed = kv.Value;
				if (ed == null || !GodotObject.IsInstanceValid(ed) || ed.Registro == null)
				{
					purgarIds ??= new List<int>();
					purgarIds.Add(kv.Key);
					continue;
				}
				Vector2 c = ed.Registro.CentroXZ;
				float dFoco = c.DistanceTo(focoXZ);
				float dJug = c.DistanceTo(jugXZ);
				float dMin = Mathf.Min(dFoco, dJug);

				if (ed.Colapsado && !ed.TieneColapsosPendientes && dMin > radioPurgaColapsado)
				{
					// El lote permanece marcado como Destruido=true (nunca reaparece), pero liberamos el contenedor de piezas muertas para recuperar FPS
					ed.GetParent()?.RemoveChild(ed);
					ed.QueueFree();
					purgarIds ??= new List<int>();
					purgarIds.Add(kv.Key);
					continue;
				}

				float umbral = ed.Visible ? (radioDestVis + 16.0f) : radioDestVis;
				bool debeVer = dMin <= umbral;
				if (ed.Visible != debeVer)
				{
					ed.Visible = debeVer;
				}
			}

			if (purgarIds != null)
			{
				for (int i = 0; i < purgarIds.Count; i++)
				{
					_edificiosDestructibles.Remove(purgarIds[i]);
				}
			}
		}
	}

	private static float DistanciaPuntoAabb(Vector2 p, float minX, float minZ, float maxX, float maxZ)
	{
		float dx = p.X < minX ? (minX - p.X) : (p.X > maxX ? (p.X - maxX) : 0.0f);
		float dz = p.Y < minZ ? (minZ - p.Y) : (p.Y > maxZ ? (p.Y - maxZ) : 0.0f);
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static bool HayVecinoCercaDeBordeLista(EdificioRegistro ed, Vector2 midXZ, Vector2 outXZ, float distMin, List<EdificioRegistro> vecinos)
	{
		float oLenSq = outXZ.LengthSquared();
		Vector2 outN = oLenSq > 1e-6f ? outXZ / Mathf.Sqrt(oLenSq) : Vector2.Zero;
		Vector2 probe = midXZ + outN * 0.40f;
		for (int i = 0; i < vecinos.Count; i++)
		{
			var v = vecinos[i];
			if (v.Id == ed.Id || v.Destruido) continue;
			if (probe.X < v.MinX - distMin || probe.X > v.MaxX + distMin || probe.Y < v.MinZ - distMin || probe.Y > v.MaxZ + distMin) continue;
			if (DistanciaPuntoAabb(probe, v.MinX, v.MinZ, v.MaxX, v.MaxZ) < distMin) return true;
		}
		return false;
	}

	public bool HayVecinoCercaDeBorde(EdificioRegistro ed, Vector2 midXZ, Vector2 outXZ, float distMin = 0.72f)
	{
		if (ed == null) return false;
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dz = -1; dz <= 1; dz++)
			{
				if (_chunksEdificios.TryGetValue(new Vector2I(ed.Chunk.X + dx, ed.Chunk.Y + dz), out var lVec))
				{
					if (HayVecinoCercaDeBordeLista(ed, midXZ, outXZ, distMin, lVec)) return true;
				}
			}
		}
		return false;
	}

	private static float CalcularAoMuroExterior(EdificioRegistro ed, Vector2 midXZ, Vector2 outDirXZ, List<EdificioRegistro> vecinos)
	{
		float maxOccl = 0.0f;
		const float radio = 7.5f;
		float oLenSq = outDirXZ.LengthSquared();
		Vector2 outN = oLenSq > 1e-6f ? outDirXZ / Mathf.Sqrt(oLenSq) : Vector2.Zero;

		for (int i = 0; i < vecinos.Count; i++)
		{
			var v = vecinos[i];
			if (v.Id == ed.Id) continue;
			if (midXZ.X < v.MinX - radio || midXZ.X > v.MaxX + radio || midXZ.Y < v.MinZ - radio || midXZ.Y > v.MaxZ + radio) continue;

			// Solo edificios ubicados frente a la cara exterior del muro
			if ((v.CentroXZ - midXZ).Dot(outN) < -1.5f) continue;

			float d = DistanciaPuntoAabb(midXZ, v.MinX, v.MinZ, v.MaxX, v.MaxZ);
			if (d >= radio) continue;

			float prox = 1.0f - (d / radio);
			float hFactor = Mathf.Clamp((v.TopY - ed.BaseY) / 8.5f, 0.30f, 1.25f);
			float occl = prox * prox * hFactor * 0.56f;
			if (occl > maxOccl) maxOccl = occl;
		}
		return Mathf.Clamp(1.0f - maxOccl, 0.42f, 1.0f);
	}

	private static float CalcularAoVerticeTecho(EdificioRegistro ed, Vector2 pXZ, List<EdificioRegistro> vecinos)
	{
		float maxOccl = 0.0f;
		const float radio = 5.5f;
		for (int i = 0; i < vecinos.Count; i++)
		{
			var v = vecinos[i];
			if (v.Id == ed.Id) continue;
			float dh = v.TopY - ed.TopY;
			if (dh <= 0.75f) continue;
			if (pXZ.X < v.MinX - radio || pXZ.X > v.MaxX + radio || pXZ.Y < v.MinZ - radio || pXZ.Y > v.MaxZ + radio) continue;

			float d = DistanciaPuntoAabb(pXZ, v.MinX, v.MinZ, v.MaxX, v.MaxZ);
			if (d >= radio) continue;

			float prox = 1.0f - (d / radio);
			float hFactor = Mathf.Clamp(dh / 5.5f, 0.30f, 1.25f);
			float occl = prox * prox * hFactor * 0.52f;
			if (occl > maxOccl) maxOccl = occl;
		}
		return Mathf.Clamp(1.0f - maxOccl, 0.46f, 1.0f);
	}

	private static Vector3[] ExtraerCarasColision(List<float[]> vertices, List<int> indices)
	{
		int triVerts = (indices.Count / 3) * 3;
		var faces = new Vector3[triVerts];
		for (int i = 0; i < triVerts; i++)
		{
			faces[i] = ToVec3(vertices[indices[i]]);
		}
		return faces;
	}

	private static bool PuntoEnPoligonoXZ(float px, float pz, Vector2[] poly)
	{
		bool inside = false;
		int n = poly.Length;
		for (int i = 0, j = n - 1; i < n; j = i++)
		{
			float xi = poly[i].X, zi = poly[i].Y;
			float xj = poly[j].X, zj = poly[j].Y;
			if (((zi > pz) != (zj > pz)) && (px < (xj - xi) * (pz - zi) / ((zj - zi) + 1e-9f) + xi))
			{
				inside = !inside;
			}
		}
		return inside;
	}

	private static float DistanciaCuadradaSegmento(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 ab = b - a;
		float lenSq = ab.LengthSquared();
		if (lenSq < 1e-6f) return p.DistanceSquaredTo(a);
		float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
		return p.DistanceSquaredTo(a + ab * t);
	}

	public override void _Process(double delta)
	{
		if (EsBootLigeroAr || (ModoAr != null && ModoAr.ArActivo)) return;
		float dt = (float)delta;
		_acumCullingChunks += dt;
		if (_acumCullingChunks >= (_esMovil ? 0.35f : 0.22f))
		{
			_acumCullingChunks = 0.0f;
			ActualizarCullingChunks();
		}

		if (_casitaGiratoria != null && IsInstanceValid(_casitaGiratoria))
		{
			_casitaTiempo += delta;
			_casitaGiratoria.RotateY(dt * 1.15f);
			Vector3 p = _casitaGiratoria.Position;
			p.Y = _casitaBaseY + Mathf.Sin((float)_casitaTiempo * 2.2f) * 0.24f;
			_casitaGiratoria.Position = p;
		}
	}

	/// <summary>
	/// Construye una casita 3D low-poly iluminada que gira suavemente sobre el techo de la Casa #70 (Calle Aragua).
	/// </summary>
	private void ConstruirCasitaGiratoria(Vector3 techoPos)
	{
		// Elevar bien por encima del parapeto y caseta de azotea de Casa #70 para flotar libre en el aire sin chocar jamás
		_casitaBaseY = techoPos.Y + 4.45f;
		_casitaGiratoria = new Node3D
		{
			Name = "CasitaGiratoria_Casa70",
			Position = new Vector3(techoPos.X, _casitaBaseY, techoPos.Z)
		};

		var matPared = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.98f, 0.96f, 0.90f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.17f, 0.14f),
			Roughness = 0.65f
		};
		var matTecho = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.86f, 0.28f, 0.16f),
			EmissionEnabled = true,
			Emission = new Color(0.24f, 0.06f, 0.03f),
			Roughness = 0.70f
		};
		var matPuerta = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.42f, 0.23f, 0.12f),
			Roughness = 0.72f
		};
		var matVentana = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.92f, 0.45f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		var matAro = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.26f, 1.0f, 0.58f, 0.85f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		// Base / porche
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(2.45f, 0.22f, 2.20f) },
			Position = new Vector3(0, -0.78f, 0),
			MaterialOverride = CrearMaterial(new Color(0.75f, 0.74f, 0.72f), 0.85f)
		});

		// Cuerpo principal de la casita
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(2.15f, 1.45f, 1.85f) },
			Position = new Vector3(0, 0.05f, 0),
			MaterialOverride = matPared
		});

		// Techo a dos aguas (prisma triangular exacto)
		var stRoof = new SurfaceTool();
		stRoof.Begin(Mesh.PrimitiveType.Triangles);
		float rw = 1.32f;
		float rl = 1.15f;
		float ry0 = 0.76f;
		float ryTop = 1.72f;
		Vector3 fl = new Vector3(-rw, ry0, rl);
		Vector3 fr = new Vector3(rw, ry0, rl);
		Vector3 ft = new Vector3(0, ryTop, rl);
		Vector3 bl = new Vector3(-rw, ry0, -rl);
		Vector3 br = new Vector3(rw, ry0, -rl);
		Vector3 bt = new Vector3(0, ryTop, -rl);

		void AddTri(Vector3 a, Vector3 b, Vector3 c)
		{
			Vector3 n = (c - a).Cross(b - a).Normalized();
			stRoof.SetNormal(n); stRoof.AddVertex(a);
			stRoof.SetNormal(n); stRoof.AddVertex(b);
			stRoof.SetNormal(n); stRoof.AddVertex(c);
		}
		// Frentes triangulares
		AddTri(fl, ft, fr);
		AddTri(br, bt, bl);
		// Caída izquierda y derecha
		AddTri(bl, bt, ft); AddTri(bl, ft, fl);
		AddTri(fr, ft, bt); AddTri(fr, bt, br);
		// Base del techo
		AddTri(fl, fr, br); AddTri(fl, br, bl);
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = stRoof.Commit(),
			MaterialOverride = matTecho
		});

		// Chimenea pequeña
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.65f, 0.32f) },
			Position = new Vector3(0.55f, 1.45f, -0.35f),
			MaterialOverride = matTecho
		});

		// Puerta frontal + 4 ventanas luminosas (frente, espalda y costados)
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.46f, 0.86f, 0.08f) },
			Position = new Vector3(0.0f, -0.22f, 0.94f),
			MaterialOverride = matPuerta
		});
		var winMesh = new BoxMesh { Size = new Vector3(0.42f, 0.42f, 0.08f) };
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winMesh, Position = new Vector3(-0.62f, 0.14f, 0.94f), MaterialOverride = matVentana });
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winMesh, Position = new Vector3(0.62f, 0.14f, 0.94f), MaterialOverride = matVentana });
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winMesh, Position = new Vector3(-0.52f, 0.14f, -0.94f), MaterialOverride = matVentana });
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winMesh, Position = new Vector3(0.52f, 0.14f, -0.94f), MaterialOverride = matVentana });
		var winSide = new BoxMesh { Size = new Vector3(0.08f, 0.44f, 0.56f) };
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winSide, Position = new Vector3(1.09f, 0.14f, 0.0f), MaterialOverride = matVentana });
		_casitaGiratoria.AddChild(new MeshInstance3D { Mesh = winSide, Position = new Vector3(-1.09f, 0.14f, 0.0f), MaterialOverride = matVentana });

		// Halo luminoso debajo de la casita + letrero "#70"
		_casitaGiratoria.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.38f, OuterRadius = 1.56f, Rings = 16, RingSegments = 8 },
			Position = new Vector3(0, -1.08f, 0),
			MaterialOverride = matAro
		});
		_casitaGiratoria.AddChild(new Label3D
		{
			Text = "CASA #70",
			FontSize = 44,
			PixelSize = 0.014f,
			OutlineSize = 8,
			Modulate = new Color(0.38f, 1.0f, 0.66f, 0.96f),
			OutlineModulate = new Color(0.02f, 0.06f, 0.05f, 0.85f),
			Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
			Shaded = false,
			Position = new Vector3(0, 2.25f, 0)
		});

		AddChild(_casitaGiratoria);
		TelemetriaLive.Info("CASA70", $"Casita 3D giratoria montada sobre Casa #70 en ({techoPos.X:F1}, {techoPos.Y:F1}, {techoPos.Z:F1}).");
	}

	/// <summary>
	/// Enriquece determinísticamente la vegetación tropical de La Coromoto / Maracay "Ciudad Jardín":
	/// patios y jardines de casas, aceras/avenidas sombreadas y refuerzo especial en FETRARAGUA y plazas.
	/// </summary>
	private List<float[]> EnriquecerArbolesCiudadJardin(SectorData datos)
	{
		var lista = new List<float[]>(1860);
		if (datos?.Ambient?.Trees != null)
		{
			foreach (var t in datos.Ambient.Trees)
			{
				if (t != null && t.Length >= 3) lista.Add(t);
			}
		}
		int baseCount = lista.Count;
		bool esIntegradaArb = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		int MaxTotalArboles = _esMovil ? 920 : (esIntegradaArb ? 1060 : 2800);
		const float MinXMap = -595.0f, MaxXMap = 1125.0f, MinZMap = -515.0f, MaxZMap = 675.0f;
		const float TreeCell = 10.0f;
		const float RoadCell = 32.0f;

		var hashArboles = new Dictionary<Vector2I, List<Vector2>>(1200);
		void IndexarArbol(float ax, float az)
		{
			var ck = new Vector2I(Mathf.FloorToInt(ax / TreeCell), Mathf.FloorToInt(az / TreeCell));
			if (!hashArboles.TryGetValue(ck, out var l))
			{
				l = new List<Vector2>(4);
				hashArboles[ck] = l;
			}
			l.Add(new Vector2(ax, az));
		}
		foreach (var t in lista) IndexarArbol(t[0], t[2]);

		// Hash espacial de segmentos de todas las calles reales para evitar árboles sobre el asfalto
		var hashCalles = new Dictionary<Vector2I, List<(Vector2 a, Vector2 b)>>(800);
		foreach (var via in _todasLasViasRadar)
		{
			if (via == null || via.Length < 2) continue;
			for (int i = 0; i < via.Length - 1; i++)
			{
				Vector2 a = via[i];
				Vector2 b = via[i + 1];
				int minCx = Mathf.FloorToInt(Mathf.Min(a.X, b.X) / RoadCell);
				int maxCx = Mathf.FloorToInt(Mathf.Max(a.X, b.X) / RoadCell);
				int minCz = Mathf.FloorToInt(Mathf.Min(a.Y, b.Y) / RoadCell);
				int maxCz = Mathf.FloorToInt(Mathf.Max(a.Y, b.Y) / RoadCell);
				for (int cx = minCx; cx <= maxCx; cx++)
				{
					for (int cz = minCz; cz <= maxCz; cz++)
					{
						var ck = new Vector2I(cx, cz);
						if (!hashCalles.TryGetValue(ck, out var ls))
						{
							ls = new List<(Vector2, Vector2)>(6);
							hashCalles[ck] = ls;
						}
						ls.Add((a, b));
					}
				}
			}
		}

		float DistSqACalleMasCercana(float x, float z)
		{
			Vector2 p = new Vector2(x, z);
			int cx = Mathf.FloorToInt(x / RoadCell);
			int cz = Mathf.FloorToInt(z / RoadCell);
			float mejorSq = float.MaxValue;
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!hashCalles.TryGetValue(new Vector2I(cx + dx, cz + dz), out var ls)) continue;
					foreach (var seg in ls)
					{
						float d = DistanciaCuadradaSegmento(p, seg.a, seg.b);
						if (d < mejorSq) mejorSq = d;
					}
				}
			}
			return mejorSq;
		}

		var obstaculos = new List<(float x, float z, float rSq)>();
		if (datos.Spawn != null && datos.Spawn.Length >= 3) obstaculos.Add((datos.Spawn[0], datos.Spawn[2], 8.5f * 8.5f));
		if (datos.UserHouse?.Pos != null && datos.UserHouse.Pos.Length >= 3) obstaculos.Add((datos.UserHouse.Pos[0], datos.UserHouse.Pos[2], 5.5f * 5.5f));
		if (datos.Ambient.GasStations != null)
		{
			foreach (var gs in datos.Ambient.GasStations)
				if (gs?.Pos != null && gs.Pos.Length >= 3) obstaculos.Add((gs.Pos[0], gs.Pos[2], 18.0f * 18.0f));
		}
		if (datos.Ambient.Cars != null)
		{
			foreach (var c in datos.Ambient.Cars)
				if (c != null && c.Length >= 3) obstaculos.Add((c[0], c[2], 3.2f * 3.2f));
		}
		if (datos.Ambient.Poles != null)
		{
			foreach (var po in datos.Ambient.Poles)
				if (po != null && po.Length >= 3) obstaculos.Add((po[0], po[2], 2.2f * 2.2f));
		}

		var segsCanalExcl = new (Vector2 a, Vector2 b)[]
		{
			(new Vector2(712.0f, -300.0f), new Vector2(684.5f, -200.6f)),
			(new Vector2(684.5f, -200.6f), new Vector2(622.8f, -43.6f)),
			(new Vector2(622.8f, -43.6f), new Vector2(578.2f, 129.1f)),
			(new Vector2(578.2f, 129.1f), new Vector2(571.7f, 304.8f)),
			(new Vector2(571.7f, 304.8f), new Vector2(540.0f, 431.2f)),
			(new Vector2(540.0f, 431.2f), new Vector2(506.0f, 592.0f)),
			(new Vector2(396.0f, -56.0f), new Vector2(622.8f, -43.6f)),
		};

		bool PuedePlantarArbol(float x, float z, float minDistCalle, float minDistEdif, float minDistArbol)
		{
			if (lista.Count >= MaxTotalArboles) return false;
			if (x < MinXMap || x > MaxXMap || z < MinZMap || z > MaxZMap) return false;
			if (EstadiosMaracay.EstaDentroDeEstadios(x, z)) return false;
			if (!EstaLibreDeOtrosEdificios(x, z, -1, minDistEdif)) return false;
			if (DistSqACalleMasCercana(x, z) < minDistCalle * minDistCalle) return false;

			Vector2 pCanal = new Vector2(x, z);
			for (int ic = 0; ic < segsCanalExcl.Length; ic++)
			{
				if (DistanciaCuadradaSegmento(pCanal, segsCanalExcl[ic].a, segsCanalExcl[ic].b) < 11.2f * 11.2f) return false;
			}

			foreach (var ob in obstaculos)
			{
				float dx = x - ob.x, dz = z - ob.z;
				if (dx * dx + dz * dz < ob.rSq) return false;
			}

			Vector2 p = new Vector2(x, z);
			int cx = Mathf.FloorToInt(x / TreeCell);
			int cz = Mathf.FloorToInt(z / TreeCell);
			float rArbolSq = minDistArbol * minDistArbol;
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!hashArboles.TryGetValue(new Vector2I(cx + dx, cz + dz), out var ls)) continue;
					foreach (var ap in ls)
					{
						if (ap.DistanceSquaredTo(p) < rArbolSq) return false;
					}
				}
			}
			return true;
		}

		void Plantar(float x, float z, int tipo, float escala)
		{
			float y = ObtenerAlturaSuelo(x, z);
			lista.Add(new[] { x, y, z, escala, (float)tipo });
			IndexarArbol(x, z);
		}

		var rng = new Random(19582026);
		int ElegirTipoPatio()
		{
			int r = rng.Next(100);
			if (r < 40) return 1; // Mango frondoso
			if (r < 62) return 4; // Palmera / Chaguaramo
			if (r < 78) return 6; // Guayabo / Jabillo
			if (r < 87) return 2; // Apamate rosado
			if (r < 94) return 3; // Araguaney amarillo
			return 5;             // Flamboyán / Bucare
		}
		int ElegirTipoAvenida()
		{
			int r = rng.Next(100);
			if (r < 32) return 0; // Samán majestuoso
			if (r < 52) return 2; // Apamate rosado
			if (r < 68) return 3; // Araguaney amarillo
			if (r < 84) return 5; // Flamboyán rojo-naranja
			return 4;             // Chaguaramo
		}

		// ZONA C primero: Refuerzo prioritario alrededor de FETRARAGUA, Casa #70, plazas y landmarks clave
		if (datos.Landmarks != null)
		{
			foreach (var lm in datos.Landmarks)
			{
				if (lm?.Pos == null || lm.Pos.Length < 3) continue;
				string nm = (lm.Name ?? "").ToUpperInvariant();
				bool prioritario = nm.Contains("FETRA") || nm.Contains("CASA #70") || nm.Contains("IGLESIA") ||
								   nm.Contains("CACIQUE") || nm.Contains("SIGLO") || nm.Contains("FUNG") || nm.Contains("UPTA");
				float radioMax = prioritario ? 74.0f : 42.0f;
				float stepR = prioritario ? (_esMovil ? 10.5f : 8.5f) : (_esMovil ? 13.5f : 11.5f);
				int metaLm = prioritario ? (_esMovil ? 12 : 22) : (_esMovil ? 4 : 8);
				int plantadosLm = 0;

				for (float r = 11.0f; r <= radioMax && plantadosLm < metaLm && lista.Count < MaxTotalArboles; r += stepR)
				{
					int pasos = Mathf.Clamp(Mathf.RoundToInt((Mathf.Tau * r) / 10.0f), 6, 18);
					float offAng = (float)(rng.NextDouble() * Mathf.Tau);
					for (int k = 0; k < pasos && plantadosLm < metaLm; k++)
					{
						float ang = offAng + (k / (float)pasos) * Mathf.Tau;
						float px = lm.Pos[0] + Mathf.Cos(ang) * r;
						float pz = lm.Pos[2] + Mathf.Sin(ang) * r;
						if (PuedePlantarArbol(px, pz, minDistCalle: 4.8f, minDistEdif: 2.05f, minDistArbol: 5.8f))
						{
							int tipo = (r < 28.0f && rng.Next(100) < 40) ? 0 : ElegirTipoAvenida();
							float sc = (tipo == 0 ? 1.15f : 0.96f) + (float)rng.NextDouble() * 0.36f;
							Plantar(px, pz, tipo, sc);
							plantadosLm++;
						}
					}
				}
			}
		}

		// ZONA A: Patios, jardines traseros y laterales de casas en toda La Coromoto (~850 árboles PC / ~160 móvil)
		var edificiosOrdenados = new List<EdificioRegistro>(_registroPorId.Values);
		edificiosOrdenados.Sort((a, b) => a.Id.CompareTo(b.Id));
		int metaPatios = Math.Min(MaxTotalArboles, lista.Count + (_esMovil ? 150 : 860));
		int pasoPatio = _esMovil ? 4 : 1;
		for (int ei = 0; ei < edificiosOrdenados.Count; ei += pasoPatio)
		{
			var ed = edificiosOrdenados[ei];
			if (lista.Count >= metaPatios || lista.Count >= MaxTotalArboles) break;
			if (ed.Footprint == null || ed.Footprint.Length < 3 || ed.Pisos > 4) continue;

			var candidatos = new List<(Vector2 pt, float distCalleSq)>(6);
			int n = ed.Footprint.Length;
			for (int i = 0; i < n && candidatos.Count < 6; i++)
			{
				Vector2 a = ed.Footprint[i];
				Vector2 b = ed.Footprint[(i + 1) % n];
				Vector2 mid = (a + b) * 0.5f;
				Vector2 edge = b - a;
				if (edge.LengthSquared() < 1.0f) continue;
				Vector2 nOut = new Vector2(-edge.Y, edge.X).Normalized();
				if (nOut.Dot(mid - ed.CentroXZ) < 0.0f) nOut = -nOut;
				float off = 3.2f + (float)rng.NextDouble() * 4.4f;
				Vector2 pCand = mid + nOut * off;
				candidatos.Add((pCand, DistSqACalleMasCercana(pCand.X, pCand.Y)));
			}
			// Priorizar patios traseros e interiores (más lejos de la calle = jardín trasero)
			candidatos.Sort((u, v) => v.distCalleSq.CompareTo(u.distCalleSq));

			int maxPorCasa = ed.Area > 260.0f ? 2 : 1;
			int agregadosCasa = 0;
			foreach (var cand in candidatos)
			{
				if (agregadosCasa >= maxPorCasa || lista.Count >= metaPatios) break;
				if (PuedePlantarArbol(cand.pt.X, cand.pt.Y, minDistCalle: 5.0f, minDistEdif: 2.05f, minDistArbol: 5.6f))
				{
					int tipo = ElegirTipoPatio();
					float sc = 0.86f + (float)rng.NextDouble() * 0.50f;
					Plantar(cand.pt.X, cand.pt.Y, tipo, sc);
					agregadosCasa++;
				}
			}
		}

		// ZONA B: Calles y avenidas sombreadas al estilo Ciudad Jardín Maracay
		foreach (var via in _todasLasViasRadar)
		{
			if (lista.Count >= MaxTotalArboles) break;
			if (via == null || via.Length < 2) continue;
			for (int i = 0; i < via.Length - 1 && lista.Count < MaxTotalArboles; i++)
			{
				Vector2 a = via[i];
				Vector2 b = via[i + 1];
				float len = a.DistanceTo(b);
				if (len < 10.0f) continue;
				Vector2 dir = (b - a) / len;
				Vector2 perp = new Vector2(-dir.Y, dir.X);
				float pasoCalle = _esMovil ? 22.0f : 13.5f;
				for (float s = 6.0f; s < len - 4.0f && lista.Count < MaxTotalArboles; s += pasoCalle)
				{
					Vector2 basePt = a + dir * s;
					foreach (float signo in new[] { 1.0f, -1.0f })
					{
						float off = 6.0f + (float)rng.NextDouble() * 2.2f;
						Vector2 cand = basePt + perp * (signo * off);
						if (PuedePlantarArbol(cand.X, cand.Y, minDistCalle: 5.3f, minDistEdif: 2.2f, minDistArbol: 7.8f))
						{
							int tipo = ElegirTipoAvenida();
							float sc = 0.95f + (float)rng.NextDouble() * 0.45f;
							Plantar(cand.X, cand.Y, tipo, sc);
						}
					}
				}
			}
		}

		TelemetriaLive.Info("AMBIENTACION", $"Ciudad Jardín Maracay: {lista.Count} árboles (base={baseCount}, patios+calles+FETRARAGUA=+{lista.Count - baseCount})");
		return lista;
	}

	private static Vector3 ToVec3(float[] v)
	{
		return new Vector3(v[0], v[1], v[2]);
	}
}

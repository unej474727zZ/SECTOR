using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Tanque de Combate Principal T-72 Ural adaptado a Sector 5 / La Coromoto.
/// - Importa res://assets/models/tank.glb con torreta giratoria 360° y cañón de 125mm articulado.
/// - Conducción pesada Jolt Physics con inclinación por pendiente, turbo y suspensión reactiva.
/// - Arrolla y destruye edificios, carros, árboles, postes y NPCs al embestir.
/// - Cañón principal 125mm HE-FRAG (explosión masiva + reacción en cadena C4) y ametralladora pesada 12.7mm.
/// </summary>
public partial class TanqueT72 : CharacterBody3D
{
	public enum TipoImpactoAntitanque
	{
		BalaFusil = 0,
		GranadaFrag = 1,      // M67 / RGD-5 (60-180g HE: 0 penetración frontal; rompe orugas, escotilla abierta o motor/ópticas)
		GranadaRkg3 = 2,      // RKG-3 AT (HEAT con paracaídas: perfora techo/motor, no frontal)
		MinaC4 = 3,           // C-4 7-10kg (1 mina rompe orugas = Mobility Kill o lo detiene Barreminas; 2+ apiladas perforan casco)
		CoheteRpg = 4,        // RPG-7 HEAT (rebota frontal pero ciega ópticas; rompe orugas/lateral/motor; interceptado por APS)
		MisilAtgm = 5         // Javelin / NLAW Top-Attack Tándem (supera ERA/Jaula en el techo y destrucción catastrófica)
	}

	public bool Ocupado { get; private set; } = false;
	public bool ModoOptica { get; private set; } = false;
	public float VelocidadActual => new Vector2(Velocity.X, Velocity.Z).Length();
	public float Salud { get; private set; } = 2000.0f;
	public float SaludMax { get; private set; } = 2000.0f;
	public float CooldownCanon { get; private set; } = 0.0f;
	public const float IntervaloCanon = 1.25f;

	// Sistemas realistas de daño localizado y contramedidas modernas
	public bool EsHostil { get; private set; } = false;
	public bool ControladoPorMision { get; set; } = false;
	public bool Destruido { get; private set; } = false;
	public bool OrugasRotas { get; private set; } = false;
	public bool MotorDestruido { get; private set; } = false;
	public bool OpticasCegadas { get; private set; } = false;
	public bool EscotillaAbierta { get; private set; } = false;
	public bool TieneJaulaAntidron { get; private set; } = false;
	public int CargasAps { get; private set; } = 0;
	public bool TieneBarreminas { get; private set; } = false;
	public int CargasBarreminas { get; private set; } = 0;

	public float DanioOrugas { get; private set; } = 0.0f;
	public float DanioMotor { get; private set; } = 0.0f;
	public float DanioOpticas { get; private set; } = 0.0f;

	public string ObtenerResumenEstado()
	{
		if (Destruido) return "DESTRUIDO";
		var partes = new List<string>();
		if (OrugasRotas) partes.Add("ORUGAS ROTAS");
		if (MotorDestruido) partes.Add("MOTOR K.O.");
		if (OpticasCegadas) partes.Add("ÓPTICAS CEGADAS");
		if (EscotillaAbierta) partes.Add("ESCOTILLA ABIERTA");
		if (CargasAps > 0) partes.Add($"APS:{CargasAps}");
		if (TieneJaulaAntidron) partes.Add("JAULA");
		if (TieneBarreminas && CargasBarreminas > 0) partes.Add($"BARREMINAS:{CargasBarreminas}");
		return partes.Count > 0 ? string.Join(" · ", partes) : "BLINDAJE INTACTO";
	}

	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Jugador _piloto;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private Node3D _chasisVisual;
	private Node3D _pivoteTorreta;
	private Node3D _pivoteCanon;
	private Node3D _retrocesoCanonNodo;
	private Node3D _bocaCanon;
	private Node3D _bocaMg;
	private Camera3D _camara;
	private float _fovObjetivo = 74.0f;

	// Faros automáticos nocturnos (delanteros blancos + traseros rojos)
	private SpotLight3D _faroDelantero;
	private OmniLight3D _luzTrasera;
	private MeshInstance3D _haloRojoSuelo;
	private MeshInstance3D _lenteFaroIzq;
	private MeshInstance3D _lenteFaroDer;
	private MeshInstance3D _lenteRojoIzq;
	private MeshInstance3D _lenteRojoDer;
	private StandardMaterial3D _matFaroOn;
	private StandardMaterial3D _matFaroOff;
	private StandardMaterial3D _matRojoOn;
	private StandardMaterial3D _matRojoOff;
	private float _cooldownSonidoChoque = 0.0f;
	private bool _esMovil = false;
	private int _estadoLucesAplicado = -1;

	// Elementos visuales modulares de blindaje, escotilla, ópticas, jaula y barreminas
	private Node3D _pivoteEscotilla;
	private MeshInstance3D _visorOptica;
	private StandardMaterial3D _matOpticaSana;
	private StandardMaterial3D _matOpticaRota;
	private Node3D _nodoJaula;
	private Node3D _nodoApsIzq;
	private Node3D _nodoApsDer;
	private Node3D _nodoBarreminas;

	private float _acumHumoDanio = 0.0f;
	private float _cooldownAtropelloJugador = 0.0f;
	private float _patrullaYawObj = 0.0f;
	private float _patrullaTimer = 0.0f;
	private float _iaSensorObstaculoTimer = 0.0f;
	private float _iaDisparoCooldown = 3.0f;
	private float _iaAcumEmbestida = 0.0f;
	private float _iaTiempoAtascado = 0.0f;
	private Vector3 _iaUltimaPos = Vector3.Zero;
	private Jugador _jugadorCache;

	private float _camYaw = 0.0f;
	private float _camPitch = -0.22f;
	private float _yawTorreta = 0.0f;
	private float _pitchCanon = 0.0f;
	private bool _torretaLibre = false;
	private float _tiempoSinMoverTorreta = 0.0f;
	private float _retrocesoCanon = 0.0f;
	private float _pitchSuspension = 0.0f;
	private float _rollSuspension = 0.0f;
	private float _cooldownMg = 0.0f;
	private float _acumEmbestida = 0.0f;
	private float _acumPolvo = 0.0f;
	private Vector3 _ultimaPosOrugaIzq;
	private Vector3 _ultimaPosOrugaDer;
	private bool _huellasInicializadas = false;
	private Godot.Collections.Array<Rid> _exclHuellas;
	private int _tickLucesTanque = 0;

	public void RecolectarProyectilesAmenaza(List<GestorDestruccion.ProyectilAmenaza> destino)
	{
		if (destino == null) return;
		foreach (var p in _proyectiles)
		{
			destino.Add(new GestorDestruccion.ProyectilAmenaza(p.Posicion, p.Velocidad, "CAÑÓN 125mm"));
		}
	}

	private readonly List<ProyectilTanque> _proyectiles = new();
	private StandardMaterial3D _matProyectil;

	private sealed class ProyectilTanque
	{
		public MeshInstance3D Nodo;
		public Vector3 Posicion;
		public Vector3 Velocidad;
		public float Vida;
		public float AcumHumo;
	}

	public void Inicializar(
		Mundo mundo,
		GestorDestruccion gestor,
		GestorCombate combate,
		Vector3 pos,
		float yawRad,
		bool esHostil = false,
		bool conJaula = false,
		int cargasAps = 0,
		bool escotillaAbiertaInicial = false,
		bool conBarreminas = false)
	{
		_mundo = mundo;
		_gestor = gestor;
		_combate = combate;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		EsHostil = esHostil;
		TieneJaulaAntidron = conJaula;
		CargasAps = cargasAps;
		EscotillaAbierta = escotillaAbiertaInicial;
		TieneBarreminas = conBarreminas;
		CargasBarreminas = conBarreminas ? 3 : 0;

		Name = esHostil ? "TanqueHostilMBT" : "TanqueT72";
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		_patrullaYawObj = yawRad;
		FloorSnapLength = 0.65f;
		FloorMaxAngle = Mathf.DegToRad(48.0f);
		MaxSlides = 6;

		_matProyectil = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.78f, 0.22f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		ConstruirColision();
		ConstruirModeloVisual();
		ConstruirCamara();

		_camYaw = yawRad;
	}

	private void ConstruirColision()
	{
		// Casco blindado T-80BVM con base biselada (45° en orugas delanteras/traseras/laterales) para trepar brocales y escombros sin trabarse
		var hullPts = new Vector3[]
		{
			// Base inferior estrecha (y = 0.04)
			new Vector3(-1.42f, 0.04f, -2.75f),
			new Vector3( 1.42f, 0.04f, -2.75f),
			new Vector3(-1.42f, 0.04f,  2.85f),
			new Vector3( 1.42f, 0.04f,  2.85f),
			// Cintura media completa (y = 0.62) -> rampa natural de 45° para subir aceras y bordes de calle
			new Vector3(-1.74f, 0.62f, -3.18f),
			new Vector3( 1.74f, 0.62f, -3.18f),
			new Vector3(-1.74f, 0.62f,  3.28f),
			new Vector3( 1.74f, 0.62f,  3.28f),
			// Techo del casco y torreta (y = 2.24)
			new Vector3(-1.66f, 2.24f, -2.95f),
			new Vector3( 1.66f, 2.24f, -2.95f),
			new Vector3(-1.66f, 2.24f,  3.08f),
			new Vector3( 1.66f, 2.24f,  3.08f),
		};
		AddChild(new CollisionShape3D
		{
			Name = "ColisionCasco",
			Shape = new ConvexPolygonShape3D { Points = hullPts }
		});
	}

	private void ConstruirModeloVisual()
	{
		_chasisVisual = new Node3D { Name = "ChasisVisual" };
		AddChild(_chasisVisual);

		var packed = ResourceLoader.Load<PackedScene>("res://assets/models/tank.glb");
		if (packed == null)
		{
			TelemetriaLive.Error("TANQUE", "No se pudo cargar res://assets/models/tank.glb — creando fallback.");
			CrearFallbackVisual();
			return;
		}

		Node3D modelo = packed.Instantiate<Node3D>();
		modelo.Name = "ModeloT80BVM";
		// El GLB articulado T-80BVM ya apunta nativamente a -Z (frente Godot), +Y arriba y orugas en Y = 0.
		// Escala 0.92f => 3.71m ancho x 6.62m casco x 2.15m torreta (proporción real exacta en calles de Maracay).
		const float escalaT80 = 0.92f;
		modelo.Scale = Vector3.One * escalaT80;
		modelo.RotationDegrees = Vector3.Zero;
		_chasisVisual.AddChild(modelo);

		Node3D nodoTurret = BuscarNodoPorNombre(modelo, "Turret") ?? BuscarNodoPorNombre(modelo, "turret");
		Vector3 posPivoteTorreta = new Vector3(0.0f, 0.0f, 0.20f * escalaT80);
		if (nodoTurret != null && IsInsideTree())
		{
			posPivoteTorreta = _chasisVisual.ToLocal(nodoTurret.GlobalPosition);
		}
		_pivoteTorreta = new Node3D { Name = "PivoteTorreta", Position = posPivoteTorreta };
		_chasisVisual.AddChild(_pivoteTorreta);

		if (nodoTurret != null)
		{
			nodoTurret.Reparent(_pivoteTorreta, true);
		}
		else
		{
			TelemetriaLive.Warn("TANQUE", "Nodo 'Turret' no encontrado en tank.glb");
		}

		Node3D nodoBarrel = BuscarNodoPorNombre(_pivoteTorreta, "Barrel") ?? BuscarNodoPorNombre(_pivoteTorreta, "mount");
		Vector3 posMantlet = new Vector3(0.0f, 1.712f * escalaT80, -1.62f * escalaT80);
		if (nodoBarrel != null)
		{
			posMantlet = IsInsideTree()
				? _pivoteTorreta.ToLocal(nodoBarrel.GlobalPosition)
				: (EstimarCentroMantlet(nodoBarrel) ?? posMantlet);
		}
		_pivoteCanon = new Node3D { Name = "PivoteCanon", Position = posMantlet };
		_pivoteTorreta.AddChild(_pivoteCanon);

		_retrocesoCanonNodo = new Node3D { Name = "RetrocesoCanon", Position = Vector3.Zero };
		_pivoteCanon.AddChild(_retrocesoCanonNodo);

		if (nodoBarrel != null)
		{
			nodoBarrel.Reparent(_retrocesoCanonNodo, true);
		}

		// Ubicar la boca del cañón 125mm dinámicamente desde MuzzlePoint (o extremo frontal del arma)
		_bocaCanon = new Node3D { Name = "BocaCanon125", Position = new Vector3(0.0f, -0.11f, -4.38f) };
		_retrocesoCanonNodo.AddChild(_bocaCanon);

		Node3D nodoMuzzle = BuscarNodoPorNombre(_retrocesoCanonNodo, "MuzzlePoint");
		if (nodoMuzzle != null && IsInsideTree())
		{
			_bocaCanon.Position = _retrocesoCanonNodo.ToLocal(nodoMuzzle.GlobalPosition);
		}
		else
		{
			Node3D nodoWeapon = BuscarNodoPorNombre(_retrocesoCanonNodo, "weapon") ?? nodoBarrel;
			if (nodoWeapon is MeshInstance3D miW && miW.Mesh != null)
			{
				Aabb ab = ObtenerAabbEnEspacio(_retrocesoCanonNodo, miW);
				_bocaCanon.Position = new Vector3(ab.GetCenter().X, ab.GetCenter().Y, ab.Position.Z - 0.14f);
			}
		}

		// Boca de ametralladora pesada 12.7mm Kord/NSVT en el techo de la torreta
		_bocaMg = new Node3D { Name = "BocaAmetralladora", Position = new Vector3(0.53f, 2.36f, -1.50f) };
		_pivoteTorreta.AddChild(_bocaMg);
		Node3D nodoMg = BuscarNodoPorNombre(_pivoteTorreta, "MgMuzzlePoint");
		if (nodoMg != null && IsInsideTree())
		{
			_bocaMg.Position = _pivoteTorreta.ToLocal(nodoMg.GlobalPosition);
		}

		// Consolidar sub-mallas por material (en T-80BVM ya vienen consolidadas en 1 malla por parte)
		var exclChasis = new HashSet<Node> { _pivoteTorreta };
		var exclTorreta = new HashSet<Node> { _pivoteCanon };
		ConsolidarMallasPorMaterial(modelo, exclChasis, "CascoT80_Batch", _esMovil ? 190.0f : 0.0f);
		ConsolidarMallasPorMaterial(_pivoteTorreta, exclTorreta, "TorretaT80_Batch", _esMovil ? 190.0f : 0.0f);
		ConsolidarMallasPorMaterial(_retrocesoCanonNodo, null, "CanonT80_Batch", _esMovil ? 190.0f : 0.0f);

		ConstruirSistemasBlindajeVisual();
		DesactivarSombrasRecursivo(_chasisVisual);
		ConstruirLucesAutomaticas();
	}

	/// <summary>
	/// Fusiona todos los MeshInstance3D estáticos de un subárbol agrupándolos por Material en 1 solo ArrayMesh
	/// usando SurfaceTool.AppendFrom (preserva texturas, UVs, normales y tangentes; elimina ~75 draw calls por tanque).
	/// </summary>
	private static void ConsolidarMallasPorMaterial(Node3D raiz, HashSet<Node> excluidos, string nombreBatch, float visRangeEnd)
	{
		if (raiz == null) return;
		var instancias = new List<(MeshInstance3D mi, Transform3D xform)>();

		void Recolectar(Node n, Transform3D acum)
		{
			if (excluidos != null && excluidos.Contains(n)) return;
			Transform3D cur = acum;
			if (n != raiz && n is Node3D n3) cur = acum * n3.Transform;
			if (n is MeshInstance3D mi && mi.Mesh != null && mi.Visible)
			{
				instancias.Add((mi, cur));
			}
			foreach (Node h in n.GetChildren())
			{
				Recolectar(h, cur);
			}
		}

		Recolectar(raiz, Transform3D.Identity);
		if (instancias.Count <= 1) return;

		var grupos = new Dictionary<Material, SurfaceTool>();
		var ordenMats = new List<Material>();
		Material matFallback = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.32f, 0.24f), Roughness = 0.72f };

		foreach (var (mi, xform) in instancias)
		{
			int surfCount = mi.Mesh.GetSurfaceCount();
			for (int s = 0; s < surfCount; s++)
			{
				Material mat = mi.GetActiveMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s) ?? matFallback;
				// Omitir sub-malla interna oculta (t72_ural-interior) para ahorrar draw calls y triángulos invisibles
				if (!string.IsNullOrEmpty(mat.ResourceName) && mat.ResourceName.Contains("interior", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				if (!grupos.TryGetValue(mat, out var st))
				{
					st = new SurfaceTool();
					st.Begin(Mesh.PrimitiveType.Triangles);
					grupos[mat] = st;
					ordenMats.Add(mat);
				}
				st.AppendFrom(mi.Mesh, s, xform);
			}
		}

		if (ordenMats.Count == 0) return;

		var merged = new ArrayMesh();
		int surfIdx = 0;
		foreach (var mat in ordenMats)
		{
			grupos[mat].Commit(merged);
			merged.SurfaceSetMaterial(surfIdx, mat);
			surfIdx++;
		}

		// Ocultar y liberar las sub-mallas redundantes originales (manteniendo nodos vacíos/anclas si los hubiera)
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

	private void ConstruirSistemasBlindajeVisual()
	{
		if (_chasisVisual == null || _pivoteTorreta == null) return;
		var box = new BoxMesh { Size = Vector3.One };
		var cyl = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.75f, RadialSegments = 8, Rings = 1 };

		var matAcero = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.26f, 0.24f), Roughness = 0.55f, Metallic = 0.55f };
		var matJaula = new StandardMaterial3D { AlbedoColor = EsHostil ? new Color(0.32f, 0.30f, 0.28f) : new Color(0.28f, 0.32f, 0.24f), Roughness = 0.65f, Metallic = 0.45f };
		var matAps = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.88f, 0.82f), Roughness = 0.42f, Metallic = 0.30f };
		_matOpticaSana = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.96f, 0.72f), EmissionEnabled = true, Emission = new Color(0.18f, 0.95f, 0.68f), EmissionEnergyMultiplier = 2.4f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matOpticaRota = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.12f), Roughness = 0.90f };

		// 1. Escotilla superior articulada (ajustada al techo de torreta del T-80BVM)
		_pivoteEscotilla = new Node3D { Name = "EscotillaComandante", Position = new Vector3(-0.30f, 2.22f, 0.12f) };
		_pivoteTorreta.AddChild(_pivoteEscotilla);
		_pivoteEscotilla.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.58f, 0.08f, 0.58f), Position = new Vector3(0.24f, 0.0f, 0.0f), MaterialOverride = matAcero });
		_pivoteEscotilla.RotationDegrees = EscotillaAbierta ? new Vector3(0.0f, 0.0f, -78.0f) : Vector3.Zero;

		// 2. Bloque visor térmico / telémetro láser Sosna-U (solo en tanques hostiles; en el del jugador estorba la cámara montada)
		if (EsHostil)
		{
			_visorOptica = new MeshInstance3D { Name = "VisorTermicoOptica", Mesh = box, Scale = new Vector3(0.32f, 0.18f, 0.24f), Position = new Vector3(0.52f, 2.18f, -0.78f), MaterialOverride = _matOpticaSana };
			_pivoteTorreta.AddChild(_visorOptica);
		}

		// 3. Jaula antidrón / blindaje de rejilla superior (fusionada en 1 solo ArrayMesh = 1 draw call)
		_nodoJaula = new Node3D { Name = "JaulaAntidron", Position = new Vector3(0.0f, 2.74f, 0.02f), Visible = TieneJaulaAntidron };
		_pivoteTorreta.AddChild(_nodoJaula);
		var stJaula = new SurfaceTool();
		stJaula.Begin(Mesh.PrimitiveType.Triangles);
		foreach (float sx in new[] { -1.25f, 1.25f })
		{
			foreach (float sz in new[] { -1.35f, 1.35f })
			{
				stJaula.AppendFrom(box, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(0.07f, 0.72f, 0.07f)), new Vector3(sx, -0.34f, sz)));
			}
		}
		for (int i = -2; i <= 2; i++)
		{
			stJaula.AppendFrom(box, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(2.62f, 0.05f, 0.06f)), new Vector3(0.0f, 0.0f, i * 0.66f)));
		}
		_nodoJaula.AddChild(new MeshInstance3D { Mesh = stJaula.Commit(), MaterialOverride = matJaula, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// 4. Cápsulas radar/lanzadores APS Trophy en mejillas de torreta
		_nodoApsIzq = new Node3D { Name = "APS_Izq", Position = new Vector3(-1.38f, 2.02f, -0.35f), Visible = CargasAps > 0 };
		_nodoApsIzq.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.24f, 0.34f, 0.56f), MaterialOverride = matAps });
		_pivoteTorreta.AddChild(_nodoApsIzq);

		_nodoApsDer = new Node3D { Name = "APS_Der", Position = new Vector3(1.38f, 2.02f, -0.35f), Visible = CargasAps > 0 };
		_nodoApsDer.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.24f, 0.34f, 0.56f), MaterialOverride = matAps });
		_pivoteTorreta.AddChild(_nodoApsDer);

		// 5. Rodillo barreminas frontal (KMT / detonador frontal de hasta 3 minas C-4; fusionado en 1 solo ArrayMesh = 1 draw call)
		_nodoBarreminas = new Node3D { Name = "RodilloBarreminas", Position = new Vector3(0.0f, 0.44f, -3.72f), Visible = TieneBarreminas };
		_chasisVisual.AddChild(_nodoBarreminas);
		var stBar = new SurfaceTool();
		stBar.Begin(Mesh.PrimitiveType.Triangles);
		stBar.AppendFrom(box, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(0.16f, 0.16f, 1.05f)), new Vector3(-1.22f, 0.22f, 0.45f)));
		stBar.AppendFrom(box, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(0.16f, 0.16f, 1.05f)), new Vector3( 1.22f, 0.22f, 0.45f)));
		Basis rotCyl = Basis.FromEuler(new Vector3(0.0f, 0.0f, Mathf.DegToRad(90.0f)));
		stBar.AppendFrom(cyl, 0, new Transform3D(rotCyl, new Vector3(-1.22f, 0.0f, -0.10f)));
		stBar.AppendFrom(cyl, 0, new Transform3D(rotCyl, new Vector3( 1.22f, 0.0f, -0.10f)));
		_nodoBarreminas.AddChild(new MeshInstance3D { Mesh = stBar.Commit(), MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		if (EsHostil && _chasisVisual != null)
		{
			// Pintura rojo-táctica identificadora en la torreta enemiga (baliza sutil)
			_pivoteTorreta.AddChild(new MeshInstance3D
			{
				Mesh = box,
				Scale = new Vector3(0.55f, 0.10f, 0.55f),
				Position = new Vector3(0.0f, 2.48f, -1.05f),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.22f, 0.16f), EmissionEnabled = true, Emission = new Color(0.95f, 0.18f, 0.12f), EmissionEnergyMultiplier = 2.0f }
			});
		}
	}

	private static void DesactivarSombrasRecursivo(Node n)
	{
		if (n is GeometryInstance3D gi) gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (Node h in n.GetChildren()) DesactivarSombrasRecursivo(h);
	}

	private void ConstruirLucesAutomaticas()
	{
		_matFaroOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.96f, 0.84f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.94f, 0.78f),
			EmissionEnergyMultiplier = 4.0f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matFaroOff = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.65f, 0.68f), Roughness = 0.35f };
		_matRojoOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.10f, 0.08f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.08f, 0.05f),
			EmissionEnergyMultiplier = 3.5f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matRojoOff = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.05f, 0.05f), Roughness = 0.45f };

		var focoMesh = new SphereMesh { Radius = 0.11f, Height = 0.22f, RadialSegments = 8, Rings = 5 };
		_lenteFaroIzq = new MeshInstance3D { Mesh = focoMesh, Position = new Vector3(-1.18f, 1.24f, -3.10f), MaterialOverride = _matFaroOff };
		_lenteFaroDer = new MeshInstance3D { Mesh = focoMesh, Position = new Vector3( 1.18f, 1.24f, -3.10f), MaterialOverride = _matFaroOff };
		_chasisVisual.AddChild(_lenteFaroIzq);
		_chasisVisual.AddChild(_lenteFaroDer);

		_faroDelantero = new SpotLight3D
		{
			Name = "FarosTanqueSpot",
			Position = new Vector3(0.0f, 1.38f, -3.22f),
			RotationDegrees = new Vector3(-7.0f, 0.0f, 0.0f),
			LightColor = new Color(1.0f, 0.95f, 0.82f),
			LightEnergy = 5.6f,
			SpotRange = (_esMovil || GestorGraficosMaracay.EsGpuIntegradaActual) ? 32.0f : 55.0f,
			SpotAngle = 44.0f,
			SpotAttenuation = 1.25f,
			ShadowEnabled = false,
			Visible = false
		};
		_chasisVisual.AddChild(_faroDelantero);

		var rojoMesh = new BoxMesh { Size = new Vector3(0.32f, 0.12f, 0.08f) };
		_lenteRojoIzq = new MeshInstance3D { Mesh = rojoMesh, Position = new Vector3(-1.20f, 1.20f, 3.24f), MaterialOverride = _matRojoOff };
		_lenteRojoDer = new MeshInstance3D { Mesh = rojoMesh, Position = new Vector3( 1.20f, 1.20f, 3.24f), MaterialOverride = _matRojoOff };
		_chasisVisual.AddChild(_lenteRojoIzq);
		_chasisVisual.AddChild(_lenteRojoDer);

		_luzTrasera = new OmniLight3D
		{
			Name = "LuzTraseraTanque",
			Position = new Vector3(0.0f, 1.32f, 3.65f),
			LightColor = new Color(1.0f, 0.08f, 0.06f),
			LightEnergy = 1.8f,
			OmniRange = 6.5f,
			ShadowEnabled = false,
			Visible = false
		};
		_chasisVisual.AddChild(_luzTrasera);

		var shRojoT = new Shader
		{
			Code = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
void fragment() {
	float d = length(UV * 2.0 - vec2(1.0));
	float g = pow(max(0.0, 1.0 - d), 2.6);
	ALBEDO = vec3(1.0, 0.08, 0.05) * g * 0.65;
	ALPHA = g * 0.65;
}"
		};
		_haloRojoSuelo = new MeshInstance3D
		{
			Name = "HaloRojoSueloTanque",
			Mesh = new PlaneMesh { Size = new Vector2(4.6f, 4.6f), SubdivideWidth = 1, SubdivideDepth = 1 },
			Position = new Vector3(0.0f, 0.18f, 3.85f),
			Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = new ShaderMaterial { Shader = shRojoT }
		};
		_chasisVisual.AddChild(_haloRojoSuelo);
	}

	private Vector3? EstimarCentroMantlet(Node3D mountNode)
	{
		if (mountNode == null) return null;
		// Buscar el MeshInstance3D del mantlet ("mount_t72...")
		foreach (Node child in mountNode.GetChildren())
		{
			if (child is MeshInstance3D mi && mi.Name.ToString().StartsWith("mount", StringComparison.OrdinalIgnoreCase))
			{
				Aabb ab = ObtenerAabbEnEspacio(_pivoteTorreta, mi);
				return new Vector3(ab.GetCenter().X, ab.GetCenter().Y, ab.GetCenter().Z);
			}
		}
		return null;
	}

	private static Aabb ObtenerAabbEnEspacio(Node3D espacio, MeshInstance3D mi)
	{
		Aabb local = mi.GetAabb();
		Transform3D xform = espacio.GlobalTransform.AffineInverse() * mi.GlobalTransform;
		Aabb res = new Aabb(xform * local.Position, Vector3.Zero);
		for (int i = 0; i < 8; i++)
		{
			Vector3 c = local.GetEndpoint(i);
			res = res.Expand(xform * c);
		}
		return res;
	}

	private static Node3D BuscarNodoPorNombre(Node raiz, string nombreExacto)
	{
		if (raiz == null) return null;
		if (raiz is Node3D n3 && string.Equals(n3.Name, nombreExacto, StringComparison.OrdinalIgnoreCase))
		{
			return n3;
		}
		foreach (Node hijo in raiz.GetChildren())
		{
			Node3D encontrado = BuscarNodoPorNombre(hijo, nombreExacto);
			if (encontrado != null) return encontrado;
		}
		return null;
	}

	private void CrearFallbackVisual()
	{
		var box = new BoxMesh { Size = Vector3.One };
		var matVerde = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.30f, 0.20f), Roughness = 0.72f };
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(3.3f, 1.1f, 6.0f), Position = new Vector3(0, 0.75f, 0), MaterialOverride = matVerde });
		_pivoteTorreta = new Node3D { Position = Vector3.Zero };
		_chasisVisual.AddChild(_pivoteTorreta);
		_pivoteTorreta.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(2.2f, 0.75f, 2.6f), Position = new Vector3(0, 1.75f, 0), MaterialOverride = matVerde });
		_pivoteCanon = new Node3D { Position = new Vector3(0, 1.75f, -1.2f) };
		_pivoteTorreta.AddChild(_pivoteCanon);
		_retrocesoCanonNodo = new Node3D { Position = Vector3.Zero };
		_pivoteCanon.AddChild(_retrocesoCanonNodo);
		_retrocesoCanonNodo.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.22f, 0.22f, 4.6f), Position = new Vector3(0, 0, -2.3f), MaterialOverride = matVerde });
		_bocaCanon = new Node3D { Position = new Vector3(0, 0, -4.7f) };
		_retrocesoCanonNodo.AddChild(_bocaCanon);
		_bocaMg = new Node3D { Position = new Vector3(0.55f, 2.4f, -0.8f) };
		_pivoteTorreta.AddChild(_bocaMg);
	}

	private void ConstruirCamara()
	{
		_camara = new Camera3D
		{
			Name = "CamaraTanque",
			Fov = 74.0f,
			Far = _esMovil ? 245.0f : 2500.0f,
			Current = false
		};
		AddChild(_camara);
	}

	public void Entrar(Jugador piloto)
	{
		if (EsHostil) return;
		if (Destruido) RepararYReplegar(GlobalPosition, Rotation.Y);
		_piloto = piloto;
		Ocupado = true;
		EscotillaAbierta = false;
		if (_pivoteEscotilla != null) _pivoteEscotilla.RotationDegrees = Vector3.Zero;
		ModoOptica = false;
		_torretaLibre = false;
		_tiempoSinMoverTorreta = 0.0f;
		_yawTorreta = 0.0f;
		if (_pivoteTorreta != null) _pivoteTorreta.Rotation = Vector3.Zero;
		_camYaw = Rotation.Y;
		_camPitch = -0.20f;
		_fovObjetivo = 74.0f;
		if (_camara != null)
		{
			_camara.Fov = 74.0f;
			_camara.Current = true;
		}
		ActualizarCamara(0.016f);
		TelemetriaLive.Info("TANQUE", $"Jugador abordó T-80BVM en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public void Salir()
	{
		Ocupado = false;
		_piloto = null;
		if (_camara != null) _camara.Current = false;
		_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
		TelemetriaLive.Info("TANQUE", $"Jugador descendió del T-80BVM en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public void AlternarCamara()
	{
		ModoOptica = !ModoOptica;
		_fovObjetivo = ModoOptica ? 42.0f : 74.0f;
		if (_camara != null)
		{
			_camara.Fov = _fovObjetivo;
		}
		if (ModoOptica && OpticasCegadas)
		{
			_combate?.MostrarAlerta("¡VISORES TÉRMICOS Y ÓPTICAS DESTRUIDAS! ([V] para 3ª persona)", 2.8f);
		}
		else
		{
			_combate?.MostrarAlerta(ModoOptica ? "MIRA DE ARTILLERO (125mm)" : "CÁMARA TÁCTICA 3ª PERSONA", 1.8f);
		}
	}

	public void AjustarZoom(float deltaFov)
	{
		_fovObjetivo = Mathf.Clamp(_fovObjetivo + deltaFov, 16.0f, 74.0f);
	}

	public void ResetearZoom()
	{
		_fovObjetivo = ModoOptica ? 42.0f : 74.0f;
	}

	public float ObtenerFactorZoom() => _camara != null ? Mathf.Clamp(_camara.Fov / 74.0f, 0.22f, 1.0f) : 1.0f;
	public float ObtenerMultiplicadorZoom() => _camara != null ? 74.0f / Mathf.Max(16.0f, _camara.Fov) : 1.0f;

	public void RotarCamara(Vector2 deltaPx, float sensibilidad)
	{
		if (deltaPx.LengthSquared() > 0.0001f)
		{
			_torretaLibre = true;
			_tiempoSinMoverTorreta = 0.0f;
		}
		_camYaw -= deltaPx.X * sensibilidad;
		_camPitch = Mathf.Clamp(_camPitch - deltaPx.Y * sensibilidad, Mathf.DegToRad(-42.0f), Mathf.DegToRad(26.0f));
	}

	public Vector3 ObtenerPuntoDesembarque()
	{
		Vector3 derecha = GlobalTransform.Basis.X;
		Vector3 izq = -derecha;
		var space = GetWorld3D().DirectSpaceState;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };

		foreach (Vector3 candOff in new[] { izq * 3.4f, derecha * 3.4f, GlobalTransform.Basis.Z * 4.4f })
		{
			Vector3 origen = GlobalPosition + Vector3.Up * 1.6f;
			Vector3 dest = origen + candOff;
			var q = PhysicsRayQueryParameters3D.Create(origen, dest);
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0)
			{
				float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(dest.X, dest.Z) + 0.4f : GlobalPosition.Y + 0.4f;
				return new Vector3(dest.X, Mathf.Max(GlobalPosition.Y + 0.3f, ySuelo), dest.Z);
			}
		}
		return GlobalPosition + Vector3.Up * 2.8f;
	}

	public void ProcesarEntradaConductor(Vector2 inputDir, bool turbo, bool dispararCanon, bool dispararMg, float dt, bool frenando = false)
	{
		if (Destruido)
		{
			_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
			ActualizarCamara(dt);
			return;
		}

		// Zona muerta horizontal al avanzar recto en joystick táctil para evitar giros involuntarios
		if (_esMovil && Mathf.Abs(inputDir.Y) > 0.45f && Mathf.Abs(inputDir.X) < 0.14f)
		{
			inputDir.X = 0.0f;
		}

		// Giro y desplazamiento bloqueados si sufrió Mobility Kill (Orugas rotas o Motor K.O.)
		bool puedeMoverse = !OrugasRotas && !MotorDestruido;
		float velGiro = puedeMoverse ? (turbo ? 2.10f : 1.65f) : 0.0f;
		float factorReversa = (!frenando && inputDir.Y > 0.15f) ? -1.0f : 1.0f;
		float deltaYaw = puedeMoverse ? (-inputDir.X * factorReversa * velGiro * dt) : 0.0f;
		if (puedeMoverse && Mathf.Abs(deltaYaw) > 0.000001f) RotateY(deltaYaw);

		Vector3 frente = -GlobalTransform.Basis.Z;
		frente.Y = 0.0f;
		if (frente.LengthSquared() > 0.001f) frente = frente.Normalized();

		// Rendimiento real de 45t en pendientes pronunciadas y barro/lodo espeso
		float factorPendiente = 1.0f;
		float factorTerreno = 1.0f;
		if (IsOnFloor())
		{
			Vector3 fn = GetFloorNormal();
			float sinPend = Mathf.Clamp(-frente.Dot(new Vector3(fn.X, 0.0f, fn.Z)), -0.7f, 0.7f);
			if (sinPend > 0.06f) factorPendiente = Mathf.Clamp(1.0f - (sinPend - 0.05f) * 1.10f, 0.60f, 1.0f);
			if (_mundo?.Ambientacion != null)
			{
				var sup = _mundo.Ambientacion.EvaluarSuperficieEn(GlobalPosition, _mundo.Clima?.HumedadSuperficie ?? 0.0f);
				if (sup.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo)
				{
					factorTerreno = 0.80f;
					if (Velocity.Length() > 3.5f && GD.Randf() < 0.25f)
					{
						_gestor?.CrearPuffVfx(GlobalPosition - frente * 2.8f + Vector3.Up * 0.35f, Vector3.Up * 1.4f - frente * 2.0f, 0.28f, 1.05f, 0.48f, new Color(0.28f, 0.19f, 0.10f, 0.72f), false);
					}
				}
			}
		}

		float velMax = puedeMoverse ? (turbo ? 22.0f : 14.5f) * factorPendiente * factorTerreno : 0.0f;
		float acel = (turbo ? 22.0f : 14.0f) * factorPendiente * factorTerreno;
		float throttle = (puedeMoverse && !frenando) ? -inputDir.Y : 0.0f;
		float velObj = throttle >= 0.0f ? throttle * velMax : throttle * (velMax * 0.58f);

		Vector3 vel = Velocity;
		Vector2 horiz = new Vector2(vel.X, vel.Z);
		Vector2 dirHoriz = new Vector2(frente.X, frente.Z);
		float velProy = horiz.Dot(dirHoriz);
		float nuevaProy;
		if (!puedeMoverse)
		{
			nuevaProy = 0.0f;
		}
		else if (frenando)
		{
			// Botón dedicado FRENO: detiene el blindado firmemente hasta 0 km/h sin dar reversa
			nuevaProy = Mathf.MoveToward(velProy, 0.0f, 38.0f * dt);
		}
		else
		{
			nuevaProy = Mathf.MoveToward(velProy, velObj, (Mathf.Abs(throttle) > 0.05f ? acel : 18.0f) * dt);
		}

		// Auto-anclaje universal (PC y móvil): al usar las teclas direccionales de conducción (WASD / joystick),
		// la torreta y la cámara se fijan y adaptan a la conducción; al usar las flechas de cámara / mouse se libera 360°,
		// y al volver a las teclas direccionales suelta la cámara libre para volver a alinearse con la conducción.
		_tiempoSinMoverTorreta += dt;
		bool usandoDireccion = puedeMoverse && !frenando && inputDir.LengthSquared() > 0.04f;
		if (_torretaLibre && usandoDireccion && _tiempoSinMoverTorreta >= 0.18f)
		{
			_torretaLibre = false;
		}
		if (!_torretaLibre)
		{
			_camYaw += deltaYaw;
			_camYaw = Mathf.LerpAngle(_camYaw, Rotation.Y, Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f));
		}

		// Eliminar derrape lateral exagerado (orugas con tracción firme)
		Vector2 velFinal2D = dirHoriz * nuevaProy;
		vel.X = velFinal2D.X;
		vel.Z = velFinal2D.Y;

		if (!IsOnFloor()) vel.Y = Mathf.Clamp(vel.Y - _gravedad * 1.35f * dt, -24.0f, 1.6f);
		else vel.Y = -0.35f;

		Velocity = vel;
		MoverConSubidaEscalon(frente, nuevaProy, dt, maxAlturaEscalon: 0.90f);

		// Blindaje anti-catapulta para el T-72 (46 toneladas jamás pueden salir volando a las nubes!)
		if (Velocity.Y > 1.6f) Velocity = new Vector3(Velocity.X, 1.6f, Velocity.Z);
		if (_mundo != null)
		{
			float yTerreno = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
			if (GlobalPosition.Y > yTerreno + 2.4f)
			{
				var spGuard = GetWorld3D()?.DirectSpaceState;
				bool pisoCerca = false;
				if (spGuard != null)
				{
					var qG = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.5f, GlobalPosition + Vector3.Down * 1.9f);
					qG.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
					pisoCerca = spGuard.IntersectRay(qG).Count > 0;
				}
				if (!pisoCerca)
				{
					GlobalPosition = new Vector3(GlobalPosition.X, Mathf.Min(GlobalPosition.Y, yTerreno + 1.25f), GlobalPosition.Z);
					Velocity = new Vector3(Velocity.X, Mathf.Min(Velocity.Y, -6.5f), Velocity.Z);
				}
			}
		}

		// Suspensión visual al acelerar/frenar/girar
		float pitchObj = Mathf.Clamp((nuevaProy - velProy) * 0.035f, -0.055f, 0.055f);
		float rollObj = Mathf.Clamp(-inputDir.X * Mathf.Abs(nuevaProy) * 0.0045f, -0.05f, 0.05f);
		_pitchSuspension = Mathf.Lerp(_pitchSuspension, pitchObj, dt * 7.0f);
		_rollSuspension = Mathf.Lerp(_rollSuspension, rollObj, dt * 7.0f);

		// Alinear suavemente el chasis a la inclinación del terreno
		AjustarPendienteTerreno(dt);

		// Apuntado de torreta 360° y elevación de cañón hacia la mira de la cámara
		ActualizarTorretaYCanon(dt);

		// Disparo principal (125mm) y ametralladora (12.7mm)
		if (dispararCanon && CooldownCanon <= 0.0f)
		{
			DispararCanon125mm();
		}
		if (dispararMg && _cooldownMg <= 0.0f)
		{
			DispararAmetralladora127();
		}

		// Embestida demoledora contra edificios, carros, árboles, postes y NPCs (incluso al empujar a baja velocidad)
		if (Mathf.Abs(throttle) > 0.05f || Mathf.Abs(nuevaProy) > 0.65f)
		{
			Vector3 dirEmbestida = Mathf.Abs(throttle) > 0.05f ? frente * Mathf.Sign(throttle) : frente * Mathf.Sign(nuevaProy);
			float rapidezRef = Mathf.Max(4.5f, Mathf.Abs(nuevaProy));
			_acumEmbestida += dt;
			if (_acumEmbestida >= 0.045f)
			{
				_acumEmbestida = 0.0f;
				ProcesarEmbestida(dirEmbestida, rapidezRef);
			}

			if (Mathf.Abs(nuevaProy) > 3.0f)
			{
				_acumPolvo += dt;
				if (_acumPolvo >= 0.16f && IsOnFloor())
				{
					_acumPolvo = 0.0f;
					Vector3 atras = GlobalPosition - frente * 2.9f + Vector3.Up * 0.35f;
					_gestor?.CrearPuffVfx(atras, Vector3.Up * 1.1f - frente * 1.5f, 0.45f, 1.75f, 0.65f, new Color(0.56f, 0.52f, 0.46f, 0.42f), false);
				}
			}
		}

		_gestor?.Audio?.ActualizarAudioTanque(true, Mathf.Clamp(Mathf.Abs(nuevaProy) / 18.0f, 0.0f, 1.0f));
		ActualizarCamara(dt);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		CooldownCanon = Mathf.Max(0.0f, CooldownCanon - dt);
		_cooldownMg = Mathf.Max(0.0f, _cooldownMg - dt);
		_cooldownSonidoChoque = Mathf.Max(0.0f, _cooldownSonidoChoque - dt);
		_retrocesoCanon = Mathf.MoveToward(_retrocesoCanon, 0.0f, dt * 1.45f);

		// Salida rápida para tanques amigos estacionados, sanos y quietos (ahorra raycasts/física Jolt cada tick)
		if (!Ocupado && !EsHostil && !Destruido && !MotorDestruido &&
			Salud >= SaludMax && _proyectiles.Count == 0 && _retrocesoCanon <= 0.001f &&
			Velocity.LengthSquared() < 0.004f && IsOnFloor())
		{
			if ((++_tickLucesTanque & 7) == 0)
			{
				bool lucesOn = _mundo?.Clima?.LucesAutomaticasActivas ?? false;
				if (_faroDelantero != null) _faroDelantero.Visible = false;
				if (_luzTrasera != null) _luzTrasera.Visible = false;
				if (_haloRojoSuelo != null) _haloRojoSuelo.Visible = lucesOn;
			}
			return;
		}

		// Luces delanteras/traseras automáticas según horario y clima real de Maracay (en móvil solo el vehículo activo proyecta SpotLight3D)
		if (Ocupado || ((++_tickLucesTanque & 3) == 0))
		{
			bool lucesOn = !Destruido && (_mundo?.Clima?.LucesAutomaticasActivas ?? false);
			var camAct = GetViewport()?.GetCamera3D();
			bool proyectar3D = lucesOn && (Ocupado || (!_esMovil && camAct != null && camAct.GlobalPosition.DistanceSquaredTo(GlobalPosition) < 28.0f * 28.0f));
			if (_faroDelantero != null) _faroDelantero.Visible = proyectar3D;
			if (_luzTrasera != null) _luzTrasera.Visible = lucesOn && Ocupado && !_esMovil;
			if (_haloRojoSuelo != null) _haloRojoSuelo.Visible = lucesOn;
			int estLuces = lucesOn ? 1 : 0;
			if (_estadoLucesAplicado != estLuces)
			{
				_estadoLucesAplicado = estLuces;
				if (_lenteFaroIzq != null) _lenteFaroIzq.MaterialOverride = lucesOn ? _matFaroOn : _matFaroOff;
				if (_lenteFaroDer != null) _lenteFaroDer.MaterialOverride = lucesOn ? _matFaroOn : _matFaroOff;
				if (_lenteRojoIzq != null) _lenteRojoIzq.MaterialOverride = lucesOn ? _matRojoOn : _matRojoOff;
				if (_lenteRojoDer != null) _lenteRojoDer.MaterialOverride = lucesOn ? _matRojoOn : _matRojoOff;
			}

			if (_visorOptica != null) _visorOptica.MaterialOverride = OpticasCegadas ? _matOpticaRota : _matOpticaSana;
			if (_nodoJaula != null) _nodoJaula.Visible = TieneJaulaAntidron && !Destruido;
			if (_nodoApsIzq != null) _nodoApsIzq.Visible = CargasAps > 0 && !Destruido;
			if (_nodoApsDer != null) _nodoApsDer.Visible = CargasAps > 0 && !Destruido;
			if (_nodoBarreminas != null) _nodoBarreminas.Visible = TieneBarreminas && CargasBarreminas > 0 && !Destruido;
		}

		// Humo continuo si motor está destruido o tanque destruido
		if ((MotorDestruido || Destruido) && _gestor != null)
		{
			_acumHumoDanio += dt;
			if (_acumHumoDanio >= 0.22f)
			{
				_acumHumoDanio = 0.0f;
				Vector3 focoMotor = GlobalPosition + GlobalTransform.Basis * new Vector3(0.0f, 1.55f, 2.05f);
				_gestor.CrearPuffVfx(focoMotor, Vector3.Up * 3.0f, 0.65f, 2.4f, 1.15f,
					Destruido ? new Color(0.10f, 0.10f, 0.11f, 0.80f) : new Color(0.24f, 0.24f, 0.26f, 0.65f), false);
				if (Destruido)
				{
					_gestor.CrearPuffVfx(GlobalPosition + Vector3.Up * 2.1f, Vector3.Up * 2.4f, 0.45f, 1.5f, 0.35f, new Color(1.0f, 0.44f, 0.10f, 0.88f), true);
				}
			}
		}

		// Cualquier tanque en movimiento aplasta motos en su camino (sin necesidad de acelerar a tope)
		if (_cooldownAtropelloJugador > 0.0f) _cooldownAtropelloJugador -= dt;
		if (Velocity.Length() > 1.2f && _mundo != null)
		{
			var motos = _mundo.ObtenerMotos();
			if (motos != null)
			{
				Vector3 dirF = -GlobalTransform.Basis.Z;
				foreach (var m in motos)
				{
					if (m == null || !IsInstanceValid(m) || m.Aplastada) continue;
					if (new Vector2(m.GlobalPosition.X - GlobalPosition.X, m.GlobalPosition.Z - GlobalPosition.Z).LengthSquared() < 3.45f * 3.45f)
					{
						m.SerAplastadaPorTanque(GlobalPosition, dirF);
					}
				}
			}

			// Atropello físico real de 45 toneladas si un tanque en marcha arrolla al jugador a pie
			if (!Ocupado && !Destruido && _cooldownAtropelloJugador <= 0.0f)
			{
				var jug = _mundo.GetNodeOrNull<Jugador>("Jugador");
				if (jug != null && GodotObject.IsInstanceValid(jug) && !jug.EstaMuerto && !jug.EnVehiculo && !jug.EnModoDron)
				{
					Vector3 diff = jug.GlobalPosition - GlobalPosition;
					if (Mathf.Abs(diff.Y) < 2.6f && (diff.X * diff.X + diff.Z * diff.Z) < 3.40f * 3.40f)
					{
						float spd = Velocity.Length();
						float dano = Mathf.Clamp(30.0f + spd * 6.8f, 34.0f, 118.0f);
						Vector3 dirEmp = new Vector3(diff.X, 0.0f, diff.Z);
						dirEmp = dirEmp.LengthSquared() > 0.05f ? dirEmp.Normalized() : -GlobalTransform.Basis.Z;
						jug.RecibirAtropello(dano, GlobalPosition, dirEmp * Mathf.Clamp(spd * 1.15f + 5.0f, 6.0f, 16.0f) + Vector3.Up * 3.8f, EsHostil ? "UN TANQUE HOSTIL T-80BVM" : "UN TANQUE T-80BVM");
						_cooldownAtropelloJugador = 1.25f;
					}
				}
			}
		}

		// Regeneración lenta solo para tanques amigos sanos no destruidos
		if (!EsHostil && !Destruido && Salud < SaludMax) Salud = Mathf.Min(SaludMax, Salud + 8.0f * dt);

		if (_retrocesoCanonNodo != null)
		{
			_retrocesoCanonNodo.Position = new Vector3(0.0f, 0.0f, _retrocesoCanon);
		}

		if (EsHostil && !Ocupado && !Destruido && !ControladoPorMision)
		{
			ActualizarIaTanqueHostil(dt);
		}
		else if (!Ocupado)
		{
			Vector3 v = Velocity;
			if (!IsOnFloor()) v.Y -= _gravedad * dt;
			v.X = Mathf.MoveToward(v.X, 0.0f, 16.0f * dt);
			v.Z = Mathf.MoveToward(v.Z, 0.0f, 16.0f * dt);
			Velocity = v;
			if (v.LengthSquared() > 0.001f || !IsOnFloor())
			{
				MoveAndSlide();
			}
		}

		if (!Destruido && IsOnFloor() && Velocity.LengthSquared() > 0.04f)
		{
			ActualizarHuellasOrugas();
		}

		ActualizarProyectiles(dt);
	}

	private void ActualizarHuellasOrugas()
	{
		if (_gestor == null) return;
		Vector3 posIzq = GlobalTransform * new Vector3(-1.32f, 0.0f, 0.10f);
		Vector3 posDer = GlobalTransform * new Vector3(1.32f, 0.0f, 0.10f);
		if (!_huellasInicializadas)
		{
			_ultimaPosOrugaIzq = posIzq;
			_ultimaPosOrugaDer = posDer;
			_huellasInicializadas = true;
			return;
		}

		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;
		_exclHuellas ??= new Godot.Collections.Array<Rid> { GetRid() };
		float humedad = _mundo?.Clima?.HumedadSuperficie ?? 0.0f;

		ProcesarHuellaOrugaIndividual(space, posIzq, ref _ultimaPosOrugaIzq, humedad);
		ProcesarHuellaOrugaIndividual(space, posDer, ref _ultimaPosOrugaDer, humedad);
	}

	private void ProcesarHuellaOrugaIndividual(PhysicsDirectSpaceState3D space, Vector3 posActual, ref Vector3 ultimaPos, float humedad)
	{
		Vector3 delta = posActual - ultimaPos;
		float dSq = delta.LengthSquared();
		if (dSq > 25.0f)
		{
			ultimaPos = posActual;
			return;
		}
		if (dSq < 0.70f * 0.70f) return;

		var q = PhysicsRayQueryParameters3D.Create(posActual + Vector3.Up * 0.65f, posActual - Vector3.Up * 0.90f);
		q.CollisionMask = uint.MaxValue;
		q.Exclude = _exclHuellas;
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hitPos = hit["position"].AsVector3();
			Vector3 hitNormal = hit["normal"].AsVector3();
			if (hitNormal.Y >= 0.65f)
			{
				Color tinte = new Color(0.14f, 0.14f, 0.15f, 0.70f);
				if (_mundo?.Ambientacion != null)
				{
					var sup = _mundo.Ambientacion.EvaluarSuperficieEn(hitPos, humedad);
					if (sup.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo)
					{
						tinte = new Color(0.24f, 0.15f, 0.08f, 0.86f);
					}
					else if (humedad > 0.25f)
					{
						tinte = new Color(0.07f, 0.07f, 0.08f, 0.80f);
					}
				}
				else if (humedad > 0.25f)
				{
					tinte = new Color(0.07f, 0.07f, 0.08f, 0.80f);
				}
				_gestor.RegistrarHuellaOrugaTanque(hitPos, hitNormal, delta, tinte);
			}
		}
		ultimaPos = posActual;
	}

	public void AlternarEscotilla()
	{
		if (Destruido) return;
		EscotillaAbierta = !EscotillaAbierta;
		if (_pivoteEscotilla != null) _pivoteEscotilla.RotationDegrees = EscotillaAbierta ? new Vector3(0.0f, 0.0f, -78.0f) : Vector3.Zero;
		_combate?.MostrarAlerta(EscotillaAbierta ? "ESCOTILLA ABIERTA (¡Vulnerable a granada superior!)" : "ESCOTILLA CERRADA (Tripulación sellada)", 2.2f);
	}

	public void AlternarBarreminas()
	{
		if (Destruido) return;
		TieneBarreminas = !TieneBarreminas;
		if (TieneBarreminas && CargasBarreminas <= 0) CargasBarreminas = 3;
		_combate?.MostrarAlerta(TieneBarreminas ? $"RODILLO BARREMINAS MONTADO ({CargasBarreminas} cargas)" : "RODILLO BARREMINAS DESMONTADO", 2.2f);
	}

	public void RepararYReplegar(Vector3 nuevaPos, float yawRad)
	{
		Destruido = false;
		OrugasRotas = false;
		MotorDestruido = false;
		OpticasCegadas = false;
		DanioOrugas = 0.0f;
		DanioMotor = 0.0f;
		DanioOpticas = 0.0f;
		Salud = SaludMax;
		if (TieneBarreminas) CargasBarreminas = 3;
		if (_chasisVisual != null) _chasisVisual.Rotation = Vector3.Zero;
		if (_pivoteTorreta != null) _pivoteTorreta.Position = Vector3.Zero;
		GlobalPosition = nuevaPos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		Velocity = Vector3.Zero;
		_huellasInicializadas = false;
	}

	/// <summary>
	/// Sistema de Protección Activa (APS Trophy): intercepta cohetes o misiles en vuelo metros antes del impacto.
	/// </summary>
	public bool IntentarInterceptarAps(Vector3 posProyectil, Vector3 dirProyectil, bool esTopAttack)
	{
		if (Destruido || CargasAps <= 0) return false;
		float dist = posProyectil.DistanceTo(GlobalPosition + Vector3.Up * 1.6f);
		if (dist < 2.2f || dist > 9.5f) return false;

		// Top-Attack vertical casi vertical (Javelin) cae en la zona ciega superior (solo ~20% de probabilidad de intercepción)
		if (esTopAttack && GD.Randf() > 0.20f) return false;

		CargasAps--;
		Vector3 puntoAirburst = posProyectil - dirProyectil * 0.4f;
		_gestor?.Audio?.ReproducirApsInterceptar();
		_gestor?.CrearPuffVfx(puntoAirburst, Vector3.Up * 1.4f, 0.55f, 2.6f, 0.26f, new Color(1.0f, 0.92f, 0.55f, 0.96f), true);
		_gestor?.CrearPuffVfx(puntoAirburst, dirProyectil * -3.5f, 0.35f, 1.8f, 0.55f, new Color(0.88f, 0.90f, 0.94f, 0.65f), false);
		_combate?.MostrarAlerta($"¡APS TROPHY INTERCEPTÓ PROYECTIL EN EL AIRE! (Quedan {CargasAps} cargas)", 2.8f);
		TelemetriaLive.Info("TANQUE_APS", $"APS interceptó proyectil a {dist:F1}m | Quedan={CargasAps}");
		return true;
	}

	/// <summary>
	/// Modelo realista de impacto por zonas del carro de combate moderno (M67, RKG-3, C-4, RPG-7, Javelin Top-Attack).
	/// </summary>
	public void RecibirImpactoTactico(Vector3 puntoImp, Vector3 dirImpacto, TipoImpactoAntitanque tipo, float equivalenciaC4 = 1.0f, float danoBala = 28.0f, bool esPesado = false)
	{
		if (Destruido || _gestor == null) return;
		_combate?.DesatarCaos("ataque a blindado");

		// Transformar impacto a espacio local del chasis (-Z = Frente, +Z = Motor Trasero, +Y = Arriba)
		Vector3 localChasis = GlobalTransform.AffineInverse() * puntoImp;
		Vector3 localTorreta = _pivoteTorreta != null ? _pivoteTorreta.GlobalTransform.AffineInverse() * puntoImp : localChasis;

		bool esTechoTorreta = localTorreta.Y >= 2.02f && Mathf.Abs(localTorreta.X) < 1.55f && Mathf.Abs(localTorreta.Z) < 1.85f;
		bool esEscotillaZona = EscotillaAbierta && localTorreta.Y >= 1.95f && localTorreta.DistanceTo(new Vector3(-0.22f, 2.42f, 0.15f)) < 1.45f;
		bool esMotorTrasero = localChasis.Z > 1.25f && localChasis.Y >= 0.85f && localChasis.Y < 2.25f;
		bool esOruga = localChasis.Y < 1.28f && (Mathf.Abs(localChasis.X) > 0.92f || localChasis.Y < 0.72f);
		bool esFrontal = localChasis.Z < -1.15f && !esOruga && !esTechoTorreta;
		bool esLateral = !esFrontal && !esMotorTrasero && !esTechoTorreta && !esOruga;

		// 1. Balas de armas de fuego:
		//    - Calibre ligero (5.56/9mm): chispas en blindaje, daña ópticas/periscopios y desgaste menor en rejillas de motor.
		//    - Calibre antimaterial / pesado (.50 BMG, Twin DShK 12.7mm, Minigun, .44/.50): daña ópticas, eslabones de oruga,
		//      rejillas traseras del motor y reduce gradualmente la integridad del blindaje (realista y palpable en combate).
		if (tipo == TipoImpactoAntitanque.BalaFusil)
		{
			if (esTechoTorreta || (esFrontal && localTorreta.Y > 1.85f))
			{
				DanioOpticas += esPesado ? 36.0f : 22.0f;
				if (!OpticasCegadas && DanioOpticas >= 100.0f)
				{
					OpticasCegadas = true;
					_combate?.MostrarAlerta("¡ÓPTICAS Y PERISCOPIOS DESTRUIDOS! Tanque cegado", 2.8f);
				}
			}
			if (esPesado)
			{
				float multZona = esMotorTrasero ? 1.15f : (esOruga ? 0.90f : (esTechoTorreta ? 0.85f : (esLateral ? 0.55f : 0.25f)));
				float danoBlindaje = Mathf.Clamp(danoBala * multZona * 0.75f, 6.0f, 130.0f);
				Salud = Mathf.Max(0.0f, Salud - danoBlindaje);
				if (esOruga)
				{
					DanioOrugas += Mathf.Clamp(danoBala * 0.28f, 6.0f, 34.0f);
					if (!OrugasRotas && DanioOrugas >= 100.0f)
						InmovilizarPorOrugas("Fuego pesado antimaterial en eslabones de oruga");
				}
				else if (esMotorTrasero)
				{
					DanioMotor += Mathf.Clamp(danoBala * 0.30f, 6.0f, 38.0f);
					if (!MotorDestruido && DanioMotor >= 100.0f)
						InutilizarMotor("Fuego pesado perforó rejillas del motor");
				}
				if (Salud <= 0.0f)
				{
					DetonarCatastroficamente("Perforación sostenida de calibre pesado");
				}
			}
			else
			{
				// Fusiles/SMG ligeros: desgaste pequeño en partes expuestas (motor/orugas/ópticas) y mínimo en casco
				float danoLig = esMotorTrasero ? danoBala * 0.35f : (esOruga ? danoBala * 0.25f : danoBala * 0.10f);
				Salud = Mathf.Max(0.0f, Salud - danoLig);
				if (esMotorTrasero) DanioMotor = Mathf.Min(100.0f, DanioMotor + 4.5f);
				if (Salud <= 0.0f) DetonarCatastroficamente("Daño acumulado en sistemas expuestos");
			}
			return;
		}

		// 2. Granadas de fragmentación estándar M67 / RGD-5 (60-180g explosivo)
		if (tipo == TipoImpactoAntitanque.GranadaFrag)
		{
			if (esEscotillaZona)
			{
				// 1 sola granada dentro de escotilla abierta incapacita tripulación e incendia munición!
				_combate?.MostrarAlerta("¡GRANADA POR ESCOTILLA ABIERTA! Munición incendiada — TANQUE DESTRUIDO", 3.6f);
				DetonarCatastroficamente("Escotilla abierta");
				return;
			}
			if (esOruga)
			{
				DanioOrugas += 60.0f;
				_gestor.CrearPuffVfx(puntoImp, Vector3.Up * 1.5f, 0.35f, 1.3f, 0.45f, new Color(1.0f, 0.65f, 0.18f, 0.9f), true);
				if (!OrugasRotas && DanioOrugas >= 100.0f)
				{
					InmovilizarPorOrugas("2 granadas M67 en cadena/rueda motriz");
				}
				else
				{
					_combate?.MostrarAlerta($"ORUGAS DAÑADAS ({DanioOrugas:F0}/100%) — ¡1 granada más los parte! (Mobility Kill)", 2.4f);
				}
				return;
			}
			if (esMotorTrasero || esTechoTorreta)
			{
				DanioOpticas += 60.0f;
				DanioMotor += 58.0f;
				if (!OpticasCegadas && DanioOpticas >= 100.0f)
				{
					OpticasCegadas = true;
					_combate?.MostrarAlerta("¡ÓPTICAS Y TÉRMICOS DESTRUIDOS POR FRAG! Tanque cegado", 2.8f);
				}
				if (esMotorTrasero && !MotorDestruido && DanioMotor >= 100.0f)
				{
					InutilizarMotor("Rejillas y refrigeración destruidas por M67");
				}
				else if (!OpticasCegadas && !MotorDestruido)
				{
					_combate?.MostrarAlerta($"TECHO/MOTOR DAÑADO ({Mathf.Max(DanioMotor, DanioOpticas):F0}/100%) — 1 más lo inutiliza", 2.4f);
				}
				return;
			}
			// Frontal / Lateral: las esquirlas solo rayan la pintura y accesorios externos
			_combate?.MostrarAlerta("M67/RGD-5 NO perfora blindaje frontal — Apunta a orugas, escotilla o rejillas del motor", 2.5f);
			return;
		}

		// 3. Granada antitanque RKG-3 (carga hueca HEAT + paracaídas vertical)
		if (tipo == TipoImpactoAntitanque.GranadaRkg3)
		{
			if (esFrontal)
			{
				_combate?.MostrarAlerta("BLINDAJE FRONTAL INTACTO — RKG-3 no atraviesa el arco frontal del MBT", 2.5f);
				return;
			}
			if (TieneJaulaAntidron && esTechoTorreta && GD.Randf() < 0.48f)
			{
				TieneJaulaAntidron = false; // Deforma el chorro y arranca parte de la jaula en el primer impacto
				_gestor.CrearPuffVfx(puntoImp, Vector3.Up * 2.0f, 0.45f, 1.8f, 0.4f, new Color(1.0f, 0.72f, 0.25f, 0.92f), true);
				_combate?.MostrarAlerta("JAULA ANTIDRÓN DETUVO EL PRIMER IMPACTO RKG-3 (Jaula destruida — ¡el techo queda expuesto!)", 3.0f);
				return;
			}
			if (esOruga)
			{
				InmovilizarPorOrugas("Carga hueca RKG-3 en rodaje");
				return;
			}
			if (esTechoTorreta || esMotorTrasero)
			{
				DanioMotor += 65.0f;
				Salud -= 1050.0f;
				if (!OpticasCegadas) OpticasCegadas = true;
				if (esMotorTrasero && !MotorDestruido) InutilizarMotor("RKG-3 perforó cubierta trasera");
				if (Salud <= 0.0f)
				{
					DetonarCatastroficamente("Perforación superior RKG-3 HEAT");
				}
				else
				{
					_combate?.MostrarAlerta("¡RKG-3 PERFORÓ TECHO DEL BLINDADO! (1 impacto más lo destruye)", 2.8f);
				}
				return;
			}
			// Lateral
			Salud -= 520.0f;
			if (Salud <= 0.0f) DetonarCatastroficamente("RKG-3 lateral");
			else _combate?.MostrarAlerta("RKG-3 impactó lateral — Apunta al techo o motor para perforar", 2.4f);
			return;
		}

		// 4. Mina Antitanque C-4 (7-10 kg por carga; 2-3 cargas apiladas = 15-25 kg perforan casco)
		if (tipo == TipoImpactoAntitanque.MinaC4)
		{
			if (TieneBarreminas && CargasBarreminas > 0 && localChasis.Z < -1.5f && equivalenciaC4 < 1.8f)
			{
				CargasBarreminas--;
				_gestor.CrearPuffVfx(puntoImp, Vector3.Up * 2.5f, 0.55f, 2.2f, 0.4f, new Color(1.0f, 0.78f, 0.25f, 0.92f), true);
				_combate?.MostrarAlerta($"RODILLO BARREMINAS DETONÓ C-4 SIN DAÑOS CRÍTICOS (Quedan {CargasBarreminas} rodillos)", 2.8f);
				return;
			}
			if (equivalenciaC4 >= 1.95f || esTechoTorreta || esMotorTrasero)
			{
				// 2 a 3 cargas apiladas (15-25 kg) o carga sobre cubierta del motor perforan el casco!
				DetonarCatastroficamente(equivalenciaC4 >= 1.95f ? $"Cargas apiladas ({equivalenciaC4:F0}x C-4)" : "C-4 sobre cubierta del motor");
				return;
			}
			// 1 mina antitanque convencional: rompe cadena y ruedas al instante (el casco en V protege de brecha total)
			InmovilizarPorOrugas("Mina antitanque C-4 bajo oruga (Casco en V absorbió explosión)");
			Salud = Mathf.Max(450.0f, Salud - 480.0f);
			return;
		}

		// 5. Cohete RPG-7 convencional (carga hueca simple)
		if (tipo == TipoImpactoAntitanque.CoheteRpg)
		{
			if (esFrontal)
			{
				// No perfora el blindaje frontal compuesto/ERA, pero sí ciega cámaras térmicas, periscopios y telémetros!
				OpticasCegadas = true;
				_combate?.MostrarAlerta("¡IMPACTO FRONTAL RPG-7! Blindaje aguantó, pero ÓPTICAS/TÉRMICOS CEGADOS", 3.0f);
				return;
			}
			if (TieneJaulaAntidron && (esLateral || esMotorTrasero || esTechoTorreta) && GD.Randf() < 0.42f)
			{
				Salud -= 220.0f;
				_combate?.MostrarAlerta("BLINDAJE REJILLA DETONÓ PREMATURAMENTE EL RPG-7 (Daño reducido)", 2.6f);
				return;
			}
			if (esOruga)
			{
				InmovilizarPorOrugas("Impacto RPG-7 en orugas");
				Salud -= 320.0f;
				return;
			}
			if (esMotorTrasero)
			{
				InutilizarMotor("Impacto RPG-7 en compartimiento del motor");
				Salud -= 820.0f;
				if (Salud <= 0.0f) DetonarCatastroficamente("Incendio de motor/combustible RPG-7");
				return;
			}
			// Lateral o techo sin jaula
			Salud -= 760.0f;
			if (Salud <= 0.0f) DetonarCatastroficamente("Penetración lateral RPG-7");
			else _combate?.MostrarAlerta($"¡PENETRACIÓN LATERAL RPG-7! Blindaje restante: {Mathf.Max(0, Mathf.RoundToInt(Salud * 100.0f / SaludMax))}%", 2.4f);
			return;
		}

		// 6. Misil ATGM Moderno Top-Attack Tándem (Javelin / NLAW)
		if (tipo == TipoImpactoAntitanque.MisilAtgm)
		{
			// Cabeza en tándem detona ERA/Jaula y perfora el techo delgado -> destrucción catastrófica
			TieneJaulaAntidron = false;
			DetonarCatastroficamente("ATGM Tándem Top-Attack sobre techo de torreta");
		}
	}

	private void InmovilizarPorOrugas(string causa)
	{
		if (OrugasRotas) return;
		OrugasRotas = true;
		DanioOrugas = 100.0f;
		Velocity = Vector3.Zero;
		_rollSuspension = Mathf.DegToRad(4.5f);
		_combate?.MostrarAlerta($"¡INMOVILIZACIÓN MECÁNICA (MOBILITY KILL)! {causa}", 3.2f);
		TelemetriaLive.Info("TANQUE_ZONA", $"Mobility Kill ({Name}): {causa}");
	}

	private void InutilizarMotor(string causa)
	{
		if (MotorDestruido) return;
		MotorDestruido = true;
		DanioMotor = 100.0f;
		Velocity = Vector3.Zero;
		_combate?.MostrarAlerta($"¡MOTOR Y REFRIGERACIÓN INUTILIZADOS! {causa}", 3.2f);
		TelemetriaLive.Info("TANQUE_ZONA", $"Motor Kill ({Name}): {causa}");
	}

	private void DetonarCatastroficamente(string causa)
	{
		if (Destruido) return;
		Destruido = true;
		Salud = 0.0f;
		OrugasRotas = true;
		MotorDestruido = true;
		OpticasCegadas = true;
		Velocity = Vector3.Zero;

		if (Ocupado && _piloto != null)
		{
			var pilotoRef = _piloto;
			Vector3 off = ObtenerPuntoDesembarque();
			pilotoRef.SalirDelTanque();
			pilotoRef.GlobalPosition = off;
			pilotoRef.EyectorPorChoque(Vector3.Up * 5.0f, 80.0f, $"¡BLINDADO DESTRUIDO! {causa}");
		}

		// Efecto visual de voladura de torreta leve + explosión de munición interna
		if (_pivoteTorreta != null)
		{
			_pivoteTorreta.Position = new Vector3(0.0f, 0.28f, 0.12f);
			_pivoteTorreta.RotationDegrees += new Vector3(14.0f, 25.0f, -11.0f);
		}
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 2.2f, Vector3.Up * 5.5f, 1.4f, 6.5f, 0.55f, new Color(1.0f, 0.62f, 0.14f, 0.96f), true);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 2.8f, Vector3.Up * 6.5f, 1.6f, 8.2f, 1.6f, new Color(0.12f, 0.12f, 0.14f, 0.85f), false);
		_gestor?.Audio?.ReproducirExplosion(1.0f, 1.65f);
		_combate?.MostrarAlerta($"¡DETONACIÓN CATASTRÓFICA DE MUNICIÓN! ({causa})", 4.0f);
		TelemetriaLive.Info("TANQUE_KO", $"Tanque destruido ({Name}): {causa}");
	}

	private void ActualizarIaTanqueHostil(float dt)
	{
		if (!EsHostil || Destruido) return;
		// En ciudad pacífica (sin caos desatado por el jugador), el tanque hostil permanece estacionado en calma sin destruir edificios ni carros!
		if (_combate == null || !_combate.CaosDesatado) return;
		_iaDisparoCooldown = Mathf.Max(0.0f, _iaDisparoCooldown - dt);

		if (_jugadorCache == null || !IsInstanceValid(_jugadorCache))
		{
			_jugadorCache = GetTree()?.Root?.GetNodeOrNull<Jugador>("Mundo/Jugador");
		}
		Jugador pilotoObj = _jugadorCache;
		float distJug = pilotoObj != null ? GlobalPosition.DistanceTo(pilotoObj.GlobalPosition) : 999.0f;
		// Si el tanque hostil está lejos del jugador (tanto en PC como en móvil), dormir su patrulla/física para evitar destrucción fuera de vista, caídas de FPS y ruido
		float radioActividadIa = _esMovil ? 155.0f : 165.0f;
		if (distJug > radioActividadIa) return;

		// Patrullar o retirarse si cegado por ópticas destruidas
		if (!OrugasRotas && !MotorDestruido)
		{
			Vector3 frente = -GlobalTransform.Basis.Z;
			frente.Y = 0.0f;
			if (frente.LengthSquared() < 0.01f) frente = Vector3.Forward;
			frente = frente.Normalized();

			_iaSensorObstaculoTimer -= dt;
			_patrullaTimer -= dt;
			if (_iaSensorObstaculoTimer <= 0.0f)
			{
				_iaSensorObstaculoTimer = 0.45f;
				var space = GetWorld3D().DirectSpaceState;
				Vector3 p0 = GlobalPosition + Vector3.Up * 1.3f;
				var q = PhysicsRayQueryParameters3D.Create(p0, p0 + frente * 11.5f);
				q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
				if (space.IntersectRay(q).Count > 0)
				{
					_patrullaYawObj += Mathf.DegToRad(GD.Randf() > 0.5f ? 85.0f : -85.0f);
					_patrullaTimer = (float)GD.RandRange(2.4, 4.2);
				}
			}
			if (_patrullaTimer <= 0.0f)
			{
				_patrullaTimer = (float)GD.RandRange(3.2, 6.0);
				_patrullaYawObj += Mathf.DegToRad((float)GD.RandRange(-22.0, 22.0));
			}

			Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, _patrullaYawObj, dt * 1.15f), 0.0f);
			float velIa = OpticasCegadas ? -4.8f : (distJug < 32.0f ? 2.5f : 5.4f);
			Vector3 v = Velocity;
			v.X = frente.X * velIa;
			v.Z = frente.Z * velIa;
			if (!IsOnFloor()) v.Y -= _gravedad * dt;
			else v.Y = Mathf.Min(v.Y, 0.0f);
			Velocity = v;
			MoverConSubidaEscalon(frente, velIa, dt, 1.32f);
			AjustarPendienteTerreno(dt);

			_iaAcumEmbestida += dt;
			if (_iaAcumEmbestida >= 0.18f)
			{
				_iaAcumEmbestida = 0.0f;
				ProcesarEmbestida(frente * Mathf.Sign(velIa), Mathf.Abs(velIa), permitirDemolerEdificios: distJug < 85.0f);
			}

			// Recuperación automática si el tanque IA se atora contra esquina o escombros
			_iaTiempoAtascado += dt;
			if (_iaTiempoAtascado >= 1.35f)
			{
				_iaTiempoAtascado = 0.0f;
				if (GlobalPosition.DistanceSquaredTo(_iaUltimaPos) < 0.35f * 0.35f)
				{
					_patrullaYawObj += Mathf.DegToRad(GD.Randf() > 0.5f ? 115.0f : -115.0f);
				}
				_iaUltimaPos = GlobalPosition;
			}
		}
		else
		{
			Vector3 v = Velocity;
			if (!IsOnFloor()) v.Y -= _gravedad * dt;
			v.X = 0.0f;
			v.Z = 0.0f;
			Velocity = v;
			if (!IsOnFloor()) MoveAndSlide();
		}

		// Apuntado de torreta hostil (si las ópticas están intactas, rastrea y dispara ráfaga de aviso dentro de 95m)
		if (!OpticasCegadas && pilotoObj != null && !pilotoObj.EstaMuerto && distJug < 95.0f && _pivoteTorreta != null)
		{
			float altTarget = pilotoObj.EnVehiculo ? 1.15f : (pilotoObj.EnProne ? 0.34f : 1.12f);
			Vector3 target = pilotoObj.GlobalPosition + Vector3.Up * altTarget;
			Vector3 localAim = _chasisVisual.GlobalTransform.AffineInverse() * target;
			float tgtYaw = Mathf.Atan2(-localAim.X, -localAim.Z);
			_yawTorreta = Mathf.RotateToward(_yawTorreta, tgtYaw, Mathf.DegToRad(52.0f) * dt);
			_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

			if (_iaDisparoCooldown <= 0.0f && _bocaMg != null && Mathf.Abs(Mathf.AngleDifference(_yawTorreta, tgtYaw)) < 0.16f)
			{
				var space = GetWorld3D().DirectSpaceState;
				Vector3 ori = _bocaMg.GlobalPosition;
				var q = PhysicsRayQueryParameters3D.Create(ori, target);
				q.CollisionMask = 1;
				q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
				var hit = space.IntersectRay(q);
				bool bloqueadoPorMuro = false;
				if (hit.Count > 0)
				{
					var colH = hit["collider"].Obj;
					bool esJugOVeh = colH == pilotoObj
						|| (pilotoObj.EnVehiculo && (colH == pilotoObj.VehiculoActual || colH == pilotoObj.MotoActual || colH == pilotoObj.TanqueActual));
					if (!esJugOVeh) bloqueadoPorMuro = true;
				}
				if (!bloqueadoPorMuro)
				{
					_iaDisparoCooldown = (float)GD.RandRange(2.4, 3.8);
					Vector3 dir = (target - ori).Normalized();
					_combate?.CrearTrazadora(ori, target, esEnemiga: true);
					_gestor?.Audio?.ReproducirAmetralladoraTanque(GlobalPosition);
					if (!pilotoObj.ModoSandbox && !SistemaMisiones.EnModoMision && GD.Randf() < 0.45f)
					{
						pilotoObj.RecibirDano(pilotoObj.EnTanque ? 6.0f : 14.0f, GlobalPosition);
					}
				}
				else
				{
					_iaDisparoCooldown = 1.0f;
				}
			}
		}
	}

	private void MoverConSubidaEscalon(Vector3 dirHoriz, float velLin, float dt, float maxAlturaEscalon)
	{
		Vector3 posAntes = GlobalPosition;
		MoveAndSlide();
		if (Velocity.Y > 1.6f) Velocity = new Vector3(Velocity.X, 1.6f, Velocity.Z);

		if (Mathf.Abs(velLin) < 0.35f) return;
		Vector3 avanceReal = GlobalPosition - posAntes;
		avanceReal.Y = 0.0f;
		float esperado = Mathf.Abs(velLin) * dt;
		if (esperado < 0.01f || avanceReal.Length() >= esperado * 0.72f) return;

		bool tocoCalleOEscalon = false;
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var col = GetSlideCollision(i);
			if (col.GetCollider() is Node n && n.HasMeta("is_road_surface"))
			{
				tocoCalleOEscalon = true;
				break;
			}
			if (col.GetCollider() is Node nCol && !nCol.HasMeta("is_building_chunk") && !nCol.HasMeta("interior_building_id") && !nCol.HasMeta("destructible_building_id") && !(nCol is RigidBody3D) && Mathf.Abs(col.GetNormal().Y) < 0.65f)
			{
				tocoCalleOEscalon = true;
			}
		}
		if (!tocoCalleOEscalon) return;

		float ySueloBase = _mundo != null ? _mundo.ObtenerAlturaSuelo(posAntes.X, posAntes.Z) : posAntes.Y;
		if (posAntes.Y > ySueloBase + 1.45f) return;

		Vector3 pasoHoriz = dirHoriz * Mathf.Sign(velLin) * Mathf.Max(esperado, 0.42f);
		foreach (float h in new[] { 0.36f, Mathf.Min(0.85f, maxAlturaEscalon) })
		{
			Transform3D tArriba = GlobalTransform;
			tArriba.Origin = posAntes + Vector3.Up * h;
			if (!TestMove(tArriba, pasoHoriz))
			{
				Vector3 posSobre = tArriba.Origin + pasoHoriz;
				var space = GetWorld3D().DirectSpaceState;
				var q = PhysicsRayQueryParameters3D.Create(posSobre + Vector3.Up * 0.25f, posSobre + Vector3.Down * (h + 0.65f));
				q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
				var hit = space.IntersectRay(q);
				if (hit.Count > 0)
				{
					Vector3 hp = hit["position"].AsVector3();
					Vector3 hn = hit["normal"].AsVector3();
					if (hn.Y >= 0.72f && hp.Y - posAntes.Y >= -0.25f && hp.Y - posAntes.Y <= maxAlturaEscalon && hp.Y <= ySueloBase + 1.45f)
					{
						GlobalPosition = new Vector3(posSobre.X, hp.Y + 0.03f, posSobre.Z);
						return;
					}
				}
			}
		}
	}

	private void AjustarPendienteTerreno(float dt)
	{
		if (_chasisVisual == null) return;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 p0 = GlobalPosition + Vector3.Up * 1.4f;
		var q = PhysicsRayQueryParameters3D.Create(p0, p0 + Vector3.Down * 3.2f);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		float targetPitch = _pitchSuspension;
		float targetRoll = _rollSuspension;
		if (hit.Count > 0)
		{
			Vector3 n = hit["normal"].AsVector3();
			Vector3 localN = GlobalTransform.Basis.Inverse() * n;
			targetPitch += Mathf.Clamp(Mathf.Asin(Mathf.Clamp(localN.Z, -0.45f, 0.45f)), -0.35f, 0.35f);
			targetRoll += Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localN.X, -0.45f, 0.45f)), -0.35f, 0.35f);
		}
		Vector3 r = _chasisVisual.Rotation;
		r.X = Mathf.LerpAngle(r.X, targetPitch, dt * 8.0f);
		r.Z = Mathf.LerpAngle(r.Z, targetRoll, dt * 8.0f);
		_chasisVisual.Rotation = r;
	}

	private void ActualizarTorretaYCanon(float dt)
	{
		if (_pivoteTorreta == null || _pivoteCanon == null || _camara == null) return;

		// Con torreta anclada a la conducción (PC y móvil): fijar torreta suavemente al frente del casco
		if (!_torretaLibre)
		{
			_yawTorreta = Mathf.RotateToward(_yawTorreta, 0.0f, Mathf.DegToRad(180.0f) * dt);
			_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

			float targetPitchAnclado = Mathf.Clamp(_camPitch + 0.14f, Mathf.DegToRad(-7.0f), Mathf.DegToRad(16.0f));
			_pitchCanon = Mathf.MoveToward(_pitchCanon, targetPitchAnclado, Mathf.DegToRad(48.0f) * dt);
			_pivoteCanon.Rotation = new Vector3(_pitchCanon, 0.0f, 0.0f);
			return;
		}

		// Calcular punto lejano al que mira la cámara (rango largo 340m manteniendo caída balística realista)
		Vector3 camDir = (Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f)) * Vector3.Forward).Normalized();
		Vector3 aimWorld = _camara.GlobalPosition + camDir * 340.0f;

		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(_camara.GlobalPosition + camDir * 6.0f, aimWorld);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hp = hit["position"].AsVector3();
			if (hp.DistanceTo(GlobalPosition) > 5.0f) aimWorld = hp;
		}

		// Orientar torreta en espacio local del tanque
		Vector3 localAim = _chasisVisual.GlobalTransform.AffineInverse() * aimWorld;
		float targetYaw = Mathf.Atan2(-localAim.X, -localAim.Z);
		_yawTorreta = Mathf.RotateToward(_yawTorreta, targetYaw, Mathf.DegToRad(105.0f) * dt);
		_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

		// Elevación del cañón
		Vector3 localCanonAim = _pivoteTorreta.GlobalTransform.AffineInverse() * aimWorld - _pivoteCanon.Position;
		float distHoriz = Mathf.Max(0.5f, new Vector2(localCanonAim.X, localCanonAim.Z).Length());
		float targetPitch = Mathf.Clamp(Mathf.Atan2(localCanonAim.Y, distHoriz), Mathf.DegToRad(-7.0f), Mathf.DegToRad(20.0f));
		_pitchCanon = Mathf.MoveToward(_pitchCanon, targetPitch, Mathf.DegToRad(48.0f) * dt);
		_pivoteCanon.Rotation = new Vector3(_pitchCanon, 0.0f, 0.0f);
	}

	private void ActualizarCamara(float dt)
	{
		if (_camara == null) return;
		_camara.Fov = Mathf.Lerp(_camara.Fov, _fovObjetivo, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
		if (ModoOptica && _pivoteTorreta != null)
		{
			// Vista de artillero / comandante encima del mantelete
			Basis camBasis = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
			Vector3 posOptica = _pivoteTorreta.GlobalPosition + Vector3.Up * 2.48f + camBasis.Z * -0.45f;
			_camara.GlobalPosition = posOptica;
			_camara.GlobalBasis = camBasis;
			return;
		}

		Basis orb = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
		Vector3 pivote = GlobalPosition + Vector3.Up * 2.85f;
		Vector3 deseado = pivote + orb.Z * 9.4f + Vector3.Up * 0.65f;

		// Evitar que la cámara atraviese paredes de edificios
		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(pivote, deseado);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hp = hit["position"].AsVector3();
			Vector3 dir = (deseado - pivote).Normalized();
			deseado = hp - dir * 0.45f;
		}

		_camara.GlobalPosition = _camara.GlobalPosition.DistanceTo(deseado) > 25.0f
			? deseado
			: _camara.GlobalPosition.Lerp(deseado, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
		_camara.LookAt(pivote - orb.Z * 18.0f, Vector3.Up);
	}

	/// <summary>
	/// Devuelve exactamente el mismo origen y vector de disparo del cañón 125mm para la Mira Balística Avanzada.
	/// </summary>
	public bool ObtenerDatosBalisticosCanon(out Vector3 baseTorreta, out Vector3 bocaOrigen, out Vector3 direccionCanon, out Camera3D camara)
	{
		camara = _camara;
		if (_pivoteCanon == null || _bocaCanon == null || !IsInstanceValid(_pivoteCanon) || !IsInstanceValid(_bocaCanon))
		{
			baseTorreta = Vector3.Zero;
			bocaOrigen = Vector3.Zero;
			direccionCanon = Vector3.Forward;
			return false;
		}
		direccionCanon = -_pivoteCanon.GlobalTransform.Basis.Z.Normalized();
		baseTorreta = _pivoteCanon.GlobalPosition + direccionCanon * 1.1f;
		bocaOrigen = _bocaCanon.GlobalPosition + direccionCanon * 0.25f;
		return true;
	}

	private void DispararCanon125mm()
	{
		if (_gestor == null || _bocaCanon == null) return;
		_combate?.DesatarCaos("cañón 125mm del tanque");
		CooldownCanon = IntervaloCanon;
		_retrocesoCanon = 0.45f;
		_pitchSuspension += 0.065f;
		_piloto?.AplicarSacudida(0.55f);
		_gestor.Audio?.ReproducirDisparoTanque();

		Vector3 dir = -_pivoteCanon.GlobalTransform.Basis.Z.Normalized();
		Vector3 baseTorreta = _pivoteCanon.GlobalPosition + dir * 1.1f;
		Vector3 origen = _bocaCanon.GlobalPosition + dir * 0.25f;

		// Si hay un poste, árbol o muro pegado frente al tubo del cañón (<5m), detonarlo al instante sin atravesarlo
		var spaceC = GetWorld3D().DirectSpaceState;
		var qC = PhysicsRayQueryParameters3D.Create(baseTorreta, origen);
		var exclC = new Godot.Collections.Array<Rid> { GetRid() };
		if (_piloto != null) exclC.Add(_piloto.GetRid());
		qC.Exclude = exclC;
		var hitC = spaceC.IntersectRay(qC);
		if (hitC.Count > 0)
		{
			Vector3 posBocaImp = hitC["position"].AsVector3();
			if (hitC["collider"].Obj is Node colC)
			{
				if (colC.HasMeta("is_arboles_ambient")) _mundo?.Ambientacion?.DanarArbolEnPunto(posBocaImp, 500.0f, _gestor);
				else if (colC.HasMeta("is_postes_ambient")) _mundo?.Ambientacion?.DanarPosteEnPunto(posBocaImp, 500.0f, _gestor);
				else if (colC.HasMeta("is_semaforos_ambient")) _mundo?.Ambientacion?.DanarSemaforoEnPunto(posBocaImp, 500.0f, _gestor);
				else if (colC.HasMeta("is_mobiliario_parque")) _mundo?.ParqueSantos?.DanarMobiliarioPorCollider(colC, 500.0f, dir, _gestor);
				else if (colC.HasMeta("is_reja_parque")) _mundo?.ParqueSantos?.DanarRejaPorCollider(colC, 500.0f, dir, _gestor);
				else if (colC.HasMeta("is_estadio_destructible")) _mundo?.Estadios?.DanarModuloPorCollider(colC, 520.0f, dir * 18.0f, _gestor);
				else if (colC.HasMeta("is_carros_ambient")) _mundo?.Ambientacion?.DanarCarroEnPunto(posBocaImp, 500.0f, _gestor);
			}
			_gestor.DetonarExplosion(posBocaImp, radio: 8.8f, danoMax: 480.0f, fuerzaImpulso: 30.0f, GestorDestruccion.OrigenExplosion.CanonTanque, danoEstructuralMax: 680.0f, normalSuperficie: hitC["normal"].AsVector3(), nodoSuperficie: hitC["collider"].Obj as Node);
			return;
		}

		// Fogonazo 125mm en la boca del cañón
		_gestor.CrearPuffVfx(origen, dir * 8.0f + Vector3.Up * 0.8f, 0.55f, 2.35f, 0.20f, new Color(1.0f, 0.82f, 0.28f, 0.96f), true);
		_gestor.CrearPuffVfx(origen + dir * 0.6f, dir * 5.0f + Vector3.Up * 1.6f, 0.85f, 3.60f, 0.72f, new Color(0.65f, 0.62f, 0.58f, 0.62f), false);

		var nodo = new MeshInstance3D
		{
			Mesh = _gestor.MallaCuboUnitario,
			Scale = new Vector3(0.18f, 0.18f, 0.95f),
			Position = origen,
			MaterialOverride = _matProyectil
		};
		AddChild(nodo);
		nodo.LookAt(origen + dir, Vector3.Up);

		_proyectiles.Add(new ProyectilTanque
		{
			Nodo = nodo,
			Posicion = origen,
			// 125mm 2A46 HE-FRAG 3OF26 (real 750-850 m/s; escalado a 280 m/s para trazador visible y alcance ~840m en mapa)
			Velocidad = dir * 280.0f,
			Vida = 3.0f,
			AcumHumo = 0.0f
		});
	}

	private void DispararAmetralladora127()
	{
		if (_gestor == null || _bocaMg == null) return;
		_combate?.DesatarCaos("ametralladora del tanque");
		_cooldownMg = 0.085f;
		_gestor.Audio?.ReproducirAmetralladoraTanque();

		Vector3 dir = -_pivoteCanon.GlobalTransform.Basis.Z.Normalized();
		// Leve dispersión realista de 12.7mm
		dir = (dir + new Vector3(
			(float)GD.RandRange(-0.012, 0.012),
			(float)GD.RandRange(-0.008, 0.008),
			(float)GD.RandRange(-0.012, 0.012)
		)).Normalized();

		Vector3 origen = _bocaMg.GlobalPosition;
		_gestor.CrearPuffVfx(origen, dir * 3.0f, 0.14f, 0.42f, 0.09f, new Color(1.0f, 0.85f, 0.35f, 0.92f), true);

		var space = GetWorld3D().DirectSpaceState;
		// NSVT 12.7x108mm: ~17-18 kJ, alcance efectivo terrestre 1,200m (real 1,500-2,000m)
		Vector3 destino = origen + dir * 1200.0f;
		var q = PhysicsRayQueryParameters3D.Create(origen, destino);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		if (_piloto != null) q.Exclude.Add(_piloto.GetRid());

		var hit = space.IntersectRay(q);
		Vector3 puntoFin = hit.Count > 0 ? hit["position"].AsVector3() : destino;
		_combate?.CrearTrazadora(origen, puntoFin, esEnemiga: false);

		if (hit.Count == 0) return;

		Vector3 hitNormal = hit["normal"].AsVector3();
		Node col = hit["collider"].Obj as Node;

		if (col is EnemigoIA en)
		{
			_gestor.CrearPuffVfx(puntoFin, hitNormal * 1.5f, 0.18f, 0.55f, 0.25f, new Color(0.95f, 0.18f, 0.14f, 0.85f), true);
			bool murio = en.RecibirDano(68.0f, puntoFin, dir * 6.5f, esExplosion: false);
			_piloto?.MostrarConfirmacionImpacto(murio);
			return;
		}
		if (col is CivilPanico cvMg && !cvMg.Muerto)
		{
			_gestor.CrearPuffVfx(puntoFin, hitNormal * 1.5f, 0.18f, 0.52f, 0.24f, new Color(0.95f, 0.16f, 0.12f, 0.88f), true);
			bool murio = cvMg.RecibirDano(52.0f, puntoFin, dir * 6.5f, esExplosion: false, deJugador: true);
			_piloto?.MostrarConfirmacionImpacto(murio);
			return;
		}
		if (col is MinasGrillNpc mgMg && !mgMg.Muerto)
		{
			_gestor.CrearPuffVfx(puntoFin, hitNormal * 1.5f, 0.18f, 0.52f, 0.24f, new Color(0.95f, 0.16f, 0.12f, 0.88f), true);
			bool murio = mgMg.RecibirDano(52.0f, puntoFin, dir * 6.5f, esExplosion: false);
			_piloto?.MostrarConfirmacionImpacto(murio);
			return;
		}
		if (col is MotoUrbana motoMg)
		{
			_gestor.CrearPuffVfx(puntoFin + hitNormal * 0.05f, hitNormal * 2.5f + Vector3.Up * 0.7f, 0.24f, 0.58f, 0.24f, new Color(1.0f, 0.84f, 0.28f, 0.94f), true);
			bool dest = motoMg.RecibirDano(26.0f, puntoFin, dir * 8.0f, MotoUrbana.TipoDanoMoto.BalaPesada, desdeRed: false, origenAtacante: origen);
			_gestor.CrearMarcaBala(puntoFin, hitNormal, dir, motoMg, armaSlot: 7, esMetal: true);
			_piloto?.MostrarConfirmacionImpacto(dest);
			return;
		}
		if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano vehMg)
		{
			_gestor.CrearPuffVfx(puntoFin + hitNormal * 0.06f, hitNormal * 2.5f + Vector3.Up * 0.8f, 0.24f, 0.68f, 0.26f, new Color(1.0f, 0.72f, 0.20f, 0.92f), true);
			bool dest = vehMg.RecibirDano(26.0f, puntoFin, dir * 14.0f, VehiculoUrbano.TipoDanoVehiculo.BalaPesada, _gestor);
			if (!vehMg.Desintegrado) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, vehMg, armaSlot: 7, esMetal: true);
			_piloto?.MostrarConfirmacionImpacto(dest);
			return;
		}
		if (col != null && col.HasMeta("is_carros_ambient") && _mundo?.Ambientacion != null)
		{
			_gestor.CrearPuffVfx(puntoFin, hitNormal * 2.0f + Vector3.Up, 0.22f, 0.78f, 0.28f, new Color(1.0f, 0.65f, 0.18f, 0.90f), true);
			_gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7, esMetal: true);
			_mundo.Ambientacion.DanarCarroEnPunto(puntoFin, 26.0f, _gestor, esBala: true, permiteIgnicionIncendiaria: true);
			_piloto?.MostrarConfirmacionImpacto(false);
			return;
		}
		if (col != null && col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
		{
			bool cayo = _mundo.Ambientacion.DanarArbolEnPunto(puntoFin, 11.0f, _gestor);
			if (!cayo) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7, esMadera: true);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}
		if (col != null && col.HasMeta("is_postes_ambient") && _mundo?.Ambientacion != null)
		{
			bool cayo = _mundo.Ambientacion.DanarPosteEnPunto(puntoFin, 12.0f, _gestor);
			if (!cayo) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7, esMetal: true);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}
		if (col != null && col.HasMeta("is_semaforos_ambient") && _mundo?.Ambientacion != null)
		{
			bool cayo = _mundo.Ambientacion.DanarSemaforoEnPunto(puntoFin, 12.0f, _gestor);
			if (!cayo) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7, esMetal: true);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}
		if (col != null && col.HasMeta("is_mobiliario_parque") && _mundo?.ParqueSantos != null)
		{
			bool cayo = _mundo.ParqueSantos.DanarMobiliarioPorCollider(col, 42.0f, dir, _gestor);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}
		if (col != null && col.HasMeta("is_reja_parque") && _mundo?.ParqueSantos != null)
		{
			bool cayo = _mundo.ParqueSantos.DanarRejaPorCollider(col, 42.0f, dir, _gestor);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}
		if (col != null && col.HasMeta("is_estadio_destructible") && _mundo?.Estadios != null)
		{
			bool cayo = _mundo.Estadios.DanarModuloPorCollider(col, 46.0f, dir * 10.0f, _gestor);
			_piloto?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		_gestor.CrearPuffVfx(puntoFin + hitNormal * 0.08f, hitNormal * 1.6f + Vector3.Up * 0.8f, 0.22f, 0.78f, 0.32f, new Color(0.76f, 0.68f, 0.58f, 0.75f), false);
		if (col is PiezaEstructural pz)
		{
			// NSVT 12.7x108mm: ~100-120mm penetración en concreto -> ~24 tiros para derribar 1 panel CMU (480 HP)
			pz.RecibirDano(20.0f, puntoFin, dir * 7.5f, _gestor, true);
			if (!pz.Destruida) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, pz, armaSlot: 7);
			_piloto?.MostrarConfirmacionImpacto(pz.Destruida);
		}
		else if (col != null && col.HasMeta("is_building_chunk") && _mundo != null)
		{
			var edDest = _mundo.ConvertirADestructibleEnPunto(puntoFin, hitNormal);
			if (edDest != null)
			{
				foreach (var p in edDest.ObtenerPiezas())
				{
					if (p != null && IsInstanceValid(p) && !p.Destruida && p.GlobalPosition.DistanceSquaredTo(puntoFin) < 3.0f * 3.0f)
					{
						p.RecibirDano(20.0f, puntoFin, dir * 7.5f, _gestor, true);
						if (!p.Destruida) _gestor.CrearMarcaBala(puntoFin, hitNormal, dir, p, armaSlot: 7);
						break;
					}
				}
			}
			else
			{
				_gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7);
			}
		}
		else if (col is RigidBody3D rb)
		{
			_gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7);
			rb.Freeze = false;
			rb.ApplyImpulse(dir * 14.0f, puntoFin - rb.GlobalPosition);
		}
		else
		{
			_gestor.CrearMarcaBala(puntoFin, hitNormal, dir, col, armaSlot: 7);
		}
	}

	private void ProcesarEmbestida(Vector3 dirMov, float rapidez, bool permitirDemolerEdificios = true)
	{
		if (_gestor == null || _mundo == null) return;
		Vector3? posAudio = Ocupado ? null : GlobalPosition;
		var space = GetWorld3D().DirectSpaceState;

		Vector3 frente = GlobalPosition + dirMov * 3.15f + Vector3.Up * 1.1f;
		Vector3 lateral = GlobalTransform.Basis.X * 1.35f;

		// 1. Arrollar NPCs y civiles cercanos al casco
		if (_combate != null)
		{
			var npcs = _combate.ObtenerEnemigosVivos();
			for (int i = npcs.Count - 1; i >= 0; i--)
			{
				var en = npcs[i];
				if (en == null || !IsInstanceValid(en) || en.Muerto) continue;
				if (en.GlobalPosition.DistanceSquaredTo(GlobalPosition + dirMov * 1.4f) < 3.4f * 3.4f)
				{
					en.RecibirDano(260.0f, en.GlobalPosition, (dirMov + Vector3.Up * 0.45f) * rapidez * 1.4f, esExplosion: true);
				}
			}
		}
		var civilesTanque = _mundo?.Ambientacion?.ObtenerCivilesPanico();
		if (civilesTanque != null)
		{
			for (int i = civilesTanque.Count - 1; i >= 0; i--)
			{
				var cv = civilesTanque[i];
				if (cv == null || !IsInstanceValid(cv) || cv.Muerto) continue;
				if (cv.GlobalPosition.DistanceSquaredTo(GlobalPosition + dirMov * 1.4f) < 3.4f * 3.4f)
				{
					cv.RecibirDano(260.0f, cv.GlobalPosition, (dirMov + Vector3.Up * 0.45f) * rapidez * 1.4f, esExplosion: true);
				}
			}
		}

		// 1B. Barrido directo de área sólida del tanque contra árboles, postes, semáforos, sombrillas/farolas de parque, postes de señalización, surtidores, carros y escombros
		_gestor.EmpujarEscombrosPorTanque(GlobalPosition, dirMov, 3.95f, rapidez);
		bool aplastoVeh = _mundo.Vehiculos != null && _mundo.Vehiculos.AplicarBarridoTanque(GlobalPosition, dirMov, 3.25f, rapidez, _gestor);
		bool aplastoAmb = _mundo.Ambientacion != null && _mundo.Ambientacion.AplastarPorTanqueEnArea(GlobalPosition, dirMov, 3.25f, _gestor);
		bool aplastoParque = _mundo.ParqueSantos != null && _mundo.ParqueSantos.AplastarMobiliarioPorTanque(GlobalPosition, dirMov, 3.45f, _gestor);
		bool aplastoSenal = _mundo.Senalizacion != null && _mundo.Senalizacion.AplastarPostesPorTanque(GlobalPosition, dirMov, 3.45f, _gestor);
		if (aplastoVeh || aplastoAmb || aplastoParque || aplastoSenal)
		{
			if (_cooldownSonidoChoque <= 0.0f) { _gestor.Audio?.ReproducirAplastamientoTanque(posAudio); _cooldownSonidoChoque = 0.38f; }
			_piloto?.AplicarSacudida(0.18f);
		}

		// 1C. Contactos físicos directos de MoveAndSlide (por si tocó cualquier poste/sombrilla/árbol/edificio/escombro con el borde del casco)
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var slide = GetSlideCollision(i);
			if (slide.GetCollider() is not Node colSlide) continue;
			Vector3 shp = slide.GetPosition();
			Vector3 shn = slide.GetNormal();
			if (colSlide.HasMeta("is_arboles_ambient")) _mundo.Ambientacion?.DanarArbolEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_postes_ambient")) _mundo.Ambientacion?.DanarPosteEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_semaforos_ambient")) _mundo.Ambientacion?.DanarSemaforoEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_mobiliario_parque")) _mundo.ParqueSantos?.DanarMobiliarioPorCollider(colSlide, 200.0f, dirMov * 12.0f, _gestor);
			else if (colSlide.HasMeta("is_reja_parque")) _mundo.ParqueSantos?.DanarRejaPorCollider(colSlide, 200.0f, dirMov * 12.0f, _gestor);
			else if (permitirDemolerEdificios && colSlide.HasMeta("is_estadio_destructible")) _mundo.Estadios?.DanarModuloPorCollider(colSlide, 240.0f, dirMov * 14.0f, _gestor);
			else if (colSlide.HasMeta("is_carros_ambient")) _mundo.Ambientacion?.DanarCarroEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_surtidor_gasolina")) _mundo.Ambientacion?.DanarSurtidorEnPunto(shp, 140.0f, _gestor);
			else if (colSlide is VidrioRompible vidSlide) vidSlide.Romper(shp, dirMov, _gestor);
			else if (colSlide is CorotoReactivo corSlide) corSlide.RecibirImpacto(160.0f, shp, dirMov, _gestor, esExplosion: true);
			else if (PuertaInteractiva.ResolverDesdeCollider(colSlide) is PuertaInteractiva pSlide) pSlide.ArrancarDeBisagras((dirMov + Vector3.Up * 0.35f) * Mathf.Max(12.0f, rapidez * 1.8f), _gestor);
			else if (permitirDemolerEdificios && colSlide is PiezaEstructural pzSlide && !pzSlide.Destruida)
			{
				pzSlide.RecibirDano(980.0f, shp, (dirMov + Vector3.Up * 0.35f) * rapidez * 1.35f, _gestor, true);
			}
			else if (permitirDemolerEdificios && (colSlide.HasMeta("is_building_chunk") || colSlide.HasMeta("interior_building_id") || colSlide.HasMeta("destructible_building_id")))
			{
				var edSlide = colSlide.HasMeta("interior_building_id")
					? _mundo.ConvertirADestructiblePorId((int)colSlide.GetMeta("interior_building_id"))
					: (colSlide.HasMeta("destructible_building_id")
						? _mundo.ConvertirADestructiblePorId((int)colSlide.GetMeta("destructible_building_id"))
						: _mundo.ConvertirADestructibleEnPunto(shp, shn));
				if (edSlide != null)
				{
					foreach (var p in edSlide.ObtenerPiezas())
					{
						if (p == null || !IsInstanceValid(p) || p.Destruida) continue;
						float radP = Mathf.Max(4.6f, p.TamanoAprox.Length() * 0.65f + 1.8f);
						if (p.GlobalPosition.DistanceSquaredTo(shp) < radP * radP)
						{
							p.RecibirDano(1250.0f, shp, (dirMov + Vector3.Up * 0.35f) * rapidez * 1.35f, _gestor, false);
						}
					}
					edSlide.EvaluarIntegridad(_gestor);
				}
			}
			else if (colSlide is RigidBody3D rbSlide)
			{
				rbSlide.Freeze = false;
				rbSlide.LinearVelocity = (dirMov + Vector3.Up * 0.50f) * Mathf.Max(12.0f, rapidez * 1.25f);
			}
		}

		// 2. Raycasts frontales en abanico (5 haces altos + 3 haces bajos a altura de orugas 0.38m)
		var excl = new Godot.Collections.Array<Rid> { GetRid() };
		if (_piloto != null) excl.Add(_piloto.GetRid());

		Vector3 latMedio = lateral * 0.5f;
		var rayos = new (Vector3 off, float h)[]
		{
			(Vector3.Zero, 1.05f), (-latMedio, 1.05f), (latMedio, 1.05f), (-lateral, 1.05f), (lateral, 1.05f),
			(Vector3.Zero, 0.38f), (-lateral * 0.85f, 0.38f), (lateral * 0.85f, 0.38f)
		};
		foreach (var (off, hRay) in rayos)
		{
			Vector3 ori = GlobalPosition + off + Vector3.Up * hRay;
			Vector3 dst = ori + dirMov * 4.35f;
			var q = PhysicsRayQueryParameters3D.Create(ori, dst);
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0) continue;

			Vector3 hp = hit["position"].AsVector3();
			Vector3 hn = hit["normal"].AsVector3();
			Node col = hit["collider"].Obj as Node;

			if (col != null && col.HasMeta("is_carros_ambient") && _mundo.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarCarroEnPunto(hp, 120.0f, _gestor);
				if (_cooldownSonidoChoque <= 0.0f) { _gestor.Audio?.ReproducirAplastamientoTanque(posAudio); _cooldownSonidoChoque = 0.45f; }
				_piloto?.AplicarSacudida(0.20f);
			}
			else if (col != null && col.HasMeta("is_arboles_ambient") && _mundo.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarArbolEnPunto(hp, 120.0f, _gestor);
			}
			else if (col != null && col.HasMeta("is_postes_ambient") && _mundo.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarPosteEnPunto(hp, 120.0f, _gestor);
			}
			else if (col != null && col.HasMeta("is_semaforos_ambient") && _mundo.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarSemaforoEnPunto(hp, 120.0f, _gestor);
			}
			else if (col != null && col.HasMeta("is_mobiliario_parque") && _mundo.ParqueSantos != null)
			{
				_mundo.ParqueSantos.DanarMobiliarioPorCollider(col, 200.0f, dirMov * 12.0f, _gestor);
			}
			else if (col != null && col.HasMeta("is_reja_parque") && _mundo.ParqueSantos != null)
			{
				_mundo.ParqueSantos.DanarRejaPorCollider(col, 200.0f, dirMov * 12.0f, _gestor);
			}
			else if (permitirDemolerEdificios && col != null && col.HasMeta("is_estadio_destructible") && _mundo.Estadios != null)
			{
				_mundo.Estadios.DanarModuloPorCollider(col, 240.0f, dirMov * 14.0f, _gestor);
			}
			else if (col is VidrioRompible vidRay)
			{
				vidRay.Romper(hp, dirMov, _gestor);
			}
			else if (col is CorotoReactivo corRay)
			{
				corRay.RecibirImpacto(160.0f, hp, dirMov, _gestor, esExplosion: true);
			}
			else if (PuertaInteractiva.ResolverDesdeCollider(col) is PuertaInteractiva puertaRay)
			{
				puertaRay.ArrancarDeBisagras((dirMov + Vector3.Up * 0.35f) * Mathf.Max(12.0f, rapidez * 1.8f), _gestor);
			}
			else if (permitirDemolerEdificios && col is PiezaEstructural pz && !pz.Destruida)
			{
				pz.RecibirDano(920.0f, hp, (dirMov + Vector3.Up * 0.35f) * rapidez * 1.3f, _gestor, true);
				if (_cooldownSonidoChoque <= 0.0f) { _gestor.Audio?.ReproducirAplastamientoTanque(posAudio); _cooldownSonidoChoque = 0.45f; }
				_piloto?.AplicarSacudida(0.18f);
			}
			else if (permitirDemolerEdificios && col != null && (col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id") || col.HasMeta("destructible_building_id")))
			{
				var ed = col.HasMeta("interior_building_id")
					? _mundo.ConvertirADestructiblePorId((int)col.GetMeta("interior_building_id"))
					: (col.HasMeta("destructible_building_id")
						? _mundo.ConvertirADestructiblePorId((int)col.GetMeta("destructible_building_id"))
						: _mundo.ConvertirADestructibleEnPunto(hp, hn));
				if (ed != null)
				{
					foreach (var p in ed.ObtenerPiezas())
					{
						if (p == null || !IsInstanceValid(p) || p.Destruida) continue;
						float radP = Mathf.Max(4.6f, p.TamanoAprox.Length() * 0.65f + 1.8f);
						if (p.GlobalPosition.DistanceSquaredTo(hp) < radP * radP)
						{
							p.RecibirDano(1250.0f, hp, (dirMov + Vector3.Up * 0.35f) * rapidez * 1.3f, _gestor, false);
						}
					}
					ed.EvaluarIntegridad(_gestor);
					if (_cooldownSonidoChoque <= 0.0f) { _gestor.Audio?.ReproducirAplastamientoTanque(posAudio); _cooldownSonidoChoque = 0.45f; }
					_piloto?.AplicarSacudida(0.26f);
				}
			}
			else if (col is RigidBody3D rb)
			{
				rb.Freeze = false;
				rb.ApplyCentralImpulse((dirMov + Vector3.Up * 0.35f) * rb.Mass * rapidez * 0.9f);
			}
		}
	}

	private void ActualizarProyectiles(float dt)
	{
		if (_proyectiles.Count == 0 || _gestor == null) return;
		var space = GetWorld3D().DirectSpaceState;

		for (int i = _proyectiles.Count - 1; i >= 0; i--)
		{
			var p = _proyectiles[i];
			p.Vida -= dt;
			p.Velocidad += Vector3.Down * 6.0f * dt;

			Vector3 sig = p.Posicion + p.Velocidad * dt;
			var q = PhysicsRayQueryParameters3D.Create(p.Posicion, sig);
			var excl = new Godot.Collections.Array<Rid> { GetRid() };
			if (_piloto != null) excl.Add(_piloto.GetRid());
			q.Exclude = excl;

			var hit = space.IntersectRay(q);
			if (hit.Count > 0 || p.Vida <= 0.0f)
			{
				Vector3 posImp = hit.Count > 0 ? hit["position"].AsVector3() : sig;
				Vector3? n125 = hit.Count > 0 ? hit["normal"].AsVector3() : (Vector3?)null;
				Node col125 = hit.Count > 0 ? hit["collider"].Obj as Node : null;
				if (col125 != null)
				{
					if (col125.HasMeta("is_arboles_ambient")) _mundo?.Ambientacion?.DanarArbolEnPunto(posImp, 500.0f, _gestor);
					else if (col125.HasMeta("is_postes_ambient")) _mundo?.Ambientacion?.DanarPosteEnPunto(posImp, 500.0f, _gestor);
					else if (col125.HasMeta("is_semaforos_ambient")) _mundo?.Ambientacion?.DanarSemaforoEnPunto(posImp, 500.0f, _gestor);
					else if (col125.HasMeta("is_mobiliario_parque")) _mundo?.ParqueSantos?.DanarMobiliarioPorCollider(col125, 500.0f, p.Velocidad.Normalized() * 14.0f, _gestor);
					else if (col125.HasMeta("is_reja_parque")) _mundo?.ParqueSantos?.DanarRejaPorCollider(col125, 500.0f, p.Velocidad.Normalized() * 14.0f, _gestor);
					else if (col125.HasMeta("is_estadio_destructible")) _mundo?.Estadios?.DanarModuloPorCollider(col125, 520.0f, p.Velocidad.Normalized() * 18.0f, _gestor);
					else if (col125.HasMeta("is_carros_ambient")) _mundo?.Ambientacion?.DanarCarroEnPunto(posImp, 500.0f, _gestor);
				}
				if (p.Nodo != null && IsInstanceValid(p.Nodo)) p.Nodo.QueueFree();
				_proyectiles.RemoveAt(i);

				// 125mm HE-FRAG 3OF26 (~3.4-5.2 kg A-IX-2): onda HE realista ~8.8m, brecha muros de bloque (~680 HP) sin evaporar media cuadra
				_gestor.DetonarExplosion(posImp, radio: 8.8f, danoMax: 480.0f, fuerzaImpulso: 30.0f, GestorDestruccion.OrigenExplosion.CanonTanque, danoEstructuralMax: 680.0f, normalSuperficie: n125, nodoSuperficie: col125);
				continue;
			}

			p.Posicion = sig;
			if (p.Nodo != null && IsInstanceValid(p.Nodo))
			{
				p.Nodo.GlobalPosition = sig;
				if (p.Velocidad.LengthSquared() > 0.1f)
				{
					p.Nodo.LookAt(sig + p.Velocidad, Vector3.Up);
				}
			}

			p.AcumHumo += dt;
			if (p.AcumHumo >= 0.025f)
			{
				p.AcumHumo = 0.0f;
				_gestor.CrearPuffVfx(sig, Vector3.Up * 0.7f, 0.25f, 1.45f, 0.45f, new Color(0.88f, 0.84f, 0.78f, 0.56f), false);
			}
		}
	}
}

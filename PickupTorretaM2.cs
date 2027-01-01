using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Pickup táctica física real (CharacterBody3D) con torreta Browning M2 .50 Cal montada atrás en la tolva
/// en vista 1ª persona (extraída de willys_jeep_us_army.glb de o_s_s_vr).
///   - Piloto automático inteligente de nivel profesional (spline Bézier suavizado, regulación de distancia,
///     anticipación de curvas, evasión de tráfico/granadas, luces de freno y antiatasco garantizado).
///   - También mantiene compatibilidad con modo manual si ConduccionAutomatica = false.
///   - Colisiones reales vía MoveAndSlide() contra edificios, muros y autos (nunca atraviesa estructuras).
///   - Torreta M2 .50 Cal giroestabilizada independiente (-145°..+145° horizontal, -22°..+38° vertical) con retroceso y cámara 1P.
/// </summary>
public partial class PickupTorretaM2 : CharacterBody3D
{
	private struct PuntoRutaAuto
	{
		public Vector2 Pos;
		public Vector2 Dir;
		public float DistAcum;
		public float Curvatura;
		public float MargenLat;
	}

	public bool ConduccionAutomatica { get; set; } = true;
	public float DistanciaRecorridaAuto => _distAuto;
	public float LongitudRutaAuto => _longRutaAuto;
	public bool EsquivandoGranada => _esquivandoGranada;
	public int DisparosRealizados { get; private set; } = 0;
	public float CalorCanonVisual { get; private set; } = 0.0f;

	public bool Ocupado { get; private set; } = false;
	public bool Volcado { get; private set; } = false;
	public bool EnVolcadura { get; private set; } = false;
	public bool PausaCinematica { get; set; } = false;
	public float VelocidadActual => _velocidadLineal;
	public bool EstaLentaOAtascada => Ocupado && !EnVolcadura && !Volcado && !PausaCinematica && _velocidadLineal < 9.5f;
	public float Salud { get; private set; } = 320.0f;
	public float SaludMax { get; private set; } = 320.0f;
	public float MultiplicadorZoom => _zoomMult;
	public Camera3D CamaraTorreta => _camara;
	public Vector3 ObtenerPosicionBocaM2() => _muzzlePoint != null ? _muzzlePoint.GlobalPosition : GlobalPosition + Vector3.Up * 2.15f;
	public void EstablecerCamaraActiva(bool activa) { if (_camara != null) _camara.Current = activa; }
	public Func<Node, Vector3, Vector3, float, bool> CallbackImpactoBalaMision;

	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Jugador _piloto;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
	private bool _esMovil = false;

	private Node3D _visualRoot;
	private Node3D _chasisVisual;
	private Node3D _choferVisual;
	private Vector3 _posPrev;
	private Vector3 _posCurr;
	private float _yawPrev;
	private float _yawCurr;
	private Node3D _ruedaFL;
	private Node3D _ruedaFR;
	private Node3D _ruedaRL;
	private Node3D _ruedaRR;
	private float _radioRueda = 0.376f;
	private float _rollVisual = 0.0f;
	private float _pitchVisual = 0.0f;
	private float _pendientePitchSuelo = 0.0f;
	private float _pendienteRollSuelo = 0.0f;
	private float _steerActual = 0.0f;

	// Torreta Browning M2 .50 Cal
	private Node3D _torretaBase;
	private Node3D _turretYawPivot;
	private Node3D _turretPitchPivot;
	private Node3D _m2RecoilNode;
	private Node3D _muzzlePoint;
	private MeshInstance3D _flashBoca;
	private Node3D _gunnerCamAnchor;
	private Camera3D _camara;

	private float _turretYaw = 0.0f;
	private float _turretPitch = -0.02f;
	private float _recoilOffset = 0.0f;
	private float _flashTimer = 0.0f;
	private float _cooldownDisparo = 0.0f;
	private float _fovObjetivo = 70.0f;
	private float _zoomMult = 1.0f;

	// Movimiento físico real + sistema de "tumbo" (suspensión gráfica/física al pasar sobre postes, escombros, cercas y autos)
	private float _velocidadLineal = 0.0f;
	private float _cooldownImpacto = 0.0f;
	private float _cooldownChirrido = 0.0f;
	private float _cooldownTumbo = 0.0f;
	private float _acumHumo = 0.0f;
	private float _tumboY = 0.0f;
	private float _tumboVelY = 0.0f;
	private float _tumboPitch = 0.0f;
	private float _tumboVelPitch = 0.0f;
	private float _tumboRoll = 0.0f;
	private float _tumboVelRoll = 0.0f;
	private float _tumboCamKick = 0.0f;
	private float _tumboSegundoEjeTimer = -1.0f;
	private float _tumboSegundoEjeInt = 0.0f;
	private float _tumboSegundoEjeLado = 1.0f;
	private readonly HashSet<ulong> _excepcionesColision = new();

	// Piloto automático inteligente (spline Bézier + sensores + evasión de granadas)
	private readonly List<PuntoRutaAuto> _rutaAuto = new();
	private float _longRutaAuto = 0.0f;
	private int _idxRutaAuto = 0;
	private float _distAuto = 0.0f;
	private float _latActual = 0.0f;
	private float _latObj = 0.0f;
	private float _latCarrilLibre = 0.0f;
	private float _tiempoAuto = 0.0f;
	private float _tiempoAtascadoAuto = 0.0f;
	private float _ultDistAuto = 0.0f;
	private float _tiempoSinProgresoAuto = 0.0f;
	private float _acumSensoresAuto = 0.0f;
	private bool _esquivandoGranada = false;
	private Vector3 _posObjetivoAuto = Vector3.Zero;
	private float _distRutaObjAuto = 0.0f;
	private float _longRutaObjAuto = 0.0f;
	private bool _objDetenidoAuto = false;
	private bool _hayObjetivoAuto = false;
	private Vector3? _posGranadaAuto = null;
	private float? _latGranadaAuto = null;
	private float? _distRutaGranadaAuto = null;

	// Volcadura cinemática por impacto directo de granada
	private float _volcaduraTimer = 0.0f;
	private float _volcaduraDuracion = 1.55f;
	private Vector3 _volcaduraVel = Vector3.Zero;
	private float _volcaduraLado = 1.0f;
	private Action _alTerminarVolcadura;

	// Audio pool para .50 Cal (cadencia 0.105s)
	private const int AudioPoolSize = 4;
	private readonly AudioStreamPlayer[] _audioM2Pool = new AudioStreamPlayer[AudioPoolSize];
	private int _audioM2Idx = 0;

	// Luces delanteras/traseras
	private StandardMaterial3D _matFaroDel;
	private StandardMaterial3D _matLuzTras;
	private MeshInstance3D _hazIzq;
	private MeshInstance3D _hazDer;
	private SpotLight3D _spotFaroPc;
	private bool _lucesActivas = false;

	public void Inicializar(Mundo mundo, GestorDestruccion gestor, GestorCombate combate, Vector3 pos, float yawRad)
	{
		_mundo = mundo;
		_gestor = gestor;
		_combate = combate;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		Name = "PickupTorretaM2";
		CollisionLayer = 1;
		CollisionMask = 1;
		FloorMaxAngle = Mathf.DegToRad(50.0f);
		FloorSnapLength = 0.65f;
		MaxSlides = 6;
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);

		ConstruirColision();
		ConstruirChasisPickup();
		ConstruirTorretaM2();
		ConstruirLuces();
		ConstruirAudio();
		AjustarAsientoYSlope4Ruedas(inmediato: true, dt: 0.016f);
		SincronizarVisualInmediato();
	}

	/// <summary>
	/// Muestrea la altura real del pavimento bajo las 4 ruedas (FL/FR/RL/RR) para que ninguna llanta
	/// se hunda en calles con pendiente ni flote al estar estacionada o en persecución.
	/// </summary>
	private void AjustarAsientoYSlope4Ruedas(bool inmediato, float dt)
	{
		if (_mundo == null) return;
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.001f) fwd = Vector3.Forward;
		else fwd = fwd.Normalized();
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);

		Vector3 pBase = GlobalPosition;
		// Posiciones reales de los 4 cauchos en car_pickup.glb (FL/FR Z=-1.72, RL/RR Z=+1.48, X=±0.82)
		Vector3 pFL = pBase + fwd * 1.72f - right * 0.82f;
		Vector3 pFR = pBase + fwd * 1.72f + right * 0.82f;
		Vector3 pRL = pBase - fwd * 1.48f - right * 0.82f;
		Vector3 pRR = pBase - fwd * 1.48f + right * 0.82f;

		float yFL = _mundo.ObtenerAlturaSuelo(pFL.X, pFL.Z);
		float yFR = _mundo.ObtenerAlturaSuelo(pFR.X, pFR.Z);
		float yRL = _mundo.ObtenerAlturaSuelo(pRL.X, pRL.Z);
		float yRR = _mundo.ObtenerAlturaSuelo(pRR.X, pRR.Z);
		float yCen = _mundo.ObtenerAlturaSuelo(pBase.X, pBase.Z);

		float yFrente = (yFL + yFR) * 0.5f;
		float yAtras = (yRL + yRR) * 0.5f;
		float yIzq = (yFL + yRL) * 0.5f;
		float yDer = (yFR + yRR) * 0.5f;

		// Altura de contacto sin hundir ningún caucho (ligero +0.03m sobre el plano medio/máximo de los ejes)
		float yPlano = (yFrente + yAtras) * 0.5f;
		float yObj = Mathf.Max(yCen, yPlano) + 0.03f;
		// En Godot con -Z adelante, pitch positivo (+X) sube la trompa (yFrente > yAtras)
		float pitchObj = Mathf.Clamp(Mathf.Atan2(yFrente - yAtras, 3.20f), -0.32f, 0.32f);
		// Roll positivo (+Z) sube el lado derecho (yDer > yIzq)
		float rollObj = Mathf.Clamp(Mathf.Atan2(yDer - yIzq, 1.64f), -0.26f, 0.26f);

		if (inmediato)
		{
			GlobalPosition = new Vector3(pBase.X, yObj, pBase.Z);
			_pendientePitchSuelo = pitchObj;
			_pendienteRollSuelo = rollObj;
			if (_chasisVisual != null)
			{
				_chasisVisual.Rotation = new Vector3(_pendientePitchSuelo, 0.0f, _pendienteRollSuelo);
			}
		}
		else
		{
			float k = Mathf.Clamp(dt * 18.0f, 0.0f, 1.0f);
			GlobalPosition = new Vector3(pBase.X, Mathf.Lerp(pBase.Y, yObj, k), pBase.Z);
			_pendientePitchSuelo = Mathf.Lerp(_pendientePitchSuelo, pitchObj, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
			_pendienteRollSuelo = Mathf.Lerp(_pendienteRollSuelo, rollObj, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
		}
	}

	public override void _Ready()
	{
		SincronizarVisualInmediato();
	}

	private void SincronizarVisualInmediato()
	{
		_posPrev = GlobalPosition;
		_posCurr = GlobalPosition;
		_yawPrev = Rotation.Y;
		_yawCurr = Rotation.Y;
		if (_visualRoot != null)
		{
			_visualRoot.GlobalPosition = _posCurr;
			_visualRoot.Rotation = new Vector3(0.0f, _yawCurr, 0.0f);
		}
	}

	public override void _Process(double delta)
	{
		float dtReal = Mathf.Clamp((float)delta / Mathf.Max(0.15f, (float)Engine.TimeScale), 0.001f, 0.06f);
		if (_visualRoot != null)
		{
			if (Engine.PhysicsTicksPerSecond >= 55)
			{
				_visualRoot.GlobalPosition = _posCurr;
				_visualRoot.Rotation = new Vector3(0.0f, _yawCurr, 0.0f);
			}
			else
			{
				float f = Mathf.Clamp((float)Engine.GetPhysicsInterpolationFraction(), 0.0f, 1.0f);
				_visualRoot.GlobalPosition = _posPrev.Lerp(_posCurr, f);
				_visualRoot.Rotation = new Vector3(0.0f, Mathf.LerpAngle(_yawPrev, _yawCurr, f), 0.0f);
			}
		}
		if (Ocupado && _camara != null)
		{
			_camara.Fov = Mathf.Lerp(_camara.Fov, _fovObjetivo, Mathf.Clamp(dtReal * 10.0f, 0.0f, 1.0f));
		}
	}

	private void ConstruirColision()
	{
		// Caja elevada (despeje inferior 0.49m): aceras/brocales/costuras pasan por debajo suavemente
		// a costo 0 ms de física, mientras edificios, muros, autos y rejas (> 0.49m) siguen 100% sólidos.
		AddChild(new CollisionShape3D
		{
			Name = "ColisionPickup",
			Position = new Vector3(0.0f, 1.15f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(1.96f, 1.32f, 4.75f) },
		});
	}

	private void ConstruirChasisPickup()
	{
		_visualRoot = new Node3D { Name = "VisualRoot", TopLevel = true };
		AddChild(_visualRoot);
		_chasisVisual = new Node3D { Name = "ChasisVisual" };
		_visualRoot.AddChild(_chasisVisual);

		const string rutaPickup = "res://assets/models/vehicles/car_pickup.glb";
		if (ResourceLoader.Exists(rutaPickup))
		{
			var sc = ResourceLoader.Load<PackedScene>(rutaPickup);
			if (sc != null)
			{
				var inst = sc.Instantiate<Node3D>();
				_chasisVisual.AddChild(inst);
				TenirCarroceria(inst, new Color(0.18f, 0.34f, 0.56f));
				DesactivarSombrasRecursivo(inst);
				_ruedaFL = BuscarNodoContiene(inst, "Wheel_FL");
				_ruedaFR = BuscarNodoContiene(inst, "Wheel_FR");
				_ruedaRL = BuscarNodoContiene(inst, "Wheel_RL");
				_ruedaRR = BuscarNodoContiene(inst, "Wheel_RR");
			}
		}
		else
		{
			_chasisVisual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.0f, 1.55f, 4.8f) },
				Position = new Vector3(0.0f, 0.85f, 0.0f),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.34f, 0.56f), Roughness = 0.45f },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		// Conductor aliado al volante
		_choferVisual = new Node3D { Name = "ChoferAliado", Position = new Vector3(-0.42f, 0.55f, -0.35f) };
		var matR = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.22f, 0.28f), Roughness = 0.85f };
		var matP = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.58f, 0.44f), Roughness = 0.80f };
		_choferVisual.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.56f, 0.24f) }, Position = new Vector3(0, 0.35f, 0), MaterialOverride = matR, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_choferVisual.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.24f, 0.24f) }, Position = new Vector3(0, 0.78f, 0), MaterialOverride = matP, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(_choferVisual);
	}

	private void ConstruirTorretaM2()
	{
		// Contenedor montado sobre _visualRoot (giroestabilizado: el chasis se inclina abajo sin sacudir la mira M2)
		_torretaBase = new Node3D
		{
			Name = "TorretaM2Base",
			Position = new Vector3(0.0f, 1.05f, 1.42f),
			Rotation = new Vector3(0.0f, Mathf.Pi * 0.5f, 0.0f),
		};
		_visualRoot.AddChild(_torretaBase);

		// Pivote Yaw horizontal centrado en el pedestal de la tolva
		_turretYawPivot = new Node3D { Name = "TurretYawPivot", Position = new Vector3(0.0f, 0.48f, 0.0f) };
		_torretaBase.AddChild(_turretYawPivot);

		// Pivote Pitch en muñones superiores (alineado con willys_jeep.gd)
		_turretPitchPivot = new Node3D { Name = "TurretPitchPivot", Position = new Vector3(-0.143f, 0.5215f, 0.0f) };
		_turretYawPivot.AddChild(_turretPitchPivot);

		_m2RecoilNode = new Node3D { Name = "M2RecoilNode" };
		_turretPitchPivot.AddChild(_m2RecoilNode);

		const string rutaM2 = "res://assets/models/weapons/browning_m2_turret.glb";
		bool cargada = false;
		if (ResourceLoader.Exists(rutaM2))
		{
			var sc = ResourceLoader.Load<PackedScene>(rutaM2);
			if (sc != null)
			{
				var rootM2 = sc.Instantiate<Node3D>();
				rootM2.Name = "BrowningM2Glb";
				// Compensar posición original del pedestal Cylinder.005 (-0.957, 0.04, -0.0151) en willys_jeep_us_army.glb
				rootM2.Position = new Vector3(0.957f, -0.04f, 0.0151f);
				_torretaBase.AddChild(rootM2);
				DesactivarSombrasRecursivo(rootM2);
				AclararMaterialesMetalM2(rootM2);

				var m2Fork = BuscarNodoExacto(rootM2, "M2_01");
				var m2Gun = BuscarNodoExacto(rootM2, "M2_00");
				var m2Ammo = BuscarNodoExacto(rootM2, "M2_02");

				// Reparentar respetando la transformada global exacta (con ambos ya dentro del árbol)
				if (m2Fork != null) m2Fork.Reparent(_turretYawPivot, true);
				if (m2Ammo != null) m2Ammo.Reparent(_turretPitchPivot, true);
				if (m2Gun != null) m2Gun.Reparent(_m2RecoilNode, true);
				cargada = (m2Gun != null);
			}
		}

		if (!cargada)
		{
			// Fallback geométrico sólido si faltara el GLB
			var matAcero = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.19f), Roughness = 0.48f, Metallic = 0.72f };
			_torretaBase.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.09f, Height = 0.56f }, Position = new Vector3(0, 0.28f, 0), MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			_m2RecoilNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.85f, 0.16f, 0.16f) }, Position = new Vector3(-0.08f, 0.0f, 0.0f), MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			_m2RecoilNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.036f, Height = 1.15f }, Position = new Vector3(0.88f, 0.02f, 0.0f), Rotation = new Vector3(0, 0, Mathf.Pi * 0.5f), MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}

		// Punta del cañón + flash de boca
		_muzzlePoint = new Node3D { Name = "M2MuzzlePoint", Position = new Vector3(1.5024f, 0.0198f, -0.0018f) };
		_m2RecoilNode.AddChild(_muzzlePoint);
		_flashBoca = new MeshInstance3D
		{
			Name = "FlashBocaM2",
			Mesh = new SphereMesh { Radius = 0.16f, Height = 0.30f, RadialSegments = 6, Rings = 4 },
			Position = new Vector3(0.08f, 0.0f, 0.0f),
			Scale = new Vector3(1.8f, 0.85f, 0.85f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.86f, 0.32f),
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		_muzzlePoint.AddChild(_flashBoca);

		// Cámara de artillero 1ª persona detrás de las miras de hierro (-Z de Camera3D -> +X del cañón)
		_gunnerCamAnchor = new Node3D
		{
			Name = "GunnerCameraAnchor",
			Position = new Vector3(-1.12f, 0.28f, 0.002f),
			RotationDegrees = new Vector3(0.0f, -90.0f, 0.0f),
		};
		_turretPitchPivot.AddChild(_gunnerCamAnchor);

		_camara = new Camera3D
		{
			Name = "CamaraTorretaM2",
			Current = false,
			Fov = 70.0f,
			Near = 0.06f,
			Far = _esMovil ? 180.0f : 1200.0f,
		};
		_gunnerCamAnchor.AddChild(_camara);
	}

	private void ConstruirLuces()
	{
		_matFaroDel = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.96f, 0.94f, 0.86f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.94f, 0.78f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.18f,
		};
		_matLuzTras = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.45f, 0.05f, 0.05f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.12f, 0.08f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.22f,
		};
		var meshDel = new BoxMesh { Size = new Vector3(0.22f, 0.11f, 0.04f) };
		var meshTras = new BoxMesh { Size = new Vector3(0.18f, 0.11f, 0.04f) };
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(-0.58f, 0.78f, -2.42f), MaterialOverride = _matFaroDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(0.58f, 0.78f, -2.42f), MaterialOverride = _matFaroDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(-0.62f, 0.80f, 2.46f), MaterialOverride = _matLuzTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(0.62f, 0.80f, 2.46f), MaterialOverride = _matLuzTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var matHaz = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.94f, 0.72f, 0.11f),
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var meshHaz = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.76f, Height = 5.6f, RadialSegments = 8 };
		_hazIzq = new MeshInstance3D { Mesh = meshHaz, Position = new Vector3(-0.72f, 0.70f, -5.30f), Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f), MaterialOverride = matHaz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
		_hazDer = new MeshInstance3D { Mesh = meshHaz, Position = new Vector3(0.72f, 0.70f, -5.30f), Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f), MaterialOverride = matHaz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
		_chasisVisual.AddChild(_hazIzq);
		_chasisVisual.AddChild(_hazDer);

		if (!_esMovil)
		{
			_spotFaroPc = new SpotLight3D
			{
				Position = new Vector3(0.0f, 0.92f, -2.55f),
				Rotation = new Vector3(Mathf.DegToRad(-7.0f), 0.0f, 0.0f),
				LightColor = new Color(1.0f, 0.94f, 0.78f),
				LightEnergy = 2.8f,
				SpotRange = 30.0f,
				SpotAngle = 38.0f,
				ShadowEnabled = false,
				Visible = false,
			};
			_chasisVisual.AddChild(_spotFaroPc);
		}
	}

	private void ConstruirAudio()
	{
		AudioStream stream = null;
		const string rutaWav = "res://assets/audio/mision1/m2_50cal_shot.wav";
		if (ResourceLoader.Exists(rutaWav))
		{
			stream = ResourceLoader.Load<AudioStream>(rutaWav);
		}
		for (int i = 0; i < AudioPoolSize; i++)
		{
			var p = new AudioStreamPlayer { Name = $"AudioM2_{i}", Stream = stream, VolumeDb = 1.5f };
			AddChild(p);
			_audioM2Pool[i] = p;
		}
	}

	public void EstablecerLucesEncendidas(bool encender)
	{
		if (_lucesActivas == encender) return;
		_lucesActivas = encender;
		if (_matFaroDel != null) _matFaroDel.EmissionEnergyMultiplier = encender ? 3.8f : 0.0f;
		if (_matLuzTras != null) _matLuzTras.EmissionEnergyMultiplier = encender ? 2.6f : 0.0f;
		if (_hazIzq != null) _hazIzq.Visible = encender;
		if (_hazDer != null) _hazDer.Visible = encender;
		if (_spotFaroPc != null) _spotFaroPc.Visible = encender;
	}

	public void ConfigurarRutaAutopiloto(Vector2[] waypoints)
	{
		_rutaAuto.Clear();
		_longRutaAuto = 0.0f;
		_idxRutaAuto = 0;
		_distAuto = 0.0f;
		_latActual = 0.0f;
		_latObj = 0.0f;
		_latCarrilLibre = 0.0f;
		_tiempoAuto = 0.0f;
		_tiempoAtascadoAuto = 0.0f;
		_acumSensoresAuto = 0.0f;
		_esquivandoGranada = false;

		if (waypoints == null || waypoints.Length < 2) return;

		// 1. Suavizar esquinas con empalme Bézier cuadrático (curvas reales sin quiebres bruscos)
		var curvaPts = new List<Vector2>(512);
		curvaPts.Add(waypoints[0]);

		for (int i = 1; i < waypoints.Length - 1; i++)
		{
			Vector2 pPrev = waypoints[i - 1];
			Vector2 pCurr = waypoints[i];
			Vector2 pNext = waypoints[i + 1];
			Vector2 vPrev = pCurr - pPrev;
			Vector2 vNext = pNext - pCurr;
			float lenPrev = vPrev.Length();
			float lenNext = vNext.Length();
			if (lenPrev < 0.5f || lenNext < 0.5f)
			{
				curvaPts.Add(pCurr);
				continue;
			}
			Vector2 dPrev = vPrev / lenPrev;
			Vector2 dNext = vNext / lenNext;
			float dot = Mathf.Clamp(dPrev.Dot(dNext), -1.0f, 1.0f);
			float turnRad = Mathf.Acos(dot);

			if (turnRad > Mathf.DegToRad(10.0f))
			{
				float rMax = (lenPrev < 28.0f || lenNext < 28.0f) ? 6.0f : 11.0f;
				float r = Mathf.Min(rMax, Mathf.Min(lenPrev * 0.35f, lenNext * 0.35f));
				Vector2 pA = pCurr - dPrev * r;
				Vector2 pB = pCurr + dNext * r;
				int pasos = Mathf.Clamp(Mathf.CeilToInt(turnRad * 10.0f), 4, 14);
				for (int s = 0; s <= pasos; s++)
				{
					float t = (float)s / pasos;
					float u = 1.0f - t;
					Vector2 q = u * u * pA + 2.0f * u * t * pCurr + t * t * pB;
					if (curvaPts[curvaPts.Count - 1].DistanceTo(q) > 0.25f)
						curvaPts.Add(q);
				}
			}
			else
			{
				curvaPts.Add(pCurr);
			}
		}
		Vector2 lastWp = waypoints[waypoints.Length - 1];
		if (curvaPts[curvaPts.Count - 1].DistanceTo(lastWp) > 0.25f)
			curvaPts.Add(lastWp);

		// 2. Remuestrear cada ~2.0 m para lookup O(1) rápido y preciso
		var densos = new List<Vector2>(768);
		densos.Add(curvaPts[0]);
		const float pasoM = 2.0f;
		float remanente = 0.0f;
		for (int i = 0; i < curvaPts.Count - 1; i++)
		{
			Vector2 a = curvaPts[i];
			Vector2 b = curvaPts[i + 1];
			float segLen = a.DistanceTo(b);
			if (segLen < 0.001f) continue;
			Vector2 dir = (b - a) / segLen;
			float cursor = pasoM - remanente;
			while (cursor <= segLen)
			{
				densos.Add(a + dir * cursor);
				cursor += pasoM;
			}
			remanente = segLen - (cursor - pasoM);
		}
		if (densos[densos.Count - 1].DistanceTo(curvaPts[curvaPts.Count - 1]) > 0.4f)
			densos.Add(curvaPts[curvaPts.Count - 1]);

		// 3. Calcular tangentes, distancia acumulada, curvatura y margen lateral seguro
		float distAcum = 0.0f;
		for (int i = 0; i < densos.Count; i++)
		{
			if (i > 0) distAcum += densos[i - 1].DistanceTo(densos[i]);
			Vector2 d;
			if (i == 0) d = (densos[1] - densos[0]).Normalized();
			else if (i == densos.Count - 1) d = (densos[i] - densos[i - 1]).Normalized();
			else d = (densos[i + 1] - densos[i - 1]).Normalized();
			if (d.LengthSquared() < 0.001f) d = Vector2.Right;

			_rutaAuto.Add(new PuntoRutaAuto
			{
				Pos = densos[i],
				Dir = d,
				DistAcum = distAcum,
				Curvatura = 0.0f,
				MargenLat = 2.55f,
			});
		}
		_longRutaAuto = distAcum;

		for (int i = 0; i < _rutaAuto.Count; i++)
		{
			int iBack = Mathf.Max(0, i - 3);
			int iFwd = Mathf.Min(_rutaAuto.Count - 1, i + 4);
			float dAng = Mathf.Abs(Mathf.Wrap(
				Mathf.Atan2(_rutaAuto[iFwd].Dir.Y, _rutaAuto[iFwd].Dir.X) -
				Mathf.Atan2(_rutaAuto[iBack].Dir.Y, _rutaAuto[iBack].Dir.X),
				-Mathf.Pi, Mathf.Pi));
			float span = Mathf.Max(1.0f, _rutaAuto[iFwd].DistAcum - _rutaAuto[iBack].DistAcum);
			float curv = dAng / span;

			float margen = 2.55f;
			if (curv > 0.035f)
			{
				margen = Mathf.Lerp(2.55f, 1.30f, Mathf.Clamp((curv - 0.035f) / 0.065f, 0.0f, 1.0f));
			}
			// Tramo final (aproximación al clímax / cruce estrecho): ceñir margen lateral suavemente en los últimos 85m
			if (_longRutaAuto > 200.0f && _rutaAuto[i].DistAcum > _longRutaAuto - 85.0f)
			{
				float tEstrecho = Mathf.Clamp((_rutaAuto[i].DistAcum - (_longRutaAuto - 85.0f)) / 55.0f, 0.0f, 1.0f);
				margen = Mathf.Min(margen, Mathf.Lerp(2.55f, 1.35f, tEstrecho));
			}

			var pt = _rutaAuto[i];
			pt.Curvatura = curv;
			pt.MargenLat = margen;
			_rutaAuto[i] = pt;
		}
	}

	public void ActualizarObjetivoAutopiloto(
		Vector3 posObjetivo,
		float distRutaObj,
		float longRutaObj,
		bool objDetenido,
		Vector3? posGranada,
		float? latGranada,
		float? distRutaGranada)
	{
		_hayObjetivoAuto = true;
		_posObjetivoAuto = posObjetivo;
		_distRutaObjAuto = distRutaObj;
		_longRutaObjAuto = longRutaObj;
		_objDetenidoAuto = objDetenido;
		_posGranadaAuto = posGranada;
		_latGranadaAuto = latGranada;
		_distRutaGranadaAuto = distRutaGranada;
	}

	private Vector2 MuestrearPosAuto(float distObjetivo, out Vector2 dirOut)
	{
		if (_rutaAuto.Count == 0)
		{
			dirOut = Vector2.Right;
			return new Vector2(GlobalPosition.X, GlobalPosition.Z);
		}
		float d = Mathf.Clamp(distObjetivo, 0.0f, _longRutaAuto);
		int idx = _idxRutaAuto;
		while (idx < _rutaAuto.Count - 2 && _rutaAuto[idx + 1].DistAcum < d) idx++;
		while (idx > 0 && _rutaAuto[idx].DistAcum > d) idx--;
		var a = _rutaAuto[idx];
		var b = _rutaAuto[Mathf.Min(_rutaAuto.Count - 1, idx + 1)];
		float seg = b.DistAcum - a.DistAcum;
		float t = seg > 0.001f ? Mathf.Clamp((d - a.DistAcum) / seg, 0.0f, 1.0f) : 0.0f;
		dirOut = a.Dir.Lerp(b.Dir, t).Normalized();
		if (dirOut.LengthSquared() < 0.001f) dirOut = a.Dir;
		return a.Pos.Lerp(b.Pos, t);
	}

	private float ObtenerCurvaturaAdelante(float dInicio, float dFin)
	{
		float maxCurv = 0.0f;
		int i = _idxRutaAuto;
		while (i < _rutaAuto.Count && _rutaAuto[i].DistAcum < dInicio) i++;
		while (i < _rutaAuto.Count && _rutaAuto[i].DistAcum <= dFin)
		{
			if (_rutaAuto[i].Curvatura > maxCurv) maxCurv = _rutaAuto[i].Curvatura;
			i++;
		}
		return maxCurv;
	}

	private float ElegirCarrilLibreSensores(float margenLat)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return _latCarrilLibre;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);

		var excl = new Godot.Collections.Array<Rid> { GetRid() };
		if (_piloto != null && GodotObject.IsInstanceValid(_piloto)) excl.Add(_piloto.GetRid());

		float[] carriles = { -Mathf.Min(2.1f, margenLat), 0.0f, Mathf.Min(2.1f, margenLat) };
		bool[] libre = new bool[3];
		for (int c = 0; c < 3; c++)
		{
			Vector3 latOff = right * carriles[c];
			Vector3 ori = GlobalPosition + Vector3.Up * 1.0f + fwd * 3.5f + latOff;
			Vector3 dst = GlobalPosition + Vector3.Up * 1.0f + fwd * 24.0f + latOff;
			var q = PhysicsRayQueryParameters3D.Create(ori, dst);
			q.CollisionMask = 1;
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0)
			{
				libre[c] = true;
			}
			else
			{
				Vector3 n = hit["normal"].AsVector3();
				var colObj = hit["collider"].Obj as Node;
				// La pickup pasa por encima de postes, cercas, mobiliario, árboles, semáforos y escombros sin frenar ni dudar!
				bool esPasable = (n.Y > 0.55f) || (colObj != null && (
					colObj.HasMeta("is_reja_parque") ||
					colObj.HasMeta("is_mobiliario_parque") ||
					colObj.HasMeta("is_postes_ambient") ||
					colObj.HasMeta("is_semaforos_ambient") ||
					colObj.HasMeta("is_arboles_ambient") ||
					colObj.HasMeta("is_carros_ambient") ||
					colObj is RigidBody3D ||
					colObj is CorotoReactivo ||
					VehiculoUrbano.ResolverDesdeCollider(colObj, out _, out _) != null));
				libre[c] = esPasable;
			}
		}

		// Elegir el carril libre más cercano al actual; si todos están libres, vaivén táctico sutil
		if (libre[0] && libre[1] && libre[2])
		{
			return Mathf.Sin(_tiempoAuto * 0.55f) * Mathf.Min(1.05f, margenLat * 0.55f);
		}
		int bestIdx = -1;
		float bestDist = float.MaxValue;
		for (int c = 0; c < 3; c++)
		{
			if (!libre[c]) continue;
			float d = Mathf.Abs(carriles[c] - _latActual);
			if (d < bestDist)
			{
				bestDist = d;
				bestIdx = c;
			}
		}
		if (bestIdx >= 0) return carriles[bestIdx];
		return 0.0f;
	}

	private float ActualizarAutopiloto(float dt, out float accelVisual)
	{
		accelVisual = 0.0f;
		if (_rutaAuto.Count < 2) return 0.0f;

		_tiempoAuto += dt;
		Vector2 pos2 = new Vector2(GlobalPosition.X, GlobalPosition.Z);

		// 1. Proyección local ESTRICTAMENTE MONÓTONA sobre spline suavizado (jamás retrocede ni salta a carriles opuestos)
		int iMin = _idxRutaAuto;
		int iMax = Mathf.Min(_rutaAuto.Count - 1, _idxRutaAuto + 22);
		int bestIdx = _idxRutaAuto;
		float bestSq = float.MaxValue;
		for (int i = iMin; i <= iMax; i++)
		{
			float dSq = _rutaAuto[i].Pos.DistanceSquaredTo(pos2);
			if (dSq < bestSq)
			{
				bestSq = dSq;
				bestIdx = i;
			}
		}
		_idxRutaAuto = bestIdx;
		var pCur = _rutaAuto[_idxRutaAuto];
		_distAuto = pCur.DistAcum;
		float distLatErr = Mathf.Sqrt(bestSq);
		float margenLat = pCur.MargenLat;

		// 2. Regulación inteligente de velocidad (frenetismo controlable, ventana de tiro 18-26m detrás de la Minivan)
		float velBase;
		if (_objDetenidoAuto)
		{
			velBase = 26.5f;
		}
		else if (_hayObjetivoAuto)
		{
			float dist3D = GlobalPosition.DistanceTo(_posObjetivoAuto);
			velBase = dist3D > 34.0f ? 35.0f : (dist3D > 24.0f ? 31.0f : (dist3D < 15.0f ? 20.5f : 27.5f));
		}
		else
		{
			velBase = 27.5f;
		}

		float curvMax = ObtenerCurvaturaAdelante(_distAuto + 14.0f, _distAuto + 28.0f);
		float velObj = velBase;
		if (curvMax > 0.025f)
		{
			velObj = Mathf.Lerp(velBase, 17.5f, Mathf.Clamp((curvMax - 0.025f) / 0.09f, 0.0f, 1.0f));
		}

		// 4A. Calcular punto anticipado (si la Minivan ya está al final de la ruta, apuntar directo hacia ella sin orbitar!)
		float lookahead = Mathf.Clamp(10.0f + _velocidadLineal * 0.24f, 10.0f, 18.0f);
		Vector2 targetPos2;
		if (_objDetenidoAuto || _distAuto >= _longRutaAuto - 18.0f)
		{
			targetPos2 = new Vector2(_posObjetivoAuto.X, _posObjetivoAuto.Z);
		}
		else
		{
			targetPos2 = MuestrearPosAuto(_distAuto + lookahead, out Vector2 targetDirPre);
			Vector2 perpPre = new Vector2(-targetDirPre.Y, targetDirPre.X);
			targetPos2 += perpPre * _latActual;
		}

		Vector2 toTargetPre = targetPos2 - pos2;
		float yawErrPre = toTargetPre.LengthSquared() > 0.25f
			? Mathf.Wrap(Mathf.Atan2(-toTargetPre.X, -toTargetPre.Y) - Rotation.Y, -Mathf.Pi, Mathf.Pi)
			: 0.0f;
		// Anti-órbita matemático: si el ángulo al objetivo es grande (>42°), reducir velocidad para cerrar el radio de giro!
		if (Mathf.Abs(yawErrPre) > 0.72f)
		{
			velObj = Mathf.Min(velObj, 12.5f);
		}

		float velPrev = _velocidadLineal;
		float acel = velObj < _velocidadLineal ? 32.0f : 25.0f;
		_velocidadLineal = Mathf.MoveToward(_velocidadLineal, velObj, acel * dt);
		accelVisual = dt > 0.001f ? (_velocidadLineal - velPrev) / dt : 0.0f;

		// Luces de freno dinámicas
		if (_matLuzTras != null)
		{
			_matLuzTras.EmissionEnergyMultiplier = (velObj < _velocidadLineal - 2.5f) ? 4.8f : (_lucesActivas ? 2.6f : 0.0f);
		}

		// 3. Evasión heroica de granadas (prioridad máxima) o evasión proactiva de tráfico
		Vector3 fwdPickup = -GlobalTransform.Basis.Z;
		fwdPickup.Y = 0.0f;
		fwdPickup = fwdPickup.LengthSquared() > 0.001f ? fwdPickup.Normalized() : Vector3.Forward;

		bool granadaDelante = false;
		if (_posGranadaAuto.HasValue)
		{
			Vector3 toG = _posGranadaAuto.Value - GlobalPosition;
			toG.Y = 0.0f;
			float distG = toG.Length();
			float proyG = toG.Dot(fwdPickup);
			if (distG < 50.0f && proyG > -2.0f)
			{
				granadaDelante = true;
				float latG = _latGranadaAuto ?? 0.0f;
				float safeSide = Mathf.Min(2.60f, margenLat);
				_latObj = latG >= 0.0f ? -safeSide : safeSide;
				if (!_esquivandoGranada)
				{
					_esquivandoGranada = true;
					if (_cooldownChirrido <= 0.0f)
					{
						_cooldownChirrido = 1.4f;
						_gestor?.Audio?.ReproducirChirridoCauchos(0.68f, GlobalPosition);
					}
					_gestor?.CrearPuffVfx(GlobalPosition + GlobalTransform.Basis.Z * 1.9f + Vector3.Up * 0.25f, Vector3.Up * 1.1f, 0.35f, 1.35f, 0.45f, new Color(0.72f, 0.70f, 0.66f, 0.52f), false);
				}
			}
		}

		if (!granadaDelante)
		{
			_esquivandoGranada = false;
			_acumSensoresAuto += dt;
			if (_acumSensoresAuto >= 0.08f)
			{
				_acumSensoresAuto = 0.0f;
				_latCarrilLibre = ElegirCarrilLibreSensores(margenLat);
			}
			_latObj = Mathf.Clamp(_latCarrilLibre, -margenLat, margenLat);
		}

		float latSpeed = granadaDelante ? 11.0f : 4.4f;
		_latActual = Mathf.MoveToward(_latActual, _latObj, latSpeed * dt);

		// 4B. Pure-Pursuit con giro ágil hacia targetPos2 (imposible orbitar en círculos)
		float yawErr = yawErrPre;
		if (toTargetPre.LengthSquared() > 0.25f)
		{
			float maxTurn = (Mathf.Abs(yawErr) > 0.70f ? 4.4f : 3.25f) * dt;
			float deltaYaw = Mathf.Clamp(yawErr * Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f), -maxTurn, maxTurn);
			RotateY(deltaYaw);
			if (Mathf.Abs(yawErr) > 0.36f && _velocidadLineal > 18.0f && _cooldownChirrido <= 0.0f)
			{
				_cooldownChirrido = 1.6f;
				_gestor?.Audio?.ReproducirChirridoCauchos(0.55f, GlobalPosition);
			}
		}

		_steerActual = Mathf.MoveToward(_steerActual, Mathf.Clamp(yawErr * 1.4f, -1.0f, 1.0f), dt * 9.0f);

		// 5. Failsafe antiatasco + anti-órbita garantizado (detecta desvío > 5.8m, baja velocidad o falta de avance en el spline!)
		if (_velocidadLineal < 10.5f) _tiempoAtascadoAuto += dt;
		else _tiempoAtascadoAuto = 0.0f;

		if (_distAuto > _ultDistAuto + 0.6f)
		{
			_ultDistAuto = _distAuto;
			_tiempoSinProgresoAuto = 0.0f;
		}
		else if (!_objDetenidoAuto && _distAuto < _longRutaAuto - 15.0f)
		{
			_tiempoSinProgresoAuto += dt;
		}

		if (_tiempoAtascadoAuto > 0.40f || distLatErr > 5.8f || _tiempoSinProgresoAuto > 1.15f || Mathf.Abs(yawErr) > 1.75f)
		{
			Vector2 safeP = MuestrearPosAuto(Mathf.Min(_longRutaAuto, _distAuto + 5.5f), out Vector2 safeDir);
			float safeY = _mundo != null ? _mundo.ObtenerAlturaSuelo(safeP.X, safeP.Y) + 0.04f : GlobalPosition.Y;
			Vector3 goal = new Vector3(safeP.X, safeY, safeP.Y);
			float safeYaw = Mathf.Atan2(-safeDir.X, -safeDir.Y);
			GlobalPosition = GlobalPosition.Lerp(goal, Mathf.Clamp(dt * 15.0f + 0.32f, 0.0f, 1.0f));
			Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, safeYaw, Mathf.Clamp(dt * 14.0f + 0.35f, 0.0f, 1.0f)), 0.0f);
			_velocidadLineal = Mathf.Max(_velocidadLineal, 22.0f);
			_tiempoAtascadoAuto = 0.0f;
			_tiempoSinProgresoAuto = 0.0f;
		}

		return 1.0f;
	}

	private void ReiniciarEstadoAutopiloto()
	{
		_idxRutaAuto = 0;
		_distAuto = 0.0f;
		_ultDistAuto = 0.0f;
		_tiempoSinProgresoAuto = 0.0f;
		_latActual = 0.0f;
		_latObj = 0.0f;
		_latCarrilLibre = 0.0f;
		_tiempoAuto = 0.0f;
		_tiempoAtascadoAuto = 0.0f;
		_acumSensoresAuto = 0.0f;
		_esquivandoGranada = false;
	}

	public void RestaurarParaReintento(Vector3 pos, float yawRad)
	{
		Volcado = false;
		EnVolcadura = false;
		PausaCinematica = false;
		_volcaduraTimer = 0.0f;
		_alTerminarVolcadura = null;
		Salud = SaludMax;
		_velocidadLineal = 14.0f;
		_steerActual = 0.0f;
		_turretYaw = 0.0f;
		_turretPitch = -0.02f;
		_recoilOffset = 0.0f;
		_rollVisual = 0.0f;
		_pitchVisual = 0.0f;
		_tumboY = 0.0f; _tumboVelY = 0.0f;
		_tumboPitch = 0.0f; _tumboVelPitch = 0.0f;
		_tumboRoll = 0.0f; _tumboVelRoll = 0.0f;
		_tumboCamKick = 0.0f; _tumboSegundoEjeTimer = -1.0f;
		_excepcionesColision.Clear();
		DisparosRealizados = 0;
		CalorCanonVisual = 0.0f;
		ReiniciarEstadoAutopiloto();
		if (_chasisVisual != null) { _chasisVisual.Position = Vector3.Zero; _chasisVisual.Rotation = Vector3.Zero; }
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		Velocity = Vector3.Zero;
		AplicarTransformTorreta();
		SincronizarVisualInmediato();
	}

	public void Entrar(Jugador piloto)
	{
		if (Volcado || EnVolcadura) return;
		_piloto = piloto;
		Ocupado = true;
		_turretYaw = 0.0f;
		_turretPitch = -0.02f;
		_fovObjetivo = 70.0f;
		_zoomMult = 1.0f;
		_velocidadLineal = 16.0f;
		_steerActual = 0.0f;
		DisparosRealizados = 0;
		CalorCanonVisual = 0.0f;
		ReiniciarEstadoAutopiloto();
		AplicarTransformTorreta();
		SincronizarVisualInmediato();
		if (_camara != null)
		{
			_camara.Fov = _fovObjetivo;
			_camara.Current = true;
		}
	}

	public void Salir()
	{
		Ocupado = false;
		_piloto = null;
		if (_camara != null) _camara.Current = false;
		_gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
	}

	public void RotarTorreta(Vector2 rel, float sensRadPerPx)
	{
		if (!Ocupado || EnVolcadura || Volcado) return;
		float sens = sensRadPerPx / Mathf.Sqrt(Mathf.Max(1.0f, _zoomMult));
		_turretYaw = Mathf.Clamp(_turretYaw - rel.X * sens, Mathf.DegToRad(-145.0f), Mathf.DegToRad(145.0f));
		_turretPitch = Mathf.Clamp(_turretPitch - rel.Y * sens, Mathf.DegToRad(-22.0f), Mathf.DegToRad(38.0f));
		AplicarTransformTorreta();
	}

	public void AjustarZoomFov(float deltaFov)
	{
		_fovObjetivo = Mathf.Clamp(_fovObjetivo + deltaFov, 28.0f, 70.0f);
		_zoomMult = Mathf.Clamp(70.0f / _fovObjetivo, 1.0f, 2.5f);
	}

	public void ResetearZoom()
	{
		_fovObjetivo = 70.0f;
		_zoomMult = 1.0f;
	}

	private void AplicarTransformTorreta()
	{
		if (_turretYawPivot != null) _turretYawPivot.Rotation = new Vector3(0.0f, _turretYaw, 0.0f);
		if (_turretPitchPivot != null) _turretPitchPivot.Rotation = new Vector3(0.0f, 0.0f, _turretPitch);
		if (_m2RecoilNode != null) _m2RecoilNode.Position = new Vector3(-_recoilOffset, 0.0f, 0.0f);
	}

	public void IniciarVolcaduraPorGranada(Vector3 origenExpl, Action alTerminar)
	{
		if (EnVolcadura || Volcado) return;
		EnVolcadura = true;
		_volcaduraTimer = 0.0f;
		_alTerminarVolcadura = alTerminar;
		Vector3 dir = GlobalPosition - origenExpl;
		dir.Y = 0.0f;
		if (dir.LengthSquared() < 0.01f) dir = GlobalTransform.Basis.X;
		dir = dir.Normalized();
		_volcaduraVel = dir * 8.0f - GlobalTransform.Basis.Z * Mathf.Clamp(_velocidadLineal * 0.42f, 4.0f, 11.0f) + Vector3.Up * 6.2f;
		_volcaduraLado = dir.Dot(GlobalTransform.Basis.X) >= 0.0f ? -1.0f : 1.0f;
		_gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		_gestor?.Audio?.ReproducirChoqueVehiculo(1.0f, GlobalPosition);
	}

	public void IniciarVolcaduraPorChoqueMinivan(Vector3 dirChoque, Action alTerminar)
	{
		if (EnVolcadura || Volcado) return;
		PausaCinematica = false;
		EnVolcadura = true;
		_volcaduraTimer = 0.0f;
		_volcaduraDuracion = 1.65f;
		_alTerminarVolcadura = alTerminar;
		Vector3 d = dirChoque;
		d.Y = 0.0f;
		if (d.LengthSquared() < 0.01f) d = GlobalTransform.Basis.X;
		d = d.Normalized();
		_volcaduraVel = d * 6.5f - GlobalTransform.Basis.Z * Mathf.Clamp(_velocidadLineal * 0.48f, 6.0f, 12.5f) + Vector3.Up * 5.6f;
		_volcaduraLado = d.Dot(GlobalTransform.Basis.X) >= 0.0f ? -1.0f : 1.0f;
		_gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		_gestor?.Audio?.ReproducirChoqueVehiculo(1.0f, GlobalPosition);
	}

	private void RegistrarExcepcionColision(Node colObj)
	{
		if (colObj is PhysicsBody3D pb && IsInstanceValid(pb))
		{
			ulong id = pb.GetInstanceId();
			if (_excepcionesColision.Add(id))
			{
				AddCollisionExceptionWith(pb);
			}
		}
	}

	/// <summary>
	/// Aplica un tumbo gráfico y físico realista (suspensión delantera + rebote de eje trasero "ba-dump",
	/// cabeceo, balanceo lateral y golpe visual en la cámara) escalado al tamaño del objeto atropellado.
	/// </summary>
	public void AplicarTumboPorObjeto(float intensidad, float lado, Vector3 puntoImpacto, bool esMetal)
	{
		intensidad = Mathf.Clamp(intensidad, 0.25f, 1.15f);
		float sgnLado = Mathf.Abs(lado) < 0.1f ? (GD.Randf() < 0.5f ? -1.0f : 1.0f) : Mathf.Sign(lado);

		// Eje delantero montando el objeto: salto vertical + trompa hacia arriba + inclinación lateral
		_tumboVelY = Mathf.Max(_tumboVelY, 2.35f * intensidad);
		_tumboVelPitch = Mathf.Max(_tumboVelPitch, 1.45f * intensidad);
		_tumboVelRoll += sgnLado * 1.65f * intensidad;
		_tumboCamKick = Mathf.Max(_tumboCamKick, 0.11f * intensidad);

		// Programar el golpe del eje trasero (~0.15s después) pasando sobre el mismo obstáculo!
		_tumboSegundoEjeTimer = Mathf.Clamp(3.1f / Mathf.Max(10.0f, Mathf.Abs(_velocidadLineal)), 0.10f, 0.24f);
		_tumboSegundoEjeInt = intensidad * 0.82f;
		_tumboSegundoEjeLado = sgnLado;

		if (_cooldownTumbo <= 0.0f)
		{
			_cooldownTumbo = 0.18f;
			_gestor?.Audio?.ReproducirChoqueVehiculo(Mathf.Clamp(intensidad * 0.72f, 0.30f, 0.92f), puntoImpacto);
			_gestor?.CrearPuffVfx(
				puntoImpacto + Vector3.Up * 0.25f,
				Vector3.Up * (1.8f + intensidad * 1.4f),
				0.24f * intensidad,
				1.15f * intensidad,
				0.32f,
				esMetal ? new Color(1.0f, 0.78f, 0.30f, 0.94f) : new Color(0.68f, 0.62f, 0.50f, 0.80f),
				esMetal);
			_piloto?.AplicarSacudida(0.22f * intensidad);
		}
	}

	private void ActualizarSimulacionTumbo(float dt)
	{
		if (_tumboSegundoEjeTimer >= 0.0f)
		{
			_tumboSegundoEjeTimer -= dt;
			if (_tumboSegundoEjeTimer < 0.0f)
			{
				// Eje trasero subiendo el obstáculo: la parte trasera sube (trompa baja un poco) y sacude la tolva!
				_tumboVelY += 1.85f * _tumboSegundoEjeInt;
				_tumboVelPitch -= 1.55f * _tumboSegundoEjeInt;
				_tumboVelRoll -= _tumboSegundoEjeLado * 1.15f * _tumboSegundoEjeInt;
				_tumboCamKick = Mathf.Max(_tumboCamKick, 0.14f * _tumboSegundoEjeInt);
			}
		}

		// Resorte amortiguado de suspensión todoterreno (rebote firme y rápido)
		const float kY = 145.0f, dY = 16.5f;
		const float kP = 115.0f, dP = 14.0f;
		const float kR = 110.0f, dR = 13.5f;

		_tumboVelY += (-kY * _tumboY - dY * _tumboVelY) * dt;
		_tumboY = Mathf.Clamp(_tumboY + _tumboVelY * dt, -0.14f, 0.46f);

		_tumboVelPitch += (-kP * _tumboPitch - dP * _tumboVelPitch) * dt;
		_tumboPitch = Mathf.Clamp(_tumboPitch + _tumboVelPitch * dt, -0.22f, 0.24f);

		_tumboVelRoll += (-kR * _tumboRoll - dR * _tumboVelRoll) * dt;
		_tumboRoll = Mathf.Clamp(_tumboRoll + _tumboVelRoll * dt, -0.24f, 0.24f);

		_tumboCamKick = Mathf.MoveToward(_tumboCamKick, 0.0f, dt * 0.65f);
	}

	public void ProcesarEntradaConductor(Vector2 inputDir, bool turbo, bool disparar, float dt, bool frenando)
	{
		if (_cooldownDisparo > 0.0f) _cooldownDisparo -= dt;
		if (_cooldownImpacto > 0.0f) _cooldownImpacto -= dt;
		if (_cooldownChirrido > 0.0f) _cooldownChirrido -= dt;
		if (_cooldownTumbo > 0.0f) _cooldownTumbo -= dt;
		if (CalorCanonVisual > 0.0f) CalorCanonVisual = Mathf.MoveToward(CalorCanonVisual, 0.0f, dt * 0.62f);
		if (_recoilOffset > 0.0005f) _recoilOffset = Mathf.MoveToward(_recoilOffset, 0.0f, dt * 0.55f);
		if (_flashTimer > 0.0f)
		{
			_flashTimer -= dt;
			if (_flashTimer <= 0.0f && _flashBoca != null) _flashBoca.Visible = false;
		}
		ActualizarSimulacionTumbo(dt);

		// Guardar estado previo de física para interpolación visual 60 FPS sin temblor
		_posPrev = _posCurr;
		_yawPrev = _yawCurr;

		if (PausaCinematica)
		{
			_posCurr = GlobalPosition;
			_yawCurr = Rotation.Y;
			return;
		}

		// Volcadura cinemática por granada
		if (EnVolcadura)
		{
			_volcaduraTimer += dt;
			float t = Mathf.Clamp(_volcaduraTimer / _volcaduraDuracion, 0.0f, 1.0f);
			_volcaduraVel.Y -= _gravedad * 1.1f * dt;
			Vector3 pos = GlobalPosition + _volcaduraVel * dt;
			float suelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) : pos.Y;
			if (pos.Y < suelo + 0.05f)
			{
				pos.Y = suelo + 0.05f;
				_volcaduraVel.Y = Math.Abs(_volcaduraVel.Y) * 0.2f;
				_volcaduraVel.X *= 0.72f;
				_volcaduraVel.Z *= 0.72f;
			}
			GlobalPosition = pos;
			_posCurr = GlobalPosition;
			_yawCurr = Rotation.Y;

			float ease = 1.0f - Mathf.Pow(1.0f - t, 2.2f);
			if (_chasisVisual != null)
			{
				_chasisVisual.Rotation = new Vector3(Mathf.DegToRad(14.0f) * Mathf.Sin(t * Mathf.Pi), 0.0f, Mathf.DegToRad(160.0f) * _volcaduraLado * ease);
				_chasisVisual.Position = new Vector3(0.0f, 1.05f * ease + Mathf.Sin(t * Mathf.Pi) * 0.9f, 0.0f);
			}
			_acumHumo += dt;
			if (_acumHumo >= 0.14f)
			{
				_acumHumo = 0.0f;
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 1.0f, Vector3.Up * 2.2f, 0.65f, 2.4f, 1.0f, new Color(0.18f, 0.18f, 0.20f, 0.85f), false);
			}
			if (t >= 1.0f)
			{
				EnVolcadura = false;
				Volcado = true;
				var cb = _alTerminarVolcadura;
				_alTerminarVolcadura = null;
				cb?.Invoke();
			}
			return;
		}

		if (Volcado || !Ocupado) return;

		float sentido = 1.0f;
		float factorVelGiro = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 9.0f, 0.35f, 1.0f);
		float accelVisualAuto = 0.0f;

		if (ConduccionAutomatica)
		{
			// Piloto automático pro: ignora inputDir, turbo y frenando del jugador
			sentido = ActualizarAutopiloto(dt, out accelVisualAuto);
			factorVelGiro = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 9.0f, 0.35f, 1.0f);
		}
		else
		{
			// 1. Avance crucero firme (24 m/s) + respuesta ágil con W/S (frenado firme y reversa hasta -10 m/s) + freno
			float fwdIn = -inputDir.Y; // W/arriba = +1, S/abajo = -1
			float turnIn = -inputDir.X; // A/izq = +1 (giro izq CCW), D/der = -1 (giro der CW)

			float velObjetivo;
			float acel;
			if (frenando)
			{
				velObjetivo = 0.0f;
				acel = 48.0f;
			}
			else if (fwdIn > 0.08f)
			{
				velObjetivo = turbo ? 36.0f : Mathf.Lerp(24.0f, 33.0f, fwdIn);
				acel = 30.0f;
			}
			else if (fwdIn < -0.08f)
			{
				velObjetivo = Mathf.Lerp(0.0f, -10.0f, -fwdIn);
				acel = _velocidadLineal > 0.5f ? 42.0f : 20.0f;
			}
			else
			{
				velObjetivo = turbo ? 32.0f : 24.0f;
				acel = 26.0f;
			}
			_velocidadLineal = Mathf.MoveToward(_velocidadLineal, velObjetivo, acel * dt);

			// 2. Dirección firme y plantada (sin efecto aguado); la vista M2 gira solidaria con el chasis al usar A/D
			_steerActual = Mathf.MoveToward(_steerActual, turnIn, dt * 11.0f);
			sentido = _velocidadLineal < -0.5f ? -1.0f : 1.0f;
			factorVelGiro = Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 9.0f, 0.35f, 1.0f);
			if (Mathf.Abs(_steerActual) > 0.01f)
			{
				float turnRateBase = Mathf.Lerp(2.35f, 1.42f, Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 30.0f, 0.0f, 1.0f));
				float deltaYaw = _steerActual * sentido * turnRateBase * factorVelGiro * dt;
				RotateY(deltaYaw);
				if (Mathf.Abs(_steerActual) > 0.72f && Mathf.Abs(_velocidadLineal) > 18.0f && _cooldownChirrido <= 0.0f)
				{
					_cooldownChirrido = 1.6f;
					_gestor?.Audio?.ReproducirChirridoCauchos(0.55f, GlobalPosition);
				}
			}
		}

		// 3. Barrido preventivo ANTES de MoveAndSlide(): la pickup pasa por encima de postes (de pie o caídos),
		// árboles, semáforos, cercas, mobiliario de parque, escombros y carros SIN FRENAR JAMÁS, dando su tumbo realista!
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 rightPick = new Vector3(-fwd.Z, 0.0f, fwd.X);

		if (Mathf.Abs(_velocidadLineal) > 2.0f)
		{
			// A) Postes de pie/caídos, semáforos, árboles y carros ambientales
			if (_mundo?.Ambientacion != null && _mundo.Ambientacion.PasarPickupSobreObstaculos(
				GlobalPosition, fwd * sentido, 2.35f, _gestor,
				out Vector3 pObsAmb, out float intTumboAmb, out bool metalAmb))
			{
				float ladoAmb = (pObsAmb - GlobalPosition).Dot(rightPick);
				AplicarTumboPorObjeto(intTumboAmb, ladoAmb, pObsAmb, metalAmb);
				if (metalAmb) _gestor?.Audio?.ReproducirChispaElectrica(pObsAmb);
			}
			// B) Tráfico urbano / autos estacionados: apartarlos violentamente y pasar sin frenar
			if (_mundo?.Vehiculos != null && _mundo.Vehiculos.BarrerVehiculosPorPickup(
				GlobalPosition, fwd * sentido, Mathf.Abs(_velocidadLineal), _gestor,
				out Vector3 pVeh, out float ladoVeh, out PhysicsBody3D bodyVeh))
			{
				RegistrarExcepcionColision(bodyVeh);
				AplicarTumboPorObjeto(0.95f, ladoVeh, pVeh, esMetal: true);
			}
			// C) Rejas y mobiliario del Parque Santos Michelena + postes de señalización + escombros
			bool rompioParque = (_mundo?.ParqueSantos?.DestruirObstaculosEnRuta(GlobalPosition, fwd * sentido, 5.2f) ?? 0) > 0;
			bool aplastoParque = _mundo?.ParqueSantos != null && _mundo.ParqueSantos.AplastarMobiliarioPorTanque(GlobalPosition, fwd * sentido, 3.2f, _gestor);
			bool aplastoSenal = _mundo?.Senalizacion != null && _mundo.Senalizacion.AplastarPostesPorTanque(GlobalPosition, fwd * sentido, 3.0f, _gestor);
			_gestor?.EmpujarEscombrosPorTanque(GlobalPosition, fwd * sentido, 3.6f, Mathf.Max(14.0f, Mathf.Abs(_velocidadLineal)));
			if (rompioParque || aplastoParque || aplastoSenal)
			{
				AplicarTumboPorObjeto(rompioParque ? 0.68f : 0.48f, GD.Randf() < 0.5f ? -1.0f : 1.0f, GlobalPosition + fwd * 2.2f, esMetal: rompioParque || aplastoSenal);
			}
		}

		// 3B. Física horizontal con MoveAndSlide() + seguimiento analítico suave al suelo
		Vector3 posAntesSlide = GlobalPosition;
		Velocity = new Vector3(fwd.X * _velocidadLineal, 0.0f, fwd.Z * _velocidadLineal);
		float velPre = _velocidadLineal;
		MoveAndSlide();
		AjustarAsientoYSlope4Ruedas(inmediato: false, dt: dt);
		_posCurr = GlobalPosition;
		_yawCurr = Rotation.Y;

		// Manejar impactos residuales de MoveAndSlide(): los objetos atropellables JAMAŚ frenan la pickup!
		int cols = GetSlideCollisionCount();
		if (cols > 0)
		{
			bool impactoSoloPasable = false;
			for (int i = 0; i < cols; i++)
			{
				var c = GetSlideCollision(i);
				Vector3 n = c.GetNormal();
				if (Mathf.Abs(n.Y) > 0.55f) continue;
				float impactoDot = Mathf.Clamp(-(fwd * sentido).Dot(n), 0.0f, 1.0f);
				Vector3 hPos = c.GetPosition();
				var colObj = c.GetCollider() as Node;

				bool esEdificioSolido = colObj != null && (colObj.HasMeta("is_building_chunk") || colObj.HasMeta("interior_building_id") || colObj.HasMeta("destructible_building_id") || colObj is PiezaEstructural);
				if (!esEdificioSolido && colObj != null)
				{
					// Objeto pasable (poste caído, auto, árbol, cerca, escombro, NPC, mobiliario):
					// pasar por encima SIN frenar, excluir su collider para que jamás trabe y dar tumbo realista!
					float ladoH = (hPos - GlobalPosition).Dot(rightPick);
					var veh = VehiculoUrbano.ResolverDesdeCollider(colObj, out _, out _);
					if (veh != null)
					{
						RegistrarExcepcionColision(veh);
						veh.Freeze = false;
						veh.LinearVelocity = (rightPick * (ladoH >= 0.0f ? 1.0f : -1.0f) + fwd * 0.7f + Vector3.Up * 0.4f).Normalized() * Mathf.Max(14.0f, Mathf.Abs(velPre) * 0.85f);
						if (!veh.Destruido) veh.RecibirDano(85.0f, hPos, fwd * sentido * Mathf.Max(12.0f, Mathf.Abs(velPre) * 0.8f), VehiculoUrbano.TipoDanoVehiculo.Choque, _gestor);
						AplicarTumboPorObjeto(0.95f, ladoH, hPos, esMetal: true);
					}
					else if (colObj is RigidBody3D rbObs)
					{
						RegistrarExcepcionColision(rbObs);
						rbObs.Freeze = false;
						rbObs.LinearVelocity = (rightPick * (ladoH >= 0.0f ? 1.0f : -1.0f) + fwd * 0.5f + Vector3.Up * 0.55f).Normalized() * 14.0f;
						AplicarTumboPorObjeto(0.50f, ladoH, hPos, esMetal: false);
					}
					else
					{
						if (colObj.HasMeta("is_postes_ambient")) _mundo?.Ambientacion?.DanarPosteEnPunto(hPos, 200.0f, _gestor);
						else if (colObj.HasMeta("is_semaforos_ambient")) _mundo?.Ambientacion?.DanarSemaforoEnPunto(hPos, 200.0f, _gestor);
						else if (colObj.HasMeta("is_arboles_ambient")) _mundo?.Ambientacion?.DanarArbolEnPunto(hPos, 200.0f, _gestor);
						else if (colObj.HasMeta("is_carros_ambient")) _mundo?.Ambientacion?.DanarCarroEnPunto(hPos, 200.0f, _gestor);
						else if (colObj.HasMeta("is_reja_parque")) _mundo?.ParqueSantos?.DanarRejaPorCollider(colObj, 200.0f, fwd * sentido * 16.0f, _gestor);
						else if (colObj.HasMeta("is_mobiliario_parque")) _mundo?.ParqueSantos?.DanarMobiliarioPorCollider(colObj, 200.0f, fwd * sentido * 16.0f, _gestor);
						RegistrarExcepcionColision(colObj);
						AplicarTumboPorObjeto(0.65f, ladoH, hPos, esMetal: true);
					}
					impactoSoloPasable = true;
					continue;
				}

				// Solo rozamiento contra pared de edificio real aplica ligera pérdida sin detener la persecución
				if (esEdificioSolido && impactoDot > 0.35f && Mathf.Abs(velPre) > 8.0f && _cooldownImpacto <= 0.0f)
				{
					_cooldownImpacto = 0.35f;
					_velocidadLineal = sentido * Mathf.Max(14.0f, Mathf.Abs(_velocidadLineal) * 0.85f);
					AplicarTumboPorObjeto(0.45f, (hPos - GlobalPosition).Dot(rightPick), hPos, esMetal: true);
					break;
				}
			}
			// Si MoveAndSlide quedó frenado 1 frame por un objeto recién exceptuado, completar avance de ese frame limpiamente!
			if (impactoSoloPasable && posAntesSlide.DistanceTo(GlobalPosition) < Mathf.Abs(velPre) * dt * 0.55f)
			{
				Vector3 pAv = posAntesSlide + fwd * (velPre * dt);
				if (_mundo != null) pAv.Y = _mundo.ObtenerAlturaSuelo(pAv.X, pAv.Z) + 0.04f;
				GlobalPosition = pAv;
				_posCurr = GlobalPosition;
			}
		}

		// 5. Animación visual (chasis con tumbo gráfico realista + torreta con kick táctil proporcional + chofer + ruedas)
		if (_chasisVisual != null)
		{
			float rollMax = ConduccionAutomatica ? 0.075f : 0.045f;
			float pitchObj = ConduccionAutomatica ? Mathf.Clamp(-accelVisualAuto * 0.0022f, -0.045f, 0.045f) : 0.0f;
			_rollVisual = Mathf.Lerp(_rollVisual, -_steerActual * rollMax * factorVelGiro, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
			_pitchVisual = Mathf.Lerp(_pitchVisual, pitchObj, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			_chasisVisual.Position = new Vector3(0.0f, _tumboY, 0.0f);
			_chasisVisual.Rotation = new Vector3(_pendientePitchSuelo + _pitchVisual + _tumboPitch, 0.0f, _pendienteRollSuelo + _rollVisual + _tumboRoll);
		}
		if (_torretaBase != null)
		{
			// La torreta también transmite el salto vertical y un ligero vaivén para que el tumbo se sienta gráficamente en 1ª persona!
			_torretaBase.Position = new Vector3(0.0f, 1.05f + _tumboY * 0.72f + _tumboCamKick * 0.35f, 1.42f);
			_torretaBase.Rotation = new Vector3(_tumboRoll * 0.32f, Mathf.Pi * 0.5f, _tumboPitch * 0.28f);
		}
		if (_choferVisual != null)
		{
			_choferVisual.Rotation = new Vector3(0.0f, _steerActual * 0.22f, -_steerActual * 0.14f);
		}
		float spin = (_velocidadLineal / Mathf.Max(0.2f, _radioRueda)) * dt;
		_ruedaFL?.RotateX(-spin);
		_ruedaFR?.RotateX(-spin);
		_ruedaRL?.RotateX(-spin);
		_ruedaRR?.RotateX(-spin);
		if (_ruedaFL != null) _ruedaFL.Rotation = new Vector3(_ruedaFL.Rotation.X, _steerActual * 0.34f, 0.0f);
		if (_ruedaFR != null) _ruedaFR.Rotation = new Vector3(_ruedaFR.Rotation.X, _steerActual * 0.34f, 0.0f);

		_gestor?.Audio?.ActualizarAudioVehiculoUrbano(true, false, Mathf.Clamp(Mathf.Abs(_velocidadLineal) / 32.0f, 0.2f, 1.0f), true);

		AplicarTransformTorreta();

		// 6. Disparo continuo de la Browning M2 .50 Cal
		if (disparar && _cooldownDisparo <= 0.0f)
		{
			DispararM2();
		}
	}

	private void DispararM2()
	{
		_cooldownDisparo = 0.105f;
		DisparosRealizados++;
		CalorCanonVisual = Mathf.Min(1.0f, CalorCanonVisual + 0.14f);
		_recoilOffset = 0.058f;
		_flashTimer = 0.045f;
		if (_flashBoca != null) _flashBoca.Visible = true;

		var pAudio = _audioM2Pool[_audioM2Idx];
		_audioM2Idx = (_audioM2Idx + 1) % AudioPoolSize;
		if (pAudio != null && pAudio.Stream != null)
		{
			pAudio.PitchScale = (float)GD.RandRange(0.94, 1.06);
			pAudio.Play();
		}

		Vector3 origen = _camara != null ? _camara.GlobalPosition : GlobalPosition + Vector3.Up * 2.1f;
		Vector3 dir = _camara != null ? -_camara.GlobalTransform.Basis.Z : -GlobalTransform.Basis.Z;
		dir = (dir + new Vector3((float)GD.RandRange(-0.004, 0.004), (float)GD.RandRange(-0.004, 0.004), (float)GD.RandRange(-0.004, 0.004))).Normalized();
		Vector3 destino = origen + dir * 240.0f;

		var space = GetWorld3D()?.DirectSpaceState;
		Node colHit = null;
		Vector3 normalHit = Vector3.Up;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(origen, destino);
			q.CollisionMask = 1 | 4;
			var excl = new Godot.Collections.Array<Rid> { GetRid() };
			if (_piloto != null && GodotObject.IsInstanceValid(_piloto)) excl.Add(_piloto.GetRid());
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				destino = hit["position"].AsVector3();
				normalHit = hit["normal"].AsVector3();
				colHit = hit["collider"].Obj as Node;
			}
		}

		Vector3 bocaPos = _muzzlePoint != null ? _muzzlePoint.GlobalPosition : GlobalPosition + Vector3.Up * 2.0f;
		_combate?.CrearTrazadora(bocaPos, destino, esEnemiga: false);

		if (colHit != null)
		{
			bool impactoMision = CallbackImpactoBalaMision != null && CallbackImpactoBalaMision(colHit, destino, dir, 52.0f);
			if (!impactoMision)
			{
				if (colHit is EnemigoIA ene && !ene.Muerto)
				{
					ene.RecibirDano(85.0f, destino, dir * 16.0f, false, true);
				}
				else if (colHit is CivilPanico cv && !cv.Muerto)
				{
					cv.RecibirDano(85.0f, destino, dir * 16.0f, false);
				}
				else if (colHit is VidrioRompible vid && !vid.Roto)
				{
					vid.Romper(destino, dir * 14.0f, _gestor);
				}
				else if (colHit is CorotoReactivo cor && !cor.Destruido)
				{
					cor.RecibirImpacto(65.0f, destino, dir * 16.0f, _gestor);
				}
				else
				{
					var veh = VehiculoUrbano.ResolverDesdeCollider(colHit, out _, out _);
					if (veh != null)
					{
						veh.RecibirDano(52.0f, destino, dir * 14.0f, VehiculoUrbano.TipoDanoVehiculo.BalaPesada, _gestor);
						if (!veh.Desintegrado) _gestor?.CrearMarcaBala(destino, normalHit, dir, veh, armaSlot: 7, esMetal: true);
					}
					else if (_mundo?.ParqueSantos != null && _mundo.ParqueSantos.DanarRejaPorCollider(colHit, 75.0f, dir * 14.0f, _gestor))
					{
						// Reja dañada
					}
					else
					{
						_gestor?.CrearPuffVfx(destino, normalHit * 2.4f, 0.22f, 0.85f, 0.22f, new Color(1.0f, 0.80f, 0.34f, 0.92f), true);
						bool esMet = colHit is TanqueT72 || colHit is MotoUrbana || colHit.HasMeta("is_carros_ambient") || colHit.HasMeta("is_postes_ambient");
						_gestor?.CrearMarcaBala(destino, normalHit, dir, colHit, armaSlot: 7, esMetal: esMet);
					}
				}
			}
		}
	}

	private static void AclararMaterialesMetalM2(Node n)
	{
		if (n is MeshInstance3D mi && mi.Mesh != null)
		{
			int sc = mi.Mesh.GetSurfaceCount();
			for (int i = 0; i < sc; i++)
			{
				if (mi.GetActiveMaterial(i) is StandardMaterial3D sm)
				{
					var copia = (StandardMaterial3D)sm.Duplicate();
					copia.Roughness = Mathf.Min(copia.Roughness, 0.42f);
					Color c = copia.AlbedoColor;
					copia.AlbedoColor = new Color(Mathf.Max(c.R, 0.24f), Mathf.Max(c.G, 0.24f), Mathf.Max(c.B, 0.25f), c.A);
					mi.SetSurfaceOverrideMaterial(i, copia);
				}
			}
		}
		foreach (var c in n.GetChildren()) AclararMaterialesMetalM2(c);
	}

	private static void DesactivarSombrasRecursivo(Node n)
	{
		if (n is MeshInstance3D mi) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (var c in n.GetChildren()) DesactivarSombrasRecursivo(c);
	}

	private static void TenirCarroceria(Node n, Color tint)
	{
		if (n is MeshInstance3D mi && mi.Mesh != null)
		{
			string nm = mi.Name.ToString().ToLowerInvariant();
			if (nm.Contains("wheel") || nm.Contains("glass") || nm.Contains("window") || nm.Contains("tire")) return;
			if (mi.Mesh.GetSurfaceCount() > 0 && mi.GetActiveMaterial(0) is StandardMaterial3D sm)
			{
				var copia = (StandardMaterial3D)sm.Duplicate();
				copia.AlbedoColor = copia.AlbedoColor.Lerp(tint, 0.55f);
				mi.MaterialOverride = copia;
			}
		}
		foreach (var c in n.GetChildren()) TenirCarroceria(c, tint);
	}

	private static Node3D BuscarNodoExacto(Node raiz, string nombre)
	{
		if (raiz == null) return null;
		foreach (var c in raiz.GetChildren())
		{
			if (c is Node3D n3 && string.Equals(n3.Name, nombre, StringComparison.OrdinalIgnoreCase)) return n3;
			var sub = BuscarNodoExacto(c, nombre);
			if (sub != null) return sub;
		}
		return null;
	}

	private static Node3D BuscarNodoContiene(Node raiz, string sub)
	{
		if (raiz == null) return null;
		foreach (var c in raiz.GetChildren())
		{
			if (c is Node3D n3 && n3.Name.ToString().Contains(sub, StringComparison.OrdinalIgnoreCase)) return n3;
			var r = BuscarNodoContiene(c, sub);
			if (r != null) return r;
		}
		return null;
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Director completo de la Misión 01 ("Persecución en Maracay") — 7 fases cinematográficas:
///   1. Inicio dentro del Lobby decorado de Torre Central (id=25, 16 pisos) -> bajar a la Pickup.
///   2. Tolva trasera de la Pickup persiguiendo la Minivan por Av. Bolívar (explosión de Bomba de Gasolina),
///      Av. Ramón Narváez y atravesando el Parque Santos Michelena (CÁMARA LENTA #1 rompiendo la reja).
///   3. Choque doble en el cruce Narváez/Aragua + desmayo con pitido en el oído y visión distorsionada.
///   4. Señal perdida -> escaneo en radar -> objetivo reubicado en SUV robado -> abordar Minitanque SPz Puma (solo balas 30mm).
///   5. Emboscada del Tanque de Guerra T-72 ("¡Mayday, mayday!") -> CÁMARA LENTA #2 + volcadura del Puma + tinnitus.
///   6. Persecución en Moto Urbana por las calles guiándose por el radar hasta el callejón sin salida real.
///   7. Acorralados en el callejón -> aniquilar con lanzamisiles RPG-7 -> CÁMARA LENTA #3 + Misión Completada.
/// </summary>
public partial class MisionPersecucionDirector : Node3D
{
	public enum FaseMision
	{
		Inactiva = 0,
		Fase1_InicioTorre = 1,
		Fase2_PersecucionAvenidaYParque = 2,
		Fase2B_CinematicaCauchoYVolcadura = 25,
		Fase3_ChoqueYDesmayo = 3,
		Fase4_RadarYMiniTanque = 4,
		Fase5_EmboscadaT72YVolcadura = 5,
		Fase6_PersecucionMoto = 6,
		Fase7_CallejonYRpg = 7,
		Completada = 8,
	}

	private sealed class VehiculoRiel
	{
		public Node3D Raiz;
		public Node3D Visual;
		public Node3D AnclaTolva;
		public StaticBody3D ColliderHit;
		public Vector2[] Ruta;
		public float DistRecorrida;
		public float LongitudTotal;
		public float Velocidad;
		public float YawRutaSuave;
		public float YawSuave;
		public float RollSuave;
		public float PitchSuave;
		public float Salud = 420.0f;
		public bool Detenido;
		public bool Activo = true;
		public float DesplazamientoLateral = 0.0f;
		public float DesplazamientoLateralObj = 0.0f;
		public float VelocidadLateral = 0.0f;
		public bool ControlLateralDirecto = false;
		public StandardMaterial3D MatFaroDel;
		public StandardMaterial3D MatLuzTras;
		public MeshInstance3D HazIzq;
		public MeshInstance3D HazDer;
		public SpotLight3D SpotFaroPc;
		public bool LucesEncendidas = false;
		public Node3D RuedaFL;
		public Node3D RuedaFR;
		public Node3D RuedaRL;
		public Node3D RuedaRR;
		public int ImpactosBala = 0;
		public readonly List<Node3D> MarcasBala = new();
		public bool CauchoTraseroExplotado = false;
		public float AcumHumoDano = 0.0f;
		public float AcumChispasRin = 0.0f;

		public bool FinRuta => DistRecorrida >= LongitudTotal - 0.5f;
	}

	private sealed class TrozoCauchoVfx
	{
		public MeshInstance3D Mesh;
		public Vector3 Vel;
		public Vector3 RotVel;
		public float Edad;
		public float VidaMax;
	}

	private sealed class GranadaMinivan
	{
		public Node3D Raiz;
		public MeshInstance3D Led;
		public MeshInstance3D AnilloPeligro;
		public StaticBody3D Collider;
		public Vector3 InicioPos;
		public Vector3 SueloPos;
		public float Edad = 0.0f;
		public float TiempoAterrizaje = 0.55f;
		public float DistObjetivoRuta = 0.0f;
		public float OffsetLateral = 0.0f;
		public bool Aterrizo = false;
		public bool Detonada = false;
	}

	private sealed class MotoHostilPuma
	{
		public Node3D Raiz;
		public Node3D Visual;
		public StaticBody3D ColliderHit;
		public bool EsFlanqueador;   // true = corre pegada al costado del Puma para aplastarla; false = va delante disparando y se puede arrollar
		public float LadoLat = 1.0f; // -1 izq, +1 der (solo flanqueador)
		public float DistAdelante = 16.0f;
		public float Salud = 120.0f;
		public bool Eliminada = false;
		public float TimerMuerte = 0.0f;
		public float AcumDisparo = 0.0f;
		public float AcumCheckPared = 0.0f;
		public bool ContraCasaAhora = false;
		public float FaseZigZag = 0.0f;
		public bool EnVentanaAplastamiento = false;
		public float TiempoAlCostado = 0.0f;
		public float DuracionVentanaCostado = 8.8f;
		public float Edad = 0.0f;
	}

	private sealed class CamionetaNegraPuma
	{
		public Node3D Raiz;
		public Node3D Visual;
		public StaticBody3D ColliderHit;
		public bool EsCruceLateral;   // false = embiste de frente; true = se atraviesa desde un costado
		public float LadoOrigen = 1.0f;
		public float LadoEscape = -1.0f;
		public Vector3 DirAtaque = Vector3.Forward;
		public float Velocidad = 24.0f;
		public bool TrayectoriaBloqueada = false;
		public float Salud = 210.0f;
		public float SaludMax = 210.0f;
		public bool Eliminada = false;
		public bool Esquivada = false;
		public bool PasoCerca = false;
		public float Edad = 0.0f;
		public float TimerMuerte = 0.0f;
		public Vector3 VelMuerte = Vector3.Zero;
		public Node3D RuedaFL;
		public Node3D RuedaFR;
		public Node3D RuedaRL;
		public Node3D RuedaRR;
		public MeshInstance3D LuzAlertaTecho;
	}

	public FaseMision FaseActual { get; private set; } = FaseMision.Inactiva;
	private FaseMision _checkpoint = FaseMision.Fase1_InicioTorre;
	private RutasMision1Catalogo.DefinicionRuta _rutaActiva;

	private Vector2[] RutaPickupActual => _rutaActiva?.RutaPickup ?? RutasMision1Catalogo.Rutas[0].RutaPickup;
	private Vector2[] RutaSuvActual => _rutaActiva?.RutaSuv ?? RutasMision1Catalogo.Rutas[0].RutaSuv;
	private string TituloRutaHud => _rutaActiva != null
		? $"MISIÓN 01 · {_rutaActiva.Titulo}"
		: "MISIÓN 01 · PERSECUCIÓN EN MARACAY";

	private Mundo _mundo;
	private Jugador _jugador;
	private EfectosCinematicosMision _fx;
	private RutaMision3D _rutaMision3D;
	private bool _esMovil = false;

	private PickupTorretaM2 _pickupLibre;
	private VehiculoRiel _minivan;
	private VehiculoRiel _suvFugitivo;
	private MiniTanquePuma _puma;
	private TanqueT72 _t72Emboscada;
	private MotoUrbana _motoPersecucion;
	private Node3D _barreraCallejon;
	private readonly List<EnemigoIA> _enemigosCallejon = new();
	private readonly List<Node3D> _civilesTorre = new();
	private readonly List<GranadaMinivan> _granadasActivas = new();
	private sealed class TrozoEscombroFinal
	{
		public MeshInstance3D Mesh;
		public Vector3 Vel;
		public Vector3 RotVel;
		public float AcumHumo;
		public float Edad;
		public float VidaMax;
	}

	private sealed class CarroCruceAdrenalina
	{
		public Node3D Raiz;
		public float DistRuta;
		public float OffsetLat;
		public float Velocidad;
	}

	private sealed class RampaSaltoFase6
	{
		public Node3D Raiz;
		public Node3D ZonaAterrizaje;
		public float DistRuta;
		public Vector3 PosEntrada;
		public Vector3 PosSalida;
		public Vector3 DirRampa;
		public Vector3 PosAterrizajeBase;
		public bool Saltada = false;
	}

	private static readonly Color ColorMinivanCarmesi = new Color(0.90f, 0.02f, 0.06f);
	private readonly List<Node3D> _obstaculosZonaDestruida = new();
	private readonly List<RampaSaltoFase6> _rampasSaltoFase6 = new();
	private Node3D _anilloAterrizajeDinamico;
	private bool _enSaltoRampaActivo = false;
	private Vector3 _posDespegueSalto = Vector3.Zero;
	private float _alturaMaxSalto = 0.0f;
	private readonly List<CarroCruceAdrenalina> _carrosAdrenalina = new();
	private readonly List<TrozoEscombroFinal> _escombrosFinales = new();
	private bool _zonaDestruidaCreada = false;
	private bool _stuntAdrenalinaSpawneado = false;
	private bool _stuntAdrenalinaCompletado = false;
	private float _distTriggerStuntF6 = 0.0f;
	private float _cooldownRelevoVehiculo = 0.0f;
	private int _relevosVehiculoCont = 0;

	// Fase 7: Emboscada a pie -> Matar TODOS los NPCs -> Cambio automático a RPG-7 -> Fuga del SUV -> Explosión Colosal
	private bool _radioEmboscadaPieHecha = false;
	private bool _armaEmboscadaEquipada = false;
	private bool _fase7FugaRpgActiva = false;
	private float _tiempoFugaSuv = 0.0f;
	private Vector3 _dirFugaFinal = Vector3.Forward;
	private int _emboscadaTotalNpcs = 0;
	private int _emboscadaBajasPrev = 0;
	private int _impactosPuntajeMinivan = 0;
	private int _impactosPuntajeSuv = 0;
	private float _tiempoDesvioRuta = 0.0f;
	private float _cooldownRadioDesvio = 0.0f;
	private int _contadorRadioDesvio = 0;
	private bool _alertaDesvioActiva = false;
	private readonly List<EfectosCinematicosMision.MarcadorEnemigoHud> _bufMarcadoresEnemigos = new();

	private readonly List<MotoHostilPuma> _motosHostilesPuma = new();
	private float _timerSpawnMotoHostil = 2.6f;
	private bool _proximoEsFlanqueador = true;
	private bool _alertaAplastarMotoActiva = false;
	private readonly List<CamionetaNegraPuma> _camionetasNegrasPuma = new();
	private float _timerSpawnCamionetaNegra = 6.0f;
	private bool _proximaCamionetaEsCruce = false;
	private bool _pumaVolcadoPorCamioneta = false;
	private float _volcaduraCamionetaTimer = 0.0f;
	private int _pickupImpactosM2 = 0;
	private int _pickupRachaImpactos = 0;
	private float _pickupTimerRacha = 0.0f;
	private int _pickupGranadasEsquivadas = 0;
	private int _pickupGranadasDestruidas = 0;
	private int _pickupRocesSobrevividos = 0;
	private readonly AudioStreamPlayer[] _audioRebotePool = new AudioStreamPlayer[2];
	private int _audioReboteIdx = 0;
	private float _cooldownReboteSfx = 0.0f;

	private float _faseTimer = 0.0f;
	private float _acumDisparoMinivan = 0.0f;
	private float _acumCheck = 0.0f;
	private float _horaMisionActual = 17.30f;
	private float _acumSyncClima = 0.0f;
	private float _cooldownRoceBala = 9.0f;
	private float _cooldownImpactoPickup = 0.0f;
	private float _cooldownChirrido = 0.0f;
	private readonly List<(float DistRuta, float CarrilLat)> _planGranadas = new();
	private int _idxPlanGranada = 0;
	private float _tiempoConduciendoPuma = 0.0f;
	private float _acumDisparoSuv = 0.0f;
	private string _motivoVolcaduraPickup = "";
	private bool _radioGranadaHecha = false;
	private bool _radioParqueProfundoHecha = false;
	private bool _pickupVolcadaPorGranada = false;
	private float _volcaduraGranadaTimer = 0.0f;
	private float _radioDespertarTimer = -1.0f;
	private bool _radioDespertarPendiente = false;
	// Radio inteligente sincronizada con la acción (detecta atascos, baja velocidad o lejanía real)
	private float _tiempoPickupLenta = 0.0f;
	private float _tiempoPickupLejos = 0.0f;
	private float _tiempoMinivanEnMeta = 0.0f;
	private float _cooldownRadioInteligente = 0.0f;
	private int _contadorAvisoTrancado = 0;
	// Derrumbes / caídas 100% aleatorias durante cada tiroteo o persecución
	private float _timerDerrumbeAleatorio = 4.5f;
	// Cinemática de cámara lenta en primer plano: bala girando -> impacto caucho trasero -> explosión -> descontrol -> choque y vuelco
	private Camera3D _camCinematica;
	private Node3D _raizCinematicaCaucho;
	private Node3D _balaCinematica;
	private Vector3 _cineBalaInicio;
	private Vector3 _cineBalaDestino;
	private float _cineRealTimer = 0.0f;
	private ulong _cineUltUsec = 0;
	private bool _cineCauchoReventado = false;
	private bool _cineChoqueEjecutado = false;
	private float _cineYawMinivanBase = 0.0f;
	private Vector3 _cinePosMinivanBase = Vector3.Zero;
	private Vector3 _cinePosPickupBase = Vector3.Zero;
	private Vector3 _cineFwdBase = Vector3.Forward;
	private Vector3 _cineRightBase = Vector3.Right;
	private readonly List<TrozoCauchoVfx> _trozosCaucho = new();
	private AudioStreamPlayer _audioCauchoSfx;
	private static StandardMaterial3D _sharedMatBalaHueco;
	private static StandardMaterial3D _sharedMatBalaBordeMetal;
	private static StandardMaterial3D _sharedMatVidrioRoto;
	private static CylinderMesh _sharedMeshDiscoBala;
	private static CylinderMesh _sharedMeshAnilloBala;
	private static CylinderMesh _sharedMeshVidrioRoto;
	public bool BriefingActivo => _briefingActivo;
	public void OmitirBriefingPorStart() => OmitirBriefingYComenzarAfuera();
	public void ReintentarMisionDesdePausa() => ReintentarDesdeCheckpoint();
	private Node3D _pantallaBriefing3D;
	private VideoBriefingMision1 _videoBriefing;
	private bool _briefingActivo = false;
	private float _briefingTimer = 0.0f;
	private float _briefingDuracion = 11.5f;
	private bool _flechasActivas = false;
	private Node3D _raizFlechasGuia;
	private readonly List<Node3D> _flechasCamino = new();
	private Node3D _flechaVehiculoFlotante;
	private PuertaInteractiva _puertaSalidaTorre;
	private Vector3 _posInicioTorre;
	private Vector3 _posPuertaTorre;
	private Vector3 _posSalidaTorre;
	private bool _gasolineraDetonada = false;
	private bool _slowMoRejaHecho = false;
	private bool _radarReubicado = false;
	private bool _radioDir1Hecha = false;
	private bool _radioDir2Hecha = false;
	private bool _radioAbordarPumaHecha = false;
	private bool _radioPumaAv107Hecha = false;
	private bool _radioPumaAcercandoHecha = false;
	private bool _radioMotoAv106Hecha = false;
	private bool _radioMotoCercaCallejonHecha = false;
	private bool _radioBajarMotoRpgHecha = false;
	private bool _evtPumaAbordadoLog = false;
	private bool _evtMotoAbordadaLog = false;
	private bool _t72Spawneado = false;
	private bool _volcaduraIniciada = false;
	private bool _volcaduraTerminada = false;
	private bool _motoDesplegada = false;
	private bool _rpgEntregado = false;
	private bool _explFinalHecha = false;
	private float _finDelay = 0.0f;

	private static readonly Vector3 PosGasolinera = new Vector3(133.54f, 9.23f, 440.54f);

	private void EstablecerObjetivoRuta(string detalle)
	{
		_fx?.EstablecerObjetivo(detalle, TituloRutaHud);
	}

	private float ProyectarDistanciaEnPolilinea(Vector2[] pts, Vector2 pos)
	{
		if (pts == null || pts.Length < 2) return 0.0f;
		float bestSq = float.MaxValue;
		float bestDist = 0.0f;
		float acum = 0.0f;
		for (int i = 0; i < pts.Length - 1; i++)
		{
			Vector2 a = pts[i];
			Vector2 b = pts[i + 1];
			Vector2 ab = b - a;
			float lenSq = ab.LengthSquared();
			float segLen = Mathf.Sqrt(lenSq);
			float t = lenSq > 0.0001f ? Mathf.Clamp((pos - a).Dot(ab) / lenSq, 0.0f, 1.0f) : 0.0f;
			Vector2 proj = a + ab * t;
			float dSq = proj.DistanceSquaredTo(pos);
			if (dSq < bestSq)
			{
				bestSq = dSq;
				bestDist = acum + segLen * t;
			}
			acum += segLen;
		}
		return bestDist;
	}

	public void Inicializar(Mundo mundo, Jugador jugador, EfectosCinematicosMision fx)
	{
		_mundo = mundo;
		_jugador = jugador;
		_fx = fx;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "MisionPersecucionDirector";

		_rutaMision3D = new RutaMision3D();
		AddChild(_rutaMision3D);
		_rutaMision3D.Inicializar(_mundo, _jugador);

		if (_fx != null)
		{
			_fx.AlPulsarSeguirOpen = ContinuarEnMundoAbierto;
			_fx.AlPulsarReintentar = ReintentarDesdeCheckpoint;
			_fx.AlPulsarRepetirDesdeInicio = () => IniciarFase1_TorreCentral(elegirNuevaRuta: true);
			_fx.AlPulsarLobby = () => _jugador?.VolverALobbyMovil();
		}

		IniciarFase1_TorreCentral();
	}

	public override void _ExitTree()
	{
		_mundo?.Gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		_mundo?.Clima?.EstablecerHoraMisionCinematica(12.0f, false);
	}

	private static void DesactivarSombrasRecursivo(Node n)
	{
		if (n is MeshInstance3D mi) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (var c in n.GetChildren()) DesactivarSombrasRecursivo(c);
	}

	private void ActualizarLucesVehiculoRiel(VehiculoRiel vr, bool encender)
	{
		if (vr == null || vr.LucesEncendidas == encender) return;
		vr.LucesEncendidas = encender;
		if (vr.MatFaroDel != null) vr.MatFaroDel.EmissionEnergyMultiplier = encender ? 3.8f : 0.0f;
		if (vr.MatLuzTras != null) vr.MatLuzTras.EmissionEnergyMultiplier = encender ? 2.6f : 0.0f;
		if (vr.HazIzq != null) vr.HazIzq.Visible = encender;
		if (vr.HazDer != null) vr.HazDer.Visible = encender;
		if (vr.SpotFaroPc != null) vr.SpotFaroPc.Visible = encender;
	}

	private void ActualizarHoraMision(float targetHora, float dt, float velocidad)
	{
		_horaMisionActual = dt <= 0.0f ? targetHora : Mathf.MoveToward(_horaMisionActual, targetHora, velocidad * dt);
		_acumSyncClima += dt;
		if (dt <= 0.0f || _acumSyncClima >= 0.25f)
		{
			_acumSyncClima = 0.0f;
			_mundo?.Clima?.EstablecerHoraMisionCinematica(_horaMisionActual, true);
			bool encender = _horaMisionActual >= 17.55f;
			_pickupLibre?.EstablecerLucesEncendidas(encender);
			ActualizarLucesVehiculoRiel(_minivan, encender);
			ActualizarLucesVehiculoRiel(_suvFugitivo, encender);
		}
	}

	private float LongitudPolilinea(Vector2[] pts)
	{
		float total = 0.0f;
		for (int i = 0; i < pts.Length - 1; i++) total += pts[i].DistanceTo(pts[i + 1]);
		return total;
	}

	private void MuestrearPolilinea(Vector2[] pts, float dist, out Vector2 pos, out Vector2 dir)
	{
		if (pts == null || pts.Length < 2)
		{
			pos = pts != null && pts.Length == 1 ? pts[0] : Vector2.Zero;
			dir = Vector2.Right;
			return;
		}
		float rem = Mathf.Max(0.0f, dist);
		for (int i = 0; i < pts.Length - 1; i++)
		{
			float segLen = pts[i].DistanceTo(pts[i + 1]);
			if (rem <= segLen || i == pts.Length - 2)
			{
				float t = segLen > 0.001f ? Mathf.Clamp(rem / segLen, 0.0f, 1.0f) : 0.0f;
				pos = pts[i].Lerp(pts[i + 1], t);
				dir = (pts[i + 1] - pts[i]).Normalized();
				return;
			}
			rem -= segLen;
		}
		pos = pts[pts.Length - 1];
		dir = (pts[pts.Length - 1] - pts[pts.Length - 2]).Normalized();
	}

	private VehiculoRiel CrearVehiculoRiel(string nombre, string rutaGlb, Color colorPintura, Vector2[] ruta, float distInicial, bool conAnclaTolva, bool conTiradores)
	{
		var raiz = new Node3D { Name = nombre };
		AddChild(raiz);

		var visual = new Node3D { Name = "Visual" };
		raiz.AddChild(visual);

		Node3D rFl = null, rFr = null, rRl = null, rRr = null;
		if (ResourceLoader.Exists(rutaGlb))
		{
			var sc = ResourceLoader.Load<PackedScene>(rutaGlb);
			if (sc != null)
			{
				var inst = sc.Instantiate<Node3D>();
				visual.AddChild(inst);
				bool esCarmesi = nombre.Contains("Minivan", StringComparison.OrdinalIgnoreCase);
				TenirCarroceriaLigera(inst, colorPintura, esCarmesiBrillante: esCarmesi);
				DesactivarSombrasRecursivo(inst);
				rFl = BuscarNodoRueda(inst, "Wheel_FL");
				rFr = BuscarNodoRueda(inst, "Wheel_FR");
				rRl = BuscarNodoRueda(inst, "Wheel_RL");
				rRr = BuscarNodoRueda(inst, "Wheel_RR");
			}
		}
		else
		{
			visual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.0f, 1.6f, 4.6f) },
				Position = new Vector3(0, 0.85f, 0),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = colorPintura, Roughness = 0.45f },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		// Faros delanteros y traseros empotrados al ras de la carrocería + conos ligeros (+ 1 SpotLight solo PC)
		var matDel = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.96f, 0.94f, 0.86f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.94f, 0.78f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.18f,
		};
		var matTras = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.45f, 0.05f, 0.05f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.12f, 0.08f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.22f,
		};
		var meshDel = new BoxMesh { Size = new Vector3(0.20f, 0.11f, 0.04f) };
		var meshTras = new BoxMesh { Size = new Vector3(0.20f, 0.10f, 0.04f) };
		visual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(-0.58f, 0.76f, -2.24f), MaterialOverride = matDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		visual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(0.58f, 0.76f, -2.24f), MaterialOverride = matDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		visual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(-0.58f, 0.80f, 2.24f), MaterialOverride = matTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		visual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(0.58f, 0.80f, 2.24f), MaterialOverride = matTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var matHaz = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.94f, 0.72f, 0.11f),
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var meshHaz = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.76f, Height = 5.6f, RadialSegments = 8 };
		var hazIzq = new MeshInstance3D
		{
			Mesh = meshHaz,
			Position = new Vector3(-0.72f, 0.70f, -5.15f),
			Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		var hazDer = new MeshInstance3D
		{
			Mesh = meshHaz,
			Position = new Vector3(0.72f, 0.70f, -5.15f),
			Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		visual.AddChild(hazIzq);
		visual.AddChild(hazDer);

		SpotLight3D spotPc = null;
		if (!_esMovil)
		{
			spotPc = new SpotLight3D
			{
				Position = new Vector3(0.0f, 0.92f, -2.40f),
				Rotation = new Vector3(Mathf.DegToRad(-7.0f), 0.0f, 0.0f),
				LightColor = new Color(1.0f, 0.94f, 0.78f),
				LightEnergy = 2.8f,
				SpotRange = 30.0f,
				SpotAngle = 38.0f,
				ShadowEnabled = false,
				Visible = false,
			};
			visual.AddChild(spotPc);
		}

		// Conductor decorativo animado al volante (sin IA libre de manejo)
		var chofer = CrearSiluetaOperador(new Color(0.18f, 0.22f, 0.26f), new Color(0.76f, 0.58f, 0.44f));
		chofer.Position = new Vector3(-0.42f, 0.55f, -0.35f);
		visual.AddChild(chofer);

		if (conTiradores)
		{
			var t1 = CrearSiluetaOperador(new Color(0.32f, 0.12f, 0.12f), new Color(0.72f, 0.54f, 0.42f));
			t1.Position = new Vector3(-0.45f, 0.72f, 1.55f);
			visual.AddChild(t1);
			var t2 = CrearSiluetaOperador(new Color(0.28f, 0.12f, 0.12f), new Color(0.68f, 0.50f, 0.38f));
			t2.Position = new Vector3(0.45f, 0.72f, 1.55f);
			visual.AddChild(t2);
		}

		Node3D anclaTolva = null;
		if (conAnclaTolva)
		{
			anclaTolva = new Node3D { Name = "AnclaTolvaJugador", Position = new Vector3(0.0f, 0.96f, 1.45f) };
			raiz.AddChild(anclaTolva);
		}

		// Collider ajustado exactamente al perfil real de la carrocería: Capa 4 (impactos bala) + Capa 1 (sólido para que el avatar/moto no atraviesen el capó!)
		var colBody = new StaticBody3D { Name = $"{nombre}_HitBody", CollisionLayer = 1 | 4, CollisionMask = 0 };
		colBody.SetMeta("mision_vehiculo_nombre", nombre);
		colBody.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.88f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(1.80f, 1.54f, 4.32f) }
		});
		raiz.AddChild(colBody);

		var vr = new VehiculoRiel
		{
			Raiz = raiz,
			Visual = visual,
			AnclaTolva = anclaTolva,
			ColliderHit = colBody,
			Ruta = ruta,
			DistRecorrida = distInicial,
			LongitudTotal = LongitudPolilinea(ruta),
			Velocidad = 0.0f,
			MatFaroDel = matDel,
			MatLuzTras = matTras,
			HazIzq = hazIzq,
			HazDer = hazDer,
			SpotFaroPc = spotPc,
			RuedaFL = rFl,
			RuedaFR = rFr,
			RuedaRL = rRl,
			RuedaRR = rRr,
		};

		PosicionarVehiculoRiel(vr, 0.0f, conInclinacion: false);
		ActualizarLucesVehiculoRiel(vr, _horaMisionActual >= 17.55f);
		return vr;
	}

	private static Node3D CrearSiluetaOperador(Color colRopa, Color colPiel)
	{
		var n = new Node3D();
		var matR = new StandardMaterial3D { AlbedoColor = colRopa, Roughness = 0.85f };
		var matP = new StandardMaterial3D { AlbedoColor = colPiel, Roughness = 0.80f };
		n.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.56f, 0.24f) }, Position = new Vector3(0, 0.35f, 0), MaterialOverride = matR, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		n.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.24f, 0.24f) }, Position = new Vector3(0, 0.78f, 0), MaterialOverride = matP, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		return n;
	}

	private static void TenirCarroceriaLigera(Node n, Color tint, bool esCarmesiBrillante = false)
	{
		if (n is MeshInstance3D mi && mi.Mesh != null)
		{
			string nm = mi.Name.ToString().ToLowerInvariant();
			if (nm.Contains("wheel") || nm.Contains("glass") || nm.Contains("window") || nm.Contains("tire")) return;
			int surf = mi.Mesh.GetSurfaceCount();
			for (int s = 0; s < surf; s++)
			{
				if (mi.GetActiveMaterial(s) is not StandardMaterial3D sm) continue;
				string mNom = (sm.ResourceName ?? "").ToLowerInvariant();
				if (mNom.Contains("glass") || mNom.Contains("window") || mNom.Contains("tire") || mNom.Contains("rubber") || mNom.Contains("light") || mNom.Contains("chrome")) continue;
				var copia = (StandardMaterial3D)sm.Duplicate();
				if (esCarmesiBrillante)
				{
					// Rojo carmesí brillante saturado y metálico (cero lavado a rosado!)
					bool esSuperficiePintura = s == 0 || mNom.Contains("body") || mNom.Contains("paint") || mNom.Contains("car") || mNom.Contains("main") || (sm.AlbedoColor.R + sm.AlbedoColor.G + sm.AlbedoColor.B > 0.75f);
					if (esSuperficiePintura)
					{
						copia.AlbedoTexture = null;
						copia.AlbedoColor = tint;
						copia.Roughness = 0.20f;
						copia.Metallic = 0.28f;
						copia.EmissionEnabled = true;
						copia.Emission = new Color(0.55f, 0.01f, 0.03f);
						copia.EmissionEnergyMultiplier = 0.14f;
					}
					else
					{
						copia.AlbedoColor = copia.AlbedoColor.Lerp(tint, 0.65f);
					}
				}
				else
				{
					copia.AlbedoColor = copia.AlbedoColor.Lerp(tint, 0.55f);
				}
				mi.SetSurfaceOverrideMaterial(s, copia);
			}
		}
		foreach (var c in n.GetChildren()) TenirCarroceriaLigera(c, tint, esCarmesiBrillante);
	}

	private void PosicionarVehiculoRiel(VehiculoRiel vr, float dt, bool conInclinacion)
	{
		if (vr == null || vr.Raiz == null || !IsInstanceValid(vr.Raiz)) return;
		MuestrearPolilinea(vr.Ruta, vr.DistRecorrida, out Vector2 p2, out Vector2 d2);
		Vector2 perp = new Vector2(-d2.Y, d2.X);
		float velLat;
		if (vr.ControlLateralDirecto)
		{
			velLat = vr.VelocidadLateral;
		}
		else
		{
			float prevLat = vr.DesplazamientoLateral;
			if (dt > 0.0f)
			{
				vr.DesplazamientoLateral = Mathf.Lerp(vr.DesplazamientoLateral, vr.DesplazamientoLateralObj, Mathf.Clamp(dt * 5.2f, 0.0f, 1.0f));
			}
			else
			{
				vr.DesplazamientoLateral = vr.DesplazamientoLateralObj;
			}
			velLat = dt > 0.001f ? (vr.DesplazamientoLateral - prevLat) / dt : 0.0f;
		}
		p2 += perp * vr.DesplazamientoLateral;

		float y = _mundo != null ? _mundo.ObtenerAlturaSuelo(p2.X, p2.Y) : 9.0f;
		float pitchTerreno = 0.0f;
		float rollTerreno = 0.0f;
		if (_mundo != null)
		{
			Vector2 pF = p2 + d2 * 1.65f;
			Vector2 pB = p2 - d2 * 1.65f;
			Vector2 pL = p2 - perp * 0.80f;
			Vector2 pR = p2 + perp * 0.80f;
			float yF = _mundo.ObtenerAlturaSuelo(pF.X, pF.Y);
			float yB = _mundo.ObtenerAlturaSuelo(pB.X, pB.Y);
			float yL = _mundo.ObtenerAlturaSuelo(pL.X, pL.Y);
			float yR = _mundo.ObtenerAlturaSuelo(pR.X, pR.Y);
			y = Mathf.Max(y, (yF + yB) * 0.5f) + 0.02f;
			pitchTerreno = Mathf.Clamp(Mathf.Atan2(yF - yB, 3.30f), -0.28f, 0.28f);
			rollTerreno = Mathf.Clamp(Mathf.Atan2(yR - yL, 1.60f), -0.22f, 0.22f);
		}
		vr.Raiz.GlobalPosition = new Vector3(p2.X, y, p2.Y);

		float yawRutaObj = Mathf.Atan2(-d2.X, -d2.Y);
		vr.YawRutaSuave = dt <= 0.0f ? yawRutaObj : Mathf.LerpAngle(vr.YawRutaSuave, yawRutaObj, Mathf.Clamp(dt * 7.5f, 0.0f, 1.0f));

		float yawFactor = vr.ControlLateralDirecto ? 0.036f : 0.032f;
		float yawMax = vr.ControlLateralDirecto ? 0.24f : 0.22f;
		float yawLerp = vr.ControlLateralDirecto ? 12.0f : 6.5f;
		float yawObj = yawRutaObj - Mathf.Clamp(velLat * yawFactor, -yawMax, yawMax);
		float yawDiff = Mathf.Wrap(yawObj - vr.YawSuave, -Mathf.Pi, Mathf.Pi);
		vr.YawSuave = dt <= 0.0f ? yawObj : Mathf.LerpAngle(vr.YawSuave, yawObj, Mathf.Clamp(dt * yawLerp, 0.0f, 1.0f));
		vr.Raiz.Rotation = new Vector3(0.0f, vr.YawSuave, 0.0f);

		if (vr.Visual != null)
		{
			if (conInclinacion)
			{
				float rollFactor = vr.ControlLateralDirecto ? 0.026f : 0.018f;
				float rollMax = vr.ControlLateralDirecto ? 0.22f : 0.18f;
				float targetRoll = rollTerreno + Mathf.Clamp(-yawDiff * 0.45f - velLat * rollFactor, -rollMax, rollMax);
				float targetPitch = pitchTerreno + Mathf.Clamp(Mathf.Sin(vr.DistRecorrida * 0.35f) * 0.015f, -0.04f, 0.04f);
				vr.RollSuave = Mathf.Lerp(vr.RollSuave, targetRoll, Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f));
				vr.PitchSuave = Mathf.Lerp(vr.PitchSuave, targetPitch, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
			}
			else
			{
				vr.RollSuave = rollTerreno;
				vr.PitchSuave = pitchTerreno;
			}
			vr.Visual.Rotation = new Vector3(vr.PitchSuave, 0.0f, vr.RollSuave);
		}
		if (dt > 0.0f && vr.Velocidad > 0.5f)
		{
			float spin = (vr.Velocidad / 0.36f) * dt;
			vr.RuedaFL?.RotateX(-spin);
			vr.RuedaFR?.RotateX(-spin);
			if (!vr.CauchoTraseroExplotado) vr.RuedaRL?.RotateX(-spin);
			vr.RuedaRR?.RotateX(-spin);
		}
	}

	private static Node3D BuscarNodoRueda(Node raiz, string sub)
	{
		if (raiz == null) return null;
		foreach (var c in raiz.GetChildren())
		{
			if (c is Node3D n3 && n3.Name.ToString().Contains(sub, StringComparison.OrdinalIgnoreCase)) return n3;
			var r = BuscarNodoRueda(c, sub);
			if (r != null) return r;
		}
		return null;
	}

	private static void AsegurarRecursosMarcasBala()
	{
		if (_sharedMeshDiscoBala == null)
		{
			// Escala estilizada realista para impacto de .50 BMG (~5-8 cm), fina y pegada al metal/vidrio (jamás discos gigantes)
			_sharedMeshDiscoBala = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.008f, RadialSegments = 8 };
			_sharedMeshAnilloBala = new CylinderMesh { TopRadius = 0.044f, BottomRadius = 0.044f, Height = 0.005f, RadialSegments = 10 };
			_sharedMeshVidrioRoto = new CylinderMesh { TopRadius = 0.068f, BottomRadius = 0.068f, Height = 0.006f, RadialSegments = 8 };
			_sharedMatBalaHueco = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.02f, 0.02f, 0.025f),
				Roughness = 0.96f,
				Metallic = 0.05f,
			};
			_sharedMatBalaBordeMetal = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.36f, 0.38f, 0.42f),
				Roughness = 0.38f,
				Metallic = 0.88f,
			};
			_sharedMatVidrioRoto = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.66f, 0.76f, 0.84f, 0.48f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				Roughness = 0.22f,
			};
		}
	}

	/// <summary>
	/// Estampa impactos estilizados y realistas de bala adheridos exactamente al perfil de la carrocería
	/// y cabina inclinada de la Minivan o SUV (jamás flotando fuera del chasis).
	/// </summary>
	private void AplicarMarcaImpactoBalaAVehiculo(VehiculoRiel vr, Vector3 hitPosWorld)
	{
		if (vr?.Visual == null || !IsInstanceValid(vr.Visual)) return;
		AsegurarRecursosMarcasBala();

		vr.ImpactosBala++;
		Vector3 localHit = vr.Visual.ToLocal(hitPosWorld);
		// Perfil ajustado a la carrocería real de car_minivan.glb / car_suv.glb (la cabina superior se estrecha en X y Z!)
		localHit.Y = Mathf.Clamp(localHit.Y, 0.42f, 1.56f);
		float tCabina = Mathf.Clamp((localHit.Y - 0.96f) / 0.56f, 0.0f, 1.0f);
		float halfX = Mathf.Lerp(0.87f, 0.70f, tCabina);
		float halfZ = Mathf.Lerp(2.16f, 1.94f, tCabina);
		float yMax = 1.56f;
		localHit.X = Mathf.Clamp(localHit.X, -halfX, halfX);
		localHit.Z = Mathf.Clamp(localHit.Z, -halfZ, halfZ);

		float dx = halfX - Mathf.Abs(localHit.X);
		float dz = halfZ - Mathf.Abs(localHit.Z);
		float dy = yMax - localHit.Y;
		Vector3 normalLocal;
		if (dz <= dx && dz <= dy)
		{
			float sgnZ = localHit.Z >= 0.0f ? 1.0f : -1.0f;
			localHit.Z = sgnZ * (halfZ + 0.006f);
			// Mantener impacto dentro del portón/luneta trasera real sin sobresalir por las esquinas curvas
			localHit.X = Mathf.Clamp(localHit.X, -halfX * 0.84f, halfX * 0.84f);
			normalLocal = new Vector3(0.0f, 0.0f, sgnZ);
		}
		else if (dx <= dy)
		{
			float sgnX = localHit.X >= 0.0f ? 1.0f : -1.0f;
			localHit.X = sgnX * (halfX + 0.006f);
			localHit.Z = Mathf.Clamp(localHit.Z, -halfZ * 0.86f, halfZ * 0.86f);
			normalLocal = new Vector3(sgnX, 0.0f, 0.0f);
		}
		else
		{
			localHit.Y = yMax + 0.006f;
			localHit.X = Mathf.Clamp(localHit.X, -0.64f, 0.64f);
			localHit.Z = Mathf.Clamp(localHit.Z, -1.45f, 1.45f);
			normalLocal = Vector3.Up;
		}

		// Reutilizar marcas antiguas si excede 44 impactos (0 impacto en FPS móvil)
		if (vr.MarcasBala.Count >= 44)
		{
			var viejo = vr.MarcasBala[0];
			vr.MarcasBala.RemoveAt(0);
			if (viejo != null && IsInstanceValid(viejo)) viejo.QueueFree();
		}

		bool esVidrio = localHit.Y > 1.04f && Mathf.Abs(normalLocal.Y) < 0.5f;
		var marca = new Node3D { Position = localHit };
		if (Mathf.Abs(normalLocal.Z) > 0.5f)
			marca.Rotation = new Vector3(normalLocal.Z > 0 ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f, 0.0f, 0.0f);
		else if (Mathf.Abs(normalLocal.X) > 0.5f)
			marca.Rotation = new Vector3(0.0f, 0.0f, normalLocal.X > 0 ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f);

		float esc = (float)GD.RandRange(0.78, 1.12);
		marca.Scale = new Vector3(esc, 1.0f, esc);

		if (esVidrio)
		{
			marca.AddChild(new MeshInstance3D
			{
				Mesh = _sharedMeshVidrioRoto,
				MaterialOverride = _sharedMatVidrioRoto,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			marca.AddChild(new MeshInstance3D
			{
				Mesh = _sharedMeshDiscoBala,
				Position = new Vector3(0.0f, 0.003f, 0.0f),
				Scale = new Vector3(0.72f, 1.0f, 0.72f),
				MaterialOverride = _sharedMatBalaHueco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
		else
		{
			marca.AddChild(new MeshInstance3D
			{
				Mesh = _sharedMeshAnilloBala,
				MaterialOverride = _sharedMatBalaBordeMetal,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			marca.AddChild(new MeshInstance3D
			{
				Mesh = _sharedMeshDiscoBala,
				Position = new Vector3(0.0f, 0.003f, 0.0f),
				MaterialOverride = _sharedMatBalaHueco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		vr.Visual.AddChild(marca);
		vr.MarcasBala.Add(marca);

		// Chispas metálicas / astillas + rebote sonoro al perforar la lata
		_mundo.Gestor?.CrearPuffVfx(hitPosWorld, Vector3.Up * 1.6f, 0.24f, 1.10f, 0.30f,
			esVidrio ? new Color(0.88f, 0.96f, 1.0f, 0.92f) : new Color(1.0f, 0.78f, 0.28f, 0.96f), true);
		if (vr.ImpactosBala == 6 && vr.MatLuzTras != null)
		{
			// Romper/atenuar luces traseras tras recibir ráfaga fuerte
			vr.MatLuzTras.EmissionEnergyMultiplier = 0.4f;
		}
		if (vr.ImpactosBala % 7 == 0)
		{
			_mundo.Gestor?.Audio?.ReproducirChispaElectrica(hitPosWorld);
		}
	}

	private void ActualizarHumoDanoVehiculo(VehiculoRiel vr, float dt)
	{
		if (vr == null || vr.Raiz == null || !IsInstanceValid(vr.Raiz)) return;
		if (vr.ImpactosBala < 4 && !vr.CauchoTraseroExplotado) return;
		vr.AcumHumoDano += dt;
		float intHumo = vr.ImpactosBala >= 14 ? 0.09f : (vr.ImpactosBala >= 8 ? 0.14f : 0.22f);
		if (vr.AcumHumoDano >= intHumo)
		{
			vr.AcumHumoDano = 0.0f;
			Vector3 posHumo = vr.Raiz.GlobalPosition + Vector3.Up * 1.15f + vr.Raiz.GlobalTransform.Basis.Z * 1.9f;
			Color colH = vr.ImpactosBala >= 14 ? new Color(0.16f, 0.16f, 0.18f, 0.78f) : new Color(0.54f, 0.54f, 0.56f, 0.56f);
			_mundo.Gestor?.CrearPuffVfx(posHumo, Vector3.Up * 1.8f, 0.36f, vr.ImpactosBala >= 14 ? 2.1f : 1.35f, 0.75f, colH, false);
			if (vr.ImpactosBala >= 16 && GD.Randf() < 0.35f)
			{
				_mundo.Gestor?.CrearPuffVfx(posHumo, Vector3.Up * 2.2f, 0.20f, 0.85f, 0.24f, new Color(1.0f, 0.58f, 0.14f, 0.92f), true);
			}
		}
	}

	private void LimpiarCinematicaCaucho()
	{
		_trozosCaucho.Clear();
		if (_camCinematica != null && IsInstanceValid(_camCinematica))
		{
			_camCinematica.Current = false;
			_camCinematica.QueueFree();
		}
		_camCinematica = null;
		_balaCinematica = null;
		if (_raizCinematicaCaucho != null && IsInstanceValid(_raizCinematicaCaucho))
		{
			_raizCinematicaCaucho.QueueFree();
		}
		_raizCinematicaCaucho = null;
	}

	private void LimpiarGranadas()
	{
		for (int i = 0; i < _granadasActivas.Count; i++)
		{
			var g = _granadasActivas[i];
			if (g?.Raiz != null && IsInstanceValid(g.Raiz)) g.Raiz.QueueFree();
		}
		_granadasActivas.Clear();
		_fx?.MostrarAlertaPeligro("", false);
	}

	private void DestruirPantallaBriefingInmediato()
	{
		if (_pantallaBriefing3D != null && IsInstanceValid(_pantallaBriefing3D))
		{
			_pantallaBriefing3D.QueueFree();
		}
		_pantallaBriefing3D = null;
		_videoBriefing = null;
		_fx?.EstablecerBotonStartBriefing(false);
	}

	private void OmitirBriefingYComenzarAfuera()
	{
		if (!_briefingActivo && FaseActual != FaseMision.Fase1_InicioTorre) return;
		_briefingActivo = false;
		_fx?.DetenerBriefing();
		DestruirPantallaBriefingInmediato();
		_puertaSalidaTorre?.AbrirSiCerrada(_posSalidaTorre, _mundo.Gestor?.Audio);
		if (_pickupLibre != null && IsInstanceValid(_pickupLibre))
		{
			Vector3 dirP = _pickupLibre.GlobalPosition - _posSalidaTorre;
			dirP.Y = 0.0f;
			float yawP = dirP.LengthSquared() > 0.01f ? Mathf.Atan2(-dirP.X, -dirP.Z) : 0.0f;
			_jugador.PosicionarParaMision(_posSalidaTorre + Vector3.Up * 0.02f, yawP);
		}
		_jugador.ArmasBloqueadasPorMision = true;
		_jugador.EstablecerModoCorrerCasualMision();
		TelemetriaLive.Info("MISION", "BRIEFING_OMITIDO_START | Spawn directo afuera de Torre Central");
		ActivarFlechasGuiaPickup(desdeAfuera: true, reproducirVozCopiado: false);
	}

	private void LimpiarBriefingYFlechas()
	{
		_briefingActivo = false;
		_flechasActivas = false;
		if (_fx != null) _fx.AlPulsarStartBriefing = null;
		_fx?.DetenerBriefing();
		DestruirPantallaBriefingInmediato();
		if (_raizFlechasGuia != null && IsInstanceValid(_raizFlechasGuia)) _raizFlechasGuia.QueueFree();
		_raizFlechasGuia = null;
		_flechasCamino.Clear();
		_flechaVehiculoFlotante = null;
		_puertaSalidaTorre = null;
	}

	private void LimpiarMotosHostilesPuma()
	{
		for (int i = 0; i < _motosHostilesPuma.Count; i++)
		{
			var m = _motosHostilesPuma[i];
			if (m?.Raiz != null && IsInstanceValid(m.Raiz)) m.Raiz.QueueFree();
		}
		_motosHostilesPuma.Clear();
		for (int i = 0; i < _camionetasNegrasPuma.Count; i++)
		{
			var c = _camionetasNegrasPuma[i];
			if (c?.Raiz != null && IsInstanceValid(c.Raiz)) c.Raiz.QueueFree();
		}
		_camionetasNegrasPuma.Clear();
		_pumaVolcadoPorCamioneta = false;
		_volcaduraCamionetaTimer = 0.0f;
		if (_alertaAplastarMotoActiva)
		{
			_alertaAplastarMotoActiva = false;
			_fx?.MostrarAlertaPeligro("", false);
		}
		_fx?.ActualizarIndicadorPuma(default);
	}

	private MiniTanquePuma.ObjetivoAutoFireInfo? SeleccionarObjetivoAutoFirePuma(Vector3 posPuma, Vector3 fwdPuma)
	{
		if (FaseActual != FaseMision.Fase4_RadarYMiniTanque || _pumaVolcadoPorCamioneta) return null;

		// 1. MÁXIMA PRIORIDAD: Camioneta Negra embistiendo o atravesándose (<= 82m)
		CamionetaNegraPuma mejorCam = null;
		float bestCamSq = 82.0f * 82.0f;
		for (int i = 0; i < _camionetasNegrasPuma.Count; i++)
		{
			var c = _camionetasNegrasPuma[i];
			if (c == null || c.Eliminada || c.Raiz == null || !IsInstanceValid(c.Raiz) || c.ColliderHit == null) continue;
			float dSq = posPuma.DistanceSquaredTo(c.Raiz.GlobalPosition);
			if (dSq < bestCamSq)
			{
				bestCamSq = dSq;
				mejorCam = c;
			}
		}
		if (mejorCam != null)
		{
			return new MiniTanquePuma.ObjetivoAutoFireInfo
			{
				Nodo = mejorCam.Raiz,
				AlturaApunte = 1.05f,
				ColliderObjetivo = mejorCam.ColliderHit,
				Etiqueta = "CAMIONETA NEGRA",
			};
		}

		// 2. Moto hostil frontal (<= 64m)
		MotoHostilPuma mejorMotoFrontal = null;
		float bestMfSq = 64.0f * 64.0f;
		for (int i = 0; i < _motosHostilesPuma.Count; i++)
		{
			var m = _motosHostilesPuma[i];
			if (m == null || m.Eliminada || m.EsFlanqueador || m.Raiz == null || !IsInstanceValid(m.Raiz) || m.ColliderHit == null) continue;
			float dSq = posPuma.DistanceSquaredTo(m.Raiz.GlobalPosition);
			if (dSq < bestMfSq)
			{
				bestMfSq = dSq;
				mejorMotoFrontal = m;
			}
		}
		if (mejorMotoFrontal != null)
		{
			return new MiniTanquePuma.ObjetivoAutoFireInfo
			{
				Nodo = mejorMotoFrontal.Raiz,
				AlturaApunte = 0.95f,
				ColliderObjetivo = mejorMotoFrontal.ColliderHit,
				Etiqueta = "MOTO HOSTIL",
			};
		}

		// 3. SUV Fugitivo dentro de 92m
		if (_suvFugitivo != null && _suvFugitivo.Raiz != null && IsInstanceValid(_suvFugitivo.Raiz) && _suvFugitivo.ColliderHit != null)
		{
			if (posPuma.DistanceSquaredTo(_suvFugitivo.Raiz.GlobalPosition) <= 92.0f * 92.0f)
			{
				return new MiniTanquePuma.ObjetivoAutoFireInfo
				{
					Nodo = _suvFugitivo.Raiz,
					AlturaApunte = 1.15f,
					ColliderObjetivo = _suvFugitivo.ColliderHit,
					Etiqueta = "SUV FUGITIVO",
				};
			}
		}

		// 4. Moto flanqueadora SOLO si ya pasó su ventana de aplastamiento (> 7.2s) o está lejos (> 11.5m),
		//    para no arruinarle al jugador el momento de aplastarla contra las casas/costado!
		for (int i = 0; i < _motosHostilesPuma.Count; i++)
		{
			var m = _motosHostilesPuma[i];
			if (m == null || m.Eliminada || !m.EsFlanqueador || m.Raiz == null || !IsInstanceValid(m.Raiz) || m.ColliderHit == null) continue;
			float dist = posPuma.DistanceTo(m.Raiz.GlobalPosition);
			if ((m.TiempoAlCostado >= 7.2f || dist > 11.5f) && dist <= 55.0f)
			{
				return new MiniTanquePuma.ObjetivoAutoFireInfo
				{
					Nodo = m.Raiz,
					AlturaApunte = 0.95f,
					ColliderObjetivo = m.ColliderHit,
					Etiqueta = "MOTO ESCOLTA",
				};
			}
		}

		return null;
	}

	private void SpawnearCamionetaNegraPuma(bool esCruceLateral)
	{
		if (_puma == null || !IsInstanceValid(_puma) || _pumaVolcadoPorCamioneta) return;
		if (_camionetasNegrasPuma.Count >= 1) return;

		var rutaSuv = RutaSuvActual;
		float longSuv = LongitudPolilinea(rutaSuv);
		Vector3 posPuma = _puma.GlobalPosition;
		Vector3 fwdPuma = -_puma.GlobalTransform.Basis.Z;
		fwdPuma.Y = 0.0f;
		fwdPuma = fwdPuma.LengthSquared() > 0.01f ? fwdPuma.Normalized() : Vector3.Forward;
		Vector3 rightPuma = new Vector3(-fwdPuma.Z, 0.0f, fwdPuma.X);

		float dPuma = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(posPuma.X, posPuma.Z));
		float lado = GD.Randf() < 0.5f ? -1.0f : 1.0f;

		Vector3 posSpawn;
		Vector3 dirIni;
		float velAtaque;
		if (esCruceLateral)
		{
			// Aparece ~58m adelante desplazada a un costado para dar ~2.5s claros de lectura/esquiva o autofire!
			MuestrearPolilinea(rutaSuv, Mathf.Min(longSuv - 20.0f, dPuma + 58.0f), out Vector2 pRuta, out Vector2 dRuta);
			Vector2 perpRuta = new Vector2(-dRuta.Y, dRuta.X);
			// Elegir el lado más libre de edificios para salir disparada cruzando la vía
			Vector2 candA = pRuta + perpRuta * (lado * 19.5f);
			Vector2 candB = pRuta - perpRuta * (lado * 19.5f);
			if (!_mundo.EstaLibreDeOtrosEdificios(candA.X, candA.Y, -1, 1.8f) && _mundo.EstaLibreDeOtrosEdificios(candB.X, candB.Y, -1, 1.8f))
			{
				lado = -lado;
			}
			float distLat = 19.5f;
			Vector2 pLat = pRuta + perpRuta * (lado * distLat);
			while (distLat > 9.5f && !_mundo.EstaLibreDeOtrosEdificios(pLat.X, pLat.Y, -1, 1.6f))
			{
				distLat -= 2.5f;
				pLat = pRuta + perpRuta * (lado * distLat);
			}
			posSpawn = new Vector3(pLat.X, _mundo.ObtenerAlturaSuelo(pLat.X, pLat.Y) + 0.05f, pLat.Y);
			if (posSpawn.DistanceTo(posPuma) < 46.0f) return;
			Vector3 puntoIntercept = posPuma + fwdPuma * 22.0f - rightPuma * (lado * 3.0f);
			dirIni = (puntoIntercept - posSpawn);
			dirIni.Y = 0.0f;
			dirIni = dirIni.LengthSquared() > 0.01f ? dirIni.Normalized() : -rightPuma * lado;
			velAtaque = 18.5f;
		}
		else
		{
			// Se lanza de frente por la calzada (~68m adelante sobre la ruta) directo hacia el Puma
			MuestrearPolilinea(rutaSuv, Mathf.Min(longSuv - 18.0f, dPuma + 68.0f), out Vector2 pRuta, out Vector2 dRuta);
			Vector2 perpRuta = new Vector2(-dRuta.Y, dRuta.X);
			Vector2 pFrente = pRuta + perpRuta * (lado * 1.15f);
			posSpawn = new Vector3(pFrente.X, _mundo.ObtenerAlturaSuelo(pFrente.X, pFrente.Y) + 0.05f, pFrente.Y);
			if (posSpawn.DistanceTo(posPuma) < 52.0f) return;
			dirIni = (posPuma - posSpawn);
			dirIni.Y = 0.0f;
			dirIni = dirIni.LengthSquared() > 0.01f ? dirIni.Normalized() : -fwdPuma;
			velAtaque = 22.5f;
		}

		var raiz = new Node3D
		{
			Name = esCruceLateral ? "CamionetaNegraCruce" : "CamionetaNegraEmboscada",
			Position = posSpawn,
			Rotation = new Vector3(0.0f, Mathf.Atan2(-dirIni.X, -dirIni.Z), 0.0f),
		};
		AddChild(raiz);
		var visual = new Node3D { Name = "Visual" };
		raiz.AddChild(visual);

		string rutaGlb = esCruceLateral ? "res://assets/models/vehicles/car_offroad.glb" : "res://assets/models/vehicles/car_suv.glb";
		if (!ResourceLoader.Exists(rutaGlb)) rutaGlb = "res://assets/models/vehicles/car_suv.glb";

		Node3D rFl = null, rFr = null, rRl = null, rRr = null;
		if (ResourceLoader.Exists(rutaGlb))
		{
			var sc = ResourceLoader.Load<PackedScene>(rutaGlb);
			if (sc != null)
			{
				var inst = sc.Instantiate<Node3D>();
				inst.Scale = Vector3.One * 1.08f; // Camioneta táctica negra imponente
				visual.AddChild(inst);
				TenirCarroceriaCamionetaNegra(inst);
				DesactivarSombrasRecursivo(inst);
				rFl = BuscarNodoRueda(inst, "Wheel_FL");
				rFr = BuscarNodoRueda(inst, "Wheel_FR");
				rRl = BuscarNodoRueda(inst, "Wheel_RL");
				rRr = BuscarNodoRueda(inst, "Wheel_RR");
			}
		}
		else
		{
			visual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.15f, 1.70f, 4.75f) },
				Position = new Vector3(0.0f, 0.90f, 0.0f),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.04f, 0.045f, 0.055f), Metallic = 0.35f, Roughness = 0.25f },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		// Faros delanteros hiper-brillantes + luz estroboscópica clara en el techo para lectura instantánea
		var matFaro = new StandardMaterial3D
		{
			AlbedoColor = Colors.White,
			EmissionEnabled = true,
			Emission = new Color(0.85f, 0.98f, 1.0f),
			EmissionEnergyMultiplier = 5.5f,
		};
		var meshFaro = new BoxMesh { Size = new Vector3(0.28f, 0.14f, 0.08f) };
		visual.AddChild(new MeshInstance3D { Mesh = meshFaro, Position = new Vector3(-0.68f, 0.85f, -2.36f), MaterialOverride = matFaro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		visual.AddChild(new MeshInstance3D { Mesh = meshFaro, Position = new Vector3(0.68f, 0.85f, -2.36f), MaterialOverride = matFaro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var matAlertaTecho = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.55f, 0.72f),
		};
		var luzTecho = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.75f, 0.12f, 0.20f) },
			Position = new Vector3(0.0f, 1.92f, -0.15f),
			MaterialOverride = matAlertaTecho,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		visual.AddChild(luzTecho);

		var colHit = new StaticBody3D { Name = "CamionetaNegra_Hit", CollisionLayer = 4, CollisionMask = 0 };
		colHit.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.95f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(2.25f, 1.85f, 4.90f) } });
		raiz.AddChild(colHit);

		_camionetasNegrasPuma.Add(new CamionetaNegraPuma
		{
			Raiz = raiz,
			Visual = visual,
			ColliderHit = colHit,
			EsCruceLateral = esCruceLateral,
			LadoOrigen = lado,
			LadoEscape = -lado,
			DirAtaque = dirIni,
			Velocidad = velAtaque,
			Salud = 210.0f,
			SaludMax = 210.0f,
			RuedaFL = rFl,
			RuedaFR = rFr,
			RuedaRL = rRl,
			RuedaRR = rRr,
			LuzAlertaTecho = luzTecho,
		});

		_mundo.Gestor?.Audio?.ReproducirChirridoCauchos(0.65f, posSpawn);
		TelemetriaLive.Info("MISION", $"CAMIONETA_NEGRA_SPAWN | cruce={esCruceLateral} pos=({posSpawn.X:F1},{posSpawn.Z:F1})");
	}

	private static void TenirCarroceriaCamionetaNegra(Node n)
	{
		if (n is MeshInstance3D mi && mi.Mesh != null)
		{
			string nm = mi.Name.ToString().ToLowerInvariant();
			if (nm.Contains("wheel") || nm.Contains("tire")) return;
			int surf = mi.Mesh.GetSurfaceCount();
			for (int s = 0; s < surf; s++)
			{
				if (mi.GetActiveMaterial(s) is not StandardMaterial3D sm) continue;
				string mNom = (sm.ResourceName ?? "").ToLowerInvariant();
				if (mNom.Contains("tire") || mNom.Contains("rubber") || mNom.Contains("light")) continue;
				var copia = (StandardMaterial3D)sm.Duplicate();
				if (mNom.Contains("glass") || mNom.Contains("window"))
				{
					copia.AlbedoColor = new Color(0.04f, 0.05f, 0.07f, 0.92f);
					copia.Roughness = 0.12f;
				}
				else
				{
					copia.AlbedoTexture = null;
					copia.AlbedoColor = new Color(0.04f, 0.045f, 0.06f);
					copia.Metallic = 0.36f;
					copia.Roughness = 0.24f;
				}
				mi.SetSurfaceOverrideMaterial(s, copia);
			}
		}
		foreach (var c in n.GetChildren()) TenirCarroceriaCamionetaNegra(c);
	}

	private void DestruirCamionetaNegraPuma(CamionetaNegraPuma cam, Vector3 dirImpacto)
	{
		if (cam == null || cam.Eliminada) return;
		cam.Eliminada = true;
		cam.TimerMuerte = 0.0f;
		Vector3 pos = cam.Raiz != null && IsInstanceValid(cam.Raiz) ? cam.Raiz.GlobalPosition : Vector3.Zero;
		if (cam.ColliderHit != null && IsInstanceValid(cam.ColliderHit)) cam.ColliderHit.QueueFree();
		cam.ColliderHit = null;

		Vector3 emp = dirImpacto;
		emp.Y = 0.0f;
		emp = emp.LengthSquared() > 0.01f ? emp.Normalized() : Vector3.Right;
		cam.VelMuerte = emp * 11.0f + Vector3.Up * 5.8f;

		_mundo.Gestor?.DetonarExplosion(pos + Vector3.Up * 1.1f, 4.8f, 0.0f, 0.0f);
		_mundo.Gestor?.CrearPuffVfx(pos + Vector3.Up * 1.0f, Vector3.Up * 3.8f, 0.95f, 3.8f, 1.0f, new Color(1.0f, 0.62f, 0.16f, 0.96f), true);
		_mundo.Gestor?.CrearPuffVfx(pos + Vector3.Up * 1.2f, Vector3.Up * 2.4f, 1.10f, 4.2f, 1.55f, new Color(0.14f, 0.14f, 0.16f, 0.86f), false);
		_jugador?.AplicarSacudida(0.36f);
		_mundo.Combate?.MostrarAlerta("💥 ¡CAMIONETA NEGRA DESTRUIDA POR EL 30mm! (+450 pts)", 2.2f);
		_fx?.SumarPuntos(450, "CAMIONETA NEGRA DESTRUIDA", new Color(0.45f, 1.0f, 0.76f));
	}

	private void ReproducirReboteBlindaje(Vector3 posImpacto)
	{
		if (_cooldownReboteSfx > 0.0f) return;
		_cooldownReboteSfx = 0.14f;
		const string rutaSfx = "res://assets/audio/mision1/mision_rebote_blindaje.wav";
		if (_audioRebotePool[0] == null || !IsInstanceValid(_audioRebotePool[0]))
		{
			AudioStream st = ResourceLoader.Exists(rutaSfx) ? ResourceLoader.Load<AudioStream>(rutaSfx) : null;
			for (int i = 0; i < _audioRebotePool.Length; i++)
			{
				_audioRebotePool[i] = new AudioStreamPlayer { Name = $"AudioReboteBlindaje_{i}", Stream = st, VolumeDb = -1.5f };
				AddChild(_audioRebotePool[i]);
			}
		}
		var pl = _audioRebotePool[_audioReboteIdx];
		_audioReboteIdx = (_audioReboteIdx + 1) % _audioRebotePool.Length;
		if (pl != null && pl.Stream != null)
		{
			pl.PitchScale = (float)GD.RandRange(0.90, 1.18);
			pl.Play();
		}
		_mundo.Gestor?.CrearPuffVfx(posImpacto, Vector3.Up * 1.4f, 0.16f, 0.62f, 0.16f, new Color(1.0f, 0.86f, 0.34f, 0.96f), true);
	}

	private void SpawnearMotoHostilPuma(bool esFlanqueador)
	{
		if (_puma == null || !IsInstanceValid(_puma)) return;
		int maxMotos = _esMovil ? 2 : 3;
		if (_motosHostilesPuma.Count >= maxMotos) return;

		Vector3 fwd = -_puma.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);
		float lado = GD.Randf() < 0.5f ? -1.0f : 1.0f;

		Vector3 posIni = esFlanqueador
			? _puma.GlobalPosition - fwd * 7.5f + right * (lado * 3.10f)
			: _puma.GlobalPosition + fwd * 26.0f + right * (lado * 2.0f);
		posIni.Y = _mundo.ObtenerAlturaSuelo(posIni.X, posIni.Z);

		var raiz = new Node3D { Name = esFlanqueador ? "MotoHostilFlanqueo" : "MotoHostilFrontal", Position = posIni };
		AddChild(raiz);
		var visual = new Node3D { Name = "Visual" };
		raiz.AddChild(visual);

		const string rutaMoto = "res://assets/models/motorcycle.glb";
		if (ResourceLoader.Exists(rutaMoto))
		{
			var sc = ResourceLoader.Load<PackedScene>(rutaMoto);
			if (sc != null)
			{
				var inst = sc.Instantiate<Node3D>();
				inst.Scale = Vector3.One * 0.84f;
				inst.Rotation = new Vector3(0.0f, Mathf.Pi, 0.0f);
				visual.AddChild(inst);
				TenirCarroceriaLigera(inst, new Color(0.86f, 0.16f, 0.14f));
				DesactivarSombrasRecursivo(inst);
			}
		}
		else
		{
			visual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.75f, 0.95f, 2.0f) },
				Position = new Vector3(0.0f, 0.55f, 0.0f),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.16f, 0.14f), Roughness = 0.45f },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		// Piloto + tirador hostil ultraligeros (0 sombras -> 0 costo FPS)
		var piloto = CrearSiluetaOperador(new Color(0.14f, 0.14f, 0.16f), new Color(0.72f, 0.54f, 0.40f));
		piloto.Position = new Vector3(0.0f, 0.58f, -0.10f);
		visual.AddChild(piloto);
		var artillero = CrearSiluetaOperador(new Color(0.55f, 0.12f, 0.12f), new Color(0.68f, 0.50f, 0.38f));
		artillero.Position = new Vector3(0.0f, 0.62f, 0.52f);
		visual.AddChild(artillero);

		// Collider ligero para recibir disparos del cañón 30mm del SPz Puma
		var colHit = new StaticBody3D { Name = "MotoHostil_Hit", CollisionLayer = 4, CollisionMask = 0 };
		colHit.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.85f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(1.1f, 1.5f, 2.2f) } });
		raiz.AddChild(colHit);

		_motosHostilesPuma.Add(new MotoHostilPuma
		{
			Raiz = raiz,
			Visual = visual,
			ColliderHit = colHit,
			EsFlanqueador = esFlanqueador,
			LadoLat = lado,
			DistAdelante = (float)GD.RandRange(13.5, 20.0),
			Salud = esFlanqueador ? 135.0f : 90.0f,
			AcumDisparo = (float)GD.RandRange(0.4, 1.0),
			FaseZigZag = (float)GD.RandRange(0.0, 6.28),
			DuracionVentanaCostado = (float)GD.RandRange(7.8, 9.8),
		});
	}

	private void EliminarMotoHostilPuma(MotoHostilPuma m, string alertaTexto, Vector3 dirEmpuje)
	{
		if (m == null || m.Eliminada) return;
		m.Eliminada = true;
		m.TimerMuerte = 0.0f;
		Vector3 pos = m.Raiz != null && IsInstanceValid(m.Raiz) ? m.Raiz.GlobalPosition : Vector3.Zero;
		if (m.ColliderHit != null && IsInstanceValid(m.ColliderHit)) m.ColliderHit.QueueFree();
		m.ColliderHit = null;

		_mundo.Gestor?.Audio?.ReproducirAplastamientoTanque(pos);
		_mundo.Gestor?.CrearPuffVfx(pos + Vector3.Up * 0.7f, Vector3.Up * 2.8f + dirEmpuje * 2.5f, 0.55f, 2.4f, 0.75f, new Color(1.0f, 0.58f, 0.16f, 0.96f), true);
		_mundo.Gestor?.CrearPuffVfx(pos + Vector3.Up * 0.9f, Vector3.Up * 2.0f, 0.70f, 2.8f, 1.15f, new Color(0.18f, 0.18f, 0.20f, 0.82f), false);
		_jugador?.AplicarSacudida(0.32f);
		_mundo.Combate?.MostrarAlerta(alertaTexto, 2.0f);
		if (alertaTexto.Contains("APLASTADA", StringComparison.OrdinalIgnoreCase))
			_fx?.SumarPuntos(400, "MOTO APLASTADA CONTRA CASA", new Color(1.0f, 0.84f, 0.20f));
		else if (alertaTexto.Contains("ARROLLADA", StringComparison.OrdinalIgnoreCase))
			_fx?.SumarPuntos(300, "MOTO ARROLLADA", new Color(1.0f, 0.62f, 0.20f));
		else
			_fx?.SumarPuntos(220, "MOTO ESCOLTA ABATIDA", new Color(0.38f, 1.0f, 0.62f));
		if (m.Visual != null && IsInstanceValid(m.Visual))
		{
			m.Visual.Rotation = new Vector3(0.25f, 0.4f, Mathf.Pi * 0.48f * m.LadoLat);
			m.Visual.Scale = new Vector3(1.15f, 0.42f, 1.05f);
		}
	}

	private void ActualizarMotosHostilesPuma(float dt)
	{
		if (_cooldownReboteSfx > 0.0f) _cooldownReboteSfx -= dt;
		if (_puma == null || !IsInstanceValid(_puma) || !_jugador.EnMiniTanque || _pumaVolcadoPorCamioneta)
		{
			if (_alertaAplastarMotoActiva)
			{
				_alertaAplastarMotoActiva = false;
				_fx?.MostrarAlertaPeligro("", false);
			}
			_fx?.ActualizarIndicadorPuma(default);
			return;
		}

		// Spawn espaciado de motos hostiles cuidando FPS (máx 2 en móvil / 3 en PC)
		_timerSpawnMotoHostil -= dt;
		int vivas = 0;
		for (int i = 0; i < _motosHostilesPuma.Count; i++) if (!_motosHostilesPuma[i].Eliminada) vivas++;
		int maxVivas = _esMovil ? 2 : 3;
		if (_timerSpawnMotoHostil <= 0.0f && vivas < maxVivas)
		{
			_timerSpawnMotoHostil = (float)GD.RandRange(5.8, 8.6);
			SpawnearMotoHostilPuma(_proximoEsFlanqueador);
			_proximoEsFlanqueador = !_proximoEsFlanqueador;
		}

		// Spawn de Camionetas Negras embistiendo/atravesándose para intentar volcar el Puma (máx 1 activa a la vez)
		_timerSpawnCamionetaNegra -= dt;
		int camVivas = 0;
		for (int i = 0; i < _camionetasNegrasPuma.Count; i++) if (!_camionetasNegrasPuma[i].Eliminada) camVivas++;
		if (_timerSpawnCamionetaNegra <= 0.0f && camVivas == 0 && _tiempoConduciendoPuma >= 5.2f && !_t72Spawneado)
		{
			_timerSpawnCamionetaNegra = (float)GD.RandRange(9.2, 12.6);
			SpawnearCamionetaNegraPuma(_proximaCamionetaEsCruce);
			_proximaCamionetaEsCruce = !_proximaCamionetaEsCruce;
		}

		Vector3 posPuma = _puma.GlobalPosition;
		Vector3 fwdPuma = -_puma.GlobalTransform.Basis.Z;
		fwdPuma.Y = 0.0f;
		fwdPuma = fwdPuma.LengthSquared() > 0.01f ? fwdPuma.Normalized() : Vector3.Forward;
		Vector3 rightPuma = new Vector3(-fwdPuma.Z, 0.0f, fwdPuma.X);
		float yawPuma = _puma.Rotation.Y;
		var space = GetWorld3D()?.DirectSpaceState;

		// Estado de indicadores brillantes (prioridad: Camioneta Negra peligrosa > Moto lista para aplastar)
		bool hayMotoAplastable = false;
		float ladoMotoInd = 1.0f;
		float urgMotoInd = 0.0f;
		bool motoContraCasaInd = false;
		Vector3 posMotoInd = Vector3.Zero;

		bool hayCamionetaPeligro = false;
		float ladoEscapeCam = 1.0f;
		float urgCam = 0.0f;
		float fracHpCam = 1.0f;
		bool camEsCruceInd = false;
		Vector3 posCamInd = Vector3.Zero;

		// A) Actualizar Camionetas Negras Hostiles
		for (int i = _camionetasNegrasPuma.Count - 1; i >= 0; i--)
		{
			var cam = _camionetasNegrasPuma[i];
			if (cam.Raiz == null || !IsInstanceValid(cam.Raiz))
			{
				_camionetasNegrasPuma.RemoveAt(i);
				continue;
			}
			cam.Edad += dt;
			if (cam.Eliminada)
			{
				cam.TimerMuerte += dt;
				cam.VelMuerte.Y -= 16.0f * dt;
				Vector3 pM = cam.Raiz.GlobalPosition + cam.VelMuerte * dt;
				float yS = _mundo.ObtenerAlturaSuelo(pM.X, pM.Z) + 0.08f;
				if (pM.Y < yS)
				{
					pM.Y = yS;
					cam.VelMuerte.Y = Mathf.Abs(cam.VelMuerte.Y) * 0.25f;
					cam.VelMuerte.X *= 0.72f;
					cam.VelMuerte.Z *= 0.72f;
				}
				cam.Raiz.GlobalPosition = pM;
				if (cam.Visual != null)
				{
					cam.Visual.Rotation += new Vector3(1.8f, 1.4f, 4.6f * cam.LadoOrigen) * dt;
				}
				if (cam.TimerMuerte >= 2.1f)
				{
					cam.Raiz.QueueFree();
					_camionetasNegrasPuma.RemoveAt(i);
				}
				continue;
			}

			if (cam.LuzAlertaTecho != null)
			{
				cam.LuzAlertaTecho.Visible = Mathf.Sin(cam.Edad * 22.0f) > 0.0f;
			}

			Vector3 posCam = cam.Raiz.GlobalPosition;
			Vector3 toPuma = posPuma - posCam;
			toPuma.Y = 0.0f;
			float distCam = toPuma.Length();

			// Dirigirse activamente al Puma hasta los últimos 22m; luego bloquear trayectoria para que el jugador SÍ pueda esquivarla!
			if (!cam.TrayectoriaBloqueada)
			{
				if (distCam <= (cam.EsCruceLateral ? 21.0f : 23.0f))
				{
					cam.TrayectoriaBloqueada = true;
				}
				else if (distCam > 1.0f)
				{
					Vector3 puntoObj = cam.EsCruceLateral
						? posPuma + fwdPuma * Mathf.Clamp(distCam * 0.34f, 4.0f, 14.0f)
						: posPuma + fwdPuma * Mathf.Clamp(distCam * 0.12f, 1.0f, 6.0f);
					Vector3 dirDeseada = puntoObj - posCam;
					dirDeseada.Y = 0.0f;
					if (dirDeseada.LengthSquared() > 0.01f)
					{
						cam.DirAtaque = cam.DirAtaque.Lerp(dirDeseada.Normalized(), Mathf.Clamp(dt * 2.8f, 0.0f, 1.0f)).Normalized();
					}
				}
			}

			Vector3 nuevoPosCam = posCam + cam.DirAtaque * (cam.Velocidad * dt);
			nuevoPosCam.Y = _mundo.ObtenerAlturaSuelo(nuevoPosCam.X, nuevoPosCam.Z) + 0.05f;
			cam.Raiz.GlobalPosition = nuevoPosCam;
			float yawCam = Mathf.Atan2(-cam.DirAtaque.X, -cam.DirAtaque.Z);
			cam.Raiz.Rotation = new Vector3(0.0f, Mathf.LerpAngle(cam.Raiz.Rotation.Y, yawCam, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f)), 0.0f);
			float spinC = (cam.Velocidad / 0.38f) * dt;
			cam.RuedaFL?.RotateX(-spinC);
			cam.RuedaFR?.RotateX(-spinC);
			cam.RuedaRL?.RotateX(-spinC);
			cam.RuedaRR?.RotateX(-spinC);

			Vector3 relCam = nuevoPosCam - posPuma;
			relCam.Y = 0.0f;
			float distAhora = relCam.Length();
			float proyFwdCam = relCam.Dot(fwdPuma);
			float proyLatCam = relCam.Dot(rightPuma);

			if (distAhora <= 16.0f) cam.PasoCerca = true;

			// IMPACTO DIRECTO CONTRA EL MINITANQUE -> ¡VOLCADURA DEL PUMA!
			if (distAhora <= 3.45f)
			{
				_pumaVolcadoPorCamioneta = true;
				_volcaduraCamionetaTimer = 0.0f;
				_fx?.ActualizarIndicadorPuma(default);
				_fx?.ActivarCamaraLenta(0.25f, 1.45f, 0.08f, 0.35f);
				_fx?.ActivarTraumaChoque(3.2f, conDesmayo: false);
				_mundo.Gestor?.Audio?.ReproducirChoqueVehiculo(1.0f, posPuma);
				_mundo.Gestor?.DetonarExplosion(posPuma.Lerp(nuevoPosCam, 0.5f) + Vector3.Up * 1.1f, 4.4f, 0.0f, 0.0f);
				_puma.IniciarVolcaduraPorCamioneta(cam.DirAtaque, null);
				EstablecerObjetivoRuta("¡Una camioneta negra volcó el SPz Puma!");
				TelemetriaLive.Info("MISION", $"PUMA_VOLCADO_CAMIONETA | cruce={cam.EsCruceLateral} pos=({posPuma.X:F1},{posPuma.Z:F1})");
				return;
			}

			// Esquiva exitosa: pasó de largo detrás del Puma sin volcarlo!
			if (!cam.Esquivada && proyFwdCam < -5.5f && (cam.PasoCerca || cam.Edad >= 2.2f))
			{
				cam.Esquivada = true;
				_fx?.SumarPuntos(320, "CAMIONETA NEGRA ESQUIVADA", new Color(0.42f, 0.96f, 1.0f));
				_mundo.Combate?.MostrarAlerta("⚡ ¡CAMIONETA NEGRA ESQUIVADA! (+320 pts)", 2.0f);
				TelemetriaLive.Info("MISION", $"CAMIONETA_ESQUIVADA | cruce={cam.EsCruceLateral}");
			}

			// Indicador brillante mientras la camioneta se acerca/atraviesa por delante
			if (!cam.Esquivada && proyFwdCam > -2.5f && distAhora <= 66.0f)
			{
				// Recomendar el lado opuesto a donde viene la camioneta (verificando que haya calle libre)
				float esc = proyLatCam >= 0.0f ? -1.0f : 1.0f;
				Vector3 pEsc = posPuma + rightPuma * (esc * 4.5f) + fwdPuma * 5.0f;
				if (!_mundo.EstaLibreDeOtrosEdificios(pEsc.X, pEsc.Z, -1, 1.6f)) esc = -esc;
				cam.LadoEscape = esc;

				hayCamionetaPeligro = true;
				ladoEscapeCam = esc;
				urgCam = Mathf.Clamp(1.0f - (distAhora - 5.0f) / 50.0f, 0.25f, 1.0f);
				fracHpCam = cam.SaludMax > 1.0f ? cam.Salud / cam.SaludMax : 1.0f;
				camEsCruceInd = cam.EsCruceLateral;
				posCamInd = nuevoPosCam + Vector3.Up * 2.15f;
			}

			if (cam.Edad >= 8.5f || (cam.Esquivada && distAhora > 42.0f) || distAhora > 110.0f)
			{
				cam.Raiz.QueueFree();
				_camionetasNegrasPuma.RemoveAt(i);
			}
		}

		// B) Actualizar Motos Hostiles (con posición pegada al costado y ventana larga real para aplastarlas!)
		for (int i = _motosHostilesPuma.Count - 1; i >= 0; i--)
		{
			var m = _motosHostilesPuma[i];
			if (m.Raiz == null || !IsInstanceValid(m.Raiz))
			{
				_motosHostilesPuma.RemoveAt(i);
				continue;
			}
			if (m.Eliminada)
			{
				m.TimerMuerte += dt;
				if (m.TimerMuerte >= 1.25f)
				{
					m.Raiz.QueueFree();
					_motosHostilesPuma.RemoveAt(i);
				}
				continue;
			}

			m.Edad += dt;
			m.FaseZigZag += dt * 1.7f;
			Vector3 posActual = m.Raiz.GlobalPosition;
			Vector3 relAct = posActual - posPuma;
			relAct.Y = 0.0f;
			float relFwd = relAct.Dot(fwdPuma);
			float relLat = relAct.Dot(rightPuma);

			Vector3 nuevoPos;
			if (m.EsFlanqueador)
			{
				// Verificar si ya está emparejada al costado del SPz Puma
				float distLatEnSuLado = relLat * m.LadoLat;
				if (relFwd >= -2.4f && relFwd <= 5.2f && distLatEnSuLado >= 1.5f && distLatEnSuLado <= 5.4f)
				{
					m.EnVentanaAplastamiento = true;
					m.TiempoAlCostado += dt;
				}

				// Longitudinal: se clava a la par del frente del casco (+1.95m adelante del centro del Puma) para verse perfecto y poder cerrarle!
				float objFwd = 1.95f + Mathf.Sin(m.FaseZigZag * 0.65f) * 0.40f;
				// Lateral: se pega bien cerca (~2.75m del centro del Puma) y CUANDO el jugador gira hacia ella NO huye hacia afuera!
				float objLatEnSuLado;
				if (m.EnVentanaAplastamiento)
				{
					if (distLatEnSuLado < 2.85f)
					{
						// El jugador está cerrando la brecha para aplastarla: la moto casi no logra apartarse!
						objLatEnSuLado = Mathf.Min(2.85f, distLatEnSuLado + 0.28f * dt);
					}
					else
					{
						// Si el jugador se alejó un poco, la moto vuelve a pegarse bien cerca al costado (2.75m)
						objLatEnSuLado = Mathf.MoveToward(distLatEnSuLado, 2.75f, 4.2f * dt);
					}
				}
				else
				{
					objLatEnSuLado = 2.80f;
				}

				float nextFwd = Mathf.Lerp(relFwd, objFwd, Mathf.Clamp(dt * (m.EnVentanaAplastamiento ? 6.8f : 4.8f), 0.0f, 1.0f));
				float nextLat = m.LadoLat * (m.EnVentanaAplastamiento ? objLatEnSuLado : Mathf.Lerp(Mathf.Abs(relLat), objLatEnSuLado, Mathf.Clamp(dt * 4.5f, 0.0f, 1.0f)));
				nuevoPos = posPuma + fwdPuma * nextFwd + rightPuma * nextLat;

				// Evitar atravesar fachadas: si toca pared, queda arrinconada contra la casa lista para aplastar!
				if (_mundo != null && !_mundo.EstaLibreDeOtrosEdificios(nuevoPos.X, nuevoPos.Z, -1, 0.85f))
				{
					nuevoPos = posPuma + fwdPuma * nextFwd + rightPuma * relLat;
					if (!_mundo.EstaLibreDeOtrosEdificios(nuevoPos.X, nuevoPos.Z, -1, 0.85f)) nuevoPos = posActual;
					m.ContraCasaAhora = true;
				}
			}
			else
			{
				// Moto frontal: zigzaguea delante del Puma disparando hacia atrás (se puede arrollar o destruir con autofire 30mm)
				float zig = Mathf.Sin(m.FaseZigZag * 0.85f) * 2.1f;
				Vector3 objetivo = posPuma + fwdPuma * m.DistAdelante + rightPuma * zig;
				nuevoPos = posActual.Lerp(objetivo, Mathf.Clamp(dt * 2.1f, 0.0f, 1.0f));
				if (_mundo != null && !_mundo.EstaLibreDeOtrosEdificios(nuevoPos.X, nuevoPos.Z, -1, 0.9f))
				{
					nuevoPos = posActual;
				}
			}

			nuevoPos.Y = _mundo.ObtenerAlturaSuelo(nuevoPos.X, nuevoPos.Z);
			m.Raiz.GlobalPosition = nuevoPos;
			m.Raiz.Rotation = new Vector3(0.0f, Mathf.LerpAngle(m.Raiz.Rotation.Y, yawPuma, Mathf.Clamp(dt * 8.5f, 0.0f, 1.0f)), 0.0f);

			// Raycast ligero cada 0.15s para detectar casa/muro al costado exterior del flanqueador
			if (m.EsFlanqueador && space != null)
			{
				m.AcumCheckPared += dt;
				if (m.AcumCheckPared >= 0.15f)
				{
					m.AcumCheckPared = 0.0f;
					Vector3 dirFuera = rightPuma * m.LadoLat;
					Vector3 oriW = nuevoPos + Vector3.Up * 1.1f;
					var qw = PhysicsRayQueryParameters3D.Create(oriW, oriW + dirFuera * 6.5f);
					qw.CollisionMask = 1;
					var hw = space.IntersectRay(qw);
					bool esCasa = false;
					if (hw.Count > 0 && hw["collider"].Obj is Node nCol)
					{
						esCasa = nCol.HasMeta("is_building_chunk") || nCol.HasMeta("interior_building_id") || nCol.HasMeta("destructible_building_id");
					}
					m.ContraCasaAhora = esCasa;
				}
			}

			Vector3 diff = nuevoPos - posPuma;
			diff.Y = 0.0f;
			float distPuma = diff.Length();
			float latFinal = diff.Dot(rightPuma);
			float fwdFinal = diff.Dot(fwdPuma);

			if (m.EsFlanqueador)
			{
				// Mostrar indicador animado brillante durante toda la ventana al costado del Puma (con o sin casa!)
				if (m.EnVentanaAplastamiento && distPuma <= 7.8f && Mathf.Abs(fwdFinal) <= 5.2f)
				{
					hayMotoAplastable = true;
					ladoMotoInd = latFinal < 0.0f ? -1.0f : 1.0f;
					urgMotoInd = Mathf.Clamp(1.0f - (distPuma - 2.6f) / 5.2f, 0.45f, 1.0f);
					motoContraCasaInd = m.ContraCasaAhora;
					posMotoInd = nuevoPos + Vector3.Up * 2.0f;
				}

				// Aplastamiento generoso y satisfactorio (contra casa o embestida lateral directa de las 31 toneladas del Puma!)
				bool aplastoContraCasa = m.ContraCasaAhora && distPuma <= 3.95f;
				bool aplastoLateral = Mathf.Abs(fwdFinal) <= 3.7f && Mathf.Abs(latFinal) <= 3.05f;
				if (aplastoContraCasa || aplastoLateral || distPuma <= 3.10f)
				{
					EliminarMotoHostilPuma(m, m.ContraCasaAhora
						? "💥 ¡MOTO HOSTIL APLASTADA CONTRA LA CASA!"
						: "💥 ¡MOTO HOSTIL APLASTADA POR EL PUMA!", rightPuma * m.LadoLat);
					continue;
				}

				// Si ya pasó toda su larga ventana (~9s+) y el jugador no la aplastó ni disparó, se repliega para dar paso a nuevos eventos
				if (m.TiempoAlCostado >= m.DuracionVentanaCostado + 4.0f)
				{
					m.Raiz.QueueFree();
					_motosHostilesPuma.RemoveAt(i);
					continue;
				}
			}
			else
			{
				if (distPuma <= 3.85f)
				{
					EliminarMotoHostilPuma(m, "🔥 ¡MOTO HOSTIL ARROLLADA POR EL PUMA!", fwdPuma);
					continue;
				}
			}

			// Disparos del artillero de la moto contra el blindaje del SPz Puma (0 daño + sonido metálico de rebote!)
			m.AcumDisparo -= dt;
			if (m.AcumDisparo <= 0.0f && distPuma <= 32.0f)
			{
				m.AcumDisparo = (float)GD.RandRange(0.42, 0.88);
				Vector3 oriB = nuevoPos + Vector3.Up * 1.35f;
				Vector3 hitCasco = posPuma + Vector3.Up * (float)GD.RandRange(0.95, 1.75)
					+ rightPuma * (float)GD.RandRange(-1.1, 1.1) + fwdPuma * (float)GD.RandRange(-1.4, 1.6);
				_mundo.Combate?.CrearTrazadora(oriB, hitCasco, esEnemiga: true);
				ReproducirReboteBlindaje(hitCasco);
			}
		}

		// C) Enviar el indicador animado de colores claros brillantes al HUD del Minitanque Puma
		var estadoInd = new EfectosCinematicosMision.EstadoIndicadorPuma
		{
			EnPuma = true,
			AutoFireActivo = _puma.AutoFireEnganchado,
			BlancoAutoFire = _puma.NombreObjetivoAutoFire,
			Tipo = EfectosCinematicosMision.TipoIndicadorPuma.Ninguno,
		};

		if (hayCamionetaPeligro)
		{
			bool izq = ladoEscapeCam < 0.0f;
			estadoInd.Tipo = EfectosCinematicosMision.TipoIndicadorPuma.EsquivarCamioneta;
			estadoInd.DireccionLateral = ladoEscapeCam;
			estadoInd.Urgencia = urgCam;
			estadoInd.PosObjetivo3D = posCamInd;
			estadoInd.FracHpObjetivo = fracHpCam;
			estadoInd.Titulo = izq
				? (_esMovil ? "⚠ ¡CAMIONETA NEGRA! ¡ESQUIVA A LA IZQUIERDA!" : "⚠ ¡CAMIONETA NEGRA! ¡ESQUIVA A LA IZQUIERDA [A]!")
				: (_esMovil ? "⚠ ¡CAMIONETA NEGRA! ¡ESQUIVA A LA DERECHA!" : "⚠ ¡CAMIONETA NEGRA! ¡ESQUIVA A LA DERECHA [D]!");
			estadoInd.Subtitulo = camEsCruceInd
				? "🎯 AUTOFIRE 30mm DISPARANDO · ¡SE ATRAVIESA PARA VOLCARTE — ESQUIVA O DESTRÚYELA!"
				: "🎯 AUTOFIRE 30mm DISPARANDO · ¡VIENE DE FRENTE A VOLCARTE — ESQUIVA O DESTRÚYELA!";
			if (hayMotoAplastable) estadoInd.PosMotoSecundaria3D = posMotoInd;
		}
		else if (hayMotoAplastable)
		{
			bool izq = ladoMotoInd < 0.0f;
			estadoInd.Tipo = EfectosCinematicosMision.TipoIndicadorPuma.AplastarMoto;
			estadoInd.DireccionLateral = ladoMotoInd;
			estadoInd.Urgencia = urgMotoInd;
			estadoInd.PosObjetivo3D = posMotoInd;
			estadoInd.Titulo = motoContraCasaInd
				? (izq
					? (_esMovil ? "⚡ ¡APLASTA LA MOTO CONTRA LA CASA! ← IZQUIERDA" : "⚡ ¡GIRA A LA IZQUIERDA [A] — APLÁSTALA CONTRA LA CASA!")
					: (_esMovil ? "⚡ ¡APLASTA LA MOTO CONTRA LA CASA! DERECHA →" : "⚡ ¡GIRA A LA DERECHA [D] — APLÁSTALA CONTRA LA CASA!"))
				: (izq
					? (_esMovil ? "⚡ ¡MOTO AL COSTADO! ¡CIÉRRALE A LA IZQUIERDA!" : "⚡ ¡MOTO AL COSTADO! ¡GIRA A LA IZQUIERDA [A] PARA APLASTARLA!")
					: (_esMovil ? "⚡ ¡MOTO AL COSTADO! ¡CIÉRRALE A LA DERECHA!" : "⚡ ¡MOTO AL COSTADO! ¡GIRA A LA DERECHA [D] PARA APLASTARLA!"));
			estadoInd.Subtitulo = "💥 EMBISTE CON TU BLINDAJE DE 31 TONELADAS · +400 PTS";
		}

		_alertaAplastarMotoActiva = estadoInd.Tipo != EfectosCinematicosMision.TipoIndicadorPuma.Ninguno;
		_fx?.ActualizarIndicadorPuma(estadoInd);
	}

	private void LimpiarEntidades()
	{
		_mundo?.Gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		_rutaMision3D?.EstablecerObjetivo(null, true);
		LimpiarCinematicaCaucho();
		LimpiarBriefingYFlechas();
		LimpiarGranadas();
		LimpiarMotosHostilesPuma();
		LimpiarZonaDestruidaYStunt();
		LimpiarEscombrosFinales();
		_fx?.ActualizarHudPickup(default);
		_fx?.ActualizarIndicadorPuma(default);
		_fx?.ActualizarContadorBajasEmboscada(0, 0, false);
		_fx?.EstablecerMarcadoresEnemigos(null);
		if (_alertaDesvioActiva)
		{
			_alertaDesvioActiva = false;
			_fx?.MostrarAlertaPeligro("", false);
		}
		_tiempoDesvioRuta = 0.0f;
		_cooldownRadioDesvio = 0.0f;
		void FreeIf(Node n) { if (n != null && IsInstanceValid(n)) n.QueueFree(); }
		FreeIf(_pickupLibre); _pickupLibre = null;
		FreeIf(_minivan?.Raiz); _minivan = null;
		FreeIf(_suvFugitivo?.Raiz); _suvFugitivo = null;
		if (_puma != null && IsInstanceValid(_puma))
		{
			if (_mundo?.MiniTanqueActivo == _puma) _mundo.MiniTanqueActivo = null;
			_puma.QueueFree();
		}
		_puma = null;
		FreeIf(_t72Emboscada); _t72Emboscada = null;
		if (_motoPersecucion != null && IsInstanceValid(_motoPersecucion))
		{
			_mundo?.EliminarMotoDeMundo(_motoPersecucion);
		}
		_motoPersecucion = null;
		FreeIf(_barreraCallejon); _barreraCallejon = null;
		foreach (var e in _enemigosCallejon) FreeIf(e);
		_enemigosCallejon.Clear();
		foreach (var c in _civilesTorre) FreeIf(c);
		_civilesTorre.Clear();
	}

	private void ConstruirBarreraCallejon()
	{
		if (_barreraCallejon != null && IsInstanceValid(_barreraCallejon)) return;
		Vector2 posBar = _rutaActiva != null ? _rutaActiva.PosBarrera : new Vector2(-203.8f, -206.0f);
		float yawBar = _rutaActiva != null ? _rutaActiva.YawBarrera : 0.0f;
		float y = _mundo.ObtenerAlturaSuelo(posBar.X, posBar.Y);
		_barreraCallejon = new StaticBody3D
		{
			Name = "BarreraCallejonFinal",
			Position = new Vector3(posBar.X, y, posBar.Y),
			Rotation = new Vector3(0.0f, yawBar, 0.0f),
			CollisionLayer = 1,
		};
		var matConcreto = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.54f, 0.50f), Roughness = 0.90f };
		var matFranja = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.62f, 0.12f), Roughness = 0.60f };
		_barreraCallejon.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(11.0f, 1.35f, 1.25f) }, Position = new Vector3(0, 0.68f, 0), MaterialOverride = matConcreto });
		_barreraCallejon.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(11.1f, 0.25f, 1.30f) }, Position = new Vector3(0, 1.10f, 0), MaterialOverride = matFranja });
		_barreraCallejon.AddChild(new CollisionShape3D { Position = new Vector3(0, 1.0f, 0), Shape = new BoxShape3D { Size = new Vector3(11.2f, 2.2f, 1.5f) } });
		AddChild(_barreraCallejon);
	}

	// -------------------------------------------------------------------------
	// FASE 1: INICIO EN EDIFICIO HQ DE LA RUTA ACTIVA (16 RUTAS SIN REPETIR!)
	// -------------------------------------------------------------------------
	private void IniciarFase1_TorreCentral(bool elegirNuevaRuta = true)
	{
		if (elegirNuevaRuta || _rutaActiva == null)
		{
			_rutaActiva = RutasMision1Catalogo.SeleccionarSiguienteRutaSinRepetir();
		}
		var rutaPick = RutaPickupActual;
		int hqId = _rutaActiva.HqEdificioId;

		LimpiarEntidades();
		_fx?.RestaurarTodoInmediato();
		_fx?.ReiniciarPuntaje(mostrar: true);
		_impactosPuntajeMinivan = 0;
		_impactosPuntajeSuv = 0;
		_rutaMision3D?.EstablecerPolilineaGuiaOficial(rutaPick);
		FaseActual = FaseMision.Fase1_InicioTorre;
		_checkpoint = FaseMision.Fase1_InicioTorre;
		_gasolineraDetonada = false;
		_slowMoRejaHecho = false;
		_radarReubicado = false;
		_radioDir1Hecha = false;
		_radioDir2Hecha = false;
		_radioAbordarPumaHecha = false;
		_radioPumaAv107Hecha = false;
		_radioPumaAcercandoHecha = false;
		_radioMotoAv106Hecha = false;
		_radioMotoCercaCallejonHecha = false;
		_radioBajarMotoRpgHecha = false;
		_evtPumaAbordadoLog = false;
		_evtMotoAbordadaLog = false;
		_tiempoConduciendoPuma = 0.0f;
		_acumDisparoSuv = 0.0f;
		_t72Spawneado = false;
		_volcaduraIniciada = false;
		_volcaduraTerminada = false;
		_motoDesplegada = false;
		_rpgEntregado = false;
		_explFinalHecha = false;
		_pickupVolcadaPorGranada = false;
		_volcaduraGranadaTimer = 0.0f;
		_radioGranadaHecha = false;
		_radioParqueProfundoHecha = false;
		_radioDespertarPendiente = false;
		_radioDespertarTimer = -1.0f;
		_tiempoPickupLenta = 0.0f;
		_tiempoPickupLejos = 0.0f;
		_cooldownRadioInteligente = 6.0f;
		_contadorAvisoTrancado = 0;
		_timerDerrumbeAleatorio = (float)GD.RandRange(3.2, 5.8);
		_cooldownRoceBala = 9.0f;
		_cooldownImpactoPickup = 0.0f;
		_motivoVolcaduraPickup = "";
		ActualizarHoraMision(17.30f, 0.0f, 1.0f);

		// Despejar cualquier vehículo estacionado o de tráfico en el corredor inicial de la Pickup
		_mundo.Vehiculos?.ConfigurarCorredorMisionLibre(rutaPick, 16.0f);

		_jugador.RestaurarSaludCompleta();
		_jugador.ArmasBloqueadasPorMision = true;
		_jugador.EstablecerModoCorrerCasualMision();
		_mundo.Interiores?.EstablecerEdificioProtegido(hqId);
		_mundo.Interiores?.HidratarInmediato(hqId);

		var edTorre = _mundo.ObtenerEdificioPorId(hqId);
		Vector2 p0Pick = rutaPick[0];
		Vector2 dir0Pick = (rutaPick[1] - rutaPick[0]).Normalized();
		float yaw0Pick = Mathf.Atan2(-dir0Pick.X, -dir0Pick.Y);
		Vector3 pos0Pick = new Vector3(p0Pick.X, _mundo.ObtenerAlturaSuelo(p0Pick.X, p0Pick.Y) + 0.12f, p0Pick.Y);

		float yLobby = edTorre != null ? edTorre.BaseY + 2.6f : pos0Pick.Y + 0.15f;
		if (edTorre != null)
		{
			EdificioInterior.CalcularCotasPisos(edTorre, out float pbY, out _, out _);
			yLobby = pbY + 0.22f;
		}

		// Pickup aliada física con Torreta Browning M2 .50 Cal + Minivan enemiga 34m adelante
		_pickupLibre = new PickupTorretaM2();
		AddChild(_pickupLibre);
		_pickupLibre.Inicializar(_mundo, _mundo.Gestor, _mundo.Combate, pos0Pick, yaw0Pick);
		_pickupLibre.ConduccionAutomatica = true;
		_pickupLibre.ConfigurarRutaAutopiloto(rutaPick);
		_pickupLibre.EstablecerLucesEncendidas(_horaMisionActual >= 17.55f);
		_pickupLibre.CallbackImpactoBalaMision = OnBalaPickupM2Impacto;

		_minivan = CrearVehiculoRiel("MinivanObjetivo", "res://assets/models/vehicles/car_minivan.glb", ColorMinivanCarmesi, rutaPick, 34.0f, conAnclaTolva: false, conTiradores: true);
		TelemetriaLive.Info("MISION", $"FASE1_RUTA | [{_rutaActiva.Codigo}] {_rutaActiva.Titulo} | HQ={hqId} | F2={LongitudPolilinea(rutaPick):F0}m F4={LongitudPolilinea(RutaSuvActual):F0}m");

		// Anclar spawn, briefing y flechas a la PUERTA EXTERIOR REAL de planta baja más cercana a la Pickup
		Vector2 fallbackAfuera2 = p0Pick - dir0Pick * 9.5f;
		Vector3 posSpawn = new Vector3(fallbackAfuera2.X, _mundo.ObtenerAlturaSuelo(fallbackAfuera2.X, fallbackAfuera2.Y) + 0.02f, fallbackAfuera2.Y);
		float yawSalida = yaw0Pick;
		Vector3 posPuerta = posSpawn;
		Vector3 posSalida = posSpawn;
		_puertaSalidaTorre = null;

		var interiorTorre = _mundo.Interiores?.ObtenerInteriorActivo(hqId);
		if (interiorTorre != null && interiorTorre.Puertas.Count > 0)
		{
			PuertaInteractiva mejorP = null;
			float bestSq = float.MaxValue;
			foreach (var p in interiorTorre.Puertas)
			{
				if (p == null || !GodotObject.IsInstanceValid(p)) continue;
				if (p.Tipo == TipoPuertaInteractiva.PuertaAzoteaMetal || p.Tipo == TipoPuertaInteractiva.PuertaInteriorMadera) continue;
				if (p.GlobalPosition.Y >= yLobby + 2.0f) continue;
				float d2 = p.GlobalPosition.DistanceSquaredTo(_pickupLibre.GlobalPosition);
				if (d2 < bestSq)
				{
					bestSq = d2;
					mejorP = p;
				}
			}
			if (mejorP != null)
			{
				_puertaSalidaTorre = mejorP;
				Vector2 puertaXZ = new Vector2(mejorP.GlobalPosition.X, mejorP.GlobalPosition.Z);
				Vector3 out3 = -mejorP.GlobalTransform.Basis.Z;
				Vector2 nOut = new Vector2(out3.X, out3.Z);
				if (nOut.LengthSquared() < 0.001f) nOut = new Vector2(0.0f, 1.0f);
				nOut = nOut.Normalized();
				if (edTorre?.Footprint != null && EdificioInterior.PuntoEnPoligono(puertaXZ + nOut * 1.2f, edTorre.Footprint))
				{
					nOut = -nOut;
				}

				float[] distsLobby = { 4.0f, 3.4f, 2.8f, 2.2f };
				bool halladoIn = false;
				foreach (float dIn in distsLobby)
				{
					Vector2 candIn = puertaXZ - nOut * dIn;
					if (edTorre?.Footprint == null || EdificioInterior.PuntoEnPoligono(candIn, edTorre.Footprint))
					{
						posSpawn = new Vector3(candIn.X, yLobby, candIn.Y);
						yawSalida = Mathf.Atan2(-nOut.X, -nOut.Y);
						halladoIn = true;
						break;
					}
				}
				posPuerta = new Vector3(puertaXZ.X, yLobby, puertaXZ.Y);
				Vector2 pOut = puertaXZ + nOut * 2.6f;
				posSalida = new Vector3(pOut.X, _mundo.ObtenerAlturaSuelo(pOut.X, pOut.Y), pOut.Y);
				if (!halladoIn)
				{
					posSpawn = posSalida + Vector3.Up * 0.18f;
					Vector3 toPick = _pickupLibre.GlobalPosition - posSpawn;
					toPick.Y = 0.0f;
					yawSalida = toPick.LengthSquared() > 0.01f ? Mathf.Atan2(-toPick.X, -toPick.Z) : yaw0Pick;
				}
			}
		}

		// Fallback por plan si no hubiera PuertaInteractiva instanciada
		if (_puertaSalidaTorre == null)
		{
			var planTorre = _mundo.Interiores?.ObtenerPlanAccesos(hqId);
			if (planTorre != null && planTorre.Accesos.Count > 0)
			{
				Vector2 pickupXZ = new Vector2(_pickupLibre.GlobalPosition.X, _pickupLibre.GlobalPosition.Z);
				InterioresManager.AccesoPlan mejorAcc = null;
				float bestSq = float.MaxValue;
				foreach (var acc in planTorre.Accesos)
				{
					float d2 = acc.PosicionXZ.DistanceSquaredTo(pickupXZ);
					if (d2 < bestSq)
					{
						bestSq = d2;
						mejorAcc = acc;
					}
				}
				if (mejorAcc != null)
				{
					Vector2 nOut = mejorAcc.NormalExterior.LengthSquared() > 0.001f ? mejorAcc.NormalExterior.Normalized() : new Vector2(-1, 0);
					Vector2 pIn = mejorAcc.PosicionXZ - nOut * 3.5f;
					Vector2 pOut = mejorAcc.PosicionXZ + nOut * 2.6f;
					posPuerta = new Vector3(mejorAcc.PosicionXZ.X, yLobby, mejorAcc.PosicionXZ.Y);
					posSalida = new Vector3(pOut.X, _mundo.ObtenerAlturaSuelo(pOut.X, pOut.Y), pOut.Y);
					if (edTorre == null || edTorre.Footprint == null || EdificioInterior.PuntoEnPoligono(pIn, edTorre.Footprint))
					{
						posSpawn = new Vector3(pIn.X, yLobby, pIn.Y);
						yawSalida = Mathf.Atan2(-nOut.X, -nOut.Y);
					}
					else
					{
						posSpawn = posSalida + Vector3.Up * 0.18f;
						yawSalida = Mathf.Atan2(-nOut.X, -nOut.Y);
					}
				}
			}
		}

		_posInicioTorre = posSpawn;
		_posPuertaTorre = posPuerta;
		_posSalidaTorre = posSalida;
		_jugador.PosicionarParaMision(posSpawn, yawSalida);
		_jugador.ArmasBloqueadasPorMision = true;
		_jugador.EstablecerManosDesnudasMision();

		// 3 civiles dentro del lobby para que el edificio se sienta vivo desde el primer segundo
		for (int i = 0; i < 3; i++)
		{
			var cv = new CivilPanico();
			AddChild(cv);
			Vector3 cp = posSpawn + new Vector3(-2.4f + i * 2.4f, 0.0f, -1.8f + (i % 2) * 3.0f);
			cv.Inicializar(cp, cp + new Vector3(0, 0, 5.5f), _mundo, false, CivilPanico.ModoComportamientoCivil.CaminandoCalmado, 90.0f);
			_civilesTorre.Add(cv);
		}

		// Pantalla holográfica 3D con video táctico animado y voz española ElevenLabs; botón START para omitir y salir afuera directo
		ConstruirPantallaBriefing3D(posSpawn, yawSalida);
		_briefingDuracion = (_fx?.ReproducirBriefing(
			"briefing_mision1.wav",
			$"MANDO ALFA ({_rutaActiva.Titulo}): \"Escuadrón hostil huyendo en minivan roja. Sigue las flechas, aborda la pickup y esquiva las granadas.\""
		) ?? 22.8f) + 0.25f;
		_briefingActivo = true;
		_briefingTimer = 0.0f;
		_flechasActivas = false;
		if (_fx != null)
		{
			_fx.AlPulsarStartBriefing = OmitirBriefingYComenzarAfuera;
			_fx.EstablecerBotonStartBriefing(true);
		}

		EstablecerObjetivoRuta("Escucha el informe táctico frente a ti...");
		_fx?.EstablecerMarcador3D(null, "", Colors.White);
		ActualizarRadarMision(perdida: false, _minivan.Raiz.GlobalPosition, "MINIVAN", new Color(1.0f, 0.24f, 0.20f), _pickupLibre.GlobalPosition, "PICKUP M2");
	}

	private void ConstruirPantallaBriefing3D(Vector3 posSpawn, float yawSalida)
	{
		if (_pantallaBriefing3D != null && IsInstanceValid(_pantallaBriefing3D)) _pantallaBriefing3D.QueueFree();

		Vector3 fwd = -Basis.FromEuler(new Vector3(0.0f, yawSalida, 0.0f)).Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
		fwd = fwd.Normalized();

		float distPuerta = _posInicioTorre.DistanceTo(_posPuertaTorre);
		float distPantalla = distPuerta > 1.2f ? Mathf.Min(2.05f, distPuerta * 0.55f) : 2.05f;
		Vector3 posPantalla = posSpawn + fwd * distPantalla + Vector3.Up * 1.48f;
		_pantallaBriefing3D = new Node3D { Name = "PantallaBriefingMision3D" };
		AddChild(_pantallaBriefing3D);
		_pantallaBriefing3D.GlobalPosition = posPantalla;
		// Label3D mira hacia +Z local; orientar +Z directo hacia posSpawn para que el texto se lea perfectamente
		_pantallaBriefing3D.LookAt(posSpawn + Vector3.Up * 1.48f, Vector3.Up);
		_pantallaBriefing3D.RotateObjectLocal(Vector3.Up, Mathf.Pi);
		_pantallaBriefing3D.Scale = new Vector3(1.0f, 0.05f, 1.0f);

		var matMarco = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.18f, 0.94f, 1.0f),
		};

		// Marco luminoso cian (superior, inferior, izquierdo, derecho)
		_pantallaBriefing3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.96f, 0.032f, 0.042f) }, Position = new Vector3(0.0f, 0.54f, 0.0f), MaterialOverride = matMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_pantallaBriefing3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.96f, 0.032f, 0.042f) }, Position = new Vector3(0.0f, -0.54f, 0.0f), MaterialOverride = matMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_pantallaBriefing3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.032f, 1.11f, 0.042f) }, Position = new Vector3(-0.96f, 0.0f, 0.0f), MaterialOverride = matMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_pantallaBriefing3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.032f, 1.11f, 0.042f) }, Position = new Vector3(0.96f, 0.0f, 0.0f), MaterialOverride = matMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Video táctico animado procedural (640x360) dentro de un SubViewport hijo de la pantalla
		var vp = new SubViewport
		{
			Name = "VpVideoBriefing",
			Size = new Vector2I(640, 360),
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
			TransparentBg = false,
		};
		_videoBriefing = new VideoBriefingMision1 { Name = "VideoBriefingMision1" };
		_videoBriefing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		vp.AddChild(_videoBriefing);
		_pantallaBriefing3D.AddChild(vp);

		var matVideo = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = vp.GetTexture(),
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		_pantallaBriefing3D.AddChild(new MeshInstance3D
		{
			Name = "PantallaVideoQuad",
			Mesh = new QuadMesh { Size = new Vector2(1.88f, 1.04f) },
			Position = new Vector3(0.0f, 0.0f, 0.022f),
			MaterialOverride = matVideo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ActivarFlechasGuiaPickup(bool desdeAfuera = false, bool reproducirVozCopiado = true)
	{
		if (_flechasActivas || _pickupLibre == null || !IsInstanceValid(_pickupLibre)) return;
		_briefingActivo = false;
		_flechasActivas = true;

		// Abrir automáticamente la puerta real de salida hacia la Pickup y responder "Copiado." con la voz ÚNICA del avatar
		_puertaSalidaTorre?.AbrirSiCerrada(_jugador.GlobalPosition, _mundo.Gestor?.Audio);
		if (reproducirVozCopiado)
		{
			int idAvCopy = Mathf.Clamp(AvatarCatalog.PerfilActual?.AvatarId ?? 0, 0, 6);
			_fx?.ReproducirVozAvatar($"avatar_{idAvCopy}_copiado.wav", "\"Copiado.\"");
		}

		if (_raizFlechasGuia != null && IsInstanceValid(_raizFlechasGuia)) _raizFlechasGuia.QueueFree();
		_raizFlechasGuia = new Node3D { Name = "FlechasGuiaPickup" };
		AddChild(_raizFlechasGuia);
		_flechasCamino.Clear();

		var matFlecha = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.18f, 1.0f, 0.48f),
		};
		var matBaliza = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.68f, 1.0f, 0.22f),
		};
		var wingMesh = new BoxMesh { Size = new Vector3(0.48f, 0.09f, 0.12f) };

		Vector3 posPickup = _pickupLibre.GlobalPosition;
		Vector3[] waypoints = desdeAfuera
			? new[] { _posSalidaTorre, posPickup }
			: new[] { _posInicioTorre, _posPuertaTorre, _posSalidaTorre, posPickup };
		float paso = 2.0f;
		for (int s = 0; s < waypoints.Length - 1; s++)
		{
			Vector3 a = waypoints[s];
			Vector3 b = waypoints[s + 1];
			Vector3 diff = b - a;
			diff.Y = 0.0f;
			float len = diff.Length();
			if (len < 0.8f) continue;
			Vector3 dir = diff / len;
			float startDist = (s == 0) ? 1.2f : 0.4f;
			float maxDist = (s == waypoints.Length - 2) ? Mathf.Max(startDist, len - 3.0f) : len;
			float yaw = Mathf.Atan2(-dir.X, -dir.Z);

			for (float d = startDist; d <= maxDist; d += paso)
			{
				Vector3 p = a + dir * d;
				float yBase = (s == 0)
					? _posInicioTorre.Y
					: _mundo.ObtenerAlturaSuelo(p.X, p.Z);

				var chevron = new Node3D
				{
					Position = new Vector3(p.X, yBase + 0.35f, p.Z),
					Rotation = new Vector3(0.0f, yaw, 0.0f),
				};
				chevron.AddChild(new MeshInstance3D
				{
					Mesh = wingMesh,
					Position = new Vector3(-0.17f, 0.0f, 0.12f),
					Rotation = new Vector3(0.0f, Mathf.DegToRad(38.0f), 0.0f),
					MaterialOverride = matFlecha,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				chevron.AddChild(new MeshInstance3D
				{
					Mesh = wingMesh,
					Position = new Vector3(0.17f, 0.0f, 0.12f),
					Rotation = new Vector3(0.0f, Mathf.DegToRad(-38.0f), 0.0f),
					MaterialOverride = matFlecha,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				_raizFlechasGuia.AddChild(chevron);
				_flechasCamino.Add(chevron);
			}
		}

		// Flecha 3D gigante flotando sobre la Pickup
		_flechaVehiculoFlotante = new Node3D
		{
			Name = "FlechaFlotantePickup",
			Position = new Vector3(posPickup.X, posPickup.Y + 3.45f, posPickup.Z),
		};
		_flechaVehiculoFlotante.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.85f, 0.24f) },
			Position = new Vector3(0.0f, 0.65f, 0.0f),
			MaterialOverride = matBaliza,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_flechaVehiculoFlotante.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.58f, BottomRadius = 0.02f, Height = 0.68f, RadialSegments = 4 },
			Position = new Vector3(0.0f, 0.0f, 0.0f),
			MaterialOverride = matBaliza,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_raizFlechasGuia.AddChild(_flechaVehiculoFlotante);

		_fx?.EstablecerMarcador3D(posPickup + Vector3.Up * 2.5f, "ABORDAR PICKUP", new Color(0.24f, 0.96f, 0.54f));
		EstablecerObjetivoRuta(_esMovil
			? "Sigue las flechas verdes hasta la Pickup"
			: "Sigue las flechas verdes y aborda la Pickup");
	}

	private static float ElegirCarrilAleatorioGranada()
	{
		var rng = System.Random.Shared;
		float[] carriles = { -2.0f, 0.0f, 2.0f };
		float baseLat = carriles[rng.Next(carriles.Length)];
		float jitter = (float)(rng.NextDouble() * 0.70 - 0.35);
		return Mathf.Clamp(baseLat + jitter, -2.25f, 2.25f);
	}

	private string GenerarPlanGranadasAleatorio()
	{
		_planGranadas.Clear();
		_idxPlanGranada = 0;
		var rng = System.Random.Shared;
		float longTotal = Mathf.Max(900.0f, LongitudPolilinea(RutaPickupActual));
		int totalGranadas = longTotal >= 1800.0f ? 5 : 4;
		float dMin = Mathf.Max(130.0f, longTotal * 0.10f);
		float dMax = Mathf.Max(dMin + 240.0f, longTotal * 0.84f);
		float paso = (dMax - dMin) / totalGranadas;

		for (int i = 0; i < totalGranadas; i++)
		{
			float a = dMin + i * paso;
			float b = Mathf.Min(dMax, a + paso * 0.72f);
			float d = a + (float)rng.NextDouble() * Mathf.Max(15.0f, b - a);
			_planGranadas.Add((d, ElegirCarrilAleatorioGranada()));
		}

		var sb = new System.Text.StringBuilder("[");
		for (int i = 0; i < _planGranadas.Count; i++)
		{
			if (i > 0) sb.Append(", ");
			sb.Append($"{_planGranadas[i].DistRuta:F0}m@{_planGranadas[i].CarrilLat:+0.0;-0.0}");
		}
		sb.Append(']');
		return sb.ToString();
	}

	private void IniciarFase2_Persecucion()
	{
		LimpiarBriefingYFlechas();
		LimpiarGranadas();
		FaseActual = FaseMision.Fase2_PersecucionAvenidaYParque;
		_checkpoint = FaseMision.Fase2_PersecucionAvenidaYParque;
		_faseTimer = 0.0f;
		_pickupVolcadaPorGranada = false;
		_volcaduraGranadaTimer = 0.0f;
		_pickupImpactosM2 = 0;
		_pickupRachaImpactos = 0;
		_pickupTimerRacha = 0.0f;
		_pickupGranadasEsquivadas = 0;
		_pickupGranadasDestruidas = 0;
		_pickupRocesSobrevividos = 0;
		string resumenPlan = GenerarPlanGranadasAleatorio();
		_cooldownRoceBala = 5.5f;
		_cooldownImpactoPickup = 0.0f;
		_cooldownChirrido = 0.0f;
		_motivoVolcaduraPickup = "";
		_radioGranadaHecha = false;
		_radioParqueProfundoHecha = false;
		_tiempoPickupLenta = 0.0f;
		_tiempoPickupLejos = 0.0f;
		_tiempoMinivanEnMeta = 0.0f;
		_cooldownRadioInteligente = 5.0f;
		_timerDerrumbeAleatorio = (float)GD.RandRange(2.8, 5.2);
		var rutaPick = RutaPickupActual;
		_mundo.Vehiculos?.ConfigurarCorredorMisionLibre(rutaPick, 16.0f);

		if (_pickupLibre != null && IsInstanceValid(_pickupLibre))
		{
			Vector2 p0 = rutaPick[0];
			Vector2 d0 = (rutaPick[1] - rutaPick[0]).Normalized();
			float y0 = _mundo.ObtenerAlturaSuelo(p0.X, p0.Y) + 0.12f;
			_pickupLibre.ConduccionAutomatica = true;
			_pickupLibre.ConfigurarRutaAutopiloto(rutaPick);
			_pickupLibre.RestaurarParaReintento(new Vector3(p0.X, y0, p0.Y), Mathf.Atan2(-d0.X, -d0.Y));
		}
		if (_minivan != null)
		{
			_minivan.Detenido = false;
			_minivan.Velocidad = 24.5f;
			_minivan.DesplazamientoLateral = 0.0f;
			_minivan.DesplazamientoLateralObj = 0.0f;
		}
		_rutaMision3D?.EstablecerObjetivo(null, true);
		_jugador.ArmasBloqueadasPorMision = true;
		_jugador.EntrarEnPickupTorreta(_pickupLibre);
		TelemetriaLive.Info("MISION", $"FASE2_PICKUP_M2_AUTO | ruta={_rutaActiva?.Codigo} | planGranadas={resumenPlan}");
		EstablecerObjetivoRuta(_esMovil
			? "Tu piloto conduce · Apunta, haz ZOOM y dispara con la M2 .50 a la Minivan y granadas"
			: "Piloto automático en ruta · [Ratón/Clic Izq] M2 .50 · [Rueda] Zoom — ¡Dispara a la Minivan y granadas!");
		_fx?.ReproducirRadio("radio_02_persecucion_avenida.wav", "PILOTO PICKUP", "¡Ahí va la minivan! ¡Yo conduzco, encárgate de abrir fuego con la punto cincuenta!");
	}

	private void IniciarFase2B_CinematicaCauchoYVolcadura()
	{
		if (_minivan == null || _pickupLibre == null)
		{
			IniciarFase3_ChoqueYDesmayo();
			return;
		}
		LimpiarGranadas();
		LimpiarCinematicaCaucho();
		FaseActual = FaseMision.Fase2B_CinematicaCauchoYVolcadura;
		_faseTimer = 0.0f;
		_cineRealTimer = 0.0f;
		_cineUltUsec = Time.GetTicksUsec();
		_cineCauchoReventado = false;
		_cineChoqueEjecutado = false;

		_pickupLibre.PausaCinematica = true;
		_minivan.Detenido = true;
		_fx?.ActualizarHudPickup(default);
		if (_minivan.ColliderHit != null && IsInstanceValid(_minivan.ColliderHit)) _minivan.ColliderHit.CollisionLayer = 4;
		_rutaMision3D?.EstablecerObjetivo(null, true);
		_fx?.EstablecerMarcador3D(null, "", Colors.White);
		_fx?.MostrarAlertaPeligro("", false);

		// Alinear la Pickup a distancia óptima (~14.5m detrás de la Minivan) para un choque y vuelco espectacular
		Vector3 posMini = _minivan.Raiz.GlobalPosition;
		Vector3 fwdMini = -_minivan.Raiz.GlobalTransform.Basis.Z;
		fwdMini.Y = 0.0f;
		if (fwdMini.LengthSquared() < 0.01f) fwdMini = Vector3.Forward;
		fwdMini = fwdMini.Normalized();
		Vector3 rightMini = new Vector3(-fwdMini.Z, 0.0f, fwdMini.X);

		_cineFwdBase = fwdMini;
		_cineRightBase = rightMini;
		_cineYawMinivanBase = _minivan.Raiz.Rotation.Y;
		_cinePosMinivanBase = posMini;

		Vector3 posPickCine = posMini - fwdMini * 14.5f - rightMini * 1.4f;
		posPickCine.Y = _mundo.ObtenerAlturaSuelo(posPickCine.X, posPickCine.Z) + 0.05f;
		_pickupLibre.GlobalPosition = posPickCine;
		_pickupLibre.Rotation = new Vector3(0.0f, _cineYawMinivanBase, 0.0f);
		_cinePosPickupBase = posPickCine;

		// Punto exacto del caucho trasero izquierdo de la Minivan
		Vector3 posCaucho = _minivan.RuedaRL != null && IsInstanceValid(_minivan.RuedaRL)
			? _minivan.RuedaRL.GlobalPosition
			: _minivan.Raiz.ToGlobal(new Vector3(-0.92f, 0.36f, 1.52f));
		Vector3 bocaM2 = _pickupLibre.ObtenerPosicionBocaM2();
		Vector3 dirBala = (posCaucho - bocaM2).Normalized();
		// Arrancar el primer plano con la bala ya saliendo de la M2 a ~9.5m del caucho para apreciarla girando en detalle!
		_cineBalaDestino = posCaucho;
		_cineBalaInicio = posCaucho - dirBala * 9.5f;

		_raizCinematicaCaucho = new Node3D { Name = "CinematicaCauchoSlowMo" };
		AddChild(_raizCinematicaCaucho);

		// Proyectil .50 BMG 3D detallado en primer plano (ojiva de cobre + estrías espirales visibles al girar + estela trazadora)
		_balaCinematica = new Node3D { Name = "Bala50CalGirando" };
		var matCobre = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.56f, 0.22f), Metallic = 0.88f, Roughness = 0.22f };
		var matEstría = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.16f, 0.06f), Metallic = 0.70f, Roughness = 0.35f };
		var matBaseCaliente = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.84f, 0.34f),
		};
		var matVortice = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.94f, 0.80f, 0.34f),
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		// Cuerpo cilíndrico de la bala (eje -Z apunta hacia el objetivo)
		_balaCinematica.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.036f, BottomRadius = 0.042f, Height = 0.24f, RadialSegments = 12 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matCobre,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		// Ojiva puntiaguda al frente (-Z)
		_balaCinematica.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.002f, BottomRadius = 0.036f, Height = 0.14f, RadialSegments = 12 },
			Position = new Vector3(0.0f, 0.0f, -0.19f),
			Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matCobre,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		// 4 estrías/bandas de rayado helicoidal para que el giro axial se perciba con absoluta claridad en cámara lenta!
		for (int k = 0; k < 4; k++)
		{
			float ang = k * Mathf.Pi * 0.5f;
			_balaCinematica.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.014f, 0.22f) },
				Position = new Vector3(Mathf.Cos(ang) * 0.039f, Mathf.Sin(ang) * 0.039f, 0.0f),
				Rotation = new Vector3(0.0f, 0.0f, ang),
				MaterialOverride = matEstría,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
		// Base incandescente trazadora + estela de aire supersónico
		_balaCinematica.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 8, Rings = 5 },
			Position = new Vector3(0.0f, 0.0f, 0.14f),
			MaterialOverride = matBaseCaliente,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		for (int r = 0; r < 3; r++)
		{
			_balaCinematica.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.055f + r * 0.035f, OuterRadius = 0.072f + r * 0.040f, Rings = 12, RingSegments = 6 },
				Position = new Vector3(0.0f, 0.0f, 0.30f + r * 0.34f),
				Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
				MaterialOverride = matVortice,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
		_raizCinematicaCaucho.AddChild(_balaCinematica);
		_balaCinematica.GlobalPosition = _cineBalaInicio;
		_balaCinematica.LookAt(_cineBalaDestino, Vector3.Up);

		// Cámara cinematográfica dedicada en primer plano
		_camCinematica = new Camera3D
		{
			Name = "CamaraCinematicaCaucho",
			Fov = 42.0f,
			Near = 0.04f,
			Far = _esMovil ? 220.0f : 900.0f,
		};
		_raizCinematicaCaucho.AddChild(_camCinematica);
		_pickupLibre.EstablecerCamaraActiva(false);
		_camCinematica.Current = true;

		if (_audioCauchoSfx == null || !IsInstanceValid(_audioCauchoSfx))
		{
			_audioCauchoSfx = new AudioStreamPlayer { Name = "AudioCauchoExplosion", VolumeDb = 3.0f };
			AddChild(_audioCauchoSfx);
		}

		// Cámara lenta cinematográfica intensa durante el vuelo de la bala y la explosión del caucho
		_fx?.ActivarCamaraLenta(0.14f, 2.75f, fadeIn: 0.08f, fadeOut: 0.65f, usarSfxSlowMo: true, slowMoVolDb: -1.5f);
		_fx?.EstablecerObjetivo("¡IMPACTO DIRECTO AL CAUCHO TRASERO!");
		TelemetriaLive.Info("MISION", "FASE2B_CINEMATICA_CAUCHO | Close-up slow-mo bala girando -> explosion caucho -> vuelco");
	}

	private void ExplotarCauchoTraseroMinivan(Vector3 posCaucho)
	{
		if (_cineCauchoReventado) return;
		_cineCauchoReventado = true;
		if (_balaCinematica != null && IsInstanceValid(_balaCinematica)) _balaCinematica.Visible = false;
		if (_minivan != null) _minivan.CauchoTraseroExplotado = true;

		// Reventar visualmente el caucho trasero izquierdo (encoge goma dejando el rin metálico chispeando!)
		if (_minivan?.RuedaRL != null && IsInstanceValid(_minivan.RuedaRL))
		{
			_minivan.RuedaRL.Scale = new Vector3(0.55f, 0.48f, 0.48f);
		}

		// Reproducir explosión de caucho + radio en vivo
		const string rutaSfx = "res://assets/audio/mision1/mision_caucho_explosion.wav";
		if (_audioCauchoSfx != null && ResourceLoader.Exists(rutaSfx))
		{
			_audioCauchoSfx.Stream = ResourceLoader.Load<AudioStream>(rutaSfx);
			_audioCauchoSfx.Play();
		}
		_fx?.ReproducirRadio("radio_24_caucho_impacto.wav", "PILOTO PICKUP", "¡Le diste al caucho trasero! ¡Pierden el control, agárrate fuerte!", prioritario: true);

		// Explosión de humo, chispas de rin y 18 pedazos de caucho negro volando en cámara lenta
		_mundo.Gestor?.CrearPuffVfx(posCaucho, Vector3.Up * 2.2f, 0.45f, 2.4f, 0.55f, new Color(1.0f, 0.72f, 0.24f, 0.96f), true);
		_mundo.Gestor?.CrearPuffVfx(posCaucho, Vector3.Up * 1.6f, 0.70f, 3.4f, 1.35f, new Color(0.14f, 0.14f, 0.16f, 0.90f), false);

		var matGoma = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.92f };
		var matChispa = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.76f, 0.22f) };
		var meshGoma = new BoxMesh { Size = new Vector3(0.14f, 0.06f, 0.20f) };
		var meshChispa = new BoxMesh { Size = new Vector3(0.04f, 0.04f, 0.18f) };

		int nTrozos = _esMovil ? 14 : 22;
		for (int i = 0; i < nTrozos; i++)
		{
			bool esChispa = i < 6;
			var mi = new MeshInstance3D
			{
				Mesh = esChispa ? meshChispa : meshGoma,
				MaterialOverride = esChispa ? matChispa : matGoma,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Scale = Vector3.One * (float)GD.RandRange(0.7, 1.4),
			};
			_raizCinematicaCaucho.AddChild(mi);
			mi.GlobalPosition = posCaucho + new Vector3((float)GD.RandRange(-0.18, 0.18), (float)GD.RandRange(0.0, 0.25), (float)GD.RandRange(-0.18, 0.18));
			Vector3 vel =
				-_cineRightBase * (float)GD.RandRange(1.8, 5.8) +
				-_cineFwdBase * (float)GD.RandRange(0.5, 4.5) +
				Vector3.Up * (float)GD.RandRange(1.8, 5.4) +
				new Vector3((float)GD.RandRange(-1.2, 1.2), 0.0f, (float)GD.RandRange(-1.2, 1.2));
			_trozosCaucho.Add(new TrozoCauchoVfx
			{
				Mesh = mi,
				Vel = vel,
				RotVel = new Vector3((float)GD.RandRange(-12, 12), (float)GD.RandRange(-12, 12), (float)GD.RandRange(-12, 12)),
				Edad = 0.0f,
				VidaMax = (float)GD.RandRange(1.4, 2.2),
			});
		}
	}

	private void UpdateFase2B_CinematicaCaucho(float dt)
	{
		if (_minivan == null || _pickupLibre == null || _camCinematica == null || !IsInstanceValid(_camCinematica))
		{
			LimpiarCinematicaCaucho();
			IniciarFase3_ChoqueYDesmayo();
			return;
		}

		// Tiempo REAL (independiente de Engine.TimeScale para coreografía fluida a 60 FPS!)
		ulong ahora = Time.GetTicksUsec();
		float dtReal = _cineUltUsec == 0 ? 0.016f : Mathf.Clamp((ahora - _cineUltUsec) / 1_000_000.0f, 0.001f, 0.06f);
		_cineUltUsec = ahora;
		_cineRealTimer += dtReal;

		// Actualizar trozos de caucho volando en slow-mo
		float dtSim = dtReal * Mathf.Max(0.18f, (float)Engine.TimeScale);
		for (int i = _trozosCaucho.Count - 1; i >= 0; i--)
		{
			var tr = _trozosCaucho[i];
			if (tr.Mesh == null || !IsInstanceValid(tr.Mesh)) { _trozosCaucho.RemoveAt(i); continue; }
			tr.Edad += dtSim;
			tr.Vel.Y -= 9.8f * dtSim;
			tr.Mesh.GlobalPosition += tr.Vel * dtSim;
			tr.Mesh.Rotation += tr.RotVel * dtSim;
			if (tr.Edad >= tr.VidaMax) tr.Mesh.Visible = false;
		}

		// BEAT 1 (0.00s -> 1.85s): Primer plano en cámara lenta siguiendo la bala .50 girando directo hacia el caucho trasero!
		if (_cineRealTimer < 1.85f)
		{
			// La minivan avanza suavemente en slow-mo mientras la bala se acerca al caucho trasero
			float avMini = _cineRealTimer * 2.2f;
			Vector3 pMini = _cinePosMinivanBase + _cineFwdBase * avMini;
			pMini.Y = _mundo.ObtenerAlturaSuelo(pMini.X, pMini.Z);
			_minivan.Raiz.GlobalPosition = pMini;
			_minivan.RuedaRL?.RotateX(-dtReal * 5.5f);
			_minivan.RuedaRR?.RotateX(-dtReal * 5.5f);

			Vector3 posCauchoVivo = _minivan.RuedaRL != null && IsInstanceValid(_minivan.RuedaRL)
				? _minivan.RuedaRL.GlobalPosition
				: _minivan.Raiz.ToGlobal(new Vector3(-0.92f, 0.36f, 1.52f));

			float u = Mathf.Clamp(_cineRealTimer / 1.85f, 0.0f, 1.0f);
			float easeU = u * u * (2.0f - u);
			Vector3 posBala = _cineBalaInicio.Lerp(posCauchoVivo, easeU);
			if (_balaCinematica != null && IsInstanceValid(_balaCinematica))
			{
				_balaCinematica.GlobalPosition = posBala;
				_balaCinematica.LookAt(posCauchoVivo + _cineFwdBase * 0.1f, Vector3.Up);
				// Giro axial rápido muy visible en las estrías de cobre de la bala!
				_balaCinematica.RotateObjectLocal(Vector3.Forward, _cineRealTimer * 36.0f);
			}

			// Cámara pegada al costado izquierdo de la bala, encuadrando la bala girando en primer plano y el caucho al fondo
			Vector3 dirB = (posCauchoVivo - _cineBalaInicio).Normalized();
			Vector3 sideCam = dirB.Cross(Vector3.Up).Normalized();
			Vector3 camPos = posBala - dirB * Mathf.Lerp(0.85f, 1.35f, u) - sideCam * Mathf.Lerp(0.42f, 0.95f, u) + Vector3.Up * Mathf.Lerp(0.14f, 0.26f, u);
			_camCinematica.Fov = Mathf.Lerp(38.0f, 44.0f, u);
			_camCinematica.GlobalPosition = camPos;
			_camCinematica.LookAt(posBala.Lerp(posCauchoVivo, 0.55f), Vector3.Up);
			return;
		}

		// BEAT 2 (1.85s -> 2.75s): ¡IMPACTO Y EXPLOSIÓN DEL CAUCHO TRASERO EN PRIMER PLANO!
		if (!_cineCauchoReventado)
		{
			Vector3 posCauchoImp = _minivan.RuedaRL != null && IsInstanceValid(_minivan.RuedaRL)
				? _minivan.RuedaRL.GlobalPosition
				: _minivan.Raiz.ToGlobal(new Vector3(-0.92f, 0.36f, 1.52f));
			ExplotarCauchoTraseroMinivan(posCauchoImp);
		}

		if (_cineRealTimer < 2.75f)
		{
			float u2 = (_cineRealTimer - 1.85f) / 0.90f;
			Vector3 pMini = _cinePosMinivanBase + _cineFwdBase * (4.07f + u2 * 5.2f) - _cineRightBase * (u2 * u2 * 1.4f);
			pMini.Y = _mundo.ObtenerAlturaSuelo(pMini.X, pMini.Z);
			_minivan.Raiz.GlobalPosition = pMini;
			// La parte trasera izquierda se hunde y la minivan empieza a colear violentamente
			_minivan.Raiz.Rotation = new Vector3(0.0f, _cineYawMinivanBase + Mathf.DegToRad(u2 * 24.0f), 0.0f);
			if (_minivan.Visual != null)
			{
				_minivan.Visual.Rotation = new Vector3(Mathf.DegToRad(5.0f * u2), 0.0f, Mathf.DegToRad(-12.0f * u2));
				_minivan.Visual.Position = new Vector3(0.0f, -0.14f * u2, 0.0f);
			}
			// Chispas constantes del rin raspando el asfalto
			_minivan.AcumChispasRin += dtReal;
			Vector3 posRin = _minivan.Raiz.ToGlobal(new Vector3(-0.92f, 0.22f, 1.52f));
			if (_minivan.AcumChispasRin >= 0.06f)
			{
				_minivan.AcumChispasRin = 0.0f;
				_mundo.Gestor?.CrearPuffVfx(posRin, Vector3.Up * 1.6f - _cineFwdBase * 3.0f, 0.20f, 0.95f, 0.26f, new Color(1.0f, 0.78f, 0.26f, 0.95f), true);
			}

			// La Pickup sigue acercándose rápido detrás
			Vector3 pPick = _cinePosPickupBase + _cineFwdBase * (u2 * 7.5f);
			pPick.Y = _mundo.ObtenerAlturaSuelo(pPick.X, pPick.Z) + 0.05f;
			_pickupLibre.GlobalPosition = pPick;

			// Primer plano bajo del rin chispeando y la minivan perdiendo control
			Vector3 shake = new Vector3((float)GD.RandRange(-0.04, 0.04), (float)GD.RandRange(-0.04, 0.04), 0.0f) * (1.0f - u2);
			_camCinematica.Fov = Mathf.Lerp(44.0f, 56.0f, u2);
			_camCinematica.GlobalPosition = posRin - _cineRightBase * 2.8f - _cineFwdBase * 1.9f + Vector3.Up * 0.62f + shake;
			_camCinematica.LookAt(posRin + Vector3.Up * 0.35f, Vector3.Up);
			return;
		}

		// BEAT 3 (2.75s -> 4.65s): ¡DESCONTROL TOTAL -> LA MINIVAN SE CRUZA, CHOCA CON LA PICKUP Y SE VOLTEAN!
		float u3 = Mathf.Clamp((_cineRealTimer - 2.75f) / 1.90f, 0.0f, 1.0f);
		float tImpacto = 0.44f; // impacto violento en u3 == 0.44 (~3.58s)

		if (u3 < tImpacto)
		{
			float k = u3 / tImpacto;
			// La minivan colea bruscamente cruzándose delante de la pickup mientras esta llega a toda velocidad
			Vector3 pMini = _cinePosMinivanBase + _cineFwdBase * (9.27f + k * 4.8f) - _cineRightBase * (1.4f + k * 0.9f);
			pMini.Y = _mundo.ObtenerAlturaSuelo(pMini.X, pMini.Z);
			_minivan.Raiz.GlobalPosition = pMini;
			_minivan.Raiz.Rotation = new Vector3(0.0f, _cineYawMinivanBase + Mathf.DegToRad(Mathf.Lerp(24.0f, 84.0f, k)), 0.0f);
			if (_minivan.Visual != null)
			{
				_minivan.Visual.Rotation = new Vector3(Mathf.DegToRad(6.0f), 0.0f, Mathf.DegToRad(Mathf.Lerp(-12.0f, -26.0f, k)));
			}

			Vector3 pPick = _cinePosPickupBase + _cineFwdBase * Mathf.Lerp(7.5f, 24.5f, k);
			pPick.Y = _mundo.ObtenerAlturaSuelo(pPick.X, pPick.Z) + 0.05f;
			_pickupLibre.GlobalPosition = pPick;

			_minivan.AcumChispasRin += dtReal;
			if (_minivan.AcumChispasRin >= 0.07f)
			{
				_minivan.AcumChispasRin = 0.0f;
				_mundo.Gestor?.CrearPuffVfx(pMini + Vector3.Up * 0.3f, Vector3.Up * 1.4f, 0.55f, 2.2f, 0.65f, new Color(0.70f, 0.70f, 0.72f, 0.75f), false);
			}

			// Plano lateral cinematográfico encuadrando la Minivan cruzada y la Pickup impactándola!
			Vector3 centroAccion = pMini.Lerp(pPick, 0.42f);
			_camCinematica.Fov = 58.0f;
			_camCinematica.GlobalPosition = centroAccion - _cineRightBase * 8.2f - _cineFwdBase * 3.8f + Vector3.Up * 2.4f;
			_camCinematica.LookAt(centroAccion + Vector3.Up * 0.95f, Vector3.Up);
		}
		else
		{
			if (!_cineChoqueEjecutado)
			{
				_cineChoqueEjecutado = true;
				Vector3 puntoChoque = _minivan.Raiz.GlobalPosition.Lerp(_pickupLibre.GlobalPosition, 0.5f);
				_mundo.Gestor?.Audio?.ReproducirChoqueVehiculo(1.0f, puntoChoque);
				_mundo.Gestor?.DetonarExplosion(puntoChoque + Vector3.Up * 1.0f, 3.6f, 0.0f, 0.0f);
				_mundo.Gestor?.CrearPuffVfx(puntoChoque + Vector3.Up * 1.1f, Vector3.Up * 3.2f, 0.85f, 3.6f, 1.4f, new Color(1.0f, 0.66f, 0.18f, 0.96f), true);
				_pickupLibre.IniciarVolcaduraPorChoqueMinivan(_cineRightBase + _cineFwdBase * 0.4f, null);
			}

			float kRoll = (u3 - tImpacto) / (1.0f - tImpacto);
			float easeRoll = 1.0f - Mathf.Pow(1.0f - kRoll, 2.0f);
			// Minivan sale volando y da vuelta completa sobre su costado al chocar con la Pickup!
			Vector3 pMiniRoll = _cinePosMinivanBase + _cineFwdBase * (14.1f + easeRoll * 9.5f) + _cineRightBase * (-2.3f + easeRoll * 5.2f);
			pMiniRoll.Y = _mundo.ObtenerAlturaSuelo(pMiniRoll.X, pMiniRoll.Z) + Mathf.Sin(kRoll * Mathf.Pi) * 1.95f;
			_minivan.Raiz.GlobalPosition = pMiniRoll;
			_minivan.Raiz.Rotation = new Vector3(0.0f, _cineYawMinivanBase + Mathf.DegToRad(84.0f + easeRoll * 55.0f), 0.0f);
			if (_minivan.Visual != null)
			{
				_minivan.Visual.Position = new Vector3(0.0f, 1.05f * easeRoll, 0.0f);
				_minivan.Visual.Rotation = new Vector3(Mathf.DegToRad(14.0f * Mathf.Sin(kRoll * Mathf.Pi)), 0.0f, Mathf.DegToRad(Mathf.Lerp(-26.0f, -195.0f, easeRoll)));
			}

			Vector3 centroVuelco = pMiniRoll.Lerp(_pickupLibre.GlobalPosition, 0.5f);
			Vector3 sac = new Vector3((float)GD.RandRange(-0.18, 0.18), (float)GD.RandRange(-0.18, 0.18), 0.0f) * (1.0f - kRoll);
			_camCinematica.Fov = 60.0f;
			_camCinematica.GlobalPosition = centroVuelco - _cineRightBase * 9.5f - _cineFwdBase * 4.5f + Vector3.Up * 3.1f + sac;
			_camCinematica.LookAt(centroVuelco + Vector3.Up * 1.0f, Vector3.Up);
		}

		if (_cineRealTimer >= 4.65f)
		{
			LimpiarCinematicaCaucho();
			_pickupLibre?.EstablecerCamaraActiva(true);
			IniciarFase3_ChoqueYDesmayo();
		}
	}

	private void ActualizarDerrumbesAleatorios(Vector3 centro, float dt)
	{
		_timerDerrumbeAleatorio -= dt;
		if (_timerDerrumbeAleatorio > 0.0f) return;
		_timerDerrumbeAleatorio = (float)GD.RandRange(3.4, 7.2);
		_mundo?.Ambientacion?.DerribarPropsAleatoriosEnArea(centro, 10.0f, 44.0f, GD.RandRange(1, 2), _mundo.Gestor);
	}

	private void IniciarFase3_ChoqueYDesmayo()
	{
		LimpiarGranadas();
		_fx?.ActualizarHudPickup(default);
		_mundo?.Gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		FaseActual = FaseMision.Fase3_ChoqueYDesmayo;
		_faseTimer = 0.0f;
		if (_minivan != null) _minivan.Detenido = true;
		_rutaMision3D?.EstablecerObjetivo(null, true);
		Vector3 posImp = _pickupLibre != null && IsInstanceValid(_pickupLibre) ? _pickupLibre.GlobalPosition : _minivan.Raiz.GlobalPosition;
		TelemetriaLive.Info("MISION", $"FASE3_CHOQUE | pos=({posImp.X:F1},{posImp.Z:F1})");

		_mundo.Gestor?.Audio?.ReproducirChoqueVehiculo(1.0f, posImp);
		_mundo.Gestor?.DetonarExplosion(_minivan.Raiz.GlobalPosition + Vector3.Up * 1.1f, 3.2f, 0.0f, 0.0f);
		_mundo.Gestor?.CrearPuffVfx(posImp + Vector3.Up * 1.2f, Vector3.Up * 2.5f, 0.9f, 3.2f, 2.0f, new Color(0.22f, 0.22f, 0.24f, 0.85f), false);

		_fx?.ReproducirRadio("radio_05_choque_desmayo.wav", "PILOTO PICKUP", "¡Cuidado, vamos a chocar! ¡Impacto inminente!", prioritario: true);
		_fx?.ActivarTraumaChoque(5.6f, conDesmayo: true);
		_fx?.EstablecerObjetivo("...");
		_fx?.EstablecerMarcador3D(null, "", Colors.White);
		ActualizarRadarMision(perdida: true, null, "", Colors.White, null, "");
	}

	private void IniciarFase4_RadarYMiniTanque(bool desdeCheckpoint = false)
	{
		LimpiarGranadas();
		if (_jugador.EnPickupTorreta) _jugador.SalirDePickupTorreta();
		// Liberar Pickup y Minivan viejas para mantener FPS altos en Android y PC
		if (_pickupLibre != null && IsInstanceValid(_pickupLibre)) _pickupLibre.QueueFree();
		_pickupLibre = null;
		if (_minivan?.Raiz != null && IsInstanceValid(_minivan.Raiz)) _minivan.Raiz.QueueFree();
		_minivan = null;
		_jugador.ArmasBloqueadasPorMision = true;

		FaseActual = FaseMision.Fase4_RadarYMiniTanque;
		_checkpoint = FaseMision.Fase4_RadarYMiniTanque;
		_faseTimer = 0.0f;
		_radarReubicado = false;
		_radioDir1Hecha = false;
		_radioDir2Hecha = false;
		_radioAbordarPumaHecha = false;
		_radioPumaAv107Hecha = false;
		_radioPumaAcercandoHecha = false;
		_evtPumaAbordadoLog = false;
		_tiempoConduciendoPuma = 0.0f;
		_acumDisparoSuv = 0.0f;
		_t72Spawneado = false;
		_volcaduraIniciada = false;
		_volcaduraTerminada = false;
		_motoDesplegada = false;
		_rpgEntregado = false;
		_explFinalHecha = false;
		_timerSpawnMotoHostil = 2.4f;
		_proximoEsFlanqueador = true;
		_timerSpawnCamionetaNegra = 6.0f;
		_proximaCamionetaEsCruce = false;
		_pumaVolcadoPorCamioneta = false;
		_volcaduraCamionetaTimer = 0.0f;
		LimpiarMotosHostilesPuma();
		TelemetriaLive.Info("MISION", $"FASE4_PUMA | checkpoint={desdeCheckpoint}");

		// Si estamos reiniciando desde checkpoint, recrear entidades mínimas
		var rutaSuv = RutaSuvActual;
		_rutaMision3D?.EstablecerPolilineaGuiaOficial(rutaSuv);
		_mundo.Vehiculos?.ConfigurarCorredorMisionLibre(rutaSuv, 14.0f);
		if (_suvFugitivo == null || !IsInstanceValid(_suvFugitivo.Raiz))
		{
			_suvFugitivo = CrearVehiculoRiel("SuvFugitivo", "res://assets/models/vehicles/car_suv.glb", new Color(0.08f, 0.09f, 0.11f), rutaSuv, 65.0f, conAnclaTolva: false, conTiradores: true);
		}
		Vector2 pPuma2 = _rutaActiva != null ? _rutaActiva.PosPuma : new Vector2(314.0f, -313.0f);
		float yawPuma = _rutaActiva != null ? _rutaActiva.YawPuma : Mathf.Pi * 0.5f;
		if (_puma == null || !IsInstanceValid(_puma))
		{
			Vector3 posPuma = new Vector3(pPuma2.X, _mundo.ObtenerAlturaSuelo(pPuma2.X, pPuma2.Y) + 0.15f, pPuma2.Y);
			_puma = new MiniTanquePuma();
			AddChild(_puma);
			_puma.Inicializar(_mundo, _mundo.Gestor, _mundo.Combate, posPuma, yawPuma);
			_puma.CallbackImpactoBalaMision = OnBalaPumaImpacto;
			_puma.ProveedorObjetivoAutoFire = SeleccionarObjetivoAutoFirePuma;
		}
		else
		{
			_puma.ProveedorObjetivoAutoFire = SeleccionarObjetivoAutoFirePuma;
		}
		if (desdeCheckpoint || _jugador.EnTolvaPickup || _jugador.EnPickupTorreta)
		{
			Vector2 pDesp2 = _rutaActiva != null ? _rutaActiva.PosDespertar : new Vector2(326.0f, -304.0f);
			Vector3 posDesp = new Vector3(pDesp2.X, _mundo.ObtenerAlturaSuelo(pDesp2.X, pDesp2.Y) + 0.02f, pDesp2.Y);
			Vector3 toPuma = _puma.GlobalPosition - posDesp;
			toPuma.Y = 0.0f;
			float yawDesp = toPuma.LengthSquared() > 0.01f ? Mathf.Atan2(-toPuma.X, -toPuma.Z) : yawPuma;
			_jugador.RestaurarSaludCompleta();
			_jugador.PosicionarParaMision(posDesp, yawDesp);
			_jugador.EstablecerManosDesnudasMision();
		}

		ActualizarHoraMision(Mathf.Max(_horaMisionActual, 18.04f), 0.0f, 1.0f);
		EstablecerObjetivoRuta(_esMovil
			? "Espera el escaneo del radar y toca ARAÑA ↑ para abordar"
			: "Señal perdida — Espera el escaneo del radar y aborda el Tanque Araña [E]");
		_fx?.EstablecerMarcador3D(_puma.GlobalPosition + Vector3.Up * 2.8f, "TANQUE ARAÑA", new Color(0.24f, 0.96f, 0.54f));
		_rutaMision3D?.EstablecerObjetivo(_puma.GlobalPosition, esAliado: true);
		ActualizarRadarMision(perdida: true, null, "", Colors.White, _puma.GlobalPosition, "ARAÑA");

		if (!desdeCheckpoint)
		{
			int idAvDesp = Mathf.Clamp(AvatarCatalog.PerfilActual?.AvatarId ?? 0, 0, 6);
			_fx?.ReproducirVozAvatar($"avatar_{idAvDesp}_despertar.wav", "\"¡Malditos! No se van a escapar tan fácil.\"");
			_radioDespertarPendiente = true;
			_radioDespertarTimer = 2.0f;
		}
		else
		{
			_radioDespertarPendiente = false;
			_fx?.ReproducirRadio("radio_06_despertar_radar.wav", "MANDO ALFA", "¡Despierta, soldado! Se escaparon robando otro vehículo... Señal perdida, escaneando el radar.");
		}
	}

	private void IniciarFase5_EmboscadaT72()
	{
		LimpiarMotosHostilesPuma();
		FaseActual = FaseMision.Fase5_EmboscadaT72YVolcadura;
		_t72Spawneado = true;
		_volcaduraIniciada = false;
		_volcaduraTerminada = false;
		_faseTimer = 0.0f;
		_rutaMision3D?.EstablecerObjetivo(null, false);
		TelemetriaLive.Info("MISION", $"FASE5_T72 | posPuma=({_puma?.GlobalPosition.X ?? 0.0f:F1},{_puma?.GlobalPosition.Z ?? 0.0f:F1})");

		Vector3 basePos = _puma != null && IsInstanceValid(_puma) ? _puma.GlobalPosition : _jugador.GlobalPosition;
		// Proyectar el spawn del T-72 directamente sobre la calle residencial ~28m adelante del Puma (nunca dentro de casas)
		var rutaSuv = RutaSuvActual;
		float dPuma = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(basePos.X, basePos.Z));
		float longSuv = LongitudPolilinea(rutaSuv);
		MuestrearPolilinea(rutaSuv, Mathf.Min(longSuv - 15.0f, dPuma + 28.0f), out Vector2 t2, out _);
		Vector3 spawnT = new Vector3(t2.X, _mundo.ObtenerAlturaSuelo(t2.X, t2.Y) + 0.15f, t2.Y);

		float yawHaciaPuma = Mathf.Atan2(-(basePos.X - spawnT.X), -(basePos.Z - spawnT.Z));
		_t72Emboscada = new TanqueT72();
		AddChild(_t72Emboscada);
		_t72Emboscada.ControladoPorMision = true;
		_t72Emboscada.Inicializar(_mundo, _mundo.Gestor, _mundo.Combate, spawnT, yawHaciaPuma, esHostil: true);

		_fx?.ReproducirRadio("radio_10_mayday_tanque.wav", "⚠ MAYDAY · MANDO", "¡Mayday, mayday! ¡Tanque de guerra enemigo a las doce! ¡Repito, mayday, mayday, impacto frontal!", prioritario: true);
		EstablecerObjetivoRuta("¡MAYDAY! ¡Tanque de guerra enemigo emboscando!");
	}

	private void LimpiarZonaDestruidaYStunt()
	{
		for (int i = 0; i < _obstaculosZonaDestruida.Count; i++)
		{
			if (_obstaculosZonaDestruida[i] != null && IsInstanceValid(_obstaculosZonaDestruida[i]))
				_obstaculosZonaDestruida[i].QueueFree();
		}
		_obstaculosZonaDestruida.Clear();
		for (int i = 0; i < _rampasSaltoFase6.Count; i++)
		{
			if (_rampasSaltoFase6[i]?.Raiz != null && IsInstanceValid(_rampasSaltoFase6[i].Raiz))
				_rampasSaltoFase6[i].Raiz.QueueFree();
			if (_rampasSaltoFase6[i]?.ZonaAterrizaje != null && IsInstanceValid(_rampasSaltoFase6[i].ZonaAterrizaje))
				_rampasSaltoFase6[i].ZonaAterrizaje.QueueFree();
		}
		_rampasSaltoFase6.Clear();
		if (_anilloAterrizajeDinamico != null && IsInstanceValid(_anilloAterrizajeDinamico))
			_anilloAterrizajeDinamico.QueueFree();
		_anilloAterrizajeDinamico = null;
		_enSaltoRampaActivo = false;
		_fx?.ActualizarIndicadorSaltoMoto(default);
		for (int i = 0; i < _carrosAdrenalina.Count; i++)
		{
			if (_carrosAdrenalina[i]?.Raiz != null && IsInstanceValid(_carrosAdrenalina[i].Raiz))
				_carrosAdrenalina[i].Raiz.QueueFree();
		}
		_carrosAdrenalina.Clear();
		_zonaDestruidaCreada = false;
		_stuntAdrenalinaSpawneado = false;
		_stuntAdrenalinaCompletado = false;
	}

	private void LimpiarEscombrosFinales()
	{
		for (int i = 0; i < _escombrosFinales.Count; i++)
		{
			if (_escombrosFinales[i]?.Mesh != null && IsInstanceValid(_escombrosFinales[i].Mesh))
				_escombrosFinales[i].Mesh.QueueFree();
		}
		_escombrosFinales.Clear();
	}

	/// <summary>
	/// Convierte el corredor de Fase 6 en una zona destruida con obstáculos DE ALTA VISIBILIDAD (claros y con balizas luminosas
	/// para verse perfecto al atardecer) + RAMPAS DE SALTO luminosas con zona de aterrizaje marcada en el asfalto!
	/// </summary>
	private void ConstruirZonaDestruidaFase6(float distInicio)
	{
		if (_zonaDestruidaCreada) return;
		_zonaDestruidaCreada = true;
		var rutaSuv = RutaSuvActual;
		float longSuv = LongitudPolilinea(rutaSuv);
		float dFin = longSuv * 0.84f;
		if (dFin - distInicio < 40.0f) return;

		bool esCarro = _jugador.EnVehiculoUrbano;
		float latBase = esCarro ? 2.65f : 2.15f;

		// Materiales CLAROS Y BRILLANTES con emisión reflectiva para que se vean nítidos al atardecer (0 luces extra -> 0 impacto FPS!)
		var matConcretoClaro = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.76f, 0.74f, 0.70f),
			EmissionEnabled = true,
			Emission = new Color(0.45f, 0.44f, 0.40f),
			EmissionEnergyMultiplier = 0.45f,
			Roughness = 0.82f,
		};
		var matChatarraClara = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.46f, 0.48f, 0.54f),
			EmissionEnabled = true,
			Emission = new Color(0.28f, 0.32f, 0.38f),
			EmissionEnergyMultiplier = 0.40f,
			Roughness = 0.62f,
			Metallic = 0.40f,
		};
		var matFranjaNeon = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.90f, 0.24f),
		};
		var matBalizaBrillante = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.46f, 0.22f),
		};
		var matBrilloRampaCian = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.40f, 0.96f, 1.0f),
		};
		var matRampaBase = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.62f, 0.70f, 0.78f),
			EmissionEnabled = true,
			Emission = new Color(0.24f, 0.58f, 0.68f),
			EmissionEnergyMultiplier = 0.55f,
			Roughness = 0.48f,
			Metallic = 0.45f,
		};
		var matPadAterrizaje = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(0.44f, 1.0f, 0.78f, 0.52f),
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};

		// 1. Rampas de Salto luminosas (2 en móvil / 3 en PC) en tramos despejados para saltos espectaculares
		float tramoDisp = dFin - distInicio;
		int maxRampas = _esMovil ? 2 : 3;
		if (tramoDisp >= 95.0f)
		{
			float pasoRampa = Mathf.Max(68.0f, (tramoDisp - 55.0f) / maxRampas);
			for (int r = 0; r < maxRampas; r++)
			{
				float dR = distInicio + 36.0f + r * pasoRampa;
				if (dR >= dFin - 34.0f) break;
				// Evitar solapar exactamente con el punto del stunt de 2 carros
				if (Mathf.Abs(dR - _distTriggerStuntF6) < 22.0f) dR += 24.0f;
				if (dR >= dFin - 34.0f) break;

				MuestrearPolilinea(rutaSuv, dR, out Vector2 pR, out Vector2 d2R);
				if (!_mundo.EstaLibreDeOtrosEdificios(pR.X, pR.Y, -1, 2.2f)) continue;
				float yR = _mundo.ObtenerAlturaSuelo(pR.X, pR.Y);
				float yawR = Mathf.Atan2(-d2R.X, -d2R.Y);
				Vector3 fwdR = new Vector3(d2R.X, 0.0f, d2R.Y).Normalized();

				var raizRampa = new Node3D
				{
					Name = $"RampaSaltoMoto_{r}",
					Position = new Vector3(pR.X, yR, pR.Y),
					Rotation = new Vector3(0.0f, yawR, 0.0f),
				};

				// Tablero inclinado de la rampa (~16° hacia -Z = frente de la ruta!) + barandales cian + franjas amarillas de impulso
				float pitchRampa = Mathf.DegToRad(15.5f);
				raizRampa.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(3.6f, 0.24f, 6.2f) },
					Position = new Vector3(0.0f, 0.80f, 0.0f),
					Rotation = new Vector3(pitchRampa, 0.0f, 0.0f),
					MaterialOverride = matRampaBase,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				// Barandales luminosos cian a izquierda y derecha
				raizRampa.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.34f, 6.2f) },
					Position = new Vector3(-1.78f, 0.94f, 0.0f),
					Rotation = new Vector3(pitchRampa, 0.0f, 0.0f),
					MaterialOverride = matBrilloRampaCian,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				raizRampa.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.34f, 6.2f) },
					Position = new Vector3(1.78f, 0.94f, 0.0f),
					Rotation = new Vector3(pitchRampa, 0.0f, 0.0f),
					MaterialOverride = matBrilloRampaCian,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				// 3 franjas/chevrones luminosos amarillo brillante sobre la superficie de despegue
				for (int f = 0; f < 3; f++)
				{
					float zF = 1.8f - f * 1.8f;
					float yF = 0.44f + f * 0.49f;
					raizRampa.AddChild(new MeshInstance3D
					{
						Mesh = new BoxMesh { Size = new Vector3(2.85f, 0.08f, 0.36f) },
						Position = new Vector3(0.0f, yF, zF),
						Rotation = new Vector3(pitchRampa, 0.0f, 0.0f),
						MaterialOverride = matFranjaNeon,
						CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					});
				}
				// Soporte trasero visual limpio bajo la punta alta de la rampa (-Z)
				raizRampa.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(3.4f, 1.55f, 0.32f) },
					Position = new Vector3(0.0f, 0.78f, -2.85f),
					MaterialOverride = matConcretoClaro,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				// Colisión inclinada suave para subirla físicamente
				var sbR = new StaticBody3D { CollisionLayer = 1 };
				sbR.AddChild(new CollisionShape3D
				{
					Position = new Vector3(0.0f, 0.78f, 0.0f),
					Rotation = new Vector3(pitchRampa, 0.0f, 0.0f),
					Shape = new BoxShape3D { Size = new Vector3(3.6f, 0.24f, 6.2f) },
				});
				raizRampa.AddChild(sbR);
				AddChild(raizRampa);

				// Pad luminoso de zona de aterrizaje proyectado ~22m adelante en la ruta
				MuestrearPolilinea(rutaSuv, Mathf.Min(dFin - 6.0f, dR + 23.0f), out Vector2 pLand, out Vector2 d2L);
				float yLand = _mundo.ObtenerAlturaSuelo(pLand.X, pLand.Y) + 0.08f;
				Vector3 posLand = new Vector3(pLand.X, yLand, pLand.Y);
				var zonaLand = new Node3D
				{
					Name = $"ZonaAterrizajeRampa_{r}",
					Position = posLand,
					Rotation = new Vector3(0.0f, Mathf.Atan2(-d2L.X, -d2L.Y), 0.0f),
				};
				zonaLand.AddChild(new MeshInstance3D
				{
					Mesh = new CylinderMesh { TopRadius = 2.65f, BottomRadius = 2.65f, Height = 0.05f, RadialSegments = 20 },
					MaterialOverride = matPadAterrizaje,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				zonaLand.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(3.4f, 0.06f, 0.32f) },
					Position = new Vector3(0.0f, 0.03f, 0.0f),
					MaterialOverride = matFranjaNeon,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				AddChild(zonaLand);

				_rampasSaltoFase6.Add(new RampaSaltoFase6
				{
					Raiz = raizRampa,
					ZonaAterrizaje = zonaLand,
					DistRuta = dR,
					PosEntrada = new Vector3(pR.X, yR + 0.4f, pR.Y) - fwdR * 2.4f,
					PosSalida = new Vector3(pR.X, yR + 1.65f, pR.Y) + fwdR * 2.4f,
					DirRampa = fwdR,
					PosAterrizajeBase = posLand,
				});
			}
		}

		// Anillo dinámico brillante de predicción de aterrizaje en tiempo real mientras estás en el aire
		_anilloAterrizajeDinamico = new Node3D { Name = "AnilloAterrizajeVivo", Visible = false };
		_anilloAterrizajeDinamico.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.65f, OuterRadius = 2.15f, Rings = 20, RingSegments = 6 },
			MaterialOverride = matBrilloRampaCian,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_anilloAterrizajeDinamico.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.55f, Height = 0.06f, RadialSegments = 12 },
			MaterialOverride = matFranjaNeon,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		AddChild(_anilloAterrizajeDinamico);

		// 2. Obstáculos de zona destruida con colores claros + franjas reflectivas luminosas + balizas de advertencia!
		int maxObs = _esMovil ? 8 : 12;
		float paso = Mathf.Max(26.0f, (dFin - distInicio - 20.0f) / maxObs);
		int idx = 0;
		for (float d = distInicio + 24.0f; d < dFin - 18.0f && idx < maxObs; d += paso, idx++)
		{
			// Dejar despejada la entrada y zona de caída alrededor de cada rampa de salto!
			bool cercaDeRampa = false;
			for (int r = 0; r < _rampasSaltoFase6.Count; r++)
			{
				float ddR = d - _rampasSaltoFase6[r].DistRuta;
				if (ddR >= -12.0f && ddR <= 30.0f) { cercaDeRampa = true; break; }
			}
			if (cercaDeRampa) continue;

			MuestrearPolilinea(rutaSuv, d, out Vector2 p2, out Vector2 d2);
			Vector2 perp = new Vector2(-d2.Y, d2.X);
			float lado = (idx % 2 == 0) ? -1.0f : 1.0f;
			Vector2 pObs = p2 + perp * (lado * latBase);
			if (!_mundo.EstaLibreDeOtrosEdificios(pObs.X, pObs.Y, -1, 1.1f)) continue;
			float y = _mundo.ObtenerAlturaSuelo(pObs.X, pObs.Y);
			float yaw = Mathf.Atan2(-d2.X, -d2.Y) + (float)GD.RandRange(-0.35, 0.35);

			var raizObs = new Node3D
			{
				Name = $"EscombroZonaDestruida_{idx}",
				Position = new Vector3(pObs.X, y, pObs.Y),
				Rotation = new Vector3(0.0f, yaw, 0.0f),
			};
			if (idx % 3 == 0)
			{
				// Barrera de concreto clara + doble franja neón amarilla + baliza luminosa superior
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.2f, 0.98f, 1.15f) }, Position = new Vector3(0, 0.49f, 0), MaterialOverride = matConcretoClaro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.34f, 0.24f, 1.22f) }, Position = new Vector3(0, 0.84f, 0.0f), MaterialOverride = matFranjaNeon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 5 }, Position = new Vector3(0, 1.18f, 0), MaterialOverride = matBalizaBrillante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
			else if (idx % 3 == 1)
			{
				// Montículo de escombros claros + viga amarilla reflectiva + cono luminoso
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.90f, 0.76f, 1.60f) }, Position = new Vector3(0, 0.38f, 0), Rotation = new Vector3(0.10f, 0.28f, -0.12f), MaterialOverride = matConcretoClaro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.15f, 0.22f, 0.30f) }, Position = new Vector3(0.0f, 0.86f, 0.0f), Rotation = new Vector3(0, 0.3f, 0.14f * lado), MaterialOverride = matFranjaNeon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.24f, Height = 0.56f, RadialSegments = 8 }, Position = new Vector3(-0.65f, 0.92f, 0.2f), MaterialOverride = matBalizaBrillante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
			else
			{
				// Chasis claro/metálico inclinado + franjas de peligro luminosas + foco ámbar encendido
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.80f, 0.92f, 3.1f) }, Position = new Vector3(0, 0.48f, 0), Rotation = new Vector3(0.08f, 0.22f * lado, 0.24f * lado), MaterialOverride = matChatarraClara, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.90f, 0.20f, 3.16f) }, Position = new Vector3(0, 0.90f, 0), Rotation = new Vector3(0.08f, 0.22f * lado, 0.24f * lado), MaterialOverride = matFranjaNeon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				raizObs.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 5 }, Position = new Vector3(0, 1.24f, 0.9f), MaterialOverride = matBalizaBrillante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
			var sb = new StaticBody3D { CollisionLayer = 1 };
			sb.AddChild(new CollisionShape3D { Position = new Vector3(0, 0.55f, 0), Shape = new BoxShape3D { Size = new Vector3(1.65f, 1.0f, 1.35f) } });
			raizObs.AddChild(sb);
			AddChild(raizObs);
			_obstaculosZonaDestruida.Add(raizObs);
			_mundo.Gestor?.CrearPuffVfx(new Vector3(pObs.X, y + 0.9f, pObs.Y), Vector3.Up * 1.4f, 0.5f, 2.2f, 1.6f, new Color(0.55f, 0.52f, 0.48f, 0.58f), false);
		}
	}

	private void ActualizarRampasYSaltosFase6(float dt, float distJugador)
	{
		if (!_jugador.EnMoto || _motoPersecucion == null || !IsInstanceValid(_motoPersecucion) || _rampasSaltoFase6.Count == 0)
		{
			if (_anilloAterrizajeDinamico != null) _anilloAterrizajeDinamico.Visible = false;
			_fx?.ActualizarIndicadorSaltoMoto(default);
			return;
		}

		Vector3 posMoto = _motoPersecucion.GlobalPosition;
		float ySueloMoto = _mundo != null ? _mundo.ObtenerAlturaSuelo(posMoto.X, posMoto.Z) : posMoto.Y;
		float alturaAire = Mathf.Max(0.0f, posMoto.Y - ySueloMoto);
		float velKmh = _motoPersecucion.VelocidadKmh;
		float velHoriz = new Vector2(_motoPersecucion.Velocity.X, _motoPersecucion.Velocity.Z).Length();
		float grav = Mathf.Max(6.0f, _motoPersecucion.GravedadActual);

		// 1. Detectar paso sobre una rampa de salto -> lanzar la Moto limpiamente en arco parabólico!
		RampaSaltoFase6 rampaProxima = null;
		float mejorDistRampa = 58.0f;

		for (int i = 0; i < _rampasSaltoFase6.Count; i++)
		{
			var r = _rampasSaltoFase6[i];
			if (r?.Raiz == null || !IsInstanceValid(r.Raiz)) continue;

			// Pulso suave de la zona de aterrizaje fija de cada rampa
			if (r.ZonaAterrizaje != null && IsInstanceValid(r.ZonaAterrizaje))
			{
				float scL = 0.94f + 0.12f * Mathf.Sin(_faseTimer * 6.5f + i);
				r.ZonaAterrizaje.Scale = new Vector3(scL, 1.0f, scL);
			}

			if (!r.Saltada)
			{
				Vector3 diffC = posMoto - r.Raiz.GlobalPosition;
				diffC.Y = 0.0f;
				float dCenter = diffC.Length();
				float along = diffC.Dot(r.DirRampa);
				Vector3 perpR = new Vector3(-r.DirRampa.Z, 0.0f, r.DirRampa.X);
				float latR = Mathf.Abs(diffC.Dot(perpR));

				// Despegue real al cruzar la mitad/punta alta de la rampa!
				if (along >= -0.8f && along <= 3.8f && latR <= 2.35f && velHoriz >= 9.0f)
				{
					r.Saltada = true;
					float velVert = Mathf.Clamp(7.6f + velHoriz * 0.16f, 8.2f, 12.2f);
					_motoPersecucion.ImpulsarSaltoRampa(velVert, boostAdelante: 4.5f);
					_enSaltoRampaActivo = true;
					_posDespegueSalto = posMoto;
					_alturaMaxSalto = 0.0f;
					_mundo.Gestor?.CrearPuffVfx(posMoto, Vector3.Up * 2.2f - r.DirRampa * 3.0f, 0.45f, 1.9f, 0.55f, new Color(0.45f, 0.98f, 1.0f, 0.85f), true);
					_mundo.Combate?.MostrarAlerta("🚀 ¡DESPEGUE EN RAMPA!", 1.4f);
					TelemetriaLive.Info("MISION", $"MOTO_SALTO_RAMPA | vel={velKmh:F0}kmh velV={velVert:F1}");
					break;
				}

				float dAdelante = r.DistRuta - distJugador;
				if (dAdelante >= 1.5f && dAdelante < mejorDistRampa && dCenter < 68.0f)
				{
					mejorDistRampa = dAdelante;
					rampaProxima = r;
				}
			}
		}

		// 2. Estado EN EL AIRE: calcular balísticamente el punto EXACTO donde va a aterrizar la moto en tiempo real!
		bool enElAire = _enSaltoRampaActivo && (alturaAire > 0.45f || _motoPersecucion.Velocity.Y > 0.6f);
		if (_enSaltoRampaActivo)
		{
			if (alturaAire > _alturaMaxSalto) _alturaMaxSalto = alturaAire;
			if (!enElAire && _motoPersecucion.IsOnFloor())
			{
				// ¡Aterrizaje completado!
				float distSalto = new Vector2(posMoto.X - _posDespegueSalto.X, posMoto.Z - _posDespegueSalto.Z).Length();
				_enSaltoRampaActivo = false;
				if (_anilloAterrizajeDinamico != null) _anilloAterrizajeDinamico.Visible = false;
				if (distSalto >= 7.0f)
				{
					_fx?.SumarPuntos(350, $"¡SALTO EN MOTO ({distSalto:F0}m)!", new Color(0.45f, 1.0f, 0.78f));
					_mundo.Combate?.MostrarAlerta($"🔥 ¡ATERRIZAJE PERFECTO · SALTO DE {distSalto:F0}m! (+350 pts)", 2.2f);
					_mundo.Gestor?.CrearPuffVfx(posMoto + Vector3.Up * 0.2f, Vector3.Up * 1.8f, 0.55f, 2.2f, 0.60f, new Color(1.0f, 0.92f, 0.42f, 0.78f), true);
				}
			}
		}

		if (enElAire)
		{
			float vy = _motoPersecucion.Velocity.Y;
			float disc = Mathf.Max(0.0f, vy * vy + 2.0f * grav * Mathf.Max(0.05f, alturaAire));
			float tLand = Mathf.Clamp((vy + Mathf.Sqrt(disc)) / grav, 0.08f, 2.6f);
			Vector3 velHVec = new Vector3(_motoPersecucion.Velocity.X, 0.0f, _motoPersecucion.Velocity.Z);
			Vector3 posPred = posMoto + velHVec * tLand;
			posPred.Y = (_mundo != null ? _mundo.ObtenerAlturaSuelo(posPred.X, posPred.Z) : ySueloMoto) + 0.14f;

			if (_anilloAterrizajeDinamico != null && IsInstanceValid(_anilloAterrizajeDinamico))
			{
				_anilloAterrizajeDinamico.Visible = true;
				_anilloAterrizajeDinamico.GlobalPosition = posPred;
				float scD = 0.88f + 0.22f * Mathf.Sin(_faseTimer * 18.0f);
				_anilloAterrizajeDinamico.Scale = new Vector3(scD, 1.0f, scD);
			}

			float distSaltoTotalEst = new Vector2(posPred.X - _posDespegueSalto.X, posPred.Z - _posDespegueSalto.Z).Length();
			_fx?.ActualizarIndicadorSaltoMoto(new EfectosCinematicosMision.EstadoIndicadorSaltoMoto
			{
				Activo = true,
				EnElAire = true,
				VelocidadKmh = velKmh,
				AlturaAireM = alturaAire,
				TiempoAterrizajeSeg = tLand,
				DistanciaSaltoEstM = Mathf.Max(8.0f, distSaltoTotalEst),
				PosMoto3D = posMoto + Vector3.Up * 0.8f,
				PosAterrizaje3D = posPred + Vector3.Up * 0.45f,
			});
			return;
		}

		if (_anilloAterrizajeDinamico != null) _anilloAterrizajeDinamico.Visible = false;

		// 3. Estado APROXIMACIÓN A RAMPA: mostrar indicador luminoso de salto + dónde aterrizarás según tu velocidad!
		if (rampaProxima != null)
		{
			float velEst = Mathf.Max(velHoriz, 22.0f);
			float velVEst = Mathf.Clamp(7.6f + velEst * 0.16f, 8.2f, 12.2f);
			float tVueloEst = (2.0f * velVEst) / grav;
			float distSaltoEst = Mathf.Clamp(velEst * tVueloEst, 14.0f, 38.0f);
			Vector3 posLandEst = rampaProxima.PosSalida + rampaProxima.DirRampa * distSaltoEst;
			posLandEst.Y = (_mundo != null ? _mundo.ObtenerAlturaSuelo(posLandEst.X, posLandEst.Z) : rampaProxima.PosAterrizajeBase.Y) + 0.35f;

			_fx?.ActualizarIndicadorSaltoMoto(new EfectosCinematicosMision.EstadoIndicadorSaltoMoto
			{
				Activo = true,
				EnElAire = false,
				DistanciaRampaM = mejorDistRampa,
				VelocidadKmh = velKmh,
				DistanciaSaltoEstM = distSaltoEst,
				PosRampa3D = rampaProxima.PosEntrada + Vector3.Up * 1.4f,
				PosAterrizaje3D = posLandEst,
			});
		}
		else
		{
			_fx?.ActualizarIndicadorSaltoMoto(default);
		}
	}

	/// <summary>
	/// Lanza 2 carros de frente a toda velocidad dejando un hueco exacto por el medio (adaptado a moto o carro)
	/// para la maniobra de película en cámara lenta con voz: "¡Demonios! ¡Eso sí que es adrenalina!"
	/// </summary>
	private void SpawnearStuntDosCarrosAdrenalina(float distJugador)
	{
		if (_stuntAdrenalinaSpawneado) return;
		_stuntAdrenalinaSpawneado = true;
		var rutaSuv = RutaSuvActual;
		float longSuv = LongitudPolilinea(rutaSuv);
		float dSpawn = Mathf.Min(longSuv * 0.86f, distJugador + 88.0f);

		bool enCarro = _jugador.EnVehiculoUrbano;
		float latGap = enCarro ? 2.85f : 2.25f; // Hueco exacto central ~2.6m (moto) o ~3.8m (carro)!
		string[] modelos = { "res://assets/models/vehicles/car_sedan.glb", "res://assets/models/vehicles/car_hatchback.glb" };
		Color[] colores = { new Color(0.90f, 0.72f, 0.12f), new Color(0.14f, 0.44f, 0.88f) };

		for (int s = 0; s < 2; s++)
		{
			float lado = s == 0 ? -1.0f : 1.0f;
			var raiz = new Node3D { Name = $"CarroStuntAdrenalina_{s}" };
			AddChild(raiz);
			if (ResourceLoader.Exists(modelos[s]))
			{
				var sc = ResourceLoader.Load<PackedScene>(modelos[s]);
				if (sc != null)
				{
					var inst = sc.Instantiate<Node3D>();
					raiz.AddChild(inst);
					TenirCarroceriaLigera(inst, colores[s]);
					DesactivarSombrasRecursivo(inst);
				}
			}
			else
			{
				raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.85f, 1.45f, 4.2f) }, Position = new Vector3(0, 0.75f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = colores[s] }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
			// Faros delanteros encendidos bien brillantes viniendo de frente!
			var matF = new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = new Color(1.0f, 0.94f, 0.75f), EmissionEnergyMultiplier = 4.5f };
			var mF = new BoxMesh { Size = new Vector3(0.24f, 0.12f, 0.05f) };
			raiz.AddChild(new MeshInstance3D { Mesh = mF, Position = new Vector3(-0.58f, 0.72f, -2.05f), MaterialOverride = matF, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(new MeshInstance3D { Mesh = mF, Position = new Vector3(0.58f, 0.72f, -2.05f), MaterialOverride = matF, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

			_carrosAdrenalina.Add(new CarroCruceAdrenalina
			{
				Raiz = raiz,
				DistRuta = dSpawn,
				OffsetLat = lado * latGap,
				Velocidad = 24.5f,
			});
		}

		_fx?.MostrarAlertaPeligro("⚡ ¡DOS CARROS DE FRENTE! ¡PASA JUSTO POR TODO EL MEDIO!", true);
		TelemetriaLive.Info("MISION", $"STUNT_DOS_CARROS | dSpawn={dSpawn:F0}m latGap={latGap:F2}m enCarro={enCarro}");
	}

	private void ActualizarStuntDosCarrosFase6(float dt, float distJugador, float latJugador)
	{
		if (!_stuntAdrenalinaSpawneado)
		{
			bool conduciendo = _jugador.EnMoto || _jugador.EnVehiculoUrbano;
			if (conduciendo && distJugador >= _distTriggerStuntF6 && distJugador < LongitudPolilinea(RutaSuvActual) * 0.78f)
			{
				SpawnearStuntDosCarrosAdrenalina(distJugador);
			}
			return;
		}
		if (_carrosAdrenalina.Count == 0) return;

		var rutaSuv = RutaSuvActual;
		bool todosAtras = true;
		for (int i = 0; i < _carrosAdrenalina.Count; i++)
		{
			var c = _carrosAdrenalina[i];
			if (c?.Raiz == null || !IsInstanceValid(c.Raiz)) continue;
			c.DistRuta = Mathf.Max(0.0f, c.DistRuta - c.Velocidad * dt);
			MuestrearPolilinea(rutaSuv, c.DistRuta, out Vector2 p2, out Vector2 d2);
			Vector2 perp = new Vector2(-d2.Y, d2.X);
			Vector2 pc = p2 + perp * c.OffsetLat;
			float y = _mundo.ObtenerAlturaSuelo(pc.X, pc.Y) + 0.03f;
			c.Raiz.GlobalPosition = new Vector3(pc.X, y, pc.Y);
			// Mirando en sentido CONTRARIO a la ruta (-d2 = de frente al jugador!)
			c.Raiz.Rotation = new Vector3(0.0f, Mathf.Atan2(d2.X, d2.Y), 0.0f);

			float diffD = c.DistRuta - distJugador;
			if (diffD > -34.0f) todosAtras = false;
		}

		// Justo cuando el jugador pasa por todo el medio entre los 2 carros -> ¡CÁMARA LENTA + VOZ ADRENALINA + PUNTOS!
		if (!_stuntAdrenalinaCompletado && _carrosAdrenalina.Count > 0)
		{
			float dC = _carrosAdrenalina[0].DistRuta;
			float sepAlong = Mathf.Abs(dC - distJugador);
			if (sepAlong <= 7.5f)
			{
				_stuntAdrenalinaCompletado = true;
				_fx?.MostrarAlertaPeligro("", false);
				if (Mathf.Abs(latJugador) <= 2.35f)
				{
					_fx?.ActivarCamaraLenta(0.24f, 1.45f, 0.08f, 0.36f);
					int idAv = Mathf.Clamp(AvatarCatalog.PerfilActual?.AvatarId ?? 0, 0, 6);
					_fx?.ReproducirVozAvatar($"avatar_{idAv}_adrenalina.wav", "\"¡Demonios! ¡Eso sí que es adrenalina!\"");
					_fx?.SumarPuntos(500, "¡MANIOBRA ENTRE 2 CARROS · ADRENALINA PURA!", new Color(0.24f, 0.96f, 1.0f));
					_mundo.Combate?.MostrarAlerta("🔥 ¡PASASTE POR TODO EL MEDIO! ¡ADRENALINA PURA! (+500 pts)", 2.5f);
					TelemetriaLive.Info("MISION", $"STUNT_ADRENALINA_OK | latJug={latJugador:F2}m");
				}
			}
		}

		if (todosAtras)
		{
			_fx?.MostrarAlertaPeligro("", false);
			for (int i = 0; i < _carrosAdrenalina.Count; i++)
			{
				if (_carrosAdrenalina[i]?.Raiz != null && IsInstanceValid(_carrosAdrenalina[i].Raiz))
					_carrosAdrenalina[i].Raiz.QueueFree();
			}
			_carrosAdrenalina.Clear();
		}
	}

	private void VerificarRelevoVehiculoFase6(float dt)
	{
		if (_cooldownRelevoVehiculo > 0.0f) _cooldownRelevoVehiculo -= dt;
		if (_jugador.EnMoto || _jugador.EnVehiculoUrbano) return;
		bool motoInutilizada = _motoPersecucion == null || !IsInstanceValid(_motoPersecucion) || _motoPersecucion.Destruida
			|| _motoPersecucion.GlobalPosition.DistanceTo(_jugador.GlobalPosition) > 75.0f;
		if (!motoInutilizada || _cooldownRelevoVehiculo > 0.0f) return;

		_cooldownRelevoVehiculo = 5.5f;
		_relevosVehiculoCont++;
		var rutaSuv = RutaSuvActual;
		float longSuv = LongitudPolilinea(rutaSuv);
		float dJug = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z));
		MuestrearPolilinea(rutaSuv, Mathf.Clamp(dJug + 12.0f, 6.0f, longSuv - 30.0f), out Vector2 m2, out Vector2 mDir);
		Vector3 posM = new Vector3(m2.X, _mundo.ObtenerAlturaSuelo(m2.X, m2.Y) + 0.18f, m2.Y);
		float yawM = Mathf.Atan2(-mDir.X, -mDir.Y);
		_motoPersecucion = _mundo.CrearMotoDinamicaEn(posM, yawM, 0, 0, MotoUrbana.SaludMaxima, false);

		_fx?.ReproducirRadio("radio_32_vehiculo_relevo.wav", "MANDO ALFA", "¡Vehículo inutilizado! ¡Te ubicamos otro transporte justo adelante en la calle, súbete ya!", prioritario: true);
		_fx?.EstablecerMarcador3D(_motoPersecucion.GlobalPosition + Vector3.Up * 2.1f, "MOTO RELEVO", new Color(0.24f, 0.96f, 0.54f));
		_mundo.Combate?.MostrarAlerta("🏍 ¡NUEVA MOTO DE RELEVO DESPLEGADA ADELANTE!", 2.6f);
		TelemetriaLive.Info("MISION", $"FASE6_RELEVO_MOTO #{_relevosVehiculoCont} | pos=({posM.X:F1},{posM.Z:F1})");
	}

	private void IniciarFase6_PersecucionMoto()
	{
		FaseActual = FaseMision.Fase6_PersecucionMoto;
		_checkpoint = FaseMision.Fase6_PersecucionMoto;
		_faseTimer = 0.0f;
		_radioMotoAv106Hecha = false;
		_radioMotoCercaCallejonHecha = false;
		_evtMotoAbordadaLog = false;
		_cooldownRelevoVehiculo = 2.5f;
		_relevosVehiculoCont = 0;
		LimpiarZonaDestruidaYStunt();
		_jugador.ArmasBloqueadasPorMision = false;
		TelemetriaLive.Info("MISION", $"FASE6_MOTO | ruta={_rutaActiva?.Codigo} | armas desbloqueadas | posJugador=({_jugador.GlobalPosition.X:F1},{_jugador.GlobalPosition.Z:F1})");

		var rutaSuv = RutaSuvActual;
		_rutaMision3D?.EstablecerPolilineaGuiaOficial(rutaSuv);
		float longSuv = LongitudPolilinea(rutaSuv);

		if (_suvFugitivo == null || !IsInstanceValid(_suvFugitivo.Raiz))
		{
			_suvFugitivo = CrearVehiculoRiel("SuvFugitivo", "res://assets/models/vehicles/car_suv.glb", new Color(0.08f, 0.09f, 0.11f), rutaSuv, longSuv * 0.68f, conAnclaTolva: false, conTiradores: false);
		}
		float dJug = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z));
		if (_motoPersecucion == null || !IsInstanceValid(_motoPersecucion) || _motoPersecucion.Destruida)
		{
			// Colocar la Moto limpiamente sobre la calzada 11m adelante del jugador (0 colisiones con casas)
			MuestrearPolilinea(rutaSuv, Mathf.Clamp(dJug + 11.0f, 8.0f, longSuv - 45.0f), out Vector2 m2, out Vector2 mDir);
			Vector3 posM = new Vector3(m2.X, _mundo.ObtenerAlturaSuelo(m2.X, m2.Y) + 0.18f, m2.Y);
			float yawM = Mathf.Atan2(-mDir.X, -mDir.Y);
			_motoPersecucion = _mundo.CrearMotoDinamicaEn(posM, yawM, 0, 0, MotoUrbana.SaludMaxima, false);
		}
		_distTriggerStuntF6 = Mathf.Min(longSuv * 0.74f, dJug + 55.0f);
		ConstruirZonaDestruidaFase6(dJug);

		_motoDesplegada = true;
		_rutaMision3D?.EstablecerObjetivo(_motoPersecucion.GlobalPosition, esAliado: true);
		EstablecerObjetivoRuta(_esMovil
			? "¡Toca MOTO ↑ y atraviesa la zona destruida persiguiendo al SUV!"
			: "¡Aborda la Moto [E] y atraviesa la zona destruida persiguiendo al SUV!");
		_fx?.EstablecerMarcador3D(_motoPersecucion.GlobalPosition + Vector3.Up * 2.0f, "MOTO", new Color(0.24f, 0.96f, 0.54f));
		_fx?.ReproducirRadio("radio_11_moto_persecucion.wav", "MANDO ALFA", "¡Voltearon el minitanque! ¡Sal de ahí, agarra esa moto y persíguelos por el radar!");
	}

	private void IniciarFase7_CallejonYRpg()
	{
		_enSaltoRampaActivo = false;
		if (_anilloAterrizajeDinamico != null && IsInstanceValid(_anilloAterrizajeDinamico)) _anilloAterrizajeDinamico.Visible = false;
		_fx?.ActualizarIndicadorSaltoMoto(default);
		FaseActual = FaseMision.Fase7_CallejonYRpg;
		_faseTimer = 0.0f;
		_cooldownRoceBala = 4.0f;
		_rpgEntregado = false;
		_radioBajarMotoRpgHecha = false;
		_radioEmboscadaPieHecha = true;
		_armaEmboscadaEquipada = false;
		_fase7FugaRpgActiva = false;
		_tiempoFugaSuv = 0.0f;
		_emboscadaBajasPrev = 0;

		// No colocar barrera delante del SUV para que pueda intentar fugarse cuando mates a todos los NPCs!
		if (_barreraCallejon != null && IsInstanceValid(_barreraCallejon))
		{
			_barreraCallejon.QueueFree();
			_barreraCallejon = null;
		}

		var rutaSuv = RutaSuvActual;
		_rutaMision3D?.EstablecerPolilineaGuiaOficial(rutaSuv);

		_suvFugitivo.Detenido = true;
		_suvFugitivo.Salud = 180.0f;
		Vector3 suvPos = _suvFugitivo.Raiz.GlobalPosition;
		Vector3 suvFwd = -_suvFugitivo.Raiz.GlobalTransform.Basis.Z;
		suvFwd.Y = 0.0f;
		suvFwd = suvFwd.LengthSquared() > 0.01f ? suvFwd.Normalized() : Vector3.Forward;
		_dirFugaFinal = suvFwd;
		Vector3 suvBack = -suvFwd;
		Vector3 suvRight = new Vector3(-suvFwd.Z, 0.0f, suvFwd.X);

		_rutaMision3D?.EstablecerObjetivo(suvPos, esAliado: false);
		TelemetriaLive.Info("MISION", $"FASE7_EMBOSCADA | ruta={_rutaActiva?.Codigo} | posSuv=({suvPos.X:F1},{suvPos.Z:F1})");

		// Desplegar el máximo seguro de NPCs de emboscada cuidando FPS (6 en móvil / 8 en PC, sin sombras)
		foreach (var oldE in _enemigosCallejon)
		{
			if (oldE != null && IsInstanceValid(oldE)) oldE.QueueFree();
		}
		_enemigosCallejon.Clear();

		// Activar combate real para los hostiles de emboscada e iniciar IA de alta intensidad contra el jugador!
		_mundo.Combate?.DesatarCaos("emboscada final Misión 01");
		int totalEmboscada = _esMovil ? 6 : 8;
		float[] lats = { -4.2f, 4.2f, -2.5f, 2.5f, -5.0f, 5.0f, -1.6f, 1.6f };
		float[] backs = { 6.0f, 6.5f, 10.5f, 11.0f, 15.5f, 16.0f, 19.5f, 19.8f };
		for (int i = 0; i < totalEmboscada; i++)
		{
			Vector3 ep = suvPos + suvBack * backs[i] + suvRight * lats[i];
			if (!_mundo.EstaLibreDeOtrosEdificios(ep.X, ep.Z, -1, 0.85f))
			{
				ep = suvPos + suvBack * backs[i] + suvRight * (lats[i] * 0.4f);
			}
			ep.Y = _mundo.ObtenerAlturaSuelo(ep.X, ep.Z) + 0.15f;
			var e = new EnemigoIA();
			AddChild(e);
			e.Inicializar(ep, (i == 1 || i == 4), 2, _jugador, _mundo.Combate, _mundo.Gestor, bando: 0);
			e.ConfigurarModoEmboscadaIntensa(1.25f);
			DesactivarSombrasRecursivo(e);
			_enemigosCallejon.Add(e);
		}
		_emboscadaTotalNpcs = _enemigosCallejon.Count;
		_fx?.ActualizarContadorBajasEmboscada(0, _emboscadaTotalNpcs, visible: true);

		// Si ya viene a pie, equipar arma de emboscada al azar inmediatamente; si está en moto/carro, ordenar bajarse!
		if (!_jugador.EnVehiculo)
		{
			_armaEmboscadaEquipada = true;
			string armaNom = _jugador.EquiparArmaEmboscadaAleatoria();
			_mundo.Combate?.MostrarAlerta($"⚔ ¡EMBOSCADA! Arma asignada: {armaNom}", 2.6f);
		}

		EstablecerObjetivoRuta(_esMovil
			? $"¡EMBOSCADA! Bájate de la moto y elimina a TODOS los hostiles (0/{_emboscadaTotalNpcs})"
			: $"¡EMBOSCADA! Bájate [E] y elimina a TODOS los hostiles a pie (0/{_emboscadaTotalNpcs})");
		_fx?.EstablecerMarcador3D(suvPos + Vector3.Up * 2.5f, $"EMBOSCADA ({_emboscadaTotalNpcs})", new Color(1.0f, 0.25f, 0.14f));
		_fx?.ReproducirRadio("radio_30_emboscada_pie.wav", "MANDO ALFA", "¡Atención! ¡Es una emboscada! ¡Bájate de la moto y sigue a pie, neutraliza a todos los hostiles!", prioritario: true);
	}

	public bool NotificarImpactoBalaVehiculo(Node col, Vector3 hitPos, float dano)
	{
		if (col == null) return false;
		// Permitir dispararle a la granada de la minivan en la carretera para detonarla antes de tiempo
		for (int i = _granadasActivas.Count - 1; i >= 0; i--)
		{
			var g = _granadasActivas[i];
			if (!g.Detonada && col == g.Collider)
			{
				DetonarGranadaMinivan(g, hitPos, forzarVuelco: false, disparadaPorJugador: true);
				return true;
			}
		}
		if (_minivan != null && col == _minivan.ColliderHit)
		{
			_minivan.Salud = Mathf.Max(40.0f, _minivan.Salud - dano * 0.45f);
			AplicarMarcaImpactoBalaAVehiculo(_minivan, hitPos);
			_impactosPuntajeMinivan++;
			_pickupImpactosM2++;
			_pickupRachaImpactos++;
			_pickupTimerRacha = 2.8f;
			int ptsImp = _fx?.SumarPuntos(25, "IMPACTO MINIVAN", new Color(1.0f, 0.93f, 0.44f), incrementaCombo: (_pickupImpactosM2 % 3 == 1)) ?? 25;
			_fx?.NotificarImpactoPickupHud(ptsImp, esGranada: false);
			if (_pickupRachaImpactos > 0 && _pickupRachaImpactos % 8 == 0)
			{
				int ptsRacha = _fx?.SumarPuntos(120, $"RACHA M2 ×{_pickupRachaImpactos}", new Color(0.44f, 1.0f, 0.76f)) ?? 120;
				_fx?.NotificarEventoPickupHud("🔥", $"RACHA LETAL ×{_pickupRachaImpactos}!", ptsRacha, new Color(0.44f, 1.0f, 0.76f));
			}
			return true;
		}
		if (_suvFugitivo != null && col == _suvFugitivo.ColliderHit)
		{
			_suvFugitivo.Salud = (FaseActual == FaseMision.Fase7_CallejonYRpg && _fase7FugaRpgActiva)
				? _suvFugitivo.Salud - dano * 0.35f
				: Mathf.Max(60.0f, _suvFugitivo.Salud - dano * 0.45f);
			AplicarMarcaImpactoBalaAVehiculo(_suvFugitivo, hitPos);
			_impactosPuntajeSuv++;
			if (_impactosPuntajeSuv % 2 == 1)
				_fx?.SumarPuntos(35, "IMPACTO SUV", new Color(1.0f, 0.72f, 0.24f));
			return true;
		}
		return false;
	}

	private bool OnBalaPickupM2Impacto(Node col, Vector3 pos, Vector3 dir, float dano)
	{
		return NotificarImpactoBalaVehiculo(col, pos, dano);
	}

	private bool OnBalaPumaImpacto(Node col, Vector3 pos, Vector3 dir, float dano)
	{
		if (_suvFugitivo != null && col == _suvFugitivo.ColliderHit)
		{
			_suvFugitivo.Salud = Mathf.Max(60.0f, _suvFugitivo.Salud - dano * 0.55f);
			_impactosPuntajeSuv++;
			if (_impactosPuntajeSuv % 2 == 1)
				_fx?.SumarPuntos(40, "IMPACTO 30mm AL SUV", new Color(1.0f, 0.76f, 0.24f));
			_mundo.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.5f, 0.35f, 1.35f, 0.35f, new Color(1.0f, 0.72f, 0.25f, 0.95f), true);
			return true;
		}
		if (_t72Emboscada != null && IsInstanceValid(_t72Emboscada) && col == _t72Emboscada)
		{
			_mundo.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.6f, 0.35f, 1.15f, 0.28f, new Color(1.0f, 0.88f, 0.45f, 0.95f), true);
			return true;
		}
		for (int i = _camionetasNegrasPuma.Count - 1; i >= 0; i--)
		{
			var cam = _camionetasNegrasPuma[i];
			if (!cam.Eliminada && col == cam.ColliderHit)
			{
				cam.Salud -= dano;
				_fx?.SumarPuntos(35, "IMPACTO 30mm CAMIONETA", new Color(0.42f, 0.96f, 1.0f), incrementaCombo: false, mostrarEnFeedClasico: false);
				_mundo.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.6f, 0.34f, 1.35f, 0.32f, new Color(1.0f, 0.76f, 0.24f, 0.96f), true);
				if (cam.Salud <= 0.0f)
				{
					DestruirCamionetaNegraPuma(cam, dir);
				}
				return true;
			}
		}
		for (int i = _motosHostilesPuma.Count - 1; i >= 0; i--)
		{
			var mh = _motosHostilesPuma[i];
			if (!mh.Eliminada && col == mh.ColliderHit)
			{
				mh.Salud -= dano;
				_mundo.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.4f, 0.26f, 1.0f, 0.28f, new Color(1.0f, 0.72f, 0.24f, 0.95f), true);
				if (mh.Salud <= 0.0f)
				{
					EliminarMotoHostilPuma(mh, "💥 ¡MOTO HOSTIL DESTRUIDA CON CAÑÓN 30mm!", dir);
				}
				return true;
			}
		}
		return false;
	}

	private void ActualizarRadarMision(bool perdida, Vector3? objPos, string objLbl, Color objCol, Vector3? vehPos, string vehLbl)
	{
		var radar = _jugador?.RadarActual;
		if (radar == null) return;
		radar.SenalRadarPerdida = perdida;
		radar.TextoRadarMision = perdida ? "SEÑAL PERDIDA · ESCANEANDO..." : "";
		radar.ObjetivoMisionPos = objPos;
		radar.ObjetivoMisionEtiqueta = objLbl;
		radar.ObjetivoMisionColor = objCol;
		radar.VehiculoAliadoMisionPos = vehPos;
		radar.VehiculoAliadoMisionEtiqueta = vehLbl;
	}

	private void LimpiarRadarMision()
	{
		ActualizarRadarMision(false, null, "", Colors.White, null, "");
	}

	private void ContinuarEnMundoAbierto()
	{
		SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
		_jugador.ArmasBloqueadasPorMision = false;
		_rutaMision3D?.EstablecerObjetivo(null, true);
		_mundo.Vehiculos?.ConfigurarCorredorMisionLibre(null);
		LimpiarCinematicaCaucho();
		LimpiarGranadas();
		LimpiarRadarMision();
		_fx?.EstablecerObjetivo("");
		_fx?.EstablecerMarcador3D(null, "", Colors.White);
		_fx?.LimpiarHudParaMundoAbierto();
		_mundo.Interiores?.EstablecerEdificioProtegido(-1);
		_mundo.Gestor?.Audio?.ActualizarAudioVehiculoUrbano(false, false, 0.0f, false);
		_mundo.Clima?.EstablecerHoraMisionCinematica(12.0f, false);
		_fx?.RestaurarTodoInmediato();
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	private void ReintentarDesdeCheckpoint()
	{
		TelemetriaLive.Info("MISION", $"REINTENTO | checkpoint={_checkpoint}");
		LimpiarGranadas();
		_jugador.RestaurarSaludCompleta();
		_fx?.RestaurarTodoInmediato();
		Input.MouseMode = Input.MouseModeEnum.Captured;
		if (_checkpoint == FaseMision.Fase6_PersecucionMoto)
		{
			LimpiarEntidades();
			var rutaSuv = RutaSuvActual;
			float longSuv = LongitudPolilinea(rutaSuv);
			float dMoto = longSuv * 0.65f;
			MuestrearPolilinea(rutaSuv, dMoto, out Vector2 pR2, out Vector2 dR2);
			Vector3 posR = new Vector3(pR2.X, _mundo.ObtenerAlturaSuelo(pR2.X, pR2.Y) + 0.02f, pR2.Y);
			_jugador.PosicionarParaMision(posR, Mathf.Atan2(-dR2.X, -dR2.Y));
			_suvFugitivo = CrearVehiculoRiel("SuvFugitivo", "res://assets/models/vehicles/car_suv.glb", new Color(0.08f, 0.09f, 0.11f), rutaSuv, Mathf.Min(longSuv - 60.0f, dMoto + 45.0f), conAnclaTolva: false, conTiradores: false);
			IniciarFase6_PersecucionMoto();
		}
		else if (_checkpoint == FaseMision.Fase4_RadarYMiniTanque)
		{
			LimpiarEntidades();
			IniciarFase4_RadarYMiniTanque(desdeCheckpoint: true);
		}
		else if (_checkpoint == FaseMision.Fase2_PersecucionAvenidaYParque)
		{
			LimpiarEntidades();
			_gasolineraDetonada = false;
			_slowMoRejaHecho = false;
			_pickupVolcadaPorGranada = false;
			_volcaduraGranadaTimer = 0.0f;
			ActualizarHoraMision(17.42f, 0.0f, 1.0f);
			var rutaPick = RutaPickupActual;
			Vector2 p0Pick = rutaPick[0];
			Vector2 d0Pick = (rutaPick[1] - rutaPick[0]).Normalized();
			float y0Pick = _mundo.ObtenerAlturaSuelo(p0Pick.X, p0Pick.Y) + 0.12f;
			_pickupLibre = new PickupTorretaM2();
			AddChild(_pickupLibre);
			_pickupLibre.Inicializar(_mundo, _mundo.Gestor, _mundo.Combate, new Vector3(p0Pick.X, y0Pick, p0Pick.Y), Mathf.Atan2(-d0Pick.X, -d0Pick.Y));
			_pickupLibre.ConduccionAutomatica = true;
			_pickupLibre.ConfigurarRutaAutopiloto(rutaPick);
			_pickupLibre.EstablecerLucesEncendidas(false);
			_pickupLibre.CallbackImpactoBalaMision = OnBalaPickupM2Impacto;
			_minivan = CrearVehiculoRiel("MinivanObjetivo", "res://assets/models/vehicles/car_minivan.glb", ColorMinivanCarmesi, rutaPick, 34.0f, conAnclaTolva: false, conTiradores: true);
			IniciarFase2_Persecucion();
		}
		else
		{
			IniciarFase1_TorreCentral(elegirNuevaRuta: true);
		}
	}

	public override void _Process(double delta)
	{
		if (_mundo == null || _jugador == null || FaseActual == FaseMision.Inactiva || FaseActual == FaseMision.Completada)
			return;

		// Pausar la lógica de fases mientras está abierto el panel de Victoria o Misión Fallida
		if (_fx != null && _fx.PanelResultadoVisible)
			return;

		float dt = (float)delta;
		_faseTimer += dt;

		if (_jugador.EstaMuerto)
		{
			_fx?.MostrarFallo("Fuiste abatido en acción. Reintenta desde el último checkpoint.");
			return;
		}

		switch (FaseActual)
		{
			case FaseMision.Fase1_InicioTorre:
				UpdateFase1(dt);
				break;
			case FaseMision.Fase2_PersecucionAvenidaYParque:
				UpdateFase2(dt);
				break;
			case FaseMision.Fase2B_CinematicaCauchoYVolcadura:
				UpdateFase2B_CinematicaCaucho(dt);
				break;
			case FaseMision.Fase3_ChoqueYDesmayo:
				UpdateFase3(dt);
				break;
			case FaseMision.Fase4_RadarYMiniTanque:
				UpdateFase4(dt);
				break;
			case FaseMision.Fase5_EmboscadaT72YVolcadura:
				UpdateFase5(dt);
				break;
			case FaseMision.Fase6_PersecucionMoto:
				UpdateFase6(dt);
				break;
			case FaseMision.Fase7_CallejonYRpg:
				UpdateFase7(dt);
				break;
		}
	}

	private void UpdateFase1(float dt)
	{
		if (_pickupLibre == null) return;
		ActualizarHoraMision(Mathf.Lerp(17.30f, 17.44f, Mathf.Clamp(_faseTimer / 35.0f, 0.0f, 1.0f)), dt, 0.08f);

		if (_briefingActivo)
		{
			_briefingTimer += dt;
			if (_pantallaBriefing3D != null && IsInstanceValid(_pantallaBriefing3D))
			{
				float u = Mathf.Clamp(_briefingTimer / 0.28f, 0.0f, 1.0f);
				float sy = Mathf.Lerp(0.05f, 1.0f, u * u * (3.0f - 2.0f * u));
				_pantallaBriefing3D.Scale = new Vector3(1.0f, sy, 1.0f);
			}
			float tVid = (_fx != null && _fx.TiempoActualBriefing >= 0.0f) ? _fx.TiempoActualBriefing : _briefingTimer;
			_videoBriefing?.ActualizarTiempo(tVid, _briefingDuracion);

			bool audioTermino = _briefingTimer > 1.2f && (_fx == null || !_fx.EstaReproduciendoBriefing);
			if (audioTermino || _briefingTimer >= _briefingDuracion || _jugador.GlobalPosition.DistanceTo(_posInicioTorre) > 7.5f)
			{
				_fx?.DetenerBriefing();
				DestruirPantallaBriefingInmediato();
				ActivarFlechasGuiaPickup(desdeAfuera: false, reproducirVozCopiado: true);
			}
		}
		else if (_flechasActivas)
		{
			for (int i = 0; i < _flechasCamino.Count; i++)
			{
				var ch = _flechasCamino[i];
				if (ch == null || !IsInstanceValid(ch)) continue;
				float pulse = 0.82f + 0.36f * Mathf.Max(0.0f, Mathf.Sin(_faseTimer * 7.5f - i * 0.85f));
				ch.Scale = new Vector3(pulse, 1.0f, pulse);
			}
			if (_flechaVehiculoFlotante != null && IsInstanceValid(_flechaVehiculoFlotante))
			{
				Vector3 bp = _pickupLibre.GlobalPosition;
				_flechaVehiculoFlotante.GlobalPosition = new Vector3(bp.X, bp.Y + 3.45f + 0.35f * Mathf.Sin(_faseTimer * 4.6f), bp.Z);
				_flechaVehiculoFlotante.RotateY(dt * 1.9f);
			}
		}

		float dist = _jugador.GlobalPosition.DistanceTo(_pickupLibre.GlobalPosition);
		if (dist <= 6.2f)
		{
			IniciarFase2_Persecucion();
		}
	}

	private void SoltarGranadaMinivan(float latCarrilObjetivo)
	{
		if (_minivan == null || _pickupLibre == null || _granadasActivas.Count > 0) return;

		float distObjetivo = Mathf.Clamp(_minivan.DistRecorrida - 2.0f, 10.0f, _minivan.LongitudTotal - 45.0f);
		float latObj = Mathf.Clamp(latCarrilObjetivo, -2.25f, 2.25f);
		MuestrearPolilinea(_minivan.Ruta, distObjetivo, out Vector2 p2, out Vector2 d2);
		Vector2 perp = new Vector2(-d2.Y, d2.X);
		Vector2 pDrop = p2 + perp * latObj;
		float sueloY = _mundo != null ? _mundo.ObtenerAlturaSuelo(pDrop.X, pDrop.Y) : 9.0f;

		var raiz = new Node3D { Name = "GranadaMinivan" };
		AddChild(raiz);
		Vector3 iniPos = _minivan.Raiz.GlobalPosition + Vector3.Up * 1.15f;
		Vector3 sueloPos = new Vector3(pDrop.X, sueloY + 0.14f, pDrop.Y);
		raiz.GlobalPosition = iniPos;

		raiz.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.24f, Height = 0.42f, RadialSegments = 8, Rings = 5 },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.29f, 0.18f), Roughness = 0.65f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		var led = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.11f, Height = 0.22f, RadialSegments = 6, Rings = 4 },
			Position = new Vector3(0.0f, 0.26f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.16f, 0.10f),
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		raiz.AddChild(led);

		var anillo = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.85f, BottomRadius = 1.85f, Height = 0.05f, RadialSegments = 18 },
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(1.0f, 0.18f, 0.10f, 0.36f),
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		raiz.AddChild(anillo);

		var colBody = new StaticBody3D { Name = "GranadaMinivan_Hit", CollisionLayer = 4, CollisionMask = 0 };
		colBody.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 1.45f } });
		raiz.AddChild(colBody);

		_granadasActivas.Add(new GranadaMinivan
		{
			Raiz = raiz,
			Led = led,
			AnilloPeligro = anillo,
			Collider = colBody,
			InicioPos = iniPos,
			SueloPos = sueloPos,
			TiempoAterrizaje = 0.70f,
			DistObjetivoRuta = distObjetivo,
			OffsetLateral = latObj,
		});

		float sepPick = _pickupLibre.GlobalPosition.DistanceTo(sueloPos);
		TelemetriaLive.Info("MISION", $"GRANADA_DROP | idx={_idxPlanGranada}/{_planGranadas.Count} drop=({sueloPos.X:F1},{sueloPos.Z:F1}) pickup=({_pickupLibre.GlobalPosition.X:F1},{_pickupLibre.GlobalPosition.Z:F1}) dist={sepPick:F1}m latObj={latObj:F2}");

		if (!_radioGranadaHecha)
		{
			_radioGranadaHecha = true;
			_fx?.ReproducirRadio("radio_14_granada.wav", "PILOTO PICKUP", "¡Cuidado, soltaron una granada! ¡Esquívala rápido o nos voltean!", prioritario: true);
		}
		_fx?.MostrarAlertaPeligro(_esMovil
			? "⚠ ¡GRANADA! ¡DISPÁRALE CON LA M2 .50 — PILOTO ESQUIVANDO!"
			: "⚠ ¡GRANADA EN LA VÍA! ¡DISPÁRALE CON LA M2 .50 — PILOTO ESQUIVANDO!", true);
	}

	private void DetonarGranadaMinivan(GranadaMinivan g, Vector3 pos, bool forzarVuelco, bool disparadaPorJugador)
	{
		if (g == null || g.Detonada) return;
		g.Detonada = true;
		if (g.Raiz != null && IsInstanceValid(g.Raiz)) g.Raiz.QueueFree();
		_granadasActivas.Remove(g);
		_fx?.MostrarAlertaPeligro("", false);

		_mundo.Gestor?.DetonarExplosion(pos + Vector3.Up * 0.45f, 5.2f, 0.0f, 0.0f);
		_mundo.Gestor?.CrearPuffVfx(pos + Vector3.Up * 0.7f, Vector3.Up * 3.0f, 0.75f, 2.8f, 1.3f, new Color(1.0f, 0.56f, 0.16f, 0.92f), true);

		if (forzarVuelco && _pickupLibre != null && !_pickupVolcadaPorGranada)
		{
			TelemetriaLive.Info("MISION", $"GRANADA_VUELCO | pos=({pos.X:F1},{pos.Z:F1}) pickup=({_pickupLibre.GlobalPosition.X:F1},{_pickupLibre.GlobalPosition.Z:F1})");
			_pickupVolcadaPorGranada = true;
			_volcaduraGranadaTimer = 0.0f;
			_fx?.ActualizarHudPickup(default);
			_motivoVolcaduraPickup = _esMovil
				? "Una granada de la minivan volcó la pickup.\nEsquívala libremente o destrúyela con la M2 .50."
				: "Una granada de la minivan volcó la pickup.\nEsquívala libremente con [A / D] o destrúyela con la M2 .50.";
			_fx?.ActivarCamaraLenta(0.28f, 1.35f, 0.08f, 0.35f);
			_fx?.ActivarTraumaChoque(3.2f, conDesmayo: false);
			_pickupLibre.IniciarVolcaduraPorGranada(pos, null);
			_fx?.EstablecerObjetivo("¡Pickup volcada! Los fugitivos escaparon...");
			_fx?.EstablecerMarcador3D(null, "", Colors.White);
		}
		else if (disparadaPorJugador)
		{
			TelemetriaLive.Info("MISION", $"GRANADA_DISPARADA | pos=({pos.X:F1},{pos.Z:F1})");
			_pickupGranadasDestruidas++;
			int ptsG = _fx?.SumarPuntos(250, "GRANADA DESTRUIDA EN VUELO", new Color(0.44f, 1.0f, 0.74f)) ?? 250;
			_fx?.NotificarImpactoPickupHud(ptsG, esGranada: true);
			_fx?.NotificarEventoPickupHud("💥", "GRANADA DESTRUIDA EN VUELO", ptsG, new Color(0.44f, 1.0f, 0.74f));
			_mundo.Combate?.MostrarAlerta($"¡GRANADA NEUTRALIZADA! (+{ptsG} pts)", 1.5f);
		}
		else
		{
			TelemetriaLive.Info("MISION", $"GRANADA_ESQUIVADA | pos=({pos.X:F1},{pos.Z:F1})");
			_pickupGranadasEsquivadas++;
			int ptsE = _fx?.SumarPuntos(150, "GRANADA ESQUIVADA", new Color(0.42f, 0.96f, 1.0f)) ?? 150;
			_fx?.NotificarEventoPickupHud("⚡", "GRANADA ESQUIVADA", ptsE, new Color(0.42f, 0.96f, 1.0f));
		}
	}

	private void UpdateGranadasMinivan(float dt)
	{
		if (_pickupLibre == null || !IsInstanceValid(_pickupLibre)) return;
		for (int i = _granadasActivas.Count - 1; i >= 0; i--)
		{
			var g = _granadasActivas[i];
			if (g.Detonada || g.Raiz == null || !IsInstanceValid(g.Raiz))
			{
				_granadasActivas.RemoveAt(i);
				continue;
			}
			g.Edad += dt;
			bool blinkOn = Mathf.Sin(g.Edad * 24.0f) > 0.0f;
			if (g.Led != null) g.Led.Visible = blinkOn;

			if (!g.Aterrizo)
			{
				float u = Mathf.Clamp(g.Edad / g.TiempoAterrizaje, 0.0f, 1.0f);
				Vector3 p = g.InicioPos.Lerp(g.SueloPos, u);
				p.Y += Mathf.Sin(u * Mathf.Pi) * 2.20f;
				g.Raiz.GlobalPosition = p;
				if (u >= 1.0f)
				{
					g.Aterrizo = true;
					g.Raiz.GlobalPosition = g.SueloPos;
					if (g.AnilloPeligro != null) g.AnilloPeligro.Visible = true;
				}
			}
			else if (g.AnilloPeligro != null)
			{
				float sc = 0.88f + 0.16f * Mathf.Sin(g.Edad * 14.0f);
				g.AnilloPeligro.Scale = new Vector3(sc, 1.0f, sc);
			}

			Vector3 pGran = g.Raiz.GlobalPosition;
			Vector3 pPick = _pickupLibre.GlobalPosition;
			float dist3D = pGran.DistanceTo(pPick);

			_fx?.EstablecerMarcador3D(pGran + Vector3.Up * 0.9f, "⚠ GRANADA", new Color(1.0f, 0.25f, 0.10f));

			if (g.Aterrizo && dist3D <= 3.60f)
			{
				if (_pickupLibre.ConduccionAutomatica)
				{
					TelemetriaLive.Info("MISION", $"GRANADA_ESQUIVADA_PILOTO | pos=({pGran.X:F1},{pGran.Z:F1}) dist={dist3D:F2}m");
					DetonarGranadaMinivan(g, pGran, forzarVuelco: false, disparadaPorJugador: false);
					_jugador?.AplicarSacudida(0.35f);
					_mundo.Combate?.MostrarAlerta("⚡ ¡ESQUIVA PERFECTA DEL PILOTO!", 1.4f);
				}
				else if (dist3D <= 1.85f)
				{
					DetonarGranadaMinivan(g, pGran, forzarVuelco: true, disparadaPorJugador: false);
				}
				else if (dist3D <= 3.05f)
				{
					TelemetriaLive.Info("MISION", $"GRANADA_ROCE | pos=({pGran.X:F1},{pGran.Z:F1}) dist={dist3D:F2}m");
					DetonarGranadaMinivan(g, pGran, forzarVuelco: false, disparadaPorJugador: false);
					_mundo.Combate?.MostrarAlerta("⚠ ¡CASI TE DA LA GRANADA!", 1.4f);
				}
				return;
			}
			if (g.Edad >= 3.6f)
			{
				DetonarGranadaMinivan(g, pGran, forzarVuelco: false, disparadaPorJugador: false);
			}
		}
	}

	private void UpdateFase2(float dt)
	{
		if (_pickupLibre == null || !IsInstanceValid(_pickupLibre) || _minivan == null) return;

		if (_pickupVolcadaPorGranada)
		{
			_volcaduraGranadaTimer += dt;
			_minivan.DistRecorrida = Mathf.Min(_minivan.LongitudTotal, _minivan.DistRecorrida + 32.0f * dt);
			PosicionarVehiculoRiel(_minivan, dt, conInclinacion: true);
			if (_volcaduraGranadaTimer >= 2.4f)
			{
				LimpiarGranadas();
				_fx?.MostrarFallo(string.IsNullOrEmpty(_motivoVolcaduraPickup)
					? "La pickup quedó inutilizada y los enemigos escaparon."
					: _motivoVolcaduraPickup);
			}
			return;
		}

		Vector3 posPick = _pickupLibre.GlobalPosition;
		Vector3 posMini = _minivan.Raiz.GlobalPosition;
		float dist3D = posPick.DistanceTo(posMini);

		// Progresión cinematográfica del atardecer (17.42 -> 17.92)
		float fracRuta = Mathf.Clamp(_minivan.DistRecorrida / Mathf.Max(1.0f, _minivan.LongitudTotal), 0.0f, 1.0f);
		ActualizarHoraMision(Mathf.Lerp(17.42f, 17.92f, fracRuta), dt, 0.35f);

		// Rubber-banding adaptativo ligeramente más rápido y frenético (pero 100% controlable en FPS y reacción humana)
		_minivan.DesplazamientoLateralObj = _minivan.DistRecorrida < _minivan.LongitudTotal - 35.0f
			? Mathf.Sin(_faseTimer * 1.60f) * 1.80f
			: 0.0f;
		float vMinivanObj = dist3D < 18.0f ? 32.5f : (dist3D > 45.0f ? 20.5f : 27.5f);
		_minivan.Velocidad = Mathf.Lerp(_minivan.Velocidad, vMinivanObj, dt * 2.6f);
		_minivan.DistRecorrida = Mathf.Min(_minivan.LongitudTotal, _minivan.DistRecorrida + _minivan.Velocidad * dt);
		PosicionarVehiculoRiel(_minivan, dt, conInclinacion: true);
		if (_minivan.FinRuta) _tiempoMinivanEnMeta += dt;
		else _tiempoMinivanEnMeta = 0.0f;

		// Alimentar estado táctico en vivo al piloto automático de la Pickup
		GranadaMinivan gAct = _granadasActivas.Count > 0 ? _granadasActivas[0] : null;
		_pickupLibre.ActualizarObjetivoAutopiloto(
			posMini,
			_minivan.DistRecorrida,
			_minivan.LongitudTotal,
			_minivan.FinRuta,
			gAct != null ? gAct.SueloPos : (Vector3?)null,
			gAct != null ? gAct.OffsetLateral : (float?)null,
			gAct != null ? gAct.DistObjetivoRuta : (float?)null);

		// Humo/chispas progresivas por impactos de bala en la Minivan
		ActualizarHumoDanoVehiculo(_minivan, dt);

		// Derrumbes / caídas 100% aleatorias durante la persecución (nunca los mismos objetos!)
		ActualizarDerrumbesAleatorios(posMini, dt);

		// En el parque, la Minivan rompe cercas y mobiliario delante suyo; ya NO tumba siempre el mismo poste de Av. Bolívar
		if (posMini.X >= 200.0f && posMini.X <= 620.0f && posMini.Z >= -240.0f && posMini.Z <= 260.0f)
		{
			_mundo.ParqueSantos?.DestruirObstaculosEnRuta(posMini, -_minivan.Raiz.GlobalTransform.Basis.Z, 5.5f);
		}

		// Radio INTELIGENTE sincronizada con la acción: si la pickup se frena, se traba o se queda muy atrás, el piloto/mando reacciona!
		if (_cooldownRadioInteligente > 0.0f) _cooldownRadioInteligente -= dt;
		if (_pickupLibre.EstaLentaOAtascada && _faseTimer > 4.0f) _tiempoPickupLenta += dt;
		else _tiempoPickupLenta = Mathf.Max(0.0f, _tiempoPickupLenta - dt * 1.8f);
		if (dist3D > 56.0f && _faseTimer > 5.0f) _tiempoPickupLejos += dt;
		else _tiempoPickupLejos = Mathf.Max(0.0f, _tiempoPickupLejos - dt * 1.5f);

		if (_cooldownRadioInteligente <= 0.0f && (_fx == null || (!_fx.EnCamaraLenta && !_fx.EnTrauma)))
		{
			if (_tiempoPickupLenta >= 1.8f)
			{
				_tiempoPickupLenta = 0.0f;
				_cooldownRadioInteligente = 12.5f;
				_contadorAvisoTrancado++;
				if ((_contadorAvisoTrancado & 1) == 1)
					_fx?.ReproducirRadio("radio_21_trancado_1.wav", "PILOTO PICKUP", "¡Ey! ¿Qué pasa, por qué no avanzas?! ¡Se te va la minivan, acelera!", prioritario: true);
				else
					_fx?.ReproducirRadio("radio_22_trancado_2.wav", "MANDO ALFA", "¡Te están trancando el paso! ¡Pásales por encima, no frenes por nada!", prioritario: true);
			}
			else if (_tiempoPickupLejos >= 2.8f)
			{
				_tiempoPickupLejos = 0.0f;
				_cooldownRadioInteligente = 14.0f;
				_fx?.ReproducirRadio("radio_23_lejos_minivan.wav", "PILOTO PICKUP", "¡Nos estamos quedando atrás! ¡Pisa a fondo y no dejes de disparar!");
			}
		}

		// Explosión de la Bomba de Gasolina: sincronizada en TODA ruta que pase frente a la E/S (en cualquier dirección!)
		if ((_rutaActiva?.TieneGasolinera ?? true) && !_gasolineraDetonada && dist3D < 85.0f &&
			(posMini.DistanceTo(PosGasolinera) <= 62.0f || posPick.DistanceTo(PosGasolinera) <= 62.0f))
		{
			_gasolineraDetonada = true;
			_fx?.ReproducirRadio("radio_03_gasolinera.wav", "PILOTO PICKUP", "¡Cuidado, están pasando por la bomba de gasolina! ¡Va a explotar todo!");
			_mundo.Ambientacion?.AplicarExplosionAEstaciones(PosGasolinera, 34.0f, 950.0f, _mundo.Gestor);
			int ptsGas = _fx?.SumarPuntos(200, "BOMBA DE GASOLINA DETONADA", new Color(1.0f, 0.90f, 0.36f)) ?? 200;
			_fx?.NotificarEventoPickupHud("🔥", "GASOLINERA DETONADA", ptsGas, new Color(1.0f, 0.90f, 0.36f));
		}

		// Ruptura de reja del Parque Santos Michelena + CÁMARA LENTA #1 (funciona entrando por Sur o Norte en rutas del parque!)
		if ((_rutaActiva?.TieneParque ?? false) && !_slowMoRejaHecho && dist3D < 75.0f &&
			((posMini.X >= 220.0f && posMini.X <= 540.0f && posMini.Z >= -215.0f && posMini.Z <= 235.0f) ||
			 (posPick.X >= 220.0f && posPick.X <= 540.0f && posPick.Z >= -215.0f && posPick.Z <= 235.0f)))
		{
			_slowMoRejaHecho = true;
			_fx?.ReproducirRadio("radio_04_parque.wav", "MANDO ALFA", "¡Se metieron directo al Parque Santos Michelena! ¡Atraviesa la reja, no los pierdas!");
			_fx?.ActivarCamaraLenta(0.28f, 1.45f, 0.12f, 0.35f);
			int ptsReja = _fx?.SumarPuntos(200, "REJA DEL PARQUE ATRAVESADA", new Color(0.45f, 1.0f, 0.78f)) ?? 200;
			_fx?.NotificarEventoPickupHud("⚡", "REJA PARQUE ATRAVESADA", ptsReja, new Color(0.45f, 1.0f, 0.78f));
		}

		// Radio intermedia sincronizada según la ruta (Parque extendido vs Avenidas largas de Maracay)
		if (!_radioParqueProfundoHecha && dist3D < 70.0f)
		{
			if ((_rutaActiva?.TieneParque ?? false) && _slowMoRejaHecho && fracRuta >= 0.62f)
			{
				_radioParqueProfundoHecha = true;
				_fx?.ReproducirRadio("radio_25_parque_profundo.wav", "MANDO ALFA", "¡Siguen zigzagueando por dentro del parque! ¡No sueltes esa punto cincuenta!");
			}
			else if (!(_rutaActiva?.TieneParque ?? false) && fracRuta >= 0.48f)
			{
				_radioParqueProfundoHecha = true;
				_fx?.ReproducirRadio("radio_29_ciudad_alerta.wav", "MANDO ALFA", "¡Siguen a toda velocidad por la avenida principal! ¡Mantén la punto cincuenta encima de esa minivan!");
			}
		}

		// Granadas 100% aleatorias por zonas seguras (solo si el jugador está a <= 65m)
		if (_idxPlanGranada < _planGranadas.Count && _granadasActivas.Count == 0 && dist3D <= 65.0f &&
			(_fx == null || (!_fx.EnCamaraLenta && !_fx.EnTrauma)))
		{
			var nextG = _planGranadas[_idxPlanGranada];
			if (_minivan.DistRecorrida >= nextG.DistRuta)
			{
				_idxPlanGranada++;
				SoltarGranadaMinivan(nextG.CarrilLat);
			}
		}
		UpdateGranadasMinivan(dt);
		if (_pickupVolcadaPorGranada) return;

		// Fuego de respuesta de la Minivan + roce en cámara lenta
		_cooldownRoceBala -= dt;
		_acumDisparoMinivan += dt;
		if (_acumDisparoMinivan >= 0.72f && dist3D <= 75.0f)
		{
			_acumDisparoMinivan = 0.0f;
			Vector3 ori = posMini + Vector3.Up * 1.55f;
			if (_cooldownRoceBala <= 0.0f && _granadasActivas.Count == 0 && _fx != null && !_fx.EnCamaraLenta && !_fx.EnTrauma)
			{
				_cooldownRoceBala = (float)GD.RandRange(11.0, 15.0);
				_fx.ActivarRoceBalaCamaraLenta(this, ori, _pickupLibre, AvatarCatalog.PerfilActual?.AvatarId ?? 0);
				_pickupRocesSobrevividos++;
				int ptsRoce = _fx.SumarPuntos(100, "ROCE DE BALA SOBREVIVIDO", new Color(1.0f, 0.62f, 0.78f));
				_fx.NotificarEventoPickupHud("💨", "ROCE DE BALA SOBREVIVIDO", ptsRoce, new Color(1.0f, 0.62f, 0.78f));
			}
			else
			{
				Vector3 dst = posPick + Vector3.Up * 1.35f + new Vector3((float)GD.RandRange(-1.1, 1.1), (float)GD.RandRange(-0.3, 0.5), (float)GD.RandRange(-1.1, 1.1));
				_mundo.Combate?.CrearTrazadora(ori, dst, esEnemiga: true);
			}
		}

		// Racha de impactos M2 .50 y telemetría animada en vivo del HUD del tramo Pickup/Minivan (60 FPS)
		if (_pickupTimerRacha > 0.0f)
		{
			_pickupTimerRacha -= dt;
			if (_pickupTimerRacha <= 0.0f) _pickupRachaImpactos = 0;
		}
		_fx?.ActualizarHudPickup(new EfectosCinematicosMision.TelemetriaPickupHud
		{
			Activo = true,
			FracProgresoRuta = fracRuta,
			DistanciaMinivanM = dist3D,
			VelocidadKmh = Mathf.Abs(_pickupLibre.VelocidadActual) * 3.6f,
			FracIntegridadVan = Mathf.Clamp(_minivan.Salud / 420.0f, 0.05f, 1.0f),
			GranadaActiva = _granadasActivas.Count > 0,
			EsquivandoGranada = _pickupLibre.EsquivandoGranada,
			ImpactosTotales = _pickupImpactosM2,
			RachaImpactos = _pickupRachaImpactos,
			GranadasEsquivadas = _pickupGranadasEsquivadas,
			GranadasDestruidas = _pickupGranadasDestruidas,
			RocesSobrevividos = _pickupRocesSobrevividos,
			DisparosTotales = _pickupLibre.DisparosRealizados,
			CalorCanon = _pickupLibre.CalorCanonVisual,
		});

		// GPS 3D siempre guiando sobre la polilínea verificada de calles (jamás abandona ni atraviesa paredes)
		_rutaMision3D?.EstablecerObjetivo(posMini, esAliado: false);
		if (_granadasActivas.Count == 0)
		{
			_fx?.EstablecerMarcador3D(posMini + Vector3.Up * 2.4f, "MINIVAN", new Color(1.0f, 0.22f, 0.18f));
		}
		ActualizarRadarMision(false, posMini, "MINIVAN", new Color(1.0f, 0.22f, 0.18f), null, "");

		if ((_minivan.DistRecorrida >= _minivan.LongitudTotal - 52.0f && dist3D <= 64.0f) ||
			(_minivan.FinRuta && (dist3D <= 72.0f || _tiempoMinivanEnMeta >= 3.2f)))
		{
			IniciarFase2B_CinematicaCauchoYVolcadura();
		}
	}

	private void UpdateFase3(float dt)
	{
		ActualizarHoraMision(18.04f, dt, 0.06f);
		if (_fx != null && _fx.DesmayoEnNegro && (_jugador.EnTolvaPickup || _jugador.EnPickupTorreta))
		{
			// Mientras estás inconsciente, los NPCs huyen en el SUV por la zona residencial y aparece el Minitanque Puma
			var rutaSuv = RutaSuvActual;
			_mundo.Vehiculos?.ConfigurarCorredorMisionLibre(rutaSuv, 14.0f);
			Vector2 pDesp2 = _rutaActiva != null ? _rutaActiva.PosDespertar : new Vector2(326.0f, -304.0f);
			Vector3 posDesp = new Vector3(pDesp2.X, _mundo.ObtenerAlturaSuelo(pDesp2.X, pDesp2.Y) + 0.02f, pDesp2.Y);
			if (_jugador.EnPickupTorreta) _jugador.SalirDePickupTorreta(posDesp);
			else _jugador.DesmontarDeTolvaPickup(posDesp);
			_jugador.EstablecerManosDesnudasMision();
			_suvFugitivo = CrearVehiculoRiel("SuvFugitivo", "res://assets/models/vehicles/car_suv.glb", new Color(0.08f, 0.09f, 0.11f), rutaSuv, 0.0f, conAnclaTolva: false, conTiradores: true);

			Vector2 pPuma2 = _rutaActiva != null ? _rutaActiva.PosPuma : new Vector2(314.0f, -313.0f);
			float yawPuma = _rutaActiva != null ? _rutaActiva.YawPuma : Mathf.Pi * 0.5f;
			Vector3 posPuma = new Vector3(pPuma2.X, _mundo.ObtenerAlturaSuelo(pPuma2.X, pPuma2.Y) + 0.15f, pPuma2.Y);
			_puma = new MiniTanquePuma();
			AddChild(_puma);
			_puma.Inicializar(_mundo, _mundo.Gestor, _mundo.Combate, posPuma, yawPuma);
			_puma.CallbackImpactoBalaMision = OnBalaPumaImpacto;
			_puma.ProveedorObjetivoAutoFire = SeleccionarObjetivoAutoFirePuma;
		}
		if (_suvFugitivo != null && IsInstanceValid(_suvFugitivo.Raiz))
		{
			// El SUV escapa a toda velocidad mientras pierdes el sentido
			_suvFugitivo.DistRecorrida = Mathf.Min(160.0f, _suvFugitivo.DistRecorrida + 26.0f * dt);
			PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
		}
		if (_faseTimer >= 5.2f)
		{
			IniciarFase4_RadarYMiniTanque(desdeCheckpoint: false);
		}
	}

	/// <summary>
	/// Vigila si el jugador tomó una calle equivocada o va en sentido contrario al objetivo:
	/// muestra aviso visual inmediato y hace que el operador de radio le corrija el rumbo de forma inteligente!
	/// </summary>
	private void ActualizarNarradorDesvioRuta(float dt, bool permitirAlertaBanner)
	{
		if (_rutaMision3D == null) return;
		if (_cooldownRadioDesvio > 0.0f) _cooldownRadioDesvio -= dt;

		bool desviado = _rutaMision3D.RutaActiva && (_rutaMision3D.JugadorEnSentidoContrario || _rutaMision3D.JugadorFueraDeRuta);
		if (desviado)
		{
			_tiempoDesvioRuta += dt;
			if (permitirAlertaBanner && !_alertaAplastarMotoActiva && _carrosAdrenalina.Count == 0 && _tiempoDesvioRuta >= 0.45f)
			{
				_alertaDesvioActiva = true;
				string msgBanner = _rutaMision3D.JugadorEnSentidoContrario
					? "↶ ¡SENTIDO CONTRARIO! DA LA VUELTA Y SIGUE LAS FLECHAS DEL ASFALTO"
					: "↪ ¡TE DESVIASTE DE LA RUTA! SIGUE LAS FLECHAS PARA RETOMAR EL CAMINO";
				_fx?.MostrarAlertaPeligro(msgBanner, true);
			}
			if (_tiempoDesvioRuta >= 2.1f && _cooldownRadioDesvio <= 0.0f && (_fx == null || (!_fx.EnCamaraLenta && !_fx.EnTrauma)))
			{
				_cooldownRadioDesvio = 15.5f;
				_contadorRadioDesvio++;
				if ((_contadorRadioDesvio & 1) == 1)
				{
					_fx?.ReproducirRadio("radio_33_ruta_equivocada_1.wav", "MANDO ALFA",
						"¡Ey, te desviaste de la ruta! ¡Da la vuelta ahora y sigue las flechas luminosas en el asfalto!", prioritario: true);
				}
				else
				{
					_fx?.ReproducirRadio("radio_34_ruta_equivocada_2.wav", "PILOTO ALFA",
						"¡Vas en sentido contrario, soldado! ¡Corrige el rumbo ya, el objetivo se te está alejando!", prioritario: true);
				}
			}
		}
		else
		{
			_tiempoDesvioRuta = Mathf.Max(0.0f, _tiempoDesvioRuta - dt * 2.5f);
			if (_alertaDesvioActiva)
			{
				_alertaDesvioActiva = false;
				if (!_alertaAplastarMotoActiva && _carrosAdrenalina.Count == 0)
					_fx?.MostrarAlertaPeligro("", false);
			}
		}
	}

	private void UpdateFase4(float dt)
	{
		if (_suvFugitivo == null) return;
		ActualizarHoraMision(18.18f, dt, 0.03f);

		if (_pumaVolcadoPorCamioneta)
		{
			_volcaduraCamionetaTimer += dt;
			_suvFugitivo.DistRecorrida = Mathf.Min(_suvFugitivo.LongitudTotal, _suvFugitivo.DistRecorrida + 24.0f * dt);
			PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
			if (_volcaduraCamionetaTimer >= 2.35f)
			{
				LimpiarMotosHostilesPuma();
				_fx?.MostrarFallo(_esMovil
					? "Una camioneta negra embistió y volcó tu minitanque Puma.\nEsquívalas a tiempo o deja que el autofire 30mm las destruya."
					: "Una camioneta negra embistió y volcó tu minitanque Puma.\nEsquívalas con [A / D] o deja que el autofire 30mm las destruya.");
			}
			return;
		}

		if (_radioDespertarPendiente)
		{
			_radioDespertarTimer -= dt;
			if (_radioDespertarTimer <= 0.0f)
			{
				_radioDespertarPendiente = false;
				_fx?.ReproducirRadio("radio_06_despertar_radar.wav", "MANDO ALFA", "¡Despierta, soldado! Se escaparon robando otro vehículo... Señal perdida, escaneando el radar.");
			}
		}

		if (!_radarReubicado && _faseTimer >= 5.6f)
		{
			_radarReubicado = true;
			_mundo.Gestor?.Audio?.ReproducirSonarPulso();
			_fx?.ReproducirRadio("radio_07_radar_ubicados.wav", "MANDO ALFA", "¡Los tengo en el radar! ¡Van por la zona residencial! ¡Aborda el minitanque Puma y sal tras ellos!");
			EstablecerObjetivoRuta(_esMovil
				? "Toca ARAÑA ↑ para abordar y persigue al SUV por el radar"
				: "Aborda el Tanque Araña [E] y persigue al SUV por el radar");
		}
		if (!_radioAbordarPumaHecha && !_jugador.EnMiniTanque && _faseTimer >= 10.5f)
		{
			_radioAbordarPumaHecha = true;
			_fx?.ReproducirRadio("radio_15_abordar_puma.wav", "MANDO ALFA", "¡Sigue las flechas luminosas en el pavimento hasta el minitanque Puma y súbete ya!");
		}

		// Persecución en SPz Puma extendida por más cuadras residenciales antes de la emboscada del T-72!
		float longSuv = Mathf.Max(900.0f, _suvFugitivo.LongitudTotal);
		float distMaxPuma = longSuv * 0.72f;
		float factorVelRuta = Mathf.Clamp(longSuv / 1500.0f, 1.0f, 1.32f);
		float distPumaSuv = _jugador.GlobalPosition.DistanceTo(_suvFugitivo.Raiz.GlobalPosition);
		float vSuv = (distPumaSuv < 26.0f ? 24.0f : (distPumaSuv > 72.0f ? 13.0f : 18.5f)) * factorVelRuta;
		_suvFugitivo.Velocidad = Mathf.Lerp(_suvFugitivo.Velocidad, vSuv, dt * 2.0f);
		_suvFugitivo.DistRecorrida = Mathf.Min(distMaxPuma, _suvFugitivo.DistRecorrida + _suvFugitivo.Velocidad * dt);
		PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
		float fracSuv = _suvFugitivo.DistRecorrida / longSuv;

		if (_jugador.EnMiniTanque)
		{
			ActualizarHumoDanoVehiculo(_suvFugitivo, dt);
			ActualizarDerrumbesAleatorios(_suvFugitivo.Raiz.GlobalPosition, dt);
			ActualizarMotosHostilesPuma(dt);
			if (!_evtPumaAbordadoLog)
			{
				_evtPumaAbordadoLog = true;
				TelemetriaLive.Info("MISION", $"PUMA_ABORDADO | ruta={_rutaActiva?.Codigo} | pos=({_jugador.GlobalPosition.X:F1},{_jugador.GlobalPosition.Z:F1})");
			}
			_tiempoConduciendoPuma += dt;
			EstablecerObjetivoRuta(_esMovil
				? "Conduce el Puma (Autofire 30mm activo) · Aplasta motos y esquiva camionetas negras"
				: "Conduce con [WASD] (Autofire 30mm activo) · Aplasta motos y esquiva camionetas negras");
			if (!_alertaAplastarMotoActiva)
			{
				_fx?.EstablecerMarcador3D(_suvFugitivo.Raiz.GlobalPosition + Vector3.Up * 2.5f, "SUV FUGITIVO", new Color(1.0f, 0.22f, 0.18f));
			}
			else
			{
				_fx?.EstablecerMarcador3D(null, "", Colors.White);
			}
			_rutaMision3D?.EstablecerObjetivo(_radarReubicado ? _suvFugitivo.Raiz.GlobalPosition : null, esAliado: false);
			if (_radarReubicado) ActualizarNarradorDesvioRuta(dt, permitirAlertaBanner: true);

			// Fuego de respuesta del SUV contra el blindaje del Puma (chispas y trazadoras)
			_acumDisparoSuv += dt;
			if (_acumDisparoSuv >= 1.1f && distPumaSuv <= 65.0f)
			{
				_acumDisparoSuv = 0.0f;
				Vector3 ori = _suvFugitivo.Raiz.GlobalPosition + Vector3.Up * 1.5f;
				Vector3 dst = _jugador.GlobalPosition + new Vector3((float)GD.RandRange(-1.2, 1.2), (float)GD.RandRange(-0.2, 0.8), (float)GD.RandRange(-1.2, 1.2));
				_mundo.Combate?.CrearTrazadora(ori, dst, esEnemiga: true);
				_mundo.Gestor?.CrearPuffVfx(dst, Vector3.Up * 1.2f, 0.18f, 0.65f, 0.16f, new Color(1.0f, 0.84f, 0.36f, 0.95f), true);
			}

			if (!_radioDir1Hecha && fracSuv >= 0.21f)
			{
				_radioDir1Hecha = true;
				_fx?.ReproducirRadio("radio_08_direccion_1.wav", "MANDO ALFA", "¡Va por allá! ¡Gira en la próxima avenida, los tienes cerca!");
			}
			if (!_radioPumaAv107Hecha && fracSuv >= 0.35f)
			{
				_radioPumaAv107Hecha = true;
				if (_rutaActiva?.EsRutaClasicaA ?? false)
					_fx?.ReproducirRadio("radio_16_puma_av107.wav", "MANDO ALFA", "¡Siguen escapando por la Avenida ciento siete! ¡Sigue la ruta en el suelo y usa el cañón de treinta milímetros!");
				else
					_fx?.ReproducirRadio("radio_26_zona_residencial.wav", "MANDO ALFA", "¡Se metieron de lleno en la zona residencial! ¡Cuidado en las esquinas y dale duro con el cañón de treinta milímetros!");
			}
			if (!_radioPumaAcercandoHecha && distPumaSuv <= 60.0f && fracSuv >= 0.28f)
			{
				_radioPumaAcercandoHecha = true;
				_fx?.ReproducirRadio("radio_17_puma_acercando.wav", "PILOTO ALFA", "¡Los tienes encima, a menos de sesenta metros! ¡No los dejes girar sin recibir fuego!");
			}
			if (!_radioDir2Hecha && fracSuv >= 0.45f)
			{
				_radioDir2Hecha = true;
				_fx?.ReproducirRadio("radio_09_direccion_2.wav", "PILOTO ALFA", "¡Por allá, por allá! ¡Siguen escapando por la calle principal, no sueltes el gatillo!");
			}
			if (!_t72Spawneado && (
				(_tiempoConduciendoPuma >= 46.0f && _suvFugitivo.DistRecorrida >= distMaxPuma * 0.90f) ||
				(_tiempoConduciendoPuma >= 62.0f && _suvFugitivo.DistRecorrida >= distMaxPuma * 0.68f) ||
				(_tiempoConduciendoPuma >= 26.0f && _suvFugitivo.DistRecorrida >= distMaxPuma - 2.5f && distPumaSuv <= 52.0f)))
			{
				IniciarFase5_EmboscadaT72();
			}
		}
		else if (_puma != null && IsInstanceValid(_puma))
		{
			_rutaMision3D?.EstablecerObjetivo(_puma.GlobalPosition, esAliado: true);
		}

		ActualizarRadarMision(
			perdida: !_radarReubicado,
			objPos: _radarReubicado ? _suvFugitivo.Raiz.GlobalPosition : null,
			objLbl: "SUV",
			objCol: new Color(1.0f, 0.22f, 0.18f),
			vehPos: (!_jugador.EnMiniTanque && _puma != null && IsInstanceValid(_puma)) ? _puma.GlobalPosition : null,
			vehLbl: "PUMA");
	}

	private void UpdateFase5(float dt)
	{
		ActualizarHoraMision(18.24f, dt, 0.04f);
		if (_suvFugitivo != null)
		{
			float capF5 = Mathf.Min(_suvFugitivo.LongitudTotal - 120.0f, _suvFugitivo.LongitudTotal * 0.72f);
			_suvFugitivo.DistRecorrida = Mathf.Min(capF5, _suvFugitivo.DistRecorrida + 13.0f * dt);
			PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
		}

		if (_t72Emboscada != null && IsInstanceValid(_t72Emboscada) && _puma != null && IsInstanceValid(_puma) && !_volcaduraIniciada)
		{
			// Hacer avanzar el T-72 directo contra el SPz Puma para el choque frontal/lateral
			Vector3 toPuma = _puma.GlobalPosition - _t72Emboscada.GlobalPosition;
			toPuma.Y = 0.0f;
			float d = toPuma.Length();
			if (d > 0.1f)
			{
				Vector3 dir = toPuma / d;
				_t72Emboscada.GlobalPosition += dir * (16.5f * dt);
				_t72Emboscada.Rotation = new Vector3(0.0f, Mathf.Atan2(-dir.X, -dir.Z), 0.0f);
			}

			if (d <= 9.2f || _faseTimer >= 4.0f)
			{
				_volcaduraIniciada = true;
				_fx?.ActivarCamaraLenta(0.24f, 2.2f, 0.10f, 0.40f);
				_mundo.Gestor?.Audio?.ReproducirAplastamientoTanque(_puma.GlobalPosition);
				Vector3 dirImp = toPuma.LengthSquared() > 0.01f ? toPuma.Normalized() : Vector3.Right;
				_puma.IniciarVolcaduraPorTanque(dirImp, () =>
				{
					_volcaduraTerminada = true;
					// Salida limpia sobre la calzada detrás del Puma volcado (0 colisiones con fachadas residenciales!)
					var rutaSuv = RutaSuvActual;
					float dPuma = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(_puma.GlobalPosition.X, _puma.GlobalPosition.Z));
					MuestrearPolilinea(rutaSuv, Mathf.Max(2.0f, dPuma - 4.5f), out Vector2 pSal2, out _);
					Vector3 posSalida = new Vector3(pSal2.X, _mundo.ObtenerAlturaSuelo(pSal2.X, pSal2.Y) + 0.18f, pSal2.Y);
					if (_jugador.EnMiniTanque) _jugador.SalirDeMiniTanque(posSalida);
					_fx?.ActivarTraumaChoque(4.6f, conDesmayo: false);
					IniciarFase6_PersecucionMoto();
				});
			}
		}

		ActualizarRadarMision(false, _suvFugitivo?.Raiz.GlobalPosition, "SUV", new Color(1.0f, 0.22f, 0.18f), null, "");
	}

	private void UpdateFase6(float dt)
	{
		if (_suvFugitivo == null) return;
		ActualizarHoraMision(18.32f, dt, 0.03f);
		var rutaSuv = RutaSuvActual;
		float longSuv = Mathf.Max(900.0f, _suvFugitivo.LongitudTotal);
		// El SUV se detiene al 84% de la ruta para montar la emboscada a pie dejando ~16% de vía libre para su fuga final!
		float distEmboscada = longSuv * 0.84f;
		float factorVelRuta = Mathf.Clamp(longSuv / 1450.0f, 1.0f, 1.38f);
		float dist = _jugador.GlobalPosition.DistanceTo(_suvFugitivo.Raiz.GlobalPosition);
		float vSuv = (dist < 24.0f ? 22.0f : (dist > 65.0f ? 10.5f : 16.5f)) * factorVelRuta;
		_suvFugitivo.Velocidad = Mathf.Lerp(_suvFugitivo.Velocidad, vSuv, dt * 2.0f);
		_suvFugitivo.DistRecorrida = Mathf.Min(distEmboscada, _suvFugitivo.DistRecorrida + _suvFugitivo.Velocidad * dt);
		PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
		float fracSuv = _suvFugitivo.DistRecorrida / longSuv;

		// Si la moto explota/se inutiliza, spawnear vehículo de relevo cerca en el asfalto inmediatamente!
		VerificarRelevoVehiculoFase6(dt);
		ActualizarNarradorDesvioRuta(dt, permitirAlertaBanner: true);

		// Calcular posición del jugador en la ruta para obstáculos de zona destruida + rampas de salto + stunt de 2 carros!
		float dJug = ProyectarDistanciaEnPolilinea(rutaSuv, new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z));
		MuestrearPolilinea(rutaSuv, dJug, out Vector2 pRutaJ, out Vector2 dRutaJ);
		Vector2 perpJ = new Vector2(-dRutaJ.Y, dRutaJ.X);
		float latJug = (new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z) - pRutaJ).Dot(perpJ);
		ActualizarStuntDosCarrosFase6(dt, dJug, latJug);
		ActualizarRampasYSaltosFase6(dt, dJug);

		bool enVehiculoFase6 = _jugador.EnMoto || _jugador.EnVehiculoUrbano;
		if (enVehiculoFase6)
		{
			ActualizarHumoDanoVehiculo(_suvFugitivo, dt);
			ActualizarDerrumbesAleatorios(_suvFugitivo.Raiz.GlobalPosition, dt);
			if (!_evtMotoAbordadaLog)
			{
				_evtMotoAbordadaLog = true;
				TelemetriaLive.Info("MISION", $"MOTO_ABORDADA | ruta={_rutaActiva?.Codigo} | pos=({_jugador.GlobalPosition.X:F1},{_jugador.GlobalPosition.Z:F1})");
			}
			EstablecerObjetivoRuta("¡Atraviesa la zona destruida persiguiendo al SUV!");
			_fx?.EstablecerMarcador3D(_suvFugitivo.Raiz.GlobalPosition + Vector3.Up * 2.4f, "SUV", new Color(1.0f, 0.22f, 0.18f));
			_rutaMision3D?.EstablecerObjetivo(_suvFugitivo.Raiz.GlobalPosition, esAliado: false);

			if (!_radioMotoAv106Hecha && fracSuv >= 0.72f)
			{
				_radioMotoAv106Hecha = true;
				if (_rutaActiva?.EsRutaClasicaA ?? false)
					_fx?.ReproducirRadio("radio_18_moto_av106.wav", "MANDO ALFA", "¡Acelera esa moto por la Avenida ciento seis! ¡Sigue las flechas del suelo, van girando hacia Calle Colón!");
				else
					_fx?.ReproducirRadio("radio_27_moto_laberinto.wav", "MANDO ALFA", "¡Acelera esa moto por las calles internas! ¡Sigue las flechas en el asfalto, ya los tienes encerrados!");
			}
		}
		else if (_motoPersecucion != null && IsInstanceValid(_motoPersecucion) && !_motoPersecucion.Destruida)
		{
			_rutaMision3D?.EstablecerObjetivo(_motoPersecucion.GlobalPosition, esAliado: true);
		}
		else
		{
			_rutaMision3D?.EstablecerObjetivo(_suvFugitivo.Raiz.GlobalPosition, esAliado: false);
		}

		ActualizarRadarMision(
			perdida: false,
			objPos: _suvFugitivo.Raiz.GlobalPosition,
			objLbl: "SUV",
			objCol: new Color(1.0f, 0.22f, 0.18f),
			vehPos: (!enVehiculoFase6 && _motoPersecucion != null && IsInstanceValid(_motoPersecucion) && !_motoPersecucion.Destruida) ? _motoPersecucion.GlobalPosition : null,
			vehLbl: "MOTO");

		// Al acercarse al punto de emboscada (~68m cuando el SUV ya llegó) iniciar Fase 7 (Emboscada a pie!)
		if (_suvFugitivo.DistRecorrida >= distEmboscada - 2.0f && dist <= 72.0f)
		{
			IniciarFase7_CallejonYRpg();
		}
	}

	private void ActualizarEscombrosFinales(float dt)
	{
		for (int i = _escombrosFinales.Count - 1; i >= 0; i--)
		{
			var e = _escombrosFinales[i];
			if (e?.Mesh == null || !IsInstanceValid(e.Mesh))
			{
				_escombrosFinales.RemoveAt(i);
				continue;
			}
			e.Edad += dt;
			if (e.Edad >= e.VidaMax)
			{
				e.Mesh.QueueFree();
				_escombrosFinales.RemoveAt(i);
				continue;
			}
			e.Vel.Y -= 17.5f * dt;
			Vector3 pos = e.Mesh.GlobalPosition + e.Vel * dt;
			float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) + 0.15f : 0.15f;
			if (pos.Y < ySuelo)
			{
				pos.Y = ySuelo;
				e.Vel.Y = Mathf.Abs(e.Vel.Y) * 0.36f;
				e.Vel.X *= 0.68f;
				e.Vel.Z *= 0.68f;
				e.RotVel *= 0.65f;
			}
			e.Mesh.GlobalPosition = pos;
			e.Mesh.Rotation += e.RotVel * dt;
			e.AcumHumo += dt;
			if (e.AcumHumo >= 0.14f && e.Edad < 2.2f)
			{
				e.AcumHumo = 0.0f;
				bool llama = e.Edad < 1.15f;
				_mundo.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.6f, 0.22f, 1.05f, 0.48f,
					llama ? new Color(1.0f, 0.50f, 0.10f, 0.90f) : new Color(0.18f, 0.18f, 0.20f, 0.72f), llama);
			}
		}
	}

	/// <summary>
	/// EXPLOSIÓN FINAL COLOSAL: desintegra por completo el vehículo objetivo en decenas de pedazos en llamas
	/// volando por el cielo + onda expansiva descomunal que destruye todo alrededor!
	/// </summary>
	private void DetonarExplosionFinalColosal(Vector3 ep)
	{
		LimpiarEscombrosFinales();
		// Ocultar por completo el SUV intacto para que NO quede parado entero tras explotar!
		if (_suvFugitivo?.Raiz != null && IsInstanceValid(_suvFugitivo.Raiz))
		{
			_suvFugitivo.Raiz.Visible = false;
			if (_suvFugitivo.ColliderHit != null && IsInstanceValid(_suvFugitivo.ColliderHit))
				_suvFugitivo.ColliderHit.QueueFree();
			_suvFugitivo.ColliderHit = null;
		}

		// 1. Cámara lenta cinematográfica + 3 explosiones colosales encadenadas que vuelan todo alrededor
		_fx?.ActivarCamaraLenta(0.20f, 2.5f, 0.08f, 0.48f);
		_mundo.Gestor?.DetonarExplosion(
			ep + Vector3.Up * 1.2f,
			radio: 24.0f,
			danoMax: 680.0f,
			fuerzaImpulso: 46.0f,
			origen: GestorDestruccion.OrigenExplosion.GasolineraColosal,
			danoEstructuralMax: 2150.0f);
		_mundo.Gestor?.DetonarExplosion(
			ep + new Vector3(2.8f, 1.5f, -2.2f),
			radio: 15.0f,
			danoMax: 420.0f,
			fuerzaImpulso: 34.0f,
			origen: GestorDestruccion.OrigenExplosion.Carro,
			silenciarAudio: true,
			danoEstructuralMax: 1450.0f);
		_mundo.Gestor?.DetonarExplosion(
			ep + new Vector3(-2.6f, 1.4f, 2.4f),
			radio: 15.0f,
			danoMax: 420.0f,
			fuerzaImpulso: 34.0f,
			origen: GestorDestruccion.OrigenExplosion.Carro,
			silenciarAudio: true,
			danoEstructuralMax: 1450.0f);

		// 2. Super bola de fuego central + hongo gigante de fuego y humo
		for (int k = 0; k < 10; k++)
		{
			Vector3 off = new Vector3((float)GD.RandRange(-2.5, 2.5), (float)GD.RandRange(0.4, 3.2), (float)GD.RandRange(-2.5, 2.5));
			_mundo.Gestor?.CrearPuffVfx(ep + off, Vector3.Up * (float)GD.RandRange(5.0, 12.0) + off * 1.6f,
				1.4f, (float)GD.RandRange(5.5, 11.5), (float)GD.RandRange(0.65, 1.35),
				(k % 2 == 0) ? new Color(1.0f, 0.64f, 0.14f, 0.98f) : new Color(1.0f, 0.94f, 0.54f, 0.98f), true);
		}

		// 3. Decenas de fragmentos del SUV volando en llamas por el cielo (4 cauchos, capó, techo, puertas, chasis y metralla ardiente!)
		var matCarbon = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.09f, 0.09f), Roughness = 0.85f, Metallic = 0.45f };
		var matArdiente = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.28f, 0.10f, 0.04f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.42f, 0.06f),
			EmissionEnergyMultiplier = 2.6f,
			Roughness = 0.65f,
		};
		var matCaucho = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.92f };
		int cantPiezas = _esMovil ? 18 : 28;
		for (int i = 0; i < cantPiezas; i++)
		{
			Mesh mPieza;
			StandardMaterial3D matP;
			if (i < 4)
			{
				// Los 4 cauchos del SUV saliendo disparados girando!
				mPieza = new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.24f, RadialSegments = 10 };
				matP = matCaucho;
			}
			else if (i < 10)
			{
				// Capó, puertas, techo y compuerta trasera
				mPieza = new BoxMesh { Size = new Vector3((float)GD.RandRange(0.75, 1.45), (float)GD.RandRange(0.08, 0.22), (float)GD.RandRange(0.75, 1.35)) };
				matP = (i % 2 == 0) ? matCarbon : matArdiente;
			}
			else
			{
				// Pedazos de metralla y chasis volando en todas direcciones
				mPieza = new BoxMesh { Size = new Vector3((float)GD.RandRange(0.22, 0.65), (float)GD.RandRange(0.14, 0.45), (float)GD.RandRange(0.22, 0.68)) };
				matP = (i % 3 == 0) ? matArdiente : matCarbon;
			}
			var mi = new MeshInstance3D
			{
				Mesh = mPieza,
				MaterialOverride = matP,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Position = ep + new Vector3((float)GD.RandRange(-1.2, 1.2), (float)GD.RandRange(0.5, 1.8), (float)GD.RandRange(-1.8, 1.8)),
			};
			AddChild(mi);
			float ang = (float)GD.RandRange(0.0, Mathf.Tau);
			float velH = (float)GD.RandRange(7.5, 22.0);
			float velY = (float)GD.RandRange(12.0, 29.0);
			_escombrosFinales.Add(new TrozoEscombroFinal
			{
				Mesh = mi,
				Vel = new Vector3(Mathf.Cos(ang) * velH, velY, Mathf.Sin(ang) * velH),
				RotVel = new Vector3((float)GD.RandRange(-11.0, 11.0), (float)GD.RandRange(-11.0, 11.0), (float)GD.RandRange(-11.0, 11.0)),
				VidaMax = (float)GD.RandRange(4.2, 6.2),
			});
		}

		// 4. Puntaje máximo y radio de victoria
		_fx?.SumarPuntos(1500, "¡VEHÍCULO FINAL PULVERIZADO!", new Color(1.0f, 0.86f, 0.16f));
		_fx?.ReproducirRadio("radio_13_mision_cumplida.wav", "MANDO ALFA", "¡Objetivo neutralizado! Excelente trabajo en La Coromoto. Misión cumplida.", prioritario: true);
	}

	private void UpdateFase7(float dt)
	{
		ActualizarHoraMision(18.38f, dt, 0.03f);
		if (_escombrosFinales.Count > 0) ActualizarEscombrosFinales(dt);

		if (_explFinalHecha)
		{
			_finDelay += dt;
			if (_finDelay >= 3.4f)
			{
				FaseActual = FaseMision.Completada;
				_rutaMision3D?.EstablecerObjetivo(null, true);
				LimpiarRadarMision();
				int premioM1 = 1500;
				Sector5SaveManager.GanarDolares(premioM1, guardar: true);
				TelemetriaLive.Info("MISION", $"COMPLETADA | Mision 01 superada | Puntaje={_fx?.PuntajeActual ?? 0} | +${premioM1}");
				_fx?.MostrarVictoria($"¡Superaste la emboscada y pulverizaste el vehículo final de escape en La Coromoto!\nRecompensa: +${premioM1:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})");
			}
			return;
		}

		// Al bajarse de la moto/carro en Fase 7 -> equipar automáticamente SOLO el Rifle M16A2!
		if (!_armaEmboscadaEquipada && !_jugador.EnVehiculo && !_fase7FugaRpgActiva)
		{
			_armaEmboscadaEquipada = true;
			string armaNom = _jugador.EquiparArmaEmboscadaAleatoria();
			_mundo.Combate?.MostrarAlerta($"⚔ ¡EMBOSCADA A PIE! Arma asignada: {armaNom}", 2.6f);
		}

		if (_suvFugitivo?.Raiz != null && IsInstanceValid(_suvFugitivo.Raiz))
		{
			ActualizarHumoDanoVehiculo(_suvFugitivo, dt);
			ActualizarDerrumbesAleatorios(_suvFugitivo.Raiz.GlobalPosition, dt);
		}

		// ETAPA 1 DE FASE 7: Neutralizar a TODOS los NPCs de la emboscada antes de sacar el RPG-7!
		if (!_fase7FugaRpgActiva)
		{
			int vivos = 0;
			EnemigoIA masCercano = null;
			float bestDistSq = float.MaxValue;
			_bufMarcadoresEnemigos.Clear();
			foreach (var e in _enemigosCallejon)
			{
				if (e != null && IsInstanceValid(e) && !e.Muerto)
				{
					vivos++;
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(e.GlobalPosition);
					if (dSq < bestDistSq)
					{
						bestDistSq = dSq;
						masCercano = e;
					}
					_bufMarcadoresEnemigos.Add(new EfectosCinematicosMision.MarcadorEnemigoHud
					{
						PosMundo = e.GlobalPosition,
						FracHp = e.HpMax > 0.1f ? e.Hp / e.HpMax : 1.0f,
						EsPesado = e.EsPesado,
						DisparandoAhora = e.EstaDisparandoAhora,
					});
				}
			}
			int bajasAhora = Mathf.Max(0, _emboscadaTotalNpcs - vivos);
			if (bajasAhora > _emboscadaBajasPrev)
			{
				int nuevas = bajasAhora - _emboscadaBajasPrev;
				_emboscadaBajasPrev = bajasAhora;
				for (int k = 0; k < nuevas; k++)
				{
					_fx?.SumarPuntos(180, "HOSTIL DE EMBOSCADA ABATIDO", new Color(0.40f, 1.0f, 0.58f));
				}
			}

			// Actualizar contador de bajas + indicadores multi-enemigo 360° en pantalla + flechas apuntando al enemigo más cercano!
			_fx?.ActualizarContadorBajasEmboscada(bajasAhora, _emboscadaTotalNpcs, visible: true);
			_fx?.EstablecerMarcadoresEnemigos(_bufMarcadoresEnemigos);
			if (masCercano != null)
			{
				_rutaMision3D?.EstablecerObjetivo(masCercano.GlobalPosition, esAliado: false);
				ActualizarNarradorDesvioRuta(dt, permitirAlertaBanner: true);
				_fx?.EstablecerMarcador3D(null, "", Colors.White); // Los marcadores tácticos multi-enemigo reemplazan el marcador único!
				ActualizarRadarMision(false, masCercano.GlobalPosition, $"HOSTILES ({vivos})", new Color(1.0f, 0.24f, 0.14f), null, "");
			}

			// Roce de bala en cámara lenta durante el tiroteo de emboscada
			_cooldownRoceBala -= dt;
			if (_cooldownRoceBala <= 0.0f && masCercano != null && !_jugador.EnVehiculo && _fx != null && !_fx.EnCamaraLenta && !_fx.EnTrauma)
			{
				float dE = _jugador.GlobalPosition.DistanceTo(masCercano.GlobalPosition);
				if (dE <= 58.0f)
				{
					_cooldownRoceBala = (float)GD.RandRange(10.0, 14.0);
					Vector3 ori = masCercano.GlobalPosition + Vector3.Up * 1.45f;
					_fx.ActivarRoceBalaCamaraLenta(this, ori, _jugador, AvatarCatalog.PerfilActual?.AvatarId ?? 0);
				}
			}

			if (vivos > 0)
			{
				EstablecerObjetivoRuta(_jugador.EnVehiculo
					? $"¡EMBOSCADA! Bájate ahora y elimina a TODOS los hostiles ({bajasAhora}/{_emboscadaTotalNpcs})"
					: $"¡EMBOSCADA INTENSA! Elimina a TODOS los hostiles ({bajasAhora}/{_emboscadaTotalNpcs})");
				return;
			}

			// TODOS LOS NPCS DE LA EMBOSCADA ELIMINADOS -> CAMBIO AUTOMÁTICO AL LANZAMISILES RPG-7 + FUGA DEL VEHÍCULO FINAL!
			_fase7FugaRpgActiva = true;
			_rpgEntregado = true;
			_tiempoFugaSuv = 0.0f;
			_fx?.EstablecerMarcadoresEnemigos(null);
			_fx?.ActualizarContadorBajasEmboscada(_emboscadaTotalNpcs, _emboscadaTotalNpcs, visible: true);
			if (_alertaDesvioActiva) { _alertaDesvioActiva = false; _fx?.MostrarAlertaPeligro("", false); }
			if (_jugador.EnMoto) _jugador.SalirDeMoto();
			else if (_jugador.EnVehiculoUrbano) _jugador.SalirDeVehiculoUrbano();
			_jugador.AsegurarRpgMision(10, equiparAhora: true);
			_suvFugitivo.Detenido = false;
			_suvFugitivo.Salud = 120.0f;
			_suvFugitivo.Velocidad = 6.5f;

			_fx?.ReproducirRadio("radio_31_rpg_escapa.wav", "PILOTO ALFA", "¡Todos abatidos! ¡Toma el lanzamisiles RPG, rápido, dispara que el vehículo se escapa!", prioritario: true);
			EstablecerObjetivoRuta("🚀 ¡EL SUV SE ESCAPA! ¡DISPÁRALE CON EL RPG-7 ANTES DE QUE HUYA!");
			_mundo.Combate?.MostrarAlerta("🚀 ¡LANZAMISILES RPG-7 EQUIPADO! ¡DISPÁRALE AL SUV QUE SE ESCAPA!", 3.2f);
			TelemetriaLive.Info("MISION", "FASE7_RPG_FUGA | Todos los NPCs eliminados -> RPG equipado -> SUV huyendo");
		}

		// ETAPA 2 DE FASE 7: El vehículo final intenta fugarse dándote tiempo justo y emocionante para derribarlo con el RPG-7!
		if (_suvFugitivo != null && _suvFugitivo.Raiz != null && IsInstanceValid(_suvFugitivo.Raiz))
		{
			_rutaMision3D?.EstablecerObjetivo(_suvFugitivo.Raiz.GlobalPosition, esAliado: false);
			_tiempoFugaSuv += dt;
			// Velocidad justa (~11.5–13.5 m/s) para que tengas ~16–20 segundos claros para apuntar y volarlo en mil pedazos!
			float velFuga = Mathf.Lerp(6.5f, 13.0f, Mathf.Clamp(_tiempoFugaSuv / 3.2f, 0.0f, 1.0f));
			_suvFugitivo.Velocidad = velFuga;
			if (_suvFugitivo.DistRecorrida < _suvFugitivo.LongitudTotal - 2.0f)
			{
				_suvFugitivo.DistRecorrida = Mathf.Min(_suvFugitivo.LongitudTotal, _suvFugitivo.DistRecorrida + velFuga * dt);
				PosicionarVehiculoRiel(_suvFugitivo, dt, conInclinacion: true);
				Vector3 fNow = -_suvFugitivo.Raiz.GlobalTransform.Basis.Z;
				fNow.Y = 0.0f;
				if (fNow.LengthSquared() > 0.01f) _dirFugaFinal = fNow.Normalized();
			}
			else
			{
				// Continuar huyendo recto calle abajo si agotó los waypoints de la ruta
				Vector3 nextP = _suvFugitivo.Raiz.GlobalPosition + _dirFugaFinal * (velFuga * dt);
				nextP.Y = _mundo.ObtenerAlturaSuelo(nextP.X, nextP.Z) + 0.03f;
				_suvFugitivo.Raiz.GlobalPosition = nextP;
			}

			Vector3 suvPos = _suvFugitivo.Raiz.GlobalPosition;
			float distEscape = _jugador.GlobalPosition.DistanceTo(suvPos);
			_fx?.EstablecerMarcador3D(suvPos + Vector3.Up * 2.5f, $"🚀 ¡SE ESCAPA! {distEscape:F0}m", new Color(1.0f, 0.16f, 0.10f));
			ActualizarRadarMision(false, suvPos, "SUV FUGA", new Color(1.0f, 0.16f, 0.10f), null, "");

			if (!_jugador.EnVehiculo && !_jugador.ArmaActualEsRpg)
			{
				_jugador.AsegurarRpgMision(10, equiparAhora: true);
			}

			if (_suvFugitivo.Salud <= 0.0f)
			{
				_explFinalHecha = true;
				_finDelay = 0.0f;
				DetonarExplosionFinalColosal(suvPos);
				return;
			}

			if (distEscape >= 235.0f || _tiempoFugaSuv >= 26.0f)
			{
				_fx?.MostrarFallo("¡El vehículo final logró escapar!\nReintenta y derríbalo rápidamente con el RPG-7.");
				return;
			}
		}
	}

	/// <summary>
	/// Llamado cuando una explosión (RPG-7 / granada / C4) ocurre cerca del SUV en fuga en Fase 7.
	/// </summary>
	public void NotificarExplosionMision(Vector3 centro, float radio)
	{
		if (FaseActual != FaseMision.Fase7_CallejonYRpg || !_fase7FugaRpgActiva || _explFinalHecha || _suvFugitivo?.Raiz == null) return;
		if (_suvFugitivo.Raiz.GlobalPosition.DistanceTo(centro) <= radio + 7.5f)
		{
			_suvFugitivo.Salud = 0.0f;
		}
	}
}

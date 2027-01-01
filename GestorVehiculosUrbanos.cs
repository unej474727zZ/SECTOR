using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Gestor central de toda la flota de vehículos reales en La Coromoto:
/// - Reemplaza los antiguos BoxMesh con los 8 modelos GLB optimizados (Sedan, Pickup, SUV, Hatchback, Compact, Offroad, Minivan, Sport).
/// - Mantiene parqueo urbano por distancia (anillo activo sin gastar CPU en los lejanos), tráfico NPC circulando por calles reales,
///   autos estacionados dentro de cocheras detrás de santamarías/portones y el Autobús Único SECTOR ZERO LA COROMOTO.
/// </summary>
public partial class GestorVehiculosUrbanos : Node3D
{
	private sealed class SpotParqueo
	{
		public int Idx;
		public Vector3 Pos;
		public float Yaw;
		public VehiculoUrbano.TipoVehiculoUrbano Tipo;
		public Color Color;
		public bool ConChoferSentado;
		public bool Consumido;
		public VehiculoUrbano Activo;
	}

	private sealed class AgenteTrafico
	{
		public VehiculoUrbano Veh;
		public Vector2 EjeA;
		public Vector2 EjeB;
		public Vector2 Origen;
		public Vector2 Destino;
		public float HalfWidthAsfalto;
		public float LaneOffset;
		public float Progreso;
		public float TimerAtasco;
		public float TimerBloqueo;
		public float TimerEvasion;
		public float TimerFueraCalzada;
		public float EvasionSteer;
		public bool EnRebase;
		public float LatRebaseObjetivo;
		public float TimerRebase;
		public float TimerReversaEvasion;
		public float SteerReversaEvasion;
		public VehiculoUrbano ObstaculoRebase;
		public Vector3 UltPos;
		public bool PausaRay;
		public bool BloqueadoPorJugador;
		public float CooldownBocina;
		public bool EsMadDriver;
		public float FaseZigZagMad;
		public float TimerReversaLoco;
		public float SteerReversaLoco;
		public bool JugadorEnTechoPrev;
		public bool ManiobraTumbarActiva;
		public float TimerManiobraTumbar;
		public float FaseManiobraTumbar;
		public float CooldownEmpujeTecho;
		public Godot.Collections.Array<Rid> ExclSelf;
	}

	private static readonly float[] RayOffsetsLats = { 0.0f, -0.78f, 0.78f };

	private struct SegmentoCalle
	{
		public Vector2 A;
		public Vector2 B;
		public float Largo;
		public float HalfWidthAsfalto;
	}

	public AutobusSectorZero Autobus { get; private set; }

	private readonly Dictionary<VehiculoUrbano.TipoVehiculoUrbano, PackedScene> _escenas = new();
	private readonly List<SpotParqueo> _spotsParqueo = new();
	private readonly List<VehiculoUrbano> _vehiculosLibres = new();
	private readonly List<AgenteTrafico> _trafico = new();
	private readonly Dictionary<int, VehiculoUrbano> _vehiculosCochera = new();
	private readonly HashSet<int> _cocherasConsumidas = new();
	private readonly List<SegmentoCalle> _segmentosCalle = new();
	private readonly List<VehiculoUrbano> _cacheActivos = new();

	private Mundo _mundo;
	private ClimaMaracay _clima;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Node3D _jugador;
	private bool _esMovil;
	private bool _esGpuIntegrada;
	private Random _rngSesion;
	private int _semillaSesion;

	private bool _enModoCarrera = false;
	private bool _caosHardCarrera = false;

	private int MaxParqueadosActivos => _enModoCarrera ? (_esMovil ? 2 : (_esGpuIntegrada ? 4 : 10)) : (SistemaMisiones.EnModoMision ? (_esMovil ? 2 : (_esGpuIntegrada ? 6 : 16)) : (_esMovil ? 3 : (_esGpuIntegrada ? 10 : 28)));
	private int MaxTraficoNpc => _enModoCarrera
		? (_caosHardCarrera ? (_esMovil ? 3 : (_esGpuIntegrada ? 6 : 12)) : (_esMovil ? 1 : 3))
		: (SistemaMisiones.EnModoMision ? (_esMovil ? 0 : (_esGpuIntegrada ? 1 : 3)) : (_esMovil ? 2 : (_esGpuIntegrada ? 4 : 10)));
	private int MaxCocherasSimultaneas => _esMovil ? 1 : (_esGpuIntegrada ? 2 : 5);
	private float RadioStreamingParqueo => _esMovil ? 48.0f : (_esGpuIntegrada ? 84.0f : 145.0f);

	public void EstablecerPerfilCarrera(bool enCarrera, bool caosHard)
	{
		_enModoCarrera = enCarrera;
		_caosHardCarrera = enCarrera && caosHard;
		_timerMadDriver = _caosHardCarrera ? 2.5f : 24.0f;
	}

	public VehiculoUrbano SpawnearSuperdeportivoCarrera(VehiculoUrbano.TipoVehiculoUrbano tipo, Vector3 pos, float yaw, bool esIa)
	{
		if (!_escenas.TryGetValue(tipo, out var esc))
		{
			var spec = VehiculoUrbano.ObtenerSpec(tipo);
			esc = ResourceLoader.Load<PackedScene>(spec.RutaGlb);
			if (esc != null) _escenas[tipo] = esc;
		}
		if (esc == null) return null;
		var v = new VehiculoUrbano();
		AddChild(v);
		v.Inicializar(tipo, esc, _mundo, _gestor, _combate, pos, yaw, Colors.White, iniciarDormido: false, tieneConductorNpc: esIa, _esMovil);
		v.ModoCarrera = true;
		_vehiculosLibres.Add(v);
		return v;
	}

	private float _acumStreaming = 0.4f;
	private float _acumSpawnTrafico = 0.0f;
	private float _acumTrafico = 0.0f;
	private float _acumAudioCalle = 0.0f;
	private float _timerMadDriver = 3.5f;
	private int _rrTraficoRay = 0;
	private Vector2[] _corredorMisionLibre;
	private float _radioCorredorMision = 15.0f;
	private readonly List<(float DistSq, Vector3 Pos, float VelNorm)> _candAudioCalle = new();
	private readonly List<(Vector3 Pos, float VelNorm)> _topAudioCalle = new(3);

	public void Inicializar(
		Mundo mundo,
		ClimaMaracay clima,
		GestorDestruccion gestor,
		GestorCombate combate,
		Node3D jugador,
		IReadOnlyList<(Vector3 Pos, float Yaw, int ColorIdx, bool EsGasolinera)> spotsCarros,
		List<Vector3> ptsCallePares,
		bool esMovil)
	{
		_mundo = mundo;
		_clima = clima;
		_gestor = gestor;
		_combate = combate;
		_jugador = jugador;
		_esMovil = esMovil;
		_esGpuIntegrada = esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		GD.Randomize();
		_semillaSesion = Guid.NewGuid().GetHashCode() ^ (int)(Time.GetTicksUsec() & 0x7FFFFFFF);
		_rngSesion = new Random(_semillaSesion);
		Name = "GestorVehiculosUrbanos";

		PrecargarEscenas();
		CargarSpotsParqueo(spotsCarros);
		CargarSegmentosCalle(ptsCallePares);

		// Instanciar el Autobús Único "SECTOR ZERO LA COROMOTO" solo en modo abierto (evita colisión con SPz Puma en Misión 01 o grilla en Carreras)
		if (!SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras && _escenas.TryGetValue(VehiculoUrbano.TipoVehiculoUrbano.AutobusSectorZero, out var escBus))
		{
			Autobus = new AutobusSectorZero();
			AddChild(Autobus);
			Autobus.Inicializar(escBus, _mundo, _clima, _gestor, _combate, _esMovil);
		}

		ActualizarStreamingParqueados();
		InicializarTraficoNpc();
		TelemetriaLive.Info("VEHICULOS", $"Flota real lista: {_spotsParqueo.Count} parqueos, {_segmentosCalle.Count} tramos de tráfico ({MaxTraficoNpc} móviles) y Autobús Único SECTOR ZERO LA COROMOTO.");
	}

	private void PrecargarEscenas()
	{
		foreach (VehiculoUrbano.TipoVehiculoUrbano t in Enum.GetValues(typeof(VehiculoUrbano.TipoVehiculoUrbano)))
		{
			var spec = VehiculoUrbano.ObtenerSpec(t);
			var ps = ResourceLoader.Load<PackedScene>(spec.RutaGlb);
			if (ps != null) _escenas[t] = ps;
			else TelemetriaLive.Error("VEHICULOS", $"No se pudo cargar modelo: {spec.RutaGlb}");
		}
	}

	private static float CalcularOffsetCarrilSeguro(float halfWidthAsfalto, float anchoVeh)
	{
		return Mathf.Clamp(halfWidthAsfalto - anchoVeh * 0.5f - 0.30f, 1.02f, 1.92f);
	}

	private static bool ObbsVehiculosSolapan(
		Vector2 cA, float yawA, float hwA, float hlA,
		Vector2 cB, float yawB, float hwB, float hlB)
	{
		Vector2 rA = new Vector2(Mathf.Cos(yawA), -Mathf.Sin(yawA));
		Vector2 bA = new Vector2(Mathf.Sin(yawA), Mathf.Cos(yawA));
		Vector2 rB = new Vector2(Mathf.Cos(yawB), -Mathf.Sin(yawB));
		Vector2 bB = new Vector2(Mathf.Sin(yawB), Mathf.Cos(yawB));
		Vector2 diff = cB - cA;
		Span<Vector2> axes = stackalloc Vector2[4];
		axes[0] = rA; axes[1] = bA; axes[2] = rB; axes[3] = bB;
		for (int i = 0; i < 4; i++)
		{
			Vector2 ax = axes[i];
			float dist = Mathf.Abs(diff.Dot(ax));
			float projA = hwA * Mathf.Abs(rA.Dot(ax)) + hlA * Mathf.Abs(bA.Dot(ax));
			float projB = hwB * Mathf.Abs(rB.Dot(ax)) + hlB * Mathf.Abs(bB.Dot(ax));
			if (dist > projA + projB) return false;
		}
		return true;
	}

	private void CargarSpotsParqueo(IReadOnlyList<(Vector3 Pos, float Yaw, int ColorIdx, bool EsGasolinera)> spots)
	{
		_spotsParqueo.Clear();
		if (spots == null) return;
		Vector2 bayBus = new Vector2(AutobusSectorZero.PosicionEstacionamientoNocturno.X, AutobusSectorZero.PosicionEstacionamientoNocturno.Z);

		var tiposParqueo = new[]
		{
			VehiculoUrbano.TipoVehiculoUrbano.Sedan,
			VehiculoUrbano.TipoVehiculoUrbano.Pickup,
			VehiculoUrbano.TipoVehiculoUrbano.SUV,
			VehiculoUrbano.TipoVehiculoUrbano.Hatchback,
			VehiculoUrbano.TipoVehiculoUrbano.Compact,
			VehiculoUrbano.TipoVehiculoUrbano.Offroad,
			VehiculoUrbano.TipoVehiculoUrbano.Minivan,
			VehiculoUrbano.TipoVehiculoUrbano.Sport,
		};

		// Barajar todos los puestos disponibles en cada sesión y ocupar un subconjunto aleatorio validado contra calzadas/aceras
		var indices = new List<int>(spots.Count);
		for (int i = 0; i < spots.Count; i++) indices.Add(i);
		for (int i = indices.Count - 1; i > 0; i--)
		{
			int j = _rngSesion.Next(i + 1);
			(indices[i], indices[j]) = (indices[j], indices[i]);
		}

		int nCol = VehiculoUrbano.ColoresPintura.Length;
		var coloresUsados = new List<int>();
		int descartadosConflicto = 0;
		for (int idxOrd = 0; idxOrd < indices.Count; idxOrd++)
		{
			var sp = spots[indices[idxOrd]];
			Vector2 p2 = new Vector2(sp.Pos.X, sp.Pos.Z);
			// No colocar autos estacionados encima de la bahía nocturna del autobús
			if (p2.DistanceTo(bayBus) < 12.5f) continue;

			// Dejar ~40% de puestos callejeros vacíos al azar en cada partida (~25% en gasolinera)
			double probOcupar = sp.EsGasolinera ? 0.78 : 0.60;
			if (_rngSesion.NextDouble() > probOcupar) continue;

			var tipo = tiposParqueo[_rngSesion.Next(tiposParqueo.Length)];
			var spec = VehiculoUrbano.ObtenerSpec(tipo);

			Vector3 fwdSpot = new Vector3(-Mathf.Sin(sp.Yaw), 0.0f, -Mathf.Cos(sp.Yaw));
			float jitterLargo = sp.EsGasolinera ? 0.0f : (float)(_rngSesion.NextDouble() * 0.60 - 0.30);
			Vector3 posCand = sp.Pos + fwdSpot * jitterLargo;
			float yawCand = sp.EsGasolinera ? sp.Yaw : (sp.Yaw + (_rngSesion.NextDouble() < 0.35 ? Mathf.Pi : 0.0f));
			Vector2 pCand2 = new Vector2(posCand.X, posCand.Z);

			Vector2 pOk = pCand2;
			float yawOk = yawCand;
			bool valido = _mundo == null || _mundo.ValidarYAjustarSpotVehiculo(
				pCand2, yawCand, spec.Dim.X, spec.Dim.Z, sp.EsGasolinera, out pOk, out yawOk);

			if (!valido && !sp.EsGasolinera && (spec.Dim.X > 1.80f || spec.Dim.Z > 4.10f) && _mundo != null)
			{
				var tipoAlt = _rngSesion.Next(2) == 0
					? VehiculoUrbano.TipoVehiculoUrbano.Compact
					: VehiculoUrbano.TipoVehiculoUrbano.Hatchback;
				var specAlt = VehiculoUrbano.ObtenerSpec(tipoAlt);
				if (_mundo.ValidarYAjustarSpotVehiculo(pCand2, yawCand, specAlt.Dim.X, specAlt.Dim.Z, false, out pOk, out yawOk))
				{
					tipo = tipoAlt;
					spec = specAlt;
					valido = true;
				}
			}

			if (!valido)
			{
				descartadosConflicto++;
				continue;
			}

			bool solapaSpot = false;
			float hwA = spec.Dim.X * 0.5f + 0.25f;
			float hlA = spec.Dim.Z * 0.5f + 0.40f;
			for (int j = 0; j < _spotsParqueo.Count; j++)
			{
				var ex = _spotsParqueo[j];
				Vector2 ex2 = new Vector2(ex.Pos.X, ex.Pos.Z);
				if (ex2.DistanceSquaredTo(pOk) > 36.0f) continue;
				var exSpec = VehiculoUrbano.ObtenerSpec(ex.Tipo);
				if (ObbsVehiculosSolapan(pOk, yawOk, hwA, hlA, ex2, ex.Yaw, exSpec.Dim.X * 0.5f + 0.25f, exSpec.Dim.Z * 0.5f + 0.40f))
				{
					solapaSpot = true;
					break;
				}
			}
			if (solapaSpot)
			{
				descartadosConflicto++;
				continue;
			}

			float sySpot = _mundo != null ? _mundo.ObtenerAlturaSuelo(pOk.X, pOk.Y) : posCand.Y;
			Vector3 posReal = new Vector3(pOk.X, sySpot, pOk.Y);

			// Garantizar variedad aleatoria real de colores (sin repetir color a menos de 45m)
			int baseCol = _rngSesion.Next(nCol);
			int mejorCol = baseCol;
			for (int k = 0; k < nCol; k++)
			{
				int cand = (baseCol + k) % nCol;
				bool repetidoCerca = false;
				for (int j = 0; j < _spotsParqueo.Count; j++)
				{
					if (coloresUsados[j] == cand && _spotsParqueo[j].Pos.DistanceSquaredTo(posReal) < 45.0f * 45.0f)
					{
						repetidoCerca = true;
						break;
					}
				}
				if (!repetidoCerca)
				{
					mejorCol = cand;
					break;
				}
			}

			coloresUsados.Add(mejorCol);
			_spotsParqueo.Add(new SpotParqueo
			{
				Idx = _spotsParqueo.Count,
				Pos = posReal,
				Yaw = yawOk,
				Tipo = tipo,
				Color = VehiculoUrbano.ColoresPintura[mejorCol],
				ConChoferSentado = _rngSesion.NextDouble() < 0.25,
				Consumido = false,
				Activo = null
			});
		}

		if (descartadosConflicto > 0)
		{
			TelemetriaLive.Info("VEHICULOS", $"Validación anti-acera: {_spotsParqueo.Count} spots limpios, {descartadosConflicto} descartados por acera/obstáculo.");
		}
	}

	private void CargarSegmentosCalle(List<Vector3> ptsCalle)
	{
		_segmentosCalle.Clear();
		if (ptsCalle == null || ptsCalle.Count < 2) return;
		Vector2 bayBus = new Vector2(AutobusSectorZero.PosicionEstacionamientoNocturno.X, AutobusSectorZero.PosicionEstacionamientoNocturno.Z);

		for (int i = 0; i + 1 < ptsCalle.Count; i += 2)
		{
			Vector2 a = new Vector2(ptsCalle[i].X, ptsCalle[i].Z);
			Vector2 b = new Vector2(ptsCalle[i + 1].X, ptsCalle[i + 1].Z);
			float L = a.DistanceTo(b);
			if (L < 24.0f) continue;
			if (a.DistanceTo(bayBus) < 18.0f || b.DistanceTo(bayBus) < 18.0f) continue;
			float hwAsf = _mundo != null ? _mundo.ObtenerHalfWidthAsfaltoTramo(a, b) : 2.92f;
			if (hwAsf < 2.35f) continue;
			Vector2 mid = (a + b) * 0.5f;
			Vector2 dir = (b - a) / L;
			float yawSeg = Mathf.Atan2(-dir.X, -dir.Y);
			if (_mundo != null && _mundo.ObbIntersectaEdificio(mid, yawSeg, 0.95f, 2.0f, 0.20f)) continue;
			_segmentosCalle.Add(new SegmentoCalle { A = a, B = b, Largo = L, HalfWidthAsfalto = hwAsf });
		}
	}

	private VehiculoUrbano InstanciarVehiculo(
		VehiculoUrbano.TipoVehiculoUrbano tipo,
		Vector3 pos,
		float yaw,
		Color color,
		bool dormido,
		bool conConductorNpc)
	{
		if (!_escenas.TryGetValue(tipo, out var esc)) return null;
		var v = new VehiculoUrbano();
		AddChild(v);
		v.Inicializar(tipo, esc, _mundo, _gestor, _combate, pos, yaw, color, dormido, conConductorNpc, _esMovil);
		return v;
	}

	private void ActualizarStreamingParqueados()
	{
		if (_spotsParqueo.Count == 0 || _jugador == null) return;
		Vector3 posJ = _jugador.GlobalPosition;

		// 1. Verificar si algún auto estacionado fue robado, movido, dañado o incendiado -> promover a libre y marcar slot consumido
		int activosCount = 0;
		for (int i = 0; i < _spotsParqueo.Count; i++)
		{
			var sp = _spotsParqueo[i];
			var v = sp.Activo;
			if (v == null) continue;
			if (!IsInstanceValid(v))
			{
				sp.Activo = null;
				sp.Consumido = true;
				continue;
			}
			bool alterado = v.OcupadoPorJugador || v.Destruido || v.Ardiendo || v.Salud < v.SaludMax * 0.96f
				|| v.GlobalPosition.DistanceSquaredTo(sp.Pos) > 4.2f * 4.2f;
			if (alterado)
			{
				sp.Activo = null;
				sp.Consumido = true;
				v.IndiceParqueoOrigen = -1;
				if (!_vehiculosLibres.Contains(v)) _vehiculosLibres.Add(v);
				continue;
			}
			float radioDespawn = RadioStreamingParqueo + 22.0f;
			if (v.GlobalPosition.DistanceSquaredTo(posJ) > radioDespawn * radioDespawn && v.Freeze)
			{
				sp.Activo = null;
				v.QueueFree();
				continue;
			}
			activosCount++;
		}

		// 2. Activar parqueados cercanos dentro de RadioStreamingParqueo sin exceder presupuesto
		if (activosCount >= MaxParqueadosActivos) return;
		float maxSq = RadioStreamingParqueo * RadioStreamingParqueo;
		var candidatos = new List<(float dSq, SpotParqueo sp)>();
		for (int i = 0; i < _spotsParqueo.Count; i++)
		{
			var sp = _spotsParqueo[i];
			if (sp.Consumido || sp.Activo != null) continue;
			float dSq = sp.Pos.DistanceSquaredTo(posJ);
			if (dSq <= maxSq) candidatos.Add((dSq, sp));
		}
		candidatos.Sort((x, y) => x.dSq.CompareTo(y.dSq));

		var space = GetWorld3D()?.DirectSpaceState;
		int maxSpawnTick = (_esMovil || _esGpuIntegrada) ? 1 : 2;
		int spawneadosTick = 0;
		for (int k = 0; k < candidatos.Count && activosCount < MaxParqueadosActivos && spawneadosTick < maxSpawnTick; k++)
		{
			var sp = candidatos[k].sp;
			if (SistemaMisiones.EnModoMision && PuntoEnCorredorMision(new Vector2(sp.Pos.X, sp.Pos.Z), margenExtra: 0.0f))
			{
				continue;
			}
			// Nunca spawnear un vehículo parqueado encima de otro vehículo activo (tráfico NPC, autobús o carro del jugador)
			bool ocupadoPorOtro = false;
			foreach (var vEx in ObtenerVehiculosActivos())
			{
				float dxO = vEx.GlobalPosition.X - sp.Pos.X;
				float dzO = vEx.GlobalPosition.Z - sp.Pos.Z;
				if (dxO * dxO + dzO * dzO < 6.2f * 6.2f) { ocupadoPorOtro = true; break; }
			}
			if (ocupadoPorOtro) continue;

			float sy = ObtenerAlturaAsfaltoExacta(space, sp.Pos.X, sp.Pos.Z);
			Vector3 p = new Vector3(sp.Pos.X, sy + 0.01f, sp.Pos.Z);
			var v = InstanciarVehiculo(sp.Tipo, p, sp.Yaw, sp.Color, dormido: true, conConductorNpc: sp.ConChoferSentado);
			if (v != null)
			{
				v.IndiceParqueoOrigen = sp.Idx;
				sp.Activo = v;
				activosCount++;
				spawneadosTick++;
			}
		}
	}

	private static bool EsColisionadorSueloVehiculo(object obj)
	{
		if (obj == null) return false;
		if (obj is VehiculoUrbano || obj is MotoUrbana || obj is TanqueT72 || obj is Jugador
			|| obj is EnemigoIA || obj is CivilPanico || obj is CorotoReactivo
			|| obj is PuertaInteractiva || obj is VidrioRompible)
			return false;
		if (obj is Node n)
		{
			string nm = n.Name.ToString();
			if (nm.Contains("Vehiculo", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Autobus", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Arbol", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Poste", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Semaforo", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Puerta", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Npc", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Peaton", StringComparison.OrdinalIgnoreCase)
				|| nm.Contains("Civil", StringComparison.OrdinalIgnoreCase))
				return false;
		}
		return true;
	}

	private float ObtenerAlturaAsfaltoExacta(PhysicsDirectSpaceState3D space, float x, float z)
	{
		float sy = _mundo.ObtenerAlturaSuelo(x, z);
		if (space == null) return sy;

		// Lanzar raycast SOLO cerca de la calzada real (sy + 0.55m -> sy - 0.65m), ignorando carros/postes/árboles/NPCs
		// y exigiendo normal plana hacia arriba (>= 0.88) y diferencia <= 0.34m respecto al terreno (jamás congelar flotando!)
		var excl = new Godot.Collections.Array<Rid>();
		Vector3 origen = new Vector3(x, sy + 0.55f, z);
		Vector3 destino = new Vector3(x, sy - 0.65f, z);
		for (int paso = 0; paso < 5; paso++)
		{
			var q = PhysicsRayQueryParameters3D.Create(origen, destino);
			q.CollisionMask = 1;
			if (excl.Count > 0) q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0) break;

			var colObj = hit["collider"].Obj;
			if (!EsColisionadorSueloVehiculo(colObj))
			{
				if (hit.TryGetValue("rid", out var ridVar)) excl.Add(ridVar.AsRid());
				continue;
			}

			Vector3 hp = hit["position"].AsVector3();
			Vector3 hn = hit["normal"].AsVector3();
			if (hn.Y >= 0.88f && hp.Y >= sy - 0.38f && hp.Y <= sy + 0.34f)
			{
				return hp.Y;
			}
			if (hit.TryGetValue("rid", out var ridBad)) excl.Add(ridBad.AsRid());
		}
		return sy;
	}

	private void InicializarTraficoNpc()
	{
		if (_segmentosCalle.Count == 0) return;
		for (int i = 0; i < MaxTraficoNpc; i++)
		{
			SpawnearAgenteTrafico(preferirCercano: i < 5);
		}
	}

	private void SpawnearAgenteTrafico(bool preferirCercano = false)
	{
		if (_segmentosCalle.Count == 0 || _jugador == null) return;
		Vector3 posJ = _jugador.GlobalPosition;
		Vector2 j2 = new Vector2(posJ.X, posJ.Z);

		SegmentoCalle? elegido = null;
		float minDist = preferirCercano ? 18.0f : 24.0f;
		float maxDist = preferirCercano ? 78.0f : 122.0f;
		bool invertir = GD.Randf() < 0.5f;
		for (int t = 0; t < 36; t++)
		{
			var seg = _segmentosCalle[(int)(GD.Randi() % (uint)_segmentosCalle.Count)];
			Vector2 mid = (seg.A + seg.B) * 0.5f;
			float d = mid.DistanceTo(j2);
			if (d >= minDist && d <= maxDist)
			{
				elegido = seg;
				break;
			}
		}
		if (!elegido.HasValue)
		{
			// Fallback garantizado: elegir un segmento cercano válido alrededor del jugador
			float bestErr = float.MaxValue;
			for (int sIdx = 0; sIdx < _segmentosCalle.Count; sIdx++)
			{
				var seg = _segmentosCalle[sIdx];
				float d = ((seg.A + seg.B) * 0.5f).DistanceTo(j2);
				float err = Mathf.Abs(d - 52.0f);
				if (d >= 18.0f && err < bestErr)
				{
					bestErr = err;
					elegido = seg;
				}
			}
		}
		if (!elegido.HasValue) return;

		var tiposTrafico = new[]
		{
			VehiculoUrbano.TipoVehiculoUrbano.Sedan,
			VehiculoUrbano.TipoVehiculoUrbano.Hatchback,
			VehiculoUrbano.TipoVehiculoUrbano.Compact,
			VehiculoUrbano.TipoVehiculoUrbano.SUV,
			VehiculoUrbano.TipoVehiculoUrbano.Pickup,
			VehiculoUrbano.TipoVehiculoUrbano.Minivan,
			VehiculoUrbano.TipoVehiculoUrbano.Offroad,
			VehiculoUrbano.TipoVehiculoUrbano.Sport,
		};
		var tipo = tiposTrafico[_rngSesion.Next(tiposTrafico.Length)];
		var spec = VehiculoUrbano.ObtenerSpec(tipo);
		var col = VehiculoUrbano.ColoresPintura[_rngSesion.Next(VehiculoUrbano.ColoresPintura.Length)];

		var s = elegido.Value;
		Vector2 a = invertir ? s.B : s.A;
		Vector2 b = invertir ? s.A : s.B;
		Vector2 dir = (b - a).Normalized();
		Vector2 right = new Vector2(-dir.Y, dir.X);
		float laneOff = CalcularOffsetCarrilSeguro(s.HalfWidthAsfalto, spec.Dim.X);
		float frac = (float)GD.RandRange(0.14, 0.70);
		Vector2 p2 = a.Lerp(b, frac) + right * laneOff; // Carril derecho seguro dentro de calzada
		float yaw = Mathf.Atan2(-dir.X, -dir.Y);
		if (_mundo != null && !_mundo.ObbDentroDeCalzadaLibre(p2, yaw, spec.Dim.X * 0.5f, spec.Dim.Z * 0.5f, 0.08f, permitirEnPatioGasolinera: false))
			return;

		float sy = ObtenerAlturaAsfaltoExacta(GetWorld3D()?.DirectSpaceState, p2.X, p2.Y);
		Vector3 posSpawn = new Vector3(p2.X, sy + 0.02f, p2.Y);

		// Evitar spawnear encima de jugador, bus, ruta de misión o otro carro activo
		if (posSpawn.DistanceSquaredTo(posJ) < (SistemaMisiones.EnModoMision ? 48.0f * 48.0f : 17.0f * 17.0f)) return;
		if (SistemaMisiones.EnModoMision && PuntoEnCorredorMision(p2, margenExtra: 4.0f)) return;
		foreach (var vEx in ObtenerVehiculosActivos())
		{
			if (vEx.GlobalPosition.DistanceSquaredTo(posSpawn) < 8.5f * 8.5f) return;
		}

		var veh = InstanciarVehiculo(tipo, posSpawn, yaw, col, dormido: false, conConductorNpc: true);
		if (veh == null) return;
		veh.EsDeTraficoNpc = true;

		_trafico.Add(new AgenteTrafico
		{
			Veh = veh,
			EjeA = a,
			EjeB = b,
			Origen = a + right * laneOff,
			Destino = b + right * laneOff,
			HalfWidthAsfalto = s.HalfWidthAsfalto,
			LaneOffset = laneOff,
			Progreso = frac,
			UltPos = posSpawn,
			ExclSelf = new Godot.Collections.Array<Rid> { veh.GetRid() }
		});
	}

	private void ActualizarTraficoNpc(float dt)
	{
		if (_jugador == null || _segmentosCalle.Count == 0) return;
		Vector3 posJ = _jugador.GlobalPosition;
		var space = GetWorld3D()?.DirectSpaceState;
		// Construir caché de vehículos activos UNA sola vez por tick (ahorra 6-10 reconstrucciones por frame)
		var todosVeh = ObtenerVehiculosActivos();

		for (int i = _trafico.Count - 1; i >= 0; i--)
		{
			var ag = _trafico[i];
			var v = ag.Veh;
			if (v == null || !IsInstanceValid(v))
			{
				_trafico.RemoveAt(i);
				continue;
			}
			// Si el jugador lo robó, perdió al conductor, se incendió o chocó fuerte -> liberarlo como vehículo persistente del mundo
			// El Conductor Loco NO abandona el volante por choques leves/medios: sigue a toda velocidad hasta destruirse o arder!
			bool falloNormal = !ag.EsMadDriver && v.Salud < v.SaludMax * 0.90f;
			if (v.OcupadoPorJugador || !v.TieneConductorNpc || v.Destruido || v.Ardiendo || falloNormal)
			{
				v.EsDeTraficoNpc = false;
				v.EsConductorLoco = false;
				if (!_vehiculosLibres.Contains(v)) _vehiculosLibres.Add(v);
				_trafico.RemoveAt(i);
				continue;
			}

			// Reciclar autos normales si se alejaron demasiado; el Conductor Loco recorre TODO el mapa actual sin borrarse!
			if (!ag.EsMadDriver && v.GlobalPosition.DistanceSquaredTo(posJ) > 195.0f * 195.0f)
			{
				_trafico.RemoveAt(i);
				v.QueueFree();
				continue;
			}

			Vector2 p2 = new Vector2(v.GlobalPosition.X, v.GlobalPosition.Z);
			Vector2 toDest = ag.Destino - p2;
			float dist = toDest.Length();

			// Al llegar al final del tramo, elegir otro segmento conectado o dar vuelta limpia sin cortar aceras
			float umbralCruce = ag.EsMadDriver ? 9.5f : 6.5f;
			if (dist < umbralCruce)
			{
				SegmentoCalle? next = null;
				bool nextInv = false;
				float bestScore = float.MaxValue;
				float maxCruceSq = ag.EsMadDriver ? (16.0f * 16.0f) : (11.5f * 11.5f);
				Vector2 dirPrev = (ag.Destino - ag.Origen).Normalized();
				Vector2 j2Now = new Vector2(posJ.X, posJ.Z);
				bool sesgoHaciaJugador = ag.EsMadDriver && p2.DistanceSquaredTo(j2Now) > 220.0f * 220.0f && GD.Randf() < 0.42f;
				Vector2 dirHaciaJug = sesgoHaciaJugador ? (j2Now - p2).Normalized() : Vector2.Zero;
				for (int sIdx = 0; sIdx < _segmentosCalle.Count; sIdx++)
				{
					var seg = _segmentosCalle[sIdx];
					float da = seg.A.DistanceSquaredTo(ag.Destino);
					float db = seg.B.DistanceSquaredTo(ag.Destino);
					if (da < maxCruceSq)
					{
						Vector2 candDir = (seg.B - seg.A).Normalized();
						Vector2 midTrans = (ag.Destino + seg.A) * 0.5f;
						bool pasoLimpio = _mundo == null || (!_mundo.ObbIntersectaEdificio(midTrans, 0.0f, 0.9f, 0.9f, 0.25f) && !_mundo.PuntoEnVereda(midTrans, 0.1f));
						if (candDir.Dot(dirPrev) > -0.45f && pasoLimpio)
						{
							float sc = da + (ag.EsMadDriver ? (float)GD.RandRange(0.0, 28.0) - (sesgoHaciaJugador ? candDir.Dot(dirHaciaJug) * 55.0f : 0.0f) : 0.0f);
							if (sc < bestScore) { bestScore = sc; next = seg; nextInv = false; }
						}
					}
					if (db < maxCruceSq)
					{
						Vector2 candDir = (seg.A - seg.B).Normalized();
						Vector2 midTrans = (ag.Destino + seg.B) * 0.5f;
						bool pasoLimpio = _mundo == null || (!_mundo.ObbIntersectaEdificio(midTrans, 0.0f, 0.9f, 0.9f, 0.25f) && !_mundo.PuntoEnVereda(midTrans, 0.1f));
						if (candDir.Dot(dirPrev) > -0.45f && pasoLimpio)
						{
							float sc = db + (ag.EsMadDriver ? (float)GD.RandRange(0.0, 28.0) - (sesgoHaciaJugador ? candDir.Dot(dirHaciaJug) * 55.0f : 0.0f) : 0.0f);
							if (sc < bestScore) { bestScore = sc; next = seg; nextInv = true; }
						}
					}
				}
				if (next.HasValue)
				{
					Vector2 aN = nextInv ? next.Value.B : next.Value.A;
					Vector2 bN = nextInv ? next.Value.A : next.Value.B;
					Vector2 dirN = (bN - aN).Normalized();
					Vector2 rightN = new Vector2(-dirN.Y, dirN.X);
					float offN = CalcularOffsetCarrilSeguro(next.Value.HalfWidthAsfalto, v.Spec.Dim.X);
					ag.EjeA = aN;
					ag.EjeB = bN;
					ag.HalfWidthAsfalto = next.Value.HalfWidthAsfalto;
					ag.LaneOffset = offN;
					ag.Origen = aN + rightN * offN;
					ag.Destino = bN + rightN * offN;
				}
				else
				{
					// Ida y vuelta limpia dentro de la calzada real (carril opuesto del mismo eje)
					Vector2 tmpA = ag.EjeA;
					ag.EjeA = ag.EjeB;
					ag.EjeB = tmpA;
					Vector2 dirRev = (ag.EjeB - ag.EjeA).Normalized();
					Vector2 rightRev = new Vector2(-dirRev.Y, dirRev.X);
					float offRev = CalcularOffsetCarrilSeguro(ag.HalfWidthAsfalto, v.Spec.Dim.X);
					ag.LaneOffset = offRev;
					ag.Origen = ag.EjeA + rightRev * offRev;
					ag.Destino = ag.EjeB + rightRev * offRev;
				}
				ag.EnRebase = false;
				ag.ObstaculoRebase = null;
				ag.TimerRebase = 0.0f;
				ag.TimerReversaEvasion = 0.0f;
				toDest = ag.Destino - p2;
				dist = toDest.Length();
			}

			// Sensor frontal inteligente:
			// 1A. Chequeo geométrico direccional (filtra carril contrario, carros estacionados al borde y desempata cruces)
			// 1B. Barrido de 3 rayos reutilizando ExclSelf (cero GC allocations)
			Vector3 f3 = -v.GlobalTransform.Basis.Z;
			Vector3 frH = new Vector3(f3.X, 0.0f, f3.Z);
			if (frH.LengthSquared() < 0.001f) frH = Vector3.Forward; else frH = frH.Normalized();
			Vector3 derH = new Vector3(-frH.Z, 0.0f, frH.X);

			float distObst = 999.0f;
			bool porJug = false;
			bool porBus = false;
			bool obstaculoEsPeaton = false;
			VehiculoUrbano vehObstaculo = null;
			Vector2 posObstaculo2D = p2 + new Vector2(frH.X, frH.Z) * 6.0f;
			float ladoObstaculo = 0.0f;
			const float rangoSensor = 22.0f;
			ulong miId = v.GetInstanceId();

			// Proyección lateral respecto al eje de la calzada actual (necesaria para rebase inteligente y guardarraíl anti-acera)
			Vector2 ejeVec = ag.EjeB - ag.EjeA;
			float ejeLen = ejeVec.Length();
			Vector2 ejeDir = ejeLen > 0.1f ? (ejeVec / ejeLen) : new Vector2(frH.X, frH.Z);
			Vector2 ejeRight = new Vector2(-ejeDir.Y, ejeDir.X);
			float latActual = (p2 - ag.EjeA).Dot(ejeRight);
			float projEjeActual = (p2 - ag.EjeA).Dot(ejeDir);
			float maxLatSeguro = Mathf.Max(0.95f, ag.HalfWidthAsfalto - v.Spec.Dim.X * 0.5f - 0.16f);
			bool fueraDeCarril = Mathf.Abs(latActual) > maxLatSeguro;

			// Actualizar estado de rebase activo: volver suavemente al carril derecho una vez superado el obstáculo
			if (ag.EnRebase)
			{
				ag.TimerRebase -= dt;
				bool yaSuperado = ag.ObstaculoRebase == null || !IsInstanceValid(ag.ObstaculoRebase) || ag.ObstaculoRebase.IsQueuedForDeletion();
				if (!yaSuperado)
				{
					Vector2 o2 = new Vector2(ag.ObstaculoRebase.GlobalPosition.X, ag.ObstaculoRebase.GlobalPosition.Z);
					float projO = (o2 - ag.EjeA).Dot(ejeDir);
					float margenPaso = (v.Spec.Dim.Z + ag.ObstaculoRebase.Spec.Dim.Z) * 0.5f + 3.0f;
					if (projEjeActual > projO + margenPaso || ag.ObstaculoRebase.VelocidadKmh > 14.0f)
						yaSuperado = true;
				}
				if (yaSuperado || ag.TimerRebase <= 0.0f)
				{
					ag.EnRebase = false;
					ag.ObstaculoRebase = null;
					ag.TimerRebase = 0.0f;
				}
			}

			bool DebeCederAnteVehiculo(VehiculoUrbano otro, Vector3 dvPlano, out float lonLibre, out float latSigned)
			{
				lonLibre = dvPlano.Dot(frH) - (v.Spec.Dim.Z + otro.Spec.Dim.Z) * 0.5f;
				latSigned = dvPlano.Dot(derH);
				float lat = Mathf.Abs(latSigned);
				if (lonLibre <= -0.6f || lonLibre >= rangoSensor) return false;

				Vector3 otroF3 = -otro.GlobalTransform.Basis.Z;
				Vector3 otroFrH = new Vector3(otroF3.X, 0.0f, otroF3.Z);
				if (otroFrH.LengthSquared() > 0.001f) otroFrH = otroFrH.Normalized();
				float dirDot = frH.Dot(otroFrH);

				// Durante un rebase activo, ignorar únicamente el vehículo detenido que estamos rodeando si ya estamos abriendo ángulo y no lo vamos a golpear de frente
				if (ag.EnRebase && otro == ag.ObstaculoRebase)
				{
					Vector2 o2 = new Vector2(otro.GlobalPosition.X, otro.GlobalPosition.Z);
					float latO = (o2 - ag.EjeA).Dot(ejeRight);
					float sepLat = Mathf.Abs(latActual - latO);
					if (sepLat > (v.Spec.Dim.X + otro.Spec.Dim.X) * 0.38f || lonLibre > 1.35f)
						return false;
				}

				// 1. Ignorar vehículos que circulan en sentido contrario por el otro carril
				if (dirDot < -0.30f && lat > 1.35f) return false;

				// 2. Corredor lateral ajustado: los estacionados al borde no frenan el carril libre
				bool esEstacionado = otro.Freeze && !otro.EsAutobus && !otro.EsDeTraficoNpc && !otro.OcupadoPorJugador;
				float anchoSeg = esEstacionado
					? (v.Spec.Dim.X + otro.Spec.Dim.X) * 0.36f
					: (v.Spec.Dim.X + otro.Spec.Dim.X) * 0.44f + (otro.EsAutobus ? 0.52f : 0.16f);
				if (lat >= anchoSeg) return false;

				// 3. Desempate automático en intersecciones: si dos carros NPC están casi detenidos cruzándose,
				// el de menor InstanceId tiene preferencia de paso y despeja el cruce (cero bloqueos mutuos!)
				if (otro.EsDeTraficoNpc && !otro.EsAutobus && !otro.OcupadoPorJugador
					&& otro.VelocidadKmh < 3.4f && dirDot < 0.55f && miId < otro.GetInstanceId() && lonLibre > 1.4f)
				{
					return false;
				}

				return true;
			}

			bool frenarPorDialogo = false;

			// 1A-ter. Reacción lógica ante grietas sísmicas / cráteres abiertos: ¡jamás circular normalmente sobre el vacío!
			if (_mundo != null && _mundo.HayAberturaSueloActiva)
			{
				if (_mundo.EstaDentroDeAberturaSuelo(p2.X, p2.Y, -0.1f))
				{
					if (v.TieneConductorNpc) v.ExpulsarConductorPorPanico();
					v.EstablecerEntradaIa(0.0f, 0.0f, freno: false, turbo: false);
					continue;
				}
				if (!ag.EsMadDriver)
				{
					foreach (float distScan in new[] { 4.2f, 8.2f, 12.2f })
					{
						Vector2 pScan = p2 + new Vector2(frH.X, frH.Z) * distScan;
						if (_mundo.EstaDentroDeAberturaSuelo(pScan.X, pScan.Y, 0.5f))
						{
							distObst = Mathf.Min(distObst, Mathf.Max(0.4f, distScan - 3.6f));
							frenarPorDialogo = true; // Freno total antes del precipicio
							break;
						}
					}
				}
			}

			// 1A-bis. Si hay diálogo activo entre el jugador y Ezekiel, detener TODOS los autos (incluso Mad Driver) antes de cruzar ENTRE los dos
			if (TonyMemeNpc.CorridorDialogoActivo)
			{
				Vector2 pa = new Vector2(TonyMemeNpc.PuntoDialogoA.X, TonyMemeNpc.PuntoDialogoA.Z);
				Vector2 pb = new Vector2(TonyMemeNpc.PuntoDialogoB.X, TonyMemeNpc.PuntoDialogoB.Z);
				Vector2 ab = pb - pa;
				float abLenSq = ab.LengthSquared();
				if (abLenSq > 1.0f)
				{
					Vector2 puntoAdelante = p2 + new Vector2(frH.X, frH.Z) * 5.0f;
					float tProj = Mathf.Clamp((puntoAdelante - pa).Dot(ab) / abLenSq, 0.0f, 1.0f);
					Vector2 masCercano = pa + ab * tProj;
					float dCorr = p2.DistanceTo(masCercano);
					if (dCorr < 14.0f && new Vector2(frH.X, frH.Z).Dot((masCercano - p2).Normalized()) > 0.10f)
					{
						distObst = Mathf.Min(distObst, Mathf.Max(0.5f, dCorr - 4.2f));
						porJug = true;
						frenarPorDialogo = true;
					}
				}
			}

			// 1A. Chequeo geométrico directo contra todos los vehículos activos (incluido Autobús SECTOR ZERO)
			for (int k = 0; k < todosVeh.Count; k++)
			{
				var otro = todosVeh[k];
				if (otro == null || otro == v || !IsInstanceValid(otro) || otro.IsQueuedForDeletion()) continue;
				Vector3 dv = otro.GlobalPosition - v.GlobalPosition;
				dv.Y = 0.0f;
				if (!DebeCederAnteVehiculo(otro, dv, out float lon, out float latS)) continue;

				float dReal = Mathf.Max(0.1f, lon);
				if (dReal < distObst)
				{
					distObst = dReal;
					porJug = otro.OcupadoPorJugador;
					porBus = otro.EsAutobus;
					vehObstaculo = otro;
					posObstaculo2D = new Vector2(otro.GlobalPosition.X, otro.GlobalPosition.Z);
					obstaculoEsPeaton = false;
					ladoObstaculo = latS;
				}
			}

			// 1B. Barrido de 3 rayos frontales contra jugador, tanques, motos, vehículos y muros
			if (space != null)
			{
				ag.ExclSelf ??= new Godot.Collections.Array<Rid> { v.GetRid() };
				for (int r = 0; r < 3; r++)
				{
					Vector3 oriR = v.GlobalPosition + Vector3.Up * 0.95f + frH * (v.Spec.Dim.Z * 0.52f) + derH * RayOffsetsLats[r];
					var q = PhysicsRayQueryParameters3D.Create(oriR, oriR + frH * rangoSensor);
					q.CollisionMask = 1;
					q.Exclude = ag.ExclSelf;
					var hit = space.IntersectRay(q);
					if (hit.Count == 0 || hit["collider"].Obj is not Node col) continue;
					Vector3 n = hit["normal"].AsVector3();
					if (col.HasMeta("is_road_surface") || Mathf.Abs(n.Y) >= 0.50f) continue;

					Vector3 hitPos = hit["position"].AsVector3();
					float dHit = oriR.DistanceTo(hitPos);
					if (col is Jugador jugRay)
					{
						// Si el jugador está parado EN EL TECHO de este vehículo, JAMÁS frenar!
						if (!ag.EsMadDriver && !v.JugadorEstaSobreTecho(jugRay) && dHit < distObst)
						{
							distObst = dHit;
							porJug = true;
							porBus = false;
							obstaculoEsPeaton = true;
							vehObstaculo = null;
							posObstaculo2D = new Vector2(hitPos.X, hitPos.Z);
						}
					}
					else if (col is VehiculoUrbano vuHit)
					{
						Vector3 dvHit = vuHit.GlobalPosition - v.GlobalPosition;
						dvHit.Y = 0.0f;
						if (!ag.EsMadDriver && DebeCederAnteVehiculo(vuHit, dvHit, out _, out float latS) && dHit < distObst)
						{
							distObst = dHit;
							porJug = vuHit.OcupadoPorJugador;
							porBus = vuHit.EsAutobus;
							vehObstaculo = vuHit;
							posObstaculo2D = new Vector2(vuHit.GlobalPosition.X, vuHit.GlobalPosition.Z);
							obstaculoEsPeaton = false;
							ladoObstaculo = latS;
						}
					}
					else if (col is CivilPanico || col is EnemigoIA)
					{
						if (!ag.EsMadDriver && dHit < distObst)
						{
							distObst = dHit;
							porJug = false;
							porBus = false;
							obstaculoEsPeaton = true;
							vehObstaculo = null;
							posObstaculo2D = new Vector2(hitPos.X, hitPos.Z);
						}
					}
					else if (col is TanqueT72 || col is MotoUrbana)
					{
						if (!ag.EsMadDriver && dHit < distObst)
						{
							distObst = dHit;
							porJug = false;
							porBus = false;
							obstaculoEsPeaton = false;
							vehObstaculo = null;
							posObstaculo2D = new Vector2(hitPos.X, hitPos.Z);
						}
					}
					else if (r == 0 && dHit < 3.8f && dHit < distObst)
					{
						// Solo frenar por estáticos (postes/muros) si bloquean el centro frontal inmediato (< 3.8m)
						distObst = dHit;
						posObstaculo2D = new Vector2(hitPos.X, hitPos.Z);
					}
				}
				// Rayo rasante bajo (0.36m) para detectar islas de surtidores o muros bajos frente al parachoques
				if (distObst > 9.0f)
				{
					Vector3 oriBajo = v.GlobalPosition + Vector3.Up * 0.36f + frH * (v.Spec.Dim.Z * 0.52f);
					var qBajo = PhysicsRayQueryParameters3D.Create(oriBajo, oriBajo + frH * 9.0f);
					qBajo.CollisionMask = 1;
					qBajo.Exclude = ag.ExclSelf;
					var hitBajo = space.IntersectRay(qBajo);
					if (hitBajo.Count > 0 && hitBajo["collider"].Obj is Node colBajo && !colBajo.HasMeta("is_road_surface"))
					{
						Vector3 nBajo = hitBajo["normal"].AsVector3();
						if (Mathf.Abs(nBajo.Y) < 0.65f)
						{
							float dBajo = oriBajo.DistanceTo(hitBajo["position"].AsVector3());
							if (dBajo < 4.2f && dBajo < distObst) distObst = dBajo;
						}
					}
				}
			}

			// Evaluador de carril libre para rebase inteligente (evita filas interminables tocando corneta cuando hay espacio!)
			bool BuscarCarrilRebaseLibre(out float latLibre)
			{
				latLibre = ag.LaneOffset;
				if (ejeLen < 6.0f || ag.HalfWidthAsfalto < 2.8f) return false;
				float latObst = (posObstaculo2D - ag.EjeA).Dot(ejeRight);
				float hwObst = vehObstaculo != null ? (vehObstaculo.Spec.Dim.X * 0.5f) : 0.95f;
				float pasoDeseado = v.Spec.Dim.X * 0.5f + hwObst + 0.65f;
				float pasoMinimo = v.Spec.Dim.X * 0.5f + hwObst + 0.32f;

				// Probar primero rebase por la izquierda (carril contrario), luego por la derecha si el obstáculo quedó en el centro/izquierda
				Span<float> cands = stackalloc float[2];
				cands[0] = Mathf.Clamp(latObst - pasoDeseado, -maxLatSeguro, maxLatSeguro);
				cands[1] = Mathf.Clamp(latObst + pasoDeseado, -maxLatSeguro, maxLatSeguro);
				float yawEje = Mathf.Atan2(-ejeDir.X, -ejeDir.Y);

				for (int c = 0; c < 2; c++)
				{
					float cand = cands[c];
					if (Mathf.Abs(cand - latObst) < pasoMinimo) continue;

					// Verificar que el carril elegido cae sobre asfalto libre de muros/aceras
					Vector2 puntoMedioPaso = ag.EjeA + ejeDir * Mathf.Clamp(projEjeActual + 6.5f, 0.0f, ejeLen) + ejeRight * cand;
					if (_mundo != null && !_mundo.ObbDentroDeCalzadaLibre(puntoMedioPaso, yawEje, v.Spec.Dim.X * 0.46f, v.Spec.Dim.Z * 0.46f, 0.10f))
						continue;

					// Verificar que ningún otro vehículo o el jugador a pie ocupe ese corredor de rebase adelante
					bool libre = true;
					for (int k = 0; k < todosVeh.Count; k++)
					{
						var o = todosVeh[k];
						if (o == null || o == v || o == vehObstaculo || !IsInstanceValid(o) || o.IsQueuedForDeletion()) continue;
						Vector2 o2 = new Vector2(o.GlobalPosition.X, o.GlobalPosition.Z);
						float lonO = (o2 - ag.EjeA).Dot(ejeDir) - projEjeActual;
						if (lonO < -2.0f || lonO > 22.0f) continue;
						float latO = (o2 - ag.EjeA).Dot(ejeRight);
						if (Mathf.Abs(latO - cand) < (v.Spec.Dim.X + o.Spec.Dim.X) * 0.5f + 0.38f)
						{
							libre = false;
							break;
						}
					}
					if (!libre) continue;

					if (_jugador is Jugador jPie && !jPie.EnVehiculo && !jPie.EstaMuerto)
					{
						Vector2 jp2 = new Vector2(jPie.GlobalPosition.X, jPie.GlobalPosition.Z);
						float lonJ = (jp2 - ag.EjeA).Dot(ejeDir) - projEjeActual;
						float latJ = (jp2 - ag.EjeA).Dot(ejeRight);
						if (lonJ >= -1.0f && lonJ <= 16.0f && Mathf.Abs(latJ - cand) < v.Spec.Dim.X * 0.5f + 0.95f)
							continue;
					}

					latLibre = cand;
					return true;
				}
				return false;
			}

			// Anticipación inteligente: si viene acercándose a un vehículo parado (ej. carro estacionado en el carril o auto del jugador detenido)
			// y el carril vecino está despejado, abrirse directamente a rebasar SIN frenar a cero ni tocar corneta!
			if (!ag.EsMadDriver && !frenarPorDialogo && !obstaculoEsPeaton && !ag.EnRebase
				&& vehObstaculo != null && vehObstaculo.VelocidadKmh < 4.5f
				&& distObst > 3.2f && distObst < 15.5f)
			{
				if (BuscarCarrilRebaseLibre(out float latAnticipado))
				{
					ag.EnRebase = true;
					ag.LatRebaseObjetivo = latAnticipado;
					ag.TimerRebase = 6.5f;
					ag.ObstaculoRebase = vehObstaculo;
					ag.TimerBloqueo = 0.0f;
					distObst = 999.0f; // rebasar suavemente sin clavarse atrás
				}
			}

			if (!ag.EsMadDriver && Mathf.Abs(latActual) > ag.HalfWidthAsfalto + 0.95f && (_mundo == null || !_mundo.PuntoEnInterseccion(p2, 1.5f)) && v.VelocidadKmh < 3.5f)
			{
				ag.TimerFueraCalzada += dt;
				if (ag.TimerFueraCalzada >= 3.2f && v.GlobalPosition.DistanceSquaredTo(posJ) > 22.0f * 22.0f)
				{
					_trafico.RemoveAt(i);
					v.QueueFree();
					continue;
				}
			}
			else
			{
				ag.TimerFueraCalzada = 0.0f;
			}

			if (ag.TimerEvasion > 0.0f) ag.TimerEvasion -= dt;
			if (ag.TimerReversaEvasion > 0.0f)
			{
				ag.TimerReversaEvasion -= dt;
				// Reversa suave para abrir ángulo de giro alrededor del obstáculo (verificando que no haya nadie pegado detrás)
				bool atrasLibre = true;
				if (space != null)
				{
					Vector3 oriBack = v.GlobalPosition + Vector3.Up * 0.75f - frH * (v.Spec.Dim.Z * 0.52f);
					var qBack = PhysicsRayQueryParameters3D.Create(oriBack, oriBack - frH * 2.2f);
					qBack.CollisionMask = 1;
					qBack.Exclude = ag.ExclSelf;
					var hitBack = space.IntersectRay(qBack);
					if (hitBack.Count > 0 && hitBack["collider"].Obj is Node cb && !cb.HasMeta("is_road_surface"))
						atrasLibre = false;
				}
				if (atrasLibre)
				{
					v.EstablecerEntradaIa(-0.56f, ag.SteerReversaEvasion, freno: false);
					continue;
				}
				ag.TimerReversaEvasion = 0.0f;
			}

			float distParada = porBus ? 8.2f : (porJug && obstaculoEsPeaton ? 6.8f : 5.4f);
			bool detenerYa = frenarPorDialogo || (!ag.EsMadDriver && distObst < distParada && !(ag.TimerEvasion > 0.0f && !obstaculoEsPeaton && distObst > 1.6f));
			ag.PausaRay = detenerYa;
			ag.BloqueadoPorJugador = porJug && detenerYa;

			if (ag.CooldownBocina > 0.0f) ag.CooldownBocina -= dt;

			// Detectar si el jugador se subió al techo del vehículo en marcha:
			// 100% sigue conduciendo (jamás frena por tener alguien en el techo) y en 35% de los casos maniobra brusco para tumbarlo!
			var jugScript = _jugador as Jugador;
			bool jugEnTecho = jugScript != null && !jugScript.EstaMuerto && !jugScript.EnVehiculo && !jugScript.EnModoDron && v.JugadorEstaSobreTecho(jugScript);
			if (jugEnTecho && !ag.JugadorEnTechoPrev)
			{
				if (GD.Randf() < 0.35f)
				{
					ag.ManiobraTumbarActiva = true;
					ag.TimerManiobraTumbar = 3.6f;
					ag.FaseManiobraTumbar = (float)GD.RandRange(0.0, Mathf.Tau);
					ag.CooldownEmpujeTecho = 0.50f;
					_gestor?.Audio?.ReproducirBocinaCarro(v.GlobalPosition, esBus: false);
					_combate?.MostrarAlerta("🚗 ¡EL CONDUCTOR MANIOBRA BRUSCO PARA TUMBARTE DEL TECHO!", 2.6f);
				}
			}
			else if (!jugEnTecho)
			{
				ag.ManiobraTumbarActiva = false;
			}
			ag.JugadorEnTechoPrev = jugEnTecho;

			if (ag.ManiobraTumbarActiva && jugEnTecho)
			{
				ag.TimerManiobraTumbar -= dt;
				ag.FaseManiobraTumbar += dt * 8.4f;
				ag.CooldownEmpujeTecho -= dt;
				bool frenazoTecho = ag.TimerManiobraTumbar > 1.45f && ag.TimerManiobraTumbar < 1.90f;
				float zigSteer = Mathf.Sin(ag.FaseManiobraTumbar);
				if (ag.CooldownEmpujeTecho <= 0.0f && v.VelocidadKmh >= 7.0f)
				{
					ag.CooldownEmpujeTecho = 1.05f;
					_gestor?.Audio?.ReproducirBocinaCarro(v.GlobalPosition, esBus: false);
					Vector3 empTecho = derH * (zigSteer >= 0.0f ? -7.2f : 7.2f) + frH * (frenazoTecho ? 6.0f : 2.2f) + Vector3.Up * 3.5f;
					jugScript.EmpujarDesdeTechoVehiculo(empTecho, "🚗 ¡EL ZIG-ZAG DEL VEHÍCULO TE LANZÓ DEL TECHO!");
				}
				if (ag.TimerManiobraTumbar <= 0.0f) ag.ManiobraTumbarActiva = false;
				v.EstablecerEntradaIa(frenazoTecho ? 0.0f : 1.0f, Mathf.Clamp(zigSteer * 0.92f, -1.0f, 1.0f), freno: frenazoTecho, turbo: ag.EsMadDriver || !frenazoTecho);
				continue;
			}

			if (ag.EsMadDriver)
			{
				ag.FaseZigZagMad += dt * 2.8f;
				if (ag.CooldownBocina <= 0.0f && v.GlobalPosition.DistanceSquaredTo(posJ) < 88.0f * 88.0f)
				{
					_gestor?.Audio?.ReproducirBocinaCarro(v.GlobalPosition, esBus: false);
					ag.CooldownBocina = (float)GD.RandRange(1.2, 2.3);
				}
				// Anti-atasco agresivo del Conductor Loco: si queda frenado contra un muro/esquina, mete reversa brusca y vuelve a acelerar a fondo!
				if (ag.TimerReversaLoco > 0.0f)
				{
					ag.TimerReversaLoco -= dt;
					v.EstablecerEntradaIa(-0.90f, ag.SteerReversaLoco, freno: false, turbo: false);
					continue;
				}
				if (v.VelocidadKmh < 4.5f)
				{
					ag.TimerAtasco += dt;
					if (ag.TimerAtasco >= 1.8f)
					{
						ag.TimerAtasco = 0.0f;
						ag.TimerReversaLoco = 1.15f;
						ag.SteerReversaLoco = GD.Randf() < 0.5f ? -0.85f : 0.85f;
					}
				}
				else
				{
					ag.TimerAtasco = 0.0f;
				}
			}
			if (ag.PausaRay)
			{
				ag.TimerBloqueo += dt;
				if (ag.BloqueadoPorJugador && ag.TimerBloqueo >= 0.65f && ag.CooldownBocina <= 0.0f)
				{
					_gestor?.Audio?.ReproducirBocinaCarro(v.GlobalPosition, esBus: false);
					ag.CooldownBocina = (float)GD.RandRange(4.8, 7.2);
				}

				// Rebase inteligente: tras 0.95s bloqueado por cualquier vehículo detenido (incluso carro del jugador o bus parado)
				// busca un carril libre real y lo rodea limpiamente (con mini-reversa si estaba muy pegado al parachoques!)
				bool obstaculoDetenido = vehObstaculo == null || vehObstaculo.VelocidadKmh < 5.5f;
				if (!frenarPorDialogo && !obstaculoEsPeaton && obstaculoDetenido && ag.TimerBloqueo >= 0.95f)
				{
					if (BuscarCarrilRebaseLibre(out float latLibre))
					{
						ag.EnRebase = true;
						ag.LatRebaseObjetivo = latLibre;
						ag.TimerRebase = 6.5f;
						ag.ObstaculoRebase = vehObstaculo;
						ag.TimerBloqueo = 0.0f;
						if (distObst < 2.85f)
						{
							ag.TimerReversaEvasion = 0.65f;
							ag.SteerReversaEvasion = latLibre < latActual ? 0.68f : -0.68f;
							v.EstablecerEntradaIa(-0.56f, ag.SteerReversaEvasion, freno: false);
							continue;
						}
						// Salir de pausa en este mismo frame para arrancar el rebase de inmediato
						ag.PausaRay = false;
					}
					else if (ag.TimerBloqueo >= 3.0f && !porBus)
					{
						// Respaldo suave si no hubo carril completo libre pero sí margen lateral sin subir a la acera
						ag.TimerBloqueo = 0.0f;
						ag.TimerEvasion = 2.0f;
						if (latActual > maxLatSeguro - 0.55f)
							ag.EvasionSteer = -0.58f;
						else if (latActual < -maxLatSeguro + 0.55f)
							ag.EvasionSteer = 0.58f;
						else
							ag.EvasionSteer = ladoObstaculo >= 0.0f ? -0.58f : 0.52f;
					}
				}

				if (ag.PausaRay)
				{
					// Si lleva > 12s bloqueado lejos del jugador, reciclarlo limpiamente
					if (ag.TimerBloqueo >= 12.0f && v.GlobalPosition.DistanceSquaredTo(posJ) > 32.0f * 32.0f)
					{
						_trafico.RemoveAt(i);
						v.QueueFree();
						continue;
					}
					v.EstablecerEntradaIa(0.0f, 0.0f, freno: true);
					continue;
				}
			}
			else
			{
				ag.TimerBloqueo = 0.0f;
				if (ag.TimerEvasion <= 0.0f) ag.EvasionSteer = 0.0f;
			}

			if (!ag.EsMadDriver)
			{
				ag.TimerAtasco += dt;
				if (ag.TimerAtasco >= 6.0f)
				{
					ag.TimerAtasco = 0.0f;
					if (v.GlobalPosition.DistanceSquaredTo(ag.UltPos) < 1.5f && v.GlobalPosition.DistanceSquaredTo(posJ) > 28.0f * 28.0f)
					{
						_trafico.RemoveAt(i);
						v.QueueFree();
						continue;
					}
					ag.UltPos = v.GlobalPosition;
				}
			}
			else
			{
				// El Conductor Loco JAMÁS se borra por atasco: si lleva >5.5s trabado lejos del jugador, se reubica sobre la vía y vuelve a rugir a 114 km/h!
				ag.TimerFueraCalzada += dt;
				if (ag.TimerFueraCalzada >= 5.5f)
				{
					ag.TimerFueraCalzada = 0.0f;
					if (v.GlobalPosition.DistanceSquaredTo(ag.UltPos) < 2.8f && v.GlobalPosition.DistanceSquaredTo(posJ) > 38.0f * 38.0f)
					{
						Vector2 dirSegR = (ag.Destino - ag.Origen);
						if (dirSegR.LengthSquared() < 1.0f) dirSegR = new Vector2(1.0f, 0.0f);
						else dirSegR = dirSegR.Normalized();
						Vector2 pCentro = ag.Origen.Lerp(ag.Destino, 0.25f);
						float ySuelo = ObtenerAlturaAsfaltoExacta(space, pCentro.X, pCentro.Y);
						float yawR = Mathf.Atan2(-dirSegR.X, -dirSegR.Y);
						v.GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(0.0f, yawR, 0.0f)), new Vector3(pCentro.X, ySuelo + 0.08f, pCentro.Y));
						v.LinearVelocity = Vector3.Zero;
						v.AngularVelocity = Vector3.Zero;
					}
					ag.UltPos = v.GlobalPosition;
				}
			}

			// Seguimiento disciplinado de carril con lookahead (cero zig-zag), rebase guiado y corrección activa anti-acera
			Vector2 segVec = ag.Destino - ag.Origen;
			float segLen = segVec.Length();
			Vector2 puntoGuia = ag.Destino;
			if (ag.EnRebase && ejeLen > 2.0f)
			{
				float projReb = Mathf.Clamp(projEjeActual, 0.0f, ejeLen);
				float lookReb = Mathf.Min(ejeLen, projReb + 8.5f);
				puntoGuia = ag.EjeA + ejeDir * lookReb + ejeRight * ag.LatRebaseObjetivo;
			}
			else if (segLen > 2.0f)
			{
				Vector2 segDir = segVec / segLen;
				float proj = Mathf.Clamp((p2 - ag.Origen).Dot(segDir), 0.0f, segLen);
				float look = Mathf.Min(segLen, proj + 10.5f);
				puntoGuia = ag.Origen + segDir * look;
			}
			if (fueraDeCarril && !ag.EnRebase)
			{
				if ((latActual > 0.0f && ag.EvasionSteer > 0.0f) || (latActual < 0.0f && ag.EvasionSteer < 0.0f))
				{
					ag.TimerEvasion = 0.0f;
					ag.EvasionSteer = 0.0f;
				}
				float projEje = Mathf.Clamp(projEjeActual, 0.0f, ejeLen);
				float lookEje = Mathf.Min(ejeLen, projEje + 9.0f);
				float laneSeguro = Mathf.Clamp(ag.LaneOffset, 0.75f, Mathf.Max(0.75f, maxLatSeguro - 0.22f));
				float signObjetivo = latActual < -maxLatSeguro ? -laneSeguro : laneSeguro;
				puntoGuia = ag.EjeA + ejeDir * lookEje + ejeRight * signObjetivo;
			}

			Vector2 f2 = new Vector2(frH.X, frH.Z);
			Vector2 toGuia = puntoGuia - p2;
			float distGuia = toGuia.Length();
			Vector2 d2 = distGuia > 0.1f ? toGuia / distGuia : f2;
			float cross = f2.X * d2.Y - f2.Y * d2.X;
			float dot = f2.Dot(d2);
			float weaveMad = (ag.EsMadDriver && dot > 0.85f && !fueraDeCarril) ? Mathf.Sin(ag.FaseZigZagMad) * 0.11f : 0.0f;
			float steer = Mathf.Clamp(cross * 2.0f + (ag.TimerEvasion > 0.0f ? ag.EvasionSteer : 0.0f) + weaveMad, -1.0f, 1.0f);
			if (dot < 0.0f) steer = cross >= 0.0f ? 1.0f : -1.0f;

			float maxKmh = ag.EsMadDriver
				? (dot < 0.72f ? 52.0f : 114.0f)
				: (ag.EnRebase ? 21.0f : (ag.TimerEvasion > 0.0f ? 16.0f : 32.0f));
			if (!ag.EsMadDriver && fueraDeCarril && !ag.EnRebase) maxKmh = Mathf.Min(maxKmh, 14.0f);
			if (!ag.EsMadDriver && distObst < rangoSensor && ag.TimerEvasion <= 0.0f && !ag.EnRebase)
			{
				float factorCautela = Mathf.Clamp((distObst - distParada) / (rangoSensor - distParada), 0.0f, 1.0f);
				maxKmh = Mathf.Lerp(4.0f, maxKmh, factorCautela);
			}
			bool frenarSuave = !ag.EsMadDriver && v.VelocidadKmh > maxKmh + 4.5f;
			float throttle = ag.EsMadDriver ? 1.0f : (frenarSuave ? 0.0f : (v.VelocidadKmh > maxKmh ? 0.16f : (dot < 0.72f ? 0.42f : 0.68f)));
			v.EstablecerEntradaIa(throttle, steer, freno: frenarSuave, turbo: ag.EsMadDriver);
		}
		_rrTraficoRay++;
	}

	private void ActualizarSpawnsTraficoEnProcess(float dt)
	{
		if (_jugador == null || !IsInstanceValid(_jugador)) return;
		Vector3 posJ = _jugador.GlobalPosition;

		// Spawns de tráfico NPC y Conductor Loco fuera de _PhysicsProcess -> elimina picos de 75-87ms en Jolt móvil!
		bool hayMadDriverActivo = false;
		for (int m = 0; m < _trafico.Count; m++)
		{
			if (_trafico[m].EsMadDriver) { hayMadDriverActivo = true; break; }
		}
		if (!hayMadDriverActivo && !SistemaMisiones.EnModoMision && (!_enModoCarrera || _caosHardCarrera))
		{
			_timerMadDriver -= dt;
			if (_timerMadDriver <= 0.0f)
			{
				if (SpawnearConductorLoco(posJ))
				{
					_timerMadDriver = _caosHardCarrera ? (float)GD.RandRange(8.0, 12.0) : (float)GD.RandRange(22.0, 32.0);
					return;
				}
				_timerMadDriver = _caosHardCarrera ? 2.0f : 3.5f;
			}
		}

		_acumSpawnTrafico += dt;
		float intSpawn = _esMovil ? 2.4f : 0.8f;
		int limiteTrafico = SistemaMisiones.EnModoMision ? MaxTraficoNpc : (MaxTraficoNpc + 1);
		if (_acumSpawnTrafico >= intSpawn && MaxTraficoNpc > 0 && _trafico.Count < limiteTrafico)
		{
			_acumSpawnTrafico = 0.0f;
			SpawnearAgenteTrafico(preferirCercano: _trafico.Count < (_esMovil ? 2 : 4));
		}
	}

	private bool SpawnearConductorLoco(Vector3 posJ)
	{
		if (_segmentosCalle.Count == 0) return false;
		Vector2 j2 = new Vector2(posJ.X, posJ.Z);
		SegmentoCalle? elegido = null;
		bool invertir = GD.Randf() < 0.5f;

		// Elegir un tramo amplio (cualquier avenida/calle del mapa entero) a 42-130m del jugador para que pase rugiendo cerca pronto
		for (int intento = 0; intento < 48; intento++)
		{
			var seg = _segmentosCalle[(int)(GD.Randi() % (uint)_segmentosCalle.Count)];
			if (seg.Largo < 36.0f) continue;
			Vector2 mid = (seg.A + seg.B) * 0.5f;
			float d = mid.DistanceTo(j2);
			if (d >= 42.0f && d <= 135.0f)
			{
				elegido = seg;
				// Orientarlo hacia el cuadrante del jugador para que el encuentro inicial sea real y orgánico
				Vector2 dirAB = (seg.B - seg.A).Normalized();
				invertir = dirAB.Dot((j2 - mid).Normalized()) < 0.0f;
				break;
			}
		}
		if (!elegido.HasValue)
		{
			// Fallback: cualquier calle larga válida del mapa completo
			for (int sIdx = 0; sIdx < _segmentosCalle.Count; sIdx++)
			{
				var seg = _segmentosCalle[(sIdx + _rngSesion.Next(_segmentosCalle.Count)) % _segmentosCalle.Count];
				if (seg.Largo >= 30.0f) { elegido = seg; break; }
			}
		}
		if (!elegido.HasValue) return false;

		var s = elegido.Value;
		var spec = VehiculoUrbano.ObtenerSpec(VehiculoUrbano.TipoVehiculoUrbano.Sport);
		Vector2 a = invertir ? s.B : s.A;
		Vector2 b = invertir ? s.A : s.B;
		Vector2 dir = (b - a).Normalized();
		Vector2 right = new Vector2(-dir.Y, dir.X);
		float laneOff = CalcularOffsetCarrilSeguro(s.HalfWidthAsfalto, spec.Dim.X);
		Vector2 p2 = a.Lerp(b, 0.25f) + right * laneOff;
		float yaw = Mathf.Atan2(-dir.X, -dir.Y);
		if (_mundo != null && !_mundo.ObbDentroDeCalzadaLibre(p2, yaw, spec.Dim.X * 0.5f, spec.Dim.Z * 0.5f, 0.08f, permitirEnPatioGasolinera: false))
			return false;

		float sy = ObtenerAlturaAsfaltoExacta(GetWorld3D()?.DirectSpaceState, p2.X, p2.Y);
		Vector3 posSpawn = new Vector3(p2.X, sy + 0.04f, p2.Y);
		if (posSpawn.DistanceSquaredTo(posJ) < 28.0f * 28.0f) return false;
		foreach (var vEx in ObtenerVehiculosActivos())
		{
			if (vEx.GlobalPosition.DistanceSquaredTo(posSpawn) < 9.0f * 9.0f) return false;
		}

		// Deportivo llamativo naranja-fuego/rojo racing fácil de reconocer cuando pasa a 110 km/h tocando corneta!
		Color colLoco = GD.Randf() < 0.5f ? new Color(1.0f, 0.28f, 0.04f) : new Color(0.98f, 0.84f, 0.04f);
		var veh = InstanciarVehiculo(VehiculoUrbano.TipoVehiculoUrbano.Sport, posSpawn, yaw, colLoco, dormido: false, conConductorNpc: true);
		if (veh == null) return false;
		veh.EsDeTraficoNpc = true;
		veh.EsConductorLoco = true;

		_trafico.Add(new AgenteTrafico
		{
			Veh = veh,
			EjeA = a,
			EjeB = b,
			Origen = a + right * laneOff,
			Destino = b + right * laneOff,
			HalfWidthAsfalto = s.HalfWidthAsfalto,
			LaneOffset = laneOff,
			Progreso = 0.25f,
			UltPos = posSpawn,
			EsMadDriver = true,
			FaseZigZagMad = (float)GD.RandRange(0.0, Mathf.Tau),
			CooldownBocina = 0.4f,
			ExclSelf = new Godot.Collections.Array<Rid> { veh.GetRid() }
		});
		TelemetriaLive.Info("VEHICULOS", $"Conductor Loco (Sport 114 km/h) desplegado en ({posSpawn.X:F1},{posSpawn.Z:F1}) recorriendo todo el mapa ({_segmentosCalle.Count} tramos).");
		return true;
	}

	public bool SpawnearVehiculoEnCochera(int edificioId, Vector3 posCochera, float yawSalida, float fondoDisponible)
	{
		if (_cocherasConsumidas.Contains(edificioId) || _vehiculosCochera.ContainsKey(edificioId)) return false;

		// Si alcanzamos el tope simultáneo de cocheras abiertas, liberar la cochera más lejana e intacta
		// para que la cochera que el jugador acaba de abrir SIEMPRE tenga su vehículo garantizado!
		if (_vehiculosCochera.Count >= MaxCocherasSimultaneas)
		{
			int masLejanoId = -1;
			float maxDistSq = -1.0f;
			Vector3 refPos = _jugador != null && IsInstanceValid(_jugador) ? _jugador.GlobalPosition : posCochera;
			foreach (var kv in _vehiculosCochera)
			{
				var vc = kv.Value;
				if (vc == null || !IsInstanceValid(vc)) { masLejanoId = kv.Key; break; }
				if (vc.OcupadoPorJugador) continue;
				float dSq = vc.GlobalPosition.DistanceSquaredTo(refPos);
				if (dSq > maxDistSq) { maxDistSq = dSq; masLejanoId = kv.Key; }
			}
			if (masLejanoId >= 0)
			{
				NotificarInteriorDescargado(masLejanoId);
			}
		}

		// Mezclar con semilla de sesión aleatoria -> nunca los mismos carros en las mismas cocheras, pero SIEMPRE hay auto al abrir!
		int hash = Math.Abs((edificioId * 73856093) ^ _semillaSesion);
		VehiculoUrbano.TipoVehiculoUrbano tipo;
		if (fondoDisponible < 6.2f)
		{
			VehiculoUrbano.TipoVehiculoUrbano[] compactos =
			{
				VehiculoUrbano.TipoVehiculoUrbano.Compact,
				VehiculoUrbano.TipoVehiculoUrbano.Hatchback,
				VehiculoUrbano.TipoVehiculoUrbano.Sedan,
				VehiculoUrbano.TipoVehiculoUrbano.Sport,
			};
			tipo = compactos[hash % compactos.Length];
		}
		else
		{
			VehiculoUrbano.TipoVehiculoUrbano[] todos =
			{
				VehiculoUrbano.TipoVehiculoUrbano.Pickup,
				VehiculoUrbano.TipoVehiculoUrbano.SUV,
				VehiculoUrbano.TipoVehiculoUrbano.Offroad,
				VehiculoUrbano.TipoVehiculoUrbano.Minivan,
				VehiculoUrbano.TipoVehiculoUrbano.Sedan,
				VehiculoUrbano.TipoVehiculoUrbano.Sport,
				VehiculoUrbano.TipoVehiculoUrbano.Hatchback,
			};
			tipo = todos[hash % todos.Length];
		}

		var color = VehiculoUrbano.ColoresPintura[(hash >> 3) % VehiculoUrbano.ColoresPintura.Length];
		var v = InstanciarVehiculo(tipo, posCochera, yawSalida, color, dormido: true, conConductorNpc: false);
		if (v == null) return false;

		v.EdificioCocheraId = edificioId;
		_vehiculosCochera[edificioId] = v;
		return true;
	}

	public void NotificarInteriorDescargado(int edificioId)
	{
		if (!_vehiculosCochera.TryGetValue(edificioId, out var v)) return;
		_vehiculosCochera.Remove(edificioId);
		if (v == null || !IsInstanceValid(v))
		{
			_cocherasConsumidas.Add(edificioId);
			return;
		}
		bool movidoODanado = v.DesvinculadoDeCochera || v.OcupadoPorJugador || v.Destruido || v.Ardiendo
			|| v.Salud < v.SaludMax * 0.96f || v.GlobalPosition.DistanceSquaredTo(v.PosicionInicialSpawn) > 3.5f * 3.5f;
		if (movidoODanado)
		{
			_cocherasConsumidas.Add(edificioId);
			v.EdificioCocheraId = -1;
			if (!_vehiculosLibres.Contains(v)) _vehiculosLibres.Add(v);
		}
		else
		{
			v.QueueFree();
		}
	}

	public void NotificarEventoEnEdificio(int edificioId, Vector3 centro, float radio, float dano)
	{
		if (_vehiculosCochera.TryGetValue(edificioId, out var v) && v != null && IsInstanceValid(v) && !v.Destruido)
		{
			float dist = v.GlobalPosition.DistanceTo(centro);
			if (dist <= radio + 3.0f)
			{
				v.DespertarFisica();
				Vector3 dir = (v.GlobalPosition - centro);
				dir = dir.LengthSquared() > 0.05f ? dir.Normalized() : Vector3.Up;
				v.RecibirDano(dano, centro, dir * 10.0f, VehiculoUrbano.TipoDanoVehiculo.Explosion, _gestor);
			}
		}
	}

	public void NotificarColapsoEdificioEnArea(Vector3 centro, float radio)
	{
		float rSq = (radio + 4.5f) * (radio + 4.5f);
		foreach (var v in ObtenerVehiculosActivos())
		{
			if (v.Destruido) continue;
			float dx = v.GlobalPosition.X - centro.X;
			float dz = v.GlobalPosition.Z - centro.Z;
			if (dx * dx + dz * dz <= rSq)
			{
				v.DespertarFisica();
				v.RecibirDano(85.0f, v.GlobalPosition + Vector3.Up * 1.4f, Vector3.Down * 12.0f, VehiculoUrbano.TipoDanoVehiculo.Escombro, _gestor);
			}
		}
	}

	public IReadOnlyList<VehiculoUrbano> ObtenerVehiculosActivos()
	{
		_cacheActivos.Clear();
		if (Autobus?.Bus != null && IsInstanceValid(Autobus.Bus)) _cacheActivos.Add(Autobus.Bus);
		for (int i = 0; i < _spotsParqueo.Count; i++)
		{
			var v = _spotsParqueo[i].Activo;
			if (v != null && IsInstanceValid(v)) _cacheActivos.Add(v);
		}
		for (int i = 0; i < _trafico.Count; i++)
		{
			var v = _trafico[i].Veh;
			if (v != null && IsInstanceValid(v)) _cacheActivos.Add(v);
		}
		foreach (var kv in _vehiculosCochera)
		{
			if (kv.Value != null && IsInstanceValid(kv.Value)) _cacheActivos.Add(kv.Value);
		}
		for (int i = _vehiculosLibres.Count - 1; i >= 0; i--)
		{
			var v = _vehiculosLibres[i];
			if (v == null || !IsInstanceValid(v)) { _vehiculosLibres.RemoveAt(i); continue; }
			if (!_cacheActivos.Contains(v)) _cacheActivos.Add(v);
		}
		return _cacheActivos;
	}

	public VehiculoUrbano ObtenerVehiculoCercanoParaSubir(Vector3 pos, float maxDist)
	{
		VehiculoUrbano mejor = null;
		float bestSq = maxDist * maxDist;
		foreach (var v in ObtenerVehiculosActivos())
		{
			if (v.Destruido || v.Ardiendo || v.OcupadoPorJugador) continue;
			float reach = v.EsAutobus ? (maxDist + 2.8f) : (maxDist + 0.9f);
			float dSq = v.GlobalPosition.DistanceSquaredTo(pos);
			if (dSq <= reach * reach && dSq < bestSq)
			{
				bestSq = dSq;
				mejor = v;
			}
		}
		return mejor;
	}

	/// <summary>
	/// Devuelve un vehículo aleatorio (ya sea un auto NPC circulando en tráfico o uno instanciado
	/// en cualquier calle o parqueo al azar del mapa) para el spawn/respawn aleatorio universal del avatar.
	/// </summary>
	public VehiculoUrbano ObtenerOCrearVehiculoAleatorioParaSpawn(Random rng, out bool eraTraficoNpc)
	{
		eraTraficoNpc = false;
		rng ??= _rngSesion ?? new Random();

		// 1. 45% de probabilidad: tomar directamente un carro NPC vivo del tráfico si hay alguno intacto
		if (_trafico.Count > 0 && rng.NextDouble() < 0.45)
		{
			int start = rng.Next(_trafico.Count);
			for (int k = 0; k < _trafico.Count; k++)
			{
				var cand = _trafico[(start + k) % _trafico.Count].Veh;
				if (cand != null && IsInstanceValid(cand) && !cand.Destruido && !cand.Ardiendo && !cand.OcupadoPorJugador && !cand.EsAutobus)
				{
					eraTraficoNpc = true;
					return cand;
				}
			}
		}

		// 2. Instanciar un auto aleatorio en CUALQUIER tramo de calle del mapa entero (100% aleatorio por toda La Coromoto)
		if (_segmentosCalle.Count > 0)
		{
			VehiculoUrbano.TipoVehiculoUrbano[] tipos =
			{
				VehiculoUrbano.TipoVehiculoUrbano.Sedan,
				VehiculoUrbano.TipoVehiculoUrbano.Hatchback,
				VehiculoUrbano.TipoVehiculoUrbano.Compact,
				VehiculoUrbano.TipoVehiculoUrbano.SUV,
				VehiculoUrbano.TipoVehiculoUrbano.Pickup,
				VehiculoUrbano.TipoVehiculoUrbano.Minivan,
				VehiculoUrbano.TipoVehiculoUrbano.Offroad,
				VehiculoUrbano.TipoVehiculoUrbano.Sport,
			};

			for (int intento = 0; intento < 8; intento++)
			{
				var seg = _segmentosCalle[rng.Next(_segmentosCalle.Count)];
				var tipo = tipos[rng.Next(tipos.Length)];
				var spec = VehiculoUrbano.ObtenerSpec(tipo);
				bool invertir = rng.Next(2) == 0;
				Vector2 a = invertir ? seg.B : seg.A;
				Vector2 b = invertir ? seg.A : seg.B;
				Vector2 dir = (b - a).Normalized();
				Vector2 right = new Vector2(-dir.Y, dir.X);
				float laneOff = CalcularOffsetCarrilSeguro(seg.HalfWidthAsfalto, spec.Dim.X);
				float frac = 0.20f + (float)rng.NextDouble() * 0.60f;
				Vector2 p2 = a.Lerp(b, frac) + right * laneOff;
				float yaw = Mathf.Atan2(-dir.X, -dir.Y);
				if (_mundo != null && !_mundo.ObbDentroDeCalzadaLibre(p2, yaw, spec.Dim.X * 0.5f, spec.Dim.Z * 0.5f, 0.08f, permitirEnPatioGasolinera: false))
					continue;

				float sy = ObtenerAlturaAsfaltoExacta(GetWorld3D()?.DirectSpaceState, p2.X, p2.Y);
				Vector3 posSpawn = new Vector3(p2.X, sy + 0.08f, p2.Y);
				var col = VehiculoUrbano.ColoresPintura[rng.Next(VehiculoUrbano.ColoresPintura.Length)];
				var veh = InstanciarVehiculo(tipo, posSpawn, yaw, col, dormido: false, conConductorNpc: false);
				if (veh != null)
				{
					if (!_vehiculosLibres.Contains(veh)) _vehiculosLibres.Add(veh);
					eraTraficoNpc = true;
					return veh;
				}
			}
		}

		// 3. Fallback: cualquier vehículo urbano activo intacto
		var activos = ObtenerVehiculosActivos();
		if (activos.Count > 0)
		{
			int start = rng.Next(activos.Count);
			for (int k = 0; k < activos.Count; k++)
			{
				var cand = activos[(start + k) % activos.Count];
				if (cand != null && IsInstanceValid(cand) && !cand.Destruido && !cand.Ardiendo && !cand.OcupadoPorJugador && !cand.EsAutobus)
				{
					return cand;
				}
			}
		}
		return null;
	}

	public void AplicarExplosionAVehiculos(
		Vector3 centro,
		float radio,
		float danoMax,
		float fuerzaImpulso,
		GestorDestruccion gestor,
		GestorDestruccion.OrigenExplosion origen = GestorDestruccion.OrigenExplosion.Estandar,
		VehiculoUrbano vehiculoOrigen = null)
	{
		bool esExplosivoPesado = origen == GestorDestruccion.OrigenExplosion.CoheteRpg
			|| origen == GestorDestruccion.OrigenExplosion.Atgm
			|| origen == GestorDestruccion.OrigenExplosion.C4
			|| origen == GestorDestruccion.OrigenExplosion.Granada
			|| origen == GestorDestruccion.OrigenExplosion.GranadaAt
			|| origen == GestorDestruccion.OrigenExplosion.CanonTanque
			|| origen == GestorDestruccion.OrigenExplosion.GasolineraColosal
			|| origen == GestorDestruccion.OrigenExplosion.AtaqueSatelite;

		float rMax = radio + 3.2f;
		// Copiar snapshot para poder desintegrar/QueueFree vehículos dentro del bucle sin mutar la colección iterada
		var snapshot = new List<VehiculoUrbano>(ObtenerVehiculosActivos());
		for (int i = 0; i < snapshot.Count; i++)
		{
			var v = snapshot[i];
			if (v == null || !IsInstanceValid(v) || v == vehiculoOrigen || v.Desintegrado) continue;

			// Distancia real a la superficie del volumen 3D orientado del vehículo (preciso tanto en Compactos como en el Bus de 10.4m!)
			Vector3 localC = v.GlobalTransform.AffineInverse() * centro;
			Vector3 half = new Vector3(v.Spec.Dim.X * 0.5f, v.Spec.Dim.Y * 0.5f, v.Spec.Dim.Z * 0.5f);
			Vector3 clamped = new Vector3(
				Mathf.Clamp(localC.X, -half.X, half.X),
				Mathf.Clamp(localC.Y, 0.0f, v.Spec.Dim.Y),
				Mathf.Clamp(localC.Z, -half.Z, half.Z)
			);
			Vector3 puntoSup = v.GlobalTransform * clamped;
			float distSup = puntoSup.DistanceTo(centro);
			if (distSup > rMax) continue;

			float falloff = Mathf.Clamp(1.0f - distSup / rMax, 0.08f, 1.0f);
			float dano = danoMax * (0.38f + 0.62f * falloff);
			Vector3 refP = v.GlobalPosition + Vector3.Up * (v.Spec.Dim.Y * 0.5f);
			Vector3 dirEmp = refP - centro;
			dirEmp = dirEmp.LengthSquared() > 0.01f ? dirEmp.Normalized() : Vector3.Up;
			Vector3 emp = dirEmp * (fuerzaImpulso * falloff * 1.45f) + Vector3.Up * (9.0f * falloff);

			// Impacto directo o cercano de misil (RPG/ATGM), C4, granada, cañonazo 125mm, gasolinera o satélite:
			// ¡Vuela en pedazos TANTO a vehículos destruidos como a vehículos completamente intactos (0 daño)!
			bool voladuraDirecta = esExplosivoPesado && (distSup <= Mathf.Max(3.4f, radio * 0.72f) || dano >= 135.0f);
			v.RecibirImpactoExplosivo(dano, centro, emp, voladuraDirecta, esExplosivoPesado, gestor);
		}
	}

	public bool AplicarBarridoTanque(Vector3 posTanque, Vector3 dirMov, float radioCasco, float rapidez, GestorDestruccion gestor)
	{
		bool golpeoAlgo = false;
		Vector3 focoFrente = posTanque + dirMov * 2.4f;
		foreach (var v in ObtenerVehiculosActivos())
		{
			if (v.Destruido) continue;
			float margen = v.EsAutobus ? (radioCasco + 2.6f) : (radioCasco + 1.4f);
			float rSq = margen * margen;
			float d1Sq = new Vector2(v.GlobalPosition.X - posTanque.X, v.GlobalPosition.Z - posTanque.Z).LengthSquared();
			float d2Sq = new Vector2(v.GlobalPosition.X - focoFrente.X, v.GlobalPosition.Z - focoFrente.Z).LengthSquared();
			if ((d1Sq <= rSq || d2Sq <= rSq) && Mathf.Abs(v.GlobalPosition.Y - posTanque.Y) <= 4.2f)
			{
				Vector3 emp = (dirMov + Vector3.Up * 0.40f).Normalized() * Mathf.Max(14.0f, rapidez * 2.2f);
				float dmg = v.EsAutobus ? Mathf.Max(55.0f, rapidez * 6.5f) : Mathf.Max(95.0f, rapidez * 10.5f);
				v.RecibirDano(dmg, posTanque, emp, VehiculoUrbano.TipoDanoVehiculo.Tanque, gestor);
				golpeoAlgo = true;
			}
		}
		return golpeoAlgo;
	}

	private static float DistPuntoASegmento2D(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 ab = b - a;
		float l2 = ab.LengthSquared();
		if (l2 < 1e-5f) return p.DistanceTo(a);
		float t = Mathf.Clamp((p - a).Dot(ab) / l2, 0.0f, 1.0f);
		return p.DistanceTo(a + ab * t);
	}

	private bool PuntoEnCorredorMision(Vector2 p2, float margenExtra)
	{
		if (_corredorMisionLibre == null || _corredorMisionLibre.Length < 2) return false;
		float rad = _radioCorredorMision + margenExtra;
		// Despeje extra amplio alrededor del punto de arranque de la pickup
		if (p2.DistanceSquaredTo(_corredorMisionLibre[0]) <= (rad + 28.0f) * (rad + 28.0f)) return true;
		for (int i = 0; i < _corredorMisionLibre.Length - 1; i++)
		{
			if (DistPuntoASegmento2D(p2, _corredorMisionLibre[i], _corredorMisionLibre[i + 1]) <= rad)
				return true;
		}
		return false;
	}

	/// <summary>
	/// Define el corredor libre de la Misión 01 y retira cualquier carro atravesado frente a la pickup
	/// al arrancar o reintentar para que jamás haya un auto estorbando al inicio ni bloqueando el paso.
	/// </summary>
	public void ConfigurarCorredorMisionLibre(Vector2[] ruta, float radioCorredor = 16.0f)
	{
		_corredorMisionLibre = ruta;
		_radioCorredorMision = Mathf.Max(8.0f, radioCorredor);
		if (ruta == null || ruta.Length < 2) return;

		for (int i = 0; i < _spotsParqueo.Count; i++)
		{
			var sp = _spotsParqueo[i];
			if (sp.Activo != null && IsInstanceValid(sp.Activo) && !sp.Activo.OcupadoPorJugador)
			{
				Vector2 p2 = new Vector2(sp.Activo.GlobalPosition.X, sp.Activo.GlobalPosition.Z);
				if (PuntoEnCorredorMision(p2, margenExtra: 4.0f))
				{
					sp.Activo.QueueFree();
					sp.Activo = null;
				}
			}
		}
		for (int i = _trafico.Count - 1; i >= 0; i--)
		{
			var v = _trafico[i].Veh;
			if (v == null || !IsInstanceValid(v)) { _trafico.RemoveAt(i); continue; }
			if (v.OcupadoPorJugador) continue;
			Vector2 p2 = new Vector2(v.GlobalPosition.X, v.GlobalPosition.Z);
			if (PuntoEnCorredorMision(p2, margenExtra: 6.0f))
			{
				v.QueueFree();
				_trafico.RemoveAt(i);
			}
		}
		for (int i = _vehiculosLibres.Count - 1; i >= 0; i--)
		{
			var v = _vehiculosLibres[i];
			if (v == null || !IsInstanceValid(v)) { _vehiculosLibres.RemoveAt(i); continue; }
			if (v.OcupadoPorJugador) continue;
			Vector2 p2 = new Vector2(v.GlobalPosition.X, v.GlobalPosition.Z);
			if (PuntoEnCorredorMision(p2, margenExtra: 4.0f))
			{
				v.QueueFree();
				_vehiculosLibres.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Barrido frontal exclusivo de la Pickup de misión: si algún auto urbano o chatarra se cruza,
	/// lo aparta violentamente a un costado y devuelve su cuerpo para excluir su colisión (0 frenado, tumbo realista).
	/// </summary>
	public bool BarrerVehiculosPorPickup(
		Vector3 posPickup,
		Vector3 dirMov,
		float velPickup,
		GestorDestruccion gestor,
		out Vector3 puntoImpacto,
		out float ladoImpacto,
		out PhysicsBody3D cuerpoApartado)
	{
		puntoImpacto = posPickup;
		ladoImpacto = 1.0f;
		cuerpoApartado = null;
		Vector3 right = new Vector3(-dirMov.Z, 0.0f, dirMov.X);
		Vector3 focoFrente = posPickup + dirMov * 3.1f;

		foreach (var v in ObtenerVehiculosActivos())
		{
			if (v == null || !IsInstanceValid(v) || v.OcupadoPorJugador) continue;
			float margen = v.EsAutobus ? 5.6f : 3.9f;
			float d1 = new Vector2(v.GlobalPosition.X - posPickup.X, v.GlobalPosition.Z - posPickup.Z).Length();
			float d2 = new Vector2(v.GlobalPosition.X - focoFrente.X, v.GlobalPosition.Z - focoFrente.Z).Length();
			if ((d1 <= margen || d2 <= margen) && Mathf.Abs(v.GlobalPosition.Y - posPickup.Y) <= 4.0f)
			{
				Vector3 toCar = v.GlobalPosition - posPickup;
				float lado = toCar.Dot(right) >= 0.0f ? 1.0f : -1.0f;
				Vector3 emp = (right * lado * 1.15f + dirMov * 0.65f + Vector3.Up * 0.42f).Normalized() * Mathf.Max(14.0f, velPickup * 0.85f);
				v.Freeze = false;
				v.LinearVelocity = emp;
				v.AngularVelocity = new Vector3((float)GD.RandRange(-2.0, 2.0), lado * 3.2f, -lado * 2.4f);
				if (!v.Destruido)
				{
					v.RecibirDano(65.0f, posPickup + dirMov * 2.2f, emp, VehiculoUrbano.TipoDanoVehiculo.Choque, gestor);
				}
				puntoImpacto = v.GlobalPosition + Vector3.Up * 0.8f;
				ladoImpacto = lado;
				cuerpoApartado = v;
				return true;
			}
		}
		return false;
	}

	private void ActualizarAudioTraficoCalle()
	{
		var audio = _gestor?.Audio;
		if (audio == null) return;
		var cam = GetViewport()?.GetCamera3D();
		Vector3 refPos = cam != null && IsInstanceValid(cam)
			? cam.GlobalPosition
			: (_jugador != null && IsInstanceValid(_jugador) ? _jugador.GlobalPosition : Vector3.Zero);

		_candAudioCalle.Clear();
		const float maxCarDistSq = 60.0f * 60.0f;
		for (int i = 0; i < _trafico.Count; i++)
		{
			var v = _trafico[i].Veh;
			if (v == null || !IsInstanceValid(v) || v.Destruido || v.OcupadoPorJugador || v.Freeze) continue;
			float kmh = v.VelocidadKmh;
			if (kmh < 2.2f) continue;
			float dSq = v.GlobalPosition.DistanceSquaredTo(refPos);
			if (dSq <= maxCarDistSq)
			{
				float vNorm = Mathf.Clamp(kmh / 52.0f, 0.08f, 1.0f);
				_candAudioCalle.Add((dSq, v.GlobalPosition + Vector3.Up * 0.8f, vNorm));
			}
		}
		if (_candAudioCalle.Count > 1)
		{
			_candAudioCalle.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
		}
		_topAudioCalle.Clear();
		for (int i = 0; i < _candAudioCalle.Count && i < 3; i++)
		{
			_topAudioCalle.Add((_candAudioCalle[i].Pos, _candAudioCalle[i].VelNorm));
		}

		bool busActivo = false;
		Vector3 posBus = Vector3.Zero;
		float velNormBus = 0.0f;
		var bus = Autobus?.Bus;
		if (bus != null && IsInstanceValid(bus) && !bus.Destruido && !bus.OcupadoPorJugador && !bus.Freeze && bus.TieneConductorNpc)
		{
			if (bus.GlobalPosition.DistanceSquaredTo(refPos) <= 88.0f * 88.0f)
			{
				busActivo = true;
				posBus = bus.GlobalPosition + Vector3.Up * 1.4f;
				velNormBus = Mathf.Clamp(bus.VelocidadKmh / 42.0f, 0.05f, 1.0f);
			}
		}

		audio.ActualizarAudioTraficoCalle3D(_topAudioCalle, busActivo, posBus, velNormBus);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_acumStreaming += dt;
		float intStream = _esMovil ? 1.85f : (_esGpuIntegrada ? 1.45f : 1.15f);
		if (_acumStreaming >= intStream)
		{
			_acumStreaming = 0.0f;
			ActualizarStreamingParqueados();
		}
		ActualizarSpawnsTraficoEnProcess(dt);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_acumTrafico += dt;
		if (_acumTrafico >= (_esMovil ? 0.085f : (_esGpuIntegrada ? 0.060f : 0.03f)))
		{
			ActualizarTraficoNpc(_acumTrafico);
			_acumTrafico = 0.0f;
		}

		_acumAudioCalle += dt;
		if (_acumAudioCalle >= (_esMovil ? 0.20f : (_esGpuIntegrada ? 0.16f : 0.08f)))
		{
			ActualizarAudioTraficoCalle();
			_acumAudioCalle = 0.0f;
		}
	}
}

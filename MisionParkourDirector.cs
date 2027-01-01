using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// SIDE QUEST: "PARKOUR EN TECHOS DE MARACAY (VS RIVALES NPC)".
/// - 100% EN AZOTEAS / TECHOS (CERO respaldo callejero ni bajada al pavimento!).
/// - Circuito largo configurable (12 / 18 / 24 techos conectados sobre el skyline real de Maracay).
/// - Obstáculos físicos reales sobre los techos: Vallas de salto, Barras bajas de deslizamiento/roll,
///   Muros escalables (ClimbUp_1m), Bloques de ritmo, Saltos obligatorios entre azoteas,
///   Trampolines impulsores balísticos y Atajos de riesgo/recompensa.
/// - Flechas 3D luminosas animadas tanto sobre los techos como en el AIRE trazando las parábolas de salto.
/// - Sistema de FLOW con ventaja real (+velocidad y +altura de salto hasta ×5 + turbo en aros/atajos).
/// - Combate cuerpo a cuerpo activo: los rivales NPC te buscan y atacan durante la carrera para pelear en los techos.
/// </summary>
public partial class MisionParkourDirector : Node3D
{
	public enum EstadoCarrera
	{
		Configuracion = 0,
		CuentaRegresiva = 1,
		Corriendo = 2,
		Resultados = 3,
	}

	private struct FlechaGuia
	{
		public MeshInstance3D Mesh;
		public StandardMaterial3D Mat;
		public int SegmentoIdx;
		public int OrdenEnSegmento;
		public Vector3 BasePos;
		public bool EsAerea;
	}

	private struct ImpulsorBalistico
	{
		public Vector3 Pos;
		public float Radio;
		public Vector3 VelocidadLanzamiento;
		public string Etiqueta;
	}

	private struct ZonaBonusParkour
	{
		public Vector3 Pos;
		public float RadioXZ;
		public float MinY;
		public float MaxY;
		public string Nombre;
		public int Puntos;
		public bool DaTurbo;
		public bool RequiereSlide;
		public bool Activada;
		public Node3D Visual;
	}

	public EstadoCarrera Estado { get; private set; } = EstadoCarrera.Configuracion;
	public bool BloqueaMovimiento => Estado != EstadoCarrera.Corriendo;
	public bool PanelUiAbierto => (_panelConfig != null && _panelConfig.Visible) || (_panelResultados != null && _panelResultados.Visible);
	private bool _esMovil = false;

	private Mundo _mundo;
	private Jugador _jugador;
	private Node3D _raizEscena;
	private float _gravedad = 9.8f;

	// Configuración
	private bool _modoContrarreloj = false;
	private int _numRivales = 4;
	private int _dificultadIdx = 1;    // 0=Normal, 1=Pro, 2=Extremo
	private int _longCircuitoIdx = 1;  // 0=12 Techos, 1=18 Techos (default), 2=24 Techos
	private int _climaSelIdx = 0;

	private static readonly int[] OpcionesTechos = { 12, 18, 24 };

	private static readonly (string Label, int Preset)[] ClimasParkour =
	{
		("DÍA CLARO", 0),
		("ATARDECER", 3),
		("NOCHE NEÓN", 6),
		("LLUVIA", 10),
		("NIEVE", 16),
	};

	private static readonly (string Nombre, string Ruta, Color Color)[] CatalogoRivales =
	{
		("AMARA CYBER", AvatarCatalog.RutaParkourAmara5, new Color(0.28f, 0.96f, 1.00f)),
		("AMARA URBAN", AvatarCatalog.RutaParkourAmara7, new Color(1.00f, 0.42f, 0.86f)),
		("BRAVO", "res://assets/models/avatars/avatar_02.glb", new Color(0.32f, 1.00f, 0.56f)),
		("CHARLIE", "res://assets/models/avatars/avatar_03.glb", new Color(1.00f, 0.68f, 0.24f)),
		("DELTA", "res://assets/models/avatars/avatar_04.glb", new Color(0.36f, 0.36f, 0.36f)),
		("ECO", "res://assets/models/avatars/avatar_05.glb", new Color(0.76f, 0.52f, 1.00f)),
	};

	// Ruta y escena 100% en techos
	private readonly List<Mundo.EdificioRegistro> _edificiosRuta = new();
	private readonly List<Vector3> _checkpoints = new();
	private readonly List<float> _cpYaws = new();
	private readonly List<ParkourRivalNpc.WaypointParkour> _waypointsRivales = new();
	private readonly List<ParkourRivalNpc> _rivales = new();
	private readonly List<ImpulsorBalistico> _impulsores = new();
	private readonly List<ZonaBonusParkour> _zonasBonus = new();
	private readonly List<FlechaGuia> _flechasGuia = new();

	private Node3D _aroCheckpoint;
	private Label3D _lblAroCheckpoint;
	private Node3D _arcoMetaFinal;

	private int _cpActivoIdx = 1;
	private int _puestoActual = 1;
	private float _tiempoCarrera = 0.0f;
	private float _penalizacionSeg = 0.0f;
	private float _cuentaRegresiva = 0.0f;
	private float _cooldownTrampolin = 0.0f;
	private float _relojAnim = 0.0f;
	private int _puntosFlow = 0;
	private int _multFlow = 1;
	private float _timerFlow = 0.0f;
	private float _turboSurgeTimer = 0.0f;
	private string _ultAcrobacia = "";
	private float _timerUltAcrobacia = 0.0f;
	private float _longitudTotalMetros = 0.0f;

	// UI
	private CanvasLayer _capaUi;
	private PanelContainer _panelConfig;
	private PanelContainer _panelResultados;
	private Control _overlayHud;
	private Label _lblResTitulo;
	private Label _lblResRango;
	private Label _lblResDetalle;
	private Label _lblResumenRuta;
	private readonly List<Button> _btnsModo = new();
	private readonly List<Button> _btnsLong = new();
	private readonly List<Button> _btnsRivales = new();
	private readonly List<Button> _btnsDif = new();
	private readonly List<Button> _btnsClima = new();

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_gravedad = Mathf.Max(9.8f, ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle());
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile") || DisplayServer.IsTouchscreenAvailable();
		Name = "MisionParkourDirector";

		if (_jugador != null)
		{
			_jugador.ConfigurarModoMisionParkour(true);
			_jugador.AlEjecutarAcrobaciaParkour += OnAcrobaciaJugador;
		}

		ConstruirUi();
		ReconstruirCircuitoYPosicionar(conRivales: true);
		AbrirConfiguracion();
	}

	public override void _ExitTree()
	{
		if (_jugador != null && IsInstanceValid(_jugador))
		{
			_jugador.AlEjecutarAcrobaciaParkour -= OnAcrobaciaJugador;
			_jugador.MultiplicadorFlowParkour = 1.0f;
			_jugador.ConfigurarModoMisionParkour(false);
		}
	}

	public void AbrirConfiguracionDesdePausa()
	{
		AbrirConfiguracion();
	}

	private void AbrirConfiguracion()
	{
		Estado = EstadoCarrera.Configuracion;
		if (_jugador != null) _jugador.MultiplicadorFlowParkour = 1.0f;
		foreach (var r in _rivales)
			if (r != null && IsInstanceValid(r)) r.CarreraIniciada = false;
		if (_panelConfig != null) _panelConfig.Visible = true;
		if (_panelResultados != null) _panelResultados.Visible = false;
		RefrescarEstilosConfig();
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	private void IniciarCarrera()
	{
		AplicarClimaSeleccionado();
		ReconstruirCircuitoYPosicionar(conRivales: !_modoContrarreloj);

		_cpActivoIdx = _checkpoints.Count > 1 ? 1 : 0;
		_tiempoCarrera = 0.0f;
		_penalizacionSeg = 0.0f;
		_puntosFlow = 0;
		_multFlow = 1;
		_timerFlow = 0.0f;
		_turboSurgeTimer = 0.0f;
		_ultAcrobacia = "";
		_timerUltAcrobacia = 0.0f;
		_cooldownTrampolin = 0.0f;
		_cuentaRegresiva = 2.6f;
		Estado = EstadoCarrera.CuentaRegresiva;

		if (_jugador != null) _jugador.MultiplicadorFlowParkour = 1.0f;
		if (_checkpoints.Count > 0)
		{
			_jugador?.RegistrarCheckpointMision(_checkpoints[0], _cpYaws[0], "Salida Azotea #1");
		}
		ActualizarAroCheckpoint();
		if (_panelConfig != null) _panelConfig.Visible = false;
		if (_panelResultados != null) _panelResultados.Visible = false;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	private void AplicarClimaSeleccionado()
	{
		if (_mundo?.Clima == null) return;
		int preset = ClimasParkour[Mathf.Clamp(_climaSelIdx, 0, ClimasParkour.Length - 1)].Preset;
		_mundo.Clima.AplicarPresetClimaExacto(preset);
	}

	private void LimpiarEscena()
	{
		_edificiosRuta.Clear();
		_checkpoints.Clear();
		_cpYaws.Clear();
		_waypointsRivales.Clear();
		_rivales.Clear();
		_impulsores.Clear();
		_zonasBonus.Clear();
		_flechasGuia.Clear();
		_aroCheckpoint = null;
		_lblAroCheckpoint = null;
		_arcoMetaFinal = null;
		_longitudTotalMetros = 0.0f;
		if (_raizEscena != null && IsInstanceValid(_raizEscena)) _raizEscena.QueueFree();
		_raizEscena = null;
	}

	/// <summary>
	/// Calcula la cota exacta y segura de la cubierta / plataforma de parkour sobre la azotea de un edificio.
	/// Funciona analíticamente a cualquier distancia del mapa sin depender de chunks Jolt aún sin cargar.
	/// </summary>
	private static float ObtenerAlturaDeckAzotea(Mundo.EdificioRegistro ed)
	{
		if (ed == null) return 6.0f;
		if (ed.RoofStyle == 0)
		{
			// Azotea plana de concreto: deck a ras de la losa + ligero margen para superar irregularidades
			return ed.TopY + 0.14f;
		}
		// Techo inclinado (teja o zinc): plataforma elevada de andamiaje parkour sobre la cumbrera real
		float cumbrera = Mundo.ObtenerAlturaFiloBordeTecho(ed, ed.CentroXZ);
		return Mathf.Max(ed.TopY + 0.45f, cumbrera + 0.25f);
	}

	private static float DistanciaMinBordeXZ(Mundo.EdificioRegistro a, Mundo.EdificioRegistro b)
	{
		if (a.Footprint == null || b.Footprint == null) return a.CentroXZ.DistanceTo(b.CentroXZ);
		float best = float.MaxValue;
		for (int i = 0; i < a.Footprint.Length; i++)
		{
			Vector2 pa = a.Footprint[i];
			for (int j = 0; j < b.Footprint.Length; j++)
			{
				float d = pa.DistanceTo(b.Footprint[j]);
				if (d < best) best = d;
			}
		}
		return best;
	}

	/// <summary>
	/// Construye un circuito 100% EN TECHOS buscando la mejor cadena de N azoteas reales conectadas
	/// (priorizando losas planas RoofStyle == 0 y usando andamiajes aéreos de azotea en techos adyacentes).
	/// JAMÁS recurre al pavimento ni a calles del suelo.
	/// </summary>
	private List<Mundo.EdificioRegistro> GenerarCadenaAzoteas(int objetivoTechos, Random rng)
	{
		var todos = _mundo?.ObtenerTodosEdificiosValidos(32.0f) ?? new List<Mundo.EdificioRegistro>();
		var elegibles = new List<Mundo.EdificioRegistro>(todos.Count);
		foreach (var ed in todos)
		{
			if (ed == null || ed.Destruido) continue;
			if (ed.Id == 4 || ed.Id == 517 || ed.Id == 519 || ed.Id == 521) continue;
			if (ed.Alto < 3.5f || ed.Area < 32.0f) continue;
			if ((ed.MaxX - ed.MinX) < 4.5f || (ed.MaxZ - ed.MinZ) < 4.5f) continue;
			if (ed.Footprint == null || ed.Footprint.Length < 3) continue;
			elegibles.Add(ed);
		}
		if (elegibles.Count == 0) return new List<Mundo.EdificioRegistro>();

		// Construir adyacencia rápida por cercanía (usando chunks espaciales de Mundo)
		var adj = new Dictionary<int, List<(Mundo.EdificioRegistro Vec, float GapBorde)>>(elegibles.Count);
		var porId = new Dictionary<int, Mundo.EdificioRegistro>(elegibles.Count);
		foreach (var ed in elegibles) porId[ed.Id] = ed;

		foreach (var ed in elegibles)
		{
			var lista = new List<(Mundo.EdificioRegistro, float)>(12);
			Vector3 cen = new Vector3(ed.CentroXZ.X, ed.TopY, ed.CentroXZ.Y);
			foreach (var vec in _mundo.ObtenerEdificiosCercanosEnChunks(cen, 46.0f))
			{
				if (vec == null || vec.Id == ed.Id || !porId.ContainsKey(vec.Id)) continue;
				float dc = ed.CentroXZ.DistanceTo(vec.CentroXZ);
				if (dc < 6.5f || dc > 44.0f) continue;
				float dy = Mathf.Abs(ObtenerAlturaDeckAzotea(vec) - ObtenerAlturaDeckAzotea(ed));
				if (dy > 7.2f) continue;
				float gap = DistanciaMinBordeXZ(ed, vec);
				if (gap < 0.8f || gap > 23.0f) continue;
				lista.Add((vec, gap));
			}
			adj[ed.Id] = lista;
		}

		// Elegir semillas bien conectadas (preferir edificios con techo plano y >= 3 vecinos)
		var semillas = new List<Mundo.EdificioRegistro>();
		foreach (var ed in elegibles)
		{
			if (adj[ed.Id].Count >= 3) semillas.Add(ed);
		}
		if (semillas.Count == 0) semillas.AddRange(elegibles);

		List<Mundo.EdificioRegistro> mejorCadena = new();
		float mejorPuntajeCadena = -1e9f;

		int intentos = Math.Min(36, semillas.Count);
		for (int t = 0; t < intentos; t++)
		{
			var inicio = semillas[rng.Next(semillas.Count)];
			var cadena = new List<Mundo.EdificioRegistro>(objetivoTechos) { inicio };
			var usados = new HashSet<int> { inicio.Id };
			Vector2 dirPrev = Vector2.Zero;
			int planosCount = inicio.RoofStyle == 0 ? 1 : 0;
			float distAcum = 0.0f;

			for (int paso = 1; paso < objetivoTechos; paso++)
			{
				var actual = cadena[cadena.Count - 1];
				Mundo.EdificioRegistro mejorSig = null;
				float mejorScore = -1e9f;

				if (!adj.TryGetValue(actual.Id, out var vecinos)) break;
				foreach (var (vec, gap) in vecinos)
				{
					if (usados.Contains(vec.Id)) continue;
					Vector2 dVec = vec.CentroXZ - actual.CentroXZ;
					float dLen = dVec.Length();
					if (dLen < 5.0f) continue;
					Vector2 dNorm = dVec / dLen;

					// Favorecer continuidad hacia adelante (circuito fluido sin zigzags cerrados),
					// techos planos (RoofStyle == 0), brechas emocionantes (4m..13m) y buena conectividad futura
					float score = adj[vec.Id].Count * 1.4f;
					if (vec.RoofStyle == 0) score += 7.5f;
					if (gap >= 3.2f && gap <= 12.5f) score += 4.5f;
					else if (gap > 16.0f) score -= 2.5f;
					if (dirPrev.LengthSquared() > 0.01f)
					{
						float dot = dirPrev.Dot(dNorm);
						score += dot * 8.0f; // Premia avanzar sin volver atrás
						if (dot < -0.35f) score -= 12.0f;
					}
					score += (float)rng.NextDouble() * 4.5f;

					if (score > mejorScore)
					{
						mejorScore = score;
						mejorSig = vec;
					}
				}

				if (mejorSig == null) break;
				dirPrev = (mejorSig.CentroXZ - actual.CentroXZ).Normalized();
				distAcum += actual.CentroXZ.DistanceTo(mejorSig.CentroXZ);
				if (mejorSig.RoofStyle == 0) planosCount++;
				cadena.Add(mejorSig);
				usados.Add(mejorSig.Id);
			}

			float puntajeTotal = cadena.Count * 100.0f + planosCount * 6.0f + distAcum * 0.08f;
			if (puntajeTotal > mejorPuntajeCadena)
			{
				mejorPuntajeCadena = puntajeTotal;
				mejorCadena = cadena;
			}
			if (cadena.Count >= objetivoTechos && planosCount >= objetivoTechos / 3 && t >= 10)
			{
				break;
			}
		}

		return mejorCadena;
	}

	private Vector3 CalcularVelocidadBalistica(Vector3 desde, Vector3 hasta, float alturaExtraApex)
	{
		Vector3 delta = hasta - desde;
		Vector3 deltaXZ = new Vector3(delta.X, 0.0f, delta.Z);
		float distXZ = Mathf.Max(1.0f, deltaXZ.Length());
		float yApex = Mathf.Max(desde.Y, hasta.Y) + Mathf.Clamp(alturaExtraApex, 1.8f, 5.8f);
		float hSub = Mathf.Max(0.8f, yApex - desde.Y);
		float hBaj = Mathf.Max(0.8f, yApex - hasta.Y);
		float g = _gravedad;
		float vy = Mathf.Sqrt(2.0f * g * hSub);
		float tSub = vy / g;
		float tBaj = Mathf.Sqrt(2.0f * hBaj / g);
		float tTotal = Mathf.Max(0.45f, tSub + tBaj);
		Vector3 vHoriz = deltaXZ / tTotal;
		return new Vector3(vHoriz.X, vy, vHoriz.Z);
	}

	private void ReconstruirCircuitoYPosicionar(bool conRivales)
	{
		LimpiarEscena();
		_raizEscena = new Node3D { Name = "CircuitoParkourTechos" };
		AddChild(_raizEscena);

		int objetivoTechos = OpcionesTechos[Mathf.Clamp(_longCircuitoIdx, 0, OpcionesTechos.Length - 1)];
		var rng = new Random(Guid.NewGuid().GetHashCode() ^ (int)GD.Randi());
		var cadena = GenerarCadenaAzoteas(objetivoTechos, rng);

		// Jamás usar calles del suelo: si el mapa no estuviera cargado, construir skyline de emergencia a 12m de altura
		if (cadena.Count < 2)
		{
			TelemetriaLive.Warn("PARKOUR", "Menos de 2 edificios disponibles; construyendo skyline elevado de respaldo.");
			Vector3 baseSky = new Vector3(-80.0f, 12.0f, 140.0f);
			for (int k = 0; k < objetivoTechos; k++)
			{
				Vector3 p = baseSky + new Vector3(k * 16.0f, (k % 3) * 1.4f, Mathf.Sin(k * 0.7f) * 9.0f);
				ConstruirPlataformaAzotea(p, 5.0f, 5.0f, 0.0f, k == 0 || k == objetivoTechos - 1);
				_checkpoints.Add(p + Vector3.Up * 0.14f);
				_cpYaws.Add(-Mathf.Pi * 0.5f);
			}
		}
		else
		{
			foreach (var ed in cadena)
			{
				_edificiosRuta.Add(ed);
				float yDeck = ObtenerAlturaDeckAzotea(ed);
				_checkpoints.Add(new Vector3(ed.CentroXZ.X, yDeck, ed.CentroXZ.Y));
			}

			for (int i = 0; i < _checkpoints.Count; i++)
			{
				float yaw = 0.0f;
				if (i + 1 < _checkpoints.Count)
				{
					Vector3 d = _checkpoints[i + 1] - _checkpoints[i];
					yaw = Mathf.Atan2(-d.X, -d.Z);
				}
				else if (i > 0)
				{
					Vector3 d = _checkpoints[i] - _checkpoints[i - 1];
					yaw = Mathf.Atan2(-d.X, -d.Z);
				}
				_cpYaws.Add(yaw);
			}

			// Construir plataformas de azotea, obstáculos físicos, saltos obligatorios, impulsores balísticos, atajos y flechas 3D aéreas + en techos!
			var pEntradas = new Vector3[_checkpoints.Count];
			var pSalidas = new Vector3[_checkpoints.Count];

			for (int i = 0; i < _checkpoints.Count; i++)
			{
				var ed = _edificiosRuta[i];
				Vector3 cp = _checkpoints[i];
				bool esExtremo = (i == 0 || i == _checkpoints.Count - 1);

				// Plataforma sólida de azotea en cada checkpoint (garantiza pies firmes en techos planos o inclinados desde el frame 1!)
				ConstruirPlataformaAzotea(cp, esExtremo ? 5.2f : 4.0f, esExtremo ? 5.2f : 4.0f, _cpYaws[i], esExtremo);

				if (i > 0)
				{
					Vector2 bIn = BuscarPuntoBordeInterior(ed, _edificiosRuta[i - 1].CentroXZ, 0.55f);
					pEntradas[i] = new Vector3(bIn.X, cp.Y, bIn.Y);
				}
				else
				{
					pEntradas[i] = cp;
				}

				if (i + 1 < _checkpoints.Count)
				{
					Vector2 bOut = BuscarPuntoBordeInterior(ed, _edificiosRuta[i + 1].CentroXZ, 0.55f);
					pSalidas[i] = new Vector3(bOut.X, cp.Y, bOut.Y);
				}
				else
				{
					pSalidas[i] = cp;
				}
			}

			// Recorrer todos los techos y construir pasarelas sobre techo + obstáculos + cruces aéreos entre techos
			for (int i = 0; i < _checkpoints.Count; i++)
			{
				Vector3 cp = _checkpoints[i];
				_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
				{
					Pos = cp + Vector3.Up * 0.06f,
					Tipo = ParkourRivalNpc.TipoSegmento.Correr,
					CheckpointIdx = i,
				});

				if (i + 1 >= _checkpoints.Count) break;

				Vector3 pOut = pSalidas[i];
				Vector3 pNextIn = pEntradas[i + 1];
				Vector3 cpNext = _checkpoints[i + 1];
				_longitudTotalMetros += cp.DistanceTo(cpNext);

				// 1. Pista sobre el techo actual (cp -> pOut) con OBSTÁCULOS DE PARKOUR REALES!
				float distSobreTecho = new Vector2(pOut.X - cp.X, pOut.Z - cp.Z).Length();
				if (distSobreTecho >= 2.2f)
				{
					// Pista sólida de cubierta desde CP hasta borde de despegue (supera parapetos y tinacos)
					ConstruirPistaTecho(cp, pOut, 3.0f);
				}

				if (distSobreTecho >= 4.6f && i > 0)
				{
					int tipoObs = i % 4;
					Vector3 midObs = cp.Lerp(pOut, 0.52f);
					Vector3 dirTecho = new Vector3(pOut.X - cp.X, 0.0f, pOut.Z - cp.Z).Normalized();
					Vector3 preObs = midObs - dirTecho * 1.45f;
					Vector3 postObs = midObs + dirTecho * 1.45f;

					if (tipoObs == 0)
					{
						// VALLA DE SALTO (0.86m) + trigger de Flow por saltarla
						ConstruirVallaSalto(midObs, dirTecho);
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = preObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Correr, CheckpointIdx = i });
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = postObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Valla, CheckpointIdx = i });
					}
					else if (tipoObs == 1)
					{
						// BARRA BAJA DE DESLIZAMIENTO / ROLL (hueco 1.18m abajo, bloquea si corres parado!)
						ConstruirBarraDeslizamiento(midObs, dirTecho);
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = preObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Correr, CheckpointIdx = i });
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = postObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Deslizar, CheckpointIdx = i });
					}
					else if (tipoObs == 2)
					{
						// MURO DE ESCALADA (1.15m vertical -> activa ClimbUp_1m real + plataforma superior + rampa bajada!)
						ConstruirMuroEscalada(midObs, dirTecho);
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = preObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Correr, CheckpointIdx = i });
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = midObs + Vector3.Up * 1.20f, Tipo = ParkourRivalNpc.TipoSegmento.Escalar, CheckpointIdx = i });
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = postObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Correr, CheckpointIdx = i });
					}
					else
					{
						// BLOQUES ESCALONADOS + CAJA EMPUJABLE
						ConstruirBloquesParkour(midObs, dirTecho);
						_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour { Pos = postObs + Vector3.Up * 0.06f, Tipo = ParkourRivalNpc.TipoSegmento.Valla, CheckpointIdx = i });
					}

					// ATAJO DE RIESGO/RECOMPENSA cada 3 techos: viga estrecha lateral o lanzador atajo que rodea el obstáculo!
					if (i % 3 == 1)
					{
						Vector3 side = new Vector3(-dirTecho.Z, 0.0f, dirTecho.X);
						Vector3 aIni = cp + side * 2.15f;
						Vector3 aFin = pOut + side * 1.85f;
						ConstruirAtajoViga(aIni, aFin, i);
					}
				}

				// Flechas 3D luminosas sobre el techo hacia el borde de salto
				ConstruirFlechasTramo(cp, pOut, i, 3.2f, esAerea: false);

				// 2. CRUCE AÉREO ENTRE TECHO i (pOut) Y TECHO i+1 (pNextIn) — ¡SIEMPRE EN EL AIRE, SIN PUENTES PLANOS ABURRIDOS!
				float gapLen = new Vector2(pNextIn.X - pOut.X, pNextIn.Z - pOut.Z).Length();
				float dyGap = pNextIn.Y - pOut.Y;

				// Zonas visuales de despegue y aterrizaje en ambos bordes de azotea
				ConstruirPadBordeAzotea(pOut, pNextIn, esDespegue: true);
				ConstruirPadBordeAzotea(pNextIn, pOut, esDespegue: false);

				_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
				{
					Pos = pOut + Vector3.Up * 0.08f,
					Tipo = ParkourRivalNpc.TipoSegmento.Correr,
					CheckpointIdx = i,
				});

				if (gapLen <= 5.6f && dyGap <= 0.85f)
				{
					// A) SALTO OBLIGATORIO DIRECTO ENTRE TECHOS (brecha abierta al cielo + flechas 3D en el aire + aro aéreo!)
					float arcoH = Mathf.Clamp(gapLen * 0.28f + 0.85f, 1.35f, 2.6f);
					ConstruirFlechasArcoAereo(pOut, pNextIn, arcoH, i);
					Vector3 pico = pOut.Lerp(pNextIn, 0.5f) + Vector3.Up * (arcoH + 0.45f);
					ConstruirAroBonusAereo(pico, (pNextIn - pOut).Normalized(), "SALTO DE AZOTEA", 140, daTurbo: true);

					_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
					{
						Pos = pNextIn + Vector3.Up * 0.08f,
						Tipo = ParkourRivalNpc.TipoSegmento.SaltoBrecha,
						CheckpointIdx = i + 1,
					});
				}
				else if (gapLen <= 19.5f)
				{
					// B) TRAMPOLÍN IMPULSOR BALÍSTICO (vuelo parabólico exacto al techo siguiente + flechas 3D aéreas + aro turbo!)
					float arcoH = Mathf.Clamp(gapLen * 0.25f + Mathf.Max(0.0f, dyGap) * 0.35f, 2.4f, 5.4f);
					Vector3 velBal = CalcularVelocidadBalistica(pOut, pNextIn + Vector3.Up * 0.35f, arcoH);
					ConstruirImpulsorBalistico(pOut, velBal, pNextIn, $"IMPULSOR AÉREO ({gapLen:F0}m)");
					ConstruirFlechasArcoAereo(pOut, pNextIn, arcoH, i);
					Vector3 pico = pOut.Lerp(pNextIn, 0.5f) + Vector3.Up * (arcoH + 0.55f);
					ConstruirAroBonusAereo(pico, (pNextIn - pOut).Normalized(), "VUELO SOBRE MARACAY", 170, daTurbo: true);

					_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
					{
						Pos = pNextIn + Vector3.Up * 0.08f,
						Tipo = ParkourRivalNpc.TipoSegmento.TrampolinAereo,
						CheckpointIdx = i + 1,
					});
				}
				else
				{
					// C) AVENIDA ANCHA (> 19.5m): Plataforma aérea suspendida a mitad de cielo + DOBLE IMPULSOR BALÍSTICO!
					Vector3 midSky = pOut.Lerp(pNextIn, 0.5f) + Vector3.Up * 1.4f;
					float yawMid = Mathf.Atan2(-(pNextIn.X - pOut.X), -(pNextIn.Z - pOut.Z));
					ConstruirPlataformaAzotea(midSky, 3.8f, 4.2f, yawMid, esDestacada: true);

					float arco1 = Mathf.Clamp(gapLen * 0.14f, 2.2f, 4.2f);
					Vector3 vel1 = CalcularVelocidadBalistica(pOut, midSky + Vector3.Up * 0.35f, arco1);
					ConstruirImpulsorBalistico(pOut, vel1, midSky, "IMPULSOR CIELO 1/2");
					ConstruirFlechasArcoAereo(pOut, midSky, arco1, i);

					Vector3 vel2 = CalcularVelocidadBalistica(midSky, pNextIn + Vector3.Up * 0.35f, arco1);
					ConstruirImpulsorBalistico(midSky, vel2, pNextIn, "IMPULSOR CIELO 2/2");
					ConstruirFlechasArcoAereo(midSky, pNextIn, arco1, i);
					ConstruirAroBonusAereo(midSky + Vector3.Up * 1.45f, (pNextIn - pOut).Normalized(), "DOBLE SALTO AÉREO", 210, daTurbo: true);

					_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
					{
						Pos = midSky + Vector3.Up * 0.10f,
						Tipo = ParkourRivalNpc.TipoSegmento.TrampolinAereo,
						CheckpointIdx = i,
					});
					_waypointsRivales.Add(new ParkourRivalNpc.WaypointParkour
					{
						Pos = pNextIn + Vector3.Up * 0.08f,
						Tipo = ParkourRivalNpc.TipoSegmento.TrampolinAereo,
						CheckpointIdx = i + 1,
					});
				}

				// 3. Pista de aterrizaje sobre el techo siguiente (pNextIn -> cpNext) + flechas sobre techo
				float distEnt = new Vector2(cpNext.X - pNextIn.X, cpNext.Z - pNextIn.Z).Length();
				if (distEnt >= 2.2f)
				{
					ConstruirPistaTecho(pNextIn, cpNext, 3.0f);
				}
				ConstruirFlechasTramo(pNextIn, cpNext, i, 3.2f, esAerea: false);
			}
		}

		if (_lblResumenRuta != null)
		{
			_lblResumenRuta.Text = $"Circuito actual: {_checkpoints.Count} TECHOS · {_longitudTotalMetros:F0} m sobre el skyline · 0% suelo";
		}

		// Marcadores visuales de Checkpoint y META dorada
		ConstruirAroCheckpoint();
		ConstruirArcoMetaFinal();
		_cpActivoIdx = _checkpoints.Count > 1 ? 1 : 0;
		ActualizarAroCheckpoint();

		// Posicionar jugador en la plataforma de salida de la azotea #1 (100% en techo!)
		if (_jugador != null && _checkpoints.Count > 0)
		{
			_jugador.ReposicionarEnParkour(_checkpoints[0] + Vector3.Up * 0.10f, _cpYaws[0]);
		}

		// Spawnear rivales NPC agresivos en carriles separados sobre la misma azotea de salida
		if (conRivales && _waypointsRivales.Count >= 2 && _checkpoints.Count > 0)
		{
			float difVel = _dificultadIdx switch { 0 => 6.6f, 2 => 8.8f, _ => 7.7f };
			Vector3 right0 = new Vector3(Mathf.Cos(_cpYaws[0]), 0.0f, -Mathf.Sin(_cpYaws[0]));
			Vector3 fwd0 = new Vector3(-Mathf.Sin(_cpYaws[0]), 0.0f, -Mathf.Cos(_cpYaws[0]));

			for (int r = 0; r < _numRivales; r++)
			{
				var info = CatalogoRivales[r % CatalogoRivales.Length];
				float tCarril = _numRivales <= 1 ? 0.0f : ((float)r / (_numRivales - 1)) * 2.0f - 1.0f;
				float carril = tCarril * 0.95f;
				if (Mathf.Abs(carril) < 0.32f) carril = (r % 2 == 0) ? -0.58f : 0.58f;

				float lat = ((r % 2 == 0) ? -1.0f : 1.0f) * (1.15f + (r / 2) * 0.72f);
				float lon = 0.55f + (r / 2) * 0.85f;
				Vector3 posR = _checkpoints[0] + right0 * Mathf.Clamp(lat, -2.1f, 2.1f) + fwd0 * Mathf.Clamp(lon, -1.8f, 2.0f) + Vector3.Up * 0.10f;

				var npc = new ParkourRivalNpc();
				_raizEscena.AddChild(npc);
				float velNpc = difVel + (float)GD.RandRange(-0.35, 0.55);
				npc.Inicializar(info.Nombre, info.Ruta, info.Color, _waypointsRivales, posR, _cpYaws[0], velNpc, carril, _rivales, _jugador, OnAcrobaciaJugador, _dificultadIdx);
				_rivales.Add(npc);
			}
		}
	}

	private static Vector2 BuscarPuntoBordeInterior(Mundo.EdificioRegistro ed, Vector2 hacia, float margenInterior)
	{
		if (ed.Footprint == null || ed.Footprint.Length == 0) return ed.CentroXZ;
		Vector2 best = ed.CentroXZ;
		float bestD = float.MaxValue;
		foreach (var v in ed.Footprint)
		{
			float d = v.DistanceTo(hacia);
			if (d < bestD) { bestD = d; best = v; }
		}
		Vector2 aCentro = ed.CentroXZ - best;
		float l = aCentro.Length();
		if (l > margenInterior + 0.3f)
		{
			best += (aCentro / l) * margenInterior;
		}
		return best;
	}

	private void ConstruirPlataformaAzotea(Vector3 centro, float ancho, float largo, float yawRad, bool esDestacada)
	{
		var sb = new StaticBody3D
		{
			CollisionLayer = 1,
			CollisionMask = 0,
			Position = centro - Vector3.Up * 0.12f,
			Rotation = new Vector3(0.0f, yawRad, 0.0f),
		};
		_raizEscena.AddChild(sb);
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(ancho, 0.24f, largo) } });
		sb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(ancho, 0.24f, largo) },
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = esDestacada ? new Color(0.12f, 0.18f, 0.28f) : new Color(0.15f, 0.19f, 0.25f),
				Metallic = 0.42f,
				Roughness = 0.48f,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		Color colTrim = esDestacada ? new Color(1.0f, 0.84f, 0.18f) : new Color(0.20f, 0.96f, 0.82f);
		var matTrim = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = colTrim };
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(ancho + 0.08f, 0.07f, 0.09f) }, Position = new Vector3(0.0f, 0.11f, -largo * 0.5f), MaterialOverride = matTrim, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(ancho + 0.08f, 0.07f, 0.09f) }, Position = new Vector3(0.0f, 0.11f, largo * 0.5f), MaterialOverride = matTrim, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
	}

	private void ConstruirPistaTecho(Vector3 pA, Vector3 pB, float ancho)
	{
		Vector3 d = pB - pA;
		float len = d.Length();
		if (len < 0.8f || len > 42.0f) return;
		Vector3 mid = (pA + pB) * 0.5f - Vector3.Up * 0.10f;
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
		_raizEscena.AddChild(sb);
		Vector3 upRef = Mathf.Abs(d.Normalized().Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
		sb.LookAtFromPosition(mid, pB - Vector3.Up * 0.10f, upRef);
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(ancho, 0.20f, len + 0.5f) } });
		sb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(ancho, 0.20f, len + 0.5f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.17f, 0.22f), Metallic = 0.35f, Roughness = 0.55f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		var matBorde = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.18f, 0.94f, 0.78f) };
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.22f, len + 0.5f) }, Position = new Vector3(-ancho * 0.5f, 0.01f, 0.0f), MaterialOverride = matBorde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.22f, len + 0.5f) }, Position = new Vector3(ancho * 0.5f, 0.01f, 0.0f), MaterialOverride = matBorde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
	}

	private void ConstruirPadBordeAzotea(Vector3 pos, Vector3 mirarA, bool esDespegue)
	{
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
		_raizEscena.AddChild(sb);
		Vector3 dir = new Vector3(mirarA.X - pos.X, 0.0f, mirarA.Z - pos.Z);
		float yaw = dir.LengthSquared() > 0.01f ? Mathf.Atan2(-dir.X, -dir.Z) : 0.0f;
		sb.Position = pos - Vector3.Up * 0.06f;
		sb.Rotation = new Vector3(0.0f, yaw, 0.0f);
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3.1f, 0.16f, 2.2f) } });
		Color col = esDespegue ? new Color(1.0f, 0.52f, 0.12f) : new Color(0.18f, 0.96f, 0.58f);
		sb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(3.1f, 0.16f, 2.2f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.17f, 0.24f), Roughness = 0.45f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		sb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(3.15f, 0.07f, 0.36f) },
			Position = new Vector3(0.0f, 0.08f, -0.92f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = col },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ConstruirVallaSalto(Vector3 pos, Vector3 dirAvance)
	{
		float yaw = Mathf.Atan2(-dirAvance.X, -dirAvance.Z);
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = pos, Rotation = new Vector3(0.0f, yaw, 0.0f) };
		_raizEscena.AddChild(sb);
		var matValla = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.48f, 0.10f) };
		var matPoste = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.20f, 0.26f), Metallic = 0.5f, Roughness = 0.4f };

		// Travesaño horizontal a 0.86m (se salta o hace front-flip por encima!)
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2.85f, 0.86f, 0.24f) }, Position = new Vector3(0.0f, 0.43f, 0.0f) });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.85f, 0.24f, 0.24f) }, Position = new Vector3(0.0f, 0.74f, 0.0f), MaterialOverride = matValla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.86f, 0.26f) }, Position = new Vector3(-1.35f, 0.43f, 0.0f), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.86f, 0.26f) }, Position = new Vector3(1.35f, 0.43f, 0.0f), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new Label3D
		{
			Text = "▲ SALTA",
			Position = new Vector3(0.0f, 1.38f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FixedSize = true,
			PixelSize = 0.0018f,
			FontSize = 24,
			OutlineSize = 5,
			Modulate = new Color(1.0f, 0.68f, 0.22f),
		});

		_zonasBonus.Add(new ZonaBonusParkour
		{
			Pos = pos + Vector3.Up * 1.35f,
			RadioXZ = 1.65f,
			MinY = pos.Y + 0.65f,
			MaxY = pos.Y + 3.2f,
			Nombre = "VALLA SUPERADA",
			Puntos = 115,
			DaTurbo = false,
			RequiereSlide = false,
		});
	}

	private void ConstruirBarraDeslizamiento(Vector3 pos, Vector3 dirAvance)
	{
		float yaw = Mathf.Atan2(-dirAvance.X, -dirAvance.Z);
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = pos, Rotation = new Vector3(0.0f, yaw, 0.0f) };
		_raizEscena.AddChild(sb);
		var matNeon = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.16f, 0.92f, 1.0f) };
		var matPoste = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.18f, 0.24f), Metallic = 0.6f, Roughness = 0.35f };

		// Barrera alta de Y=1.18m a Y=2.26m (bloquea al corredor parado de 1.80m; deja 1.18m libre abajo para Roll/Deslizar!)
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3.0f, 1.08f, 0.30f) }, Position = new Vector3(0.0f, 1.72f, 0.0f) });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.0f, 0.42f, 0.28f) }, Position = new Vector3(0.0f, 1.39f, 0.0f), MaterialOverride = matNeon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.18f, 2.30f, 0.28f) }, Position = new Vector3(-1.45f, 1.15f, 0.0f), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.18f, 2.30f, 0.28f) }, Position = new Vector3(1.45f, 1.15f, 0.0f), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new Label3D
		{
			Text = "▼ DESLIZA / ROLL",
			Position = new Vector3(0.0f, 2.18f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FixedSize = true,
			PixelSize = 0.0018f,
			FontSize = 24,
			OutlineSize = 5,
			Modulate = new Color(0.28f, 0.96f, 1.0f),
		});

		_zonasBonus.Add(new ZonaBonusParkour
		{
			Pos = pos + Vector3.Up * 0.55f,
			RadioXZ = 1.65f,
			MinY = pos.Y - 0.3f,
			MaxY = pos.Y + 1.15f,
			Nombre = "DESLIZAMIENTO PRO",
			Puntos = 145,
			DaTurbo = true,
			RequiereSlide = true,
		});
	}

	private void ConstruirMuroEscalada(Vector3 pos, Vector3 dirAvance)
	{
		float yaw = Mathf.Atan2(-dirAvance.X, -dirAvance.Z);
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = pos, Rotation = new Vector3(0.0f, yaw, 0.0f) };
		_raizEscena.AddChild(sb);
		var matMuro = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.14f, 0.32f), Roughness = 0.48f, Metallic = 0.32f };
		var matFilo = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.24f, 0.78f) };

		// Bloque vertical de 1.16m exactos (dispara automáticamente ClimbUp_1m al pulsar Saltar!) + techo pisable + rampa suave de bajada
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2.90f, 1.16f, 1.85f) }, Position = new Vector3(0.0f, 0.58f, 0.0f) });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.90f, 1.16f, 1.85f) }, Position = new Vector3(0.0f, 0.58f, 0.0f), MaterialOverride = matMuro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.94f, 0.10f, 0.18f) }, Position = new Vector3(0.0f, 1.16f, 0.88f), MaterialOverride = matFilo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		sb.AddChild(new Label3D
		{
			Text = "⬆ ESCALA [SALTO]",
			Position = new Vector3(0.0f, 1.72f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FixedSize = true,
			PixelSize = 0.0018f,
			FontSize = 24,
			OutlineSize = 5,
			Modulate = new Color(1.0f, 0.38f, 0.86f),
		});

		_zonasBonus.Add(new ZonaBonusParkour
		{
			Pos = pos + Vector3.Up * 1.25f,
			RadioXZ = 1.65f,
			MinY = pos.Y + 0.90f,
			MaxY = pos.Y + 2.8f,
			Nombre = "ESCALADA DE MURO",
			Puntos = 135,
			DaTurbo = false,
			RequiereSlide = false,
		});
	}

	private void ConstruirBloquesParkour(Vector3 pos, Vector3 dirAvance)
	{
		float yaw = Mathf.Atan2(-dirAvance.X, -dirAvance.Z);
		Vector3 side = new Vector3(-dirAvance.Z, 0.0f, dirAvance.X);
		var matBloque = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.24f, 0.34f), Metallic = 0.4f, Roughness = 0.45f };
		var matBorde = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.32f, 1.0f, 0.56f) };

		// Dos bloques escalonados bajos para saltar en ritmo + 1 caja empujable
		for (int k = 0; k < 2; k++)
		{
			Vector3 pB = pos + dirAvance * (k == 0 ? -0.95f : 0.95f) + side * (k == 0 ? -0.55f : 0.55f);
			float h = k == 0 ? 0.68f : 1.08f;
			var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = pB, Rotation = new Vector3(0.0f, yaw, 0.0f) };
			_raizEscena.AddChild(sb);
			sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.45f, h, 1.35f) }, Position = new Vector3(0.0f, h * 0.5f, 0.0f) });
			sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.45f, h, 1.35f) }, Position = new Vector3(0.0f, h * 0.5f, 0.0f), MaterialOverride = matBloque, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.48f, 0.06f, 1.38f) }, Position = new Vector3(0.0f, h, 0.0f), MaterialOverride = matBorde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}
		ConstruirCajaEmpujable(pos + side * 1.15f + Vector3.Up * 0.42f);
	}

	private void ConstruirAtajoViga(Vector3 desde, Vector3 hasta, int segIdx)
	{
		Vector3 d = hasta - desde;
		float len = d.Length();
		if (len < 2.0f || len > 24.0f) return;
		Vector3 mid = (desde + hasta) * 0.5f + Vector3.Up * 0.28f;
		var sb = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
		_raizEscena.AddChild(sb);
		Vector3 upRef = Mathf.Abs(d.Normalized().Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
		sb.LookAtFromPosition(mid, hasta + Vector3.Up * 0.28f, upRef);
		// Viga estrecha dorada-magenta de equilibrio (alto riesgo, recompensa +250 FLOW + Turbo!)
		sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.76f, 0.16f, len + 0.4f) } });
		sb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.76f, 0.16f, len + 0.4f) },
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.78f, 0.16f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		ConstruirAroBonusAereo(mid + Vector3.Up * 1.15f, d.Normalized(), "⚡ ATAJO DE TECHO", 250, daTurbo: true);
	}

	private void ConstruirImpulsorBalistico(Vector3 pos, Vector3 velLanzamiento, Vector3 destino, string etiqueta)
	{
		_impulsores.Add(new ImpulsorBalistico
		{
			Pos = pos,
			Radio = 1.65f,
			VelocidadLanzamiento = velLanzamiento,
			Etiqueta = etiqueta,
		});
		var root = new Node3D { Position = pos + Vector3.Up * 0.08f };
		_raizEscena.AddChild(root);
		root.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.25f, BottomRadius = 1.42f, Height = 0.18f, RadialSegments = 18 },
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.84f, 0.14f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		root.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.10f, OuterRadius = 1.32f, Rings = 20, RingSegments = 8 },
			Position = new Vector3(0.0f, 0.14f, 0.0f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.18f, 0.96f, 1.0f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		root.AddChild(new Label3D
		{
			Text = "⚡ IMPULSOR",
			Position = new Vector3(0.0f, 1.15f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FixedSize = true,
			PixelSize = 0.0017f,
			FontSize = 22,
			OutlineSize = 5,
			Modulate = new Color(1.0f, 0.90f, 0.24f),
		});
	}

	private void ConstruirAroBonusAereo(Vector3 pos, Vector3 dirVuelo, string nombre, int puntos, bool daTurbo)
	{
		var nodo = new Node3D { Position = pos };
		_raizEscena.AddChild(nodo);
		Vector3 d = new Vector3(dirVuelo.X, 0.0f, dirVuelo.Z);
		float yaw = d.LengthSquared() > 0.001f ? Mathf.Atan2(-d.X, -d.Z) : 0.0f;
		nodo.Rotation = new Vector3(0.0f, yaw, 0.0f);

		Color colAro = daTurbo ? new Color(1.0f, 0.82f, 0.16f, 0.95f) : new Color(0.24f, 1.0f, 0.72f, 0.95f);
		var aro = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.38f, Rings = 22, RingSegments = 8 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = colAro },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		nodo.AddChild(aro);
		nodo.AddChild(new Label3D
		{
			Text = nombre,
			Position = new Vector3(0.0f, 1.65f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FixedSize = true,
			PixelSize = 0.0016f,
			FontSize = 20,
			OutlineSize = 4,
			Modulate = colAro,
		});

		_zonasBonus.Add(new ZonaBonusParkour
		{
			Pos = pos,
			RadioXZ = 2.10f,
			MinY = pos.Y - 1.85f,
			MaxY = pos.Y + 1.85f,
			Nombre = nombre,
			Puntos = puntos,
			DaTurbo = daTurbo,
			RequiereSlide = false,
			Visual = nodo,
		});
	}

	private MeshInstance3D CrearChevron3D(StandardMaterial3D mat, float escala = 1.0f)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		Vector3 tip = new Vector3(0.0f, 0.0f, -0.78f) * escala;
		Vector3 tipIn = new Vector3(0.0f, 0.0f, -0.26f) * escala;
		Vector3 lOut = new Vector3(-0.68f, 0.0f, 0.32f) * escala;
		Vector3 lIn = new Vector3(-0.46f, 0.0f, 0.54f) * escala;
		Vector3 rOut = new Vector3(0.68f, 0.0f, 0.32f) * escala;
		Vector3 rIn = new Vector3(0.46f, 0.0f, 0.54f) * escala;
		st.AddVertex(tip); st.AddVertex(lOut); st.AddVertex(tipIn);
		st.AddVertex(lOut); st.AddVertex(lIn); st.AddVertex(tipIn);
		st.AddVertex(tip); st.AddVertex(tipIn); st.AddVertex(rOut);
		st.AddVertex(rOut); st.AddVertex(tipIn); st.AddVertex(rIn);
		Vector3 tipH = new Vector3(0.0f, 0.28f, -0.78f) * escala;
		Vector3 tailH = new Vector3(0.0f, 0.16f, 0.28f) * escala;
		st.AddVertex(tip); st.AddVertex(tipH); st.AddVertex(tipIn);
		st.AddVertex(tipH); st.AddVertex(tailH); st.AddVertex(tipIn);

		return new MeshInstance3D
		{
			Mesh = st.Commit(),
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
	}

	private void ConstruirFlechasTramo(Vector3 desde, Vector3 hasta, int segIdx, float espaciado, bool esAerea)
	{
		Vector3 d = hasta - desde;
		float len = d.Length();
		if (len < 1.8f) return;
		int cant = Mathf.Clamp(Mathf.FloorToInt(len / Mathf.Max(1.8f, espaciado)), 1, 10);
		Vector3 dir = d / len;
		float yaw = Mathf.Atan2(-dir.X, -dir.Z);

		for (int k = 1; k <= cant; k++)
		{
			float t = (float)k / (cant + 1);
			Vector3 pos = desde.Lerp(hasta, t) + Vector3.Up * 0.45f;
			var mat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.15f, 1.0f, 0.65f, 0.92f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			var mi = CrearChevron3D(mat, 1.0f);
			mi.Position = pos;
			mi.Rotation = new Vector3(0.0f, yaw, 0.0f);
			_raizEscena.AddChild(mi);
			_flechasGuia.Add(new FlechaGuia
			{
				Mesh = mi,
				Mat = mat,
				SegmentoIdx = segIdx,
				OrdenEnSegmento = k,
				BasePos = pos,
				EsAerea = esAerea,
			});
		}
	}

	/// <summary>
	/// Coloca flechas 3D luminosas suspendidas EN EL AIRE siguiendo la parábola exacta del salto entre azoteas,
	/// inclinadas según la tangente del vuelo para guiar al jugador por el cielo de techo a techo.
	/// </summary>
	private void ConstruirFlechasArcoAereo(Vector3 pA, Vector3 pB, float alturaArco, int segIdx)
	{
		float dist = pA.DistanceTo(pB);
		int cant = Mathf.Clamp(Mathf.RoundToInt(dist / 2.4f), 3, 9);
		for (int k = 1; k <= cant; k++)
		{
			float t = (float)k / (cant + 1);
			float tSig = Mathf.Min(0.99f, t + 0.08f);
			Vector3 p0 = pA.Lerp(pB, t) + Vector3.Up * (4.0f * t * (1.0f - t) * alturaArco + 0.65f);
			Vector3 p1 = pA.Lerp(pB, tSig) + Vector3.Up * (4.0f * tSig * (1.0f - tSig) * alturaArco + 0.65f);

			var mat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.86f, 0.18f, 0.96f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			var mi = CrearChevron3D(mat, 1.18f);
			_raizEscena.AddChild(mi);
			Vector3 dSeg = p1 - p0;
			if (dSeg.LengthSquared() > 0.001f)
			{
				Vector3 upRef = Mathf.Abs(dSeg.Normalized().Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
				mi.LookAtFromPosition(p0, p1, upRef);
			}
			else
			{
				mi.Position = p0;
			}
			_flechasGuia.Add(new FlechaGuia
			{
				Mesh = mi,
				Mat = mat,
				SegmentoIdx = segIdx,
				OrdenEnSegmento = k + 10,
				BasePos = p0,
				EsAerea = true,
			});
		}
	}

	private void ConstruirCajaEmpujable(Vector3 pos)
	{
		var rb = new RigidBody3D
		{
			Position = pos,
			Mass = 18.0f,
			CollisionLayer = 1,
			CollisionMask = 1,
		};
		rb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.84f, 0.84f, 0.84f) } });
		rb.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.84f, 0.84f, 0.84f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.48f, 0.14f), Roughness = 0.65f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_raizEscena.AddChild(rb);
	}

	private void ConstruirAroCheckpoint()
	{
		_aroCheckpoint = new Node3D { Name = "AroCheckpointParkour" };
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.18f, 1.0f, 0.72f, 0.95f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};
		_aroCheckpoint.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 1.55f, OuterRadius = 1.85f, Rings = 24, RingSegments = 8 },
			Position = new Vector3(0.0f, 0.18f, 0.0f),
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_aroCheckpoint.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, 3.2f, 0.22f) }, Position = new Vector3(-1.65f, 1.6f, 0.0f), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_aroCheckpoint.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, 3.2f, 0.22f) }, Position = new Vector3(1.65f, 1.6f, 0.0f), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_aroCheckpoint.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.55f, 0.24f, 0.24f) }, Position = new Vector3(0.0f, 3.25f, 0.0f), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_aroCheckpoint.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 1.25f, Height = 28.0f, RadialSegments = 12 },
			Position = new Vector3(0.0f, 14.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.18f, 1.0f, 0.72f, 0.22f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_lblAroCheckpoint = new Label3D
		{
			Text = "▼ TECHO",
			Position = new Vector3(0.0f, 4.15f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0026f,
			FontSize = 30,
			OutlineSize = 6,
			Modulate = new Color(0.28f, 1.0f, 0.76f),
			OutlineModulate = new Color(0.01f, 0.03f, 0.06f, 0.96f),
		};
		_aroCheckpoint.AddChild(_lblAroCheckpoint);
		_raizEscena.AddChild(_aroCheckpoint);
	}

	private void ConstruirArcoMetaFinal()
	{
		if (_checkpoints.Count < 2) return;
		int idxMeta = _checkpoints.Count - 1;
		_arcoMetaFinal = new Node3D
		{
			Name = "ArcoMetaFinalParkour",
			Position = _checkpoints[idxMeta],
			Rotation = new Vector3(0.0f, _cpYaws[idxMeta], 0.0f),
		};
		_raizEscena.AddChild(_arcoMetaFinal);
		var matOro = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.84f, 0.14f, 0.96f) };
		var matMagenta = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.24f, 0.68f, 0.96f) };

		_arcoMetaFinal.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 2.0f, OuterRadius = 2.38f, Rings = 28, RingSegments = 8 }, Position = new Vector3(0.0f, 0.20f, 0.0f), MaterialOverride = matOro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoMetaFinal.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.32f, 4.2f, 0.32f) }, Position = new Vector3(-2.15f, 2.1f, 0.0f), MaterialOverride = matOro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoMetaFinal.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.32f, 4.2f, 0.32f) }, Position = new Vector3(2.15f, 2.1f, 0.0f), MaterialOverride = matOro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoMetaFinal.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.65f, 0.56f, 0.34f) }, Position = new Vector3(0.0f, 4.25f, 0.0f), MaterialOverride = matMagenta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_arcoMetaFinal.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.65f, BottomRadius = 1.65f, Height = 56.0f, RadialSegments = 14 },
			Position = new Vector3(0.0f, 28.0f, 0.0f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.82f, 0.16f, 0.26f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_arcoMetaFinal.AddChild(new Label3D
		{
			Text = "🏁 META AZOTEA",
			Position = new Vector3(0.0f, 5.25f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0032f,
			FontSize = 36,
			OutlineSize = 7,
			Modulate = new Color(1.0f, 0.90f, 0.22f),
			OutlineModulate = new Color(0.05f, 0.01f, 0.04f, 0.96f),
		});
	}

	private void ActualizarAroCheckpoint()
	{
		if (_aroCheckpoint == null || _cpActivoIdx < 0 || _cpActivoIdx >= _checkpoints.Count) return;
		bool esMeta = _cpActivoIdx == _checkpoints.Count - 1;
		_aroCheckpoint.Visible = !esMeta;
		if (!esMeta)
		{
			_aroCheckpoint.GlobalPosition = _checkpoints[_cpActivoIdx];
			_aroCheckpoint.Rotation = new Vector3(0.0f, _cpYaws[_cpActivoIdx], 0.0f);
			if (_lblAroCheckpoint != null)
			{
				_lblAroCheckpoint.Text = $"▼ TECHO {_cpActivoIdx}/{_checkpoints.Count - 1}";
			}
		}
	}

	private void OnAcrobaciaJugador(string nombre, int pts)
	{
		if (Estado != EstadoCarrera.Corriendo) return;
		_multFlow = Mathf.Min(5, _multFlow + 1);
		_timerFlow = 5.5f;
		_puntosFlow += pts * _multFlow;
		_ultAcrobacia = $"{nombre} +{pts * _multFlow} (FLOW ×{_multFlow})";
		_timerUltAcrobacia = 2.0f;
	}

	public bool IntentarEmpujarRival(Vector3 posJugador, Vector3 fwd)
	{
		if (Estado == EstadoCarrera.Configuracion) return false;
		bool toco = false;
		foreach (var r in _rivales)
		{
			if (r == null || !IsInstanceValid(r)) continue;
			Vector3 d = r.GlobalPosition - posJugador;
			if (Mathf.Abs(d.Y) > 1.8f) continue;
			float distXZ = new Vector2(d.X, d.Z).Length();
			if (distXZ > 2.35f) continue;
			if (distXZ > 0.05f && new Vector2(d.X, d.Z).Normalized().Dot(new Vector2(fwd.X, fwd.Z)) < 0.20f) continue;
			if (r.AplicarEmpujon(fwd, 7.2f))
			{
				toco = true;
			}
		}
		return toco;
	}

	public void RecolocarJugadorEnCheckpoint()
	{
		if (_jugador == null || _checkpoints.Count == 0) return;
		int idx = Mathf.Clamp(_cpActivoIdx - 1, 0, _checkpoints.Count - 1);
		_jugador.ReposicionarEnParkour(_checkpoints[idx] + Vector3.Up * 0.10f, _cpYaws[idx]);
	}

	private void FinalizarCarrera(bool victoria)
	{
		if (Estado == EstadoCarrera.Resultados) return;
		Estado = EstadoCarrera.Resultados;
		if (_jugador != null) _jugador.MultiplicadorFlowParkour = 1.0f;
		foreach (var r in _rivales)
			if (r != null && IsInstanceValid(r)) r.CarreraIniciada = false;

		float tTotal = _tiempoCarrera + _penalizacionSeg;
		float metaSegS = _checkpoints.Count * 5.2f;
		float metaSegA = _checkpoints.Count * 7.6f;
		string rango = victoria
			? (tTotal <= metaSegS ? "S" : (tTotal <= metaSegA ? "A" : "B"))
			: "C";

		int premioUsd = victoria
			? (rango switch { "S" => 1100, "A" => 780, "B" => 540, _ => 350 } + (_puestoActual == 1 ? 300 : (_puestoActual == 2 ? 150 : 0)) + Math.Min(450, _puntosFlow / 10))
			: 180;
		Sector5SaveManager.GanarDolares(premioUsd);

		if (_lblResTitulo != null)
			_lblResTitulo.Text = victoria ? $"🏆 META EN AZOTEA · PUESTO #{_puestoActual}" : "CARRERA FINALIZADA";
		if (_lblResRango != null) _lblResRango.Text = $"RANGO {rango}  ·  +${premioUsd:N0}";
		if (_lblResDetalle != null)
		{
			int m = (int)(tTotal / 60.0f);
			int s = (int)(tTotal % 60.0f);
			_lblResDetalle.Text = $"Recorrido: {_checkpoints.Count} techos ({_longitudTotalMetros:F0} m)\nTiempo: {m:D2}:{s:D2}  ·  Flow: {_puntosFlow:N0} pts\nPenalización: +{_penalizacionSeg:F1}s  ·  Premio: +${premioUsd:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})";
		}
		if (_panelResultados != null) _panelResultados.Visible = true;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	public override void _Process(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
		_relojAnim += dt;

		// Animar onda luminosa en las flechas 3D sobre techos y EN EL AIRE del tramo activo + siguiente!
		int segActivo = Mathf.Max(0, _cpActivoIdx - 1);
		for (int i = 0; i < _flechasGuia.Count; i++)
		{
			var fg = _flechasGuia[i];
			if (fg.Mesh == null || !IsInstanceValid(fg.Mesh)) continue;
			if (fg.SegmentoIdx == segActivo)
			{
				fg.Mesh.Visible = true;
				float ola = 0.5f + 0.5f * Mathf.Sin(_relojAnim * 8.0f - fg.OrdenEnSegmento * 0.90f);
				fg.Mat.AlbedoColor = fg.EsAerea
					? new Color(1.0f, Mathf.Lerp(0.68f, 0.98f, ola), Mathf.Lerp(0.10f, 0.42f, ola), Mathf.Lerp(0.75f, 1.0f, ola))
					: new Color(Mathf.Lerp(0.12f, 1.00f, ola), Mathf.Lerp(0.92f, 1.00f, ola), Mathf.Lerp(0.96f, 0.24f, ola), Mathf.Lerp(0.72f, 1.0f, ola));
				Vector3 p = fg.BasePos;
				p.Y += Mathf.Sin(_relojAnim * 4.8f - fg.OrdenEnSegmento * 0.75f) * (fg.EsAerea ? 0.14f : 0.08f);
				fg.Mesh.Position = p;
			}
			else if (fg.SegmentoIdx == segActivo + 1)
			{
				fg.Mesh.Visible = true;
				fg.Mat.AlbedoColor = fg.EsAerea
					? new Color(1.0f, 0.80f, 0.22f, 0.46f)
					: new Color(0.20f, 0.88f, 1.0f, 0.36f);
			}
			else
			{
				fg.Mesh.Visible = false;
			}
		}

		if (Estado == EstadoCarrera.CuentaRegresiva)
		{
			_cuentaRegresiva -= dt;
			if (_cuentaRegresiva <= 0.0f)
			{
				Estado = EstadoCarrera.Corriendo;
				foreach (var r in _rivales)
					if (r != null && IsInstanceValid(r)) r.CarreraIniciada = true;
			}
			_overlayHud?.QueueRedraw();
			return;
		}
		if (Estado != EstadoCarrera.Corriendo || _jugador == null) return;

		_tiempoCarrera += dt;
		if (_cooldownTrampolin > 0.0f) _cooldownTrampolin -= dt;
		if (_timerUltAcrobacia > 0.0f) _timerUltAcrobacia -= dt;
		if (_turboSurgeTimer > 0.0f) _turboSurgeTimer = Mathf.Max(0.0f, _turboSurgeTimer - dt);
		if (_timerFlow > 0.0f)
		{
			_timerFlow -= dt;
			if (_timerFlow <= 0.0f) _multFlow = 1;
		}

		// Aplicar multiplicador REAL de velocidad y salto del Flow + Turbo Surge al jugador!
		float multFlowReal = 1.0f + (_multFlow - 1) * 0.075f + (_turboSurgeTimer > 0.0f ? 0.16f : 0.0f);
		_jugador.MultiplicadorFlowParkour = Mathf.Clamp(multFlowReal, 1.0f, 1.38f);

		// 1. Trampolines impulsores balísticos entre techos (lanzan al jugador en parábola exacta al siguiente techo!)
		if (_cooldownTrampolin <= 0.0f)
		{
			for (int i = 0; i < _impulsores.Count; i++)
			{
				var imp = _impulsores[i];
				float dXZ = new Vector2(_jugador.GlobalPosition.X - imp.Pos.X, _jugador.GlobalPosition.Z - imp.Pos.Z).Length();
				if (dXZ <= imp.Radio && Mathf.Abs(_jugador.GlobalPosition.Y - imp.Pos.Y) <= 1.35f)
				{
					_cooldownTrampolin = 0.72f;
					_jugador.AplicarImpulsoAereoParkour(imp.VelocidadLanzamiento);
					_mundo?.Gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: true);
					OnAcrobaciaJugador(imp.Etiqueta, 130);
					break;
				}
			}
		}

		// 2. Triggers de obstáculos superados (vallas, deslizamiento, escalada, aros aéreos, atajos!)
		for (int i = 0; i < _zonasBonus.Count; i++)
		{
			var zb = _zonasBonus[i];
			if (zb.Activada) continue;
			float dXZ = new Vector2(_jugador.GlobalPosition.X - zb.Pos.X, _jugador.GlobalPosition.Z - zb.Pos.Z).Length();
			if (dXZ <= zb.RadioXZ && _jugador.GlobalPosition.Y >= zb.MinY && _jugador.GlobalPosition.Y <= zb.MaxY)
			{
				if (zb.RequiereSlide && !_jugador.EnDeslizamientoORollParkour) continue;
				zb.Activada = true;
				_zonasBonus[i] = zb;
				if (zb.DaTurbo) _turboSurgeTimer = Mathf.Max(_turboSurgeTimer, 3.2f);
				if (zb.Visual != null && IsInstanceValid(zb.Visual)) zb.Visual.Visible = false;
				_mundo?.Gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: true);
				OnAcrobaciaJugador(zb.Nombre, zb.Puntos);
			}
		}

		// 3. Comprobar checkpoint de azotea activo (o META final)
		if (_cpActivoIdx < _checkpoints.Count)
		{
			Vector3 cp = _checkpoints[_cpActivoIdx];
			bool esMeta = _cpActivoIdx == _checkpoints.Count - 1;
			float radioCp = esMeta ? 4.2f : 3.6f;
			if (new Vector2(_jugador.GlobalPosition.X - cp.X, _jugador.GlobalPosition.Z - cp.Z).Length() <= radioCp
				&& Mathf.Abs(_jugador.GlobalPosition.Y - cp.Y) <= 3.0f)
			{
				_jugador.RegistrarCheckpointMision(_checkpoints[_cpActivoIdx] + Vector3.Up * 0.10f, _cpYaws[_cpActivoIdx], $"Azotea #{_cpActivoIdx + 1}");
				_cpActivoIdx++;
				_puntosFlow += 110 * _multFlow;
				_timerFlow = Mathf.Max(_timerFlow, 5.5f);
				Sector5SaveManager.GanarDolares(25);
				if (_cpActivoIdx >= _checkpoints.Count)
				{
					FinalizarCarrera(victoria: true);
					return;
				}
				_mundo?.Combate?.MostrarAlerta(
					_cpActivoIdx == _checkpoints.Count - 1
						? "🏁 ¡ÚLTIMO TECHO! SIGUE LAS FLECHAS AÉREAS HASTA LA META DORADA (+$25)"
						: $"✔ TECHO {_cpActivoIdx - 1}/{_checkpoints.Count - 1} (+$25) — ¡SIGUE LAS FLECHAS POR EL AIRE!",
					2.0f);
				ActualizarAroCheckpoint();
			}
		}

		// 4. Rescate automático si cae fuera de los techos hacia la calle (SIEMPRE devuelve a la azotea, JAMÁS corre por el suelo!)
		if (_cpActivoIdx > 0 && _cpActivoIdx <= _checkpoints.Count)
		{
			int prev = Mathf.Clamp(_cpActivoIdx - 1, 0, _checkpoints.Count - 1);
			float minTechoY = _checkpoints[prev].Y;
			if (_cpActivoIdx < _checkpoints.Count) minTechoY = Mathf.Min(minTechoY, _checkpoints[_cpActivoIdx].Y);
			if (_jugador.GlobalPosition.Y < minTechoY - 5.2f)
			{
				_penalizacionSeg += 2.0f;
				_multFlow = 1;
				_timerFlow = 0.0f;
				_turboSurgeTimer = 0.0f;
				_jugador.ReposicionarEnParkour(_checkpoints[prev] + Vector3.Up * 0.12f, _cpYaws[prev]);
				_mundo?.Combate?.MostrarAlerta("↺ CAÍSTE DEL TECHO · VUELVES A LA AZOTEA (+2.0s)", 1.7f);
			}
		}

		// 5. Clasificación real sincronizada
		float progJug = _cpActivoIdx * 1000.0f - (_cpActivoIdx < _checkpoints.Count ? _jugador.GlobalPosition.DistanceTo(_checkpoints[_cpActivoIdx]) : 0.0f);
		var tabla = new List<(bool EsJug, float Prog, ParkourRivalNpc R)> { (true, progJug, null) };
		foreach (var r in _rivales)
		{
			if (r == null || !IsInstanceValid(r)) continue;
			tabla.Add((false, r.CalcularProgresoCarrera(_checkpoints), r));
		}
		tabla.Sort((a, b) => b.Prog.CompareTo(a.Prog));
		for (int i = 0; i < tabla.Count; i++)
		{
			if (tabla[i].EsJug) _puestoActual = i + 1;
			else tabla[i].R?.ActualizarEtiquetaRango(i + 1);
		}

		_overlayHud?.QueueRedraw();
	}

	private void ConstruirUi()
	{
		_capaUi = new CanvasLayer { Name = "CapaParkourPcUi", Layer = 96 };
		AddChild(_capaUi);

		_overlayHud = new Control { Name = "OverlayParkourPc", MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayHud.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_overlayHud.Draw += DibujarHud;
		_capaUi.AddChild(_overlayHud);

		_panelConfig = new PanelContainer { Name = "PanelConfigParkourPc" };
		_panelConfig.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelConfig.OffsetLeft = -290; _panelConfig.OffsetRight = 290;
		_panelConfig.OffsetTop = -258; _panelConfig.OffsetBottom = 258;
		_panelConfig.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.055f, 0.10f, 0.95f),
			BorderColor = new Color(0.24f, 0.96f, 0.80f, 0.92f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 16, ContentMarginBottom = 16,
		});
		_capaUi.AddChild(_panelConfig);

		var vc = new VBoxContainer();
		vc.AddThemeConstantOverride("separation", 8);
		_panelConfig.AddChild(vc);

		var tit = new Label { Text = "🤸 PARKOUR EN TECHOS DE MARACAY", HorizontalAlignment = HorizontalAlignment.Center };
		tit.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 19);
		tit.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.82f));
		vc.AddChild(tit);

		var sub = new Label
		{
			Text = _esMovil
				? "100% EN TECHOS · Salta vallas, desliza/roll bajo barras, escala muros, toma atajos y pelea contra rivales que te atacan!"
				: "100% EN TECHOS · Vallas, deslizamiento/roll [C], escalada [Espacio], impulsores aéreos, atajos y combate cuerpo a cuerpo [Clic Izq / H / Ctrl / 6] vs rivales agresivos!",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		sub.AddThemeFontSizeOverride("font_size", 12);
		sub.AddThemeColorOverride("font_color", new Color(0.84f, 0.92f, 0.98f));
		vc.AddChild(sub);

		_lblResumenRuta = new Label { Text = "Circuito 100% en techos", HorizontalAlignment = HorizontalAlignment.Center };
		_lblResumenRuta.AddThemeFontSizeOverride("font_size", 12);
		_lblResumenRuta.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f));
		vc.AddChild(_lblResumenRuta);

		var hM = new HBoxContainer(); hM.AddThemeConstantOverride("separation", 8); vc.AddChild(hM);
		string[] nModos = { "🏁 CARRERA VS RIVALES", "⏱ CONTRARRELOJ" };
		for (int i = 0; i < 2; i++)
		{
			bool ct = (i == 1);
			var b = new Button { Text = nModos[i], SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34), FocusMode = Control.FocusModeEnum.None };
			b.Pressed += () => { _modoContrarreloj = ct; RefrescarEstilosConfig(); };
			hM.AddChild(b); _btnsModo.Add(b);
		}

		// Selector de longitud del circuito en techos (12 / 18 / 24 techos!)
		var hL = new HBoxContainer(); hL.AddThemeConstantOverride("separation", 8); vc.AddChild(hL);
		for (int i = 0; i < OpcionesTechos.Length; i++)
		{
			int cap = i;
			var b = new Button { Text = $"{OpcionesTechos[i]} TECHOS", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34), FocusMode = Control.FocusModeEnum.None };
			b.Pressed += () =>
			{
				_longCircuitoIdx = cap;
				ReconstruirCircuitoYPosicionar(conRivales: !_modoContrarreloj);
				RefrescarEstilosConfig();
			};
			hL.AddChild(b); _btnsLong.Add(b);
		}

		var hR = new HBoxContainer(); hR.AddThemeConstantOverride("separation", 8); vc.AddChild(hR);
		int[] rOps = { 2, 4, 6 };
		foreach (var n in rOps)
		{
			int cap = n;
			var b = new Button { Text = $"{n} RIVALES", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 32), FocusMode = Control.FocusModeEnum.None };
			b.Pressed += () => { _numRivales = cap; RefrescarEstilosConfig(); };
			hR.AddChild(b); _btnsRivales.Add(b);
		}

		var hD = new HBoxContainer(); hD.AddThemeConstantOverride("separation", 8); vc.AddChild(hD);
		string[] dOps = { "NORMAL", "PRO", "EXTREMO" };
		for (int i = 0; i < 3; i++)
		{
			int cap = i;
			var b = new Button { Text = dOps[i], SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 32), FocusMode = Control.FocusModeEnum.None };
			b.Pressed += () => { _dificultadIdx = cap; RefrescarEstilosConfig(); };
			hD.AddChild(b); _btnsDif.Add(b);
		}

		var hC = new HBoxContainer(); hC.AddThemeConstantOverride("separation", 6); vc.AddChild(hC);
		for (int i = 0; i < ClimasParkour.Length; i++)
		{
			int cap = i;
			var b = new Button { Text = ClimasParkour[i].Label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30), FocusMode = Control.FocusModeEnum.None };
			b.AddThemeFontSizeOverride("font_size", 11);
			b.Pressed += () => { _climaSelIdx = cap; AplicarClimaSeleccionado(); RefrescarEstilosConfig(); };
			hC.AddChild(b); _btnsClima.Add(b);
		}

		var btnGo = CrearBtn("▶ INICIAR PARKOUR EN TECHOS", new Color(0.06f, 0.62f, 0.48f), 42, 15);
		btnGo.Pressed += IniciarCarrera;
		vc.AddChild(btnGo);

		var btnNew = CrearBtn("🎲 OTRA RUTA EN TECHOS", new Color(0.16f, 0.42f, 0.72f), 34, 13);
		btnNew.Pressed += () => ReconstruirCircuitoYPosicionar(conRivales: !_modoContrarreloj);
		vc.AddChild(btnNew);

		_panelResultados = new PanelContainer { Name = "PanelResParkourPc", Visible = false };
		_panelResultados.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelResultados.OffsetLeft = -230; _panelResultados.OffsetRight = 230;
		_panelResultados.OffsetTop = -175; _panelResultados.OffsetBottom = 175;
		_panelResultados.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.055f, 0.10f, 0.94f),
			BorderColor = new Color(1.0f, 0.84f, 0.26f, 0.92f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
		});
		_capaUi.AddChild(_panelResultados);

		var vr = new VBoxContainer(); vr.AddThemeConstantOverride("separation", 10); _panelResultados.AddChild(vr);
		_lblResTitulo = new Label { Text = "FINAL", HorizontalAlignment = HorizontalAlignment.Center }; _lblResTitulo.AddThemeFontSizeOverride("font_size", 21); vr.AddChild(_lblResTitulo);
		_lblResRango = new Label { Text = "RANGO S", HorizontalAlignment = HorizontalAlignment.Center }; _lblResRango.AddThemeFontSizeOverride("font_size", 34); _lblResRango.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.24f)); vr.AddChild(_lblResRango);
		_lblResDetalle = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center }; _lblResDetalle.AddThemeFontSizeOverride("font_size", 14); vr.AddChild(_lblResDetalle);
		var bRe = CrearBtn("↺ CORRER OTRA RUTA EN TECHOS", new Color(0.08f, 0.62f, 0.46f), 40, 14); bRe.Pressed += IniciarCarrera; vr.AddChild(bRe);
		var bCfg = CrearBtn("⚙ CONFIGURAR", new Color(0.16f, 0.42f, 0.72f), 36, 13); bCfg.Pressed += AbrirConfiguracion; vr.AddChild(bCfg);
		var bLob = CrearBtn("🏠 VOLVER AL LOBBY", new Color(0.46f, 0.16f, 0.20f), 36, 13); bLob.Pressed += () => _jugador?.VolverALobbyMovil(); vr.AddChild(bLob);
	}

	private void RefrescarEstilosConfig()
	{
		static void Est(Button b, bool on, Color bg)
		{
			var sb = new StyleBoxFlat
			{
				BgColor = on ? bg : new Color(0.10f, 0.14f, 0.22f, 0.92f),
				BorderColor = on ? Colors.White : new Color(0.32f, 0.46f, 0.62f, 0.65f),
				BorderWidthLeft = on ? 2 : 1, BorderWidthRight = on ? 2 : 1, BorderWidthTop = on ? 2 : 1, BorderWidthBottom = on ? 2 : 1,
				CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
			};
			b.AddThemeStyleboxOverride("normal", sb); b.AddThemeStyleboxOverride("hover", sb); b.AddThemeStyleboxOverride("pressed", sb);
		}
		Est(_btnsModo[0], !_modoContrarreloj, new Color(0.08f, 0.56f, 0.48f));
		Est(_btnsModo[1], _modoContrarreloj, new Color(0.08f, 0.56f, 0.48f));
		for (int i = 0; i < _btnsLong.Count; i++) Est(_btnsLong[i], _longCircuitoIdx == i, new Color(0.58f, 0.22f, 0.74f));
		int[] rOps = { 2, 4, 6 };
		for (int i = 0; i < _btnsRivales.Count; i++) Est(_btnsRivales[i], _numRivales == rOps[i], new Color(0.16f, 0.46f, 0.76f));
		for (int i = 0; i < _btnsDif.Count; i++) Est(_btnsDif[i], _dificultadIdx == i, new Color(0.76f, 0.36f, 0.12f));
		for (int i = 0; i < _btnsClima.Count; i++) Est(_btnsClima[i], _climaSelIdx == i, new Color(0.24f, 0.48f, 0.72f));
	}

	private static Button CrearBtn(string txt, Color bg, int h, int fs)
	{
		var b = new Button { Text = txt, CustomMinimumSize = new Vector2(0, h), FocusMode = Control.FocusModeEnum.None };
		b.AddThemeFontSizeOverride("font_size", fs);
		var sb = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
		b.AddThemeStyleboxOverride("normal", sb);
		b.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = bg.Lightened(0.14f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 });
		return b;
	}

	private void DibujarFlecha2D(Vector2 centro, Vector2 dir, float radio, Color col)
	{
		Vector2 d = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector2.Right;
		Vector2 perp = new Vector2(-d.Y, d.X);
		Vector2[] pts =
		{
			centro + d * radio,
			centro - d * (radio * 0.75f) + perp * (radio * 0.72f),
			centro - d * (radio * 0.75f) - perp * (radio * 0.72f),
		};
		_overlayHud.DrawColoredPolygon(pts, col);
	}

	private void DibujarHud()
	{
		if (_overlayHud == null) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;
		Vector2 sz = _overlayHud.Size;

		if (Estado == EstadoCarrera.CuentaRegresiva)
		{
			string txt = _cuentaRegresiva > 0.4f ? $"{Mathf.CeilToInt(_cuentaRegresiva)}" : "¡YA!";
			Vector2 p = new Vector2(sz.X * 0.5f - 60.0f, sz.Y * 0.44f);
			_overlayHud.DrawStringOutline(font, p, txt, HorizontalAlignment.Center, 120, 76, 8, new Color(0, 0, 0, 0.85f));
			_overlayHud.DrawString(font, p, txt, HorizontalAlignment.Center, 120, 76, new Color(0.32f, 1.0f, 0.82f));
			return;
		}
		if (Estado != EstadoCarrera.Corriendo) return;

		int totalTramos = Math.Max(1, _checkpoints.Count - 1);
		bool esUltimoTramo = _cpActivoIdx >= _checkpoints.Count - 1;
		float tTot = _tiempoCarrera + _penalizacionSeg;
		int m = (int)(tTot / 60.0f), s = (int)(tTot % 60.0f);
		string cpTxt = esUltimoTramo ? "🏁 META" : $"TECHO {_cpActivoIdx}/{totalTramos}";
		int boostPct = Mathf.RoundToInt(((_jugador?.MultiplicadorFlowParkour ?? 1.0f) - 1.0f) * 100.0f);
		string boostTxt = boostPct > 0 ? $" (+{boostPct}% VEL)" : "";

		string l1 = $"PUESTO #{_puestoActual}/{_rivales.Count + 1}   ·   {cpTxt}   ·   {m:D2}:{s:D2}   ·   FLOW {_puntosFlow:N0} ×{_multFlow}{boostTxt}";
		_overlayHud.DrawStringOutline(font, new Vector2(0, 96), l1, HorizontalAlignment.Center, sz.X, 17, 5, new Color(0, 0, 0, 0.88f));
		_overlayHud.DrawString(font, new Vector2(0, 96), l1, HorizontalAlignment.Center, sz.X, 17, _turboSurgeTimer > 0.0f ? new Color(1.0f, 0.86f, 0.18f) : (esUltimoTramo ? new Color(1.0f, 0.88f, 0.22f) : new Color(0.34f, 1.0f, 0.84f)));

		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam != null && _cpActivoIdx < _checkpoints.Count)
		{
			Vector3 target = _checkpoints[_cpActivoIdx] + Vector3.Up * 2.4f;
			float dist = cam.GlobalPosition.DistanceTo(target);
			Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
			Vector3 camRight = cam.GlobalTransform.Basis.X;
			Vector3 toT = target - cam.GlobalPosition;
			Vector2 flatFwd = new Vector2(camFwd.X, camFwd.Z).Normalized();
			Vector2 flatRight = new Vector2(camRight.X, camRight.Z).Normalized();
			Vector2 flatTo = new Vector2(toT.X, toT.Z).Normalized();
			float dotF = flatFwd.Dot(flatTo);
			float dotR = flatRight.Dot(flatTo);

			string dirTxt = dotF > 0.72f
				? "⬆ RECTO"
				: (dotF < -0.55f
					? "↺ GIRA ATRÁS"
					: (dotR > 0.0f ? (dotF > 0.20f ? "↗ DERECHA" : "➡ GIRA DERECHA") : (dotF > 0.20f ? "↖ IZQUIERDA" : "⬅ GIRA IZQUIERDA")));

			Color colObj = esUltimoTramo ? new Color(1.0f, 0.88f, 0.20f) : new Color(0.28f, 1.0f, 0.72f);
			string brujula = $"SIGUE LAS FLECHAS EN TECHOS Y AIRE: {dirTxt}  ·  {(esUltimoTramo ? "🏁 META" : $"TECHO {_cpActivoIdx}/{totalTramos}")} ({dist:F0}m)";
			_overlayHud.DrawStringOutline(font, new Vector2(0, 122), brujula, HorizontalAlignment.Center, sz.X, 15, 4, new Color(0, 0, 0, 0.86f));
			_overlayHud.DrawString(font, new Vector2(0, 122), brujula, HorizontalAlignment.Center, sz.X, 15, colObj);

			bool detras = cam.IsPositionBehind(target);
			Vector2 sp = cam.UnprojectPosition(target);
			float padX = 76.0f, padTop = 148.0f, padBot = 92.0f;
			bool enPantalla = !detras && sp.X >= padX && sp.X <= sz.X - padX && sp.Y >= padTop && sp.Y <= sz.Y - padBot;

			string etiq = esUltimoTramo ? $"🏁 META · {dist:F0}m" : $"TECHO {_cpActivoIdx} · {dist:F0}m";
			if (enPantalla)
			{
				DibujarFlecha2D(sp + new Vector2(0, -18), Vector2.Down, 10.0f, colObj);
				_overlayHud.DrawStringOutline(font, sp + new Vector2(-80, -34), etiq, HorizontalAlignment.Center, 160, 15, 4, new Color(0, 0, 0, 0.90f));
				_overlayHud.DrawString(font, sp + new Vector2(-80, -34), etiq, HorizontalAlignment.Center, 160, 15, colObj);
			}
			else
			{
				Vector2 centro = sz * 0.5f;
				Vector2 dirScreen = detras ? new Vector2(dotR, 0.65f) : (sp - centro);
				if (dirScreen.LengthSquared() < 0.001f) dirScreen = Vector2.Right;
				dirScreen = dirScreen.Normalized();
				float maxRx = sz.X * 0.5f - padX;
				float maxRy = sz.Y * 0.5f - 110.0f;
				float sx = Mathf.Abs(dirScreen.X) > 0.001f ? maxRx / Mathf.Abs(dirScreen.X) : float.MaxValue;
				float sy = Mathf.Abs(dirScreen.Y) > 0.001f ? maxRy / Mathf.Abs(dirScreen.Y) : float.MaxValue;
				Vector2 borde = centro + dirScreen * Mathf.Min(sx, sy);
				borde.Y = Mathf.Clamp(borde.Y, padTop, sz.Y - padBot);
				DibujarFlecha2D(borde, dirScreen, 13.0f, colObj);
				_overlayHud.DrawStringOutline(font, borde + new Vector2(-80, 22), etiq, HorizontalAlignment.Center, 160, 14, 4, new Color(0, 0, 0, 0.90f));
				_overlayHud.DrawString(font, borde + new Vector2(-80, 22), etiq, HorizontalAlignment.Center, 160, 14, colObj);
			}

			if (!esUltimoTramo && _checkpoints.Count >= 2)
			{
				Vector3 posMeta = _checkpoints[_checkpoints.Count - 1] + Vector3.Up * 5.6f;
				if (!cam.IsPositionBehind(posMeta))
				{
					Vector2 spMeta = cam.UnprojectPosition(posMeta);
					if (spMeta.X >= 60 && spMeta.X <= sz.X - 60 && spMeta.Y >= 140 && spMeta.Y <= sz.Y - 90)
					{
						float dMeta = cam.GlobalPosition.DistanceTo(posMeta);
						string mTxt = $"🏁 META · {dMeta:F0}m";
						_overlayHud.DrawStringOutline(font, spMeta + new Vector2(-70, 0), mTxt, HorizontalAlignment.Center, 140, 13, 3, new Color(0, 0, 0, 0.85f));
						_overlayHud.DrawString(font, spMeta + new Vector2(-70, 0), mTxt, HorizontalAlignment.Center, 140, 13, new Color(1.0f, 0.86f, 0.24f, 0.92f));
					}
				}
			}
		}

		if (_timerUltAcrobacia > 0.0f)
		{
			_overlayHud.DrawStringOutline(font, new Vector2(0, 152), _ultAcrobacia, HorizontalAlignment.Center, sz.X, 16, 4, new Color(0, 0, 0, 0.88f));
			_overlayHud.DrawString(font, new Vector2(0, 152), _ultAcrobacia, HorizontalAlignment.Center, sz.X, 16, new Color(1.0f, 0.90f, 0.26f));
		}
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Gestor central de la "Burbuja Activa" (Hidratación bajo Demanda + Caché LRU + Análisis automático de accesos).
/// - Pre-clasifica al arranque los 1,979 polígonos reales de Maracay contra la red vial:
///   * 1 puerta (sin salida atrás),
///   * 2 puertas en esquina (2 fachadas callejeras adyacentes),
///   * 2 puertas frente + fondo (salida por callejón trasero),
///   * Portón doble de garaje o Santamaría comercial (inmuebles grandes >= 120m², fachadas >= 8.5m o comercios) + peatonal.
/// - Hidrata máx. 3 edificios simultáneos en Android (<= 22m) y 5 en PC (<= 30m), máx. 1 por frame, pausando
///   nuevas hidrataciones si vas en moto a alta velocidad (> 16 m/s) para mantener 0 tirones.
/// </summary>
public partial class InterioresManager : Node3D
{
	public sealed class AccesoPlan
	{
		public int IndiceArista;
		public float UEnArista;
		public float Ancho;
		public TipoPuertaInteractiva Tipo;
		public Vector2 PosicionXZ;
		public Vector2 NormalExterior;
	}

	public sealed class PlanAccesosEdificio
	{
		public bool EsComercio;
		public bool EsPublicoOComercial;
		public bool TieneAccesoCalle;
		public bool[] AristasDespejadas;
		public List<AccesoPlan> Accesos = new();
	}

	public sealed class EstadoEdificioPersistente
	{
		public HashSet<int> PuertasAbiertas = new();
		public HashSet<int> PuertasArrancadas = new();
		public HashSet<int> PuertasDesbloqueadas = new();
		public HashSet<int> VidriosRotos = new();
	}

	public int InterioresActivosCount => _activos.Count;
	public int TotalPlanesCalculados => _planes.Count;

	private Mundo _mundo;
	private Jugador _jugador;
	private GestorDestruccion _gestor;
	private bool _esMovil;
	private bool _esGpuIntegrada;

	private int _maxActivos = 5;
	private float _radioHidratar = 30.0f;
	private float _radioDescargar = 48.0f;

	private readonly Dictionary<int, PlanAccesosEdificio> _planes = new();
	private readonly Dictionary<int, EdificioInterior> _activos = new();
	private readonly Dictionary<int, ulong> _tiempoHidratadoMs = new();
	private readonly Dictionary<int, ulong> _tiempoDescargadoMs = new();
	private readonly Dictionary<int, EstadoEdificioPersistente> _estados = new();
	private readonly List<EdificioInterior> _promovidosVivos = new();

	private float _acumCheck = 0.0f;
	private float _acumLuz = 0.0f;
	private ulong _ultimaHidratacionAutoMs = 0;
	private int _pendienteHidratarId = -1;
	private int _edificioProtegidoId = -1;
	private Vector3 _ultimaPosEval = new Vector3(99999, 0, 99999);

	public void EstablecerEdificioProtegido(int edificioId)
	{
		_edificioProtegidoId = edificioId;
	}

	public void Inicializar(Mundo mundo, Jugador jugador, GestorDestruccion gestor)
	{
		_mundo = mundo;
		_jugador = jugador;
		_gestor = gestor;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;

		// Presupuesto calibrado por GPU: en Intel HD 4600 y Moto G15 hidratar 1 interior cercano (ahorra ~100 draw calls / ~600 objetos)
		if (_esMovil)
		{
			_maxActivos = 1;
			_radioHidratar = 7.0f;
			_radioDescargar = 16.0f;
		}
		else if (_esGpuIntegrada)
		{
			_maxActivos = 1;
			_radioHidratar = 15.0f;
			_radioDescargar = 24.0f;
		}
		else
		{
			_maxActivos = 7;
			_radioHidratar = 32.0f;
			_radioDescargar = 48.0f;
		}

		Name = "InterioresManager";
		BibliotecaInteriores.AsegurarInicializado();

		ulong t0 = Time.GetTicksMsec();
		PrecalcularAccesosTodosLosEdificios();
		ulong ms = Time.GetTicksMsec() - t0;

		int conPorton = 0, con2Puertas = 0, con1Puerta = 0;
		foreach (var p in _planes.Values)
		{
			bool tienePorton = false;
			foreach (var a in p.Accesos)
			{
				if (a.Tipo == TipoPuertaInteractiva.PortonGarajeDoble || a.Tipo == TipoPuertaInteractiva.SantaMariaComercial)
					tienePorton = true;
			}
			if (tienePorton) conPorton++;
			if (p.Accesos.Count >= 2) con2Puertas++;
			else if (p.Accesos.Count == 1) con1Puerta++;
		}

		TelemetriaLive.Info("INTERIORES",
			$"Planes de acceso calculados en {ms} ms para {_planes.Count} edificios | " +
			$"1 puerta={con1Puerta} | 2+ accesos (esquina/fondo)={con2Puertas} | Portones/Santamarías={conPorton} | " +
			$"Burbuja máx={_maxActivos} ({_radioHidratar:F0}m)");
	}

	private void PrecalcularAccesosTodosLosEdificios()
	{
		_planes.Clear();
		if (_mundo == null) return;

		// Indexar segmentos de todas las calles en una rejilla espacial 32m para consulta O(1) ultra rápida
		const float cellSz = 32.0f;
		var gridVias = new Dictionary<Vector2I, List<(Vector2 a, Vector2 b)>>();
		var vias = _mundo.ObtenerTodasLasViasRadar();

		void RegistrarSegmento(Vector2 a, Vector2 b)
		{
			int x0 = Mathf.FloorToInt(Mathf.Min(a.X, b.X) / cellSz);
			int x1 = Mathf.FloorToInt(Mathf.Max(a.X, b.X) / cellSz);
			int z0 = Mathf.FloorToInt(Mathf.Min(a.Y, b.Y) / cellSz);
			int z1 = Mathf.FloorToInt(Mathf.Max(a.Y, b.Y) / cellSz);
			for (int cx = x0; cx <= x1; cx++)
			{
				for (int cz = z0; cz <= z1; cz++)
				{
					var k = new Vector2I(cx, cz);
					if (!gridVias.TryGetValue(k, out var lst)) { lst = new List<(Vector2, Vector2)>(); gridVias[k] = lst; }
					lst.Add((a, b));
				}
			}
		}

		if (vias != null)
		{
			foreach (var poly in vias)
			{
				if (poly == null || poly.Length < 2) continue;
				for (int i = 0; i < poly.Length - 1; i++) RegistrarSegmento(poly[i], poly[i + 1]);
			}
		}

		float DistViaCercana(Vector2 pt, float maxR)
		{
			int cx = Mathf.FloorToInt(pt.X / cellSz);
			int cz = Mathf.FloorToInt(pt.Y / cellSz);
			float bestSq = maxR * maxR;
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!gridVias.TryGetValue(new Vector2I(cx + dx, cz + dz), out var segs)) continue;
					foreach (var (a, b) in segs)
					{
						Vector2 ab = b - a;
						float lSq = ab.LengthSquared();
						float dSq = lSq < 1e-5f ? pt.DistanceSquaredTo(a) : pt.DistanceSquaredTo(a + ab * Mathf.Clamp((pt - a).Dot(ab) / lSq, 0.0f, 1.0f));
						if (dSq < bestSq) bestSq = dSq;
					}
				}
			}
			return Mathf.Sqrt(bestSq);
		}

		static bool PuntoEnPoligono(float px, float pz, Vector2[] poly)
		{
			bool dentro = false;
			int m = poly.Length;
			for (int a = 0, b = m - 1; a < m; b = a++)
			{
				if (((poly[a].Y > pz) != (poly[b].Y > pz)) &&
				    (px < (poly[b].X - poly[a].X) * (pz - poly[a].Y) / ((poly[b].Y - poly[a].Y) + 1e-9f) + poly[a].X))
				{
					dentro = !dentro;
				}
			}
			return dentro;
		}

		bool PuntoDespejadoParaAcceso(Vector2 posXZ, Vector2 outN, int edId, Vector2[] fp, float nearD, float nearRad, float farD, float farRad)
		{
			Vector2 pNear = posXZ + outN * nearD;
			Vector2 pFar = posXZ + outN * farD;
			if (PuntoEnPoligono(pNear.X, pNear.Y, fp) || PuntoEnPoligono(pFar.X, pFar.Y, fp))
				return false;
			return _mundo.EstaLibreDeOtrosEdificios(pNear.X, pNear.Y, edId, nearRad) &&
			       _mundo.EstaLibreDeOtrosEdificios(pFar.X, pFar.Y, edId, farRad);
		}

		bool BuscarUDespejadoEnArista(
			Vector2 p0, Vector2 dir, float len, Vector2 outN, int edId, Vector2[] fp,
			float nearD, float nearRad, float farD, float farRad,
			out float uLibre, out Vector2 posLibre)
		{
			// Primero intentar el centro exacto de la arista
			float uMid = len * 0.5f;
			Vector2 posMid = p0 + dir * uMid;
			if (PuntoDespejadoParaAcceso(posMid, outN, edId, fp, nearD, nearRad, farD, farRad))
			{
				uLibre = uMid;
				posLibre = posMid;
				return true;
			}

			// En aristas largas (>= 3.6m, ej. fachadas parcialmente adosadas frente a patios o calles),
			// buscar el tramo abierto real más amplio evitando paredes vecinas.
			if (len >= 3.6f)
			{
				float margen = Mathf.Min(1.05f, len * 0.18f);
				int muestras = Mathf.Clamp((int)(len / 1.4f), 5, 21);
				int mejorRunIni = -1, mejorRunLen = 0;
				int curIni = -1, curLen = 0;

				for (int s = 0; s < muestras; s++)
				{
					float t = muestras == 1 ? 0.5f : s / (float)(muestras - 1);
					float u = Mathf.Lerp(margen, len - margen, t);
					Vector2 pos = p0 + dir * u;
					if (PuntoDespejadoParaAcceso(pos, outN, edId, fp, nearD, nearRad, farD, farRad))
					{
						if (curIni < 0) curIni = s;
						curLen++;
						if (curLen > mejorRunLen)
						{
							mejorRunLen = curLen;
							mejorRunIni = curIni;
						}
					}
					else
					{
						curIni = -1;
						curLen = 0;
					}
				}

				if (mejorRunLen >= 1 && mejorRunIni >= 0)
				{
					float sMid = mejorRunIni + (mejorRunLen - 1) * 0.5f;
					float tBest = muestras == 1 ? 0.5f : sMid / (float)(muestras - 1);
					uLibre = Mathf.Lerp(margen, len - margen, tBest);
					posLibre = p0 + dir * uLibre;
					return true;
				}
			}

			uLibre = uMid;
			posLibre = posMid;
			return false;
		}

		foreach (var ed in _mundo.ObtenerTodosLosEdificios())
		{
			if (_mundo.ObtenerEdificioPorId(ed.Id) != ed) continue;
			if (ed.Clase == "muro_perimetral") continue;
			if (ed.Id == 517 || ed.Id == 519 || ed.Id == 521) continue; // Interiores y accesos a medida bajo demanda en HitosCoromotoManager (#517 Panadería, #519 Tu Casa + Carpintería, #521 Muro Verde Menta)
			var fp = ed.Footprint;
			if (fp == null || fp.Length < 3) continue;

			// Asegurar signo de normal exterior CW
			float area2 = 0.0f;
			int n = fp.Length;
			for (int i = 0; i < n; i++) area2 += fp[i].X * fp[(i + 1) % n].Y - fp[(i + 1) % n].X * fp[i].Y;
			float signCW = area2 >= 0.0f ? 1.0f : -1.0f;

			float styleSeed = ((ed.Id * 73 + ed.ColorIdx * 19) % 100) / 100.0f;
			string nomLow = (ed.Nombre ?? "").ToLowerInvariant();
			bool esComercio = (styleSeed > 0.66f) ||
							  nomLow.Contains("panader") || nomLow.Contains("supermercado") ||
							  nomLow.Contains("bodega") || nomLow.Contains("siglo") ||
							  nomLow.Contains("comerc") || nomLow.Contains("ali fung") ||
							  nomLow.Contains("licorer") || nomLow.Contains("mercado") ||
							  nomLow.Contains("minas grill") || nomLow.Contains("porkis") ||
							  nomLow.Contains("don divino") || nomLow.Contains("manantial") ||
							  nomLow.Contains("chinomotors") || nomLow.Contains("estación") ||
							  nomLow.Contains("estacion") || nomLow.Contains("rn maracay") ||
							  ed.Clase == "commercial" || ed.Clase == "retail";

			bool esPublico = nomLow.Contains("iglesia") || nomLow.Contains("policl") ||
							 nomLow.Contains("clínica") || nomLow.Contains("clinica") ||
							 nomLow.Contains("escuela") || nomLow.Contains("esc.") ||
							 nomLow.Contains("upta") || nomLow.Contains("inces") ||
							 nomLow.Contains("fetraragua") || nomLow.Contains("biblioteca") ||
							 nomLow.Contains("estadio") || nomLow.Contains("cancha") ||
							 nomLow.Contains("parque") || nomLow.Contains("casa #70") ||
							 ed.Clase == "church" || ed.Clase == "school" || ed.Clase == "public" || ed.Id == 1;

			var plan = new PlanAccesosEdificio
			{
				EsComercio = esComercio,
				EsPublicoOComercial = esComercio || esPublico,
				AristasDespejadas = new bool[n]
			};

			// Evaluar cada arista del perímetro exigiendo holgura real cercana (0.85m) y frontal (1.65m)
			var candidatas = new List<(int idx, float len, float uLibre, Vector2 posLibre, Vector2 outN, float distCalle)>();
			for (int i = 0; i < n; i++)
			{
				Vector2 p0 = fp[i];
				Vector2 p1 = fp[(i + 1) % n];
				float len = p0.DistanceTo(p1);
				if (len < 1.65f) continue;

				Vector2 dir = (p1 - p0) / len;
				Vector2 outN = new Vector2(dir.Y * signCW, -dir.X * signCW);

				// Comprobar que no sea medianera ciega y que exista al menos un tramo realmente libre frente a la arista
				bool esBlind = ed.BlindEdges != null && ed.BlindEdges.Contains(i);
				if (esBlind) continue;

				bool despejada = BuscarUDespejadoEnArista(
					p0, dir, len, outN, ed.Id, fp,
					nearD: 0.85f, nearRad: 0.42f, farD: 1.65f, farRad: 0.52f,
					out float uLibre, out Vector2 posLibre);
				plan.AristasDespejadas[i] = despejada;

				if (!despejada) continue;

				// Distancia a la vía más cercana desde un punto ligeramente delante del acceso despejado
				Vector2 frente = posLibre + outN * 2.2f;
				float dCalle = DistViaCercana(frente, 22.0f);
				candidatas.Add((i, len, uLibre, posLibre, outN, dCalle));
			}

			// Fallback ajustado SOLO si existe una arista no-ciega con holgura física real (>= 1.25m ancho y >= 1.20m libre al frente)
			// NUNCA colocar una puerta abriendo contra una pared sólida de ladrillo.
			if (candidatas.Count == 0)
			{
				for (int i = 0; i < n; i++)
				{
					Vector2 p0 = fp[i];
					Vector2 p1 = fp[(i + 1) % n];
					float len = p0.DistanceTo(p1);
					if (len < 1.25f) continue;

					bool esBlind = ed.BlindEdges != null && ed.BlindEdges.Contains(i);
					if (esBlind) continue;

					Vector2 dir = (p1 - p0) / len;
					Vector2 outN = new Vector2(dir.Y * signCW, -dir.X * signCW);
					if (!BuscarUDespejadoEnArista(
						p0, dir, len, outN, ed.Id, fp,
						nearD: 0.72f, nearRad: 0.36f, farD: 1.22f, farRad: 0.40f,
						out float uLibre, out Vector2 posLibre))
					{
						continue;
					}

					plan.AristasDespejadas[i] = true;
					float dCalle = DistViaCercana(posLibre + outN * 1.8f, 22.0f);
					candidatas.Add((i, len, uLibre, posLibre, outN, dCalle));
				}
			}

			// Si el inmueble está 100% rodeado por edificios vecinos (anexo interno de manzana sin frente exterior),
			// dejarlo sin puertas ni hidratación interior en lugar de abrir una puerta absurda contra un muro sólido.
			if (candidatas.Count == 0)
			{
				continue;
			}

			// Ordenar candidatas por cercanía a vía pública (desempatando por longitud de fachada)
			candidatas.Sort((a, b) =>
			{
				int cmp = a.distCalle.CompareTo(b.distCalle);
				return cmp != 0 ? cmp : b.len.CompareTo(a.len);
			});

			{
				var prim = candidatas[0];
				bool esComplejoGrande = ed.Area >= 350.0f;
				plan.TieneAccesoCalle = prim.distCalle < 15.5f || esComplejoGrande;
				bool esGrande = (ed.Area >= 140.0f) || (prim.len >= 9.0f) || esComercio;

				// 1. Acceso principal (Minas Grill recibe 2 amplios arcos comerciales abiertos a la Av. Bolívar igual que en la vida real)
				if (EdificioInterior.EsEdificioMinasGrill(ed) && prim.len >= 20.0f)
				{
					Vector2 p0 = fp[prim.idx], p1 = fp[(prim.idx + 1) % n];
					Vector2 dir = (p1 - p0) / prim.len;
					float uDer = prim.len * 0.25f; // Bahía abierta principal derecha (~10.6m)
					float uIzq = prim.len * 0.67f; // Bahía abierta izquierda (~8.8m)
					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = prim.idx,
						UEnArista = uDer,
						Ancho = Mathf.Min(10.6f, prim.len * 0.25f),
						Tipo = TipoPuertaInteractiva.SantaMariaComercial,
						PosicionXZ = p0 + dir * uDer,
						NormalExterior = prim.outN
					});
					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = prim.idx,
						UEnArista = uIzq,
						Ancho = Mathf.Min(8.8f, prim.len * 0.21f),
						Tipo = TipoPuertaInteractiva.SantaMariaComercial,
						PosicionXZ = p0 + dir * uIzq,
						NormalExterior = prim.outN
					});
				}
				else if (esGrande && prim.len >= 4.4f)
				{
					Vector2 p0 = fp[prim.idx], p1 = fp[(prim.idx + 1) % n];
					Vector2 dir = (p1 - p0) / prim.len;
					TipoPuertaInteractiva tipoGrande = esComercio
						? TipoPuertaInteractiva.SantaMariaComercial
						: TipoPuertaInteractiva.PortonGarajeDoble;
					float anchoG = Mathf.Clamp(prim.len * 0.38f, 3.10f, 3.95f);

					// Verificar si ambos puntos (portón + peatonal) están despejados; si la arista es parcialmente adosada usar uLibre
					float uPorton = prim.len * 0.34f;
					float uPeaton = prim.len * 0.78f;
					bool ambosLibres = prim.len >= 7.2f &&
						PuntoDespejadoParaAcceso(p0 + dir * uPorton, prim.outN, ed.Id, fp, 0.85f, 0.42f, 1.65f, 0.52f) &&
						PuntoDespejadoParaAcceso(p0 + dir * uPeaton, prim.outN, ed.Id, fp, 0.85f, 0.42f, 1.65f, 0.52f);

					if (ambosLibres)
					{
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = prim.idx,
							UEnArista = uPorton,
							Ancho = anchoG,
							Tipo = tipoGrande,
							PosicionXZ = p0 + dir * uPorton,
							NormalExterior = prim.outN
						});
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = prim.idx,
							UEnArista = uPeaton,
							Ancho = 1.08f,
							Tipo = TipoPuertaInteractiva.PuertaResidencial,
							PosicionXZ = p0 + dir * uPeaton,
							NormalExterior = prim.outN
						});
					}
					else
					{
						bool cabePortonEnU = prim.uLibre >= anchoG * 0.5f + 0.35f && (prim.len - prim.uLibre) >= anchoG * 0.5f + 0.35f;
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = prim.idx,
							UEnArista = prim.uLibre,
							Ancho = cabePortonEnU ? anchoG : 1.08f,
							Tipo = cabePortonEnU ? tipoGrande : TipoPuertaInteractiva.PuertaResidencial,
							PosicionXZ = prim.posLibre,
							NormalExterior = prim.outN
						});
					}
				}
				else
				{
					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = prim.idx,
						UEnArista = prim.uLibre,
						Ancho = Mathf.Clamp(prim.len * 0.45f, 0.96f, 1.08f),
						Tipo = TipoPuertaInteractiva.PuertaResidencial,
						PosicionXZ = prim.posLibre,
						NormalExterior = prim.outN
					});
				}

				// 2. Puertas secundarias automáticas:
				//    - En ESQUINA (otra arista perpendicular |dot| < 0.48 que da a vía pública dist < 11.5m)
				//    - Y SIEMPRE puerta trasera al patio interior / fondo (hasta 2 accesos en complejos grandes >= 350m²
				//      con orientaciones distintas), garantizando que ningún patio interior grande quede sellado sin paso.
				bool tieneEsquina = false;
				var patioCands = new List<(float score, int k)>();

				for (int k = 1; k < candidatas.Count; k++)
				{
					var sec = candidatas[k];
					if (sec.len < 1.85f) continue;
					float dot = prim.outN.Dot(sec.outN);
					bool esEsquina = !tieneEsquina && Mathf.Abs(dot) < 0.48f && sec.distCalle < 11.5f;
					if (esEsquina)
					{
						bool secPorton = esGrande && sec.len >= 5.2f && plan.Accesos.Count == 1 &&
							sec.uLibre >= 1.95f && (sec.len - sec.uLibre) >= 1.95f;
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = sec.idx,
							UEnArista = sec.uLibre,
							Ancho = secPorton ? 3.25f : 1.06f,
							Tipo = secPorton
								? (esComercio ? TipoPuertaInteractiva.SantaMariaComercial : TipoPuertaInteractiva.PortonGarajeDoble)
								: TipoPuertaInteractiva.PuertaResidencial,
							PosicionXZ = sec.posLibre,
							NormalExterior = sec.outN
						});
						tieneEsquina = true;
						continue;
					}

					// Candidata a puerta trasera / patio (opuesta o orientada hacia patio interior / flanco alejado de la calle)
					bool esTrasera = dot < -0.25f || (dot < 0.35f && sec.distCalle > prim.distCalle + 1.8f) || (esComplejoGrande && dot < 0.45f);
					if (esTrasera)
					{
						float sc = sec.len + (dot < -0.35f ? 6.0f : 0.0f) + (sec.distCalle > prim.distCalle + 2.0f ? 2.5f : 0.0f);
						patioCands.Add((sc, k));
					}
				}

				patioCands.Sort((a, b) => b.score.CompareTo(a.score));
				int maxPatioPuertas = esComplejoGrande ? 2 : 1;
				var patioNormales = new List<Vector2>(2);
				foreach (var (_, kPat) in patioCands)
				{
					if (patioNormales.Count >= maxPatioPuertas) break;
					var pat = candidatas[kPat];
					// Evitar duplicar dos puertas traseras mirando exactamente hacia el mismo lado
					bool mismaDir = false;
					foreach (var pn in patioNormales)
					{
						if (pn.Dot(pat.outN) > 0.60f) { mismaDir = true; break; }
					}
					if (mismaDir) continue;

					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = pat.idx,
						UEnArista = pat.uLibre,
						Ancho = 1.08f,
						Tipo = TipoPuertaInteractiva.PuertaResidencial,
						PosicionXZ = pat.posLibre,
						NormalExterior = pat.outN
					});
					patioNormales.Add(pat.outN);
				}
			}

			_planes[ed.Id] = plan;
		}
	}

	public override void _Process(double delta)
	{
		if (_mundo == null || _jugador == null || !IsInstanceValid(_jugador)) return;

		float dt = (float)delta;

		// Sincronizar luz interior horneada con día/noche cada 0.5s (0 costo GPU)
		_acumLuz += dt;
		if (_acumLuz >= 0.5f)
		{
			_acumLuz = 0.0f;
			BibliotecaInteriores.ActualizarIluminacionNocturna(_mundo.Clima?.FactorOscuridad ?? 0.0f);
		}

		// Evaluar la burbuja cada 0.25s en móvil / 0.22s en integrada / 0.12s en dedicada
		float intervaloCheck = _esMovil ? 0.25f : (_esGpuIntegrada ? 0.22f : 0.12f);
		_acumCheck += dt;
		if (_acumCheck < intervaloCheck) return;
		_acumCheck = 0.0f;

		Vector3 focoPos = _jugador.GlobalPosition;
		if (_jugador.EnModoDron && focoPos.Y > 42.0f)
		{
			// Si vuela alto en dron, no hidratar interiores innecesarios
			return;
		}

		// Si circula en vehículo o se desplaza rápido a pie por la avenida, pausar nuevas hidrataciones automáticas para mantener 0 tirones
		float velAprox = focoPos.DistanceTo(_ultimaPosEval) / intervaloCheck;
		_ultimaPosEval = focoPos;
		// En móvil: jamás hidratar interiores automáticamente mientras vas en vehículo o corriendo por la acera (evita tirones de 170-530ms)
		bool enCualquierVehiculo = _jugador.EnVehiculo || _jugador.EnMoto || _jugador.EnTanque;
		bool altaVelocidad = _esMovil
			? (enCualquierVehiculo || velAprox > 1.5f)
			: (_esGpuIntegrada ? ((enCualquierVehiculo && velAprox > 5.0f) || velAprox > 3.5f) : (enCualquierVehiculo && velAprox > 14.0f));

		// 1. Descargar (evict) el interior más lejano si supera _radioDescargar y no ha sido promovido a destructible
		int idEvict = -1;
		float maxDistSq = _radioDescargar * _radioDescargar;
		foreach (var kv in _activos)
		{
			var inter = kv.Value;
			if (inter == null || !IsInstanceValid(inter) || inter.PromovidoADestructible) continue;
			float dSq = DistCuadradaAEdificio(focoPos, inter.Registro);
			if (dSq > maxDistSq)
			{
				maxDistSq = dSq;
				idEvict = kv.Key;
			}
		}
		if (idEvict >= 0)
		{
			DescargarInterior(idEvict);
			if (_esGpuIntegrada) return;
		}

		if (altaVelocidad) return;

		ulong ahoraMs = Time.GetTicksMsec();
		ulong cooldownMs = _esMovil ? 2400UL : (_esGpuIntegrada ? 900UL : 0UL);
		if (cooldownMs > 0 && (ahoraMs - _ultimaHidratacionAutoMs) < cooldownMs) return;

		// 2. Si había una hidratación diferida tras desalojo móvil, completarla limpiamente (0 ping-pong)
		if (_pendienteHidratarId >= 0)
		{
			int pendId = _pendienteHidratarId;
			_pendienteHidratarId = -1;
			if (_activos.Count < _maxActivos)
			{
				var regPend = _mundo.ObtenerEdificioPorId(pendId);
				if (regPend != null && !regPend.Destruido && !regPend.InteriorActivo && _planes.ContainsKey(pendId))
				{
					if (DistCuadradaAEdificio(focoPos, regPend) < _radioHidratar * _radioHidratar)
					{
						HidratarEdificio(regPend);
						_ultimaHidratacionAutoMs = ahoraMs;
						return;
					}
				}
			}
		}

		// 3. Hidratar máx 1 edificio por tick en móvil/integrada, usando distancia geométrica estricta (sin ping-pong)
		int maxHidratarTick = _esGpuIntegrada ? 1 : 2;
		for (int paso = 0; paso < maxHidratarTick; paso++)
		{
			Mundo.EdificioRegistro mejorCand = null;
			float mejorDistSq = _radioHidratar * _radioHidratar;

			foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(focoPos, _radioHidratar + 16.0f))
			{
				if (_mundo.ObtenerEdificioPorId(ed.Id) != ed) continue;
				if (ed.Destruido || ed.InteriorActivo) continue;
				if (!_planes.ContainsKey(ed.Id)) continue;
				if (_tiempoDescargadoMs.TryGetValue(ed.Id, out ulong tDesc) && (ahoraMs - tDesc) < 6000UL) continue;
				float dSq = DistCuadradaAEdificio(focoPos, ed);
				if (dSq < mejorDistSq)
				{
					mejorDistSq = dSq;
					mejorCand = ed;
				}
			}

			if (mejorCand == null) break;
			if (paso > 0 && mejorDistSq > 18.0f * 18.0f) break;

			// Si alcanzamos el tope LRU, desalojar el más lejano solo con histéresis estricta y nunca si está pegado (< 6m)
			if (_activos.Count >= _maxActivos)
			{
				int masLejanoId = -1;
				float masLejanoSq = -1.0f;
				ulong minEstanciaMs = _esMovil ? 4500UL : 1600UL;
				foreach (var kv in _activos)
				{
					if (kv.Key == _edificioProtegidoId) continue;
					if (kv.Value == null || !IsInstanceValid(kv.Value) || kv.Value.PromovidoADestructible) continue;
					if (_tiempoHidratadoMs.TryGetValue(kv.Key, out ulong tH) && (ahoraMs - tH) < minEstanciaMs) continue;
					float dSq = DistCuadradaAEdificio(focoPos, kv.Value.Registro);
					if (dSq > masLejanoSq)
					{
						masLejanoSq = dSq;
						masLejanoId = kv.Key;
					}
				}

				float histeresisM = _esMovil ? 5.0f : 3.5f;
				bool lejanoProtegido = _esMovil && masLejanoSq < 6.0f * 6.0f;
				if (masLejanoId >= 0 && !lejanoProtegido && Mathf.Sqrt(mejorDistSq) + histeresisM < Mathf.Sqrt(masLejanoSq))
				{
					DescargarInterior(masLejanoId);
					if (_esMovil)
					{
						// En móvil: diferir la hidratación del candidato elegido al siguiente tick para evitar 2 rebuilds en 1 frame
						_pendienteHidratarId = mejorCand.Id;
						_ultimaHidratacionAutoMs = ahoraMs;
						break;
					}
					HidratarEdificio(mejorCand);
					_ultimaHidratacionAutoMs = ahoraMs;
				}
				else
				{
					break;
				}
			}
			else
			{
				HidratarEdificio(mejorCand);
				_ultimaHidratacionAutoMs = ahoraMs;
			}
		}
	}

	public PlanAccesosEdificio ObtenerPlanAccesos(int edificioId)
	{
		return _planes.TryGetValue(edificioId, out var plan) ? plan : null;
	}

	/// <summary>
	/// Hidrata de inmediato un edificio específico (ej. cuando el jugador pulsa E / USAR frente a una fachada recién alcanzada).
	/// </summary>
	public bool HidratarInmediato(int edificioId)
	{
		if (_mundo == null) return false;
		if (_activos.ContainsKey(edificioId)) return true;
		var reg = _mundo.ObtenerEdificioPorId(edificioId);
		if (reg == null || reg.Destruido || reg.InteriorActivo) return false;
		if (!_planes.ContainsKey(edificioId)) return false;

		if (_activos.Count >= _maxActivos)
		{
			Vector3 foco = _jugador != null && IsInstanceValid(_jugador) ? _jugador.GlobalPosition : new Vector3(reg.CentroXZ.X, reg.BaseY, reg.CentroXZ.Y);
			int masLejanoId = -1;
			float masLejanoSq = -1.0f;
			foreach (var kv in _activos)
			{
				if (kv.Value == null || !IsInstanceValid(kv.Value) || kv.Value.PromovidoADestructible) continue;
				float dSq = DistCuadradaAEdificio(foco, kv.Value.Registro);
				if (dSq > masLejanoSq)
				{
					masLejanoSq = dSq;
					masLejanoId = kv.Key;
				}
			}
			if (masLejanoId >= 0) DescargarInterior(masLejanoId);
		}

		HidratarEdificio(reg);
		return _activos.ContainsKey(edificioId);
	}

	private void HidratarEdificio(Mundo.EdificioRegistro reg)
	{
		if (reg == null || reg.Destruido || reg.InteriorActivo) return;
		if (!_planes.TryGetValue(reg.Id, out var plan)) return;

		reg.InteriorActivo = true;
		ulong t0 = Time.GetTicksMsec();
		_mundo.ReconstruirChunk(reg.Chunk);

		_estados.TryGetValue(reg.Id, out var estado);
		var interior = new EdificioInterior();
		AddChild(interior);
		interior.Inicializar(reg, plan, estado, _mundo, _gestor, this, _esMovil);
		_activos[reg.Id] = interior;
		_tiempoHidratadoMs[reg.Id] = Time.GetTicksMsec();

		TelemetriaLive.Info("INTERIORES",
			$"Hidratado Ed#{reg.Id} '{reg.Nombre}' ({reg.Pisos}p, {reg.Area:F0}m²) en {Time.GetTicksMsec() - t0} ms | " +
			$"puertas={interior.Puertas.Count} vidrios={interior.Vidrios.Count} corotos={interior.Corotos.Count} ascensor={(interior.Ascensor != null)} | activos={_activos.Count}");
	}

	public void DescargarTodosParaAr()
	{
		if (_activos.Count == 0) return;
		var ids = new List<int>(_activos.Keys);
		foreach (int id in ids)
		{
			if (_activos.TryGetValue(id, out var inter) && inter != null && IsInstanceValid(inter) && inter.PromovidoADestructible)
				continue;
			DescargarInterior(id);
		}
	}

	private void DescargarInterior(int id)
	{
		if (!_activos.TryGetValue(id, out var interior)) return;
		_activos.Remove(id);
		_tiempoHidratadoMs.Remove(id);
		_tiempoDescargadoMs[id] = Time.GetTicksMsec();

		if (interior != null && IsInstanceValid(interior))
		{
			var reg = interior.Registro;
			_mundo?.Vehiculos?.NotificarInteriorDescargado(id);
			interior.GetParent()?.RemoveChild(interior);
			interior.QueueFree();
			if (reg != null && !reg.Destruido)
			{
				reg.InteriorActivo = false;
				_mundo.ReconstruirChunk(reg.Chunk);
			}
		}
	}

	public EdificioInterior ObtenerInteriorActivo(int edificioId)
	{
		if (_activos.TryGetValue(edificioId, out var inter) && IsInstanceValid(inter)) return inter;
		foreach (var p in _promovidosVivos)
		{
			if (p != null && IsInstanceValid(p) && p.Registro.Id == edificioId) return p;
		}
		return null;
	}

	public void PromoverInteriorADestructible(int edificioId, Vector3 puntoImpacto, bool esExplosion = false)
	{
		if (_activos.TryGetValue(edificioId, out var inter) && IsInstanceValid(inter))
		{
			_activos.Remove(edificioId);
			inter.PromoverADestructible(puntoImpacto, _gestor, esExplosion);
			_promovidosVivos.Add(inter);
			// Mantener lista de promovidos acotada, sin desalojar jamás la Sala VIP de Casa #70 (id=1)
			if (_promovidosVivos.Count > 12)
			{
				int idxEvict = _promovidosVivos.FindIndex(x => x?.Registro?.Id != 1);
				if (idxEvict < 0) idxEvict = 0;
				var viejo = _promovidosVivos[idxEvict];
				_promovidosVivos.RemoveAt(idxEvict);
				if (viejo != null && IsInstanceValid(viejo)) viejo.QueueFree();
			}
		}
	}

	public void NotificarColapsoPiso(int edificioId, int pisoBase)
	{
		var inter = ObtenerInteriorActivo(edificioId);
		inter?.DespertarPorColapsoPiso(pisoBase, _gestor);
	}

	public void NotificarPiezaDestruida(int edificioId, int pisoDestruido, Vector3 posDestruida, float radio)
	{
		var inter = ObtenerInteriorActivo(edificioId);
		inter?.VerificarSoporteTrasDestruccion(pisoDestruido, posDestruida, radio, _gestor);
	}

	public void DespertarCorotosEnArea(Vector3 centro, float radio)
	{
		float maxBroadSq = (radio + 24.0f) * (radio + 24.0f);
		foreach (var inter in _activos.Values)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			if (DistCuadradaAEdificio(centro, inter.Registro) > maxBroadSq) continue;
			inter.DespertarCorotosEnArea(centro, radio, _gestor);
		}
		foreach (var inter in _promovidosVivos)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			if (DistCuadradaAEdificio(centro, inter.Registro) > maxBroadSq) continue;
			inter.DespertarCorotosEnArea(centro, radio, _gestor);
		}
	}

	public void AplicarExplosionEnInteriores(Vector3 centro, float radio, float danoMax, float fuerzaImpulso)
	{
		// Margen amplio (+24m) para alcanzar corotos/neveras empujados fuera de la huella original del edificio
		float maxBroadSq = (radio + 24.0f) * (radio + 24.0f);
		var snapActivos = new List<EdificioInterior>(_activos.Values);
		foreach (var inter in snapActivos)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			if (DistCuadradaAEdificio(centro, inter.Registro) > maxBroadSq) continue;
			inter.AplicarExplosionEnInterior(centro, radio, danoMax, fuerzaImpulso, _gestor);
		}
		var snapPromovidos = new List<EdificioInterior>(_promovidosVivos);
		foreach (var inter in snapPromovidos)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			if (DistCuadradaAEdificio(centro, inter.Registro) > maxBroadSq) continue;
			inter.AplicarExplosionEnInterior(centro, radio, danoMax, fuerzaImpulso, _gestor);
		}
	}

	// Persistencia ligera entre descarga y recarga LRU
	private EstadoEdificioPersistente ObtenerOCrearEstado(int edId)
	{
		if (!_estados.TryGetValue(edId, out var est))
		{
			est = new EstadoEdificioPersistente();
			_estados[edId] = est;
		}
		return est;
	}

	public void RegistrarEstadoPuerta(int edId, int idxPuerta, bool abierta, bool arrancada)
	{
		var est = ObtenerOCrearEstado(edId);
		if (arrancada) est.PuertasArrancadas.Add(idxPuerta);
		if (abierta) est.PuertasAbiertas.Add(idxPuerta);
		else est.PuertasAbiertas.Remove(idxPuerta);
	}

	public void RegistrarPuertaDesbloqueada(int edId, int idxPuerta)
	{
		ObtenerOCrearEstado(edId).PuertasDesbloqueadas.Add(idxPuerta);
	}

	public List<string> ExportarPuertasDesbloqueadas()
	{
		var res = new List<string>();
		foreach (var kv in _estados)
		{
			if (kv.Value?.PuertasDesbloqueadas == null) continue;
			foreach (int idx in kv.Value.PuertasDesbloqueadas)
			{
				res.Add($"{kv.Key}:{idx}");
			}
		}
		return res;
	}

	public void ImportarPuertasDesbloqueadas(IEnumerable<string> claves)
	{
		if (claves == null) return;
		foreach (var c in claves)
		{
			if (string.IsNullOrWhiteSpace(c)) continue;
			var parts = c.Split(':');
			if (parts.Length == 2 && int.TryParse(parts[0], out int edId) && int.TryParse(parts[1], out int idx))
			{
				ObtenerOCrearEstado(edId).PuertasDesbloqueadas.Add(idx);
			}
		}
	}

	public void RegistrarVidrioRoto(int edId, int idxVidrio)
	{
		ObtenerOCrearEstado(edId).VidriosRotos.Add(idxVidrio);
	}

	// =========================================================================
	// Consultas de interacción para Jugador y Moto Urbana
	// =========================================================================

	public PuertaInteractiva BuscarPuertaCercana(Vector3 pos, float maxDist, bool soloPortones = false)
	{
		PuertaInteractiva mejor = null;
		float mejorSq = maxDist * maxDist;

		void EvaluarLista(IReadOnlyList<PuertaInteractiva> lista)
		{
			if (lista == null) return;
			for (int i = 0; i < lista.Count; i++)
			{
				var p = lista[i];
				if (p == null || !IsInstanceValid(p) || p.Arrancada) continue;
				if (soloPortones && p.Tipo != TipoPuertaInteractiva.PortonGarajeDoble && p.Tipo != TipoPuertaInteractiva.SantaMariaComercial) continue;
				float dSq = p.CentroVanoWorld.DistanceSquaredTo(pos);
				if (dSq < mejorSq)
				{
					mejorSq = dSq;
					mejor = p;
				}
			}
		}

		foreach (var inter in _activos.Values)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			EvaluarLista(inter.Puertas);
		}
		foreach (var inter in _promovidosVivos)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			EvaluarLista(inter.Puertas);
		}
		if (_mundo != null)
		{
			foreach (var ed in _mundo.ObtenerEdificiosDestructibles())
			{
				if (ed == null || !IsInstanceValid(ed)) continue;
				EvaluarLista(ed.PuertasPropias);
			}
		}
		return mejor;
	}

	public AscensorInteractivo BuscarAscensorConJugadorDentro(Vector3 posJugador)
	{
		foreach (var inter in _activos.Values)
		{
			if (inter?.Ascensor != null && IsInstanceValid(inter.Ascensor) && inter.Ascensor.JugadorDentroDeCabina(posJugador))
			{
				return inter.Ascensor;
			}
		}
		return null;
	}

	/// <summary>
	/// Abre automáticamente portones de garaje o santamarías cuando la Moto Urbana se aproxima de frente (< 4.2m).
	/// </summary>
	public void AbrirPortonCercanoParaMoto(Vector3 posMoto, Vector3 frenteMoto)
	{
		var porton = BuscarPuertaCercana(posMoto + frenteMoto * 1.6f, 4.2f, soloPortones: true);
		if (porton != null && !porton.Abierta)
		{
			porton.AbrirSiCerrada(posMoto, _gestor?.Audio);
		}
	}

	private static float DistCuadradaAEdificio(Vector3 pos, Mundo.EdificioRegistro ed)
	{
		float qx = Mathf.Clamp(pos.X, ed.MinX, ed.MaxX);
		float qz = Mathf.Clamp(pos.Z, ed.MinZ, ed.MaxZ);
		float dx = pos.X - qx;
		float dz = pos.Z - qz;
		return dx * dx + dz * dz;
	}
}

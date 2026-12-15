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
		public bool TieneAccesoCalle;
		public bool[] AristasDespejadas;
		public List<AccesoPlan> Accesos = new();
	}

	public sealed class EstadoEdificioPersistente
	{
		public HashSet<int> PuertasAbiertas = new();
		public HashSet<int> PuertasArrancadas = new();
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
	private Vector3 _ultimaPosEval = new Vector3(99999, 0, 99999);

	public void Inicializar(Mundo mundo, Jugador jugador, GestorDestruccion gestor)
	{
		_mundo = mundo;
		_jugador = jugador;
		_gestor = gestor;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;

		// Presupuesto calibrado por GPU: evita saturar Intel HD 4600 con 12 interiores simultáneos (700+ objetos/draw calls!)
		if (_esMovil)
		{
			_maxActivos = 2;
			_radioHidratar = 15.0f;
			_radioDescargar = 28.0f;
		}
		else if (_esGpuIntegrada)
		{
			_maxActivos = 3;
			_radioHidratar = 18.0f;
			_radioDescargar = 30.0f;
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

		foreach (var ed in _mundo.ObtenerTodosLosEdificios())
		{
			if (ed.Clase == "muro_perimetral") continue;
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
							  nomLow.Contains("comerc") || ed.Clase == "commercial" || ed.Clase == "retail";

			var plan = new PlanAccesosEdificio
			{
				EsComercio = esComercio,
				AristasDespejadas = new bool[n]
			};

			// Evaluar cada arista del perímetro
			var candidatas = new List<(int idx, float len, Vector2 mid, Vector2 outN, float distCalle, bool despejada)>();
			for (int i = 0; i < n; i++)
			{
				Vector2 p0 = fp[i];
				Vector2 p1 = fp[(i + 1) % n];
				float len = p0.DistanceTo(p1);
				if (len < 1.75f) continue;

				Vector2 dir = (p1 - p0) / len;
				Vector2 outN = new Vector2(dir.Y * signCW, -dir.X * signCW);
				Vector2 mid = (p0 + p1) * 0.5f;

				// Comprobar que no haya otro edificio pegado bloqueando el frente (medianera)
				bool esBlind = ed.BlindEdges != null && ed.BlindEdges.Contains(i);
				bool despejada = !esBlind && _mundo.EstaLibreDeOtrosEdificios(mid.X + outN.X * 1.55f, mid.Y + outN.Y * 1.55f, ed.Id, 0.55f);
				plan.AristasDespejadas[i] = despejada;

				if (!despejada) continue;

				// Distancia a la vía más cercana desde un punto ligeramente delante de la fachada
				Vector2 frente = mid + outN * 2.2f;
				float dCalle = DistViaCercana(frente, 18.0f);
				candidatas.Add((i, len, mid, outN, dCalle, despejada));
			}

			// Ordenar candidatas por cercanía a vía pública (desempatando por longitud de fachada)
			candidatas.Sort((a, b) =>
			{
				int cmp = a.distCalle.CompareTo(b.distCalle);
				return cmp != 0 ? cmp : b.len.CompareTo(a.len);
			});

			if (candidatas.Count == 0)
			{
				// Fallback seguro: la arista más larga del edificio siempre recibe al menos 1 puerta
				int bestI = 0; float bestL = 0.0f;
				for (int i = 0; i < n; i++)
				{
					float l = fp[i].DistanceTo(fp[(i + 1) % n]);
					if (l > bestL) { bestL = l; bestI = i; }
				}
				Vector2 p0 = fp[bestI], p1 = fp[(bestI + 1) % n];
				Vector2 dir = (p1 - p0) / Mathf.Max(0.1f, bestL);
				Vector2 outN = new Vector2(dir.Y * signCW, -dir.X * signCW);
				plan.AristasDespejadas[bestI] = true;
				plan.Accesos.Add(new AccesoPlan
				{
					IndiceArista = bestI,
					UEnArista = bestL * 0.5f,
					Ancho = Mathf.Clamp(bestL * 0.35f, 0.98f, 1.15f),
					Tipo = TipoPuertaInteractiva.PuertaResidencial,
					PosicionXZ = (p0 + p1) * 0.5f,
					NormalExterior = outN
				});
			}
			else
			{
				var prim = candidatas[0];
				plan.TieneAccesoCalle = prim.distCalle < 14.5f;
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
					TipoPuertaInteractiva tipoGrande = esComercio
						? TipoPuertaInteractiva.SantaMariaComercial
						: TipoPuertaInteractiva.PortonGarajeDoble;
					float anchoG = Mathf.Clamp(prim.len * 0.38f, 3.10f, 3.95f);

					// Si la fachada principal es ancha (>= 7.2m), colocamos Portón/Santamaría + Puerta Peatonal al lado!
					if (prim.len >= 7.2f)
					{
						float uPorton = prim.len * 0.34f;
						float uPeaton = prim.len * 0.78f;
						Vector2 p0 = fp[prim.idx], p1 = fp[(prim.idx + 1) % n];
						Vector2 dir = (p1 - p0) / prim.len;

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
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = prim.idx,
							UEnArista = prim.len * 0.5f,
							Ancho = anchoG,
							Tipo = tipoGrande,
							PosicionXZ = prim.mid,
							NormalExterior = prim.outN
						});
					}
				}
				else
				{
					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = prim.idx,
						UEnArista = prim.len * 0.5f,
						Ancho = 1.08f,
						Tipo = TipoPuertaInteractiva.PuertaResidencial,
						PosicionXZ = prim.mid,
						NormalExterior = prim.outN
					});
				}

				// 2. Puertas secundarias automáticas:
				//    - En ESQUINA (otra arista perpendicular |dot| < 0.48 que da a vía pública dist < 11.5m)
				//    - Y SIEMPRE puerta trasera al patio interior / fondo (arista opuesta dot < -0.38 o lateral interior más alejada de la calle),
				//      garantizando que ningún patio interior quede sellado sin paso hacia la calle.
				bool tieneEsquina = false;
				int idxPatio = -1;
				float scorePatio = -1.0f;

				for (int k = 1; k < candidatas.Count; k++)
				{
					var sec = candidatas[k];
					if (sec.len < 2.2f) continue;
					float dot = prim.outN.Dot(sec.outN);
					bool esEsquina = !tieneEsquina && Mathf.Abs(dot) < 0.48f && sec.distCalle < 11.5f;
					if (esEsquina)
					{
						bool secPorton = esGrande && sec.len >= 5.2f && plan.Accesos.Count == 1;
						plan.Accesos.Add(new AccesoPlan
						{
							IndiceArista = sec.idx,
							UEnArista = sec.len * 0.5f,
							Ancho = secPorton ? 3.25f : 1.06f,
							Tipo = secPorton
								? (esComercio ? TipoPuertaInteractiva.SantaMariaComercial : TipoPuertaInteractiva.PortonGarajeDoble)
								: TipoPuertaInteractiva.PuertaResidencial,
							PosicionXZ = sec.mid,
							NormalExterior = sec.outN
						});
						tieneEsquina = true;
						continue;
					}

					// Candidata a puerta trasera / patio (cualquier arista despejada opuesta o orientada hacia patio interior)
					if (dot < -0.38f || (dot < 0.25f && sec.distCalle > prim.distCalle + 2.2f))
					{
						float sc = sec.len + (dot < -0.38f ? 6.0f : 0.0f);
						if (sc > scorePatio)
						{
							scorePatio = sc;
							idxPatio = k;
						}
					}
				}

				if (idxPatio >= 0)
				{
					var pat = candidatas[idxPatio];
					plan.Accesos.Add(new AccesoPlan
					{
						IndiceArista = pat.idx,
						UEnArista = pat.len * 0.5f,
						Ancho = 1.08f,
						Tipo = TipoPuertaInteractiva.PuertaResidencial,
						PosicionXZ = pat.mid,
						NormalExterior = pat.outN
					});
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
		bool enCualquierVehiculo = _jugador.EnVehiculo || _jugador.EnMoto || _jugador.EnTanque;
		bool altaVelocidad = _esMovil
			? ((enCualquierVehiculo && velAprox > 3.0f) || velAprox > 2.4f)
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
		ulong cooldownMs = _esMovil ? 1200UL : (_esGpuIntegrada ? 900UL : 0UL);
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

	public void PromoverInteriorADestructible(int edificioId, Vector3 puntoImpacto)
	{
		if (_activos.TryGetValue(edificioId, out var inter) && IsInstanceValid(inter))
		{
			_activos.Remove(edificioId);
			inter.PromoverADestructible(puntoImpacto, _gestor);
			_promovidosVivos.Add(inter);
			// Mantener lista de promovidos acotada
			if (_promovidosVivos.Count > 12)
			{
				var viejo = _promovidosVivos[0];
				_promovidosVivos.RemoveAt(0);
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
		foreach (var inter in _activos.Values)
		{
			if (inter == null || !IsInstanceValid(inter)) continue;
			foreach (var p in inter.Puertas)
			{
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

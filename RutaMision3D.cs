using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema de guía GPS 3D con flechas luminosas animadas por la ruta más rápida (A* sobre red real de calles)
/// para misiones tácticas. Cambia de color dinámicamente según la distancia real de ruta:
///   - Lejos (> 180 m): Cian eléctrico.
///   - Media (60..180 m): Cian -> Ámbar/Dorado.
///   - Cerca (< 60 m): Ámbar -> Verde neón (vehículo aliado) o Rojo-Naranja intenso pulsante (objetivo hostil / callejón).
/// Cero asignaciones por frame en _Process y sin sombras para rendimiento máximo en móvil.
/// </summary>
public partial class RutaMision3D : Node3D
{
	private const int MaxFlechasPool = 36;
	private const float PasoEntreFlechasM = 5.0f;

	private static readonly Color ColorLejos = new Color(0.14f, 0.84f, 1.0f, 0.94f);
	private static readonly Color ColorMedio = new Color(1.0f, 0.77f, 0.14f, 0.95f);
	private static readonly Color ColorCercaAliado = new Color(0.16f, 1.0f, 0.44f, 0.98f);
	private static readonly Color ColorCercaHostil = new Color(1.0f, 0.20f, 0.12f, 0.98f);

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _grafoListo = false;

	private readonly List<Vector2> _nodos = new();
	private readonly List<List<(int vecino, float costo)>> _ady = new();

	private MeshInstance3D[] _flechas;
	private StandardMaterial3D[] _mats;
	private int _flechasActivas = 0;
	private float _acumRecalculo = 0.0f;
	private float _faseOnda = 0.0f;

	private Vector3? _destino;
	private bool _esAliado = true;
	private Vector2[] _polilineaOficial;

	public float DistanciaRutaMetros { get; private set; } = 0.0f;
	public bool RutaActiva => _flechasActivas > 0;
	public Vector3? SiguientePuntoGuiaMundo { get; private set; } = null;
	public bool JugadorEnSentidoContrario { get; private set; } = false;
	public bool JugadorFueraDeRuta { get; private set; } = false;
	public float DesvioPolilineaMetros { get; private set; } = 0.0f;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "RutaMision3D";
		CrearPoolFlechas();
	}

	/// <summary>
	/// Asigna la polilínea verificada de calles de la misión actual para que las flechas sigan siempre
	/// el centro real del asfalto sin atravesar paredes ni edificios jamás.
	/// </summary>
	public void EstablecerPolilineaGuiaOficial(Vector2[] polilinea)
	{
		_polilineaOficial = (polilinea != null && polilinea.Length >= 2) ? polilinea : null;
		_acumRecalculo = 0.0f;
	}

	public void EstablecerObjetivo(Vector3? destino, bool esAliado)
	{
		bool cambioEstado = (_destino.HasValue != destino.HasValue) || (_esAliado != esAliado);
		_destino = destino;
		_esAliado = esAliado;

		if (!destino.HasValue)
		{
			if (_flechasActivas > 0) OcultarTodas();
			return;
		}
		if (cambioEstado)
		{
			_acumRecalculo = 0.0f;
		}
	}

	private void CrearPoolFlechas()
	{
		if (_flechas != null) return;
		var mesh = ConstruirMeshFlechaChevron();
		_flechas = new MeshInstance3D[MaxFlechasPool];
		_mats = new StandardMaterial3D[MaxFlechasPool];
		for (int i = 0; i < MaxFlechasPool; i++)
		{
			var mat = new StandardMaterial3D
			{
				AlbedoColor = ColorLejos,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
				NoDepthTest = false,
			};
			var mi = new MeshInstance3D
			{
				Name = $"FlechaMision_{i}",
				Mesh = mesh,
				MaterialOverride = mat,
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(mi);
			_flechas[i] = mi;
			_mats[i] = mat;
		}
	}

	private static ArrayMesh ConstruirMeshFlechaChevron()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		void AgregarChevron(float zOff, float ancho, float largo, float grosor)
		{
			Vector3 punta = new Vector3(0.0f, 0.0f, zOff - largo * 0.55f);
			Vector3 alaIzq = new Vector3(-ancho * 0.5f, 0.0f, zOff + largo * 0.45f);
			Vector3 alaDer = new Vector3(ancho * 0.5f, 0.0f, zOff + largo * 0.45f);
			Vector3 intCen = new Vector3(0.0f, 0.0f, zOff + largo * 0.05f);
			Vector3 intIzq = new Vector3(-ancho * 0.5f + grosor, 0.0f, zOff + largo * 0.45f);
			Vector3 intDer = new Vector3(ancho * 0.5f - grosor, 0.0f, zOff + largo * 0.45f);

			st.AddVertex(punta); st.AddVertex(alaIzq); st.AddVertex(intIzq);
			st.AddVertex(punta); st.AddVertex(intIzq); st.AddVertex(intCen);
			st.AddVertex(punta); st.AddVertex(intCen); st.AddVertex(intDer);
			st.AddVertex(punta); st.AddVertex(intDer); st.AddVertex(alaDer);

			Vector3 vTop = new Vector3(0.0f, 0.36f, zOff - largo * 0.20f);
			Vector3 vBaseF = new Vector3(0.0f, 0.0f, zOff - largo * 0.50f);
			Vector3 vBaseB = new Vector3(0.0f, 0.0f, zOff + largo * 0.12f);
			st.AddVertex(vBaseF); st.AddVertex(vTop); st.AddVertex(vBaseB);
		}

		AgregarChevron(-0.44f, 1.65f, 1.22f, 0.40f);
		AgregarChevron(0.46f, 1.32f, 0.94f, 0.32f);

		st.GenerateNormals();
		return st.Commit();
	}

	private bool PuntoLibreDePared(Vector2 p, float margen = 1.35f)
	{
		return _mundo == null || _mundo.EstaLibreDeOtrosEdificios(p.X, p.Y, -1, margen);
	}

	private Godot.Collections.Array<Rid> ObtenerExclusionesJugador()
	{
		var excl = new Godot.Collections.Array<Rid>();
		if (_jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			excl.Add(_jugador.GetRid());
			if (_jugador.EnPickupTorreta && _jugador.PickupTorretaActual != null && GodotObject.IsInstanceValid(_jugador.PickupTorretaActual))
				excl.Add(_jugador.PickupTorretaActual.GetRid());
			if (_jugador.EnMiniTanque && _jugador.MiniTanqueActual != null && GodotObject.IsInstanceValid(_jugador.MiniTanqueActual))
				excl.Add(_jugador.MiniTanqueActual.GetRid());
			if (_jugador.EnMoto && _jugador.MotoActual != null && GodotObject.IsInstanceValid(_jugador.MotoActual))
				excl.Add(_jugador.MotoActual.GetRid());
			if (_jugador.EnTanque && _jugador.TanqueActual != null && GodotObject.IsInstanceValid(_jugador.TanqueActual))
				excl.Add(_jugador.TanqueActual.GetRid());
			if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null && GodotObject.IsInstanceValid(_jugador.VehiculoActual))
				excl.Add(_jugador.VehiculoActual.GetRid());
		}
		return excl;
	}

	/// <summary>
	/// Verifica que un punto para flecha esté libre de edificios Y libre de carros estacionados, escombros o barreras
	/// para que ninguna flecha atraviese jamás un vehículo u objeto 3D.
	/// </summary>
	private bool PuntoLibreDeObjetosYParedes(Vector2 p, PhysicsDirectSpaceState3D space, Godot.Collections.Array<Rid> excl, out float ySueloOut)
	{
		ySueloOut = _mundo != null ? _mundo.ObtenerAlturaSuelo(p.X, p.Y) : 0.0f;
		if (!PuntoLibreDePared(p, 1.35f)) return false;
		if (space == null) return true;

		var q = PhysicsRayQueryParameters3D.Create(
			new Vector3(p.X, ySueloOut + 3.2f, p.Y),
			new Vector3(p.X, ySueloOut - 0.5f, p.Y));
		q.CollisionMask = 1 | 4;
		q.Exclude = excl;
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hp = hit["position"].AsVector3();
			var col = hit["collider"].Obj as Node;
			bool esObjetoElevado = (hp.Y > ySueloOut + 0.34f);
			bool esVehiculoOProp = col != null && (
				VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) != null ||
				col is MotoUrbana || col is TanqueT72 || col is MiniTanquePuma || col is PickupTorretaM2 ||
				col.HasMeta("mision_vehiculo_nombre") ||
				col.HasMeta("is_carros_ambient") ||
				col.HasMeta("is_postes_ambient") ||
				col.HasMeta("is_arboles_ambient") ||
				col.HasMeta("is_building_chunk") ||
				col.Name.ToString().Contains("Escombro", StringComparison.OrdinalIgnoreCase) ||
				col.Name.ToString().Contains("Barrera", StringComparison.OrdinalIgnoreCase));
			if (esObjetoElevado || esVehiculoOProp)
			{
				return false;
			}
			ySueloOut = Mathf.Max(ySueloOut, hp.Y);
		}
		return true;
	}

	private bool SegmentoLibreDeEdificios(Vector2 a, Vector2 b, float margen = 1.10f)
	{
		if (_mundo == null) return true;
		float len = a.DistanceTo(b);
		if (len < 0.4f) return PuntoLibreDePared(a, margen);
		int pasos = Mathf.Clamp(Mathf.CeilToInt(len / 2.2f), 2, 18);
		for (int i = 1; i < pasos; i++)
		{
			float t = (float)i / pasos;
			Vector2 p = a.Lerp(b, t);
			if (!_mundo.EstaLibreDeOtrosEdificios(p.X, p.Y, -1, margen))
				return false;
		}
		return true;
	}

	private void ConstruirGrafoCallesSiFalta()
	{
		if (_grafoListo || _mundo == null) return;
		_grafoListo = true;
		_nodos.Clear();
		_ady.Clear();

		var tramos = _mundo.ObtenerTramosCalles();
		var todasVias = _mundo.ObtenerTodasLasViasRadar();
		if ((tramos == null || tramos.Count == 0) && (todasVias == null || todasVias.Count == 0)) return;

		var buckets = new Dictionary<Vector2I, List<int>>();
		const float cell = 6.0f;
		const float radioFusionSq = 5.5f * 5.5f;
		const float pasoSubdiv = 10.0f;

		int ObtenerOCrearNodo(Vector2 p)
		{
			int cx = Mathf.FloorToInt(p.X / cell);
			int cz = Mathf.FloorToInt(p.Y / cell);
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					var k = new Vector2I(cx + dx, cz + dz);
					if (!buckets.TryGetValue(k, out var list)) continue;
					foreach (int idx in list)
					{
						if (_nodos[idx].DistanceSquaredTo(p) <= radioFusionSq)
							return idx;
					}
				}
			}
			int nid = _nodos.Count;
			_nodos.Add(p);
			_ady.Add(new List<(int, float)>());
			var key = new Vector2I(cx, cz);
			if (!buckets.TryGetValue(key, out var bList))
			{
				bList = new List<int>();
				buckets[key] = bList;
			}
			bList.Add(nid);
			return nid;
		}

		void Conectar(int a, int b, bool validarParedes = false)
		{
			if (a == b) return;
			float dist = _nodos[a].DistanceTo(_nodos[b]);
			if (dist < 0.4f) return;
			if (validarParedes && !SegmentoLibreDeEdificios(_nodos[a], _nodos[b], 1.05f)) return;
			var la = _ady[a];
			for (int i = 0; i < la.Count; i++)
			{
				if (la[i].vecino == b) return;
			}
			la.Add((b, dist));
			_ady[b].Add((a, dist));
		}

		// Subdividir CADA tramo cada 10m para que TODA intersección en T o cruce real quede conectado (0 islas desconectadas como Pasaje Ali Fung!)
		void AgregarPolilineaSubdividida(Vector2[] pts)
		{
			if (pts == null || pts.Length < 2) return;
			int prev = ObtenerOCrearNodo(pts[0]);
			for (int i = 1; i < pts.Length; i++)
			{
				Vector2 a = pts[i - 1];
				Vector2 b = pts[i];
				float seg = a.DistanceTo(b);
				if (seg > pasoSubdiv)
				{
					int pasos = Mathf.CeilToInt(seg / pasoSubdiv);
					for (int k = 1; k <= pasos; k++)
					{
						int cur = ObtenerOCrearNodo(a.Lerp(b, (float)k / pasos));
						Conectar(prev, cur, validarParedes: false);
						prev = cur;
					}
				}
				else
				{
					int cur = ObtenerOCrearNodo(b);
					Conectar(prev, cur, validarParedes: false);
					prev = cur;
				}
			}
		}

		// 1. Red vial COMPLETA (todas las calles, transversales y pasajes!)
		if (todasVias != null)
		{
			for (int i = 0; i < todasVias.Count; i++)
				AgregarPolilineaSubdividida(todasVias[i]);
		}
		// 2. Calles nombradas adicionales (por si alguna no estuviera en all_roads)
		if (tramos != null)
		{
			for (int i = 0; i < tramos.Count; i++)
				AgregarPolilineaSubdividida(tramos[i].Puntos);
		}

		int total = _nodos.Count;
		for (int i = 0; i < total; i++)
		{
			Vector2 pi = _nodos[i];
			int cx = Mathf.FloorToInt(pi.X / cell);
			int cz = Mathf.FloorToInt(pi.Y / cell);
			for (int dx = -2; dx <= 2; dx++)
			{
				for (int dz = -2; dz <= 2; dz++)
				{
					if (!buckets.TryGetValue(new Vector2I(cx + dx, cz + dz), out var list)) continue;
					foreach (int j in list)
					{
						if (j <= i) continue;
						float dSq = pi.DistanceSquaredTo(_nodos[j]);
						if (dSq <= 14.5f * 14.5f)
						{
							// Validar siempre que el puente entre esquinas NO atraviese ninguna casa ni muro!
							Conectar(i, j, validarParedes: true);
						}
					}
				}
			}
		}
	}

	private int NodoMasCercano(Vector2 p)
	{
		int bestLibre = -1;
		float bestLibreSq = float.MaxValue;
		int bestFallback = -1;
		float bestFallbackSq = float.MaxValue;

		for (int i = 0; i < _nodos.Count; i++)
		{
			float dSq = _nodos[i].DistanceSquaredTo(p);
			if (dSq < bestFallbackSq)
			{
				bestFallbackSq = dSq;
				bestFallback = i;
			}
			// Priorizar siempre un nodo de calle con línea 100% libre de casas para que el primer tramo JAMÁS cruce una pared!
			if (dSq < bestLibreSq && dSq <= 75.0f * 75.0f && SegmentoLibreDeEdificios(p, _nodos[i], 0.90f))
			{
				bestLibreSq = dSq;
				bestLibre = i;
			}
		}
		return bestLibre >= 0 ? bestLibre : bestFallback;
	}

	private bool IntentarRutaPolilineaOficial(Vector2 inicio, Vector2 fin, List<Vector2> salida)
	{
		if (_polilineaOficial == null || _polilineaOficial.Length < 2) return false;

		int segI = 0, segF = 0;
		float bestI = float.MaxValue, bestF = float.MaxValue;
		Vector2 projI = _polilineaOficial[0], projF = _polilineaOficial[0];
		float tI = 0.0f, tF = 0.0f;

		for (int i = 0; i < _polilineaOficial.Length - 1; i++)
		{
			Vector2 a = _polilineaOficial[i];
			Vector2 b = _polilineaOficial[i + 1];
			Vector2 ab = b - a;
			float lenSq = ab.LengthSquared();
			if (lenSq < 0.001f) continue;

			float ti = Mathf.Clamp((inicio - a).Dot(ab) / lenSq, 0.0f, 1.0f);
			Vector2 pi = a + ab * ti;
			float di = pi.DistanceSquaredTo(inicio);
			if (di < bestI) { bestI = di; segI = i; tI = ti; projI = pi; }

			float tf = Mathf.Clamp((fin - a).Dot(ab) / lenSq, 0.0f, 1.0f);
			Vector2 pf = a + ab * tf;
			float df = pf.DistanceSquaredTo(fin);
			if (df < bestF) { bestF = df; segF = i; tF = tf; projF = pf; }
		}

		// Solo usar la polilínea oficial si jugador y destino están en el corredor de la ruta (<= 26 m)
		DesvioPolilineaMetros = Mathf.Sqrt(bestI);
		JugadorFueraDeRuta = DesvioPolilineaMetros > 26.0f;
		if (bestI > 26.0f * 26.0f || bestF > 34.0f * 34.0f) return false;
		if (!SegmentoLibreDeEdificios(inicio, projI, 0.9f)) return false;

		salida.Add(inicio);
		if (inicio.DistanceSquaredTo(projI) > 2.0f * 2.0f) salida.Add(projI);

		bool adelante = (segF > segI) || (segF == segI && tF >= tI);
		if (adelante)
		{
			for (int i = segI + 1; i <= segF; i++)
			{
				if (salida[salida.Count - 1].DistanceSquaredTo(_polilineaOficial[i]) > 1.5f * 1.5f)
					salida.Add(_polilineaOficial[i]);
			}
		}
		else
		{
			for (int i = segI; i >= segF + 1; i--)
			{
				if (salida[salida.Count - 1].DistanceSquaredTo(_polilineaOficial[i]) > 1.5f * 1.5f)
					salida.Add(_polilineaOficial[i]);
			}
		}

		if (salida[salida.Count - 1].DistanceSquaredTo(projF) > 1.5f * 1.5f) salida.Add(projF);
		if (projF.DistanceSquaredTo(fin) > 1.8f * 1.8f && SegmentoLibreDeEdificios(projF, fin, 0.85f)) salida.Add(fin);
		return salida.Count >= 2;
	}

	private List<Vector2> BuscarRutaAStar(Vector2 inicio, Vector2 fin)
	{
		var res = new List<Vector2>();
		// 1. Prioridad absoluta: seguir la polilínea oficial verificada de calles de la Misión 01 (cero muros!)
		if (IntentarRutaPolilineaOficial(inicio, fin, res))
		{
			return res;
		}

		float distDirecta = inicio.DistanceTo(fin);
		// Solo línea directa corta si el segmento está 100% libre de casas y paredes!
		if ((distDirecta <= 18.0f && SegmentoLibreDeEdificios(inicio, fin, 1.0f)) || _nodos.Count < 4)
		{
			res.Add(inicio);
			res.Add(fin);
			return res;
		}

		int s = NodoMasCercano(inicio);
		int g = NodoMasCercano(fin);
		if (s < 0 || g < 0 || s == g)
		{
			res.Add(inicio);
			res.Add(fin);
			return res;
		}

		int n = _nodos.Count;
		float[] gScore = new float[n];
		int[] cameFrom = new int[n];
		bool[] closed = new bool[n];
		for (int i = 0; i < n; i++)
		{
			gScore[i] = float.PositiveInfinity;
			cameFrom[i] = -1;
		}
		gScore[s] = 0.0f;

		var open = new PriorityQueue<int, float>();
		open.Enqueue(s, _nodos[s].DistanceTo(_nodos[g]));

		bool encontrado = false;
		while (open.Count > 0)
		{
			int cur = open.Dequeue();
			if (closed[cur]) continue;
			if (cur == g)
			{
				encontrado = true;
				break;
			}
			closed[cur] = true;

			float gCur = gScore[cur];
			foreach (var (vec, costo) in _ady[cur])
			{
				if (closed[vec]) continue;
				float tent = gCur + costo;
				if (tent < gScore[vec])
				{
					gScore[vec] = tent;
					cameFrom[vec] = cur;
					float f = tent + _nodos[vec].DistanceTo(_nodos[g]);
					open.Enqueue(vec, f);
				}
			}
		}

		if (!encontrado)
		{
			res.Add(inicio);
			if (s >= 0 && inicio.DistanceSquaredTo(_nodos[s]) > 2.0f * 2.0f) res.Add(_nodos[s]);
			res.Add(fin);
			return res;
		}

		var rev = new List<Vector2>();
		int k = g;
		while (k >= 0)
		{
			rev.Add(_nodos[k]);
			k = cameFrom[k];
		}
		rev.Reverse();

		res.Add(inicio);
		int startIdx = 0;
		if (rev.Count >= 2 && inicio.DistanceTo(rev[1]) < rev[0].DistanceTo(rev[1]) + 2.0f && SegmentoLibreDeEdificios(inicio, rev[1], 1.1f))
		{
			startIdx = 1;
		}
		for (int i = startIdx; i < rev.Count; i++)
		{
			if (res[res.Count - 1].DistanceSquaredTo(rev[i]) > 2.2f * 2.2f)
			{
				res.Add(rev[i]);
			}
		}
		if (res[res.Count - 1].DistanceSquaredTo(fin) > 2.0f * 2.0f && SegmentoLibreDeEdificios(res[res.Count - 1], fin, 0.9f))
		{
			res.Add(fin);
		}
		return res;
	}

	private void OcultarTodas()
	{
		if (_flechas == null) return;
		for (int i = 0; i < _flechas.Length; i++)
		{
			if (_flechas[i] != null) _flechas[i].Visible = false;
		}
		_flechasActivas = 0;
		DistanciaRutaMetros = 0.0f;
		SiguientePuntoGuiaMundo = null;
	}

	private Vector3 ObtenerPosicionOrigen()
	{
		if (_jugador.EnPickupTorreta && _jugador.PickupTorretaActual != null && GodotObject.IsInstanceValid(_jugador.PickupTorretaActual))
			return _jugador.PickupTorretaActual.GlobalPosition;
		if (_jugador.EnMiniTanque && _jugador.MiniTanqueActual != null && GodotObject.IsInstanceValid(_jugador.MiniTanqueActual))
			return _jugador.MiniTanqueActual.GlobalPosition;
		if (_jugador.EnMoto && _jugador.MotoActual != null && GodotObject.IsInstanceValid(_jugador.MotoActual))
			return _jugador.MotoActual.GlobalPosition;
		if (_jugador.EnTanque && _jugador.TanqueActual != null && GodotObject.IsInstanceValid(_jugador.TanqueActual))
			return _jugador.TanqueActual.GlobalPosition;
		if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null && GodotObject.IsInstanceValid(_jugador.VehiculoActual))
			return _jugador.VehiculoActual.GlobalPosition;
		return _jugador.GlobalPosition;
	}

	private Vector2 ObtenerFrenteOrigen2D()
	{
		Node3D refNodo = _jugador;
		if (_jugador.EnPickupTorreta && _jugador.PickupTorretaActual != null && GodotObject.IsInstanceValid(_jugador.PickupTorretaActual))
			refNodo = _jugador.PickupTorretaActual;
		else if (_jugador.EnMiniTanque && _jugador.MiniTanqueActual != null && GodotObject.IsInstanceValid(_jugador.MiniTanqueActual))
			refNodo = _jugador.MiniTanqueActual;
		else if (_jugador.EnMoto && _jugador.MotoActual != null && GodotObject.IsInstanceValid(_jugador.MotoActual))
			refNodo = _jugador.MotoActual;
		else if (_jugador.EnTanque && _jugador.TanqueActual != null && GodotObject.IsInstanceValid(_jugador.TanqueActual))
			refNodo = _jugador.TanqueActual;
		else if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null && GodotObject.IsInstanceValid(_jugador.VehiculoActual))
			refNodo = _jugador.VehiculoActual;

		Vector3 fwd3 = -refNodo.GlobalTransform.Basis.Z;
		Vector2 f2 = new Vector2(fwd3.X, fwd3.Z);
		return f2.LengthSquared() > 0.001f ? f2.Normalized() : Vector2.Up;
	}

	public override void _Process(double delta)
	{
		if (_mundo == null || _jugador == null || !IsInstanceValid(_jugador)) return;
		if (!_destino.HasValue || _jugador.EstaMuerto)
		{
			if (_flechasActivas > 0) OcultarTodas();
			return;
		}

		float dt = (float)delta;
		_acumRecalculo -= dt;
		if (_acumRecalculo <= 0.0f)
		{
			_acumRecalculo = 0.22f;
			RecalcularYPosicionarFlechas();
		}

		if (_flechasActivas <= 0) return;

		// Velocidad de onda luminosa y color dinámico clásico (Cian lejos -> Ámbar medio -> Verde/Rojo cerca)
		float d = DistanciaRutaMetros;
		Color colBase;
		float velOnda;
		if (JugadorEnSentidoContrario && _jugador.EnVehiculo)
		{
			colBase = new Color(1.0f, 0.34f, 0.08f, 0.98f);
			velOnda = 15.0f;
		}
		else if (d >= 180.0f)
		{
			colBase = ColorLejos;
			velOnda = 7.5f;
		}
		else if (d >= 60.0f)
		{
			float t = 1.0f - (d - 60.0f) / 120.0f;
			colBase = ColorLejos.Lerp(ColorMedio, t);
			velOnda = Mathf.Lerp(7.5f, 10.5f, t);
		}
		else
		{
			float t = 1.0f - Mathf.Clamp(d / 60.0f, 0.0f, 1.0f);
			Color colCerca = _esAliado ? ColorCercaAliado : ColorCercaHostil;
			colBase = ColorMedio.Lerp(colCerca, t);
			velOnda = Mathf.Lerp(10.5f, 13.5f, t);
		}

		_faseOnda += dt * velOnda;
		float escExtra = d < 60.0f ? Mathf.Lerp(0.0f, 0.14f, 1.0f - Mathf.Clamp(d / 60.0f, 0.0f, 1.0f)) : 0.0f;

		for (int i = 0; i < _flechasActivas; i++)
		{
			float wave = 0.5f + 0.5f * Mathf.Sin(_faseOnda - i * 0.72f);
			float r = Mathf.Clamp(colBase.R * Mathf.Lerp(0.76f, 1.18f, wave), 0.0f, 1.0f);
			float g = Mathf.Clamp(colBase.G * Mathf.Lerp(0.76f, 1.18f, wave), 0.0f, 1.0f);
			float b = Mathf.Clamp(colBase.B * Mathf.Lerp(0.76f, 1.18f, wave), 0.0f, 1.0f);
			float a = Mathf.Lerp(0.46f, 0.98f, wave);
			_mats[i].AlbedoColor = new Color(r, g, b, a);
			float esc = Mathf.Lerp(0.88f, 1.16f + escExtra, wave);
			_flechas[i].Scale = new Vector3(esc, esc, esc);
		}
	}

	private static float CalcularLongitudRuta(List<Vector2> pts)
	{
		float total = 0.0f;
		for (int i = 0; i < pts.Count - 1; i++) total += pts[i].DistanceTo(pts[i + 1]);
		return total;
	}

	private void RecalcularYPosicionarFlechas()
	{
		if (!_destino.HasValue)
		{
			JugadorEnSentidoContrario = false;
			JugadorFueraDeRuta = false;
			OcultarTodas();
			return;
		}
		ConstruirGrafoCallesSiFalta();

		Vector3 posOrigen = ObtenerPosicionOrigen();
		Vector2 orig2 = new Vector2(posOrigen.X, posOrigen.Z);
		Vector2 dest2 = new Vector2(_destino.Value.X, _destino.Value.Z);
		Vector2 fwd2 = ObtenerFrenteOrigen2D();
		Vector2 right2 = new Vector2(-fwd2.Y, fwd2.X);

		var ruta = BuscarRutaAStar(orig2, dest2);
		if (ruta.Count < 2)
		{
			JugadorEnSentidoContrario = false;
			OcultarTodas();
			return;
		}

		float distTotal = CalcularLongitudRuta(ruta);
		DistanciaRutaMetros = distTotal;

		// Evaluar si la ruta comienza DETRÁS del jugador (sentido contrario o calle equivocada)
		Vector2 primerDir = Vector2.Zero;
		for (int i = 1; i < ruta.Count; i++)
		{
			Vector2 dv = ruta[i] - orig2;
			if (dv.LengthSquared() > 2.2f * 2.2f)
			{
				primerDir = dv.Normalized();
				break;
			}
		}
		bool vaEnContra = _jugador.EnVehiculo && distTotal > 14.0f && primerDir.LengthSquared() > 0.1f && primerDir.Dot(fwd2) < 0.12f;
		JugadorEnSentidoContrario = vaEnContra;

		// Si el jugador se desvió o va en sentido contrario:
		// 1) Intentar primero una ruta alterna HACIA ADELANTE por la siguiente esquina libre
		// 2) Si debe regresar por la misma vía, construir un arco visible de GIRO EN U justo DELANTE del jugador
		//    para que las flechas JAMÁS queden escondidas atrás!
		if (vaEnContra)
		{
			Vector2 puntoAdelante = orig2 + fwd2 * 16.0f;
			bool usoRutaAdelante = false;
			if (PuntoLibreDePared(puntoAdelante, 1.2f) && SegmentoLibreDeEdificios(orig2, puntoAdelante, 1.0f))
			{
				// Guardar polilínea temporalmente nula para que A* busque la cuadra alternativa adelante
				var poliBackup = _polilineaOficial;
				_polilineaOficial = null;
				var rutaAdel = BuscarRutaAStar(puntoAdelante, dest2);
				_polilineaOficial = poliBackup;

				if (rutaAdel.Count >= 2)
				{
					// Verificar que la ruta alterna realmente sigue hacia adelante y no retrocede de inmediato
					Vector2 dAd = (rutaAdel[1] - puntoAdelante).Normalized();
					float lenAd = 16.0f + CalcularLongitudRuta(rutaAdel);
					if (dAd.Dot(fwd2) > -0.25f && lenAd <= distTotal + 130.0f)
					{
						ruta = new List<Vector2> { orig2 };
						ruta.AddRange(rutaAdel);
						distTotal = lenAd;
						DistanciaRutaMetros = distTotal;
						usoRutaAdelante = true;
					}
				}
			}

			if (!usoRutaAdelante)
			{
				// Arco de retorno (Giro en U) 100% VISIBLE DELANTE DEL JUGADOR en el carril más despejado
				float ladoIzqLibre = PuntoLibreDePared(orig2 + fwd2 * 6.0f - right2 * 3.4f, 1.2f) ? 1.0f : 0.0f;
				float ladoDerLibre = PuntoLibreDePared(orig2 + fwd2 * 6.0f + right2 * 3.4f, 1.2f) ? 1.0f : 0.0f;
				float ladoGiro = (ladoIzqLibre >= ladoDerLibre) ? -1.0f : 1.0f;
				Vector2 p1 = orig2 + fwd2 * 4.5f;
				Vector2 p2 = orig2 + fwd2 * 7.8f + right2 * (ladoGiro * 2.2f);
				Vector2 p3 = orig2 + fwd2 * 6.8f + right2 * (ladoGiro * 4.6f);
				Vector2 p4 = orig2 + fwd2 * 2.5f + right2 * (ladoGiro * 4.4f);

				var rutaConU = new List<Vector2>(ruta.Count + 4) { orig2 };
				if (PuntoLibreDePared(p1, 1.1f)) rutaConU.Add(p1);
				if (PuntoLibreDePared(p2, 1.1f)) rutaConU.Add(p2);
				if (PuntoLibreDePared(p3, 1.1f)) rutaConU.Add(p3);
				if (PuntoLibreDePared(p4, 1.1f)) rutaConU.Add(p4);
				for (int i = 1; i < ruta.Count; i++) rutaConU.Add(ruta[i]);
				ruta = rutaConU;
			}
		}

		var space = GetWorld3D()?.DirectSpaceState;
		var excl = ObtenerExclusionesJugador();

		int idxFlecha = 0;
		float distAcum = 0.0f;
		float sigMarca = vaEnContra ? 2.4f : (distTotal < 18.0f ? 2.4f : 3.0f);
		float pasoActual = vaEnContra ? 3.8f : (distTotal < 24.0f ? 3.8f : PasoEntreFlechasM);

		for (int i = 0; i < ruta.Count - 1 && idxFlecha < MaxFlechasPool; i++)
		{
			Vector2 a = ruta[i];
			Vector2 b = ruta[i + 1];
			float segLen = a.DistanceTo(b);
			if (segLen < 0.25f) continue;
			Vector2 dir2 = (b - a) / segLen;
			Vector2 perp2 = new Vector2(-dir2.Y, dir2.X);
			float yaw = Mathf.Atan2(-dir2.X, -dir2.Y);

			while (sigMarca <= distAcum + segLen && idxFlecha < MaxFlechasPool)
			{
				float localD = sigMarca - distAcum;
				Vector2 p = a + dir2 * localD;
				float ySuelo;
				bool libre = PuntoLibreDeObjetosYParedes(p, space, excl, out ySuelo);
				if (!libre)
				{
					// Rodear carros estacionados, escombros o bordes de fachadas desplazando suavemente hacia asfalto limpio!
					foreach (float off in new[] { 2.0f, -2.0f, 3.3f, -3.3f, 4.4f, -4.4f })
					{
						Vector2 cand = p + perp2 * off;
						if (PuntoLibreDeObjetosYParedes(cand, space, excl, out ySuelo))
						{
							p = cand;
							libre = true;
							break;
						}
					}
				}
				if (libre)
				{
					var f = _flechas[idxFlecha];
					// Elevar +0.52m para quedar SIEMPRE nítidas por encima del agua de inundación y charcos!
					f.GlobalPosition = new Vector3(p.X, ySuelo + 0.52f, p.Y);
					f.Rotation = new Vector3(0.0f, yaw, 0.0f);
					f.Visible = true;
					idxFlecha++;
				}
				sigMarca += pasoActual;
			}
			distAcum += segLen;
		}

		for (int i = idxFlecha; i < MaxFlechasPool; i++)
		{
			_flechas[i].Visible = false;
		}
		_flechasActivas = idxFlecha;

		// Bloquear SiguientePuntoGuiaMundo a la MISMA flecha 3D real visible en la calle (100% misma dirección que la brújula 360°!)
		if (idxFlecha > 0)
		{
			int pick = Math.Min(idxFlecha - 1, 1);
			SiguientePuntoGuiaMundo = _flechas[pick].GlobalPosition;
		}
		else
		{
			Vector2 fb = ruta[Math.Min(1, ruta.Count - 1)];
			float yFb = _mundo != null ? _mundo.ObtenerAlturaSuelo(fb.X, fb.Y) : posOrigen.Y;
			SiguientePuntoGuiaMundo = new Vector3(fb.X, yFb + 0.5f, fb.Y);
		}
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema de guía GPS 3D con flechas luminosas animadas por la ruta más rápida (A* sobre red real de calles)
/// hasta la Enfermería más cercana cuando el avatar sufre quemaduras/heridas críticas y tiene conteo regresivo.
/// </summary>
public partial class RutaEnfermeria3D : Node3D
{
	private const int MaxFlechasPool = 34;
	private const float PasoEntreFlechasM = 6.5f;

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

	public float DistanciaRutaMetros { get; private set; } = 0.0f;
	public Vector3 SiguientePuntoRuta { get; private set; } = Vector3.Zero;
	public bool RutaActiva => _flechasActivas > 0;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "RutaEnfermeria3D";
		CrearPoolFlechas();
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
				AlbedoColor = new Color(0.14f, 1.0f, 0.54f, 0.88f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
				NoDepthTest = false
			};
			var mi = new MeshInstance3D
			{
				Name = $"FlechaEnf_{i}",
				Mesh = mesh,
				MaterialOverride = mat,
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			AddChild(mi);
			_flechas[i] = mi;
			_mats[i] = mat;
		}
	}

	/// <summary>
	/// Flecha 3D tipo chevron doble apuntando hacia -Z (plano sobre la calle con leve grosor vertical).
	/// </summary>
	private static ArrayMesh ConstruirMeshFlechaChevron()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Punta hacia -Z: flecha ancha y muy legible tanto a pie como en moto a alta velocidad
		void AgregarChevron(float zOff, float ancho, float largo, float grosor)
		{
			Vector3 punta = new Vector3(0.0f, 0.0f, zOff - largo * 0.55f);
			Vector3 alaIzq = new Vector3(-ancho * 0.5f, 0.0f, zOff + largo * 0.45f);
			Vector3 alaDer = new Vector3(ancho * 0.5f, 0.0f, zOff + largo * 0.45f);
			Vector3 intCen = new Vector3(0.0f, 0.0f, zOff + largo * 0.05f);
			Vector3 intIzq = new Vector3(-ancho * 0.5f + grosor, 0.0f, zOff + largo * 0.45f);
			Vector3 intDer = new Vector3(ancho * 0.5f - grosor, 0.0f, zOff + largo * 0.45f);

			// Brazo izquierdo del chevron
			st.AddVertex(punta); st.AddVertex(alaIzq); st.AddVertex(intIzq);
			st.AddVertex(punta); st.AddVertex(intIzq); st.AddVertex(intCen);
			// Brazo derecho del chevron
			st.AddVertex(punta); st.AddVertex(intCen); st.AddVertex(intDer);
			st.AddVertex(punta); st.AddVertex(intDer); st.AddVertex(alaDer);

			// Aleta vertical sutil central para visibilidad desde ángulo rasante en 3P/1P
			Vector3 vTop = new Vector3(0.0f, 0.34f, zOff - largo * 0.20f);
			Vector3 vBaseF = new Vector3(0.0f, 0.0f, zOff - largo * 0.50f);
			Vector3 vBaseB = new Vector3(0.0f, 0.0f, zOff + largo * 0.12f);
			st.AddVertex(vBaseF); st.AddVertex(vTop); st.AddVertex(vBaseB);
		}

		AgregarChevron(-0.42f, 1.55f, 1.15f, 0.38f);
		AgregarChevron(0.45f, 1.25f, 0.90f, 0.30f);

		st.GenerateNormals();
		return st.Commit();
	}

	private void ConstruirGrafoCallesSiFalta()
	{
		if (_grafoListo || _mundo == null) return;
		_grafoListo = true;
		_nodos.Clear();
		_ady.Clear();

		var tramos = _mundo.ObtenerTramosCalles();
		if (tramos == null || tramos.Count == 0) return;

		var buckets = new Dictionary<Vector2I, List<int>>();
		const float cell = 5.5f;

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
						if (_nodos[idx].DistanceSquaredTo(p) <= 5.0f * 5.0f)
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

		void Conectar(int a, int b)
		{
			if (a == b) return;
			float dist = _nodos[a].DistanceTo(_nodos[b]);
			if (dist < 0.4f) return;
			var la = _ady[a];
			for (int i = 0; i < la.Count; i++)
			{
				if (la[i].vecino == b) return;
			}
			la.Add((b, dist));
			_ady[b].Add((a, dist));
		}

		foreach (var t in tramos)
		{
			if (t.Puntos == null || t.Puntos.Length < 2) continue;
			int prev = ObtenerOCrearNodo(t.Puntos[0]);
			for (int i = 1; i < t.Puntos.Length; i++)
			{
				int cur = ObtenerOCrearNodo(t.Puntos[i]);
				Conectar(prev, cur);
				prev = cur;
			}
		}

		// Conectar también intersecciones cercanas (< 14m) entre tramos vecinos para evitar calles desconectadas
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
						if (dSq <= 13.5f * 13.5f)
						{
							Conectar(i, j);
						}
					}
				}
			}
		}
	}

	private int NodoMasCercano(Vector2 p)
	{
		int best = -1;
		float bestSq = float.MaxValue;
		for (int i = 0; i < _nodos.Count; i++)
		{
			float dSq = _nodos[i].DistanceSquaredTo(p);
			if (dSq < bestSq)
			{
				bestSq = dSq;
				best = i;
			}
		}
		return best;
	}

	private List<Vector2> BuscarRutaAStar(Vector2 inicio, Vector2 fin)
	{
		var res = new List<Vector2>();
		float distDirecta = inicio.DistanceTo(fin);
		if (distDirecta <= 24.0f || _nodos.Count < 4)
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

		// Evitar retroceso al primer nodo si el segundo nodo ya está adelante del jugador
		res.Add(inicio);
		int startIdx = 0;
		if (rev.Count >= 2 && inicio.DistanceTo(rev[1]) < rev[0].DistanceTo(rev[1]) + 4.0f)
		{
			startIdx = 1;
		}
		for (int i = startIdx; i < rev.Count; i++)
		{
			if (res[res.Count - 1].DistanceSquaredTo(rev[i]) > 2.5f * 2.5f)
			{
				res.Add(rev[i]);
			}
		}
		if (res[res.Count - 1].DistanceSquaredTo(fin) > 2.0f * 2.0f)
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
	}

	public override void _Process(double delta)
	{
		if (_mundo == null || _jugador == null || !IsInstanceValid(_jugador)) return;
		if (!_jugador.RequiereEnfermeria || _jugador.EstaMuerto)
		{
			if (_flechasActivas > 0) OcultarTodas();
			return;
		}

		float dt = (float)delta;
		_faseOnda += dt * 7.2f;
		_acumRecalculo -= dt;
		if (_acumRecalculo <= 0.0f)
		{
			_acumRecalculo = 0.40f;
			RecalcularYPosicionarFlechas();
		}

		// Animar onda luminosa avanzando hacia la enfermería (verde médico -> cian brillante -> amarillo alerta si queda poco tiempo)
		bool urgente = _jugador.TiempoEnfermeriaRestante < 12.0f;
		for (int i = 0; i < _flechasActivas; i++)
		{
			float wave = 0.5f + 0.5f * Mathf.Sin(_faseOnda - i * 0.72f);
			Color baseCol = urgente
				? new Color(1.0f, Mathf.Lerp(0.32f, 0.92f, wave), 0.22f, Mathf.Lerp(0.55f, 0.98f, wave))
				: new Color(Mathf.Lerp(0.10f, 0.45f, wave), 1.0f, Mathf.Lerp(0.45f, 0.88f, wave), Mathf.Lerp(0.48f, 0.96f, wave));
			_mats[i].AlbedoColor = baseCol;
			float esc = Mathf.Lerp(0.88f, 1.16f, wave);
			_flechas[i].Scale = new Vector3(esc, esc, esc);
		}
	}

	private void RecalcularYPosicionarFlechas()
	{
		ConstruirGrafoCallesSiFalta();

		Vector3 posOrigen = _jugador.EnMoto && _jugador.MotoActual != null
			? _jugador.MotoActual.GlobalPosition
			: (_jugador.EnTanque && _jugador.TanqueActual != null
				? _jugador.TanqueActual.GlobalPosition
				: _jugador.GlobalPosition);

		var clinica = _mundo.Tactico?.ObtenerEnfermeriaMasCercana(posOrigen);
		if (clinica == null)
		{
			OcultarTodas();
			return;
		}

		var ruta = BuscarRutaAStar(new Vector2(posOrigen.X, posOrigen.Z), new Vector2(clinica.Posicion.X, clinica.Posicion.Z));
		if (ruta.Count < 2)
		{
			OcultarTodas();
			return;
		}

		float distTotal = 0.0f;
		for (int i = 0; i < ruta.Count - 1; i++)
		{
			distTotal += ruta[i].DistanceTo(ruta[i + 1]);
		}
		DistanciaRutaMetros = distTotal;
		Vector2 sig2 = ruta[1];
		SiguientePuntoRuta = new Vector3(sig2.X, _mundo.ObtenerAlturaSuelo(sig2.X, sig2.Y) + 0.5f, sig2.Y);

		// Sembrar flechas cada PasoEntreFlechasM metros a lo largo de la polilínea más corta
		int idxFlecha = 0;
		float distAcum = 0.0f;
		float sigMarca = 3.2f; // Primera flecha 3.2m adelante del jugador/vehículo

		for (int i = 0; i < ruta.Count - 1 && idxFlecha < MaxFlechasPool; i++)
		{
			Vector2 a = ruta[i];
			Vector2 b = ruta[i + 1];
			float segLen = a.DistanceTo(b);
			if (segLen < 0.25f) continue;
			Vector2 dir2 = (b - a) / segLen;
			float yaw = Mathf.Atan2(-dir2.X, -dir2.Y); // -Z apunta en dirección (dir2.X, dir2.Y)

			while (sigMarca <= distAcum + segLen && idxFlecha < MaxFlechasPool)
			{
				float localD = sigMarca - distAcum;
				Vector2 p = a + dir2 * localD;
				float ySuelo = _mundo.ObtenerAlturaSuelo(p.X, p.Y);
				var f = _flechas[idxFlecha];
				f.GlobalPosition = new Vector3(p.X, ySuelo + 0.36f, p.Y);
				f.Rotation = new Vector3(0.0f, yaw, 0.0f);
				f.Visible = true;
				idxFlecha++;
				sigMarca += PasoEntreFlechasM;
			}
			distAcum += segLen;
		}

		for (int i = idxFlecha; i < MaxFlechasPool; i++)
		{
			_flechas[i].Visible = false;
		}
		_flechasActivas = idxFlecha;
	}
}

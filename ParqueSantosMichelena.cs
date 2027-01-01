using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Fase 1 (Expansión Este): Parque Santos Michelena + Sector El Tiuna + Antena Parabólica Histórica de Maracay +
/// 3 tramos reales de reja perimetral DESTRUCTIBLES por secciones + Canal Río Güey y ramal interno con túneles subterráneos transitables.
/// Optimizado con ArrayMesh combinado + MultiMeshInstance3D + LOD por distancia + pool de civiles existente.
/// </summary>
public partial class ParqueSantosMichelena : Node3D
{
	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil;

	private Node3D _nodoBase;
	private Node3D _nodoLodFino;

	// Accesos interactivos reales
	private Vector3 _posGarita = Vector3.Zero;
	private Node3D _pivoteBarreraGarita;
	private float _angBarrera = 0.0f;
	private bool _barreraManualAbierta = false;
	private bool _targetBarreraAbierta = false;

	private Vector3 _posPortonBuses = Vector3.Zero;
	private Node3D _pivotePortonIzq;
	private Node3D _pivotePortonDer;
	private float _angPorton = 0.0f;
	private bool _portonManualAbierto = false;
	private bool _targetPortonAbierto = false;

	// Reja perimetral del parque (3 frentes hasta la canal) + Muro perimetral del Complejo de Estadios (después de la canal dando la vuelta)
	private sealed class TramoRejaEstado
	{
		public int Indice;
		public int IndiceMm;
		public bool EsMuroEstadio;
		public string Sector;
		public Vector3 Centro;
		public float Yaw;
		public Vector2 NormalXZ;
		public float Vida = 75.0f;
		public bool Destruida = false;
		public StaticBody3D ColliderBody;
		public Transform3D TfZocalo;
		public Transform3D TfReja;
	}

	private readonly List<TramoRejaEstado> _tramosReja = new();
	private MultiMesh _mmRejaZocalo;
	private MultiMesh _mmRejaMetal;
	private MultiMesh _mmRejaPostes;
	private MultiMesh _mmMuroEstadioCuerpo;
	private MultiMesh _mmMuroEstadioCornisa;
	private MultiMesh _mmMuroEstadioPilar;
	private StandardMaterial3D _matRejaEscombro;
	private StandardMaterial3D _matMuroEstadioEscombro;

	// Mobiliario destructible del parque (Sombrillas/Quioscos, Farolas/Postes y Bancas)
	private enum TipoMobiliarioParque
	{
		Banca = 0,
		Sombrilla = 1,
		Farola = 2
	}

	private sealed class MobiliarioParqueEstado
	{
		public int Id;
		public TipoMobiliarioParque Tipo;
		public int IndiceMm;
		public Vector3 Centro;
		public float Vida;
		public bool Destruido = false;
		public StaticBody3D ColliderBody;
		public Transform3D TfPrincipal;
		public Transform3D TfSecundario;
	}

	private readonly List<MobiliarioParqueEstado> _mobiliario = new();
	private MultiMesh _mmBancas;
	private MultiMesh _mmQuioscosTecho;
	private MultiMesh _mmQuioscosPoste;
	private MultiMesh _mmFarolasPoste;
	private MultiMesh _mmFarolasBulbo;
	private StandardMaterial3D _matBanca;
	private StandardMaterial3D _matQuioscoTecho;
	private StandardMaterial3D _matQuioscoPoste;
	private StandardMaterial3D _matFarolaPoste;

	// Segmentos de agua del Canal Río Güey (para salpicaduras realistas de moto/carros/tanque/avatar)
	private readonly struct SegmentoAguaCanal
	{
		public readonly Vector2 A;
		public readonly Vector2 B;
		public readonly float YA;
		public readonly float YB;
		public readonly float MitadAncho;

		public SegmentoAguaCanal(Vector2 a, Vector2 b, float yA, float yB, float mitadAncho)
		{
			A = a;
			B = b;
			YA = yA;
			YB = yB;
			MitadAncho = mitadAncho;
		}
	}

	private readonly List<SegmentoAguaCanal> _segmentosAguaCanal = new();

	private Vector3 _posAntenaHistorica = Vector3.Zero;
	private Vector3 _centroParque = Vector3.Zero;
	private readonly List<Vector3> _puntosPaseoParque = new();

	private float _acumAcceso = 0.0f;
	private float _acumColisionReja = 0.0f;
	private float _acumLod = 0.0f;
	private float _acumCiviles = 2.0f;
	private bool _prevTeclaE = false;

	public bool PortonBusesAbierto => _angPorton > 0.45f;
	public bool BarreraGaritaAbierta => _angBarrera > 0.45f;
	public int TotalTramosReja => _tramosReja.Count;

	public void Inicializar(Mundo mundo, Jugador jugador, bool esMovil)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "ParqueSantosMichelena_Tiuna";

		_nodoBase = new Node3D { Name = "EstructuraPrincipal" };
		_nodoLodFino = new Node3D { Name = "MobiliarioDetallesLOD" };
		AddChild(_nodoBase);
		AddChild(_nodoLodFino);

		_centroParque = PosEnSuelo(10.25955, -67.61505, 0.0f);

		ConstruirAntenaParabolicaHistorica();
		ConstruirComplejoParqueYCanchas();
		ConstruirCanalYTunelesSubterraneos();
		ConstruirRejaPerimetralYAccesos();
		ConstruirMobiliarioParqueMultiMesh();
		PoblarPuntosPaseoParque();

		TelemetriaLive.Info("PARQUE",
			$"Parque Santos Michelena + Antena Histórica + Canal/Túneles Río Güey + {_tramosReja.Count} tramos de reja destructible listos | " +
			$"Antena=({_posAntenaHistorica.X:F1},{_posAntenaHistorica.Y:F1},{_posAntenaHistorica.Z:F1}) | " +
			$"Garita=({_posGarita.X:F1},{_posGarita.Z:F1}) | Portón Buses=({_posPortonBuses.X:F1},{_posPortonBuses.Z:F1})");
	}

	private Vector3 PosEnSuelo(double lat, double lon, float offsetY = 0.0f)
	{
		Vector2 xz = _mundo.GpsALocalXZ(lat, lon);
		float y = _mundo.ObtenerAlturaSuelo(xz.X, xz.Y) + offsetY;
		return new Vector3(xz.X, y, xz.Y);
	}

	private Vector2 XzGps(double lat, double lon) => _mundo.GpsALocalXZ(lat, lon);

	// -------------------------------------------------------------------------
	// 1. ANTENA PARABÓLICA HISTÓRICA DE EL TIUNA (Av. Bolívar, oeste de Minas Grill)
	//    + Torre reticulada adyacente (patrimonio histórico local de Maracay)
	// -------------------------------------------------------------------------
	private void ConstruirAntenaParabolicaHistorica()
	{
		Vector2 targetAntenaXZ = XzGps(10.25526, -67.61573);
		Mundo.EdificioRegistro edAntena = null;
		float bestDistSq = float.MaxValue;

		var edificios = _mundo.ObtenerTodosEdificiosValidos(14.0f);
		foreach (var ed in edificios)
		{
			float dx = ed.CentroXZ.X - targetAntenaXZ.X;
			float dz = ed.CentroXZ.Y - targetAntenaXZ.Y;
			float d2 = dx * dx + dz * dz;
			if (d2 < bestDistSq && ed.Area >= 100.0f && ed.RoofStyle == 0)
			{
				bestDistSq = d2;
				edAntena = ed;
			}
		}

		float ax = targetAntenaXZ.X;
		float az = targetAntenaXZ.Y;
		float ay = _mundo.ObtenerAlturaSuelo(ax, az) + 7.2f;

		if (edAntena != null && bestDistSq < 420.0f)
		{
			ax = Mathf.Clamp(targetAntenaXZ.X, edAntena.MinX + 1.8f, edAntena.MaxX - 1.8f);
			az = Mathf.Clamp(targetAntenaXZ.Y, edAntena.MinZ + 1.8f, edAntena.MaxZ - 1.8f);
			if (edAntena.MinX + 1.8f > edAntena.MaxX - 1.8f) ax = edAntena.CentroXZ.X;
			if (edAntena.MinZ + 1.8f > edAntena.MaxZ - 1.8f) az = edAntena.CentroXZ.Y;
			ay = edAntena.TopY;
		}

		_posAntenaHistorica = new Vector3(ax, ay, az);
		float visRange = _esMovil ? 540.0f : 720.0f;

		var antenaRoot = new StaticBody3D
		{
			Name = "AntenaParabolicaHistorica_ElTiuna",
			Position = _posAntenaHistorica
		};
		_nodoBase.AddChild(antenaRoot);

		var matAluminio = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.86f, 0.87f, 0.89f),
			Metallic = 0.35f,
			Roughness = 0.42f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		var matAcero = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.38f, 0.41f, 0.45f),
			Metallic = 0.65f,
			Roughness = 0.50f
		};
		var matConcreto = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.62f, 0.61f, 0.58f),
			Roughness = 0.90f
		};
		var matRojoBaliza = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.88f, 0.20f, 0.14f),
			EmissionEnabled = true,
			Emission = new Color(0.85f, 0.16f, 0.10f),
			EmissionEnergyMultiplier = 1.6f,
			Roughness = 0.35f
		};

		antenaRoot.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(2.8f, 0.55f, 2.8f) },
			MaterialOverride = matConcreto,
			Position = new Vector3(0.0f, 0.27f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		antenaRoot.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.30f, BottomRadius = 0.44f, Height = 2.6f, RadialSegments = 10 },
			MaterialOverride = matAcero,
			Position = new Vector3(0.0f, 1.80f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		antenaRoot.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(4.6f, 5.4f, 4.6f) },
			Position = new Vector3(0.0f, 2.7f, 0.0f)
		});

		var platoPivot = new Node3D
		{
			Name = "PlatoParabolico",
			Position = new Vector3(0.0f, 3.15f, 0.0f),
			Rotation = new Vector3(Mathf.DegToRad(56.0f), Mathf.DegToRad(14.0f), 0.0f)
		};
		antenaRoot.AddChild(platoPivot);

		ArrayMesh platoMesh = CrearMallaParabolica(radio: 2.75f, profundidad: 1.05f, segRadial: 20, segAnillo: 5);
		platoPivot.AddChild(new MeshInstance3D
		{
			Mesh = platoMesh,
			MaterialOverride = matAluminio,
			VisibilityRangeEnd = visRange
		});

		for (int i = 0; i < 3; i++)
		{
			float ang = i * Mathf.Tau / 3.0f;
			Vector3 basePata = new Vector3(Mathf.Cos(ang) * 1.95f, 0.54f, Mathf.Sin(ang) * 1.95f);
			Vector3 foco = new Vector3(0.0f, 2.35f, 0.0f);
			AgregarViga(platoPivot, basePata, foco, 0.055f, matAcero, visRange);
		}
		platoPivot.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.25f, Height = 0.42f, RadialSegments = 10 },
			MaterialOverride = matAcero,
			Position = new Vector3(0.0f, 2.38f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		platoPivot.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.14f, RadialSegments = 8, Rings = 6 },
			MaterialOverride = matRojoBaliza,
			Position = new Vector3(0.0f, 2.60f, 0.0f),
			VisibilityRangeEnd = visRange
		});

		// Torre reticulada en su posición original sobre platabanda de concreto armado de Minas Grill (id=4, roof_style=0)
		Vector2 torreXZ = XzGps(10.25526, -67.61526);
		float torreY = _mundo.ObtenerAlturaSuelo(torreXZ.X, torreXZ.Y);
		foreach (var ed in edificios)
		{
			if (torreXZ.X >= ed.MinX - 0.5f && torreXZ.X <= ed.MaxX + 0.5f &&
			    torreXZ.Y >= ed.MinZ - 0.5f && torreXZ.Y <= ed.MaxZ + 0.5f)
			{
				if (ed.TopY > torreY) torreY = ed.TopY;
			}
		}
		const float alturaPedestal = 0.52f;
		var stTorre = new SurfaceTool();
		stTorre.Begin(Mesh.PrimitiveType.Triangles);
		ConstruirTorreReticulada(stTorre, altura: 21.5f, radioBase: 1.35f, radioTop: 0.36f, tramos: 7);
		var torreBody = new StaticBody3D
		{
			Name = "TorreAntena_ElTiuna",
			Position = new Vector3(torreXZ.X, torreY, torreXZ.Y)
		};
		_nodoBase.AddChild(torreBody);
		// Dado/pedestal estructural de concreto armado + placas metálicas de anclaje sobre la losa de concreto
		torreBody.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(3.6f, alturaPedestal, 3.6f) },
			MaterialOverride = matConcreto,
			Position = new Vector3(0.0f, alturaPedestal * 0.5f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		torreBody.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(3.6f, alturaPedestal, 3.6f) },
			Position = new Vector3(0.0f, alturaPedestal * 0.5f, 0.0f)
		});
		torreBody.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(2.95f, 0.12f, 2.95f) },
			MaterialOverride = matAcero,
			Position = new Vector3(0.0f, alturaPedestal + 0.04f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		torreBody.AddChild(new MeshInstance3D
		{
			Mesh = stTorre.Commit(),
			MaterialOverride = matAcero,
			Position = new Vector3(0.0f, alturaPedestal, 0.0f),
			VisibilityRangeEnd = visRange
		});
		torreBody.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.07f, Height = 3.2f, RadialSegments = 6 },
			MaterialOverride = matAluminio,
			Position = new Vector3(0.0f, alturaPedestal + 23.1f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		torreBody.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.18f, RadialSegments = 8, Rings = 6 },
			MaterialOverride = matRojoBaliza,
			Position = new Vector3(0.0f, alturaPedestal + 24.75f, 0.0f),
			VisibilityRangeEnd = visRange
		});
		torreBody.AddChild(new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = 1.1f, Height = 22.0f },
			Position = new Vector3(0.0f, alturaPedestal + 11.0f, 0.0f)
		});
	}

	private static ArrayMesh CrearMallaParabolica(float radio, float profundidad, int segRadial, int segAnillo)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		for (int ir = 0; ir < segAnillo; ir++)
		{
			float r0 = (float)ir / segAnillo * radio;
			float r1 = (float)(ir + 1) / segAnillo * radio;
			float y0 = (r0 * r0) / (radio * radio) * profundidad;
			float y1 = (r1 * r1) / (radio * radio) * profundidad;

			for (int ia = 0; ia < segRadial; ia++)
			{
				float a0 = (float)ia / segRadial * Mathf.Tau;
				float a1 = (float)(ia + 1) / segRadial * Mathf.Tau;

				Vector3 p00 = new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
				Vector3 p10 = new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
				Vector3 p01 = new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
				Vector3 p11 = new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);

				Vector3 n00 = new Vector3(-p00.X * 0.4f, 1.0f, -p00.Z * 0.4f).Normalized();
				Vector3 n10 = new Vector3(-p10.X * 0.4f, 1.0f, -p10.Z * 0.4f).Normalized();
				Vector3 n01 = new Vector3(-p01.X * 0.4f, 1.0f, -p01.Z * 0.4f).Normalized();
				Vector3 n11 = new Vector3(-p11.X * 0.4f, 1.0f, -p11.Z * 0.4f).Normalized();

				if (ir > 0)
				{
					st.SetNormal(n00); st.AddVertex(p00);
					st.SetNormal(n10); st.AddVertex(p10);
					st.SetNormal(n11); st.AddVertex(p11);
				}
				st.SetNormal(n00); st.AddVertex(p00);
				st.SetNormal(n11); st.AddVertex(p11);
				st.SetNormal(n01); st.AddVertex(p01);
			}
		}

		float rOut = radio;
		float yOut = profundidad;
		for (int ia = 0; ia < segRadial; ia++)
		{
			float a0 = (float)ia / segRadial * Mathf.Tau;
			float a1 = (float)(ia + 1) / segRadial * Mathf.Tau;
			Vector3 top0 = new Vector3(Mathf.Cos(a0) * rOut, yOut, Mathf.Sin(a0) * rOut);
			Vector3 top1 = new Vector3(Mathf.Cos(a1) * rOut, yOut, Mathf.Sin(a1) * rOut);
			Vector3 bot0 = new Vector3(Mathf.Cos(a0) * (rOut + 0.08f), yOut - 0.16f, Mathf.Sin(a0) * (rOut + 0.08f));
			Vector3 bot1 = new Vector3(Mathf.Cos(a1) * (rOut + 0.08f), yOut - 0.16f, Mathf.Sin(a1) * (rOut + 0.08f));
			Vector3 nRim = new Vector3(Mathf.Cos((a0 + a1) * 0.5f), 0.15f, Mathf.Sin((a0 + a1) * 0.5f)).Normalized();

			st.SetNormal(nRim); st.AddVertex(top0);
			st.SetNormal(nRim); st.AddVertex(bot0);
			st.SetNormal(nRim); st.AddVertex(bot1);
			st.SetNormal(nRim); st.AddVertex(top0);
			st.SetNormal(nRim); st.AddVertex(bot1);
			st.SetNormal(nRim); st.AddVertex(top1);
		}
		return st.Commit();
	}

	private static void ConstruirTorreReticulada(SurfaceTool st, float altura, float radioBase, float radioTop, int tramos)
	{
		Vector3[] prev = new Vector3[3];
		for (int t = 0; t <= tramos; t++)
		{
			float f = (float)t / tramos;
			float r = Mathf.Lerp(radioBase, radioTop, f);
			float y = f * altura;
			Vector3[] cur = new Vector3[3];
			for (int k = 0; k < 3; k++)
			{
				float a = k * Mathf.Tau / 3.0f;
				cur[k] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
			}
			if (t > 0)
			{
				for (int k = 0; k < 3; k++)
				{
					int k2 = (k + 1) % 3;
					AddPrisma(st, prev[k], cur[k], 0.07f);
					AddPrisma(st, cur[k], cur[k2], 0.045f);
					AddPrisma(st, prev[k], cur[k2], 0.040f);
				}
			}
			prev = cur;
		}
	}

	private static void AgregarViga(Node3D parent, Vector3 a, Vector3 b, float radio, Material mat, float visRange)
	{
		Vector3 diff = b - a;
		float len = diff.Length();
		if (len < 0.05f) return;
		var meshInst = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = radio, BottomRadius = radio, Height = len, RadialSegments = 6 },
			MaterialOverride = mat,
			Position = (a + b) * 0.5f,
			VisibilityRangeEnd = visRange
		};
		Vector3 dir = diff / len;
		Vector3 refAxis = Mathf.Abs(dir.Y) < 0.95f ? Vector3.Up : Vector3.Right;
		meshInst.Basis = new Basis(dir.Cross(refAxis).Normalized(), dir, refAxis.Cross(dir).Normalized()).Orthonormalized();
		parent.AddChild(meshInst);
	}

	private static void AddPrisma(SurfaceTool st, Vector3 a, Vector3 b, float halfW)
	{
		Vector3 d = b - a;
		float len = d.Length();
		if (len < 0.05f) return;
		Vector3 dir = d / len;
		Vector3 side = (Mathf.Abs(dir.Y) < 0.92f ? dir.Cross(Vector3.Up) : dir.Cross(Vector3.Right)).Normalized() * halfW;
		Vector3 perp = dir.Cross(side).Normalized() * halfW;

		Vector3[] va = { a - side - perp, a + side - perp, a + side + perp, a - side + perp };
		Vector3[] vb = { b - side - perp, b + side - perp, b + side + perp, b - side + perp };

		for (int i = 0; i < 4; i++)
		{
			int j = (i + 1) % 4;
			Vector3 n = (va[j] - va[i]).Cross(vb[i] - va[i]).Normalized();
			if (n.LengthSquared() < 1e-6f) n = Vector3.Up;
			st.SetNormal(n); st.AddVertex(va[i]);
			st.SetNormal(n); st.AddVertex(va[j]);
			st.SetNormal(n); st.AddVertex(vb[j]);
			st.SetNormal(n); st.AddVertex(va[i]);
			st.SetNormal(n); st.AddVertex(vb[j]);
			st.SetNormal(n); st.AddVertex(vb[i]);
		}
	}

	// -------------------------------------------------------------------------
	// 2. CANCHAS, CAMPOS DE BÉISBOL, FÚTBOL, SENDEROS Y ESTACIONAMIENTO INTERNO
	// -------------------------------------------------------------------------
	private void ConstruirComplejoParqueYCanchas()
	{
		var stSuelo = new SurfaceTool();
		stSuelo.Begin(Mesh.PrimitiveType.Triangles);
		var carasColCanchas = new List<Vector3>(4096);

		Vector2 pNW = new Vector2(350.0f, -304.0f);
		Vector2 pNE = new Vector2(670.0f, -231.0f);
		Vector2 pSW = new Vector2(180.0f, 464.5f);
		Vector2 dirNarvaez = (pNW - pSW).Normalized();
		float yawNarvaez = Mathf.Atan2(dirNarvaez.X, dirNarvaez.Y);
		Vector2 dirConcepcion = (pNE - pNW).Normalized();
		float yawConcepcion = Mathf.Atan2(dirConcepcion.X, dirConcepcion.Y);

		Vector2 garitaXZ = new Vector2(323.5f, -162.5f);
		Vector2 inwardGarita = new Vector2(-dirNarvaez.Y, dirNarvaez.X);
		if (inwardGarita.X < 0) inwardGarita = -inwardGarita;
		Vector2 parkCenter = garitaXZ + inwardGarita * 28.0f;
		Color colAsfaltoInterno = new Color(0.22f, 0.23f, 0.25f);
		Color colLineaBlanca = new Color(0.92f, 0.92f, 0.90f);
		Color colConcretoSendero = new Color(0.68f, 0.65f, 0.59f);

		// Alturas al ras exacto del terreno (subdivididas en cuadrícula + colisión física real para que los pies JAMÁS se hundan!)
		const float yBaseSendero = 0.025f;
		const float yBaseCancha = 0.030f;
		const float yZonaCancha = 0.036f;
		const float yLineaCancha = 0.042f;

		AddQuadRotado(stSuelo, garitaXZ + inwardGarita * 9.0f, 7.2f, 34.0f, Mathf.Atan2(inwardGarita.X, inwardGarita.Y), yBaseSendero, colAsfaltoInterno, carasColCanchas);
		AddQuadRotado(stSuelo, parkCenter, 26.0f, 18.0f, yawNarvaez, yBaseSendero, colAsfaltoInterno, carasColCanchas);
		for (int i = -2; i <= 2; i++)
		{
			Vector2 pLinea = parkCenter + dirNarvaez * (i * 4.4f);
			AddQuadRotado(stSuelo, pLinea, 0.16f, 5.4f, yawNarvaez, yBaseSendero + 0.010f, colLineaBlanca);
		}

		Vector2 gateBusXZ = new Vector2(627.0f, -240.8f);
		Vector2 inwardGate = new Vector2(-dirConcepcion.Y, dirConcepcion.X);
		if (inwardGate.Y < 0) inwardGate = -inwardGate;
		AddQuadRotado(stSuelo, gateBusXZ + inwardGate * 4.0f, 9.4f, 34.0f, Mathf.Atan2(inwardGate.X, inwardGate.Y), yBaseSendero, colAsfaltoInterno, carasColCanchas);

		Vector2 futsalCentro = XzGps(10.26152, -67.61482);
		Vector2 beisNorte = XzGps(10.26025, -67.61528);
		Vector2 beisPrincipal = XzGps(10.25905, -67.61555);
		Vector2 basketCentro = XzGps(10.25822, -67.61604);
		Vector2 futbolCentro = XzGps(10.25735, -67.61622);
		Vector2 entradaPeatSW = XzGps(10.25725, -67.61678);

		AddSendero(stSuelo, parkCenter, futsalCentro, 3.2f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, futsalCentro, gateBusXZ + inwardGate * 12.0f, 3.2f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, parkCenter, beisNorte, 3.0f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, beisNorte, beisPrincipal, 3.2f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, beisPrincipal, basketCentro, 3.0f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, basketCentro, futbolCentro, 2.8f, yBaseSendero, colConcretoSendero, carasColCanchas);
		AddSendero(stSuelo, entradaPeatSW, futbolCentro, 3.0f, yBaseSendero, colConcretoSendero, carasColCanchas);

		// A) 2 Canchas gemelas de Futsal / Multiusos (Norte)
		Color colFutsal = new Color(0.16f, 0.42f, 0.25f);
		foreach (var fPt in new[] { XzGps(10.26158, -67.61494), XzGps(10.26141, -67.61471) })
		{
			AddQuadRotado(stSuelo, fPt, 16.5f, 28.0f, yawConcepcion, yBaseCancha, colFutsal, carasColCanchas);
			AddMarcoBlanco(stSuelo, fPt, 15.6f, 26.8f, yawConcepcion, yLineaCancha, colLineaBlanca);
			AddQuadRotado(stSuelo, fPt, 15.6f, 0.18f, yawConcepcion, yLineaCancha, colLineaBlanca);
		}

		// B) Campos de Béisbol (Principal + Norte)
		Color colOutfield = new Color(0.19f, 0.48f, 0.18f);
		Color colArcilla = new Color(0.64f, 0.45f, 0.28f);
		AgregarCampoBeisbol(stSuelo, beisPrincipal, radioOutfield: 34.0f, escalaDiamante: 17.5f, yaw: yawNarvaez + 0.55f, colOutfield, colArcilla, colLineaBlanca, carasColCanchas);
		AgregarCampoBeisbol(stSuelo, beisNorte, radioOutfield: 27.0f, escalaDiamante: 14.0f, yaw: yawNarvaez - 0.35f, colOutfield, colArcilla, colLineaBlanca, carasColCanchas);

		// C) 4 Canchas de Baloncesto (Centro-Oeste)
		Color colBasket = new Color(0.58f, 0.28f, 0.21f);
		Color colZonaBasket = new Color(0.18f, 0.34f, 0.56f);
		Vector2[] bCents =
		{
			XzGps(10.25812, -67.61614),
			XzGps(10.25808, -67.61586),
			XzGps(10.25842, -67.61622),
			XzGps(10.25838, -67.61592),
		};
		foreach (var bc in bCents)
		{
			AddQuadRotado(stSuelo, bc, 13.0f, 22.5f, yawNarvaez, yBaseCancha, colBasket, carasColCanchas);
			AddQuadRotado(stSuelo, bc, 4.4f, 4.4f, yawNarvaez, yZonaCancha, colZonaBasket);
			AddMarcoBlanco(stSuelo, bc, 12.2f, 21.4f, yawNarvaez, yLineaCancha, colLineaBlanca);
			AddQuadRotado(stSuelo, bc, 12.2f, 0.16f, yawNarvaez, yLineaCancha, colLineaBlanca);
		}

		// D) Cancha de Fútbol SW (paralela a Av. Ramón Narváez)
		Color colCespedFut = new Color(0.17f, 0.52f, 0.20f);
		AddQuadRotado(stSuelo, futbolCentro, 36.0f, 64.0f, yawNarvaez, yBaseCancha, colCespedFut, carasColCanchas);
		AddMarcoBlanco(stSuelo, futbolCentro, 34.0f, 60.0f, yawNarvaez, yLineaCancha, colLineaBlanca);
		AddQuadRotado(stSuelo, futbolCentro, 34.0f, 0.22f, yawNarvaez, yLineaCancha, colLineaBlanca);
		AddCirculoPlano(stSuelo, futbolCentro, 6.5f, 18, yLineaCancha, colLineaBlanca, soloAnillo: true);

		var matCanchas = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.88f
		};
		var canchasBody = new StaticBody3D { Name = "Canchas_Y_Senderos_Parque" };
		canchasBody.SetMeta("is_road_surface", true);
		canchasBody.AddChild(new MeshInstance3D
		{
			Name = "Canchas_Y_Senderos_Parque_Mesh",
			Mesh = stSuelo.Commit(),
			MaterialOverride = matCanchas,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovil ? 165.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 220.0f : 420.0f)
		});
		if (carasColCanchas.Count >= 3)
		{
			var colShape = new ConcavePolygonShape3D { BackfaceCollision = true };
			colShape.SetFaces(carasColCanchas.ToArray());
			canchasBody.AddChild(new CollisionShape3D { Name = "Canchas_Y_Senderos_Parque_Col", Shape = colShape });
		}
		_nodoBase.AddChild(canchasBody);
		_mundo?.CuerposSuperficieSuelo.Add(canchasBody);
	}

	// -------------------------------------------------------------------------
	// 2B. CANAL RÍO GÜEY + RAMAL PARQUE + TÚNELES SUBTERRÁNEOS TRANSITABLES
	//     (Bajo Av. David Concepción, embaulado interno Parque y bajo Av. Bolívar)
	// -------------------------------------------------------------------------
	private float ObtenerAlturaSuperficieCanal(Vector2 pt, Vector2 normal)
	{
		Vector2 bL = pt - normal * 14.0f;
		Vector2 bR = pt + normal * 14.0f;
		float yL = _mundo.ObtenerAlturaSuelo(bL.X, bL.Y);
		float yR = _mundo.ObtenerAlturaSuelo(bR.X, bR.Y);
		// Si un lado cae sobre la unión en T de otro ramal excavado, tomar el borde intacto más alto
		return Mathf.Abs(yL - yR) > 1.8f ? Mathf.Max(yL, yR) : (yL + yR) * 0.5f;
	}

	private void ConstruirCanalYTunelesSubterraneos()
	{
		var stConcreto = new SurfaceTool();
		stConcreto.Begin(Mesh.PrimitiveType.Triangles);
		var stAgua = new SurfaceTool();
		stAgua.Begin(Mesh.PrimitiveType.Triangles);
		var carasCol = new List<Vector3>(8000);
		var lucesTunel = new List<Transform3D>();

		// Canal Principal — Quebrada Río Güey (exacta Overture/Satélite, N->S)
		Vector2[] rioGuey =
		{
			new Vector2(712.0f, -300.0f),
			new Vector2(702.7f, -268.0f),
			new Vector2(694.7f, -238.4f),
			new Vector2(684.5f, -200.6f),
			new Vector2(658.1f, -141.7f),
			new Vector2(622.8f, -43.6f),
			new Vector2(578.2f, 129.1f),
			new Vector2(572.9f, 188.7f),
			new Vector2(582.9f, 244.7f),
			new Vector2(571.7f, 304.8f),
			new Vector2(540.0f, 431.2f),
			new Vector2(526.0f, 496.0f),
			new Vector2(514.1f, 553.8f),
			new Vector2(506.0f, 592.0f),
		};

		// Ramal Interno del Parque Santos Michelena (O->E, entra al Río Güey en (622.8, -43.6))
		Vector2[] ramalParque =
		{
			new Vector2(396.0f, -56.0f),
			new Vector2(455.0f, -48.0f),
			new Vector2(545.0f, -44.0f),
			new Vector2(622.8f, -43.6f),
		};

		// Construir Canal Principal (túnel bajo Av. David Concepción en Z <= -198, abierto en medio, túnel bajo Av. Bolívar en Z >= 494)
		ConstruirPolilineaCanal(
			rioGuey,
			esTramoTunel: (a, b) => ((a.Y + b.Y) * 0.5f <= -198.0f) || ((a.Y + b.Y) * 0.5f >= 494.0f),
			techoVerde: false,
			stConcreto, stAgua, carasCol, lucesTunel,
			abrirBordeOesteEn: new Vector2(622.8f, -43.6f), radioAbertura: 8.0f);

		// Construir Ramal Interno del Parque (abierto oeste 396..455, EMBAULADO subterráneo transitable 455..545, abierto este 545..622.8)
		ConstruirPolilineaCanal(
			ramalParque,
			esTramoTunel: (a, b) => ((a.X + b.X) * 0.5f >= 454.0f) && ((a.X + b.X) * 0.5f <= 546.0f),
			techoVerde: true,
			stConcreto, stAgua, carasCol, lucesTunel,
			abrirBordeOesteEn: null, radioAbertura: 0.0f);

		// 4 Rampas peatonales / moto de concreto para bajar y subir cómodamente del cauce y los túneles
		AgregarRampaAccesoCanal(stConcreto, carasCol, new Vector2(396.0f, -56.0f), new Vector2(-1.0f, -0.13f).Normalized(), 14.0f, 3.6f);
		AgregarRampaAccesoCanal(stConcreto, carasCol, new Vector2(614.0f, -15.0f), new Vector2(-0.96f, -0.26f).Normalized(), 14.0f, 3.6f);
		AgregarRampaAccesoCanal(stConcreto, carasCol, new Vector2(575.0f, 152.0f), new Vector2(-0.99f, -0.10f).Normalized(), 14.0f, 3.6f);
		AgregarRampaAccesoCanal(stConcreto, carasCol, new Vector2(536.0f, 448.0f), new Vector2(-0.97f, -0.22f).Normalized(), 14.0f, 3.6f);

		// Letreros tácticos en bocas de túneles
		ColocarLetreroPortalTunel(new Vector2(684.5f, -200.6f), new Vector2(-0.27f, 0.96f), "TÚNEL RÍO GÜEY · BAJO AV. DAVID CONCEPCIÓN");
		ColocarLetreroPortalTunel(new Vector2(455.0f, -48.0f), new Vector2(-0.99f, -0.10f), "EMBAULADO SUBTERRÁNEO · PARQUE SANTOS MICHELENA");
		ColocarLetreroPortalTunel(new Vector2(545.0f, -44.0f), new Vector2(1.0f, 0.0f), "TÚNEL PARQUE -> CANAL RÍO GÜEY");
		ColocarLetreroPortalTunel(new Vector2(526.0f, 496.0f), new Vector2(0.22f, -0.97f), "TÚNEL RÍO GÜEY · BAJO AV. BOLÍVAR");

		var canalBody = new StaticBody3D { Name = "Canal_Y_Tuneles_RioGuey" };
		_nodoBase.AddChild(canalBody);

		stConcreto.GenerateNormals();
		var matConcretoCanal = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.92f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		canalBody.AddChild(new MeshInstance3D
		{
			Name = "CanalConcreto_Mesh",
			Mesh = stConcreto.Commit(),
			MaterialOverride = matConcretoCanal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = 0.0f // Malla de ~900m: jamás aplicar VisibilityRangeEnd por centro AABB (ocultaba los extremos al pararse al lado!)
		});

		if (carasCol.Count >= 3)
		{
			var colShape = new ConcavePolygonShape3D { BackfaceCollision = true };
			colShape.SetFaces(carasCol.ToArray());
			canalBody.AddChild(new CollisionShape3D { Name = "CanalConcreto_Col", Shape = colShape });
		}

		stAgua.GenerateNormals();
		var matAguaCanal = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.12f, 0.30f, 0.28f, 0.80f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			Roughness = 0.18f,
			Metallic = 0.20f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		canalBody.AddChild(new MeshInstance3D
		{
			Name = "CanalAgua_Mesh",
			Mesh = stAgua.Commit(),
			MaterialOverride = matAguaCanal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = 0.0f
		});

		// Luces de sodio industriales dentro de los 3 túneles (1 draw call en MultiMesh)
		if (lucesTunel.Count > 0)
		{
			var matLuzTunel = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.86f, 0.52f),
				EmissionEnabled = true,
				Emission = new Color(1.0f, 0.74f, 0.32f),
				EmissionEnergyMultiplier = 2.6f,
				Roughness = 0.2f
			};
			AgregarMultiMesh(_nodoBase, "Tuneles_LucesSodio_MM", new BoxMesh { Size = new Vector3(1.5f, 0.14f, 0.26f) }, matLuzTunel, lucesTunel);
		}
	}

	private void ConstruirPolilineaCanal(
		Vector2[] pts,
		Func<Vector2, Vector2, bool> esTramoTunel,
		bool techoVerde,
		SurfaceTool stConcreto,
		SurfaceTool stAgua,
		List<Vector3> carasCol,
		List<Transform3D> lucesTunel,
		Vector2? abrirBordeOesteEn,
		float radioAbertura)
	{
		Color colPiso = new Color(0.46f, 0.47f, 0.45f);
		Color colPared = new Color(0.54f, 0.53f, 0.49f);
		Color colParedTunel = new Color(0.36f, 0.37f, 0.35f);
		Color colTechoTunel = techoVerde ? new Color(0.22f, 0.52f, 0.20f) : new Color(0.42f, 0.43f, 0.41f);
		Color colBrocal = new Color(0.68f, 0.66f, 0.60f);

		const float mitadAnchoCanal = 3.5f;   // 7.0m libre interior (pasan personas, moto y vehículos livianos)
		const float mitadAnchoAgua = 1.65f;   // 3.3m cauce central + 1.85m andenes secos a cada lado
		const float profundidad = 3.95f;      // 3.95m de profundidad (libre interior bajo techo ~3.55m)

		for (int i = 0; i < pts.Length - 1; i++)
		{
			Vector2 a = pts[i];
			Vector2 b = pts[i + 1];
			Vector2 diff = b - a;
			float len = diff.Length();
			if (len < 1.0f) continue;

			Vector2 dir = diff / len;
			Vector2 right = new Vector2(-dir.Y, dir.X);
			bool tunel = esTramoTunel(a, b);
			int subs = Math.Max(1, Mathf.CeilToInt(len / 14.0f));

			for (int s = 0; s < subs; s++)
			{
				Vector2 p0 = a.Lerp(b, (float)s / subs);
				Vector2 p1 = a.Lerp(b, (float)(s + 1) / subs);
				Vector2 mid = (p0 + p1) * 0.5f;

				float ySup0 = ObtenerAlturaSuperficieCanal(p0, right);
				float ySup1 = ObtenerAlturaSuperficieCanal(p1, right);
				float yBot0 = ySup0 - profundidad;
				float yBot1 = ySup1 - profundidad;

				Vector3 fL0 = new Vector3(p0.X - right.X * mitadAnchoCanal, yBot0, p0.Y - right.Y * mitadAnchoCanal);
				Vector3 fR0 = new Vector3(p0.X + right.X * mitadAnchoCanal, yBot0, p0.Y + right.Y * mitadAnchoCanal);
				Vector3 fL1 = new Vector3(p1.X - right.X * mitadAnchoCanal, yBot1, p1.Y - right.Y * mitadAnchoCanal);
				Vector3 fR1 = new Vector3(p1.X + right.X * mitadAnchoCanal, yBot1, p1.Y + right.Y * mitadAnchoCanal);

				// Piso de concreto transitable (andenes + fondo)
				EmitQuadCol(stConcreto, carasCol, fL0, fR0, fR1, fL1, colPiso);

				// Corriente de agua poco profunda en el centro del cauce
				Vector3 wL0 = new Vector3(p0.X - right.X * mitadAnchoAgua, yBot0 + 0.08f, p0.Y - right.Y * mitadAnchoAgua);
				Vector3 wR0 = new Vector3(p0.X + right.X * mitadAnchoAgua, yBot0 + 0.08f, p0.Y + right.Y * mitadAnchoAgua);
				Vector3 wL1 = new Vector3(p1.X - right.X * mitadAnchoAgua, yBot1 + 0.08f, p1.Y - right.Y * mitadAnchoAgua);
				Vector3 wR1 = new Vector3(p1.X + right.X * mitadAnchoAgua, yBot1 + 0.08f, p1.Y + right.Y * mitadAnchoAgua);
				EmitQuad(stAgua, wL0, wR0, wR1, wL1, Colors.White);
				_segmentosAguaCanal.Add(new SegmentoAguaCanal(p0, p1, yBot0 + 0.08f, yBot1 + 0.08f, mitadAnchoAgua + 0.25f));

				float topWallOff = tunel ? -0.12f : 0.30f;
				Vector3 tL0 = new Vector3(fL0.X, ySup0 + topWallOff, fL0.Z);
				Vector3 tR0 = new Vector3(fR0.X, ySup0 + topWallOff, fR0.Z);
				Vector3 tL1 = new Vector3(fL1.X, ySup1 + topWallOff, fL1.Z);
				Vector3 tR1 = new Vector3(fR1.X, ySup1 + topWallOff, fR1.Z);

				bool omitirParedOeste = abrirBordeOesteEn.HasValue && mid.DistanceTo(abrirBordeOesteEn.Value) < radioAbertura;
				bool rightEsOeste = right.X < 0.0f;

				Color cWall = tunel ? colParedTunel : colPared;
				if (!omitirParedOeste || rightEsOeste)
				{
					EmitQuadCol(stConcreto, carasCol, fL0, fL1, tL1, tL0, cWall);
				}
				if (!omitirParedOeste || !rightEsOeste)
				{
					EmitQuadCol(stConcreto, carasCol, fR1, fR0, tR0, tR1, cWall);
				}

				if (tunel)
				{
					// Losa superior del túnel / embaulado (cubre hasta ±11m sobre el terreno excavado para transitar normalmente arriba!)
					const float alaTecho = 11.0f;
					Vector3 rL0 = new Vector3(p0.X - right.X * alaTecho, ySup0, p0.Y - right.Y * alaTecho);
					Vector3 rR0 = new Vector3(p0.X + right.X * alaTecho, ySup0, p0.Y + right.Y * alaTecho);
					Vector3 rL1 = new Vector3(p1.X - right.X * alaTecho, ySup1, p1.Y - right.Y * alaTecho);
					Vector3 rR1 = new Vector3(p1.X + right.X * alaTecho, ySup1, p1.Y + right.Y * alaTecho);
					EmitQuadCol(stConcreto, carasCol, rL0, rR0, rR1, rL1, colTechoTunel);

					// Cielo raso interior del túnel
					Vector3 cL0 = new Vector3(fL0.X, ySup0 - 0.36f, fL0.Z);
					Vector3 cR0 = new Vector3(fR0.X, ySup0 - 0.36f, fR0.Z);
					Vector3 cL1 = new Vector3(fL1.X, ySup1 - 0.36f, fL1.Z);
					Vector3 cR1 = new Vector3(fR1.X, ySup1 - 0.36f, fR1.Z);
					EmitQuad(stConcreto, cR0, cL0, cL1, cR1, colParedTunel);

					// Luminaria de sodio interior cada tramo de túnel
					float yawSeg = Mathf.Atan2(dir.X, dir.Y);
					float yLuz = (ySup0 + ySup1) * 0.5f - 0.44f;
					lucesTunel.Add(new Transform3D(Basis.FromEuler(new Vector3(0.0f, yawSeg, 0.0f)), new Vector3(mid.X, yLuz, mid.Y)));
				}
				else
				{
					// Brocal superior de seguridad a ambos lados del canal abierto
					const float alaBorde = 6.2f;
					Vector3 bL0 = new Vector3(p0.X - right.X * alaBorde, ySup0 + 0.06f, p0.Y - right.Y * alaBorde);
					Vector3 bL1 = new Vector3(p1.X - right.X * alaBorde, ySup1 + 0.06f, p1.Y - right.Y * alaBorde);
					Vector3 bR0 = new Vector3(p0.X + right.X * alaBorde, ySup0 + 0.06f, p0.Y + right.Y * alaBorde);
					Vector3 bR1 = new Vector3(p1.X + right.X * alaBorde, ySup1 + 0.06f, p1.Y + right.Y * alaBorde);
					if (!omitirParedOeste || rightEsOeste) EmitQuadCol(stConcreto, carasCol, bL0, tL0, tL1, bL1, colBrocal);
					if (!omitirParedOeste || !rightEsOeste) EmitQuadCol(stConcreto, carasCol, tR0, bR0, bR1, tR1, colBrocal);
				}
			}
		}
	}

	private void AgregarRampaAccesoCanal(SurfaceTool st, List<Vector3> carasCol, Vector2 pieEnCanal, Vector2 dirHaciaAfuera, float largo, float ancho)
	{
		Vector2 topPt = pieEnCanal + dirHaciaAfuera * largo;
		Vector2 right = new Vector2(-dirHaciaAfuera.Y, dirHaciaAfuera.X) * (ancho * 0.5f);
		float yTop = _mundo.ObtenerAlturaSuelo(topPt.X, topPt.Y) + 0.05f;
		float yBot = yTop - 3.92f;
		Color colRampa = new Color(0.60f, 0.59f, 0.54f);

		Vector3 a0 = new Vector3(pieEnCanal.X - right.X, yBot, pieEnCanal.Y - right.Y);
		Vector3 a1 = new Vector3(pieEnCanal.X + right.X, yBot, pieEnCanal.Y + right.Y);
		Vector3 b1 = new Vector3(topPt.X + right.X, yTop, topPt.Y + right.Y);
		Vector3 b0 = new Vector3(topPt.X - right.X, yTop, topPt.Y - right.Y);
		EmitQuadCol(st, carasCol, a0, a1, b1, b0, colRampa);
	}

	private void ColocarLetreroPortalTunel(Vector2 posXZ, Vector2 dirFrente, string texto)
	{
		Vector2 right = new Vector2(-dirFrente.Y, dirFrente.X);
		float ySup = ObtenerAlturaSuperficieCanal(posXZ, right);
		float yaw = Mathf.Atan2(dirFrente.X, dirFrente.Y);
		_nodoBase.AddChild(new Label3D
		{
			Text = texto,
			FontSize = 30,
			OutlineSize = 8,
			Modulate = new Color(0.98f, 0.84f, 0.30f),
			Position = new Vector3(posXZ.X, ySup - 0.15f, posXZ.Y),
			Rotation = new Vector3(0.0f, yaw, 0.0f),
			VisibilityRangeEnd = _esMovil ? 180.0f : 260.0f
		});
	}

	private static void EmitQuadCol(SurfaceTool st, List<Vector3> col, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color c)
	{
		Vector3 n = (v1 - v0).Cross(v2 - v0).Normalized();
		if (n.LengthSquared() < 1e-6f) n = Vector3.Up;
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v0);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v1);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v2);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v0);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v2);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v3);

		col.Add(v0); col.Add(v1); col.Add(v2);
		col.Add(v0); col.Add(v2); col.Add(v3);
	}

	private void AgregarCampoBeisbol(SurfaceTool st, Vector2 centro, float radioOutfield, float escalaDiamante, float yaw, Color colGrass, Color colClay, Color colWhite, List<Vector3> carasCol = null)
	{
		AddCirculoPlano(st, centro, radioOutfield, 20, 0.028f, colGrass, soloAnillo: false, carasCol: carasCol);
		Vector2 diamCenter = centro - new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)) * (radioOutfield * 0.24f);
		AddQuadRotado(st, diamCenter, escalaDiamante, escalaDiamante, yaw + Mathf.Pi * 0.25f, 0.036f, colClay);
		AddQuadRotado(st, diamCenter, escalaDiamante * 0.65f, escalaDiamante * 0.65f, yaw + Mathf.Pi * 0.25f, 0.041f, colGrass);
		AddMarcoBlanco(st, diamCenter, escalaDiamante * 0.94f, escalaDiamante * 0.94f, yaw + Mathf.Pi * 0.25f, 0.046f, colWhite);
	}

	private void AddSendero(SurfaceTool st, Vector2 a, Vector2 b, float width, float yOff, Color col, List<Vector3> carasCol = null)
	{
		Vector2 d = b - a;
		float len = d.Length();
		if (len < 1.0f) return;
		float yaw = Mathf.Atan2(d.X, d.Y);
		AddQuadRotado(st, (a + b) * 0.5f, width, len + width * 0.35f, yaw, yOff, col, carasCol);
	}

	private void AddMarcoBlanco(SurfaceTool st, Vector2 c, float w, float l, float yaw, float yOff, Color col)
	{
		float sin = Mathf.Sin(yaw), cos = Mathf.Cos(yaw);
		Vector2 rx = new Vector2(cos, -sin);
		Vector2 rz = new Vector2(sin, cos);
		float hw = w * 0.5f, hl = l * 0.5f;
		AddQuadRotado(st, c + rz * hl, w, 0.18f, yaw, yOff, col);
		AddQuadRotado(st, c - rz * hl, w, 0.18f, yaw, yOff, col);
		AddQuadRotado(st, c + rx * hw, 0.18f, l, yaw, yOff, col);
		AddQuadRotado(st, c - rx * hw, 0.18f, l, yaw, yOff, col);
	}

	private void AddCirculoPlano(SurfaceTool st, Vector2 c, float r, int segs, float yOff, Color col, bool soloAnillo, List<Vector3> carasCol = null)
	{
		if (soloAnillo)
		{
			for (int i = 0; i < segs; i++)
			{
				float a0 = (float)i / segs * Mathf.Tau;
				float a1 = (float)(i + 1) / segs * Mathf.Tau;
				Vector2 p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
				Vector2 p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
				Vector2 q0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (r - 0.22f);
				Vector2 q1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (r - 0.22f);
				EmitQuadConCol(st, carasCol,
					new Vector3(q0.X, _mundo.ObtenerAlturaSuelo(q0.X, q0.Y) + yOff, q0.Y),
					new Vector3(q1.X, _mundo.ObtenerAlturaSuelo(q1.X, q1.Y) + yOff, q1.Y),
					new Vector3(p1.X, _mundo.ObtenerAlturaSuelo(p1.X, p1.Y) + yOff, p1.Y),
					new Vector3(p0.X, _mundo.ObtenerAlturaSuelo(p0.X, p0.Y) + yOff, p0.Y),
					col);
			}
			return;
		}

		// Subdivisión radial ceñida al relieve real del terreno (evita flotación en el centro de campos de béisbol grandes)
		int anillos = Mathf.Clamp(Mathf.CeilToInt(r / 4.0f), 2, 12);
		float yC = _mundo.ObtenerAlturaSuelo(c.X, c.Y) + yOff;
		Vector3 vC = new Vector3(c.X, yC, c.Y);
		for (int i = 0; i < segs; i++)
		{
			float a0 = (float)i / segs * Mathf.Tau;
			float a1 = (float)(i + 1) / segs * Mathf.Tau;
			Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
			Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
			for (int k = 0; k < anillos; k++)
			{
				float r0 = r * (k / (float)anillos);
				float r1 = r * ((k + 1) / (float)anillos);
				if (k == 0)
				{
					Vector2 p0 = c + d0 * r1;
					Vector2 p1 = c + d1 * r1;
					Vector3 v0 = new Vector3(p0.X, _mundo.ObtenerAlturaSuelo(p0.X, p0.Y) + yOff, p0.Y);
					Vector3 v1 = new Vector3(p1.X, _mundo.ObtenerAlturaSuelo(p1.X, p1.Y) + yOff, p1.Y);
					st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(vC);
					st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v1);
					st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v0);
					if (carasCol != null) { carasCol.Add(vC); carasCol.Add(v1); carasCol.Add(v0); }
				}
				else
				{
					Vector2 q0 = c + d0 * r0;
					Vector2 q1 = c + d1 * r0;
					Vector2 p0 = c + d0 * r1;
					Vector2 p1 = c + d1 * r1;
					EmitQuadConCol(st, carasCol,
						new Vector3(q0.X, _mundo.ObtenerAlturaSuelo(q0.X, q0.Y) + yOff, q0.Y),
						new Vector3(q1.X, _mundo.ObtenerAlturaSuelo(q1.X, q1.Y) + yOff, q1.Y),
						new Vector3(p1.X, _mundo.ObtenerAlturaSuelo(p1.X, p1.Y) + yOff, p1.Y),
						new Vector3(p0.X, _mundo.ObtenerAlturaSuelo(p0.X, p0.Y) + yOff, p0.Y),
						col);
				}
			}
		}
	}

	private void AddQuadRotado(SurfaceTool st, Vector2 c, float w, float l, float yaw, float yOff, Color col, List<Vector3> carasCol = null)
	{
		float sin = Mathf.Sin(yaw), cos = Mathf.Cos(yaw);
		Vector2 rx = new Vector2(cos, -sin) * (w * 0.5f);
		Vector2 rz = new Vector2(sin, cos) * (l * 0.5f);
		// Subdividir en celdas ≤ 3.0m ceñidas a ObtenerAlturaSuelo para que canchas y caminerías jamás floten ni hundan los pies
		int nx = Mathf.Clamp(Mathf.CeilToInt(w / 3.0f), 1, 24);
		int nz = Mathf.Clamp(Mathf.CeilToInt(l / 3.0f), 1, 40);
		var grid = new Vector3[(nx + 1) * (nz + 1)];
		for (int iz = 0; iz <= nz; iz++)
		{
			float fz = (iz / (float)nz) * 2.0f - 1.0f;
			for (int ix = 0; ix <= nx; ix++)
			{
				float fx = (ix / (float)nx) * 2.0f - 1.0f;
				Vector2 pt = c + rx * fx + rz * fz;
				grid[iz * (nx + 1) + ix] = new Vector3(pt.X, _mundo.ObtenerAlturaSuelo(pt.X, pt.Y) + yOff, pt.Y);
			}
		}
		for (int iz = 0; iz < nz; iz++)
		{
			for (int ix = 0; ix < nx; ix++)
			{
				Vector3 v0 = grid[iz * (nx + 1) + ix];
				Vector3 v1 = grid[iz * (nx + 1) + ix + 1];
				Vector3 v2 = grid[(iz + 1) * (nx + 1) + ix + 1];
				Vector3 v3 = grid[(iz + 1) * (nx + 1) + ix];
				EmitQuadConCol(st, carasCol, v0, v1, v2, v3, col);
			}
		}
	}

	private static void EmitQuadConCol(SurfaceTool st, List<Vector3> carasCol, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color col)
	{
		EmitQuad(st, v0, v1, v2, v3, col);
		if (carasCol != null)
		{
			carasCol.Add(v0); carasCol.Add(v1); carasCol.Add(v2);
			carasCol.Add(v0); carasCol.Add(v2); carasCol.Add(v3);
		}
	}

	private static void EmitQuad(SurfaceTool st, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color col)
	{
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v0);
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v1);
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v2);
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v0);
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v2);
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(v3);
	}

	// -------------------------------------------------------------------------
	// 3. REJA DEL PARQUE (3 FRENTES HASTA LA CANAL RÍO GÜEY) + MURO PERIMETRAL
	//    LARGO DEL COMPLEJO DE ESTADIOS (DESPUÉS DE LA CANAL DANDO LA VUELTA)
	//    + GARITA AV. RAMÓN NARVÁEZ + PORTÓN BUSES AV. DAVID CONCEPCIÓN
	// -------------------------------------------------------------------------
	private void ConstruirRejaPerimetralYAccesos()
	{
		_tramosReja.Clear();

		// 3 frentes reales de REJA del Parque Santos Michelena (terminando al borde oeste del Canal Río Güey):
		// 1) Borde Oeste: Av. Ramón Narváez (SW esquina Av. Bolívar -> NW)
		// 2) Borde Norte: Av. David Concepción (NW -> borde oeste Canal Río Güey)
		// 3) Pedacito Sur: Av. Bolívar (SW esquina -> inicio El Tiuna)
		Vector2 pNW = new Vector2(350.0f, -304.0f);
		Vector2 pNE = new Vector2(684.5f, -228.8f); // Llega exactamente hasta la orilla oeste del Canal Río Güey
		Vector2 pSW = new Vector2(180.0f, 464.5f);
		Vector2 pBolivarFin = new Vector2(268.0f, 484.5f);

		// Muro perimetral largo y CONTINUO del Complejo de Estadios (José Pérez Colmenares + Olímpico Hermanos Ghersi Páez):
		// Arranca inmediatamente donde termina la reja del parque en la canal por Av. David Concepción,
		// sigue sin interrupciones hasta la esquina de Av. Campo Elías, da la vuelta al Sur bordeando ambos estadios
		// y cierra al Sur hasta la orilla este del Canal Río Güey.
		Vector2 pEstNW = new Vector2(685.5f, -228.5f); // Empalma continuo justo al terminar la reja del parque en la canal
		Vector2 pEstNE = new Vector2(903.5f, -176.2f); // Esquina Av. David Concepción con Av. Campo Elías (detrás de la acera)
		Vector2 pEstMidE = new Vector2(868.5f, -8.0f); // Av. Campo Elías entre José Pérez Colmenares y Hermanos Ghersi
		Vector2 pEstSE = new Vector2(821.5f, 217.0f);  // Esquina Sur-Este del Estadio Olímpico (Av. Campo Elías / C. Río Güey)
		Vector2 pEstSMid = new Vector2(750.0f, 216.0f);
		Vector2 pEstSW = new Vector2(590.0f, 198.0f);  // Cierre Sur hasta orilla este del Canal Río Güey

		var segmentos = new (string nombre, Vector2 a, Vector2 b, bool esMuroEstadio)[]
		{
			("Av. Ramón Narváez", pSW, pNW, false),
			("Av. David Concepción", pNW, pNE, false),
			("Av. Bolívar (Parque)", pSW, pBolivarFin, false),

			("Av. David Concepción (Estadio)", pEstNW, pEstNE, true),
			("Av. Campo Elías (Estadio Béisbol)", pEstNE, pEstMidE, true),
			("Av. Campo Elías (Estadio Olímpico)", pEstMidE, pEstSE, true),
			("Sur Estadio Olímpico", pEstSE, pEstSMid, true),
			("Sur Estadio Olímpico (Canal)", pEstSMid, pEstSW, true),
		};

		Vector2 garitaXZ = new Vector2(323.5f, -162.5f);
		Vector2 portonBusXZ = new Vector2(627.0f, -240.8f);
		Vector2 peatSW = XzGps(10.25725, -67.61678);

		// Portones de acceso al Complejo de Estadios (Av. David Concepción es 100% muro continuo sin huecos!)
		Vector2 portonEstBeisbol = new Vector2(884.0f, -82.0f);  // Acceso Tigres de Aragua (Av. Campo Elías)
		Vector2 portonEstCruce = new Vector2(868.5f, -8.0f);     // Acceso plazoleta entre ambos estadios (cruce Av. Cajigal)
		Vector2 portonEstOlimpico = new Vector2(845.5f, 102.0f); // Acceso Estadio Olímpico (Av. Campo Elías)
		Vector2 portonEstSur = new Vector2(676.0f, 207.0f);      // Acceso Sur Estadio Olímpico

		var aperturas = new (Vector2 centro, float radioHueco)[]
		{
			(garitaXZ, 6.2f),
			(portonBusXZ, 4.6f),
			(peatSW, 2.4f),
			(portonEstBeisbol, 5.5f),
			(portonEstCruce, 6.5f),
			(portonEstOlimpico, 5.5f),
			(portonEstSur, 6.0f),
		};

		var edificiosReja = _mundo.ObtenerTodosEdificiosValidos(14.0f);
		var contenedorCol = new Node3D { Name = "Colisiones_RejaDestructible" };
		_nodoBase.AddChild(contenedorCol);

		var tfsRejaZocalo = new List<Transform3D>(300);
		var tfsRejaMetal = new List<Transform3D>(300);
		var tfsRejaPostes = new List<Transform3D>(300);
		var tfsRejaPostesCierre = new List<Transform3D>(16);
		var tfsMuroCuerpo = new List<Transform3D>(220);
		var tfsMuroCornisa = new List<Transform3D>(220);
		var tfsMuroPilares = new List<Transform3D>(220);
		var tfsMuroPilaresCierre = new List<Transform3D>(16);

		foreach (var (nombreTramo, a, b, esMuroEstadio) in segmentos)
		{
			Vector2 diff = b - a;
			float len = diff.Length();
			if (len < 3.0f) continue;
			Vector2 dir = diff / len;
			Vector2 normalXZ = new Vector2(-dir.Y, dir.X);
			float yaw = Mathf.Atan2(dir.X, dir.Y);
			Basis bRot = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f));

			float pasoTramo = esMuroEstadio ? 4.5f : 4.2f;
			float margenEd = esMuroEstadio ? 0.35f : 1.25f;
			int numTramos = Math.Max(1, Mathf.CeilToInt(len / pasoTramo));
			float pasoReal = len / numTramos;
			float escalaZ = (pasoReal + 0.08f) / pasoTramo;
			Basis bRotTramo = bRot.ScaledLocal(new Vector3(1.0f, 1.0f, escalaZ));

			for (int kTramo = 0; kTramo < numTramos; kTramo++)
			{
				float s = (kTramo + 0.5f) * pasoReal;
				Vector2 pt = a + dir * s;
				bool enApertura = false;
				foreach (var ap in aperturas)
				{
					if (pt.DistanceTo(ap.centro) < ap.radioHueco) { enApertura = true; break; }
				}
				if (enApertura) continue;

				bool tocaEdificio = false;
				for (int eb = 0; eb < edificiosReja.Count; eb++)
				{
					var ed = edificiosReja[eb];
					if (pt.X < ed.MinX - margenEd || pt.X > ed.MaxX + margenEd || pt.Y < ed.MinZ - margenEd || pt.Y > ed.MaxZ + margenEd)
						continue;
					// Usar polígono real del edificio (no AABB) para que edificios inclinados como Ed#2591 jamás abran huecos fantasma
					if (ed.Footprint != null && ed.Footprint.Length >= 3)
					{
						if (EdificioInterior.PuntoEnPoligono(pt, ed.Footprint) ||
						    EdificioInterior.DistanciaMinimaAPerimetro(pt, ed.Footprint) < margenEd)
						{
							tocaEdificio = true;
							break;
						}
					}
					else
					{
						tocaEdificio = true;
						break;
					}
				}
				if (tocaEdificio) continue;

				float y = _mundo.ObtenerAlturaSuelo(pt.X, pt.Y);
				int idx = _tramosReja.Count;
				int idxMm;
				Transform3D tfZ, tfR;
				StaticBody3D bodyTramo;

				if (!esMuroEstadio)
				{
					idxMm = tfsRejaZocalo.Count;
					tfZ = new Transform3D(bRotTramo, new Vector3(pt.X, y + 0.30f, pt.Y));
					tfR = new Transform3D(bRotTramo, new Vector3(pt.X, y + 1.32f, pt.Y));
					Vector2 ptPoste = pt - dir * (pasoReal * 0.5f);
					float yPoste = _mundo.ObtenerAlturaSuelo(ptPoste.X, ptPoste.Y);
					var tfP = new Transform3D(bRot, new Vector3(ptPoste.X, yPoste + 1.12f, ptPoste.Y));
					tfsRejaZocalo.Add(tfZ);
					tfsRejaMetal.Add(tfR);
					tfsRejaPostes.Add(tfP);

					// Poste de cierre en el extremo final de cada tramo (lista aparte para conservar índices 1:1 con _tramosReja)
					if (kTramo == numTramos - 1)
					{
						Vector2 ptPosteFin = pt + dir * (pasoReal * 0.5f);
						float yPosteFin = _mundo.ObtenerAlturaSuelo(ptPosteFin.X, ptPosteFin.Y);
						tfsRejaPostesCierre.Add(new Transform3D(bRot, new Vector3(ptPosteFin.X, yPosteFin + 1.12f, ptPosteFin.Y)));
					}

					bodyTramo = new StaticBody3D
					{
						Name = $"RejaTramo_{idx}",
						Transform = new Transform3D(bRot, new Vector3(pt.X, y + 1.12f, pt.Y))
					};
					bodyTramo.SetMeta("is_reja_parque", true);
					bodyTramo.SetMeta("reja_idx", idx);
					bodyTramo.SetMeta("reja_sector", nombreTramo);
					bodyTramo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.32f, 2.24f, pasoReal + 0.08f) } });
				}
				else
				{
					idxMm = tfsMuroCuerpo.Count;
					// Muro sólido del estadio: 2.85m alto, 0.42m espesor, con cornisa superior y pilastras estructurales
					tfZ = new Transform3D(bRotTramo, new Vector3(pt.X, y + 1.35f, pt.Y));
					tfR = new Transform3D(bRotTramo, new Vector3(pt.X, y + 2.84f, pt.Y));
					Vector2 ptPilar = pt - dir * (pasoReal * 0.5f);
					float yPilar = _mundo.ObtenerAlturaSuelo(ptPilar.X, ptPilar.Y);
					var tfP = new Transform3D(bRot, new Vector3(ptPilar.X, yPilar + 1.48f, ptPilar.Y));
					tfsMuroCuerpo.Add(tfZ);
					tfsMuroCornisa.Add(tfR);
					tfsMuroPilares.Add(tfP);

					if (kTramo == numTramos - 1)
					{
						Vector2 ptPilarFin = pt + dir * (pasoReal * 0.5f);
						float yPilarFin = _mundo.ObtenerAlturaSuelo(ptPilarFin.X, ptPilarFin.Y);
						tfsMuroPilaresCierre.Add(new Transform3D(bRot, new Vector3(ptPilarFin.X, yPilarFin + 1.48f, ptPilarFin.Y)));
					}

					bodyTramo = new StaticBody3D
					{
						Name = $"MuroEstadioTramo_{idx}",
						Transform = new Transform3D(bRot, new Vector3(pt.X, y + 1.45f, pt.Y))
					};
					bodyTramo.SetMeta("is_reja_parque", true);
					bodyTramo.SetMeta("is_muro_estadio", true);
					bodyTramo.SetMeta("reja_idx", idx);
					bodyTramo.SetMeta("reja_sector", nombreTramo);
					bodyTramo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.46f, 2.95f, pasoReal + 0.08f) } });
				}

				contenedorCol.AddChild(bodyTramo);

				_tramosReja.Add(new TramoRejaEstado
				{
					Indice = idx,
					IndiceMm = idxMm,
					EsMuroEstadio = esMuroEstadio,
					Sector = nombreTramo,
					Centro = bodyTramo.Position,
					Yaw = yaw,
					NormalXZ = normalXZ,
					Vida = esMuroEstadio ? 145.0f : 75.0f,
					Destruida = false,
					ColliderBody = bodyTramo,
					TfZocalo = tfZ,
					TfReja = tfR
				});
			}
		}

		_matRejaEscombro = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.34f, 0.18f), Metallic = 0.48f, Roughness = 0.50f };
		_matMuroEstadioEscombro = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.81f, 0.74f), Roughness = 0.86f };

		// 1) MultiMesh de Reja del Parque (VisibilityRangeEnd = 0.0f: cubre ~800m, jamás usar culling por centro AABB!)
		if (tfsRejaZocalo.Count > 0)
		{
			_mmRejaZocalo = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsRejaZocalo.Count,
				Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.62f, 4.20f) }
			};
			// Malla de barrotes metálicos reales por tramo (6 barrotes + travesaño superior/inferior en 1 solo mesh!)
			var stReja = new SurfaceTool();
			stReja.Begin(Mesh.PrimitiveType.Triangles);
			Color cBar = Colors.White;
			void AddBoxSt(Vector3 cen, Vector3 sz)
			{
				Vector3 h = sz * 0.5f;
				Vector3 p000 = cen + new Vector3(-h.X, -h.Y, -h.Z), p100 = cen + new Vector3(h.X, -h.Y, -h.Z);
				Vector3 p110 = cen + new Vector3(h.X, h.Y, -h.Z), p010 = cen + new Vector3(-h.X, h.Y, -h.Z);
				Vector3 p001 = cen + new Vector3(-h.X, -h.Y, h.Z), p101 = cen + new Vector3(h.X, -h.Y, h.Z);
				Vector3 p111 = cen + new Vector3(h.X, h.Y, h.Z), p011 = cen + new Vector3(-h.X, h.Y, h.Z);
				EmitQuad(stReja, p011, p111, p101, p001, cBar);
				EmitQuad(stReja, p110, p010, p000, p100, cBar);
				EmitQuad(stReja, p111, p110, p100, p101, cBar);
				EmitQuad(stReja, p010, p011, p001, p000, cBar);
				EmitQuad(stReja, p010, p110, p111, p011, cBar);
				EmitQuad(stReja, p001, p101, p100, p000, cBar);
			}
			// Travesaño superior, intermedio e inferior
			AddBoxSt(new Vector3(0.0f, +0.72f, 0.0f), new Vector3(0.08f, 0.07f, 4.10f));
			AddBoxSt(new Vector3(0.0f, +0.02f, 0.0f), new Vector3(0.07f, 0.06f, 4.10f));
			AddBoxSt(new Vector3(0.0f, -0.66f, 0.0f), new Vector3(0.08f, 0.07f, 4.10f));
			// 7 barrotes verticales metálicos visibles a través de la reja
			for (int b = 0; b < 7; b++)
			{
				float bz = Mathf.Lerp(-1.80f, 1.80f, b / 6.0f);
				AddBoxSt(new Vector3(0.0f, 0.04f, bz), new Vector3(0.055f, 1.56f, 0.055f));
			}
			stReja.GenerateNormals();

			_mmRejaMetal = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsRejaMetal.Count,
				Mesh = stReja.Commit()
			};
			_mmRejaPostes = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsRejaPostes.Count + tfsRejaPostesCierre.Count,
				Mesh = new BoxMesh { Size = new Vector3(0.24f, 2.26f, 0.24f) }
			};
			for (int i = 0; i < tfsRejaZocalo.Count; i++)
			{
				_mmRejaZocalo.SetInstanceTransform(i, tfsRejaZocalo[i]);
				_mmRejaMetal.SetInstanceTransform(i, tfsRejaMetal[i]);
				_mmRejaPostes.SetInstanceTransform(i, tfsRejaPostes[i]);
			}
			for (int i = 0; i < tfsRejaPostesCierre.Count; i++)
			{
				_mmRejaPostes.SetInstanceTransform(tfsRejaPostes.Count + i, tfsRejaPostesCierre[i]);
			}
			var matZocalo = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.71f, 0.66f), Roughness = 0.88f };
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "Reja_Zocalo_MM",
				Multimesh = _mmRejaZocalo,
				MaterialOverride = matZocalo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "Reja_Metalica_MM",
				Multimesh = _mmRejaMetal,
				MaterialOverride = _matRejaEscombro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "Reja_Postes_MM",
				Multimesh = _mmRejaPostes,
				MaterialOverride = matZocalo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
		}

		// 2) MultiMesh del Muro Perimetral Largo del Complejo de Estadios (VisibilityRangeEnd = 0.0f)
		if (tfsMuroCuerpo.Count > 0)
		{
			_mmMuroEstadioCuerpo = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsMuroCuerpo.Count,
				Mesh = new BoxMesh { Size = new Vector3(0.40f, 2.90f, 4.52f) }
			};
			_mmMuroEstadioCornisa = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsMuroCornisa.Count,
				Mesh = new BoxMesh { Size = new Vector3(0.50f, 0.22f, 4.54f) }
			};
			_mmMuroEstadioPilar = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				InstanceCount = tfsMuroPilares.Count + tfsMuroPilaresCierre.Count,
				Mesh = new BoxMesh { Size = new Vector3(0.54f, 3.06f, 0.44f) }
			};
			for (int i = 0; i < tfsMuroCuerpo.Count; i++)
			{
				_mmMuroEstadioCuerpo.SetInstanceTransform(i, tfsMuroCuerpo[i]);
				_mmMuroEstadioCornisa.SetInstanceTransform(i, tfsMuroCornisa[i]);
				_mmMuroEstadioPilar.SetInstanceTransform(i, tfsMuroPilares[i]);
			}
			for (int i = 0; i < tfsMuroPilaresCierre.Count; i++)
			{
				_mmMuroEstadioPilar.SetInstanceTransform(tfsMuroPilares.Count + i, tfsMuroPilaresCierre[i]);
			}
			var matCornisaEst = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.30f, 0.62f), Roughness = 0.72f };
			var matPilarEst = new StandardMaterial3D { AlbedoColor = new Color(0.74f, 0.72f, 0.66f), Roughness = 0.88f };
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "MuroEstadio_Cuerpo_MM",
				Multimesh = _mmMuroEstadioCuerpo,
				MaterialOverride = _matMuroEstadioEscombro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "MuroEstadio_Cornisa_MM",
				Multimesh = _mmMuroEstadioCornisa,
				MaterialOverride = matCornisaEst,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
			_nodoBase.AddChild(new MultiMeshInstance3D
			{
				Name = "MuroEstadio_Pilares_MM",
				Multimesh = _mmMuroEstadioPilar,
				MaterialOverride = matPilarEst,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = 0.0f
			});
		}

		ConstruirGaritaRamonNarvaez(garitaXZ, (pNW - pSW).Normalized());
		ConstruirPortonBusesDavidConcepcion(portonBusXZ, (pNE - pNW).Normalized());
	}

	// -------------------------------------------------------------------------
	// 3B. SISTEMA DE DESTRUCCIÓN DE REJA POR SECCIONES (BALAS, EXPLOSIONES, TANQUE, CARROS)
	// -------------------------------------------------------------------------
	public bool DanarRejaPorCollider(Node collider, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (collider == null || !collider.HasMeta("reja_idx")) return false;
		int idx = (int)collider.GetMeta("reja_idx");
		return DanarTramoReja(idx, dano, dirImpulso, gestor);
	}

	public bool DanarTramoReja(int idx, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (idx < 0 || idx >= _tramosReja.Count) return false;
		var t = _tramosReja[idx];
		if (t.Destruida) return false;

		t.Vida -= dano;
		var g = gestor ?? _mundo?.Gestor;
		g?.CrearPuffVfx(t.Centro, Vector3.Up * 1.4f + dirImpulso.Normalized() * 1.6f, 0.25f, 0.95f, 0.35f, new Color(0.85f, 0.78f, 0.55f, 0.82f), false);

		if (t.Vida <= 0.0f)
		{
			DestruirTramoReja(t, dirImpulso, g);
			return true;
		}
		return false;
	}

	public int AplicarExplosionAReja(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor = null)
	{
		if (_tramosReja.Count == 0) return 0;
		float rEfectivo = radio + 2.4f;
		float rSq = rEfectivo * rEfectivo;
		int derribadas = 0;

		for (int i = 0; i < _tramosReja.Count; i++)
		{
			var t = _tramosReja[i];
			if (t.Destruida) continue;
			float dSq = t.Centro.DistanceSquaredTo(centro);
			if (dSq > rSq) continue;

			float d = Mathf.Sqrt(dSq);
			float factor = Mathf.Clamp(1.0f - (d / rEfectivo) * 0.75f, 0.22f, 1.0f);
			Vector3 dir = (t.Centro - centro);
			dir.Y = 0.35f;
			dir = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Up;
			if (DanarTramoReja(i, danoMax * factor, dir * Mathf.Clamp(fuerzaImpulso * 0.45f, 5.0f, 16.0f), gestor))
			{
				derribadas++;
			}
		}
		return derribadas;
	}

	/// <summary>
	/// Derriba tramos de reja perimetral y mobiliario del parque (bancas, sombrillas, farolas)
	/// al paso de un vehículo de misión o minitanque a toda velocidad.
	/// </summary>
	public int DestruirObstaculosEnRuta(Vector3 pos, Vector3 dir, float radio = 6.0f)
	{
		int total = 0;
		Vector3 dirN = new Vector3(dir.X, 0.0f, dir.Z);
		if (dirN.LengthSquared() < 0.01f) dirN = Vector3.Forward;
		dirN = dirN.Normalized();
		Vector3 imp = dirN * 15.0f + Vector3.Up * 3.2f;
		float rSq = radio * radio;
		var g = _mundo?.Gestor;

		for (int i = 0; i < _tramosReja.Count; i++)
		{
			var t = _tramosReja[i];
			if (t.Destruida) continue;
			float dx = t.Centro.X - pos.X;
			float dz = t.Centro.Z - pos.Z;
			if (dx * dx + dz * dz <= rSq)
			{
				DestruirTramoReja(t, imp, g);
				total++;
			}
		}
		for (int i = 0; i < _mobiliario.Count; i++)
		{
			var m = _mobiliario[i];
			if (m.Destruido) continue;
			float dx = m.Centro.X - pos.X;
			float dz = m.Centro.Z - pos.Z;
			if (dx * dx + dz * dz <= rSq)
			{
				DestruirMobiliario(m, imp, g);
				total++;
			}
		}
		return total;
	}

	private void DestruirTramoReja(TramoRejaEstado t, Vector3 impulso, GestorDestruccion gestor)
	{
		t.Destruida = true;
		// IMPORTANTE: mantener Origin en el sitio original (escala 0) para jamás deformar el AABB del MultiMesh!
		var tfOculto = new Transform3D(Basis.FromScale(Vector3.Zero), t.TfReja.Origin);
		if (!t.EsMuroEstadio)
		{
			if (_mmRejaMetal != null) _mmRejaMetal.SetInstanceTransform(t.IndiceMm, tfOculto);
			if (_mmRejaPostes != null) _mmRejaPostes.SetInstanceTransform(t.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), t.TfZocalo.Origin));
			if (_mmRejaZocalo != null)
			{
				// Dejar el zócalo partido/rebajado al ras del suelo para permitir el paso limpio de carros y tanques
				var tfRoto = new Transform3D(t.TfZocalo.Basis.Scaled(new Vector3(1.0f, 0.22f, 0.90f)), t.TfZocalo.Origin - new Vector3(0.0f, 0.24f, 0.0f));
				_mmRejaZocalo.SetInstanceTransform(t.IndiceMm, tfRoto);
			}
		}
		else
		{
			if (_mmMuroEstadioCornisa != null) _mmMuroEstadioCornisa.SetInstanceTransform(t.IndiceMm, tfOculto);
			if (_mmMuroEstadioPilar != null) _mmMuroEstadioPilar.SetInstanceTransform(t.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), t.TfZocalo.Origin));
			if (_mmMuroEstadioCuerpo != null)
			{
				// Dejar escombro de base bajo al ras del piso para paso libre de tanques y autos
				var tfBaseRota = new Transform3D(t.TfZocalo.Basis.Scaled(new Vector3(1.0f, 0.08f, 0.92f)), t.TfZocalo.Origin - new Vector3(0.0f, 1.24f, 0.0f));
				_mmMuroEstadioCuerpo.SetInstanceTransform(t.IndiceMm, tfBaseRota);
			}
		}
		if (t.ColliderBody != null && IsInstanceValid(t.ColliderBody))
		{
			t.ColliderBody.QueueFree();
			t.ColliderBody = null;
		}

		gestor?.Audio?.ReproducirImpacto();
		gestor?.CrearPuffVfx(t.Centro, Vector3.Up * 2.2f, 0.48f, 1.65f, 0.55f, new Color(0.70f, 0.67f, 0.60f, 0.85f), false);

		// Panel derribado con física real (vuela/cae en la dirección del choque o explosión y se limpia solo en 8.5s)
		Vector3 tamEsc = t.EsMuroEstadio ? new Vector3(0.36f, 2.15f, 4.0f) : new Vector3(0.09f, 1.44f, 3.85f);
		var escombro = new RigidBody3D
		{
			Name = t.EsMuroEstadio ? $"EscombroMuroEstadio_{t.Indice}" : $"EscombroReja_{t.Indice}",
			Mass = t.EsMuroEstadio ? 88.0f : 42.0f,
			Transform = t.EsMuroEstadio ? t.TfZocalo : t.TfReja,
			CollisionLayer = 0,
			CollisionMask = 1
		};
		escombro.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tamEsc },
			MaterialOverride = t.EsMuroEstadio ? _matMuroEstadioEscombro : _matRejaEscombro
		});
		escombro.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamEsc * 0.94f } });
		AddChild(escombro);

		Vector3 velImp = impulso.LengthSquared() > 0.2f ? impulso : new Vector3(t.NormalXZ.X, 0.35f, t.NormalXZ.Y) * 8.0f;
		escombro.ApplyCentralImpulse((velImp.Normalized() * Mathf.Clamp(velImp.Length(), 6.5f, 18.0f) + Vector3.Up * 3.4f) * escombro.Mass * 0.42f);
		escombro.ApplyTorqueImpulse(new Vector3(18.0f, 22.0f, -15.0f));

		GetTree().CreateTimer(8.5).Timeout += () =>
		{
			if (IsInstanceValid(escombro)) escombro.QueueFree();
		};
	}

	private void VerificarChoquesVehiculosContraReja()
	{
		if (_tramosReja.Count == 0 || _mundo == null) return;

		// 1) Tanques T-72 / MBT aplastan secciones de reja y mobiliario incluso a baja velocidad
		var tanques = _mundo.ObtenerTanques();
		if (tanques != null)
		{
			for (int k = 0; k < tanques.Count; k++)
			{
				var tq = tanques[k];
				if (tq == null || !IsInstanceValid(tq) || tq.Destruido) continue;
				Vector3 vel = tq.Velocity;
				float spd = new Vector2(vel.X, vel.Z).Length();
				if (spd < 0.45f) continue;
				ImpactarRejaConVehiculo(tq.GlobalPosition, vel, radioImpacto: 4.1f, dano: 130.0f);
				AplastarMobiliarioPorTanque(tq.GlobalPosition, spd > 0.1f ? (vel / spd) : -tq.GlobalTransform.Basis.Z, 4.1f, _mundo?.Gestor);
			}
		}

		// 2) Autos, camiones y Autobús SECTOR ZERO embisten y rompen secciones de reja y mobiliario al chocar
		var vehs = _mundo.Vehiculos?.ObtenerVehiculosActivos();
		if (vehs != null)
		{
			for (int k = 0; k < vehs.Count; k++)
			{
				var v = vehs[k];
				if (v == null || !IsInstanceValid(v) || v.Destruido || v.Freeze) continue;
				if (v.EsDeTraficoNpc && !v.OcupadoPorJugador) continue;
				Vector3 vel = v.LinearVelocity;
				float spd = new Vector2(vel.X, vel.Z).Length();
				if (spd < 2.6f) continue;
				float radioV = v.EsAutobus ? 4.4f : 3.1f;
				float danoV = v.EsAutobus ? 120.0f : (spd >= 6.5f ? 95.0f : 55.0f);
				ImpactarRejaConVehiculo(v.GlobalPosition, vel, radioV, danoV);
				ImpactarMobiliarioConVehiculo(v.GlobalPosition, vel, radioV, danoV);
			}
		}

		// 3) Moto Urbana a alta velocidad
		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			for (int k = 0; k < motos.Count; k++)
			{
				var m = motos[k];
				if (m == null || !IsInstanceValid(m) || m.Destruida) continue;
				Vector3 vel = m.Velocity;
				float spd = new Vector2(vel.X, vel.Z).Length();
				if (spd < 8.5f) continue;
				ImpactarRejaConVehiculo(m.GlobalPosition, vel, radioImpacto: 2.3f, dano: 50.0f);
				ImpactarMobiliarioConVehiculo(m.GlobalPosition, vel, radioImpacto: 2.2f, dano: 48.0f);
			}
		}
	}

	private void ImpactarRejaConVehiculo(Vector3 posVeh, Vector3 velVeh, float radioImpacto, float dano)
	{
		// Filtro rápido por bounding box combinado del Parque Santos Michelena + Complejo de Estadios
		if (posVeh.X < 165.0f || posVeh.X > 925.0f || posVeh.Z < -320.0f || posVeh.Z > 505.0f) return;

		float rSq = radioImpacto * radioImpacto;
		for (int i = 0; i < _tramosReja.Count; i++)
		{
			var tr = _tramosReja[i];
			if (tr.Destruida) continue;
			float dx = posVeh.X - tr.Centro.X;
			float dz = posVeh.Z - tr.Centro.Z;
			if (dx * dx + dz * dz <= rSq)
			{
				DanarTramoReja(i, dano, velVeh * 1.15f, _mundo?.Gestor);
			}
		}
	}

	private void ConstruirGaritaRamonNarvaez(Vector2 posXZ, Vector2 dirCalle)
	{
		float yaw = Mathf.Atan2(dirCalle.X, dirCalle.Y);
		float y = _mundo.ObtenerAlturaSuelo(posXZ.X, posXZ.Y);
		_posGarita = new Vector3(posXZ.X, y, posXZ.Y);

		var garitaNode = new StaticBody3D
		{
			Name = "Garita_RamonNarvaez",
			Position = _posGarita,
			Rotation = new Vector3(0.0f, yaw, 0.0f)
		};
		_nodoBase.AddChild(garitaNode);

		var matPared = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.89f, 0.85f), Roughness = 0.82f };
		var matTecho = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.36f, 0.22f), Roughness = 0.65f };
		var matVentana = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.26f, 0.34f), Metallic = 0.4f, Roughness = 0.22f };
		var matBarrera = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.72f, 0.10f), Roughness = 0.45f };

		Vector3 offsetCaseta = new Vector3(0.0f, 0.0f, -4.4f);
		garitaNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.8f, 2.5f, 2.8f) }, MaterialOverride = matPared, Position = offsetCaseta + new Vector3(0.0f, 1.25f, 0.0f) });
		garitaNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.4f, 0.24f, 3.4f) }, MaterialOverride = matTecho, Position = offsetCaseta + new Vector3(0.0f, 2.62f, 0.0f) });
		garitaNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.9f, 0.85f, 1.8f) }, MaterialOverride = matVentana, Position = offsetCaseta + new Vector3(0.0f, 1.55f, 0.0f) });
		garitaNode.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2.9f, 2.7f, 2.9f) }, Position = offsetCaseta + new Vector3(0.0f, 1.35f, 0.0f) });

		garitaNode.AddChild(new Label3D
		{
			Text = "PARQUE SANTOS MICHELENA",
			FontSize = 36,
			OutlineSize = 8,
			Modulate = new Color(0.95f, 0.96f, 0.90f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
			Position = offsetCaseta + new Vector3(+1.48f, 2.95f, 0.0f),
			Rotation = new Vector3(0.0f, +Mathf.Pi * 0.5f, 0.0f)
		});

		_pivoteBarreraGarita = new Node3D
		{
			Name = "BarreraGarita_Pivote",
			Position = offsetCaseta + new Vector3(0.2f, 1.05f, 1.65f)
		};
		garitaNode.AddChild(_pivoteBarreraGarita);
		_pivoteBarreraGarita.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 5.2f) },
			MaterialOverride = matBarrera,
			Position = new Vector3(0.0f, 0.0f, 2.6f)
		});
	}

	private void ConstruirPortonBusesDavidConcepcion(Vector2 posXZ, Vector2 dirCalle)
	{
		float yaw = Mathf.Atan2(dirCalle.X, dirCalle.Y);
		float y = _mundo.ObtenerAlturaSuelo(posXZ.X, posXZ.Y);
		_posPortonBuses = new Vector3(posXZ.X, y, posXZ.Y);

		var gateRoot = new StaticBody3D
		{
			Name = "PortonBuses_DavidConcepcion",
			Position = _posPortonBuses,
			Rotation = new Vector3(0.0f, yaw, 0.0f)
		};
		_nodoBase.AddChild(gateRoot);

		var matPilar = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.74f, 0.69f), Roughness = 0.85f };
		var matReja = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.34f, 0.18f), Metallic = 0.55f, Roughness = 0.45f };

		foreach (float zSide in new[] { -4.35f, 4.35f })
		{
			gateRoot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.70f, 3.6f, 0.70f) }, MaterialOverride = matPilar, Position = new Vector3(0.0f, 1.8f, zSide) });
			gateRoot.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.75f, 3.6f, 0.75f) }, Position = new Vector3(0.0f, 1.8f, zSide) });
		}
		gateRoot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.45f, 0.35f, 9.2f) }, MaterialOverride = matReja, Position = new Vector3(0.0f, 4.45f, 0.0f) });
		gateRoot.AddChild(new Label3D
		{
			Text = "ACCESO AUTOBUSES · PARQUE SANTOS MICHELENA",
			FontSize = 34,
			OutlineSize = 8,
			Modulate = new Color(0.95f, 0.96f, 0.92f),
			Position = new Vector3(+0.30f, 4.85f, 0.0f),
			Rotation = new Vector3(0.0f, +Mathf.Pi * 0.5f, 0.0f)
		});

		_pivotePortonIzq = CrearHojaPorton("HojaPortonIzq", gateRoot, new Vector3(0.0f, 0.0f, -4.05f), +2.0f, matReja);
		_pivotePortonDer = CrearHojaPorton("HojaPortonDer", gateRoot, new Vector3(0.0f, 0.0f, +4.05f), -2.0f, matReja);
	}

	private static Node3D CrearHojaPorton(string nombre, Node3D parent, Vector3 pivotPos, float halfDirZ, Material mat)
	{
		var pivote = new Node3D { Name = nombre, Position = pivotPos };
		parent.AddChild(pivote);

		var body = new StaticBody3D();
		pivote.AddChild(body);
		body.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.10f, 2.55f, 3.92f) },
			MaterialOverride = mat,
			Position = new Vector3(0.0f, 1.32f, halfDirZ)
		});
		body.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.16f, 3.85f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.92f, 0.88f), Roughness = 0.5f },
			Position = new Vector3(0.0f, 1.35f, halfDirZ)
		});
		body.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(0.24f, 2.6f, 3.92f) },
			Position = new Vector3(0.0f, 1.32f, halfDirZ)
		});
		return pivote;
	}

	// -------------------------------------------------------------------------
	// 4. MOBILIARIO DE PARQUE 100% DESTRUCTIBLE (SOMBRILLAS/QUIOSCOS, POSTES/FAROLAS Y BANCAS)
	// -------------------------------------------------------------------------
	private void ConstruirMobiliarioParqueMultiMesh()
	{
		_mobiliario.Clear();
		var bancas = new List<Transform3D>();
		var quioscos = new List<Transform3D>();
		var quioscosPostes = new List<Transform3D>();
		var farolas = new List<Transform3D>();
		var farolasBulbos = new List<Transform3D>();

		var contCol = new Node3D { Name = "Colisiones_MobiliarioParque" };
		_nodoBase.AddChild(contCol);

		Vector2[] coordsBancas =
		{
			XzGps(10.26145, -67.61522), XzGps(10.26130, -67.61495), XzGps(10.26085, -67.61510),
			XzGps(10.26055, -67.61550), XzGps(10.25985, -67.61565), XzGps(10.25940, -67.61585),
			XzGps(10.25885, -67.61592), XzGps(10.25852, -67.61610), XzGps(10.25800, -67.61632),
			XzGps(10.25765, -67.61645), XzGps(10.25725, -67.61655), XzGps(10.25970, -67.61460),
			XzGps(10.26030, -67.61425), XzGps(10.26115, -67.61395), XzGps(10.26145, -67.61345)
		};
		for (int i = 0; i < coordsBancas.Length; i++)
		{
			Vector2 p = coordsBancas[i];
			float y = _mundo.ObtenerAlturaSuelo(p.X, p.Y);
			Basis b = Basis.FromEuler(new Vector3(0.0f, 0.25f * i, 0.0f));
			var tfB = new Transform3D(b, new Vector3(p.X, y + 0.24f, p.Y));
			int mmIdx = bancas.Count;
			bancas.Add(tfB);

			int id = _mobiliario.Count;
			var body = new StaticBody3D { Name = $"MobParque_Banca_{id}", Transform = tfB };
			body.SetMeta("is_mobiliario_parque", true);
			body.SetMeta("mob_parque_idx", id);
			body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.82f, 0.54f, 0.62f) } });
			contCol.AddChild(body);
			_mobiliario.Add(new MobiliarioParqueEstado
			{
				Id = id,
				Tipo = TipoMobiliarioParque.Banca,
				IndiceMm = mmIdx,
				Centro = tfB.Origin,
				Vida = 35.0f,
				ColliderBody = body,
				TfPrincipal = tfB
			});
		}

		void RegistrarFarola(float fx, float fz)
		{
			float fy = _mundo.ObtenerAlturaSuelo(fx, fz);
			var tfF = new Transform3D(Basis.Identity, new Vector3(fx, fy + 2.4f, fz));
			var tfBulbo = new Transform3D(Basis.Identity, new Vector3(fx, fy + 4.86f, fz));
			int mmIdx = farolas.Count;
			farolas.Add(tfF);
			farolasBulbos.Add(tfBulbo);

			int id = _mobiliario.Count;
			var body = new StaticBody3D { Name = $"MobParque_Farola_{id}", Transform = tfF };
			body.SetMeta("is_mobiliario_parque", true);
			body.SetMeta("mob_parque_idx", id);
			body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.16f, Height = 4.8f } });
			contCol.AddChild(body);
			_mobiliario.Add(new MobiliarioParqueEstado
			{
				Id = id,
				Tipo = TipoMobiliarioParque.Farola,
				IndiceMm = mmIdx,
				Centro = tfF.Origin,
				Vida = 40.0f,
				ColliderBody = body,
				TfPrincipal = tfF,
				TfSecundario = tfBulbo
			});
		}

		Vector2[] coordsQuioscos =
		{
			XzGps(10.26065, -67.61445),
			XzGps(10.25965, -67.61435),
			XzGps(10.25865, -67.61475),
			XzGps(10.25825, -67.61515),
			XzGps(10.25995, -67.61580),
			XzGps(10.26105, -67.61430),
		};
		foreach (var q in coordsQuioscos)
		{
			float y = _mundo.ObtenerAlturaSuelo(q.X, q.Y);
			var tfTechoQ = new Transform3D(Basis.Identity, new Vector3(q.X, y + 2.55f, q.Y));
			var tfPosteQ = new Transform3D(Basis.Identity, new Vector3(q.X, y + 1.20f, q.Y));
			int mmIdx = quioscos.Count;
			quioscos.Add(tfTechoQ);
			quioscosPostes.Add(tfPosteQ);

			int id = _mobiliario.Count;
			var body = new StaticBody3D { Name = $"MobParque_Sombrilla_{id}", Position = new Vector3(q.X, y, q.Y) };
			body.SetMeta("is_mobiliario_parque", true);
			body.SetMeta("mob_parque_idx", id);
			body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.28f, Height = 2.5f }, Position = new Vector3(0.0f, 1.20f, 0.0f) });
			body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 2.55f, Height = 0.90f }, Position = new Vector3(0.0f, 2.55f, 0.0f) });
			contCol.AddChild(body);
			_mobiliario.Add(new MobiliarioParqueEstado
			{
				Id = id,
				Tipo = TipoMobiliarioParque.Sombrilla,
				IndiceMm = mmIdx,
				Centro = new Vector3(q.X, y + 1.65f, q.Y),
				Vida = 50.0f,
				ColliderBody = body,
				TfPrincipal = tfTechoQ,
				TfSecundario = tfPosteQ
			});

			RegistrarFarola(q.X + 3.2f, q.Y + 1.8f);
		}
		foreach (var fb in coordsBancas)
		{
			RegistrarFarola(fb.X + 1.5f, fb.Y - 1.5f);
		}

		_matBanca = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.36f, 0.22f), Roughness = 0.85f };
		_matQuioscoTecho = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.32f, 0.18f), Roughness = 0.80f };
		_matQuioscoPoste = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.31f, 0.19f), Roughness = 0.88f };
		_matFarolaPoste = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.22f, 0.20f), Metallic = 0.5f, Roughness = 0.55f };
		var matFarolaBulbo = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.95f, 0.78f), EmissionEnabled = true, Emission = new Color(1.0f, 0.88f, 0.55f), EmissionEnergyMultiplier = 1.6f, Roughness = 0.25f };

		_mmBancas = AgregarMultiMesh(_nodoLodFino, "Parque_Bancas_MM", new BoxMesh { Size = new Vector3(1.8f, 0.48f, 0.58f) }, _matBanca, bancas);
		_mmQuioscosTecho = AgregarMultiMesh(_nodoLodFino, "Parque_Quioscos_MM", new CylinderMesh { TopRadius = 0.3f, BottomRadius = 2.65f, Height = 0.95f, RadialSegments = 6 }, _matQuioscoTecho, quioscos);
		_mmQuioscosPoste = AgregarMultiMesh(_nodoLodFino, "Parque_QuioscosPostes_MM", new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.26f, Height = 2.4f, RadialSegments = 8 }, _matQuioscoPoste, quioscosPostes);
		_mmFarolasPoste = AgregarMultiMesh(_nodoLodFino, "Parque_Farolas_MM", new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.13f, Height = 4.8f, RadialSegments = 6 }, _matFarolaPoste, farolas);
		_mmFarolasBulbo = AgregarMultiMesh(_nodoLodFino, "Parque_FarolasBulbos_MM", new SphereMesh { Radius = 0.20f, RadialSegments = 8, Rings = 6 }, matFarolaBulbo, farolasBulbos);
	}

	private static MultiMesh AgregarMultiMesh(Node3D parent, string nombre, Mesh mesh, Material mat, List<Transform3D> items)
	{
		if (items.Count == 0) return null;
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = items.Count, Mesh = mesh };
		for (int i = 0; i < items.Count; i++) mm.SetInstanceTransform(i, items[i]);
		parent.AddChild(new MultiMeshInstance3D { Name = nombre, Multimesh = mm, MaterialOverride = mat });
		return mm;
	}

	// -------------------------------------------------------------------------
	// 4B. DESTRUCCIÓN DE SOMBRILLAS, FAROLAS/POSTES Y BANCAS DEL PARQUE + AGUA CANAL
	// -------------------------------------------------------------------------
	public bool DanarMobiliarioPorCollider(Node collider, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (collider == null || !collider.HasMeta("mob_parque_idx")) return false;
		int idx = (int)collider.GetMeta("mob_parque_idx");
		return DanarMobiliario(idx, dano, dirImpulso, gestor);
	}

	public bool DanarMobiliarioEnPunto(Vector3 punto, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		int mejorIdx = -1;
		float mejorSq = 3.2f * 3.2f;
		for (int i = 0; i < _mobiliario.Count; i++)
		{
			var m = _mobiliario[i];
			if (m.Destruido) continue;
			float dx = punto.X - m.Centro.X;
			float dz = punto.Z - m.Centro.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < mejorSq && Mathf.Abs(punto.Y - m.Centro.Y) <= 4.0f)
			{
				mejorSq = dSq;
				mejorIdx = i;
			}
		}
		return mejorIdx >= 0 && DanarMobiliario(mejorIdx, dano, dirImpulso, gestor);
	}

	private bool DanarMobiliario(int idx, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (idx < 0 || idx >= _mobiliario.Count) return false;
		var m = _mobiliario[idx];
		if (m.Destruido) return false;

		m.Vida -= dano;
		var g = gestor ?? _mundo?.Gestor;
		Color colChispa = m.Tipo == TipoMobiliarioParque.Farola
			? new Color(1.0f, 0.90f, 0.35f, 0.95f)
			: new Color(0.86f, 0.56f, 0.32f, 0.88f);
		Vector3 dirN = dirImpulso.LengthSquared() > 0.01f ? dirImpulso.Normalized() : Vector3.Up;
		g?.CrearPuffVfx(m.Centro, Vector3.Up * 1.4f + dirN * 1.6f, 0.24f, 0.95f, 0.34f, colChispa, m.Tipo == TipoMobiliarioParque.Farola);

		if (m.Vida <= 0.0f)
		{
			DestruirMobiliario(m, dirImpulso, g);
			return true;
		}
		return false;
	}

	public int AplicarExplosionAMobiliario(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor = null)
	{
		if (_mobiliario.Count == 0) return 0;
		float rEfectivo = radio + 3.2f;
		float rSq = rEfectivo * rEfectivo;
		int destruidos = 0;

		for (int i = 0; i < _mobiliario.Count; i++)
		{
			var m = _mobiliario[i];
			if (m.Destruido) continue;
			float dSq = m.Centro.DistanceSquaredTo(centro);
			if (dSq > rSq) continue;

			float d = Mathf.Sqrt(dSq);
			float factor = Mathf.Clamp(1.0f - (d / rEfectivo) * 0.65f, 0.35f, 1.0f);
			Vector3 dir = m.Centro - centro;
			dir.Y = 0.42f;
			dir = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Up;
			if (DanarMobiliario(i, danoMax * factor, dir * Mathf.Clamp(fuerzaImpulso * 0.55f, 6.0f, 20.0f), gestor))
			{
				destruidos++;
			}
		}
		return destruidos;
	}

	public bool AplastarMobiliarioPorTanque(Vector3 centroCasco, Vector3 dirMov, float radioXZ, GestorDestruccion gestor = null)
	{
		if (_mobiliario.Count == 0) return false;
		bool aplasto = false;
		Vector3 focoDelante = centroCasco + dirMov * 2.2f;
		float rSqCasco = (radioXZ + 0.6f) * (radioXZ + 0.6f);
		float rSqFrente = (radioXZ + 1.15f) * (radioXZ + 1.15f);

		for (int i = 0; i < _mobiliario.Count; i++)
		{
			var m = _mobiliario[i];
			if (m.Destruido) continue;
			float dx1 = m.Centro.X - centroCasco.X, dz1 = m.Centro.Z - centroCasco.Z;
			float dx2 = m.Centro.X - focoDelante.X, dz2 = m.Centro.Z - focoDelante.Z;
			float extraR = m.Tipo == TipoMobiliarioParque.Sombrilla ? 1.4f : 0.0f;
			float r1 = rSqCasco + extraR * extraR;
			float r2 = rSqFrente + extraR * extraR;
			if ((dx1 * dx1 + dz1 * dz1 <= r1 || dx2 * dx2 + dz2 * dz2 <= r2) && Mathf.Abs(m.Centro.Y - centroCasco.Y) <= 5.0f)
			{
				DestruirMobiliario(m, dirMov * 13.0f + Vector3.Up * 3.0f, gestor ?? _mundo?.Gestor);
				aplasto = true;
			}
		}
		return aplasto;
	}

	private void ImpactarMobiliarioConVehiculo(Vector3 posVeh, Vector3 velVeh, float radioImpacto, float dano)
	{
		float rSq = radioImpacto * radioImpacto;
		for (int i = 0; i < _mobiliario.Count; i++)
		{
			var m = _mobiliario[i];
			if (m.Destruido) continue;
			float dx = m.Centro.X - posVeh.X;
			float dz = m.Centro.Z - posVeh.Z;
			float extra = m.Tipo == TipoMobiliarioParque.Sombrilla ? 0.9f : 0.0f;
			if (dx * dx + dz * dz <= (radioImpacto + extra) * (radioImpacto + extra) && Mathf.Abs(m.Centro.Y - posVeh.Y) <= 4.2f)
			{
				DanarMobiliario(i, dano, velVeh, _mundo?.Gestor);
			}
		}
	}

	private void DestruirMobiliario(MobiliarioParqueEstado m, Vector3 impulso, GestorDestruccion gestor)
	{
		if (m.Destruido) return;
		m.Destruido = true;

		if (m.ColliderBody != null && IsInstanceValid(m.ColliderBody))
		{
			foreach (var child in m.ColliderBody.GetChildren())
			{
				if (child is CollisionShape3D cs) cs.Disabled = true;
			}
			m.ColliderBody.QueueFree();
			m.ColliderBody = null;
		}

		// Mantener Origin original con escala 0 para jamás deformar el AABB del MultiMesh
		if (m.Tipo == TipoMobiliarioParque.Banca)
		{
			_mmBancas?.SetInstanceTransform(m.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), m.TfPrincipal.Origin));
		}
		else if (m.Tipo == TipoMobiliarioParque.Sombrilla)
		{
			_mmQuioscosTecho?.SetInstanceTransform(m.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), m.TfPrincipal.Origin));
			_mmQuioscosPoste?.SetInstanceTransform(m.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), m.TfSecundario.Origin));
		}
		else if (m.Tipo == TipoMobiliarioParque.Farola)
		{
			_mmFarolasPoste?.SetInstanceTransform(m.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), m.TfPrincipal.Origin));
			_mmFarolasBulbo?.SetInstanceTransform(m.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), m.TfSecundario.Origin));
		}

		gestor?.Audio?.ReproducirImpacto();
		Vector3 dirImp = impulso.LengthSquared() > 0.1f ? impulso.Normalized() : new Vector3((float)GD.RandRange(-1.0, 1.0), 0.35f, (float)GD.RandRange(-1.0, 1.0)).Normalized();
		float magImp = Mathf.Clamp(impulso.Length(), 7.0f, 18.0f);

		if (m.Tipo == TipoMobiliarioParque.Farola)
		{
			gestor?.Audio?.ReproducirChispaElectrica(m.TfSecundario.Origin);
			gestor?.CrearPuffVfx(m.TfSecundario.Origin, Vector3.Up * 1.6f, 0.28f, 1.35f, 0.38f, new Color(0.65f, 0.90f, 1.0f, 0.96f), true);
			gestor?.CrearEscombrosPoste(m.Centro);
			SpawnearEscombroFisico(
				$"EscombroFarola_{m.Id}",
				m.TfPrincipal,
				new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.13f, Height = 4.6f, RadialSegments = 6 },
				new CylinderShape3D { Radius = 0.14f, Height = 4.4f },
				_matFarolaPoste, 28.0f, dirImp * magImp + Vector3.Up * 2.6f, new Vector3(22.0f, 10.0f, -18.0f));
		}
		else if (m.Tipo == TipoMobiliarioParque.Sombrilla)
		{
			gestor?.CrearPuffVfx(m.Centro, Vector3.Up * 2.2f, 0.45f, 1.85f, 0.55f, new Color(0.84f, 0.46f, 0.24f, 0.88f), false);
			gestor?.CrearEscombrosPoste(m.Centro);
			SpawnearEscombroFisico(
				$"EscombroSombrillaTecho_{m.Id}",
				m.TfPrincipal,
				new CylinderMesh { TopRadius = 0.3f, BottomRadius = 2.65f, Height = 0.95f, RadialSegments = 6 },
				new CylinderShape3D { Radius = 2.1f, Height = 0.75f },
				_matQuioscoTecho, 34.0f, dirImp * (magImp * 0.95f) + Vector3.Up * 4.4f, new Vector3(14.0f, 26.0f, -12.0f));
			SpawnearEscombroFisico(
				$"EscombroSombrillaPoste_{m.Id}",
				m.TfSecundario,
				new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.26f, Height = 2.3f, RadialSegments = 8 },
				new CylinderShape3D { Radius = 0.24f, Height = 2.2f },
				_matQuioscoPoste, 22.0f, dirImp * magImp + Vector3.Up * 2.2f, new Vector3(-16.0f, 8.0f, 20.0f));
		}
		else
		{
			gestor?.CrearPuffVfx(m.Centro, Vector3.Up * 1.4f, 0.32f, 1.15f, 0.42f, new Color(0.66f, 0.46f, 0.28f, 0.85f), false);
			SpawnearEscombroFisico(
				$"EscombroBanca_{m.Id}",
				m.TfPrincipal,
				new BoxMesh { Size = new Vector3(1.8f, 0.48f, 0.58f) },
				new BoxShape3D { Size = new Vector3(1.7f, 0.44f, 0.54f) },
				_matBanca, 24.0f, dirImp * magImp + Vector3.Up * 3.0f, new Vector3(12.0f, 16.0f, -14.0f));
		}
	}

	private void SpawnearEscombroFisico(string nombre, Transform3D tf, Mesh mesh, Shape3D shape, Material mat, float masa, Vector3 velImp, Vector3 torque)
	{
		var rb = new RigidBody3D
		{
			Name = nombre,
			Mass = masa,
			Transform = tf,
			CollisionLayer = 0,
			CollisionMask = 1
		};
		rb.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat });
		rb.AddChild(new CollisionShape3D { Shape = shape });
		AddChild(rb);
		rb.ApplyCentralImpulse(velImp * masa * 0.45f);
		rb.ApplyTorqueImpulse(torque);
		GetTree().CreateTimer(8.5).Timeout += () =>
		{
			if (IsInstanceValid(rb)) rb.QueueFree();
		};
	}

	/// <summary>
	/// Devuelve true si la posición mundial está sobre el cauce con agua del Canal Río Güey.
	/// Ultra rápido (lista pequeña de ~40 segmentos 2D) para activar salpicaduras de agua en moto, carros y tanque.
	/// </summary>
	public bool EstaEnAguaCanal(Vector3 pos, out float yAgua)
	{
		yAgua = pos.Y;
		if (_segmentosAguaCanal.Count == 0) return false;
		Vector2 p = new Vector2(pos.X, pos.Z);
		for (int i = 0; i < _segmentosAguaCanal.Count; i++)
		{
			var seg = _segmentosAguaCanal[i];
			Vector2 ab = seg.B - seg.A;
			float lenSq = ab.LengthSquared();
			if (lenSq < 0.001f) continue;
			float t = Mathf.Clamp((p - seg.A).Dot(ab) / lenSq, 0.0f, 1.0f);
			Vector2 proj = seg.A + ab * t;
			float dSq = p.DistanceSquaredTo(proj);
			if (dSq <= seg.MitadAncho * seg.MitadAncho)
			{
				float yW = Mathf.Lerp(seg.YA, seg.YB, t);
				if (Mathf.Abs(pos.Y - yW) <= 1.15f)
				{
					yAgua = yW;
					return true;
				}
			}
		}
		return false;
	}

	private void PoblarPuntosPaseoParque()
	{
		_puntosPaseoParque.Add(PosEnSuelo(10.26110, -67.61545, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.26145, -67.61482, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.26025, -67.61528, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.25915, -67.61575, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.25825, -67.61605, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.25735, -67.61645, 0.2f));
		_puntosPaseoParque.Add(PosEnSuelo(10.26155, -67.61355, 0.2f));
	}

	// -------------------------------------------------------------------------
	// 5. UPDATE LIGERO: PUERTAS + EMBESTIDAS DE REJA + LOD + CIVILES
	// -------------------------------------------------------------------------
	public override void _Process(double delta)
	{
		float dt = (float)delta;
		bool teclaEActual = Input.IsKeyPressed(Key.E);
		bool pulsarE = teclaEActual && !_prevTeclaE;
		_prevTeclaE = teclaEActual;

		if (pulsarE && _jugador != null && IsInstanceValid(_jugador))
		{
			if (_jugador.GlobalPosition.DistanceTo(_posGarita) < 10.5f) _barreraManualAbierta = !_barreraManualAbierta;
			if (_jugador.GlobalPosition.DistanceTo(_posPortonBuses) < 11.5f) _portonManualAbierto = !_portonManualAbierto;
		}

		_acumAcceso += dt;
		if (_acumAcceso >= 0.14f)
		{
			_acumAcceso = 0.0f;
			ActualizarAperturas();
		}
		InterpolarPuertas(dt);

		_acumColisionReja += dt;
		if (_acumColisionReja >= (_esMovil ? 0.14f : 0.06f))
		{
			_acumColisionReja = 0.0f;
			VerificarChoquesVehiculosContraReja();
		}

		_acumLod += dt;
		if (_acumLod >= 0.45f)
		{
			_acumLod = 0.0f;
			ActualizarLodYLlamadaCiviles();
		}
	}

	private void ActualizarAperturas()
	{
		bool abrirGarita = _barreraManualAbierta;
		bool abrirPorton = _portonManualAbierto;

		if (_jugador != null && IsInstanceValid(_jugador) && !_jugador.EstaMuerto)
		{
			float dG = _jugador.GlobalPosition.DistanceTo(_posGarita);
			float dP = _jugador.GlobalPosition.DistanceTo(_posPortonBuses);
			if (dG < (_jugador.EnVehiculo ? 16.0f : 7.0f)) abrirGarita = true;
			if (dP < (_jugador.EnVehiculo ? 18.0f : 8.5f)) abrirPorton = true;
		}

		var vehs = _mundo?.Vehiculos?.ObtenerVehiculosActivos();
		if (vehs != null)
		{
			for (int i = 0; i < vehs.Count; i++)
			{
				var v = vehs[i];
				if (v == null || !IsInstanceValid(v) || v.Destruido) continue;
				if (!abrirGarita && v.GlobalPosition.DistanceTo(_posGarita) < 15.5f) abrirGarita = true;
				if (!abrirPorton && v.GlobalPosition.DistanceTo(_posPortonBuses) < 17.5f) abrirPorton = true;
				if (abrirGarita && abrirPorton) break;
			}
		}

		_targetBarreraAbierta = abrirGarita;
		_targetPortonAbierto = abrirPorton;
	}

	private void InterpolarPuertas(float dt)
	{
		float tG = _targetBarreraAbierta ? 1.32f : 0.0f;
		float tP = _targetPortonAbierto ? 1.58f : 0.0f;
		if (Mathf.Abs(tG - _angBarrera) > 0.004f) _angBarrera = Mathf.Lerp(_angBarrera, tG, Mathf.Clamp(dt * 4.5f, 0.0f, 1.0f));
		if (Mathf.Abs(tP - _angPorton) > 0.004f) _angPorton = Mathf.Lerp(_angPorton, tP, Mathf.Clamp(dt * 3.8f, 0.0f, 1.0f));
		AplicarRotacionPuertas();
	}

	private void AplicarRotacionPuertas()
	{
		if (_pivoteBarreraGarita != null) _pivoteBarreraGarita.Rotation = new Vector3(-_angBarrera, 0.0f, 0.0f);
		if (_pivotePortonIzq != null) _pivotePortonIzq.Rotation = new Vector3(0.0f, -_angPorton, 0.0f);
		if (_pivotePortonDer != null) _pivotePortonDer.Rotation = new Vector3(0.0f, +_angPorton, 0.0f);
	}

	private void ActualizarLodYLlamadaCiviles()
	{
		var cam = GetViewport()?.GetCamera3D();
		Vector3 refPos = cam != null ? cam.GlobalPosition : (_jugador != null && IsInstanceValid(_jugador) ? _jugador.GlobalPosition : Vector3.Zero);
		float maxLod = _esMovil ? 480.0f : 640.0f;
		bool verDetalles = (_jugador != null && _jugador.EnModoGeneral) || refPos.DistanceTo(_centroParque) <= maxLod;
		if (_nodoLodFino != null) _nodoLodFino.Visible = verDetalles;

		_acumCiviles += 0.45f;
		if (_acumCiviles < 4.5f || _mundo?.Ambientacion == null || _puntosPaseoParque.Count < 2) return;
		_acumCiviles = 0.0f;

		if (_jugador == null || !IsInstanceValid(_jugador) || _jugador.GlobalPosition.DistanceTo(_centroParque) > 220.0f) return;

		var lista = _mundo.Ambientacion.ObtenerCivilesPanico();
		int enParque = 0;
		for (int i = 0; i < lista.Count; i++)
		{
			var c = lista[i];
			if (c != null && IsInstanceValid(c) && c.GlobalPosition.DistanceTo(_centroParque) < 175.0f) enParque++;
		}
		int cupo = _esMovil ? 3 : 6;
		if (enParque < cupo)
		{
			int idx = (int)(Time.GetTicksMsec() % (ulong)_puntosPaseoParque.Count);
			int idx2 = (idx + 3) % _puntosPaseoParque.Count;
			_mundo.Ambientacion.SpawnearCivilPanicoEn(
				_puntosPaseoParque[idx],
				_puntosPaseoParque[idx2],
				CivilPanico.ModoComportamientoCivil.CaminandoCalmado,
				34.0f);
		}
	}
}

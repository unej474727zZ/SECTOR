using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema visual monumental Low Poly para la explosión de la Estación de Servicio La Coromoto:
/// - Icosphere facetada (flat shading) generada proceduralmente y cacheada.
/// - Núcleo de choque blanco-amarillo (0.22s) + bolas de fuego escalonadas con gradiente térmico real.
/// - Onda expansiva horizontal de 50m a ras del pavimento con destrucción progresiva por 3 anillos (0-15m / 15-35m / 35-50m).
/// - Escombros cinemáticos parabólicos (0 RigidBody3D -> 0 caída de FPS) que se encogen y limpian en 3.4-5.2s.
/// - Incendio residual realista de 4 minutos (240s): llamas altas de 10-18m + columna de humo negro petrolero
///   de 60-76m visible desde cuadras de distancia y desde la vista Satélite Táctico (220m), en 4 MultiMeshes.
/// - Gancho limpio AplicarAguaOEspuma() listo para futura interacción con helicóptero/camión de bomberos.
/// </summary>
public partial class ExplosionGasolineraVfx : Node3D
{
	private static ArrayMesh _meshIcosphereFlat;
	private static BoxMesh _meshEscombroCaja;
	private static StandardMaterial3D _matFuegoUnshaded;
	private static StandardMaterial3D _matHumoLowPoly;
	private static StandardMaterial3D _matEscombro;

	public Vector3 Epicentro { get; private set; }
	public float DuracionIncendioTotal { get; private set; } = 240.0f; // 4 minutos reales de incendio progresivo
	public float TiempoIncendioRestante { get; private set; } = 240.0f;
	public float FactorExtincionManual { get; private set; } = 1.0f; // 1.0 = fuego pleno, 0.0 = apagado por bomberos
	public bool IncendioActivo => TiempoIncendioRestante > 0.0f && FactorExtincionManual > 0.02f;

	private bool _esMovil;
	private Basis _rotEstacion;
	private readonly List<Vector3> _focosFuego = new();

	// Onda expansiva progresiva por distancia (0 -> 50 m a 55 m/s)
	private float _radioOnda = 0.5f;
	private const float RadioOndaMax = 50.0f;
	private const float VelocidadOnda = 55.0f;
	private bool _ondaActiva = true;
	private bool _zona1Disparada = false;
	private bool _zona2Disparada = false;
	private bool _zona3Disparada = false;
	private Action<int, float> _callbackZonaOnda;

	// Visuales de choque inicial
	private MeshInstance3D _nucleoChoque;
	private StandardMaterial3D _matNucleo;
	private float _edadNucleo = 0.0f;
	private const float DuracionNucleo = 0.22f;

	private MeshInstance3D _anilloSuelo;
	private StandardMaterial3D _matAnillo;
	private MeshInstance3D _discoPolvo;
	private StandardMaterial3D _matDiscoPolvo;
	private OmniLight3D _luzIncendio;
	private float _tiempoTotal = 0.0f;

	// MultiMesh 1: Bolas de fuego de la detonación y cadena de 4 surtidores (pool propio inmune a MaxVfxActivos)
	private sealed class BolaFuegoSlot
	{
		public bool Activa;
		public Vector3 Pos;
		public Vector3 Vel;
		public Vector3 Rot;
		public Vector3 RotVel;
		public float Edad;
		public float Duracion;
		public float EscIni;
		public float EscFin;
		public bool EsPolvoOnda;
	}
	private MultiMesh _mmBolas;
	private BolaFuegoSlot[] _bolas;
	private int _bolaCursor = 0;

	// MultiMesh 2: Escombros cinemáticos parabólicos (cero Jolt RigidBody3D)
	private sealed class EscombroCin
	{
		public bool Activo;
		public Vector3 Pos;
		public Vector3 Vel;
		public Vector3 Rot;
		public Vector3 RotVel;
		public Vector3 Tam;
		public Color Col;
		public float Edad;
		public float Duracion;
		public float SueloY;
		public bool Reboto;
	}
	private MultiMesh _mmEscombros;
	private EscombroCin[] _escombros;
	private int _escombroCursor = 0;

	// MultiMesh 3: Llamas altas persistentes (10 - 18 m en fase máxima)
	private sealed class ParticulaLlama
	{
		public int FocoIdx;
		public Vector3 OffsetBase;
		public float Edad;
		public float Vida;
		public float AlturaMax;
		public float RadioBase;
		public float FaseGiro;
		public float VelGiro;
		public float DerivaX;
		public float DerivaZ;
	}
	private MultiMesh _mmLlamas;
	private ParticulaLlama[] _llamas;

	// MultiMesh 4: Columna gigante de humo negro petrolero (60 - 76 m de altura)
	private sealed class ParticulaHumo
	{
		public int FocoIdx;
		public Vector3 OffsetBase;
		public float Edad;
		public float Vida;
		public float AlturaMax;
		public float RadioIni;
		public float RadioFin;
		public float Fase;
		public float VelGiro;
	}
	private MultiMesh _mmHumo;
	private ParticulaHumo[] _humos;

	private static readonly Transform3D TransformOculto = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.0001f), new Vector3(0.0f, -600.0f, 0.0f));

	private static void AsegurarRecursosCompartidos()
	{
		if (_meshIcosphereFlat != null) return;
		_meshIcosphereFlat = CrearIcosphereFlatShaded(subdiv: 1);
		_meshEscombroCaja = new BoxMesh { Size = Vector3.One };

		_matFuegoUnshaded = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Roughness = 1.0f
		};
		_matHumoLowPoly = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
			Roughness = 0.98f
		};
		_matEscombro = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.72f,
			Metallic = 0.25f
		};
	}

	/// <summary>
	/// Construye una icosphere subdividida con normales planas (flat shading real Low Poly, 80 triángulos).
	/// </summary>
	private static ArrayMesh CrearIcosphereFlatShaded(int subdiv)
	{
		float t = (1.0f + Mathf.Sqrt(5.0f)) * 0.5f;
		var verts = new List<Vector3>
		{
			new Vector3(-1,  t,  0).Normalized(), new Vector3( 1,  t,  0).Normalized(),
			new Vector3(-1, -t,  0).Normalized(), new Vector3( 1, -t,  0).Normalized(),
			new Vector3( 0, -1,  t).Normalized(), new Vector3( 0,  1,  t).Normalized(),
			new Vector3( 0, -1, -t).Normalized(), new Vector3( 0,  1, -t).Normalized(),
			new Vector3( t,  0, -1).Normalized(), new Vector3( t,  0,  1).Normalized(),
			new Vector3(-t,  0, -1).Normalized(), new Vector3(-t,  0,  1).Normalized(),
		};

		var tris = new List<(int a, int b, int c)>
		{
			(0,11,5),(0,5,1),(0,1,7),(0,7,10),(0,10,11),
			(1,5,9),(5,11,4),(11,10,2),(10,7,6),(7,1,8),
			(3,9,4),(3,4,2),(3,2,6),(3,6,8),(3,8,9),
			(4,9,5),(2,4,11),(6,2,10),(8,6,7),(9,8,1)
		};

		for (int s = 0; s < subdiv; s++)
		{
			var next = new List<(int, int, int)>(tris.Count * 4);
			var midCache = new Dictionary<long, int>();
			int Mid(int i1, int i2)
			{
				long key = i1 < i2 ? (((long)i1 << 32) | (uint)i2) : (((long)i2 << 32) | (uint)i1);
				if (midCache.TryGetValue(key, out int idx)) return idx;
				Vector3 m = (verts[i1] + verts[i2]).Normalized();
				idx = verts.Count;
				verts.Add(m);
				midCache[key] = idx;
				return idx;
			}
			foreach (var (a, b, c) in tris)
			{
				int ab = Mid(a, b);
				int bc = Mid(b, c);
				int ca = Mid(c, a);
				next.Add((a, ab, ca));
				next.Add((b, bc, ab));
				next.Add((c, ca, bc));
				next.Add((ab, bc, ca));
			}
			tris = next;
		}

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		foreach (var (a, b, c) in tris)
		{
			Vector3 va = verts[a], vb = verts[b], vc = verts[c];
			Vector3 n = (vc - va).Cross(vb - va).Normalized();
			if (n.Dot(va + vb + vc) < 0.0f) n = -n;
			st.SetNormal(n); st.AddVertex(va);
			st.SetNormal(n); st.AddVertex(vc);
			st.SetNormal(n); st.AddVertex(vb);
		}
		return st.Commit();
	}

	public void Inicializar(
		Vector3 centroEstacion,
		Basis rotEstacion,
		float largo,
		float ancho,
		float alto,
		List<Vector3> posicionesSurtidores,
		Action<int, float> callbackZonaOnda)
	{
		AsegurarRecursosCompartidos();
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		Epicentro = centroEstacion;
		_rotEstacion = rotEstacion;
		_callbackZonaOnda = callbackZonaOnda;
		Name = "ExplosionMonumentalGasolinera";
		GlobalPosition = centroEstacion;

		// Focos del incendio: cisterna central + los 4 surtidores reales
		_focosFuego.Clear();
		_focosFuego.Add(Vector3.Zero);
		if (posicionesSurtidores != null)
		{
			foreach (var sp in posicionesSurtidores)
			{
				_focosFuego.Add(sp - centroEstacion);
			}
		}
		if (_focosFuego.Count < 3)
		{
			_focosFuego.Add(rotEstacion * new Vector3(-largo * 0.24f, 0.0f, 0.0f));
			_focosFuego.Add(rotEstacion * new Vector3(largo * 0.24f, 0.0f, 0.0f));
		}

		ConstruirChoqueYOnda();
		ConstruirMultiMeshes();

		// Erupción inicial colosal de la cisterna subterránea + escombros cinemáticos
		DispararBolaFuegoEn(centroEstacion + Vector3.Up * 1.4f, escala: 1.45f, esCisterna: true);
		LanzarEscombrosCanopy(largo, ancho, alto);
	}

	private void ConstruirChoqueYOnda()
	{
		// 1. Núcleo de choque icosphere blanco-amarillo (0.22s)
		_matNucleo = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.98f, 0.78f, 0.98f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_nucleoChoque = new MeshInstance3D
		{
			Name = "NucleoChoqueIcosphere",
			Mesh = _meshIcosphereFlat,
			Position = Vector3.Up * 2.2f,
			Scale = Vector3.One * 1.8f,
			MaterialOverride = _matNucleo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		AddChild(_nucleoChoque);

		// 2. Toroide Low Poly de onda expansiva a ras del asfalto (expande hasta 50m)
		_matAnillo = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.80f, 0.40f, 0.92f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_anilloSuelo = new MeshInstance3D
		{
			Name = "AnilloOndaExpansiva50m",
			Mesh = new TorusMesh { InnerRadius = 0.84f, OuterRadius = 1.0f, Rings = 28, RingSegments = 6 },
			Position = Vector3.Up * 0.42f,
			Scale = new Vector3(2.0f, 1.4f, 2.0f),
			MaterialOverride = _matAnillo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		AddChild(_anilloSuelo);

		// 3. Falda de polvo a ras de calle que barre toda la intersección
		_matDiscoPolvo = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.84f, 0.74f, 0.58f, 0.44f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_discoPolvo = new MeshInstance3D
		{
			Name = "OndaPolvoPavimento",
			Mesh = new CylinderMesh { TopRadius = 1.0f, BottomRadius = 0.96f, Height = 0.9f, RadialSegments = 20, Rings = 1, CapTop = false, CapBottom = false },
			Position = Vector3.Up * 0.48f,
			Scale = new Vector3(2.0f, 1.0f, 2.0f),
			MaterialOverride = _matDiscoPolvo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		AddChild(_discoPolvo);

		// 4. Luz naranja intensa del impacto y del incendio persistente
		_luzIncendio = new OmniLight3D
		{
			Name = "LuzIncendioGasolinera",
			Position = Vector3.Up * 6.5f,
			LightColor = new Color(1.0f, 0.48f, 0.10f),
			LightEnergy = 24.0f,
			OmniRange = 88.0f,
			OmniAttenuation = 1.15f,
			ShadowEnabled = false
		};
		AddChild(_luzIncendio);
	}

	private void ConstruirMultiMeshes()
	{
		// A. Pool propio de bolas de fuego facetadas en cadena (1 draw call)
		int maxBolas = _esMovil ? 42 : 76;
		_bolas = new BolaFuegoSlot[maxBolas];
		_mmBolas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = _meshIcosphereFlat,
			InstanceCount = maxBolas
		};
		for (int i = 0; i < maxBolas; i++)
		{
			_bolas[i] = new BolaFuegoSlot();
			_mmBolas.SetInstanceTransform(i, TransformOculto);
			_mmBolas.SetInstanceColor(i, Colors.Black);
		}
		AddChild(new MultiMeshInstance3D
		{
			Name = "MM_BolasFuegoFacetadas",
			Multimesh = _mmBolas,
			MaterialOverride = _matFuegoUnshaded,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 90.0f
		});

		// B. Pool de escombros cinemáticos parabólicos (0 RigidBody3D, 1 draw call)
		int maxEsc = _esMovil ? 26 : 48;
		_escombros = new EscombroCin[maxEsc];
		_mmEscombros = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = _meshEscombroCaja,
			InstanceCount = maxEsc
		};
		for (int i = 0; i < maxEsc; i++)
		{
			_escombros[i] = new EscombroCin();
			_mmEscombros.SetInstanceTransform(i, TransformOculto);
			_mmEscombros.SetInstanceColor(i, Colors.DarkGray);
		}
		AddChild(new MultiMeshInstance3D
		{
			Name = "MM_EscombrosCinematicos",
			Multimesh = _mmEscombros,
			MaterialOverride = _matEscombro,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 70.0f
		});

		// C. Llamas altas persistentes (10 - 18 m de altura, 1 draw call)
		int numLlamas = _esMovil ? 30 : 48;
		_llamas = new ParticulaLlama[numLlamas];
		_mmLlamas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = _meshIcosphereFlat,
			InstanceCount = numLlamas
		};
		for (int i = 0; i < numLlamas; i++)
		{
			var pl = new ParticulaLlama();
			ReiniciarLlama(pl, i, faseInicialAleatoria: true);
			_llamas[i] = pl;
			_mmLlamas.SetInstanceTransform(i, TransformOculto);
			_mmLlamas.SetInstanceColor(i, new Color(1.0f, 0.55f, 0.08f));
		}
		AddChild(new MultiMeshInstance3D
		{
			Name = "MM_LlamasAltasGasolinera",
			Multimesh = _mmLlamas,
			MaterialOverride = _matFuegoUnshaded,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 60.0f
		});

		// D. Columna monumental de humo negro petrolero (sube hasta 60 - 76 m, visible desde toda la ciudad y el Satélite)
		int numHumo = _esMovil ? 34 : 56;
		_humos = new ParticulaHumo[numHumo];
		_mmHumo = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = _meshIcosphereFlat,
			InstanceCount = numHumo
		};
		for (int i = 0; i < numHumo; i++)
		{
			var ph = new ParticulaHumo();
			ReiniciarHumo(ph, i, faseInicialAleatoria: true);
			// Escalonar arranque inicial para que la columna suba dramáticamente tras la detonación
			ph.Edad = -((float)i / numHumo) * 3.8f;
			_humos[i] = ph;
			_mmHumo.SetInstanceTransform(i, TransformOculto);
			_mmHumo.SetInstanceColor(i, new Color(0.09f, 0.09f, 0.10f));
		}
		AddChild(new MultiMeshInstance3D
		{
			Name = "MM_ColumnaHumo70m",
			Multimesh = _mmHumo,
			MaterialOverride = _matHumoLowPoly,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 110.0f,
			VisibilityRangeEnd = 0.0f
		});
	}

	private void ReiniciarLlama(ParticulaLlama pl, int idx, bool faseInicialAleatoria)
	{
		pl.FocoIdx = idx % _focosFuego.Count;
		bool esCentral = pl.FocoIdx == 0;
		float spread = esCentral ? 4.2f : 1.9f;
		pl.OffsetBase = new Vector3((float)GD.RandRange(-spread, spread), 0.35f, (float)GD.RandRange(-spread * 0.78f, spread * 0.78f));
		pl.Vida = (float)GD.RandRange(0.75, 1.55);
		pl.Edad = faseInicialAleatoria ? (float)GD.RandRange(0.0, pl.Vida) : 0.0f;
		pl.AlturaMax = esCentral ? (float)GD.RandRange(12.0, 18.5) : (float)GD.RandRange(8.5, 14.0);
		pl.RadioBase = esCentral ? (float)GD.RandRange(1.6, 3.1) : (float)GD.RandRange(1.1, 2.2);
		pl.FaseGiro = (float)GD.RandRange(0.0, Mathf.Tau);
		pl.VelGiro = (float)GD.RandRange(-2.6, 2.6);
		pl.DerivaX = (float)GD.RandRange(-1.4, 1.4);
		pl.DerivaZ = (float)GD.RandRange(-1.4, 1.4);
	}

	private void ReiniciarHumo(ParticulaHumo ph, int idx, bool faseInicialAleatoria)
	{
		ph.FocoIdx = idx % _focosFuego.Count;
		float spread = ph.FocoIdx == 0 ? 4.6f : 2.2f;
		ph.OffsetBase = new Vector3((float)GD.RandRange(-spread, spread), 5.2f, (float)GD.RandRange(-spread * 0.8f, spread * 0.8f));
		ph.Vida = (float)GD.RandRange(6.8, 10.5);
		ph.Edad = faseInicialAleatoria ? (float)GD.RandRange(0.0, ph.Vida) : 0.0f;
		ph.AlturaMax = (float)GD.RandRange(60.0, 76.0);
		ph.RadioIni = (float)GD.RandRange(2.4, 3.8);
		ph.RadioFin = (float)GD.RandRange(9.5, 14.5);
		ph.Fase = (float)GD.RandRange(0.0, Mathf.Tau);
		ph.VelGiro = (float)GD.RandRange(-0.85, 0.85);
	}

	/// <summary>
	/// Genera un ramillete escalonado de esferas facetadas rotando (amarillo -> naranja -> rojo -> gris humo)
	/// en el centro de la cisterna o en cada uno de los 4 surtidores / carros en cadena.
	/// </summary>
	public void DispararBolaFuegoEn(Vector3 posMundo, float escala = 1.0f, bool esCisterna = false)
	{
		Vector3 localPos = posMundo - Epicentro;
		int cant = esCisterna ? (_esMovil ? 10 : 16) : (_esMovil ? 5 : 8);
		for (int i = 0; i < cant; i++)
		{
			var slot = _bolas[_bolaCursor];
			_bolaCursor = (_bolaCursor + 1) % _bolas.Length;

			float ang = (i / (float)cant) * Mathf.Tau + (float)GD.RandRange(-0.4, 0.4);
			float rOff = esCisterna ? (float)GD.RandRange(0.4, 4.8) : (float)GD.RandRange(0.2, 2.2);
			slot.Activa = true;
			slot.EsPolvoOnda = false;
			slot.Pos = localPos + new Vector3(Mathf.Cos(ang) * rOff, (float)GD.RandRange(0.2, 2.6), Mathf.Sin(ang) * rOff);
			slot.Vel = new Vector3(
				Mathf.Cos(ang) * (float)GD.RandRange(2.2, 8.5) * escala,
				(float)GD.RandRange(7.5, 18.0) * escala,
				Mathf.Sin(ang) * (float)GD.RandRange(2.2, 8.5) * escala
			);
			slot.Rot = new Vector3((float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28));
			slot.RotVel = new Vector3((float)GD.RandRange(-2.4, 2.4), (float)GD.RandRange(-2.4, 2.4), (float)GD.RandRange(-2.4, 2.4));
			slot.Edad = 0.0f;
			slot.Duracion = esCisterna ? (float)GD.RandRange(2.6, 4.4) : (float)GD.RandRange(1.8, 3.2);
			slot.EscIni = (float)GD.RandRange(1.4, 2.8) * escala;
			slot.EscFin = (esCisterna ? (float)GD.RandRange(7.5, 13.5) : (float)GD.RandRange(4.8, 8.5)) * escala;
		}
	}

	/// <summary>
	/// Lanza fragmentos parabólicos baratos (cero RigidBody3D) que se encogen a 0 tras 3.4-4.8s.
	/// </summary>
	public void LanzarEscombrosEn(Vector3 posMundo, int cantidad, float fuerza, Color colA, Color colB)
	{
		Vector3 localPos = posMundo - Epicentro;
		for (int i = 0; i < cantidad; i++)
		{
			var e = _escombros[_escombroCursor];
			_escombroCursor = (_escombroCursor + 1) % _escombros.Length;

			float ang = (float)GD.RandRange(0.0, Mathf.Tau);
			Vector3 dir = new Vector3(Mathf.Cos(ang), (float)GD.RandRange(0.55, 1.35), Mathf.Sin(ang)).Normalized();
			e.Activo = true;
			e.Reboto = false;
			e.Pos = localPos + new Vector3((float)GD.RandRange(-1.4, 1.4), (float)GD.RandRange(0.4, 2.0), (float)GD.RandRange(-1.4, 1.4));
			e.Vel = dir * (fuerza * (float)GD.RandRange(0.65, 1.35));
			e.Rot = new Vector3((float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28));
			e.RotVel = new Vector3((float)GD.RandRange(-9.0, 9.0), (float)GD.RandRange(-9.0, 9.0), (float)GD.RandRange(-9.0, 9.0));
			e.Tam = new Vector3((float)GD.RandRange(0.35, 1.45), (float)GD.RandRange(0.14, 0.42), (float)GD.RandRange(0.35, 1.25));
			e.Col = (i % 2 == 0) ? colA : colB;
			e.Edad = 0.0f;
			e.Duracion = (float)GD.RandRange(3.4, 4.8);
			e.SueloY = 0.14f;
		}
	}

	private void LanzarEscombrosCanopy(float largo, float ancho, float alto)
	{
		int n = _esMovil ? 18 : 34;
		Color colTecho = new Color(0.24f, 0.24f, 0.25f);
		Color colRojo = new Color(0.66f, 0.12f, 0.10f);
		Color colAcero = new Color(0.12f, 0.12f, 0.14f);

		for (int i = 0; i < n; i++)
		{
			var e = _escombros[_escombroCursor];
			_escombroCursor = (_escombroCursor + 1) % _escombros.Length;

			float lx = (float)GD.RandRange(-largo * 0.46f, largo * 0.46f);
			float lz = (float)GD.RandRange(-ancho * 0.46f, ancho * 0.46f);
			Vector3 localPos = _rotEstacion * new Vector3(lx, alto + (float)GD.RandRange(-0.5f, 0.5f), lz);
			Vector3 dirOut = new Vector3(localPos.X, 0.0f, localPos.Z);
			dirOut = dirOut.LengthSquared() > 0.1f ? dirOut.Normalized() : Vector3.Right;

			e.Activo = true;
			e.Reboto = false;
			e.Pos = localPos;
			e.Vel = dirOut * (float)GD.RandRange(10.0, 25.0) + Vector3.Up * (float)GD.RandRange(9.0, 22.0);
			e.Rot = new Vector3((float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28));
			e.RotVel = new Vector3((float)GD.RandRange(-8.5, 8.5), (float)GD.RandRange(-8.5, 8.5), (float)GD.RandRange(-8.5, 8.5));
			bool esViga = (i % 4 == 0);
			e.Tam = esViga
				? new Vector3((float)GD.RandRange(1.8, 3.4), 0.26f, 0.34f)
				: new Vector3((float)GD.RandRange(0.85, 2.2), 0.18f, (float)GD.RandRange(0.75, 1.8));
			e.Col = (i % 3 == 0) ? colRojo : (esViga ? colAcero : colTecho);
			e.Edad = 0.0f;
			e.Duracion = (float)GD.RandRange(3.6, 5.2);
			e.SueloY = 0.16f;
		}
	}

	/// <summary>
	/// Gancho para futuros bomberos / helicóptero cisterna: reduce progresivamente la intensidad del incendio.
	/// </summary>
	public void AplicarAguaOEspuma(float cantidad)
	{
		FactorExtincionManual = Mathf.Clamp(FactorExtincionManual - Mathf.Max(0.0f, cantidad), 0.0f, 1.0f);
		if (FactorExtincionManual <= 0.02f)
		{
			TiempoIncendioRestante = Mathf.Min(TiempoIncendioRestante, 6.0f);
		}
	}

	/// <summary>
	/// Intensidad realista en 3 fases a lo largo de 4 minutos (240s):
	/// 0-75s infierno máximo (1.0), 75-180s sostenido (1.0 -> 0.62), 180-240s extinción (0.62 -> 0.0).
	/// </summary>
	private float CalcularIntensidadIncendio()
	{
		if (TiempoIncendioRestante <= 0.0f || FactorExtincionManual <= 0.01f) return 0.0f;
		float transcurrido = DuracionIncendioTotal - TiempoIncendioRestante;
		float curva;
		if (transcurrido < 75.0f)
		{
			curva = 1.0f;
		}
		else if (transcurrido < 180.0f)
		{
			curva = Mathf.Lerp(1.0f, 0.62f, (transcurrido - 75.0f) / 105.0f);
		}
		else
		{
			curva = Mathf.Lerp(0.62f, 0.0f, (transcurrido - 180.0f) / 60.0f);
		}
		return Mathf.Clamp(curva * FactorExtincionManual, 0.0f, 1.0f);
	}

	private static Color GradienteBolaFuego(float t)
	{
		// Amarillo-blanco -> Naranja -> Rojo oscuro -> Humo gris oscuro petrolero
		if (t < 0.18f)
		{
			return new Color(1.00f, 0.97f, 0.68f).Lerp(new Color(1.00f, 0.72f, 0.16f), t / 0.18f);
		}
		if (t < 0.44f)
		{
			return new Color(1.00f, 0.72f, 0.16f).Lerp(new Color(0.96f, 0.30f, 0.04f), (t - 0.18f) / 0.26f);
		}
		if (t < 0.70f)
		{
			return new Color(0.96f, 0.30f, 0.04f).Lerp(new Color(0.32f, 0.07f, 0.04f), (t - 0.44f) / 0.26f);
		}
		return new Color(0.32f, 0.07f, 0.04f).Lerp(new Color(0.11f, 0.11f, 0.12f), (t - 0.70f) / 0.30f);
	}

	private static Color GradienteLlamaAlta(float u)
	{
		// Base incandescente blanco-amarilla -> cuerpo naranja feroz -> punta rojo brasa
		if (u < 0.28f)
		{
			return new Color(1.00f, 0.95f, 0.56f).Lerp(new Color(1.00f, 0.58f, 0.08f), u / 0.28f);
		}
		if (u < 0.68f)
		{
			return new Color(1.00f, 0.58f, 0.08f).Lerp(new Color(0.95f, 0.24f, 0.03f), (u - 0.28f) / 0.40f);
		}
		return new Color(0.95f, 0.24f, 0.03f).Lerp(new Color(0.36f, 0.05f, 0.02f), (u - 0.68f) / 0.32f);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_tiempoTotal += dt;

		// 1. Núcleo de choque rápido (0.22s)
		if (_nucleoChoque != null)
		{
			_edadNucleo += dt;
			if (_edadNucleo >= DuracionNucleo)
			{
				_nucleoChoque.QueueFree();
				_nucleoChoque = null;
			}
			else
			{
				float tn = _edadNucleo / DuracionNucleo;
				float escN = Mathf.Lerp(1.8f, 17.5f, 1.0f - Mathf.Pow(1.0f - tn, 2.4f));
				_nucleoChoque.Scale = Vector3.One * escN;
				_nucleoChoque.Rotation += new Vector3(2.8f, 3.6f, 1.9f) * dt;
				Color cn = _matNucleo.AlbedoColor;
				cn.A = Mathf.Clamp((1.0f - tn) * 1.15f, 0.0f, 1.0f);
				_matNucleo.AlbedoColor = cn;
			}
		}

		// 2. Onda expansiva progresiva por anillos en el suelo (0 -> 50 m a 55 m/s)
		if (_ondaActiva)
		{
			_radioOnda += VelocidadOnda * dt;
			float fracO = Mathf.Clamp(_radioOnda / RadioOndaMax, 0.0f, 1.0f);

			if (_anilloSuelo != null)
			{
				_anilloSuelo.Scale = new Vector3(_radioOnda, Mathf.Lerp(1.6f, 0.35f, fracO), _radioOnda);
				Color ca = _matAnillo.AlbedoColor;
				ca.A = 0.92f * (1.0f - fracO) * (1.0f - fracO);
				_matAnillo.AlbedoColor = ca;
			}
			if (_discoPolvo != null)
			{
				_discoPolvo.Scale = new Vector3(_radioOnda * 0.94f, Mathf.Lerp(0.8f, 2.4f, fracO), _radioOnda * 0.94f);
				Color cp = _matDiscoPolvo.AlbedoColor;
				cp.A = 0.44f * (1.0f - fracO);
				_matDiscoPolvo.AlbedoColor = cp;
			}

			// Disparar anillos físicos progresivos sin congelar FPS:
			// Zona 1 (0-15m), Zona 2 (15-35m), Zona 3 (35-50m)
			if (!_zona1Disparada && _radioOnda >= 12.0f)
			{
				_zona1Disparada = true;
				_callbackZonaOnda?.Invoke(1, 15.0f);
			}
			if (!_zona2Disparada && _radioOnda >= 28.0f)
			{
				_zona2Disparada = true;
				_callbackZonaOnda?.Invoke(2, 35.0f);
				SpawnPolvoAnillo(26.0f, _esMovil ? 5 : 9);
			}
			if (!_zona3Disparada && _radioOnda >= 45.0f)
			{
				_zona3Disparada = true;
				_callbackZonaOnda?.Invoke(3, 50.0f);
				SpawnPolvoAnillo(42.0f, _esMovil ? 4 : 7);
			}

			if (_radioOnda >= RadioOndaMax)
			{
				_ondaActiva = false;
				_anilloSuelo?.QueueFree(); _anilloSuelo = null;
				_discoPolvo?.QueueFree(); _discoPolvo = null;
			}
		}

		// 3. Actualizar MultiMesh de bolas de fuego facetadas en cadena
		bool algunaBola = false;
		for (int i = 0; i < _bolas.Length; i++)
		{
			var b = _bolas[i];
			if (!b.Activa) continue;
			b.Edad += dt;
			if (b.Edad >= b.Duracion)
			{
				b.Activa = false;
				_mmBolas.SetInstanceTransform(i, TransformOculto);
				continue;
			}
			algunaBola = true;
			float t = b.Edad / b.Duracion;
			b.Pos += b.Vel * dt;
			b.Vel *= Mathf.Max(0.0f, 1.0f - (b.EsPolvoOnda ? 2.4f : 1.35f) * dt);
			if (!b.EsPolvoOnda) b.Vel.Y += 2.2f * dt;
			b.Rot += b.RotVel * dt;

			float envEsc = t < 0.72f
				? Mathf.Lerp(b.EscIni, b.EscFin, Mathf.Sqrt(t / 0.72f))
				: Mathf.Lerp(b.EscFin, 0.05f, (t - 0.72f) / 0.28f);

			Basis rotB = Basis.FromEuler(b.Rot).Scaled(Vector3.One * envEsc);
			_mmBolas.SetInstanceTransform(i, new Transform3D(rotB, b.Pos));
			_mmBolas.SetInstanceColor(i, b.EsPolvoOnda ? new Color(0.56f, 0.50f, 0.44f) : GradienteBolaFuego(t));
		}

		// 4. Actualizar escombros cinemáticos parabólicos (sin física pesada)
		bool algunEscombro = false;
		for (int i = 0; i < _escombros.Length; i++)
		{
			var e = _escombros[i];
			if (!e.Activo) continue;
			e.Edad += dt;
			if (e.Edad >= e.Duracion)
			{
				e.Activo = false;
				_mmEscombros.SetInstanceTransform(i, TransformOculto);
				continue;
			}
			algunEscombro = true;
			e.Vel.Y -= 22.0f * dt;
			e.Pos += e.Vel * dt;
			if (e.Pos.Y <= e.SueloY)
			{
				e.Pos.Y = e.SueloY;
				if (!e.Reboto)
				{
					e.Reboto = true;
					e.Vel.Y = Mathf.Abs(e.Vel.Y) * 0.32f;
					e.Vel.X *= 0.52f;
					e.Vel.Z *= 0.52f;
					e.RotVel *= 0.45f;
				}
				else
				{
					e.Vel *= Mathf.Max(0.0f, 1.0f - 6.0f * dt);
					e.RotVel *= Mathf.Max(0.0f, 1.0f - 5.0f * dt);
				}
			}
			e.Rot += e.RotVel * dt;

			float rem = e.Duracion - e.Edad;
			float shrink = rem < 0.85f ? Mathf.Clamp(rem / 0.85f, 0.01f, 1.0f) : 1.0f;
			Basis rotE = Basis.FromEuler(e.Rot).Scaled(e.Tam * shrink);
			_mmEscombros.SetInstanceTransform(i, new Transform3D(rotE, e.Pos));
			_mmEscombros.SetInstanceColor(i, e.Col);
		}

		// 5. Incendio persistente de 4 minutos: llamas altas (10-18m) + columna de humo negro (60-76m)
		if (TiempoIncendioRestante > 0.0f)
		{
			TiempoIncendioRestante = Mathf.Max(0.0f, TiempoIncendioRestante - dt);
		}
		float intensidad = CalcularIntensidadIncendio();

		// Luz naranja parpadeante del incendio iluminando el cráter y fachadas
		if (_luzIncendio != null)
		{
			if (_tiempoTotal < 0.65f)
			{
				float tf = _tiempoTotal / 0.65f;
				_luzIncendio.LightEnergy = Mathf.Lerp(24.0f, 5.2f, tf * tf);
				_luzIncendio.OmniRange = Mathf.Lerp(88.0f, 38.0f, tf);
			}
			else if (intensidad > 0.02f)
			{
				float flicker = 0.82f + 0.18f * Mathf.Sin(_tiempoTotal * 13.5f) * Mathf.Cos(_tiempoTotal * 7.2f);
				_luzIncendio.LightEnergy = 4.8f * intensidad * flicker;
				_luzIncendio.OmniRange = 18.0f + 24.0f * intensidad;
			}
			else
			{
				_luzIncendio.LightEnergy = 0.0f;
				_luzIncendio.Visible = false;
			}
		}

		// 5A. Actualizar llamas altas (1 draw call)
		bool algunaLlama = false;
		for (int i = 0; i < _llamas.Length; i++)
		{
			var pl = _llamas[i];
			pl.Edad += dt;
			if (pl.Edad >= pl.Vida)
			{
				if (intensidad > 0.03f)
				{
					ReiniciarLlama(pl, i, faseInicialAleatoria: false);
				}
				else
				{
					_mmLlamas.SetInstanceTransform(i, TransformOculto);
					continue;
				}
			}

			float u = Mathf.Clamp(pl.Edad / pl.Vida, 0.0f, 1.0f);
			if (intensidad <= 0.02f && u > 0.95f)
			{
				_mmLlamas.SetInstanceTransform(i, TransformOculto);
				continue;
			}

			algunaLlama = true;
			float altActual = pl.AlturaMax * (0.22f + 0.78f * intensidad);
			Vector3 foco = _focosFuego[pl.FocoIdx];
			float sway = Mathf.Sin(_tiempoTotal * 4.2f + pl.FaseGiro + u * 4.5f) * (0.65f + u * 1.4f);
			Vector3 pos = foco + pl.OffsetBase + new Vector3(
				pl.DerivaX * u + sway * 0.65f,
				altActual * Mathf.Pow(u, 0.88f),
				pl.DerivaZ * u + Mathf.Cos(_tiempoTotal * 3.6f + pl.FaseGiro) * (0.5f + u * 1.1f)
			);

			float perfilR = Mathf.Sin(Mathf.Pi * Mathf.Pow(u, 0.58f));
			float radXZ = pl.RadioBase * (0.35f + 0.65f * intensidad) * Mathf.Max(0.05f, perfilR);
			float radY = radXZ * (1.55f + 0.95f * (1.0f - u));
			Basis rotL = Basis.FromEuler(new Vector3(0.18f * sway, pl.FaseGiro + _tiempoTotal * pl.VelGiro, -0.14f * sway))
				.Scaled(new Vector3(radXZ, radY, radXZ));

			_mmLlamas.SetInstanceTransform(i, new Transform3D(rotL, pos));
			_mmLlamas.SetInstanceColor(i, GradienteLlamaAlta(u));
		}

		// 5B. Actualizar columna monumental de humo negro petrolero de 60-76m (1 draw call)
		bool algunHumo = false;
		Vector3 viento = new Vector3(-4.2f, 0.0f, 2.4f);
		for (int i = 0; i < _humos.Length; i++)
		{
			var ph = _humos[i];
			ph.Edad += dt;
			if (ph.Edad < 0.0f)
			{
				_mmHumo.SetInstanceTransform(i, TransformOculto);
				algunHumo = true;
				continue;
			}
			if (ph.Edad >= ph.Vida)
			{
				if (intensidad > 0.04f)
				{
					ReiniciarHumo(ph, i, faseInicialAleatoria: false);
				}
				else
				{
					_mmHumo.SetInstanceTransform(i, TransformOculto);
					continue;
				}
			}

			algunHumo = true;
			float u = Mathf.Clamp(ph.Edad / ph.Vida, 0.0f, 1.0f);
			float escColumna = 0.35f + 0.65f * intensidad;
			Vector3 foco = _focosFuego[ph.FocoIdx];

			float alturaY = ph.AlturaMax * escColumna * Mathf.Pow(u, 0.82f);
			float espiral = Mathf.Sin(_tiempoTotal * 0.9f + ph.Fase + u * 5.0f) * (1.4f + u * 5.5f);
			float espiralZ = Mathf.Cos(_tiempoTotal * 0.75f + ph.Fase + u * 4.2f) * (1.4f + u * 5.2f);
			Vector3 posH = foco + ph.OffsetBase + new Vector3(
				viento.X * u * u * 3.8f + espiral,
				alturaY,
				viento.Z * u * u * 3.8f + espiralZ
			);

			float envFin = u > 0.80f ? Mathf.Clamp(1.0f - (u - 0.80f) / 0.20f, 0.01f, 1.0f) : 1.0f;
			float envIni = u < 0.08f ? Mathf.Clamp(u / 0.08f, 0.05f, 1.0f) : 1.0f;
			float radH = Mathf.Lerp(ph.RadioIni, ph.RadioFin, Mathf.Sqrt(u)) * escColumna * envIni * envFin;

			Basis rotH = Basis.FromEuler(new Vector3(ph.Fase * 0.4f + u * 1.4f, ph.Fase + _tiempoTotal * ph.VelGiro, u * 0.9f))
				.Scaled(new Vector3(radH * 1.15f, radH * 0.88f, radH * 1.10f));
			_mmHumo.SetInstanceTransform(i, new Transform3D(rotH, posH));

			Color colBase = new Color(0.24f, 0.10f, 0.05f);
			Color colNegro = FactorExtincionManual < 0.45f
				? new Color(0.58f, 0.60f, 0.64f)
				: new Color(0.07f, 0.07f, 0.08f);
			Color colTope = FactorExtincionManual < 0.45f
				? new Color(0.76f, 0.78f, 0.82f)
				: new Color(0.18f, 0.18f, 0.20f);
			Color colH = u < 0.14f
				? colBase.Lerp(colNegro, u / 0.14f)
				: colNegro.Lerp(colTope, (u - 0.14f) / 0.86f);
			_mmHumo.SetInstanceColor(i, colH);
		}

		// Autolimpieza solo cuando el incendio de 4 minutos y toda la columna terminaron por completo
		if (!_ondaActiva && !algunaBola && !algunEscombro && !algunaLlama && !algunHumo && TiempoIncendioRestante <= 0.0f)
		{
			QueueFree();
		}
	}

	private void SpawnPolvoAnillo(float radio, int count)
	{
		for (int i = 0; i < count; i++)
		{
			var slot = _bolas[_bolaCursor];
			_bolaCursor = (_bolaCursor + 1) % _bolas.Length;
			float ang = (i / (float)count) * Mathf.Tau + (float)GD.RandRange(-0.25, 0.25);
			slot.Activa = true;
			slot.EsPolvoOnda = true;
			slot.Pos = new Vector3(Mathf.Cos(ang) * radio, 0.9f, Mathf.Sin(ang) * radio);
			slot.Vel = new Vector3(Mathf.Cos(ang) * 7.5f, (float)GD.RandRange(2.4, 4.8), Mathf.Sin(ang) * 7.5f);
			slot.Rot = new Vector3(0.0f, ang, 0.0f);
			slot.RotVel = new Vector3(1.2f, 1.4f, 0.8f);
			slot.Edad = 0.0f;
			slot.Duracion = (float)GD.RandRange(1.1, 1.8);
			slot.EscIni = 1.6f;
			slot.EscFin = 4.6f;
		}
	}
}

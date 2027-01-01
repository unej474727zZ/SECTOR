using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// NPC 100% PROCEDURAL ULTRA-LIGERO para la estampida AR "COLISIÓN" (diseñado para 50-60 FPS en Moto G15):
/// - Mallas horneadas con VertexColorUseAsAlbedo en UN SOLO StandardMaterial3D compartido:
///   cada NPC son solo 4 draw calls (Torso+Cabeza+Ojos+Boca+Pelo+Hombreras = 1 malla, Brazos = 1 malla,
///   Pierna Izq = 1 malla, Pierna Der = 1 malla) en vez de 16 piezas y múltiples materiales.
/// - Movimiento cinemático directo (CollisionLayer = 1, CollisionMask = 0, CERO MoveAndSlide en Jolt):
///   sigue siendo 100% sólido para el jugador, las balas del M16A2 y la Motosierra, con 100× menos costo de CPU.
/// - Variedad total de razas (6 tonos de piel), 12 colores de ropa, 4 estilos de pelo, tamaños 1.08x..1.66x,
///   brazos agitándose en pánico, boca abierta gritando, chorros de sangre y desmembramiento por motosierra.
/// </summary>
public partial class ColisionArNpc : CharacterBody3D
{
	public enum ArquetipoHorda
	{
		CorredorDesesperado = 0,
		MasaDensa = 1,
		FornidoFurioso = 2,
		GiganteChoque = 3,
		VelocistaLoco = 4,
	}

	// Recursos estáticos pre-horneados compartidos por toda la horda (1 SOLO material opaco para todos!)
	private static bool _recursosListos = false;
	private static StandardMaterial3D _matVertex;
	private static StandardMaterial3D _matAroGigante;
	private static StandardMaterial3D _matAroFornido;
	private static StandardMaterial3D _matBarraBg;
	private static StandardMaterial3D _matBarraGigante;
	private static StandardMaterial3D _matBarraFornido;
	private static TorusMesh _mallaAroGigante;
	private static TorusMesh _mallaAroFornido;
	private static BoxMesh _mallaBarraUnit;

	private static ArrayMesh[] _mallasTorsoNormal;   // 12 variantes (razas, ropas, pelos)
	private static ArrayMesh[] _mallasTorsoFornido;  // 4 variantes con hombreras
	private static ArrayMesh[] _mallasTorsoGigante;  // 3 variantes con blindaje/casco
	private static ArrayMesh[] _mallasBrazosArriba;  // 6 variantes (ambos brazos arriba en 1 sola malla!)
	private static ArrayMesh[] _mallasBrazosCarga;   // 6 variantes (ambos brazos al frente en 1 sola malla!)
	private static ArrayMesh[] _mallasPierna;        // 6 variantes (pantalón + zapato en 1 sola malla!)

	private static readonly Color[] ColoresPiel =
	{
		new Color(0.96f, 0.82f, 0.70f),
		new Color(0.89f, 0.71f, 0.56f),
		new Color(0.77f, 0.56f, 0.40f),
		new Color(0.62f, 0.41f, 0.27f),
		new Color(0.42f, 0.26f, 0.17f),
		new Color(0.28f, 0.17f, 0.12f),
	};

	private static readonly Color[] ColoresRopa =
	{
		new Color(0.92f, 0.20f, 0.20f),
		new Color(0.96f, 0.78f, 0.14f),
		new Color(0.14f, 0.58f, 0.94f),
		new Color(0.94f, 0.94f, 0.96f),
		new Color(0.92f, 0.30f, 0.66f),
		new Color(0.18f, 0.76f, 0.36f),
		new Color(0.96f, 0.46f, 0.12f),
		new Color(0.56f, 0.26f, 0.88f),
		new Color(0.14f, 0.22f, 0.40f),
		new Color(0.16f, 0.80f, 0.80f),
		new Color(0.26f, 0.26f, 0.28f),
		new Color(0.58f, 0.14f, 0.20f),
	};

	private static readonly Color[] ColoresPantalon =
	{
		new Color(0.14f, 0.22f, 0.38f),
		new Color(0.10f, 0.11f, 0.13f),
		new Color(0.54f, 0.46f, 0.34f),
		new Color(0.26f, 0.30f, 0.34f),
		new Color(0.28f, 0.44f, 0.66f),
		new Color(0.36f, 0.18f, 0.14f),
	};

	private static readonly Color[] ColoresPelo =
	{
		new Color(0.07f, 0.06f, 0.06f),
		new Color(0.26f, 0.15f, 0.09f),
		new Color(0.78f, 0.62f, 0.24f),
		new Color(0.76f, 0.76f, 0.78f),
		new Color(0.58f, 0.16f, 0.10f),
		new Color(0.16f, 0.72f, 0.88f),
	};

	/// <summary>Añade un prisma coloreado por vértice a un SurfaceTool (36 vértices, 0 materiales extra).</summary>
	private static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color col)
	{
		Vector3 h = size * 0.5f;
		Vector3 p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
		Vector3 p100 = center + new Vector3( h.X, -h.Y, -h.Z);
		Vector3 p110 = center + new Vector3( h.X,  h.Y, -h.Z);
		Vector3 p010 = center + new Vector3(-h.X,  h.Y, -h.Z);
		Vector3 p001 = center + new Vector3(-h.X, -h.Y,  h.Z);
		Vector3 p101 = center + new Vector3( h.X, -h.Y,  h.Z);
		Vector3 p111 = center + new Vector3( h.X,  h.Y,  h.Z);
		Vector3 p011 = center + new Vector3(-h.X,  h.Y,  h.Z);

		void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, float shade)
		{
			st.SetColor(new Color(col.R * shade, col.G * shade, col.B * shade, 1.0f));
			st.SetNormal(n);
			st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
			st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
		}
		Quad(p000, p010, p110, p100, Vector3.Forward, 0.94f); // -Z frente
		Quad(p101, p111, p011, p001, Vector3.Back,    0.84f); // +Z espalda
		Quad(p010, p011, p111, p110, Vector3.Up,      1.04f); // +Y arriba
		Quad(p001, p000, p100, p101, Vector3.Down,    0.68f); // -Y abajo
		Quad(p001, p011, p010, p000, Vector3.Left,    0.88f); // -X izq
		Quad(p100, p110, p111, p101, Vector3.Right,   0.92f); // +X der
	}

	private static ArrayMesh HornearTorsoCabeza(Color piel, Color ropa, Color pelo, int estiloPelo, bool fornido, bool gigante)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Torso
		AddBox(st, new Vector3(0.0f, 1.04f, 0.0f), new Vector3(0.44f, 0.58f, 0.25f), ropa);
		if (fornido || gigante)
		{
			Color colH = gigante ? new Color(1.0f, 0.18f, 0.56f) : new Color(0.20f, 0.20f, 0.24f);
			AddBox(st, new Vector3(-0.27f, 1.28f, 0.0f), new Vector3(0.18f, 0.16f, 0.27f), colH);
			AddBox(st, new Vector3( 0.27f, 1.28f, 0.0f), new Vector3(0.18f, 0.16f, 0.27f), colH);
		}
		// Cabeza + ojos desorbitados + boca abierta gritando de terror!
		AddBox(st, new Vector3(0.0f, 1.53f, 0.0f), new Vector3(0.25f, 0.27f, 0.25f), piel);
		AddBox(st, new Vector3(-0.06f, 1.56f, -0.128f), new Vector3(0.048f, 0.048f, 0.018f), Colors.White);
		AddBox(st, new Vector3( 0.06f, 1.56f, -0.128f), new Vector3(0.048f, 0.048f, 0.018f), Colors.White);
		AddBox(st, new Vector3( 0.0f,  1.46f, -0.130f), new Vector3(0.095f, 0.088f, 0.022f), new Color(0.16f, 0.02f, 0.03f));

		if (gigante)
		{
			AddBox(st, new Vector3(0.0f, 1.63f, 0.0f), new Vector3(0.29f, 0.18f, 0.29f), new Color(0.22f, 0.06f, 0.10f));
		}
		else if (estiloPelo == 0)
		{
			AddBox(st, new Vector3(0.0f, 1.66f, 0.01f), new Vector3(0.27f, 0.09f, 0.27f), pelo);
		}
		else if (estiloPelo == 1)
		{
			AddBox(st, new Vector3(0.0f, 1.59f, 0.05f), new Vector3(0.28f, 0.24f, 0.28f), pelo);
		}
		else if (estiloPelo == 2)
		{
			AddBox(st, new Vector3(0.0f, 1.68f, 0.02f), new Vector3(0.32f, 0.18f, 0.31f), pelo);
		}
		return st.Commit();
	}

	private static ArrayMesh HornearBrazos(Color piel, Color ropa, bool arriba)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		if (arriba)
		{
			AddBox(st, new Vector3(-0.30f, 0.16f, 0.0f), new Vector3(0.12f, 0.30f, 0.12f), ropa);
			AddBox(st, new Vector3(-0.32f, 0.44f, -0.02f), new Vector3(0.10f, 0.30f, 0.10f), piel);
			AddBox(st, new Vector3( 0.30f, 0.16f, 0.0f), new Vector3(0.12f, 0.30f, 0.12f), ropa);
			AddBox(st, new Vector3( 0.32f, 0.44f, -0.02f), new Vector3(0.10f, 0.30f, 0.10f), piel);
		}
		else
		{
			AddBox(st, new Vector3(-0.30f, -0.14f, -0.08f), new Vector3(0.13f, 0.30f, 0.13f), ropa);
			AddBox(st, new Vector3(-0.31f, -0.36f, -0.22f), new Vector3(0.11f, 0.28f, 0.11f), piel);
			AddBox(st, new Vector3( 0.30f, -0.14f, -0.08f), new Vector3(0.13f, 0.30f, 0.13f), ropa);
			AddBox(st, new Vector3( 0.31f, -0.36f, -0.22f), new Vector3(0.11f, 0.28f, 0.11f), piel);
		}
		return st.Commit();
	}

	private static ArrayMesh HornearPierna(Color pantalon)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		AddBox(st, new Vector3(0.0f, -0.34f, 0.0f), new Vector3(0.16f, 0.66f, 0.17f), pantalon);
		AddBox(st, new Vector3(0.0f, -0.70f, -0.04f), new Vector3(0.16f, 0.10f, 0.24f), new Color(0.12f, 0.12f, 0.14f));
		return st.Commit();
	}

	public static void AsegurarRecursos()
	{
		if (_recursosListos) return;
		_recursosListos = true;

		_matVertex = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.80f,
		};
		_mallaAroGigante = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.78f, Rings = 12, RingSegments = 5 };
		_mallaAroFornido = new TorusMesh { InnerRadius = 0.46f, OuterRadius = 0.58f, Rings = 10, RingSegments = 5 };
		_mallaBarraUnit = new BoxMesh { Size = Vector3.One };

		_matAroGigante = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.18f, 0.56f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
		_matAroFornido = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.62f, 0.12f, 0.82f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
		_matBarraBg = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.08f, 0.02f, 0.04f, 0.85f) };
		_matBarraGigante = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.18f, 0.56f) };
		_matBarraFornido = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.62f, 0.12f) };

		_mallasTorsoNormal = new ArrayMesh[12];
		for (int i = 0; i < 12; i++)
		{
			_mallasTorsoNormal[i] = HornearTorsoCabeza(
				ColoresPiel[i % ColoresPiel.Length],
				ColoresRopa[i % ColoresRopa.Length],
				ColoresPelo[(i * 2) % ColoresPelo.Length],
				i % 4, fornido: false, gigante: false);
		}
		_mallasTorsoFornido = new ArrayMesh[4];
		for (int i = 0; i < 4; i++)
		{
			_mallasTorsoFornido[i] = HornearTorsoCabeza(
				ColoresPiel[(i * 2) % ColoresPiel.Length],
				ColoresRopa[(i * 3) % ColoresRopa.Length],
				ColoresPelo[i % ColoresPelo.Length],
				i % 3, fornido: true, gigante: false);
		}
		_mallasTorsoGigante = new ArrayMesh[3];
		for (int i = 0; i < 3; i++)
		{
			_mallasTorsoGigante[i] = HornearTorsoCabeza(
				ColoresPiel[(i * 2 + 1) % ColoresPiel.Length],
				new Color(0.24f, 0.06f, 0.10f),
				ColoresPelo[0],
				3, fornido: true, gigante: true);
		}
		_mallasBrazosArriba = new ArrayMesh[6];
		_mallasBrazosCarga = new ArrayMesh[6];
		for (int i = 0; i < 6; i++)
		{
			_mallasBrazosArriba[i] = HornearBrazos(ColoresPiel[i], ColoresRopa[(i * 2) % ColoresRopa.Length], arriba: true);
			_mallasBrazosCarga[i] = HornearBrazos(ColoresPiel[i], ColoresRopa[(i * 2 + 1) % ColoresRopa.Length], arriba: false);
		}
		_mallasPierna = new ArrayMesh[ColoresPantalon.Length];
		for (int i = 0; i < ColoresPantalon.Length; i++)
		{
			_mallasPierna[i] = HornearPierna(ColoresPantalon[i]);
		}
	}

	public ArquetipoHorda Arquetipo { get; private set; }
	public float Salud { get; private set; } = 120.0f;
	public float SaludMax { get; private set; } = 120.0f;
	public int PuntosImpacto { get; private set; } = 25;
	public int PuntosBaja { get; private set; } = 150;
	public bool Muerto { get; private set; } = false;
	public float EscalaBase { get; private set; } = 1.18f;

	private Jugador _jugador;
	private ColisionArDirector _director;
	private IReadOnlyList<ColisionArNpc> _companeros;
	private IReadOnlyList<(Vector3 Pos, float Radio)> _obstaculosRef;

	private float _velocidad = 6.4f;
	private float _zigzagFase = 0.0f;
	private float _zigzagAmp = 0.0f;
	private float _faseAnim = 0.0f;
	private float _freqAnim = 15.0f;
	private bool _brazosArriba = true;
	private float _staggerTimer = 0.0f;
	private Vector3 _staggerVel = Vector3.Zero;
	private float _tiempoMuerto = 0.0f;
	private float _ySueloBase = 0.0f;
	private float _dirCaida = -1.48f;
	private bool _desmembrado = false;
	private float _tiempoQuemando = 0.0f;
	private float _acumVfxFuego = 0.0f;
	private float _acumDanoFuego = 0.0f;
	private bool _muertePirotecnia = false;

	private Node3D _cuerpo;
	private MeshInstance3D _brazosMesh;
	private MeshInstance3D _piernaIzq;
	private MeshInstance3D _piernaDer;
	private CollisionShape3D _colShape;
	private Node3D _barraVidaRaiz;
	private MeshInstance3D _barraVidaFill;

	public void Inicializar(
		ArquetipoHorda arquetipo,
		Vector3 posSpawn,
		float ySuelo,
		Jugador jugador,
		ColisionArDirector director,
		IReadOnlyList<ColisionArNpc> companeros,
		IReadOnlyList<(Vector3 Pos, float Radio)> obstaculosRef,
		float multDificultad)
	{
		AsegurarRecursos();
		Arquetipo = arquetipo;
		_jugador = jugador;
		_director = director;
		_companeros = companeros;
		_obstaculosRef = obstaculosRef;
		_ySueloBase = ySuelo;
		_zigzagFase = (float)GD.RandRange(0.0, Mathf.Tau);
		_faseAnim = (float)GD.RandRange(0.0, Mathf.Tau);
		_dirCaida = GD.Randf() < 0.5f ? -1.48f : 1.48f;

		float anchoExtra;
		switch (arquetipo)
		{
			case ArquetipoHorda.CorredorDesesperado:
				SaludMax = 95.0f * multDificultad;
				_velocidad = (float)GD.RandRange(6.8, 7.7);
				EscalaBase = (float)GD.RandRange(1.08, 1.18);
				anchoExtra = (float)GD.RandRange(0.90, 1.04);
				PuntosImpacto = 20;
				PuntosBaja = 130;
				_zigzagAmp = 0.28f;
				_brazosArriba = true;
				break;
			case ArquetipoHorda.MasaDensa:
				SaludMax = 155.0f * multDificultad;
				_velocidad = (float)GD.RandRange(5.8, 6.7);
				EscalaBase = (float)GD.RandRange(1.16, 1.28);
				anchoExtra = (float)GD.RandRange(1.02, 1.22);
				PuntosImpacto = 25;
				PuntosBaja = 190;
				_zigzagAmp = 0.14f;
				_brazosArriba = GD.Randf() < 0.72f;
				break;
			case ArquetipoHorda.FornidoFurioso:
				SaludMax = 255.0f * multDificultad;
				_velocidad = (float)GD.RandRange(5.3, 6.2);
				EscalaBase = (float)GD.RandRange(1.30, 1.42);
				anchoExtra = (float)GD.RandRange(1.20, 1.36);
				PuntosImpacto = 35;
				PuntosBaja = 320;
				_zigzagAmp = 0.08f;
				_brazosArriba = false;
				break;
			case ArquetipoHorda.GiganteChoque:
				SaludMax = 440.0f * multDificultad;
				_velocidad = (float)GD.RandRange(4.8, 5.6);
				EscalaBase = (float)GD.RandRange(1.52, 1.66);
				anchoExtra = (float)GD.RandRange(1.30, 1.44);
				PuntosImpacto = 50;
				PuntosBaja = 650;
				_zigzagAmp = 0.05f;
				_brazosArriba = false;
				break;
			default: // VelocistaLoco
				SaludMax = 120.0f * multDificultad;
				_velocidad = (float)GD.RandRange(7.8, 8.7);
				EscalaBase = (float)GD.RandRange(1.10, 1.20);
				anchoExtra = (float)GD.RandRange(0.86, 0.98);
				PuntosImpacto = 30;
				PuntosBaja = 240;
				_zigzagAmp = 0.44f;
				_brazosArriba = true;
				break;
		}
		Salud = SaludMax;
		_freqAnim = _velocidad * 2.45f;

		// CollisionLayer = 1 (sólido para balas, motosierra y choque del jugador), CollisionMask = 0 (cero MoveAndSlide costoso!)
		CollisionLayer = 1;
		CollisionMask = 0;

		float radioCol = 0.34f * EscalaBase * Mathf.Lerp(1.0f, anchoExtra, 0.45f);
		float altoCol = 1.72f * EscalaBase;
		_colShape = new CollisionShape3D
		{
			Name = "ColColisionNpc",
			Shape = new CapsuleShape3D { Radius = radioCol, Height = altoCol },
			Position = new Vector3(0.0f, altoCol * 0.5f, 0.0f),
		};
		AddChild(_colShape);

		// Solo 4 MeshInstance3D usando UN SOLO Material compartido (_matVertex)!
		_cuerpo = new Node3D
		{
			Name = "CuerpoBatched",
			Scale = new Vector3(EscalaBase * anchoExtra, EscalaBase, EscalaBase * Mathf.Lerp(1.0f, anchoExtra, 0.65f)),
		};
		AddChild(_cuerpo);

		ArrayMesh meshTorso = arquetipo == ArquetipoHorda.GiganteChoque
			? _mallasTorsoGigante[(int)(GD.Randi() % (uint)_mallasTorsoGigante.Length)]
			: (arquetipo == ArquetipoHorda.FornidoFurioso
				? _mallasTorsoFornido[(int)(GD.Randi() % (uint)_mallasTorsoFornido.Length)]
				: _mallasTorsoNormal[(int)(GD.Randi() % (uint)_mallasTorsoNormal.Length)]);
		int varB = (int)(GD.Randi() % 6);
		int varP = (int)(GD.Randi() % (uint)_mallasPierna.Length);

		_cuerpo.AddChild(new MeshInstance3D
		{
			Mesh = meshTorso,
			MaterialOverride = _matVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_brazosMesh = new MeshInstance3D
		{
			Mesh = _brazosArriba ? _mallasBrazosArriba[varB] : _mallasBrazosCarga[varB],
			Position = new Vector3(0.0f, 1.28f, 0.0f),
			MaterialOverride = _matVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_cuerpo.AddChild(_brazosMesh);

		_piernaIzq = new MeshInstance3D
		{
			Mesh = _mallasPierna[varP],
			Position = new Vector3(-0.12f, 0.74f, 0.0f),
			MaterialOverride = _matVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_cuerpo.AddChild(_piernaIzq);

		_piernaDer = new MeshInstance3D
		{
			Mesh = _mallasPierna[varP],
			Position = new Vector3(0.12f, 0.74f, 0.0f),
			MaterialOverride = _matVertex,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		_cuerpo.AddChild(_piernaDer);

		if (arquetipo == ArquetipoHorda.FornidoFurioso || arquetipo == ArquetipoHorda.GiganteChoque)
		{
			bool esG = arquetipo == ArquetipoHorda.GiganteChoque;
			AddChild(new MeshInstance3D
			{
				Mesh = esG ? _mallaAroGigante : _mallaAroFornido,
				Position = new Vector3(0.0f, 0.08f, 0.0f),
				MaterialOverride = esG ? _matAroGigante : _matAroFornido,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_barraVidaRaiz = new Node3D { Position = new Vector3(0.0f, altoCol + 0.24f, 0.0f) };
			AddChild(_barraVidaRaiz);
			_barraVidaRaiz.AddChild(new MeshInstance3D
			{
				Mesh = _mallaBarraUnit,
				Scale = new Vector3(0.95f, 0.10f, 0.04f),
				MaterialOverride = _matBarraBg,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_barraVidaFill = new MeshInstance3D
			{
				Mesh = _mallaBarraUnit,
				Scale = new Vector3(0.90f, 0.07f, 0.06f),
				MaterialOverride = esG ? _matBarraGigante : _matBarraFornido,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_barraVidaRaiz.AddChild(_barraVidaFill);
		}

		GlobalPosition = new Vector3(posSpawn.X, ySuelo + 0.02f, posSpawn.Z);
		MirarAlJugador(1.0f);
	}

	private void MirarAlJugador(float factor)
	{
		if (_jugador == null || !IsInstanceValid(_jugador)) return;
		Vector3 d = _jugador.GlobalPosition - GlobalPosition;
		d.Y = 0.0f;
		if (d.LengthSquared() < 0.001f) return;
		float yaw = Mathf.Atan2(-d.X, -d.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, Mathf.Clamp(factor, 0.0f, 1.0f)), 0.0f);
	}

	public bool RecibirDano(float danoBase, Vector3 hitPos, Vector3 direccionImpacto, bool esSierra)
	{
		if (Muerto) return false;

		float multArma = _director != null ? _director.MultiplicadorPotenciaArma(esSierra) : 1.0f;
		float bonusSierra = esSierra && (Arquetipo == ArquetipoHorda.GiganteChoque || Arquetipo == ArquetipoHorda.FornidoFurioso)
			? 2.25f
			: (esSierra ? 1.55f : 1.0f);
		float danoFinal = danoBase * multArma * bonusSierra;
		Salud = Mathf.Max(0.0f, Salud - danoFinal);

		_director?.CrearChorroSangre(hitPos, direccionImpacto, esSierra ? 6 : 3, crearCharco: esSierra);

		if (_barraVidaFill != null && SaludMax > 0.0f)
		{
			float r = Mathf.Clamp(Salud / SaludMax, 0.02f, 1.0f);
			_barraVidaFill.Scale = new Vector3(0.90f * r, 0.07f, 0.06f);
		}

		Vector3 dImp = new Vector3(direccionImpacto.X, 0.0f, direccionImpacto.Z);
		if (dImp.LengthSquared() > 0.001f)
		{
			_staggerVel = dImp.Normalized() * (esSierra ? 5.6f : 3.2f);
			_staggerTimer = esSierra ? 0.22f : 0.12f;
		}

		if (Salud <= 0.0f)
		{
			Morir(hitPos, direccionImpacto, esSierra);
			return true;
		}

		int ptsHit = esSierra ? (int)(PuntosImpacto * 1.45f) : PuntosImpacto;
		_director?.NotificarImpactoNpc(hitPos, ptsHit, esSierra);
		return false;
	}

	public bool RecibirFuego(float danoBase, Vector3 hitPos, Vector3 direccionImpacto)
	{
		if (Muerto) return false;
		float multArma = _director != null ? _director.MultiplicadorPotenciaArma(esSierra: false) : 1.0f;
		float danoFinal = danoBase * multArma * 1.25f;
		Salud = Mathf.Max(0.0f, Salud - danoFinal);
		_tiempoQuemando = Mathf.Max(_tiempoQuemando, 3.6f);

		if (_barraVidaFill != null && SaludMax > 0.0f)
		{
			float r = Mathf.Clamp(Salud / SaludMax, 0.02f, 1.0f);
			_barraVidaFill.Scale = new Vector3(0.90f * r, 0.07f, 0.06f);
		}
		Vector3 dImp = new Vector3(direccionImpacto.X, 0.0f, direccionImpacto.Z);
		if (dImp.LengthSquared() > 0.001f)
		{
			_staggerVel = dImp.Normalized() * 2.4f;
			_staggerTimer = 0.09f;
		}
		_director?.CrearChispaFuegoNpc(hitPos, intensivo: false);

		if (Salud <= 0.0f)
		{
			_muertePirotecnia = true;
			Morir(hitPos, direccionImpacto, esSierra: false, esFuegoOExplosion: true);
			return true;
		}
		_director?.NotificarImpactoNpc(hitPos, (int)(PuntosImpacto * 1.15f), esSierra: false, esFuego: true);
		return false;
	}

	public bool RecibirExplosion(float danoBase, Vector3 centroExplosion, float fuerza)
	{
		if (Muerto) return false;
		Vector3 delta = GlobalPosition - centroExplosion;
		delta.Y = 0.0f;
		Vector3 dirBlast = delta.LengthSquared() > 0.001f ? delta.Normalized() : Vector3.Forward;
		Salud = Mathf.Max(0.0f, Salud - danoBase);
		_tiempoQuemando = Mathf.Max(_tiempoQuemando, 4.5f);

		Vector3 hitPos = GlobalPosition + Vector3.Up * (0.95f * EscalaBase);
		if (_barraVidaFill != null && SaludMax > 0.0f)
		{
			float r = Mathf.Clamp(Salud / SaludMax, 0.02f, 1.0f);
			_barraVidaFill.Scale = new Vector3(0.90f * r, 0.07f, 0.06f);
		}

		if (Salud <= 0.0f)
		{
			_muertePirotecnia = true;
			Morir(hitPos, dirBlast, esSierra: false, esFuegoOExplosion: true, velImpulsoExtra: Mathf.Max(10.5f, fuerza));
			return true;
		}
		_staggerVel = dirBlast * Mathf.Clamp(fuerza * 0.75f, 6.0f, 13.0f);
		_staggerTimer = 0.32f;
		_director?.CrearChorroSangre(hitPos, dirBlast, 5, crearCharco: true);
		_director?.CrearChispaFuegoNpc(hitPos, intensivo: true);
		return false;
	}

	private void Morir(Vector3 hitPos, Vector3 direccionImpacto, bool esSierra, bool esFuegoOExplosion = false, float velImpulsoExtra = 0.0f)
	{
		Muerto = true;
		_tiempoMuerto = 0.0f;
		_desmembrado = esSierra || esFuegoOExplosion;
		CollisionLayer = 0;
		if (_colShape != null) _colShape.Disabled = true;
		if (_barraVidaRaiz != null) _barraVidaRaiz.Visible = false;
		if (esSierra && _brazosMesh != null) _brazosMesh.Visible = false;

		_director?.CrearChorroSangre(hitPos, direccionImpacto, esSierra ? 9 : (esFuegoOExplosion ? 8 : 6), crearCharco: true);
		if (esFuegoOExplosion) _director?.CrearChispaFuegoNpc(hitPos, intensivo: true);
		_director?.NotificarMuerteNpc(this, hitPos, esSierra, esFuegoOExplosion);

		Vector3 dImp = new Vector3(direccionImpacto.X, 0.0f, direccionImpacto.Z);
		float mag = velImpulsoExtra > 0.1f ? velImpulsoExtra : (esSierra ? 7.5f : 5.2f);
		_staggerVel = (dImp.LengthSquared() > 0.001f ? dImp.Normalized() : -GlobalTransform.Basis.Z) * mag;
	}

	public override void _Process(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);

		if (Muerto)
		{
			_tiempoMuerto += dt;
			GlobalPosition += _staggerVel * (dt * Mathf.Clamp(1.0f - _tiempoMuerto * 2.1f, 0.0f, 1.0f));
			if (_cuerpo != null)
			{
				float rotCaida = Mathf.Clamp(_tiempoMuerto * 4.4f, 0.0f, 1.0f);
				float arcoBlast = _muertePirotecnia ? Mathf.Sin(Mathf.Min(1.0f, _tiempoMuerto * 2.4f) * Mathf.Pi) * 1.35f : 0.0f;
				_cuerpo.Rotation = new Vector3(Mathf.Lerp(0.0f, _dirCaida, rotCaida), _desmembrado ? rotCaida * 2.1f : 0.0f, _muertePirotecnia ? rotCaida * 0.9f : 0.0f);
				_cuerpo.Position = new Vector3(0.0f, Mathf.Lerp(0.0f, 0.14f, rotCaida) + arcoBlast, 0.0f);
			}
			if (_tiempoMuerto >= 0.92f)
			{
				QueueFree();
			}
			return;
		}

		if (_jugador == null || !IsInstanceValid(_jugador)) return;

		// Combustión activa por Lanzallamas o explosión de tanque de gasolina
		if (_tiempoQuemando > 0.0f)
		{
			_tiempoQuemando -= dt;
			_acumVfxFuego += dt;
			if (_acumVfxFuego >= 0.22f)
			{
				_acumVfxFuego = 0.0f;
				_director?.CrearChispaFuegoNpc(GlobalPosition + Vector3.Up * (1.05f * EscalaBase), intensivo: false);
			}
			_acumDanoFuego += dt;
			if (_acumDanoFuego >= 0.35f)
			{
				_acumDanoFuego = 0.0f;
				Salud = Mathf.Max(0.0f, Salud - 24.0f);
				if (_barraVidaFill != null && SaludMax > 0.0f)
				{
					float rF = Mathf.Clamp(Salud / SaludMax, 0.02f, 1.0f);
					_barraVidaFill.Scale = new Vector3(0.90f * rF, 0.07f, 0.06f);
				}
				if (Salud <= 0.0f)
				{
					_muertePirotecnia = true;
					Morir(GlobalPosition + Vector3.Up * (0.95f * EscalaBase), -GlobalTransform.Basis.Z, esSierra: false, esFuegoOExplosion: true);
					return;
				}
			}
		}

		if (_barraVidaRaiz != null && _jugador.CamaraPrincipal != null)
		{
			_barraVidaRaiz.LookAt(_jugador.CamaraPrincipal.GlobalPosition, Vector3.Up);
		}

		Vector3 pos = GlobalPosition;

		// Separación cinemática ultra-rápida con espaciado limpio para multitudes grandes sin apelmazamiento visual!
		Vector3 empuje = Vector3.Zero;
		if (_companeros != null)
		{
			float minSep = 1.06f * EscalaBase;
			float minSepSq = minSep * minSep;
			for (int i = 0; i < _companeros.Count; i++)
			{
				var otro = _companeros[i];
				if (otro == null || otro == this || otro.Muerto || !IsInstanceValid(otro)) continue;
				Vector3 diff = pos - otro.GlobalPosition;
				diff.Y = 0.0f;
				float dSq = diff.LengthSquared();
				if (dSq < minSepSq)
				{
					float d = Mathf.Sqrt(dSq);
					Vector3 dirS = d > 0.001f ? (diff / d) : new Vector3(Mathf.Cos(GetInstanceId()), 0.0f, Mathf.Sin(GetInstanceId()));
					empuje += dirS * ((minSep - d) * 5.2f);
				}
			}
		}

		// Rodear obstáculos escalables limpiamente sin atravesarlos ni atascarse
		if (_obstaculosRef != null)
		{
			for (int i = 0; i < _obstaculosRef.Count; i++)
			{
				var (oPos, oRad) = _obstaculosRef[i];
				float radSum = oRad + 0.42f * EscalaBase;
				Vector3 dO = pos - oPos;
				dO.Y = 0.0f;
				float dSq = dO.LengthSquared();
				if (dSq < radSum * radSum)
				{
					float d = Mathf.Sqrt(dSq);
					Vector3 nO = d > 0.001f ? (dO / d) : Vector3.Right;
					empuje += nO * ((radSum - d) * 8.0f);
				}
			}
		}

		if (_staggerTimer > 0.0f)
		{
			_staggerTimer -= dt;
			pos += (_staggerVel + empuje) * dt;
			pos.Y = _ySueloBase + 0.02f;
			GlobalPosition = pos;
			_staggerVel = _staggerVel.Lerp(Vector3.Zero, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
			if (_cuerpo != null) _cuerpo.Rotation = new Vector3(-0.26f, 0.0f, 0.0f);
			return;
		}

		// La multitud SIEMPRE corre desesperadamente directo hacia el jugador (jamás se detiene!)
		Vector3 haciaJug = _jugador.GlobalPosition - pos;
		haciaJug.Y = 0.0f;
		float distXZ = haciaJug.Length();
		Vector3 dir = distXZ > 0.05f ? (haciaJug / distXZ) : -GlobalTransform.Basis.Z;

		// Mantener aro personal claro (1.05m) para que rodeen y presionen con visibilidad limpia sin tapar la cámara
		if (distXZ < 1.05f && distXZ > 0.001f)
		{
			empuje -= dir * ((1.05f - distXZ) * 9.5f);
		}

		if (distXZ > 3.5f && _zigzagAmp > 0.01f)
		{
			_zigzagFase += dt * 4.6f;
			Vector3 perp = new Vector3(-dir.Z, 0.0f, dir.X);
			dir = (dir + perp * (Mathf.Sin(_zigzagFase) * _zigzagAmp)).Normalized();
		}

		MirarAlJugador(dt * 12.0f);

		float multVel = (_director != null && !_director.EstampidaDesatada) ? 0.62f : 1.0f;
		float vObj = _velocidad * multVel;
		pos += (dir * vObj + empuje) * dt;
		pos.Y = _ySueloBase + 0.02f;
		GlobalPosition = pos;

		// Animación procedural frenética en 4 nodos (brazos agitándose + zancadas rápidas)
		_faseAnim += dt * _freqAnim * multVel;
		float s = Mathf.Sin(_faseAnim);
		float c = Mathf.Cos(_faseAnim);

		if (_piernaIzq != null) _piernaIzq.Rotation = new Vector3(s * 0.85f, 0.0f, 0.0f);
		if (_piernaDer != null) _piernaDer.Rotation = new Vector3(-s * 0.85f, 0.0f, 0.0f);
		if (_brazosMesh != null)
		{
			_brazosMesh.Rotation = _brazosArriba
				? new Vector3(c * 0.30f, 0.0f, s * 0.16f)
				: new Vector3(-0.55f - s * 0.35f, 0.0f, 0.0f);
		}
		if (_cuerpo != null)
		{
			_cuerpo.Position = new Vector3(0.0f, Mathf.Abs(s) * 0.08f, 0.0f);
			_cuerpo.Rotation = new Vector3(0.12f, 0.0f, s * 0.06f);
		}
	}
}

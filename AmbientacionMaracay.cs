using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Genera toda la ambientación urbana de Maracay (samanes, apamates, araguaneyes, postes y carros)
/// usando MultiMeshInstance3D (6 draw calls totales).
/// Puerta B+: Carros parqueados explotan en cadena, árboles (tronco y copa) son destructibles por balas y bombas,
/// y los postes tienen colisión real para pegar C4 y derribarlos.
/// </summary>
public partial class AmbientacionMaracay : Node3D
{
	public int TotalArboles { get; private set; }
	public int TotalPostes { get; private set; }
	public int TotalCablesElectricos { get; private set; }
	public int TotalSemaforos { get; private set; }
	public int TotalSurtidores { get; private set; }
	public int TotalCarros { get; private set; }
	public int CarrosExplotados { get; private set; }
	public int ArbolesDestruidos { get; private set; }
	public int PostesDerribados { get; private set; }
	public int SemaforosDerribados { get; private set; }
	public int SurtidoresExplotados { get; private set; }

	public enum TipoSuperficiePeligro
	{
		Ninguna = 0,
		AsfaltoMojado = 1,
		CharcoAgua = 2,
		GrasaAceite = 3,
		Lodo = 4
	}

	public readonly struct InfoSuperficie
	{
		public readonly TipoSuperficiePeligro Tipo;
		public readonly float CoefAgarre;          // 1.0 = asfalto seco, 0.24 = grasa/aceite
		public readonly float RiesgoResbalon;      // 0..1 probabilidad/intensidad de resbalón o coleo
		public readonly float ResistenciaRodadura; // 1.0 = libre, 0.72 = barro/lodo espeso
		public readonly string Etiqueta;

		public InfoSuperficie(TipoSuperficiePeligro tipo, float agarre, float riesgo, float rodadura, string etiqueta)
		{
			Tipo = tipo;
			CoefAgarre = agarre;
			RiesgoResbalon = riesgo;
			ResistenciaRodadura = rodadura;
			Etiqueta = etiqueta;
		}
	}

	private sealed class ParcheSuperficie
	{
		public Vector3 Pos;
		public float RadioX;
		public float RadioZ;
		public float Yaw;
		public TipoSuperficiePeligro Tipo;
	}
	private readonly List<ParcheSuperficie> _parchesSuperficie = new();
	private Mundo _mundoRef;

	private sealed class CarroEstado
	{
		public int Indice = 0;
		public Vector3 Pos = Vector3.Zero;
		public float Yaw = 0.0f;
		public float Hp = 160.0f;
		public bool VidriosRotos;
		public bool Ardiendo;
		public bool Explotado;
		public float MechaExplosion;
		public float AcumHumo;
		public CollisionShape3D ColCarro = null;
	}

	private sealed class ArbolEstado
	{
		public int Indice;
		public bool EsPalmera;
		public MultiMesh MmTronco;
		public MultiMesh MmCopa;
		public Vector3 Pos;
		public float Escala;
		public Color ColorCopa;
		public float Hp = 42.0f;
		public bool Destruido;
		public bool Ardiendo;
		public float TiempoFuego;
		public float AcumFuegoVfx;
		public float ProgresoCarbon;
		public float FaseFuego;
		public bool CopaQuemada;
		public Node3D NodoFuego;
		public CollisionShape3D ColTronco;
		public CollisionShape3D ColCopa;
	}

	private sealed class PosteEstado
	{
		public int Indice;
		public int IndiceLocal;
		public Vector3 ChunkOrigin;
		public MultiMesh MmTubo;
		public MultiMesh MmBrazo;
		public MultiMesh MmHalo;
		public MultiMesh MmCono;
		public Vector3 Pos;
		public float Yaw;
		public float Hp = 120.0f;
		public bool Derribado;
		public bool Cayendo;
		public bool Rebotado;
		public Vector3 EjeCaida;
		public float AnguloCaida;
		public float VelocidadCaida;
		public bool AplastadoPorPickup;
		public CollisionShape3D ColPoste;
		public List<int> TramosConectados;
	}

	private sealed class CablesChunk
	{
		public Vector3 ChunkOrigin;
		public ArrayMesh Mesh;
		public MeshInstance3D Nodo;
		public Vector3[] Verts;
		public int[] Indices;
		public bool Sucio;
	}

	private sealed class TramoCableEstado
	{
		public int PosteA;
		public int PosteB;
		public Vector3 SideDir;
		public float SignCrucetaA = 1.0f;
		public float SignCrucetaB = 1.0f;
		public float Dist;
		public float SagNormal;
		public CablesChunk Chunk;
		public int VertBase;
	}

	private sealed class TanqueTechoEstado
	{
		public int Indice;
		public int IndiceLocal;
		public Vector3 ChunkOrigin;
		public MultiMesh MmTanque;
		public int EdificioId = -1;
		public Vector3 BasePos;
		public Vector3 Pos;
		public float Escala;
		public Color Color;
		public bool EsAzul;
		public bool TieneBotiquinOculto;
		public float Hp = 28.0f;
		public bool Retirado;
		public CollisionShape3D ColTanque;
	}

	private sealed class CasetaTechoEstado
	{
		public int Indice;
		public int IndiceLocal;
		public Vector3 ChunkOrigin;
		public MultiMesh MmCaseta;
		public int EdificioId = -1;
		public Vector3 BasePos;
		public Vector3 Pos;
		public Vector3 Tam;
		public float Yaw;
		public float Hp = 160.0f;
		public bool Destruida;
		public CollisionShape3D ColCaseta;
	}

	private sealed class SemaforoEstado
	{
		public int Indice;
		public Vector3 Pos;
		public float Yaw;
		public int Fase; // 0 = eje principal A, 1 = eje perpendicular B
		public int CruceId;
		public float Hp = 100.0f;
		public bool Derribado;
		public int EstadoActual = -1; // -2 = apagado, 0 = verde, 1 = ámbar, 2 = rojo
		public Node3D Nodo;
		public MeshInstance3D[] LentesRojas;
		public MeshInstance3D[] LentesAmbar;
		public MeshInstance3D[] LentesVerdes;
		public bool AplastadoPorPickup;
		public CollisionShape3D ColPoste;
		public CollisionShape3D ColBrazo;
	}

	private sealed class ColumnaEstacion
	{
		public MeshInstance3D Mesh;
		public CollisionShape3D Col;
		public Vector3 LocalPos;
	}

	private sealed class EstacionServicioEstado
	{
		public Vector3 Centro;
		public float Yaw;
		public Basis Rot;
		public float Largo;
		public float Ancho;
		public float Alto;
		public float HpEstructura = 160.0f;
		public Node3D NodoRaiz;
		public Node3D CanopyMitadIzq;
		public Node3D CanopyMitadDer;
		public bool CanopyColapsando;
		public float CanopyColapsoT;
		public Vector3 PosIniIzq, PosFinIzq, RotFinIzq;
		public Vector3 PosIniDer, PosFinDer, RotFinDer;
		public CollisionShape3D ColCanopy;
		public readonly List<ColumnaEstacion> Columnas = new();
		public Node3D NodoTotem;
		public CollisionShape3D ColTotem;
		public Vector3 PosTotem;
		public bool TotemDerribadoPorOnda;
		public readonly List<SurtidorEstado> Surtidores = new();
		public readonly List<Vector3> PosBocasCisterna = new();
		public bool CisternaIniciada;
		public bool CisternaDetonada;
		public float MechaCisterna;
		public float AcumFuegoPrevio;
		public float FuegoResidualTimer;
		public float AcumFuegoResidual;
		public StandardMaterial3D MatBrasasCrater;
		public ExplosionGasolineraVfx VfxMonumental;
		public bool AudioColosalIniciado;
		public bool PanicoProgramado;
		public float TimerPanico;
		public float TimerSurtidoresCadena;
		public int IndiceCadenaSurtidor;
	}

	private sealed class SurtidorEstado
	{
		public int Indice;
		public Vector3 Pos;
		public float Yaw;
		public float Hp = 36.0f;
		public bool Ardiendo;
		public bool Explotado;
		public float MechaExplosion;
		public float AcumHumo;
		public Node3D NodoVisual;
		public MeshInstance3D CuerpoMesh;
		public MeshInstance3D PantallaMesh;
		public MeshInstance3D IslaMesh;
		public CollisionShape3D ColSurtidor;
		public EstacionServicioEstado Estacion;
	}

	private readonly List<CarroEstado> _carros = new();
	private readonly List<CarroEstado> _carrosArdiendo = new();
	private readonly List<(Vector3 Pos, float Yaw, int ColorIdx, bool EsGasolinera)> _puntosCarrosIniciales = new();
	public IReadOnlyList<(Vector3 Pos, float Yaw, int ColorIdx, bool EsGasolinera)> ObtenerPuntosCarrosIniciales() => _puntosCarrosIniciales;
	private readonly List<ArbolEstado> _arboles = new();
	private readonly List<ArbolEstado> _arbolesArdiendo = new();
	private QuadMesh _meshLlamaArbol;
	private StandardMaterial3D _matLlamaArbolNaranja;
	private StandardMaterial3D _matLlamaArbolNucleo;
	private readonly List<PosteEstado> _postes = new();
	private readonly List<PosteEstado> _postesCayendo = new();
	private readonly List<TramoCableEstado> _tramosCable = new();
	private readonly List<TanqueTechoEstado> _tanquesTecho = new();
	private readonly List<CasetaTechoEstado> _casetasTecho = new();
	private readonly List<SemaforoEstado> _semaforos = new();
	private readonly List<SurtidorEstado> _surtidores = new();
	private readonly List<SurtidorEstado> _surtidoresArdiendo = new();
	private readonly List<EstacionServicioEstado> _estaciones = new();
	private readonly List<EstacionServicioEstado> _estacionesActivas = new();
	private readonly List<CivilPanico> _civilesPanico = new();
	private float _cooldownAudioPanico = 0.0f;
	private float _acumLimpiezaCiviles = 0.0f;
	private readonly List<StandardMaterial3D> _matsCanopyLuz = new();
	private ShaderMaterial _matCopaArbol;
	private ShaderMaterial _matCopaPalma;
	private float _ultimoVientoFollaje = -1.0f;

	private const int CableSegs = 5;
	private const int CableLineas = 3;
	private const float ChunkPostesSize = 96.0f;
	private const float AnguloCaidaPosteMax = 1.5446f; // ~88.5° (tendido sobre la calle)
	private readonly List<CablesChunk> _chunksCables = new();

	private StandardMaterial3D _matSemRojoOn, _matSemRojoOff;
	private StandardMaterial3D _matSemAmbarOn, _matSemAmbarOff;
	private StandardMaterial3D _matSemVerdeOn, _matSemVerdeOff;
	private float _acumSemaforos = 99.0f;

	private MultiMesh _mmCarrosCuerpos;
	private MultiMesh _mmCarrosCabinas;
	private readonly List<MultiMeshInstance3D> _nodosPostesHalos = new();
	private readonly List<MultiMeshInstance3D> _nodosPostesConos = new();
	private StandardMaterial3D _matLampPoste;
	private OmniLight3D[] _poolLucesPostes;
	private bool _lucesPostesEncendidas = false;
	private float _acumPoolLuces = 0.0f;
	private bool _esMovil = false;
	private GestorDestruccion _gestorPendiente;

	private static readonly Color[] ColoresArboles =
	{
		new Color(0.22f, 0.56f, 0.19f), // 0: Samán verde esmeralda de Maracay
		new Color(0.14f, 0.42f, 0.15f), // 1: Mango verde profundo frondoso de patio
		new Color(0.93f, 0.46f, 0.74f), // 2: Apamate rosado/lila de Aragua
		new Color(0.99f, 0.80f, 0.14f), // 3: Araguaney amarillo oro venezolano
		new Color(0.25f, 0.62f, 0.21f), // 4: Palmera / Chaguaramo / Cocotero tropical
		new Color(0.94f, 0.30f, 0.14f), // 5: Flamboyán / Bucare rojo-naranja tropical
		new Color(0.30f, 0.63f, 0.20f), // 6: Guayabo / Jabillo verde lima soleado
	};

	private static readonly Color[] ColoresCarros =
	{
		new Color(0.90f, 0.91f, 0.92f), // Blanco
		new Color(0.68f, 0.71f, 0.74f), // Plata / gris metálico
		new Color(0.74f, 0.16f, 0.15f), // Rojo vino/carmesí
		new Color(0.92f, 0.76f, 0.14f), // Amarillo taxi
		new Color(0.16f, 0.32f, 0.58f), // Azul marino
		new Color(0.24f, 0.25f, 0.27f), // Gris grafito
		new Color(0.45f, 0.16f, 0.20f), // Vinotinto
	};

	public void Construir(
		List<float[]> arboles,
		List<float[]> postes,
		List<float[]> carros,
		List<float[]> tanquesTecho = null,
		List<float[]> casetasTecho = null,
		List<int[]> cablesElectricos = null,
		List<float[]> semaforos = null,
		List<Mundo.GasStationDto> gasStations = null)
	{
		Name = "Ambientacion_Maracay";
		_mundoRef = GetParent() as Mundo;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		if (arboles != null && arboles.Count > 0) ConstruirArboles(arboles);
		if (postes != null && postes.Count > 0) ConstruirPostes(postes);
		if (postes != null && postes.Count > 1 && cablesElectricos != null && cablesElectricos.Count > 0)
			ConstruirTendidoElectrico(postes, cablesElectricos);
		if (semaforos != null && semaforos.Count > 0) ConstruirSemaforos(semaforos);
		if (gasStations != null && gasStations.Count > 0) ConstruirEstacionesServicio(gasStations);
		if (carros != null && carros.Count > 0) ConstruirCarros(carros);
		if (tanquesTecho != null && tanquesTecho.Count > 0) ConstruirTanquesTecho(tanquesTecho);
		if (casetasTecho != null && casetasTecho.Count > 0) ConstruirCasetasTecho(casetasTecho);
	}

	// -----------------------------------------------------------------------
	// Daño directo por balas a Carros, Árboles y Postes
	// -----------------------------------------------------------------------
	public bool DanarCarroEnPunto(Vector3 punto, float dano, GestorDestruccion gestor, bool esBala = false, bool permiteIgnicionIncendiaria = false)
	{
		_gestorPendiente = gestor;
		CarroEstado mejor = null;
		float mejorSq = 3.2f * 3.2f;
		foreach (var c in _carros)
		{
			if (c.Explotado) continue;
			float dSq = (c.Pos + Vector3.Up * 0.7f).DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = c;
			}
		}
		if (mejor == null) return false;

		AplicarDanoACarro(mejor, dano, 0.85f, esBala, permiteIgnicionIncendiaria);
		return true;
	}

	public bool DanarCarroMelee(Vector3 punto, Vector3 normal, bool esPalanca, GestorDestruccion gestor, out bool rompioVidrio)
	{
		rompioVidrio = false;
		_gestorPendiente = gestor;
		CarroEstado mejor = null;
		float mejorSq = 3.2f * 3.2f;
		foreach (var c in _carros)
		{
			if (c.Explotado) continue;
			float dSq = (c.Pos + Vector3.Up * 0.7f).DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = c;
			}
		}
		if (mejor == null) return false;

		// Vidrios y parabrisas (zona superior de la cabina): cuchillo o palanca los revientan al primer golpe
		if (!mejor.VidriosRotos && (punto.Y - mejor.Pos.Y) >= 0.72f && normal.Y < 0.85f)
		{
			mejor.VidriosRotos = true;
			rompioVidrio = true;
			gestor?.Audio?.ReproducirVidrioRoto(punto);
			Vector3 dirExp = (normal + Vector3.Up * 0.45f).Normalized();
			gestor?.CrearPuffVfx(punto, dirExp * 2.1f, 0.16f, 0.74f, 0.34f, new Color(0.80f, 0.92f, 1.0f, 0.80f), false);
			_mmCarrosCabinas?.SetInstanceColor(mejor.Indice, new Color(0.05f, 0.06f, 0.08f));
			return false;
		}

		// Cuchillo sobre carrocería metálica estacionada: jamás incendia ni explota el carro
		if (!esPalanca)
		{
			return false;
		}

		// Palanca: abolla progresivamente y tras ~5 golpes duros inutiliza el carro (sin bola de fuego)
		mejor.Hp -= 12.0f;
		float frac = Mathf.Clamp(mejor.Hp / 55.0f, 0.0f, 1.0f);
		_mmCarrosCuerpos?.SetInstanceColor(mejor.Indice, new Color(0.14f, 0.13f, 0.13f).Lerp(new Color(0.32f, 0.28f, 0.26f), frac));

		if (mejor.Hp <= 0.0f)
		{
			mejor.Explotado = true;
			mejor.Ardiendo = false;
			mejor.VidriosRotos = true;
			CarrosExplotados++;
			if (mejor.ColCarro != null && IsInstanceValid(mejor.ColCarro))
			{
				mejor.ColCarro.Disabled = true;
				mejor.ColCarro.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			}
			Basis rot = Basis.FromEuler(new Vector3(0.0f, mejor.Yaw, 0.0f));
			_mmCarrosCuerpos?.SetInstanceTransform(mejor.Indice, new Transform3D(rot.Scaled(new Vector3(1.02f, 0.78f, 0.96f)), mejor.Pos + new Vector3(0, 0.38f, 0)));
			_mmCarrosCuerpos?.SetInstanceColor(mejor.Indice, new Color(0.11f, 0.11f, 0.12f));
			_mmCarrosCabinas?.SetInstanceTransform(mejor.Indice, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), mejor.Pos));
			gestor?.CrearPuffVfx(mejor.Pos + Vector3.Up * 0.9f, Vector3.Up * 2.2f, 0.35f, 1.35f, 0.85f, new Color(0.18f, 0.18f, 0.20f, 0.76f), false);
			return true;
		}
		return false;
	}

	public bool DanarArbolEnPunto(Vector3 punto, float dano, GestorDestruccion gestor, bool incendiar = false, float radioBusqueda = 2.4f)
	{
		_gestorPendiente = gestor;
		ArbolEstado mejor = null;
		float mejorSq = radioBusqueda * radioBusqueda;
		foreach (var a in _arboles)
		{
			if (a.Destruido) continue;
			Vector2 p2 = new Vector2(punto.X - a.Pos.X, punto.Z - a.Pos.Z);
			float dSq = p2.LengthSquared();
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = a;
			}
		}
		if (mejor == null) return false;

		mejor.Hp -= dano;
		gestor?.CrearPuffVfx(punto, Vector3.Up * 1.4f, 0.25f, 1.05f, 0.45f,
			new Color(mejor.ColorCopa.R, mejor.ColorCopa.G, mejor.ColorCopa.B, 0.85f), false);

		if (incendiar && !mejor.Ardiendo && !mejor.CopaQuemada && mejor.Hp > 0.0f)
		{
			IncendiarArbolEnPunto(mejor.Pos + Vector3.Up * 1.5f, 12.0f, gestor, 2.8f);
		}

		if (mejor.Hp <= 0.0f)
		{
			DestruirArbol(mejor, gestor, conservarFuego: incendiar || mejor.Ardiendo);
			return true;
		}
		return false;
	}

	private void AsegurarMaterialesFuegoArbol()
	{
		if (_meshLlamaArbol != null && _matLlamaArbolNaranja != null && _matLlamaArbolNucleo != null) return;
		const int w = 64;
		const int h = 96;
		byte[] bytes = new byte[w * h * 4];
		float cx = (w - 1) * 0.5f;
		for (int y = 0; y < h; y++)
		{
			float v = (float)y / (h - 1); // 0 = punta arriba, 1 = base abajo
			float hFrac = 1.0f - v;       // 0 = base abajo, 1 = punta arriba
			float sway = Mathf.Sin(hFrac * 7.5f) * 0.10f * hFrac;
			float halfW = Mathf.Clamp((1.0f - Mathf.Pow(hFrac, 1.35f)) * 0.44f + 0.04f, 0.04f, 0.46f);
			float baseFade = Mathf.Clamp((1.0f - v) * 5.2f, 0.0f, 1.0f);
			for (int x = 0; x < w; x++)
			{
				int idx = (y * w + x) * 4;
				float nx = Mathf.Abs(((x - cx) / (w * 0.5f)) - sway);
				float d = nx / Mathf.Max(0.05f, halfW);
				if (d >= 1.0f) continue;
				float core = Mathf.Pow(Mathf.Clamp(1.0f - d, 0.0f, 1.0f), 1.45f) * baseFade * Mathf.Clamp((1.05f - hFrac * 0.65f), 0.0f, 1.0f);
				float r = 255.0f;
				float g = Mathf.Lerp(78.0f, 242.0f, core);
				float b = Mathf.Lerp(8.0f, 135.0f, core * core);
				bytes[idx] = (byte)Mathf.Clamp(Mathf.RoundToInt(r), 0, 255);
				bytes[idx + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(g), 0, 255);
				bytes[idx + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(b), 0, 255);
				bytes[idx + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(core * 255.0f), 0, 255);
			}
		}
		var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
		var tex = ImageTexture.CreateFromImage(img);
		_meshLlamaArbol = new QuadMesh { Size = new Vector2(1.0f, 1.45f) };
		_matLlamaArbolNaranja = new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			AlbedoTexture = tex,
			AlbedoColor = new Color(1.0f, 0.56f, 0.14f, 0.96f)
		};
		_matLlamaArbolNucleo = new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			AlbedoTexture = tex,
			AlbedoColor = new Color(1.0f, 0.92f, 0.55f, 0.92f)
		};
	}

	private Node3D CrearNodoFuegoArbol(ArbolEstado a)
	{
		AsegurarMaterialesFuegoArbol();
		var root = new Node3D
		{
			Name = $"ArbolFuego_{a.Indice}",
			Position = a.Pos,
			Scale = Vector3.One * 0.45f
		};
		float sc = Mathf.Max(0.65f, a.Escala);

		void AgregarLlama(Vector3 posLocal, float w, float h, float rotYDeg, Material mat)
		{
			root.AddChild(new MeshInstance3D
			{
				Mesh = _meshLlamaArbol,
				MaterialOverride = mat,
				Position = posLocal,
				RotationDegrees = new Vector3(0.0f, rotYDeg, 0.0f),
				Scale = new Vector3(w, h / 1.45f, 1.0f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				GIMode = GeometryInstance3D.GIModeEnum.Disabled,
				VisibilityRangeEnd = 160.0f
			});
		}

		// Llamas envolviendo el tronco
		float yTronco = 1.6f * sc;
		float wTronco = 1.35f * sc;
		float hTronco = 2.3f * sc;
		AgregarLlama(new Vector3(0.0f, yTronco, 0.0f), wTronco, hTronco, 15.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(0.0f, yTronco, 0.0f), wTronco, hTronco, 105.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(0.0f, yTronco * 0.95f, 0.0f), wTronco * 0.72f, hTronco * 0.72f, 60.0f, _matLlamaArbolNucleo);

		// Llamas grandes envolviendo toda la copa
		float yCopa = (a.EsPalmera ? 4.9f : 3.5f) * sc;
		float wCopa = 2.6f * sc;
		float hCopa = 3.2f * sc;
		float offR = 0.42f * sc;
		AgregarLlama(new Vector3(offR, yCopa, 0.0f), wCopa, hCopa, 0.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(-offR, yCopa, 0.0f), wCopa, hCopa, 90.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(0.0f, yCopa + 0.15f * sc, offR), wCopa * 0.92f, hCopa * 1.05f, 45.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(0.0f, yCopa + 0.15f * sc, -offR), wCopa * 0.92f, hCopa * 1.05f, 135.0f, _matLlamaArbolNaranja);
		AgregarLlama(new Vector3(0.0f, yCopa, 0.0f), wCopa * 0.68f, hCopa * 0.75f, 25.0f, _matLlamaArbolNucleo);
		AgregarLlama(new Vector3(0.0f, yCopa, 0.0f), wCopa * 0.68f, hCopa * 0.75f, 115.0f, _matLlamaArbolNucleo);

		if (!_esMovil)
		{
			root.AddChild(new OmniLight3D
			{
				Position = new Vector3(0.0f, (a.EsPalmera ? 4.6f : 3.3f) * sc, 0.0f),
				LightColor = new Color(1.0f, 0.48f, 0.12f),
				LightEnergy = 2.6f,
				OmniRange = 10.0f,
				ShadowEnabled = false
			});
		}

		AddChild(root);
		return root;
	}

	public bool IncendiarArbolEnPunto(Vector3 punto, float danoFuego, GestorDestruccion gestor, float radioBusqueda = 3.2f)
	{
		_gestorPendiente = gestor ?? _gestorPendiente;
		ArbolEstado mejor = null;
		float mejorSq = radioBusqueda * radioBusqueda;
		foreach (var a in _arboles)
		{
			if (a.Destruido) continue;
			Vector2 p2 = new Vector2(punto.X - a.Pos.X, punto.Z - a.Pos.Z);
			float dSq = p2.LengthSquared();
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = a;
			}
		}
		if (mejor == null) return false;

		if (mejor.CopaQuemada)
		{
			_gestorPendiente?.CrearPuffVfx(punto, Vector3.Up * 1.6f, 0.24f, 0.95f, 0.35f, new Color(1.0f, 0.48f, 0.10f, 0.85f), true);
			return false;
		}

		if (!mejor.Ardiendo)
		{
			mejor.Ardiendo = true;
			mejor.TiempoFuego = 26.0f;
			mejor.AcumFuegoVfx = 0.0f;
			mejor.FaseFuego = (float)GD.RandRange(0.0, 6.28);
			mejor.NodoFuego = CrearNodoFuegoArbol(mejor);
			if (!_arbolesArdiendo.Contains(mejor)) _arbolesArdiendo.Add(mejor);
		}
		else
		{
			mejor.TiempoFuego = Mathf.Max(mejor.TiempoFuego, 22.0f);
		}

		_gestorPendiente?.CrearPuffVfx(punto, Vector3.Up * 2.2f, 0.34f, 1.35f, 0.42f, new Color(1.0f, 0.46f, 0.08f, 0.92f), true);
		return false;
	}

	public bool DanarPosteEnPunto(Vector3 punto, float dano, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		PosteEstado mejor = null;
		float mejorSq = 2.6f * 2.6f;
		foreach (var p in _postes)
		{
			if (p.Derribado) continue;
			Vector2 p2 = new Vector2(punto.X - p.Pos.X, punto.Z - p.Pos.Z);
			float dSq = p2.LengthSquared();
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = p;
			}
		}
		if (mejor == null) return false;

		mejor.Hp -= dano;
		gestor.CrearPuffVfx(punto, Vector3.Up * 1.6f, 0.18f, 0.65f, 0.28f, new Color(1.0f, 0.85f, 0.30f, 0.90f), true);

		if (mejor.Hp <= 0.0f)
		{
			DerribarPoste(mejor, gestor);
			return true;
		}
		return false;
	}

	/// <summary>
	/// Verifica colisión exacta de todo el volumen orientado (OBB) de un vehículo contra postes de pie
	/// (cubre frente, costados y trasera del autobús de 10.4 m y autos, impidiendo atravesar ningún poste).
	/// Devuelve: 0 = sin contacto, 1 = poste derribado, 2 = contacto lento (bloqueo sólido sin atravesar).
	/// </summary>
	public int VerificarContactoPosteVehiculoObb(
		Transform3D vehTf,
		Vector3 halfExtents,
		float velMs,
		bool esAutobus,
		GestorDestruccion gestor,
		out Vector3 posPoste)
	{
		_gestorPendiente = gestor;
		posPoste = Vector3.Zero;
		if (_postes.Count == 0) return 0;

		Vector3 vehPos = vehTf.Origin;
		float radioBroad = Mathf.Sqrt(halfExtents.X * halfExtents.X + halfExtents.Z * halfExtents.Z) + 0.65f;
		float radioBroadSq = radioBroad * radioBroad;
		Transform3D invTf = vehTf.AffineInverse();
		float limX = halfExtents.X + 0.28f;
		float limZ = halfExtents.Z + 0.28f;
		float umbralDerribo = esAutobus ? 2.2f : 3.2f;

		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			float dx = p.Pos.X - vehPos.X;
			float dz = p.Pos.Z - vehPos.Z;
			if (dx * dx + dz * dz > radioBroadSq) continue;
			if (Mathf.Abs(p.Pos.Y - vehPos.Y) > 4.5f) continue;

			Vector3 loc = invTf * (p.Pos + Vector3.Up * 1.1f);
			if (Mathf.Abs(loc.X) <= limX && Mathf.Abs(loc.Z) <= limZ)
			{
				posPoste = p.Pos + Vector3.Up * 1.1f;
				if (velMs >= umbralDerribo)
				{
					DerribarPoste(p, gestor);
					return 1;
				}
				return 2;
			}
		}
		return 0;
	}

	public bool DanarSemaforoEnPunto(Vector3 punto, float dano, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		SemaforoEstado mejor = null;
		float mejorSq = 5.2f * 5.2f;
		foreach (var s in _semaforos)
		{
			if (s.Derribado) continue;
			float dx = punto.X - s.Pos.X;
			float dz = punto.Z - s.Pos.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = s;
			}
		}
		if (mejor == null) return false;

		mejor.Hp -= dano;
		gestor?.CrearPuffVfx(punto, Vector3.Up * 1.8f, 0.20f, 0.72f, 0.30f, new Color(1.0f, 0.85f, 0.25f, 0.92f), true);
		if (mejor.Hp <= 0.0f)
		{
			DerribarSemaforo(mejor, gestor);
			return true;
		}
		return false;
	}

	public bool DanarSurtidorEnPunto(Vector3 punto, float dano, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		SurtidorEstado mejor = null;
		float mejorSq = 2.6f * 2.6f;
		foreach (var s in _surtidores)
		{
			if (s.Explotado) continue;
			float dSq = (s.Pos + Vector3.Up * 0.95f).DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = s;
			}
		}
		if (mejor == null) return false;

		AplicarDanoASurtidor(mejor, dano, 0.42f);
		return true;
	}

	public bool DanarTanqueTechoEnPunto(Vector3 punto, float dano, Vector3 dir, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		TanqueTechoEstado mejor = null;
		float mejorSq = 2.4f * 2.4f;
		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			float dSq = t.Pos.DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = t;
			}
		}
		if (mejor == null) return false;

		mejor.Hp -= dano;
		Vector3 dirNorm = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Up;
		// Salpicadura de agua al perforar el tanque
		gestor?.CrearPuffVfx(punto, -dirNorm * 2.0f + Vector3.Up * 0.9f, 0.22f, 0.98f, 0.40f, new Color(0.50f, 0.86f, 1.0f, 0.85f), false);

		if (mejor.Hp <= 0.0f)
		{
			RetirarTanqueTecho(mejor);
			gestor?.SpawnEscombrosTanqueAgua(mejor.Pos, mejor.Escala, mejor.Color, dirNorm);
			return true;
		}
		return false;
	}

	public bool DanarCasetaTechoEnPunto(Vector3 punto, float dano, Vector3 dir, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		CasetaTechoEstado mejor = null;
		float mejorSq = 4.2f * 4.2f;
		foreach (var c in _casetasTecho)
		{
			if (c.Destruida) continue;
			float dSq = c.Pos.DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = c;
			}
		}
		if (mejor == null) return false;

		mejor.Hp -= dano;
		gestor?.CrearPuffVfx(punto, Vector3.Up * 1.4f, 0.25f, 1.0f, 0.45f, new Color(0.68f, 0.64f, 0.58f, 0.72f), false);

		if (mejor.Hp <= 0.0f)
		{
			DestruirCasetaTecho(mejor, gestor);
			return true;
		}
		return false;
	}

	public void AplicarExplosionATechos(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		float rTanque = radio + 3.2f;
		float rTanqueSq = rTanque * rTanque;
		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			Vector3 delta = t.Pos - centro;
			float dSq = delta.LengthSquared();
			if (dSq > rTanqueSq) continue;

			float dist = Mathf.Max(0.35f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - dist / rTanque, 0.12f, 1.0f);
			Vector3 dir = delta / dist;
			t.Hp -= danoMax * 0.65f * falloff;
			RetirarTanqueTecho(t);
			if (t.Hp <= 0.0f)
			{
				gestor?.SpawnEscombrosTanqueAgua(t.Pos, t.Escala, t.Color, dir);
			}
			else
			{
				Vector3 vel = (dir + Vector3.Up * 0.45f).Normalized() * Mathf.Clamp(fuerzaImpulso * 0.45f * falloff, 3.0f, 11.0f);
				gestor?.SpawnTanqueAguaCayendo(t.Pos, t.Escala, t.Color, vel);
			}
		}

		float rCaseta = radio + 3.8f;
		float rCasetaSq = rCaseta * rCaseta;
		foreach (var c in _casetasTecho)
		{
			if (c.Destruida) continue;
			Vector3 delta = c.Pos - centro;
			float dSq = delta.LengthSquared();
			if (dSq > rCasetaSq) continue;

			float dist = Mathf.Max(0.4f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - dist / rCaseta, 0.12f, 1.0f);
			c.Hp -= danoMax * 0.55f * falloff;
			if (c.Hp <= 0.0f)
			{
				DestruirCasetaTecho(c, gestor);
			}
		}
	}

	/// <summary>
	/// Al colapsar un edificio, todos los tanques de agua sobre su techo pasan a cuerpos rígidos con gravedad
	/// y las casetas técnicas de techo se derrumban en escombros de concreto (cero objetos flotando!).
	/// </summary>
	public void SoltarObjetosTechoEnEdificio(Mundo.EdificioRegistro reg, GestorDestruccion gestor)
	{
		if (reg == null) return;
		_gestorPendiente = gestor;
		float pad = 1.6f;

		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			if (t.Pos.X < reg.MinX - pad || t.Pos.X > reg.MaxX + pad || t.Pos.Z < reg.MinZ - pad || t.Pos.Z > reg.MaxZ + pad) continue;
			if (t.BasePos.Y < reg.BaseY - 1.0f || t.BasePos.Y > reg.TopY + 4.5f) continue;

			RetirarTanqueTecho(t);
			Vector3 vel = new Vector3((float)GD.RandRange(-2.5, 2.5), -1.8f, (float)GD.RandRange(-2.5, 2.5));
			gestor?.SpawnTanqueAguaCayendo(t.Pos, t.Escala, t.Color, vel);
		}

		foreach (var c in _casetasTecho)
		{
			if (c.Destruida) continue;
			if (c.Pos.X < reg.MinX - pad || c.Pos.X > reg.MaxX + pad || c.Pos.Z < reg.MinZ - pad || c.Pos.Z > reg.MaxZ + pad) continue;
			if (c.BasePos.Y < reg.BaseY - 1.0f || c.BasePos.Y > reg.TopY + 4.5f) continue;

			DestruirCasetaTecho(c, gestor);
		}
	}

	/// <summary>
	/// Al destruirse una losa de techo individual, suelta cualquier tanque o caseta apoyada sobre ese tramo.
	/// </summary>
	public void SoltarObjetosTechoEnArea(Vector3 centroLosa, float radioXZ, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		float rSq = radioXZ * radioXZ;

		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			float dx = t.Pos.X - centroLosa.X;
			float dz = t.Pos.Z - centroLosa.Z;
			if (dx * dx + dz * dz > rSq || Mathf.Abs(t.BasePos.Y - centroLosa.Y) > 3.5f) continue;

			RetirarTanqueTecho(t);
			Vector3 vel = new Vector3((float)GD.RandRange(-1.8, 1.8), -2.2f, (float)GD.RandRange(-1.8, 1.8));
			gestor?.SpawnTanqueAguaCayendo(t.Pos, t.Escala, t.Color, vel);
		}

		foreach (var c in _casetasTecho)
		{
			if (c.Destruida) continue;
			float dx = c.Pos.X - centroLosa.X;
			float dz = c.Pos.Z - centroLosa.Z;
			if (dx * dx + dz * dz > rSq || Mathf.Abs(c.BasePos.Y - centroLosa.Y) > 3.5f) continue;

			DestruirCasetaTecho(c, gestor);
		}
	}

	private void RetirarTanqueTecho(TanqueTechoEstado t)
	{
		if (t.Retirado) return;
		t.Retirado = true;
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		t.MmTanque?.SetInstanceTransform(t.IndiceLocal, oculto);
		if (t.ColTanque != null && IsInstanceValid(t.ColTanque))
		{
			t.ColTanque.Disabled = true;
			t.ColTanque.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}
	}

	private void DestruirCasetaTecho(CasetaTechoEstado c, GestorDestruccion gestor)
	{
		if (c.Destruida) return;
		c.Destruida = true;
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		c.MmCaseta?.SetInstanceTransform(c.IndiceLocal, oculto);
		if (c.ColCaseta != null && IsInstanceValid(c.ColCaseta))
		{
			c.ColCaseta.Disabled = true;
			c.ColCaseta.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}
		gestor?.CrearEscombrosConcreto(c.Pos, c.Tam, 5);
	}

	private void OcultarCasetaTechoSilenciosa(CasetaTechoEstado c)
	{
		if (c.Destruida) return;
		c.Destruida = true;
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		c.MmCaseta?.SetInstanceTransform(c.IndiceLocal, oculto);
		if (c.ColCaseta != null && IsInstanceValid(c.ColCaseta))
		{
			c.ColCaseta.Disabled = true;
			c.ColCaseta.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}
	}

	/// <summary>
	/// Al hidratar un edificio con EdificioInterior (caseta real de azotea + parapeto perimetral),
	/// retira casetas estáticas duplicadas y reubica cualquier tanque de agua que pudiera quedar incrustado
	/// en las paredes de la caseta o el parapeto del techo.
	/// </summary>
	public void DespejarTechoParaInterior(
		Mundo.EdificioRegistro reg,
		float casMinX, float casMaxX, float casMinZ, float casMaxZ,
		bool tieneCaseta)
	{
		if (reg == null || reg.Footprint == null || reg.Footprint.Length < 3) return;
		var fp = reg.Footprint;

		// 1. Retirar caseta decorativa estática si este edificio ya tiene su propia Caseta de Azotea funcional
		if (tieneCaseta)
		{
			foreach (var c in _casetasTecho)
			{
				if (c.Destruida) continue;
				bool perteneceCas = c.EdificioId >= 0
					? c.EdificioId == reg.Id
					: (c.Pos.X >= reg.MinX - 1.0f && c.Pos.X <= reg.MaxX + 1.0f &&
					   c.Pos.Z >= reg.MinZ - 1.0f && c.Pos.Z <= reg.MaxZ + 1.0f &&
					   Mathf.Abs(c.BasePos.Y - reg.TopY) <= 0.40f &&
					   EdificioInterior.PuntoEnPoligono(new Vector2(c.BasePos.X, c.BasePos.Z), fp));
				if (!perteneceCas) continue;
				OcultarCasetaTechoSilenciosa(c);
			}
		}

		// 2. Verificar cada tanque de agua que PERTENECE a esta azotea: si roza la Caseta de Azotea o el parapeto, reubicarlo limpiamente!
		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			bool perteneceTank = t.EdificioId >= 0
				? t.EdificioId == reg.Id
				: (t.Pos.X >= reg.MinX - 0.5f && t.Pos.X <= reg.MaxX + 0.5f &&
				   t.Pos.Z >= reg.MinZ - 0.5f && t.Pos.Z <= reg.MaxZ + 0.5f &&
				   Mathf.Abs(t.BasePos.Y - reg.TopY) <= 0.40f &&
				   EdificioInterior.PuntoEnPoligono(new Vector2(t.BasePos.X, t.BasePos.Z), fp));
			if (!perteneceTank) continue;

			// Garantizar que el tanque apoye al milímetro en la losa de este edificio (jamás flotando)
			if (Mathf.Abs(t.BasePos.Y - reg.TopY) > 0.02f)
			{
				t.BasePos = new Vector3(t.BasePos.X, reg.TopY, t.BasePos.Z);
				t.Pos = new Vector3(t.BasePos.X, reg.TopY + 0.68f * t.Escala, t.BasePos.Z);
				t.MmTanque?.SetInstanceTransform(t.IndiceLocal, new Transform3D(Basis.Identity.Scaled(Vector3.One * t.Escala), t.Pos - t.ChunkOrigin));
				if (t.ColTanque != null && IsInstanceValid(t.ColTanque)) t.ColTanque.Position = t.Pos;
			}

			float rTank = 0.65f * t.Escala;
			Vector2 pt = new Vector2(t.Pos.X, t.Pos.Z);
			bool chocaCaseta = tieneCaseta &&
				pt.X > casMinX - rTank - 0.42f && pt.X < casMaxX + rTank + 0.42f &&
				pt.Y > casMinZ - rTank - 0.42f && pt.Y < casMaxZ + rTank + 0.42f;
			bool chocaBorde = !EdificioInterior.PuntoEnPoligono(pt, fp) ||
				DistanciaMinimaAPerimetroRoof(pt, fp) < rTank + 0.48f;

			if (!chocaCaseta && !chocaBorde) continue;

			// Buscar un punto despejado dentro de la misma azotea (lejos de caseta, parapeto y otros tanques)
			Vector2? nuevo = null;
			float mejorDist = -1.0f;
			const int pasos = 7;
			for (int ix = 1; ix < pasos; ix++)
			{
				float cx = Mathf.Lerp(reg.MinX + rTank + 0.55f, reg.MaxX - rTank - 0.55f, ix / (float)pasos);
				for (int iz = 1; iz < pasos; iz++)
				{
					float cz = Mathf.Lerp(reg.MinZ + rTank + 0.55f, reg.MaxZ - rTank - 0.55f, iz / (float)pasos);
					Vector2 cand = new Vector2(cx, cz);
					if (!EdificioInterior.PuntoEnPoligono(cand, fp)) continue;
					float dBorde = DistanciaMinimaAPerimetroRoof(cand, fp);
					if (dBorde < rTank + 0.55f) continue;
					if (tieneCaseta &&
						cand.X > casMinX - rTank - 0.52f && cand.X < casMaxX + rTank + 0.52f &&
						cand.Y > casMinZ - rTank - 0.52f && cand.Y < casMaxZ + rTank + 0.52f)
						continue;

					bool chocaOtro = false;
					foreach (var otro in _tanquesTecho)
					{
						if (otro == t || otro.Retirado) continue;
						if (Mathf.Abs(otro.BasePos.Y - t.BasePos.Y) > 2.0f) continue;
						if (new Vector2(otro.Pos.X - cand.X, otro.Pos.Z - cand.Y).Length() < (rTank + 0.65f * otro.Escala + 0.35f))
						{
							chocaOtro = true;
							break;
						}
					}
					if (chocaOtro) continue;

					if (dBorde > mejorDist)
					{
						mejorDist = dBorde;
						nuevo = cand;
					}
				}
			}

			if (nuevo.HasValue)
			{
				t.BasePos = new Vector3(nuevo.Value.X, reg.TopY, nuevo.Value.Y);
				t.Pos = new Vector3(nuevo.Value.X, reg.TopY + 0.68f * t.Escala, nuevo.Value.Y);
				t.MmTanque?.SetInstanceTransform(t.IndiceLocal, new Transform3D(Basis.Identity.Scaled(Vector3.One * t.Escala), t.Pos - t.ChunkOrigin));
				if (t.ColTanque != null && IsInstanceValid(t.ColTanque))
				{
					t.ColTanque.Position = t.Pos;
				}
			}
			else
			{
				RetirarTanqueTecho(t);
			}
		}
	}

	/// <summary>
	/// Vincula cada tanque de agua y caseta de azotea a su edificio anfitrión exacto por polígono y cota TopY,
	/// corrigiendo su altura exacta y retirando cualquier tanque huérfano o sobre techo inclinado (0 tanques flotando).
	/// </summary>
	public void VincularTanquesAEdificios(Mundo mundo)
	{
		if (mundo == null) return;
		_mundoRef = mundo;
		var edificios = new List<Mundo.EdificioRegistro>(mundo.ObtenerTodosLosEdificios());
		if (edificios.Count == 0) return;

		int tanquesVinculados = 0, tanquesRetirados = 0, casetasVinculadas = 0;

		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			Vector2 pt = new Vector2(t.BasePos.X, t.BasePos.Z);
			Mundo.EdificioRegistro mejorEd = null;
			float mejorDiffY = 0.55f;

			foreach (var ed in edificios)
			{
				if (ed.Clase == "muro_perimetral" || ed.Footprint == null || ed.Footprint.Length < 3) continue;
				if (pt.X < ed.MinX || pt.X > ed.MaxX || pt.Y < ed.MinZ || pt.Y > ed.MaxZ) continue;
				if (Mundo.TieneTechoInclinado(ed)) continue;
				float diffY = Mathf.Abs(ed.TopY - t.BasePos.Y);
				if (diffY > mejorDiffY) continue;
				if (!EdificioInterior.PuntoEnPoligono(pt, ed.Footprint)) continue;

				mejorDiffY = diffY;
				mejorEd = ed;
			}

			if (mejorEd != null)
			{
				t.EdificioId = mejorEd.Id;
				if (Mathf.Abs(t.BasePos.Y - mejorEd.TopY) > 0.01f)
				{
					t.BasePos = new Vector3(t.BasePos.X, mejorEd.TopY, t.BasePos.Z);
					t.Pos = new Vector3(t.BasePos.X, mejorEd.TopY + 0.68f * t.Escala, t.BasePos.Z);
					t.MmTanque?.SetInstanceTransform(t.IndiceLocal, new Transform3D(Basis.Identity.Scaled(Vector3.One * t.Escala), t.Pos - t.ChunkOrigin));
					if (t.ColTanque != null && IsInstanceValid(t.ColTanque)) t.ColTanque.Position = t.Pos;
				}
				tanquesVinculados++;
			}
			else
			{
				RetirarTanqueTecho(t);
				tanquesRetirados++;
			}
		}

		foreach (var c in _casetasTecho)
		{
			if (c.Destruida) continue;
			Vector2 pt = new Vector2(c.BasePos.X, c.BasePos.Z);
			Mundo.EdificioRegistro mejorEd = null;
			float mejorDiffY = 0.55f;

			foreach (var ed in edificios)
			{
				if (ed.Clase == "muro_perimetral" || ed.Footprint == null || ed.Footprint.Length < 3) continue;
				if (pt.X < ed.MinX || pt.X > ed.MaxX || pt.Y < ed.MinZ || pt.Y > ed.MaxZ) continue;
				if (Mundo.TieneTechoInclinado(ed)) continue;
				float diffY = Mathf.Abs(ed.TopY - c.BasePos.Y);
				if (diffY > mejorDiffY) continue;
				if (!EdificioInterior.PuntoEnPoligono(pt, ed.Footprint)) continue;

				mejorDiffY = diffY;
				mejorEd = ed;
			}

			if (mejorEd != null)
			{
				c.EdificioId = mejorEd.Id;
				casetasVinculadas++;
			}
		}

		TelemetriaLive.Info("AMBIENT", $"Tanques vinculados a losas reales={tanquesVinculados} (retirados huérfanos/inclinados={tanquesRetirados}) | casetas={casetasVinculadas}");
	}

	public bool BuscarTanqueTechoCercano(Vector3 puntoRef, float radioMax, out int indiceTanque, out Vector3 basePos, out float escala, out int edificioId)
	{
		indiceTanque = -1;
		basePos = Vector3.Zero;
		escala = 1.0f;
		edificioId = -1;
		float mejorSq = radioMax * radioMax;
		foreach (var t in _tanquesTecho)
		{
			if (t.Retirado) continue;
			if (Mathf.Abs(t.BasePos.Y - puntoRef.Y) > 2.6f && Mathf.Abs(t.Pos.Y - puntoRef.Y) > 2.6f) continue;
			float dSq = t.Pos.DistanceSquaredTo(puntoRef);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				indiceTanque = t.Indice;
				basePos = t.BasePos;
				escala = t.Escala;
				edificioId = t.EdificioId;
			}
		}
		return indiceTanque >= 0;
	}

	public bool TanqueTechoSigueIntacto(int indiceTanque, out Vector3 basePos, out float escala, out int edificioId)
	{
		basePos = Vector3.Zero;
		escala = 1.0f;
		edificioId = -1;
		if (indiceTanque < 0 || indiceTanque >= _tanquesTecho.Count) return false;
		var t = _tanquesTecho[indiceTanque];
		if (t == null || t.Retirado) return false;
		basePos = t.BasePos;
		escala = t.Escala;
		edificioId = t.EdificioId;
		return true;
	}

	public bool TanqueTieneBotiquinOculto(int indiceTanque)
	{
		if (indiceTanque < 0 || indiceTanque >= _tanquesTecho.Count) return false;
		var t = _tanquesTecho[indiceTanque];
		return t != null && !t.Retirado && t.EsAzul && t.TieneBotiquinOculto;
	}

	public void ConsumirBotiquinDeTanque(int indiceTanque)
	{
		if (indiceTanque < 0 || indiceTanque >= _tanquesTecho.Count) return;
		var t = _tanquesTecho[indiceTanque];
		if (t != null) t.TieneBotiquinOculto = false;
	}

	private static float DistanciaMinimaAPerimetroRoof(Vector2 p, Vector2[] fp)
	{
		float minSq = float.MaxValue;
		int n = fp.Length;
		for (int i = 0; i < n; i++)
		{
			Vector2 a = fp[i];
			Vector2 b = fp[(i + 1) % n];
			Vector2 ab = b - a;
			float lenSq = ab.LengthSquared();
			float dSq = lenSq < 1e-6f ? p.DistanceSquaredTo(a) : p.DistanceSquaredTo(a + ab * Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f));
			if (dSq < minSq) minSq = dSq;
		}
		return Mathf.Sqrt(minSq);
	}

	// -----------------------------------------------------------------------
	// Daño radial por explosiones (RPG, C4, Granadas, Carros)
	// -----------------------------------------------------------------------
	public void AplicarExplosionACarros(Vector3 centro, float radio, float danoMax, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		float rMax = radio + 2.4f;
		float rSq = rMax * rMax;

		foreach (var c in _carros)
		{
			if (c.Explotado) continue;
			Vector3 posC = c.Pos + Vector3.Up * 0.75f;
			float dSq = posC.DistanceSquaredTo(centro);
			if (dSq > rSq || dSq < 0.04f) continue;

			float dist = Mathf.Sqrt(dSq);
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
			float dano = danoMax * (0.45f + 0.55f * falloff);
			float retardoCadena = Mathf.Clamp(0.22f + dist * 0.045f, 0.22f, 0.75f);
			AplicarDanoACarro(c, dano, retardoCadena);
		}

		foreach (var s in _surtidores)
		{
			if (s.Explotado) continue;
			Vector3 posS = s.Pos + Vector3.Up * 0.95f;
			float dSq = posS.DistanceSquaredTo(centro);
			if (dSq > rSq || dSq < 0.04f) continue;

			float dist = Mathf.Sqrt(dSq);
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
			float dano = danoMax * (0.55f + 0.45f * falloff);
			float retardoCadena = Mathf.Clamp(0.18f + dist * 0.038f, 0.18f, 0.58f);
			AplicarDanoASurtidor(s, dano, retardoCadena);
		}
	}

	/// <summary>
	/// Cualquier explosión (C4 en surtidores/columnas, RPG, ATGM, cañón 125mm o ataque aéreo)
	/// daña la estructura de la estación de servicio e inicia la reacción en cadena hacia sus tanques subterráneos.
	/// </summary>
	public void AplicarExplosionAEstaciones(Vector3 centro, float radio, float danoMax, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		foreach (var est in _estaciones)
		{
			if (est.CisternaDetonada) continue;
			float radioEst = Mathf.Max(est.Largo, est.Ancho) * 0.52f + radio;
			float dx = centro.X - est.Centro.X;
			float dz = centro.Z - est.Centro.Z;
			if (dx * dx + dz * dz > radioEst * radioEst) continue;
			if (Mathf.Abs(centro.Y - (est.Centro.Y + 2.0f)) > radio + est.Alto + 3.0f) continue;

			est.HpEstructura -= danoMax * 0.85f;
			// Si impacta un explosivo pesado (C4/RPG/ATGM/125mm/surtidor) o cede la estructura, ignición inmediata de surtidores y cisterna
			if (danoMax >= 140.0f || est.HpEstructura <= 0.0f)
			{
				IniciarMechaCisterna(est, 0.80f);
				foreach (var s in est.Surtidores)
				{
					if (!s.Explotado)
					{
						s.Hp = 0.0f;
						s.Ardiendo = true;
						// Dejar que el secuenciador de DetonarCisternaEstacion los detone escalonados (cada 0.43s) sincronizados con el WAV
						s.MechaExplosion = 9.9f;
						if (!_surtidoresArdiendo.Contains(s)) _surtidoresArdiendo.Add(s);
					}
				}
			}
		}
	}

	public void AplicarExplosionAArbolesYPostes(Vector3 centro, float radio, float danoMax, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		float rMax = radio + 3.2f;
		float rSq = rMax * rMax;

		foreach (var a in _arboles)
		{
			if (a.Destruido) continue;
			float dx = a.Pos.X - centro.X;
			float dz = a.Pos.Z - centro.Z;
			float dSqXZ = dx * dx + dz * dz;
			if (dSqXZ > rSq || Mathf.Abs(centro.Y - (a.Pos.Y + 2.0f)) > rMax + 7.0f) continue;
			float dist = Mathf.Sqrt(dSqXZ);
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
			a.Hp -= danoMax * (0.45f + 0.55f * falloff);
			if (a.Hp <= 0.0f) DestruirArbol(a, gestor);
		}

		foreach (var p in _postes)
		{
			if (p.Derribado) continue;
			float dx = p.Pos.X - centro.X;
			float dz = p.Pos.Z - centro.Z;
			float dSqXZ = dx * dx + dz * dz;
			if (dSqXZ > rSq || Mathf.Abs(centro.Y - (p.Pos.Y + 3.0f)) > rMax + 8.0f) continue;
			float dist = Mathf.Sqrt(dSqXZ);
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
			p.Hp -= danoMax * (0.45f + 0.55f * falloff);
			if (p.Hp <= 0.0f) DerribarPoste(p, gestor);
		}

		foreach (var s in _semaforos)
		{
			if (s.Derribado) continue;
			float dx = s.Pos.X - centro.X;
			float dz = s.Pos.Z - centro.Z;
			float dSqXZ = dx * dx + dz * dz;
			if (dSqXZ > rSq || Mathf.Abs(centro.Y - (s.Pos.Y + 3.0f)) > rMax + 8.0f) continue;
			float dist = Mathf.Sqrt(dSqXZ);
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
			s.Hp -= danoMax * (0.45f + 0.55f * falloff);
			if (s.Hp <= 0.0f) DerribarSemaforo(s, gestor);
		}
	}

	/// <summary>
	/// Barrido de área sólida frente/alrededor del casco del tanque para aplastar sin fallo árboles, postes y carros.
	/// </summary>
	public bool AplastarPorTanqueEnArea(Vector3 centroCasco, Vector3 dirMov, float radioXZ, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		bool aplastoAlgo = false;
		Vector3 focoDelante = centroCasco + dirMov * 2.15f;
		float rSqCasco = radioXZ * radioXZ;
		float rSqFrente = (radioXZ + 0.55f) * (radioXZ + 0.55f);

		foreach (var a in _arboles)
		{
			if (a.Destruido) continue;
			float dx1 = a.Pos.X - centroCasco.X, dz1 = a.Pos.Z - centroCasco.Z;
			float dx2 = a.Pos.X - focoDelante.X, dz2 = a.Pos.Z - focoDelante.Z;
			if (dx1 * dx1 + dz1 * dz1 <= rSqCasco || dx2 * dx2 + dz2 * dz2 <= rSqFrente)
			{
				if (Mathf.Abs(a.Pos.Y - centroCasco.Y) <= 4.5f)
				{
					DestruirArbol(a, gestor);
					aplastoAlgo = true;
				}
			}
		}

		foreach (var p in _postes)
		{
			if (p.Derribado) continue;
			float dx1 = p.Pos.X - centroCasco.X, dz1 = p.Pos.Z - centroCasco.Z;
			float dx2 = p.Pos.X - focoDelante.X, dz2 = p.Pos.Z - focoDelante.Z;
			if (dx1 * dx1 + dz1 * dz1 <= rSqCasco || dx2 * dx2 + dz2 * dz2 <= rSqFrente)
			{
				if (Mathf.Abs(p.Pos.Y - centroCasco.Y) <= 4.5f)
				{
					DerribarPoste(p, gestor);
					aplastoAlgo = true;
				}
			}
		}

		foreach (var s in _semaforos)
		{
			if (s.Derribado) continue;
			float dx1 = s.Pos.X - centroCasco.X, dz1 = s.Pos.Z - centroCasco.Z;
			float dx2 = s.Pos.X - focoDelante.X, dz2 = s.Pos.Z - focoDelante.Z;
			if (dx1 * dx1 + dz1 * dz1 <= rSqCasco || dx2 * dx2 + dz2 * dz2 <= rSqFrente)
			{
				if (Mathf.Abs(s.Pos.Y - centroCasco.Y) <= 4.5f)
				{
					DerribarSemaforo(s, gestor);
					aplastoAlgo = true;
				}
			}
		}

		foreach (var sr in _surtidores)
		{
			if (sr.Explotado) continue;
			float dx1 = sr.Pos.X - centroCasco.X, dz1 = sr.Pos.Z - centroCasco.Z;
			float dx2 = sr.Pos.X - focoDelante.X, dz2 = sr.Pos.Z - focoDelante.Z;
			if (dx1 * dx1 + dz1 * dz1 <= (radioXZ + 0.5f) * (radioXZ + 0.5f) || dx2 * dx2 + dz2 * dz2 <= (radioXZ + 0.8f) * (radioXZ + 0.8f))
			{
				if (Mathf.Abs(sr.Pos.Y - centroCasco.Y) <= 4.5f)
				{
					AplicarDanoASurtidor(sr, 120.0f, 0.25f);
					aplastoAlgo = true;
				}
			}
		}

		foreach (var c in _carros)
		{
			if (c.Explotado) continue;
			float dx1 = c.Pos.X - centroCasco.X, dz1 = c.Pos.Z - centroCasco.Z;
			float dx2 = c.Pos.X - focoDelante.X, dz2 = c.Pos.Z - focoDelante.Z;
			if (dx1 * dx1 + dz1 * dz1 <= (radioXZ + 0.6f) * (radioXZ + 0.6f) || dx2 * dx2 + dz2 * dz2 <= (radioXZ + 0.9f) * (radioXZ + 0.9f))
			{
				if (Mathf.Abs(c.Pos.Y - centroCasco.Y) <= 4.5f)
				{
					// Al ser aplastado por un tanque de 45t, desactivar su caja sólida de inmediato para que nunca trabe las orugas
					if (c.ColCarro != null && IsInstanceValid(c.ColCarro))
					{
						c.ColCarro.Disabled = true;
						c.ColCarro.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
					}
					AplicarDanoACarro(c, 120.0f, 0.25f);
					aplastoAlgo = true;
				}
			}
		}

		return aplastoAlgo;
	}

	private static float DistPuntoASegmentoXZ(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 ab = b - a;
		float lenSq = ab.LengthSquared();
		if (lenSq < 1e-5f) return p.DistanceTo(a);
		float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
		return p.DistanceTo(a + ab * t);
	}

	/// <summary>
	/// Permite a la Pickup de Misión 01 pasar por encima de postes (de pie o caídos), semáforos,
	/// árboles y carros estacionados SIN frenar jamás, devolviendo la intensidad del tumbo gráfico/físico según el objeto.
	/// </summary>
	public bool PasarPickupSobreObstaculos(
		Vector3 posPickup,
		Vector3 dirMov,
		float radioXZ,
		GestorDestruccion gestor,
		out Vector3 puntoImpacto,
		out float intensidadTumbo,
		out bool esMetal)
	{
		_gestorPendiente = gestor;
		puntoImpacto = posPickup;
		intensidadTumbo = 0.0f;
		esMetal = false;
		bool pasoPorEncima = false;

		Vector3 focoDelante = posPickup + dirMov * 2.55f;
		Vector2 pPick2 = new Vector2(posPickup.X, posPickup.Z);
		Vector2 pFoco2 = new Vector2(focoDelante.X, focoDelante.Z);
		float rSq = (radioXZ + 0.55f) * (radioXZ + 0.55f);

		// 1. Postes (de pie o CAÍDOS atravesados sobre la calle!)
		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (Mathf.Abs(p.Pos.Y - posPickup.Y) > 5.0f) continue;

			if (!p.Derribado)
			{
				float d1 = (p.Pos.X - posPickup.X) * (p.Pos.X - posPickup.X) + (p.Pos.Z - posPickup.Z) * (p.Pos.Z - posPickup.Z);
				float d2 = (p.Pos.X - focoDelante.X) * (p.Pos.X - focoDelante.X) + (p.Pos.Z - focoDelante.Z) * (p.Pos.Z - focoDelante.Z);
				if (d1 <= rSq || d2 <= rSq)
				{
					p.AplastadoPorPickup = true;
					DerribarPoste(p, gestor);
					if (0.62f > intensidadTumbo) { intensidadTumbo = 0.62f; puntoImpacto = p.Pos + Vector3.Up * 0.8f; esMetal = true; }
					pasoPorEncima = true;
				}
			}
			else if (!p.AplastadoPorPickup)
			{
				// Verificar el tubo completo del poste tendido en el asfalto (7.2m)
				Basis rotYaw = Basis.FromEuler(new Vector3(0.0f, p.Yaw, 0.0f));
				Basis rotAct = new Basis(p.EjeCaida, p.AnguloCaida) * rotYaw;
				Vector3 punta = p.Pos + rotAct * new Vector3(0.0f, 7.2f, 0.0f);
				Vector2 a2 = new Vector2(p.Pos.X, p.Pos.Z);
				Vector2 b2 = new Vector2(punta.X, punta.Z);
				float distSeg = Mathf.Min(DistPuntoASegmentoXZ(pPick2, a2, b2), DistPuntoASegmentoXZ(pFoco2, a2, b2));
				if (distSeg <= radioXZ + 0.95f)
				{
					p.AplastadoPorPickup = true;
					if (p.ColPoste != null && IsInstanceValid(p.ColPoste))
					{
						p.ColPoste.Disabled = true;
						p.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
					}
					if (0.68f > intensidadTumbo) { intensidadTumbo = 0.68f; puntoImpacto = (p.Pos + punta) * 0.5f; esMetal = true; }
					pasoPorEncima = true;
				}
			}
		}

		// 2. Semáforos (de pie o caídos)
		for (int i = 0; i < _semaforos.Count; i++)
		{
			var s = _semaforos[i];
			if (Mathf.Abs(s.Pos.Y - posPickup.Y) > 5.0f) continue;
			float d1 = (s.Pos.X - posPickup.X) * (s.Pos.X - posPickup.X) + (s.Pos.Z - posPickup.Z) * (s.Pos.Z - posPickup.Z);
			float d2 = (s.Pos.X - focoDelante.X) * (s.Pos.X - focoDelante.X) + (s.Pos.Z - focoDelante.Z) * (s.Pos.Z - focoDelante.Z);
			if (!s.Derribado && (d1 <= rSq || d2 <= rSq))
			{
				s.AplastadoPorPickup = true;
				DerribarSemaforo(s, gestor);
				if (0.64f > intensidadTumbo) { intensidadTumbo = 0.64f; puntoImpacto = s.Pos + Vector3.Up * 0.8f; esMetal = true; }
				pasoPorEncima = true;
			}
			else if (s.Derribado && !s.AplastadoPorPickup && (d1 <= 52.0f || d2 <= 52.0f))
			{
				s.AplastadoPorPickup = true;
				if (s.ColPoste != null && IsInstanceValid(s.ColPoste))
				{
					s.ColPoste.Disabled = true;
					s.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				}
				if (0.66f > intensidadTumbo) { intensidadTumbo = 0.66f; puntoImpacto = s.Pos + Vector3.Up * 0.4f; esMetal = true; }
				pasoPorEncima = true;
			}
		}

		// 3. Árboles en el camino (especialmente al cruzar el parque)
		for (int i = 0; i < _arboles.Count; i++)
		{
			var a = _arboles[i];
			if (a.Destruido || Mathf.Abs(a.Pos.Y - posPickup.Y) > 5.0f) continue;
			float d1 = (a.Pos.X - posPickup.X) * (a.Pos.X - posPickup.X) + (a.Pos.Z - posPickup.Z) * (a.Pos.Z - posPickup.Z);
			float d2 = (a.Pos.X - focoDelante.X) * (a.Pos.X - focoDelante.X) + (a.Pos.Z - focoDelante.Z) * (a.Pos.Z - focoDelante.Z);
			if (d1 <= rSq || d2 <= rSq)
			{
				DestruirArbol(a, gestor);
				if (0.74f > intensidadTumbo) { intensidadTumbo = 0.74f; puntoImpacto = a.Pos + Vector3.Up * 0.9f; esMetal = false; }
				pasoPorEncima = true;
			}
		}

		// 4. Carros estáticos ambientales atravesados (desactivar colisión + tumbo pesado)
		float rCarSq = (radioXZ + 1.15f) * (radioXZ + 1.15f);
		for (int i = 0; i < _carros.Count; i++)
		{
			var c = _carros[i];
			if (Mathf.Abs(c.Pos.Y - posPickup.Y) > 5.0f) continue;
			float d1 = (c.Pos.X - posPickup.X) * (c.Pos.X - posPickup.X) + (c.Pos.Z - posPickup.Z) * (c.Pos.Z - posPickup.Z);
			float d2 = (c.Pos.X - focoDelante.X) * (c.Pos.X - focoDelante.X) + (c.Pos.Z - focoDelante.Z) * (c.Pos.Z - focoDelante.Z);
			if (d1 <= rCarSq || d2 <= rCarSq)
			{
				bool estabaSolido = c.ColCarro != null && IsInstanceValid(c.ColCarro) && !c.ColCarro.Disabled;
				if (c.ColCarro != null && IsInstanceValid(c.ColCarro))
				{
					c.ColCarro.Disabled = true;
					c.ColCarro.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				}
				if (!c.Explotado || estabaSolido)
				{
					if (!c.Explotado) AplicarDanoACarro(c, 120.0f, 0.25f);
					if (0.96f > intensidadTumbo) { intensidadTumbo = 0.96f; puntoImpacto = c.Pos + Vector3.Up * 0.9f; esMetal = true; }
					pasoPorEncima = true;
				}
			}
		}

		return pasoPorEncima;
	}

	/// <summary>
	/// Derrumba al azar entre 1 y maxProps objetos ambientales distintos alrededor de un tiroteo o persecución
	/// (postes, semáforos, árboles, carros estáticos y objetos de azotea) para que NINGÚN combate repita las mismas caídas.
	/// </summary>
	public int DerribarPropsAleatoriosEnArea(Vector3 centro, float radioMin, float radioMax, int maxProps, GestorDestruccion gestor)
	{
		_gestorPendiente = gestor;
		float rMinSq = radioMin * radioMin;
		float rMaxSq = radioMax * radioMax;
		var cands = new List<Action>(24);

		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			float dSq = (p.Pos.X - centro.X) * (p.Pos.X - centro.X) + (p.Pos.Z - centro.Z) * (p.Pos.Z - centro.Z);
			if (dSq >= rMinSq && dSq <= rMaxSq) cands.Add(() => DerribarPoste(p, gestor));
		}
		for (int i = 0; i < _arboles.Count; i++)
		{
			var a = _arboles[i];
			if (a.Destruido) continue;
			float dSq = (a.Pos.X - centro.X) * (a.Pos.X - centro.X) + (a.Pos.Z - centro.Z) * (a.Pos.Z - centro.Z);
			if (dSq >= rMinSq && dSq <= rMaxSq) cands.Add(() => DestruirArbol(a, gestor));
		}
		for (int i = 0; i < _semaforos.Count; i++)
		{
			var s = _semaforos[i];
			if (s.Derribado) continue;
			float dSq = (s.Pos.X - centro.X) * (s.Pos.X - centro.X) + (s.Pos.Z - centro.Z) * (s.Pos.Z - centro.Z);
			if (dSq >= rMinSq && dSq <= rMaxSq) cands.Add(() => DerribarSemaforo(s, gestor));
		}
		for (int i = 0; i < _carros.Count; i++)
		{
			var c = _carros[i];
			if (c.Explotado) continue;
			float dSq = (c.Pos.X - centro.X) * (c.Pos.X - centro.X) + (c.Pos.Z - centro.Z) * (c.Pos.Z - centro.Z);
			if (dSq >= rMinSq && dSq <= rMaxSq) cands.Add(() => AplicarDanoACarro(c, 120.0f, 0.25f));
		}

		if (cands.Count == 0)
		{
			SoltarObjetosTechoEnArea(centro, radioMax, gestor);
			return 0;
		}

		var rng = System.Random.Shared;
		int nEjec = Math.Min(maxProps, cands.Count);
		for (int k = 0; k < nEjec; k++)
		{
			int j = rng.Next(k, cands.Count);
			(cands[k], cands[j]) = (cands[j], cands[k]);
			cands[k]();
		}
		if (rng.NextDouble() < 0.45)
		{
			SoltarObjetosTechoEnArea(centro, radioMax * 0.9f, gestor);
		}
		return nEjec;
	}

	private void DestruirArbol(ArbolEstado a, GestorDestruccion gestor, bool conservarFuego = false)
	{
		if (a.Destruido) return;
		bool estabaArdiendo = a.Ardiendo || conservarFuego;
		a.Destruido = true;
		a.Ardiendo = false;
		_arbolesArdiendo.Remove(a);
		if (a.NodoFuego != null && GodotObject.IsInstanceValid(a.NodoFuego))
		{
			a.NodoFuego.QueueFree();
			a.NodoFuego = null;
		}
		ArbolesDestruidos++;

		// Escala 0 en el centro local del chunk (JAMÁS mover a Y=-500 o el AABB del MultiMesh crece 500m y VisibilityRangeEnd oculta toda la fila!)
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		a.MmTronco?.SetInstanceTransform(a.Indice, oculto);
		a.MmCopa?.SetInstanceTransform(a.Indice, oculto);

		if (a.ColTronco != null && IsInstanceValid(a.ColTronco))
		{
			a.ColTronco.Disabled = true;
			a.ColTronco.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}
		if (a.ColCopa != null && IsInstanceValid(a.ColCopa))
		{
			a.ColCopa.Disabled = true;
			a.ColCopa.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}

		gestor?.CrearEscombrosArbol(a.Pos + new Vector3(0, 2.8f * a.Escala, 0), estabaArdiendo ? new Color(0.18f, 0.14f, 0.12f) : a.ColorCopa);
		gestor?.CrearMarcaImpactoVehiculo(a.Pos + Vector3.Up * 0.03f, Vector3.Up, enLlamas: estabaArdiendo, escala: Mathf.Clamp(1.35f * a.Escala, 1.1f, 2.6f));

		if (estabaArdiendo && gestor != null)
		{
			// Si el árbol estaba encendido o fue derribado por un auto en llamas: los restos siguen ardiendo y propagan calor!
			float radFuego = Mathf.Clamp(2.8f * a.Escala, 2.6f, 5.2f);
			gestor.RegistrarZonaFuego(a.Pos + Vector3.Up * 0.2f, radio: radFuego, duracion: 24.0f, intensidad: 1.25f, fuente: "árbol caído en llamas");
			for (int j = 0; j < _arboles.Count; j++)
			{
				var vec = _arboles[j];
				if (vec.Destruido || vec == a || vec.Ardiendo || vec.CopaQuemada) continue;
				if (vec.Pos.DistanceSquaredTo(a.Pos) <= 4.8f * 4.8f)
				{
					IncendiarArbolEnPunto(vec.Pos + Vector3.Up * 1.4f, 10.0f, gestor, 2.6f);
				}
			}
			for (int j = 0; j < _carros.Count; j++)
			{
				var car = _carros[j];
				if (car.Explotado || car.Ardiendo) continue;
				if (car.Pos.DistanceSquaredTo(a.Pos) <= 4.2f * 4.2f)
				{
					AplicarDanoACarro(car, 45.0f, 3.8f, esBala: false, permiteIgnicionIncendiaria: true);
				}
			}
		}
	}

	private void DerribarPoste(PosteEstado p, GestorDestruccion gestor)
	{
		if (p.Derribado) return;
		p.Derribado = true;
		p.Cayendo = true;
		p.Rebotado = false;
		p.AnguloCaida = 0.02f;
		p.VelocidadCaida = 0.90f;
		PostesDerribados++;

		// Eje horizontal de caída (desviación natural ±26° respecto a la orientación del poste)
		float yawEje = p.Yaw + (float)GD.RandRange(-0.45, 0.45);
		p.EjeCaida = (Basis.FromEuler(new Vector3(0.0f, yawEje, 0.0f)) * Vector3.Right).Normalized();

		// Apagar el halo y cono de luz del alumbrado al cortarse la corriente (escala 0 en origen local sin deformar AABB)
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		p.MmHalo?.SetInstanceTransform(p.IndiceLocal, oculto);
		p.MmCono?.SetInstanceTransform(p.IndiceLocal, oculto);

		if (p.ColPoste != null && IsInstanceValid(p.ColPoste))
		{
			p.ColPoste.Disabled = true;
			p.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}

		if (!_postesCayendo.Contains(p))
			_postesCayendo.Add(p);

		ActualizarTransformPoste(p);
		if (p.TramosConectados != null && p.TramosConectados.Count > 0)
		{
			foreach (int idxTramo in p.TramosConectados)
				RecalcularTramoCable(_tramosCable[idxTramo]);
			RefrescarMallasCablesSucias();

			// Chispazo eléctrico azul-blanco al fracturarse la línea aérea
			Vector3 tope = p.Pos + Vector3.Up * 6.55f;
			gestor?.CrearPuffVfx(tope, Vector3.Up * 1.4f, 0.25f, 1.35f, 0.34f, new Color(0.58f, 0.88f, 1.0f, 0.96f), true);
			gestor?.CrearPuffVfx(tope + Vector3.Down * 0.4f, new Vector3((float)GD.RandRange(-1.8, 1.8), 0.6f, (float)GD.RandRange(-1.8, 1.8)), 0.18f, 0.95f, 0.28f, new Color(1.0f, 0.92f, 0.55f, 0.95f), true);
		}

		gestor?.CrearEscombrosPoste(p.Pos + new Vector3(0, 2.6f, 0));
	}

	private void ActualizarTransformPoste(PosteEstado p)
	{
		float t = Mathf.Clamp(p.AnguloCaida / AnguloCaidaPosteMax, 0.0f, 1.0f);
		Basis rotYaw = Basis.FromEuler(new Vector3(0.0f, p.Yaw, 0.0f));
		Basis rotActual = p.Derribado ? (new Basis(p.EjeCaida, p.AnguloCaida) * rotYaw) : rotYaw;
		Vector3 pivot = p.Pos + new Vector3(0.0f, 0.12f * t, 0.0f);
		Vector3 localPivot = pivot - p.ChunkOrigin;

		p.MmTubo?.SetInstanceTransform(p.IndiceLocal, new Transform3D(rotActual, localPivot));
		p.MmBrazo?.SetInstanceTransform(p.IndiceLocal, new Transform3D(rotActual, localPivot + rotActual * new Vector3(0.0f, 7.25f, -0.75f)));
		// Cuando el poste ya cayó y reposa en el suelo, alinear y reactivar su colisionador (salvo si la pickup de misión pasó por encima)
		if (p.Derribado && !p.Cayendo && !p.AplastadoPorPickup && p.ColPoste != null && IsInstanceValid(p.ColPoste))
		{
			p.ColPoste.Transform = new Transform3D(rotActual, pivot + rotActual * new Vector3(0.0f, 3.65f, 0.0f));
			p.ColPoste.Disabled = false;
			p.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		}
	}

	private void ActualizarPostesCayendo(float dt)
	{
		if (_postesCayendo.Count == 0) return;
		bool hayCablesSucios = false;

		for (int i = _postesCayendo.Count - 1; i >= 0; i--)
		{
			var p = _postesCayendo[i];
			if (!p.Cayendo)
			{
				_postesCayendo.RemoveAt(i);
				continue;
			}

			// Caída acelerada por gravedad rotacional (rápida y pesada como poste metálico real)
			p.VelocidadCaida += 6.8f * dt;
			p.AnguloCaida += p.VelocidadCaida * dt;

			if (p.AnguloCaida >= AnguloCaidaPosteMax)
			{
				p.AnguloCaida = AnguloCaidaPosteMax;
				if (!p.Rebotado)
				{
					p.Rebotado = true;
					p.VelocidadCaida = -p.VelocidadCaida * 0.20f;
					// Golpe contra el asfalto: polvo y último chispazo si llevaba cables
					Vector3 posTope = ObtenerPuntoAnclajePoste(p, 6.66f, 0.0f, 1.0f);
					_gestorPendiente?.CrearPuffVfx(posTope, Vector3.Up * 1.1f, 0.35f, 1.55f, 0.48f, new Color(0.55f, 0.53f, 0.49f, 0.65f), false);
					if (p.TramosConectados != null && p.TramosConectados.Count > 0)
						_gestorPendiente?.CrearPuffVfx(posTope, Vector3.Up * 1.5f, 0.20f, 1.15f, 0.26f, new Color(0.62f, 0.90f, 1.0f, 0.95f), true);
				}
				else
				{
					p.VelocidadCaida = 0.0f;
					p.Cayendo = false;
					_postesCayendo.RemoveAt(i);
				}
			}

			ActualizarTransformPoste(p);
			if (p.TramosConectados != null && p.TramosConectados.Count > 0)
			{
				foreach (int idxTramo in p.TramosConectados)
					RecalcularTramoCable(_tramosCable[idxTramo]);
				hayCablesSucios = true;
			}
		}

		if (hayCablesSucios)
			RefrescarMallasCablesSucias();
	}

	private static Vector3 ObtenerPuntoAnclajePoste(PosteEstado p, float hLinea, float zLocalCruceta, float tCaida)
	{
		Basis rotYaw = Basis.FromEuler(new Vector3(0.0f, p.Yaw, 0.0f));
		Vector3 localAnclaje = new Vector3(0.0f, hLinea, zLocalCruceta);
		if (!p.Derribado)
			return p.Pos + rotYaw * localAnclaje;

		Basis rotActual = new Basis(p.EjeCaida, p.AnguloCaida) * rotYaw;
		Vector3 pivot = p.Pos + new Vector3(0.0f, 0.12f * tCaida, 0.0f);
		Vector3 pt = pivot + rotActual * localAnclaje;
		float minY = p.Pos.Y + 0.09f;
		if (pt.Y < minY) pt.Y = minY;
		return pt;
	}

	private void RecalcularTramoCable(TramoCableEstado tramo)
	{
		if (tramo == null || tramo.Chunk == null || tramo.Chunk.Verts == null) return;

		PosteEstado pAState = _postes[tramo.PosteA];
		PosteEstado pBState = _postes[tramo.PosteB];
		float tA = pAState.Derribado ? Mathf.Clamp(pAState.AnguloCaida / AnguloCaidaPosteMax, 0.0f, 1.0f) : 0.0f;
		float tB = pBState.Derribado ? Mathf.Clamp(pBState.AnguloCaida / AnguloCaidaPosteMax, 0.0f, 1.0f) : 0.0f;
		bool aCaido = pAState.Derribado;
		bool bCaido = pBState.Derribado;
		float fallMax = Mathf.Max(tA, tB);
		float fallMin = Mathf.Min(tA, tB);

		// Cinta ligeramente más gruesa en móvil para eliminar aliasing sub-píxel (cero segmentos "cortados" flotando)
		float halfW = _esMovil ? 0.038f : 0.030f;
		const int vertsPorCinta = (CableSegs + 1) * 2;
		const int vertsPorLinea = vertsPorCinta * 2;
		Vector3 chunkOrigin = tramo.Chunk.ChunkOrigin;
		Vector3[] verts = tramo.Chunk.Verts;

		for (int linea = 0; linea < CableLineas; linea++)
		{
			// Anclaje exacto en los 3 aisladores sobre la cruceta del poste (central ligeramente elevado)
			float hLinea = linea == 1 ? 6.68f : 6.62f;
			float latOff = (linea - 1) * 0.26f;

			Vector3 ptA = ObtenerPuntoAnclajePoste(pAState, hLinea, latOff * tramo.SignCrucetaA, tA);
			Vector3 ptB = ObtenerPuntoAnclajePoste(pBState, hLinea, latOff * tramo.SignCrucetaB, tB);

			// Si solo un poste cayó hacia afuera, evitar estiramiento irreal: el cable se zafa del aislador y cae en la calle
			if (aCaido && !bCaido)
			{
				Vector2 dHor = new Vector2(ptA.X - ptB.X, ptA.Z - ptB.Z);
				float maxReach = tramo.Dist + 1.25f;
				if (dHor.Length() > maxReach)
				{
					dHor = dHor.Normalized() * maxReach;
					ptA = new Vector3(ptB.X + dHor.X, Mathf.Max(pAState.Pos.Y + 0.09f, ptA.Y), ptB.Z + dHor.Y);
				}
			}
			else if (!aCaido && bCaido)
			{
				Vector2 dHor = new Vector2(ptB.X - ptA.X, ptB.Z - ptA.Z);
				float maxReach = tramo.Dist + 1.25f;
				if (dHor.Length() > maxReach)
				{
					dHor = dHor.Normalized() * maxReach;
					ptB = new Vector3(ptA.X + dHor.X, Mathf.Max(pBState.Pos.Y + 0.09f, ptB.Y), ptA.Z + dHor.Y);
				}
			}

			// Catenaria normal si ambos postes están en pie; caída floja/colgante si uno o ambos cayeron
			float sagObj = (aCaido && bCaido)
				? Mathf.Lerp(tramo.SagNormal, 2.4f, fallMax)
				: Mathf.Lerp(tramo.SagNormal, Mathf.Clamp(tramo.Dist * 0.115f, 1.85f, 3.60f), fallMax);

			int baseH = tramo.VertBase + linea * vertsPorLinea;
			int baseV = baseH + vertsPorCinta;

			for (int s = 0; s <= CableSegs; s++)
			{
				float u = (float)s / CableSegs;
				float sag = 4.0f * u * (1.0f - u) * sagObj;
				Vector3 pt = ptA.Lerp(ptB, u) + Vector3.Down * sag;

				if (aCaido || bCaido)
				{
					// Apoyar el cable caído sobre la calzada sin atravesar el asfalto
					float sueloY = Mathf.Lerp(pAState.Pos.Y, pBState.Pos.Y, u) + 0.075f + linea * 0.014f;
					if (pt.Y < sueloY)
						pt.Y = sueloY;

					// Ondulación natural de cables tendidos en el suelo cuando ambos postes del tramo caen
					if (fallMin > 0.01f)
					{
						float onda = Mathf.Sin(u * Mathf.Pi * 2.0f + linea * 1.35f) * 0.24f * fallMin * (4.0f * u * (1.0f - u));
						pt += tramo.SideDir * onda;
					}
				}

				Vector3 ptLoc = pt - chunkOrigin;
				int vh = baseH + s * 2;
				verts[vh] = ptLoc - tramo.SideDir * halfW;
				verts[vh + 1] = ptLoc + tramo.SideDir * halfW;

				int vv = baseV + s * 2;
				verts[vv] = ptLoc - Vector3.Up * halfW;
				verts[vv + 1] = ptLoc + Vector3.Up * halfW;
			}
		}

		tramo.Chunk.Sucio = true;
	}

	private void RefrescarMallasCablesSucias()
	{
		for (int i = 0; i < _chunksCables.Count; i++)
		{
			var ch = _chunksCables[i];
			if (!ch.Sucio || ch.Mesh == null || ch.Verts == null || ch.Indices == null || ch.Indices.Length < 3) continue;
			ch.Sucio = false;
			var arrays = new Godot.Collections.Array();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = ch.Verts;
			arrays[(int)Mesh.ArrayType.Index] = ch.Indices;
			ch.Mesh.ClearSurfaces();
			ch.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		}
	}

	private void DerribarSemaforo(SemaforoEstado s, GestorDestruccion gestor)
	{
		if (s.Derribado) return;
		s.Derribado = true;
		SemaforosDerribados++;

		if (s.Nodo != null && IsInstanceValid(s.Nodo))
		{
			s.Nodo.Rotation = new Vector3(Mathf.DegToRad(84.0f), s.Yaw + (float)GD.RandRange(-0.4, 0.4), 0.0f);
			s.Nodo.Position = s.Pos + new Vector3(0, 0.28f, 0);
		}
		if (s.LentesRojas != null) foreach (var m in s.LentesRojas) if (m != null) m.MaterialOverride = _matSemRojoOff;
		if (s.LentesAmbar != null) foreach (var m in s.LentesAmbar) if (m != null) m.MaterialOverride = _matSemAmbarOff;
		if (s.LentesVerdes != null) foreach (var m in s.LentesVerdes) if (m != null) m.MaterialOverride = _matSemVerdeOff;

		if (s.ColPoste != null && IsInstanceValid(s.ColPoste) && s.Nodo != null && IsInstanceValid(s.Nodo))
		{
			if (s.AplastadoPorPickup)
			{
				s.ColPoste.Disabled = true;
				s.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			}
			else
			{
				// Mantener el poste del semáforo caído como objeto físico sólido sobre el suelo (no atravesable por el jugador)
				Basis bCaido = s.Nodo.Basis;
				s.ColPoste.Transform = new Transform3D(bCaido, s.Nodo.Position + bCaido * new Vector3(0.0f, 3.1f, 0.0f));
				s.ColPoste.Disabled = false;
				s.ColPoste.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			}
		}
		if (s.ColBrazo != null && IsInstanceValid(s.ColBrazo))
		{
			s.ColBrazo.Disabled = true;
			s.ColBrazo.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}

		gestor?.CrearEscombrosPoste(s.Pos + new Vector3(0, 2.8f, 0));
	}

	private void AplicarDanoASurtidor(SurtidorEstado s, float dano, float retardoSiMuere)
	{
		if (s.Explotado) return;
		s.Hp -= dano;

		if (!s.Ardiendo && s.Hp <= 22.0f)
		{
			s.Ardiendo = true;
			s.MechaExplosion = s.Hp <= 0.0f ? retardoSiMuere : (float)GD.RandRange(0.40, 0.85);
			if (!_surtidoresArdiendo.Contains(s)) _surtidoresArdiendo.Add(s);
		}
		else if (s.Ardiendo && s.Hp <= 0.0f && s.MechaExplosion > retardoSiMuere)
		{
			s.MechaExplosion = retardoSiMuere;
		}
	}

	private void DetonarSurtidor(SurtidorEstado s)
	{
		if (s.Explotado) return;
		s.Explotado = true;
		s.Ardiendo = false;
		SurtidoresExplotados++;

		var matCarbon = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.07f, 0.08f), Roughness = 0.96f };
		if (s.CuerpoMesh != null && IsInstanceValid(s.CuerpoMesh))
		{
			s.CuerpoMesh.MaterialOverride = matCarbon;
			s.CuerpoMesh.Scale = new Vector3(1.15f, 0.26f, 1.15f);
			s.CuerpoMesh.Position = new Vector3(0, 0.28f, 0);
		}
		if (s.PantallaMesh != null && IsInstanceValid(s.PantallaMesh))
		{
			s.PantallaMesh.Visible = false;
		}
		if (s.IslaMesh != null && IsInstanceValid(s.IslaMesh))
		{
			s.IslaMesh.MaterialOverride = matCarbon;
		}
		if (s.ColSurtidor != null && IsInstanceValid(s.ColSurtidor))
		{
			s.ColSurtidor.Disabled = true;
			s.ColSurtidor.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}

		// Propagar ignición por las tuberías de combustible a los demás surtidores y a los tanques subterráneos
		bool silenciarPorColosal = false;
		if (s.Estacion != null && !s.Estacion.CisternaDetonada)
		{
			IniciarMechaCisterna(s.Estacion, 0.80f);
			silenciarPorColosal = s.Estacion.AudioColosalIniciado;
			foreach (var otro in s.Estacion.Surtidores)
			{
				if (otro != s && !otro.Explotado)
				{
					otro.Hp = 0.0f;
					otro.Ardiendo = true;
					otro.MechaExplosion = 9.9f;
					if (!_surtidoresArdiendo.Contains(otro)) _surtidoresArdiendo.Add(otro);
				}
			}
		}
		else if (s.Estacion != null && s.Estacion.AudioColosalIniciado)
		{
			silenciarPorColosal = true;
		}

		Vector3 epicentro = s.Pos + new Vector3(0, 1.15f, 0);
		_gestorPendiente?.CrearEscombrosExplosionCarro(epicentro);
		_gestorPendiente?.DetonarExplosion(epicentro, radio: 15.5f, danoMax: 300.0f, fuerzaImpulso: 24.0f, GestorDestruccion.OrigenExplosion.Carro, silenciarAudio: silenciarPorColosal);
	}

	private void IniciarMechaCisterna(EstacionServicioEstado est, float retardo)
	{
		if (est == null || est.CisternaDetonada) return;
		if (!est.CisternaIniciada)
		{
			est.CisternaIniciada = true;
			// 0.80s para sincronizar el silbido Doppler de aproximación (0.0-0.8s) con el impacto y detonación principal (0.8s)
			est.MechaCisterna = Mathf.Max(0.80f, retardo);
			est.AcumFuegoPrevio = 0.0f;
			if (!_estacionesActivas.Contains(est)) _estacionesActivas.Add(est);
			_gestorPendiente?.MostrarAlertaCombate("⚠ ¡FUGA EN TANQUES SUBTERRÁNEOS DE GASOLINERA — DETONACIÓN COLOSAL INMINENTE!", 2.4f);

			// Reproducir desde 0.0s el audio cinematográfico completo explosion_gasolinera.wav (4 capas + gritos)
			if (!est.AudioColosalIniciado && _gestorPendiente?.Audio != null)
			{
				est.AudioColosalIniciado = true;
				float factorDist = CalcularFactorDistanciaJugador(est.Centro, 0.012f);
				_gestorPendiente.Audio.ReproducirExplosionColosal(factorDist, 0.0f);
			}

			// Llamarada presurizada inicial brotando desde las bocas de cisterna subterráneas
			if (_gestorPendiente != null)
			{
				foreach (var boca in est.PosBocasCisterna)
				{
					_gestorPendiente.CrearPuffVfx(boca + Vector3.Up * 0.4f, Vector3.Up * 9.0f, 0.65f, 3.8f, 0.42f, new Color(1.0f, 0.62f, 0.12f, 0.96f), true);
				}
			}
		}
		else if (est.MechaCisterna > retardo && !est.AudioColosalIniciado)
		{
			est.MechaCisterna = retardo;
		}
	}

	private float CalcularFactorDistanciaJugador(Vector3 pos, float decaimiento)
	{
		var mundo = GetParent() as Mundo;
		var jug = mundo?.GetNodeOrNull<Jugador>("Jugador");
		float dist = jug != null ? jug.GlobalPosition.DistanceTo(pos) : 18.0f;
		return 1.0f / (1.0f + dist * decaimiento);
	}

	/// <summary>
	/// Detonación catastrófica de los tanques subterráneos de combustible de la estación de servicio:
	/// vuela el techo canopy, quiebra las 4 columnas, derriba el tótem, crea cráter en llamas y desata onda expansiva colosal de 38 m.
	/// </summary>
	private void DetonarCisternaEstacion(EstacionServicioEstado est)
	{
		if (est == null || est.CisternaDetonada) return;
		est.CisternaDetonada = true;
		est.CisternaIniciada = false;
		est.FuegoResidualTimer = 240.0f; // 4 minutos reales de incendio progresivo
		est.AcumFuegoResidual = 0.0f;

		var matAceroCarbon = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.94f, Metallic = 0.30f };
		var matFranjaQuemada = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.07f, 0.06f), Roughness = 0.88f, Metallic = 0.22f };

		// 1. Desactivar colisión del techo canopy y partirlo en 2 mitades que colapsan inclinadas sobre las columnas
		if (est.ColCanopy != null && IsInstanceValid(est.ColCanopy))
		{
			est.ColCanopy.Disabled = true;
			est.ColCanopy.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}
		static void ChamuscarMitadCanopy(Node3D mitad, StandardMaterial3D matAcero, StandardMaterial3D matFranja)
		{
			if (mitad == null || !IsInstanceValid(mitad)) return;
			foreach (Node h in mitad.GetChildren())
			{
				if (h is MeshInstance3D mi)
				{
					mi.MaterialOverride = mi.Name == "FranjaRoja" ? matFranja : matAcero;
				}
			}
		}
		ChamuscarMitadCanopy(est.CanopyMitadIzq, matAceroCarbon, matFranjaQuemada);
		ChamuscarMitadCanopy(est.CanopyMitadDer, matAceroCarbon, matFranjaQuemada);

		est.CanopyColapsando = true;
		est.CanopyColapsoT = 0.0f;
		float mitadL = est.Largo * 0.5f;
		est.PosIniIzq = est.CanopyMitadIzq != null ? est.CanopyMitadIzq.Position : new Vector3(-mitadL * 0.5f, est.Alto, 0.0f);
		est.PosIniDer = est.CanopyMitadDer != null ? est.CanopyMitadDer.Position : new Vector3(mitadL * 0.5f, est.Alto, 0.0f);
		est.PosFinIzq = new Vector3(-mitadL * 0.5f - 0.65f, 1.55f, 0.25f);
		est.PosFinDer = new Vector3(mitadL * 0.5f + 0.65f, 1.48f, -0.22f);
		est.RotFinIzq = new Vector3(0.14f, 0.06f, -0.44f);
		est.RotFinDer = new Vector3(-0.12f, -0.05f, 0.48f);

		// 2. Partir y doblar hacia afuera las 4 columnas de acero (quedan muñones retorcidos y ennegrecidos)
		for (int i = 0; i < est.Columnas.Count; i++)
		{
			var col = est.Columnas[i];
			if (col.Col != null && IsInstanceValid(col.Col))
			{
				col.Col.Disabled = true;
				col.Col.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			}
			if (col.Mesh != null && IsInstanceValid(col.Mesh))
			{
				float fracH = 0.20f + (i % 2) * 0.09f;
				float angTiltX = (col.LocalPos.Z >= 0.0f ? 1.0f : -1.0f) * (0.28f + (i % 3) * 0.08f);
				float angTiltZ = (col.LocalPos.X >= 0.0f ? -1.0f : 1.0f) * (0.26f + ((i + 1) % 3) * 0.07f);
				col.Mesh.MaterialOverride = matAceroCarbon;
				col.Mesh.Scale = new Vector3(1.12f, fracH, 1.12f);
				col.Mesh.Position = new Vector3(col.LocalPos.X, est.Alto * fracH * 0.42f, col.LocalPos.Z);
				col.Mesh.Rotation = new Vector3(angTiltX, 0.0f, angTiltZ);
			}
		}

		// 3. Programar explosión visual en cadena de los 4 surtidores (cada 0.43s, sincronizada con la capa 3 del audio)
		est.IndiceCadenaSurtidor = 0;
		est.TimerSurtidoresCadena = 0.42f;
		// 4. Programar estampida de gente corriendo nerviosa con brazos arriba exactamente 3.0 segundos después
		est.PanicoProgramado = true;
		est.TimerPanico = 3.0f;

		// 5. Crear gran cráter calcinado con núcleo incandescente de combustible sobre la pista de la gasolinera
		if (est.NodoRaiz != null && IsInstanceValid(est.NodoRaiz))
		{
			var matCrater = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.04f, 0.04f, 0.05f, 0.94f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				Roughness = 0.98f
			};
			est.NodoRaiz.AddChild(new MeshInstance3D
			{
				Name = "CraterCalcinadoGasolinera",
				Mesh = new CylinderMesh { TopRadius = Mathf.Min(est.Largo * 0.42f, 9.5f), BottomRadius = Mathf.Min(est.Largo * 0.45f, 10.2f), Height = 0.08f, RadialSegments = 16, Rings = 1 },
				Position = new Vector3(0, 0.06f, 0),
				Scale = new Vector3(1.18f, 1.0f, 0.78f),
				MaterialOverride = matCrater,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});

			est.MatBrasasCrater = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.36f, 0.05f, 0.92f),
				EmissionEnabled = true,
				Emission = new Color(1.0f, 0.40f, 0.06f),
				EmissionEnergyMultiplier = 3.2f,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			};
			est.NodoRaiz.AddChild(new MeshInstance3D
			{
				Name = "BrasasCisternaSubterranea",
				Mesh = new CylinderMesh { TopRadius = 4.6f, BottomRadius = 5.2f, Height = 0.06f, RadialSegments = 14, Rings = 1 },
				Position = new Vector3(0, 0.11f, 0),
				Scale = new Vector3(1.25f, 1.0f, 0.72f),
				MaterialOverride = est.MatBrasasCrater,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// 6. Sistema Visual Monumental Low Poly (icospheres facetadas, onda 50m por 3 zonas, escombros 0-física y fuego 4 min + humo 70m)
		Vector3 epicentro = est.Centro + Vector3.Up * 1.8f;
		var posSurtidores = new List<Vector3>(est.Surtidores.Count);
		foreach (var s in est.Surtidores) posSurtidores.Add(s.Pos);

		var vfx = new ExplosionGasolineraVfx();
		AddChild(vfx);
		vfx.Inicializar(est.Centro, est.Rot, est.Largo, est.Ancho, est.Alto, posSurtidores, (zona, radioZ) => ProcesarZonaOndaGasolinera(est, zona, radioZ));
		est.VfxMonumental = vfx;

		// 7. Detonación central en Zona 1 (24m para dañar estructura adyacente; Zonas 2 y 3 se disparan progresivamente por la onda de 50m)
		_gestorPendiente?.DetonarExplosion(
			epicentro,
			radio: 24.0f,
			danoMax: 720.0f,
			fuerzaImpulso: 54.0f,
			GestorDestruccion.OrigenExplosion.GasolineraColosal,
			silenciarAudio: est.AudioColosalIniciado
		);

		TelemetriaLive.Info("GASOLINERA", $"DETONACIÓN MONUMENTAL en ({est.Centro.X:F1},{est.Centro.Y:F1},{est.Centro.Z:F1}) — Canopy en 2 mitades colapsado, onda 50m e incendio 4 min.");
	}

	private void ProcesarZonaOndaGasolinera(EstacionServicioEstado est, int zona, float radioZona)
	{
		if (est == null || _gestorPendiente == null) return;
		Vector3 epicentro = est.Centro + Vector3.Up * 1.2f;
		var mundo = GetParent() as Mundo;

		if (zona == 1)
		{
			// Zona 1 (0 - 15 m): autos en los surtidores/vehículos urbanos cercanos reciben impacto térmico y detonan
			mundo?.Vehiculos?.AplicarExplosionAVehiculos(epicentro, 17.5f, 260.0f, 18.0f, _gestorPendiente, GestorDestruccion.OrigenExplosion.GasolineraColosal);
			foreach (var c in _carros)
			{
				if (c.Explotado) continue;
				float d = (c.Pos - est.Centro).Length();
				if (d <= 16.5f)
				{
					AplicarDanoACarro(c, 220.0f, (float)GD.RandRange(0.45, 1.25));
				}
			}
		}
		else if (zona == 2)
		{
			// Zona 2 (15 - 35 m): tumba semáforos de la esquina, postes, árboles, derriba el tótem e incendia autos/bus alrededor
			mundo?.Vehiculos?.AplicarExplosionAVehiculos(epicentro, 36.5f, 210.0f, 20.0f, _gestorPendiente, GestorDestruccion.OrigenExplosion.GasolineraColosal);
			AplicarExplosionAArbolesYPostes(epicentro, 36.0f, 380.0f, _gestorPendiente);
			AplicarExplosionATechos(epicentro, 34.0f, 340.0f, 28.0f, _gestorPendiente);

			if (!est.TotemDerribadoPorOnda)
			{
				est.TotemDerribadoPorOnda = true;
				if (est.ColTotem != null && IsInstanceValid(est.ColTotem))
				{
					est.ColTotem.Disabled = true;
					est.ColTotem.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				}
				if (est.NodoTotem != null && IsInstanceValid(est.NodoTotem))
				{
					var matAceroCarbon = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.94f, Metallic = 0.30f };
					est.NodoTotem.Position = est.PosTotem + new Vector3(0.0f, 0.25f, 0.0f);
					est.NodoTotem.Rotation = new Vector3(Mathf.DegToRad(84.0f), est.Yaw + 0.35f, Mathf.DegToRad(14.0f));
					foreach (Node h in est.NodoTotem.GetChildren())
					{
						if (h is MeshInstance3D miT) miT.MaterialOverride = matAceroCarbon;
					}
				}
			}

			foreach (var c in _carros)
			{
				if (c.Explotado) continue;
				float d = (c.Pos - est.Centro).Length();
				if (d > 16.5f && d <= 36.5f)
				{
					AplicarDanoACarro(c, 190.0f, (float)GD.RandRange(1.15, 2.95));
				}
			}
		}
		else if (zona == 3)
		{
			// Zona 3 (35 - 50 m): revienta vidrios y sacude interiores de edificios vecinos en La Coromoto sin borrar cuadras enteras
			mundo?.Interiores?.AplicarExplosionEnInteriores(epicentro, 50.0f, 95.0f, 12.0f);
			NotificarExplosionACiviles(epicentro, 50.0f);
		}
	}

	/// <summary>
	/// Genera parches realistas e "inocentes" en calles, talleres, patios y esquinas de La Coromoto:
	/// charcos de agua, manchas de grasa/aceite (especialmente cerca de Clínica del Rin, gasolinera y carros)
	/// y parches de lodo/barro. Usa solo 3 MultiMesh (3 draw calls totales).
	/// </summary>
	public void ConstruirSuperficiesResbalosas(Mundo mundo)
	{
		_mundoRef = mundo;
		_parchesSuperficie.Clear();
		if (mundo == null) return;

		var rng = new Random(51904);
		var ptsCalle = mundo.ObtenerPuntosSpawnCalles();
		var lms = mundo.ObtenerLandmarks();

		var charcos = new List<ParcheSuperficie>(64);
		var grasas = new List<ParcheSuperficie>(48);
		var lodos = new List<ParcheSuperficie>(48);

		bool MuyCercaDeOtro(Vector3 pos, float minDist)
		{
			float minSq = minDist * minDist;
			foreach (var p in _parchesSuperficie)
			{
				float dx = p.Pos.X - pos.X;
				float dz = p.Pos.Z - pos.Z;
				if (dx * dx + dz * dz < minSq) return true;
			}
			return false;
		}

		void IntentarAgregar(Vector3 basePos, TipoSuperficiePeligro tipo, float rMin, float rMax, float minSep)
		{
			if (MuyCercaDeOtro(basePos, minSep)) return;
			float y = mundo.ObtenerAlturaSuelo(basePos.X, basePos.Z) + 0.045f;
			float rx = rMin + (float)rng.NextDouble() * (rMax - rMin);
			float rz = rx * (0.68f + (float)rng.NextDouble() * 0.45f);
			var ps = new ParcheSuperficie
			{
				Pos = new Vector3(basePos.X, y, basePos.Z),
				RadioX = rx,
				RadioZ = rz,
				Yaw = (float)(rng.NextDouble() * Math.PI * 2.0),
				Tipo = tipo
			};
			_parchesSuperficie.Add(ps);
			if (tipo == TipoSuperficiePeligro.CharcoAgua) charcos.Add(ps);
			else if (tipo == TipoSuperficiePeligro.GrasaAceite) grasas.Add(ps);
			else lodos.Add(ps);
		}

		// 1. Manchas de aceite/grasa realistas cerca de Clínica del Rin, Bomba de Gasolina y carros estacionados
		if (lms != null)
		{
			foreach (var lm in lms)
			{
				string nm = (lm.Nombre ?? "").ToLowerInvariant();
				if (nm.Contains("rin") || nm.Contains("bomba"))
				{
					for (int k = 0; k < 4; k++)
					{
						var pt = mundo.BuscarPuntoCalleDespejado(lm.Posicion, 3.0f, 22.0f, 1.5f);
						if (pt.HasValue)
						{
							IntentarAgregar(pt.Value + new Vector3((float)(rng.NextDouble() * 4 - 2), 0, (float)(rng.NextDouble() * 4 - 2)),
								TipoSuperficiePeligro.GrasaAceite, 1.55f, 2.75f, 6.5f);
						}
					}
				}
				else if (nm.Contains("casa #70") || nm.Contains("fetraragua"))
				{
					// Un par de charcos y un parche de lodo/grasa cercanos a la zona inicial para que la calle se sienta viva
					var ptA = mundo.BuscarPuntoCalleDespejado(lm.Posicion + new Vector3(12, 0, 8), 2.0f, 24.0f, 1.5f);
					if (ptA.HasValue) IntentarAgregar(ptA.Value, TipoSuperficiePeligro.CharcoAgua, 2.3f, 3.5f, 8.0f);
					var ptG = mundo.BuscarPuntoCalleDespejado(lm.Posicion + new Vector3(-16, 0, 14), 2.0f, 26.0f, 1.5f);
					if (ptG.HasValue) IntentarAgregar(ptG.Value, TipoSuperficiePeligro.GrasaAceite, 1.6f, 2.5f, 8.0f);
					var ptL = mundo.BuscarPuntoCalleDespejado(lm.Posicion + new Vector3(22, 0, -14), 2.0f, 28.0f, 1.5f);
					if (ptL.HasValue) IntentarAgregar(ptL.Value, TipoSuperficiePeligro.Lodo, 2.2f, 3.4f, 8.0f);
				}
			}
		}

		// Manchas de aceite goteado junto a algunos carros parqueados
		for (int i = 0; i < _carros.Count && grasas.Count < 38; i += Math.Max(1, _carros.Count / 28))
		{
			var c = _carros[i];
			Vector3 off = new Vector3((float)(rng.NextDouble() * 3.0 - 1.5), 0, (float)(rng.NextDouble() * 3.0 - 1.5));
			IntentarAgregar(c.Pos + off, TipoSuperficiePeligro.GrasaAceite, 1.35f, 2.35f, 16.0f);
		}

		// 2. Charcos de agua y parches de lodo distribuidos orgánicamente en calles y bordes de La Coromoto
		if (ptsCalle != null && ptsCalle.Count > 0)
		{
			int intentos = Math.Min(ptsCalle.Count * 2, 420);
			for (int k = 0; k < intentos && (charcos.Count < 58 || lodos.Count < 44 || grasas.Count < 42); k++)
			{
				Vector3 pt = ptsCalle[rng.Next(ptsCalle.Count)];
				Vector3 jitter = new Vector3((float)(rng.NextDouble() * 5.2 - 2.6), 0, (float)(rng.NextDouble() * 5.2 - 2.6));
				double roll = rng.NextDouble();
				if (roll < 0.48 && charcos.Count < 58)
				{
					IntentarAgregar(pt + jitter, TipoSuperficiePeligro.CharcoAgua, 2.0f, 3.9f, 18.0f);
				}
				else if (roll < 0.82 && lodos.Count < 44)
				{
					IntentarAgregar(pt + jitter * 1.35f, TipoSuperficiePeligro.Lodo, 2.1f, 3.8f, 20.0f);
				}
				else if (grasas.Count < 42)
				{
					IntentarAgregar(pt + jitter * 0.8f, TipoSuperficiePeligro.GrasaAceite, 1.45f, 2.55f, 22.0f);
				}
			}
		}

		CrearMultiMeshParches("CharcosAgua_MM", charcos, new StandardMaterial3D
		{
			AlbedoColor = new Color(0.10f, 0.16f, 0.24f, 0.62f),
			Roughness = 0.06f,
			Metallic = 0.16f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		});
		CrearMultiMeshParches("ManchasGrasa_MM", grasas, new StandardMaterial3D
		{
			AlbedoColor = new Color(0.05f, 0.06f, 0.10f, 0.80f),
			Roughness = 0.05f,
			Metallic = 0.38f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		});
		CrearMultiMeshParches("ParchesLodo_MM", lodos, new StandardMaterial3D
		{
			AlbedoColor = new Color(0.24f, 0.16f, 0.09f, 0.78f),
			Roughness = 0.42f,
			Metallic = 0.02f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		});

		TelemetriaLive.Info("SUPERFICIES", $"Superficies resbalosas generadas: {charcos.Count} charcos, {grasas.Count} manchas de grasa/aceite, {lodos.Count} parches de lodo (3 draw calls).");
	}

	private void CrearMultiMeshParches(string nombre, List<ParcheSuperficie> lista, StandardMaterial3D mat)
	{
		if (lista == null || lista.Count == 0) return;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new CylinderMesh { TopRadius = 1.0f, BottomRadius = 1.0f, Height = 0.032f, RadialSegments = _esMovil ? 8 : 14, Rings = 1 },
			InstanceCount = lista.Count
		};
		for (int i = 0; i < lista.Count; i++)
		{
			var p = lista[i];
			Basis b = Basis.FromEuler(new Vector3(0.0f, p.Yaw, 0.0f)).Scaled(new Vector3(p.RadioX, 1.0f, p.RadioZ));
			mm.SetInstanceTransform(i, new Transform3D(b, p.Pos));
		}
		AddChild(new MultiMeshInstance3D
		{
			Name = nombre,
			Multimesh = mm,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
	}

	/// <summary>
	/// Evalúa las propiedades físicas reales de agarre, resbalón y rodadura bajo <paramref name="pos"/>
	/// combinando parches locales (aceite/grasa, charcos, lodo) y la humedad del asfalto por lluvia.
	/// </summary>
	public InfoSuperficie EvaluarSuperficieEn(Vector3 pos, float humedadLluvia)
	{
		// Verificar si está a nivel de calle/terreno exterior (pisos altos de edificios están secos por dentro)
		float yTerreno = _mundoRef != null ? _mundoRef.ObtenerAlturaSuelo(pos.X, pos.Z) : pos.Y;
		bool enNivelCalle = Mathf.Abs(pos.Y - yTerreno) <= 2.4f;

		if (enNivelCalle && _parchesSuperficie.Count > 0)
		{
			for (int i = 0; i < _parchesSuperficie.Count; i++)
			{
				var p = _parchesSuperficie[i];
				if (Mathf.Abs(pos.Y - p.Pos.Y) > 1.8f) continue;
				float dx = pos.X - p.Pos.X;
				float dz = pos.Z - p.Pos.Z;
				float maxR = Mathf.Max(p.RadioX, p.RadioZ);
				if (dx * dx + dz * dz > maxR * maxR) continue;

				// Comprobar dentro de la elipse rotada del parche
				float c = Mathf.Cos(-p.Yaw);
				float s = Mathf.Sin(-p.Yaw);
				float lx = (dx * c - dz * s) / Mathf.Max(0.2f, p.RadioX);
				float lz = (dx * s + dz * c) / Mathf.Max(0.2f, p.RadioZ);
				if (lx * lx + lz * lz > 1.0f) continue;

				float extraLluvia = Mathf.Clamp(humedadLluvia * 0.16f, 0.0f, 0.16f);
				return p.Tipo switch
				{
					TipoSuperficiePeligro.GrasaAceite => new InfoSuperficie(
						TipoSuperficiePeligro.GrasaAceite,
						Mathf.Max(0.18f, 0.24f - extraLluvia * 0.4f),
						Mathf.Min(0.98f, 0.88f + extraLluvia * 0.5f),
						0.96f,
						"GRASA / ACEITE"),
					TipoSuperficiePeligro.Lodo => new InfoSuperficie(
						TipoSuperficiePeligro.Lodo,
						Mathf.Max(0.32f, 0.44f - extraLluvia * 0.6f),
						Mathf.Min(0.84f, 0.58f + extraLluvia),
						0.72f - extraLluvia * 0.4f,
						"LODO"),
					_ => new InfoSuperficie(
						TipoSuperficiePeligro.CharcoAgua,
						Mathf.Max(0.40f, 0.52f - extraLluvia * 0.5f),
						Mathf.Min(0.75f, 0.48f + extraLluvia),
						0.92f,
						"CHARCO DE AGUA")
				};
			}
		}

		if (enNivelCalle)
		{
			float nivelInund = _mundoRef?.Clima?.NivelInundacion ?? 0.0f;
			if (nivelInund > 0.22f)
			{
				return new InfoSuperficie(
					TipoSuperficiePeligro.CharcoAgua,
					Mathf.Lerp(0.56f, 0.36f, nivelInund),
					Mathf.Lerp(0.46f, 0.78f, nivelInund),
					Mathf.Lerp(0.92f, 0.74f, nivelInund),
					"CALLE INUNDADA");
			}
		}

		if (enNivelCalle && humedadLluvia > 0.12f)
		{
			float agarre = Mathf.Lerp(1.0f, 0.60f, humedadLluvia);
			float riesgo = humedadLluvia * 0.34f;
			return new InfoSuperficie(TipoSuperficiePeligro.AsfaltoMojado, agarre, riesgo, 0.96f, "ASFALTO MOJADO");
		}

		return new InfoSuperficie(TipoSuperficiePeligro.Ninguna, 1.0f, 0.0f, 1.0f, "");
	}

	/// <summary>
	/// Evalúa el calor térmico real (0 = frío, ~1..1.85 = dentro de llamas vivas) proveniente de
	/// carros en llamas, surtidores ardiendo e incendios activos de estaciones de servicio.
	/// </summary>
	public float EvaluarCalorAmbiental(Vector3 punto, out Vector3 origenFuego, out string fuente)
	{
		float maxCalor = 0.0f;
		origenFuego = Vector3.Zero;
		fuente = "";

		foreach (var c in _carrosArdiendo)
		{
			if (c == null || c.Explotado || !c.Ardiendo) continue;
			Vector3 posF = c.Pos + Vector3.Up * 0.95f;
			const float radio = 3.8f;
			float dSq = punto.DistanceSquaredTo(posF);
			if (dSq >= radio * radio) continue;
			float falloff = Mathf.Pow(1.0f - Mathf.Sqrt(dSq) / radio, 1.3f);
			float calor = falloff * 1.15f;
			if (calor > maxCalor)
			{
				maxCalor = calor;
				origenFuego = posF;
				fuente = "vehículo en llamas";
			}
		}

		foreach (var s in _surtidoresArdiendo)
		{
			if (s == null || s.Explotado || !s.Ardiendo) continue;
			Vector3 posF = s.Pos + Vector3.Up * 1.05f;
			const float radio = 4.2f;
			float dSq = punto.DistanceSquaredTo(posF);
			if (dSq >= radio * radio) continue;
			float falloff = Mathf.Pow(1.0f - Mathf.Sqrt(dSq) / radio, 1.3f);
			float calor = falloff * 1.35f;
			if (calor > maxCalor)
			{
				maxCalor = calor;
				origenFuego = posF;
				fuente = "surtidor de gasolina en llamas";
			}
		}

		foreach (var a in _arbolesArdiendo)
		{
			if (a == null || a.Destruido || !a.Ardiendo) continue;
			Vector3 posF = a.Pos + Vector3.Up * (a.EsPalmera ? 2.4f : 1.8f);
			const float radio = 4.5f;
			float dSq = punto.DistanceSquaredTo(posF);
			if (dSq >= radio * radio) continue;
			float falloff = Mathf.Pow(1.0f - Mathf.Sqrt(dSq) / radio, 1.25f);
			float calor = falloff * 1.25f;
			if (calor > maxCalor)
			{
				maxCalor = calor;
				origenFuego = posF;
				fuente = "árbol en llamas";
			}
		}

		foreach (var est in _estacionesActivas)
		{
			if (est == null || !est.CisternaDetonada || est.FuegoResidualTimer <= 0.0f) continue;
			float fracVida = est.VfxMonumental != null && IsInstanceValid(est.VfxMonumental)
				? Mathf.Clamp((est.VfxMonumental.TiempoIncendioRestante / 240.0f) * est.VfxMonumental.FactorExtincionManual, 0.0f, 1.0f)
				: Mathf.Clamp(est.FuegoResidualTimer / 240.0f, 0.0f, 1.0f);
			if (fracVida <= 0.04f) continue;

			Vector3 posF = est.Centro + Vector3.Up * 1.1f;
			float radio = Mathf.Lerp(9.5f, 17.5f, fracVida);
			float dx = punto.X - posF.X;
			float dz = punto.Z - posF.Z;
			float dy = punto.Y - posF.Y;
			if (Mathf.Abs(dy) > 9.0f) continue;
			float dist = Mathf.Sqrt(dx * dx + dz * dz + dy * dy * 0.5f);
			if (dist >= radio) continue;
			float falloff = Mathf.Pow(1.0f - dist / radio, 1.25f);
			float calor = falloff * Mathf.Lerp(0.85f, 1.85f, fracVida);
			if (calor > maxCalor)
			{
				maxCalor = calor;
				origenFuego = posF;
				fuente = "incendio de gasolinera";
			}
		}

		return maxCalor;
	}

	/// <summary>
	/// Gancho público para futuros vehículos de bomberos / helicóptero cisterna.
	/// </summary>
	public List<ExplosionGasolineraVfx> ObtenerIncendiosGasolinerasActivos()
	{
		var activos = new List<ExplosionGasolineraVfx>();
		foreach (var est in _estaciones)
		{
			if (est.VfxMonumental != null && IsInstanceValid(est.VfxMonumental) && est.VfxMonumental.IncendioActivo)
			{
				activos.Add(est.VfxMonumental);
			}
		}
		return activos;
	}

	private void ActualizarEstacionesServicio(float dt)
	{
		if (_estacionesActivas.Count == 0 || _gestorPendiente == null) return;

		for (int i = _estacionesActivas.Count - 1; i >= 0; i--)
		{
			var est = _estacionesActivas[i];
			if (est.CisternaIniciada && !est.CisternaDetonada)
			{
				est.MechaCisterna -= dt;
				est.AcumFuegoPrevio += dt;
				if (est.AcumFuegoPrevio >= 0.09f)
				{
					est.AcumFuegoPrevio = 0.0f;
					foreach (var boca in est.PosBocasCisterna)
					{
						_gestorPendiente.CrearPuffVfx(
							boca + Vector3.Up * 0.35f,
							new Vector3((float)GD.RandRange(-1.5, 1.5), 11.5f, (float)GD.RandRange(-1.5, 1.5)),
							0.75f, 4.2f, 0.36f,
							new Color(1.0f, 0.54f, 0.08f, 0.96f),
							true
						);
					}
				}
				if (est.MechaCisterna <= 0.0f)
				{
					DetonarCisternaEstacion(est);
				}
			}
			else if (est.CisternaDetonada)
			{
				est.FuegoResidualTimer -= dt;

				// Colapso estructural dramático del techo canopy partido en 2 mitades (0.85s)
				if (est.CanopyColapsando)
				{
					est.CanopyColapsoT = Mathf.Min(1.0f, est.CanopyColapsoT + dt / 0.85f);
					float tc = est.CanopyColapsoT;
					float heave = Mathf.Sin(tc * Mathf.Pi) * 1.45f;
					float caida = tc * tc;
					if (est.CanopyMitadIzq != null && IsInstanceValid(est.CanopyMitadIzq))
					{
						Vector3 pI = est.PosIniIzq.Lerp(est.PosFinIzq, caida) + Vector3.Up * heave;
						est.CanopyMitadIzq.Position = pI;
						est.CanopyMitadIzq.Rotation = Vector3.Zero.Lerp(est.RotFinIzq, caida);
					}
					if (est.CanopyMitadDer != null && IsInstanceValid(est.CanopyMitadDer))
					{
						Vector3 pD = est.PosIniDer.Lerp(est.PosFinDer, caida) + Vector3.Up * (heave * 0.85f);
						est.CanopyMitadDer.Position = pD;
						est.CanopyMitadDer.Rotation = Vector3.Zero.Lerp(est.RotFinDer, caida);
					}
					if (tc >= 1.0f)
					{
						est.CanopyColapsando = false;
						est.VfxMonumental?.LanzarEscombrosEn(est.Centro + Vector3.Up * 1.6f, 10, 11.0f, new Color(0.18f, 0.18f, 0.19f), new Color(0.42f, 0.10f, 0.08f));
					}
				}

				// Reacción en cadena visual de los 4 surtidores (sincronizada con la capa 3 del .wav)
				if (est.IndiceCadenaSurtidor < est.Surtidores.Count)
				{
					est.TimerSurtidoresCadena -= dt;
					if (est.TimerSurtidoresCadena <= 0.0f)
					{
						var sr = est.Surtidores[est.IndiceCadenaSurtidor];
						est.IndiceCadenaSurtidor++;
						est.TimerSurtidoresCadena = 0.43f;
						if (sr != null)
						{
							Vector3 ep = sr.Pos + Vector3.Up * 1.2f;
							if (!sr.Explotado) DetonarSurtidor(sr);
							est.VfxMonumental?.DispararBolaFuegoEn(ep, escala: 1.05f, esCisterna: false);
							est.VfxMonumental?.LanzarEscombrosEn(ep, 7, 16.0f, new Color(0.76f, 0.16f, 0.12f), new Color(0.16f, 0.16f, 0.18f));
						}
					}
				}

				// 3.0 segundos tras la explosión de la gasolinera -> gente corriendo nerviosa con brazos arriba
				if (est.PanicoProgramado)
				{
					est.TimerPanico -= dt;
					if (est.TimerPanico <= 0.0f)
					{
						est.PanicoProgramado = false;
						DesatarPanicoCiviles(est.Centro);
					}
				}

				float fracVida = est.VfxMonumental != null && IsInstanceValid(est.VfxMonumental)
					? Mathf.Clamp((est.VfxMonumental.TiempoIncendioRestante / 240.0f) * est.VfxMonumental.FactorExtincionManual, 0.0f, 1.0f)
					: Mathf.Clamp(est.FuegoResidualTimer / 240.0f, 0.0f, 1.0f);
				if (est.MatBrasasCrater != null)
				{
					est.MatBrasasCrater.EmissionEnergyMultiplier = 3.2f * fracVida;
					Color c = est.MatBrasasCrater.AlbedoColor;
					c.A = 0.92f * fracVida;
					est.MatBrasasCrater.AlbedoColor = c;
				}

				bool vfxActivo = est.VfxMonumental != null && IsInstanceValid(est.VfxMonumental) && est.VfxMonumental.IncendioActivo;
				if (est.FuegoResidualTimer <= 0.0f && !est.PanicoProgramado && !est.CanopyColapsando && !vfxActivo)
				{
					_estacionesActivas.RemoveAt(i);
				}
			}
		}
	}

	public IReadOnlyList<CivilPanico> ObtenerCivilesPanico() => _civilesPanico;

	public void NotificarExplosionACiviles(Vector3 centro, float radio)
	{
		ActivarPanicoPorExplosion(centro, radio, GestorDestruccion.OrigenExplosion.Estandar);
	}

	/// <summary>
	/// Dispara una estampida controlada de civiles corriendo en pánico y gritando ante CUALQUIER explosión
	/// en el mapa, manteniendo un tope global ligero y reciclando lejanos para no sobrecargar recursos.
	/// </summary>
	public void ActivarPanicoPorExplosion(Vector3 epicentro, float radio, GestorDestruccion.OrigenExplosion origen)
	{
		if (radio < 2.5f) return;

		var mundo = GetParent() as Mundo;
		// Si ningún jugador ha desatado el caos aún, jamás generar estampida ni gritos espontáneos!
		if (mundo?.Combate != null && !mundo.Combate.CaosDesatado) return;
		var jugador = mundo?.GetNodeOrNull<Jugador>("Jugador");
		var space = GetWorld3D()?.DirectSpaceState;

		int vivosCerca = 0;
		for (int i = _civilesPanico.Count - 1; i >= 0; i--)
		{
			var c = _civilesPanico[i];
			if (c == null || !IsInstanceValid(c))
			{
				_civilesPanico.RemoveAt(i);
				continue;
			}
			c.ReaccionarAExplosion(epicentro, radio);
			if (!c.Muerto && c.GlobalPosition.DistanceSquaredTo(epicentro) <= 34.0f * 34.0f)
			{
				vivosCerca++;
			}
		}

		bool esColosal = origen == GestorDestruccion.OrigenExplosion.GasolineraColosal;
		int maxGlobal = _esMovil ? 10 : 18;
		int porCrear = esColosal ? (_esMovil ? 8 : 13) : (_esMovil ? 3 : 5);
		if (!esColosal && vivosCerca >= 5) porCrear = 1;
		else if (!esColosal && vivosCerca >= 7) porCrear = 0;

		// Reciclar civiles más lejanos al jugador / más antiguos si alcanzamos el tope global
		Vector3 refDist = jugador != null ? jugador.GlobalPosition : epicentro;
		while (porCrear > 0 && _civilesPanico.Count + porCrear > maxGlobal && _civilesPanico.Count > 0)
		{
			int idxReciclar = 0;
			float peorScore = -1.0f;
			for (int i = 0; i < _civilesPanico.Count; i++)
			{
				var c = _civilesPanico[i];
				float dSq = c.GlobalPosition.DistanceSquaredTo(refDist);
				float score = dSq + (c.Muerto ? 4000.0f : 0.0f) + c.TiempoVivo * 35.0f;
				if (score > peorScore)
				{
					peorScore = score;
					idxReciclar = i;
				}
			}
			var viejo = _civilesPanico[idxReciclar];
			_civilesPanico.RemoveAt(idxReciclar);
			if (IsInstanceValid(viejo)) viejo.QueueFree();
		}

		int creados = 0;
		if (porCrear > 0)
		{
			var puntosCalle = mundo?.ObtenerPuntosSpawnCalles();
			var candidatos = new List<Vector3>(48);
			if (puntosCalle != null)
			{
				float rMin = esColosal ? 12.0f : 7.5f;
				float rMax = esColosal ? 44.0f : 28.0f;
				foreach (var p in puntosCalle)
				{
					float dEst = p.DistanceTo(epicentro);
					if (dEst >= rMin && dEst <= rMax) candidatos.Add(p);
				}
				if (esColosal && jugador != null && jugador.GlobalPosition.DistanceTo(epicentro) > 26.0f)
				{
					Vector3 posJ = jugador.GlobalPosition;
					foreach (var p in puntosCalle)
					{
						float dJ = p.DistanceTo(posJ);
						if (dJ >= 9.0f && dJ <= 36.0f) candidatos.Add(p);
					}
				}
			}

			for (int k = 0; k < porCrear; k++)
			{
				Vector3 posSpawn;
				if (candidatos.Count > 0 && (k % 3 != 0))
				{
					Vector3 baseP = candidatos[(int)(GD.Randi() % (uint)candidatos.Count)];
					posSpawn = baseP + new Vector3((float)GD.RandRange(-2.8, 2.8), 0.0f, (float)GD.RandRange(-2.8, 2.8));
				}
				else
				{
					Vector3 centroRef = (esColosal && jugador != null && k >= porCrear * 2 / 3 && jugador.GlobalPosition.DistanceTo(epicentro) > 28.0f)
						? jugador.GlobalPosition
						: epicentro;
					float ang = (k / (float)Math.Max(1, porCrear)) * Mathf.Tau + (float)GD.RandRange(-0.4, 0.4);
					float rad = (float)GD.RandRange(esColosal ? 13.0 : 8.5, esColosal ? 30.0 : 22.0);
					posSpawn = centroRef + new Vector3(Mathf.Cos(ang) * rad, 0.0f, Mathf.Sin(ang) * rad);
				}

				float sueloY = mundo != null ? mundo.ObtenerAlturaSuelo(posSpawn.X, posSpawn.Z) : epicentro.Y;
				if (space != null)
				{
					var q = PhysicsRayQueryParameters3D.Create(new Vector3(posSpawn.X, sueloY + 18.0f, posSpawn.Z), new Vector3(posSpawn.X, sueloY - 2.0f, posSpawn.Z));
					q.CollisionMask = 1;
					var hit = space.IntersectRay(q);
					if (hit.Count > 0)
					{
						float hitY = hit["position"].AsVector3().Y;
						bool esVehiculo = hit["collider"].Obj is VehiculoUrbano || hit["collider"].Obj is MotoUrbana || hit["collider"].Obj is TanqueT72;
						if ((hitY > sueloY + 0.55f || esVehiculo) && candidatos.Count > 0)
						{
							posSpawn = candidatos[(int)(GD.Randi() % (uint)candidatos.Count)];
							sueloY = mundo != null ? mundo.ObtenerAlturaSuelo(posSpawn.X, posSpawn.Z) : posSpawn.Y;
						}
						else if (!esVehiculo && hitY >= sueloY - 0.50f && hitY <= sueloY + 0.55f)
						{
							sueloY = hitY;
						}
					}
				}

				posSpawn.Y = sueloY + 0.16f;
				var modo = (k % 2 == 0)
					? CivilPanico.ModoComportamientoCivil.PanicoBrazosArriba
					: CivilPanico.ModoComportamientoCivil.GritandoHuyendo;
				var civil = new CivilPanico();
				AddChild(civil);
				civil.Inicializar(posSpawn, epicentro, mundo, _esMovil, modo, esColosal ? 40.0f : 30.0f);
				_civilesPanico.Add(civil);
				creados++;
			}
		}

		if ((creados > 0 || vivosCerca > 0) && _cooldownAudioPanico <= 0.0f)
		{
			_cooldownAudioPanico = 3.2f;
			float factorDist = CalcularFactorDistanciaJugador(epicentro, esColosal ? 0.014f : 0.025f);
			var gestorAud = mundo?.Gestor ?? _gestorPendiente;
			if (factorDist > 0.10f)
			{
				gestorAud?.Audio?.ReproducirPanicoMultitud(factorDist, epicentro);
			}
			if (esColosal)
			{
				gestorAud?.MostrarAlertaCombate("🏃 ¡PÁNICO EN LA COROMOTO! Gente corriendo desesperada en todas direcciones", 4.0f);
			}
		}
	}

	private void DesatarPanicoCiviles(Vector3 epicentro)
	{
		ActivarPanicoPorExplosion(epicentro, 45.0f, GestorDestruccion.OrigenExplosion.GasolineraColosal);
	}

	/// <summary>
	/// Genera un civil puntual en la calle (por ej. conductor o pasajero expulsado de un vehículo o parado en parada del bus),
	/// respetando siempre el presupuesto global de recursos.
	/// </summary>
	public CivilPanico SpawnearCivilPanicoEn(
		Vector3 posSpawn,
		Vector3 epicentroHuida,
		CivilPanico.ModoComportamientoCivil modo,
		float duracionSeg = 26.0f)
	{
		for (int i = _civilesPanico.Count - 1; i >= 0; i--)
		{
			if (_civilesPanico[i] == null || !IsInstanceValid(_civilesPanico[i])) _civilesPanico.RemoveAt(i);
		}
		int maxGlobal = (_esMovil ? 10 : 18) + 2; // pequeña reserva para pasajeros bajando
		if (_civilesPanico.Count >= maxGlobal)
		{
			var primero = _civilesPanico[0];
			_civilesPanico.RemoveAt(0);
			if (IsInstanceValid(primero)) primero.QueueFree();
		}

		var mundo = GetParent() as Mundo;
		var civil = new CivilPanico();
		AddChild(civil);
		civil.Inicializar(posSpawn, epicentroHuida, mundo, _esMovil, modo, duracionSeg);
		_civilesPanico.Add(civil);

		if (modo != CivilPanico.ModoComportamientoCivil.CaminandoCalmado && _cooldownAudioPanico <= 0.0f)
		{
			_cooldownAudioPanico = 3.2f;
			float factorDist = CalcularFactorDistanciaJugador(posSpawn, 0.026f);
			var gestorAud = mundo?.Gestor ?? _gestorPendiente;
			if (factorDist > 0.12f) gestorAud?.Audio?.ReproducirPanicoMultitud(factorDist, posSpawn);
		}
		return civil;
	}

	private void AplicarDanoACarro(CarroEstado c, float dano, float retardoSiMuere, bool esBala = false, bool permiteIgnicionIncendiaria = false)
	{
		if (c.Explotado) return;
		c.Hp -= dano;

		if (esBala)
		{
			// Realismo balístico: balas estándar perforan/inutilizan el motor sin hacer explotar el tanque de gasolina.
			// Solo munición pesada AP/API (.50 BMG / 12.7mm) tiene baja probabilidad de iniciar incendio lento de vapores.
			if (!c.Ardiendo && c.Hp <= 30.0f && permiteIgnicionIncendiaria && GD.Randf() < 0.18f)
			{
				c.Ardiendo = true;
				c.MechaExplosion = (float)GD.RandRange(5.5, 8.8);
				if (!_carrosArdiendo.Contains(c)) _carrosArdiendo.Add(c);
				_mmCarrosCuerpos?.SetInstanceColor(c.Indice, new Color(0.24f, 0.16f, 0.12f));
			}
			else if (c.Hp <= 0.0f && !c.Ardiendo)
			{
				c.Explotado = true;
				c.VidriosRotos = true;
				CarrosExplotados++;
				if (c.ColCarro != null && IsInstanceValid(c.ColCarro))
				{
					c.ColCarro.Disabled = true;
					c.ColCarro.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				}
				_mmCarrosCuerpos?.SetInstanceColor(c.Indice, new Color(0.16f, 0.15f, 0.15f));
				_mmCarrosCabinas?.SetInstanceColor(c.Indice, new Color(0.05f, 0.06f, 0.08f));
				_gestorPendiente?.CrearPuffVfx(c.Pos + Vector3.Up * 0.9f, Vector3.Up * 2.2f, 0.35f, 1.35f, 0.95f, new Color(0.20f, 0.20f, 0.22f, 0.72f), false);
			}
			return;
		}

		if (!c.Ardiendo && c.Hp <= 38.0f)
		{
			c.Ardiendo = true;
			c.MechaExplosion = c.Hp <= 0.0f ? retardoSiMuere : (float)GD.RandRange(1.25, 2.65);
			if (!_carrosArdiendo.Contains(c)) _carrosArdiendo.Add(c);
			_mmCarrosCuerpos?.SetInstanceColor(c.Indice, new Color(0.24f, 0.16f, 0.12f));
		}
		else if (c.Ardiendo && c.Hp <= 0.0f && c.MechaExplosion > retardoSiMuere)
		{
			c.MechaExplosion = retardoSiMuere;
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (_cooldownAudioPanico > 0.0f) _cooldownAudioPanico -= dt;
		_acumLimpiezaCiviles += dt;
		if (_acumLimpiezaCiviles >= 2.5f && _civilesPanico.Count > 0)
		{
			_acumLimpiezaCiviles = 0.0f;
			var jug = _mundoRef?.GetNodeOrNull<Node3D>("Jugador");
			Vector3 posJ = jug != null ? jug.GlobalPosition : Vector3.Zero;
			for (int i = _civilesPanico.Count - 1; i >= 0; i--)
			{
				var c = _civilesPanico[i];
				if (c == null || !IsInstanceValid(c)) { _civilesPanico.RemoveAt(i); continue; }
				if (jug != null && c.GlobalPosition.DistanceSquaredTo(posJ) > 125.0f * 125.0f)
				{
					_civilesPanico.RemoveAt(i);
					c.QueueFree();
				}
			}
		}
		ActualizarSemaforos(dt);
		ActualizarPostesCayendo(dt);

		if (_gestorPendiente == null) return;

		for (int i = _carrosArdiendo.Count - 1; i >= 0; i--)
		{
			var c = _carrosArdiendo[i];
			if (c.Explotado)
			{
				_carrosArdiendo.RemoveAt(i);
				continue;
			}

			c.MechaExplosion -= dt;
			c.AcumHumo += dt;

			if (c.AcumHumo >= 0.14f)
			{
				c.AcumHumo = 0.0f;
				Vector3 foco = c.Pos + new Vector3((float)GD.RandRange(-0.5, 0.5), 1.05f, (float)GD.RandRange(-0.8, 0.8));
				_gestorPendiente.CrearPuffVfx(foco, Vector3.Up * 2.4f, 0.45f, 1.45f, 0.40f, new Color(1.0f, 0.46f, 0.08f, 0.90f), true);
				_gestorPendiente.CrearPuffVfx(foco + Vector3.Up * 0.4f, Vector3.Up * 3.1f, 0.65f, 2.2f, 0.85f, new Color(0.14f, 0.14f, 0.15f, 0.68f), false);
			}

			if (c.MechaExplosion <= 0.0f)
			{
				DetonarCarro(c);
				_carrosArdiendo.RemoveAt(i);
			}
		}

		for (int i = _surtidoresArdiendo.Count - 1; i >= 0; i--)
		{
			var s = _surtidoresArdiendo[i];
			if (s.Explotado)
			{
				_surtidoresArdiendo.RemoveAt(i);
				continue;
			}

			s.MechaExplosion -= dt;
			s.AcumHumo += dt;
			if (s.AcumHumo >= 0.10f)
			{
				s.AcumHumo = 0.0f;
				Vector3 foco = s.Pos + new Vector3((float)GD.RandRange(-0.3, 0.3), 1.25f, (float)GD.RandRange(-0.3, 0.3));
				_gestorPendiente.CrearPuffVfx(foco, Vector3.Up * 2.8f, 0.48f, 1.65f, 0.36f, new Color(1.0f, 0.42f, 0.06f, 0.94f), true);
			}

			if (s.MechaExplosion <= 0.0f)
			{
				DetonarSurtidor(s);
				_surtidoresArdiendo.RemoveAt(i);
			}
		}

		for (int i = _arbolesArdiendo.Count - 1; i >= 0; i--)
		{
			var a = _arbolesArdiendo[i];
			if (a == null || a.Destruido || !a.Ardiendo)
			{
				if (a?.NodoFuego != null && GodotObject.IsInstanceValid(a.NodoFuego))
				{
					a.NodoFuego.QueueFree();
					a.NodoFuego = null;
				}
				_arbolesArdiendo.RemoveAt(i);
				continue;
			}

			a.TiempoFuego -= dt;
			a.AcumFuegoVfx += dt;
			a.FaseFuego += dt * 11.0f;
			float p = Mathf.Clamp(1.0f - a.TiempoFuego / 26.0f, 0.0f, 1.0f);
			a.ProgresoCarbon = p;

			if (a.NodoFuego != null && GodotObject.IsInstanceValid(a.NodoFuego))
			{
				float intensidad = a.TiempoFuego > 4.5f
					? Mathf.Clamp((26.0f - a.TiempoFuego) / 1.2f, 0.35f, 1.0f)
					: Mathf.Clamp(a.TiempoFuego / 4.5f, 0.15f, 1.0f);
				float flickY = 1.0f + 0.16f * Mathf.Sin(a.FaseFuego) + 0.09f * Mathf.Cos(a.FaseFuego * 1.73f);
				float flickXZ = 1.0f + 0.08f * Mathf.Cos(a.FaseFuego * 1.31f);
				a.NodoFuego.Scale = new Vector3(intensidad * flickXZ, intensidad * flickY, intensidad * flickXZ);
			}

			if (a.MmCopa != null && GodotObject.IsInstanceValid(a.MmCopa))
			{
				Color colActual;
				if (p < 0.18f)
				{
					colActual = a.ColorCopa.Lerp(new Color(1.0f, 0.42f, 0.06f), p / 0.18f);
				}
				else if (p < 0.55f)
				{
					float mix = 0.5f + 0.5f * Mathf.Sin(a.FaseFuego * 0.9f);
					colActual = new Color(1.0f, 0.34f, 0.05f).Lerp(new Color(0.75f, 0.18f, 0.04f), mix);
				}
				else
				{
					colActual = new Color(0.75f, 0.18f, 0.04f).Lerp(new Color(0.08f, 0.07f, 0.07f), (p - 0.55f) / 0.45f);
				}
				a.MmCopa.SetInstanceColor(a.Indice, colActual);
			}

			if (a.AcumFuegoVfx >= 0.12f)
			{
				a.AcumFuegoVfx = 0.0f;
				float sc = Mathf.Max(0.65f, a.Escala);
				float altCopa = (a.EsPalmera ? 4.8f : 3.4f) * sc;
				Vector3 focoCopa = a.Pos + new Vector3((float)GD.RandRange(-0.95, 0.95) * sc, altCopa + (float)GD.RandRange(-0.4, 0.7), (float)GD.RandRange(-0.95, 0.95) * sc);
				Vector3 focoTronco = a.Pos + new Vector3((float)GD.RandRange(-0.28, 0.28), 1.45f * sc, (float)GD.RandRange(-0.28, 0.28));
				_gestorPendiente.CrearPuffVfx(focoCopa, Vector3.Up * 3.1f, 0.52f * sc, 1.75f * sc, 0.44f, new Color(1.0f, 0.48f, 0.08f, 0.94f), true);
				_gestorPendiente.CrearPuffVfx(focoTronco, Vector3.Up * 2.3f, 0.34f * sc, 1.15f * sc, 0.36f, new Color(1.0f, 0.36f, 0.06f, 0.90f), true);
				_gestorPendiente.CrearPuffVfx(focoCopa + Vector3.Up * 0.65f, Vector3.Up * 3.8f, 0.65f * sc, 2.35f * sc, 0.95f, new Color(0.12f, 0.11f, 0.11f, 0.72f), false);

				// Propagación del fuego a otro árbol contiguo dentro de 7.5 m
				if (p > 0.15f && GD.Randf() < 0.09f)
				{
					foreach (var otro in _arboles)
					{
						if (otro == a || otro.Destruido || otro.Ardiendo || otro.CopaQuemada) continue;
						if (new Vector2(otro.Pos.X - a.Pos.X, otro.Pos.Z - a.Pos.Z).LengthSquared() < 56.25f)
						{
							IncendiarArbolEnPunto(otro.Pos + Vector3.Up * 1.2f, 0.0f, _gestorPendiente, 2.0f);
							break;
						}
					}
				}
			}

			if (a.TiempoFuego <= 0.0f)
			{
				if (a.NodoFuego != null && GodotObject.IsInstanceValid(a.NodoFuego))
				{
					a.NodoFuego.QueueFree();
					a.NodoFuego = null;
				}
				a.Ardiendo = false;
				a.CopaQuemada = true;
				_arbolesArdiendo.RemoveAt(i);
				// Al consumirse tras 26s, se quema la copa y queda el tronco carbonizado en pie
				Transform3D ocultoCopa = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
				a.MmCopa?.SetInstanceTransform(a.Indice, ocultoCopa);
				if (a.ColCopa != null && IsInstanceValid(a.ColCopa))
				{
					a.ColCopa.Disabled = true;
					a.ColCopa.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				}
				_gestorPendiente.CrearPuffVfx(a.Pos + Vector3.Up * ((a.EsPalmera ? 4.8f : 3.4f) * Mathf.Max(0.65f, a.Escala)), Vector3.Up * 2.8f, 0.95f, 2.8f, 1.15f, new Color(0.14f, 0.12f, 0.11f, 0.76f), false);
			}
		}

		ActualizarEstacionesServicio(dt);
	}

	private void DetonarCarro(CarroEstado c)
	{
		if (c.Explotado) return;
		c.Explotado = true;
		c.Ardiendo = false;
		CarrosExplotados++;

		// Desactivar colisión sólida del carro destruido para que no quede una caja invisible de 1.42m trabando tanques/motos
		if (c.ColCarro != null && IsInstanceValid(c.ColCarro))
		{
			c.ColCarro.Disabled = true;
			c.ColCarro.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		}

		Basis rot = Basis.FromEuler(new Vector3((float)GD.RandRange(-0.18, 0.18), c.Yaw + (float)GD.RandRange(-0.22, 0.22), (float)GD.RandRange(-0.20, 0.20)));
		_mmCarrosCuerpos?.SetInstanceTransform(c.Indice, new Transform3D(rot.Scaled(new Vector3(1.02f, 0.68f, 0.96f)), c.Pos + new Vector3(0, 0.34f, 0)));
		_mmCarrosCuerpos?.SetInstanceColor(c.Indice, new Color(0.09f, 0.09f, 0.10f));
		_mmCarrosCabinas?.SetInstanceTransform(c.Indice, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), c.Pos));

		Vector3 epicentro = c.Pos + new Vector3(0, 1.0f, 0);
		ExplosionGasolineraVfx vfxCercano = null;
		foreach (var est in _estaciones)
		{
			if (est.VfxMonumental != null && IsInstanceValid(est.VfxMonumental) && est.Centro.DistanceTo(epicentro) <= 55.0f)
			{
				vfxCercano = est.VfxMonumental;
				break;
			}
		}

		if (vfxCercano != null)
		{
			vfxCercano.DispararBolaFuegoEn(epicentro, escala: 0.78f, esCisterna: false);
			vfxCercano.LanzarEscombrosEn(epicentro, 6, 15.0f, new Color(0.18f, 0.18f, 0.20f), new Color(0.75f, 0.28f, 0.08f));
		}
		else
		{
			_gestorPendiente.CrearEscombrosExplosionCarro(epicentro);
		}
		_gestorPendiente.DetonarExplosion(epicentro, radio: 9.2f, danoMax: 165.0f, fuerzaImpulso: 15.0f, GestorDestruccion.OrigenExplosion.Carro);
	}

	private void ConstruirArboles(List<float[]> datos)
	{
		int count = datos.Count;
		TotalArboles = count;
		_arboles.Clear();
		foreach (var aa in _arbolesArdiendo)
		{
			if (aa?.NodoFuego != null && GodotObject.IsInstanceValid(aa.NodoFuego)) aa.NodoFuego.QueueFree();
		}
		_arbolesArdiendo.Clear();

		var chunksFrondosos = new Dictionary<Vector2I, List<(Vector3 pos, float scXZ, float scY, int colIdx, float yaw, Color col, int seedIdx)>>();
		var chunksPalmeras = new Dictionary<Vector2I, List<(Vector3 pos, float scXZ, float scY, int colIdx, float yaw, Color col, int seedIdx)>>();
		float ChunkArbolesSize = _esMovil ? 210.0f : 140.0f;
		int arbolesRecortadosPared = 0;
		int arbolesOmitidosPared = 0;

		for (int i = 0; i < count; i++)
		{
			var d = datos[i];
			float yArbol = d[1];
			if (_mundoRef != null)
			{
				float ySueloArbol = _mundoRef.ObtenerAlturaSuelo(d[0], d[2]);
				if (Mathf.Abs(yArbol - ySueloArbol) > 0.25f) yArbol = ySueloArbol;
			}
			Vector3 pos = new Vector3(d[0], yArbol, d[2]);
			float sc = d.Length > 3 ? d[3] : 1.0f;
			int tipo = d.Length > 4 ? (int)d[4] : 0;
			float yaw = (i * 1.6180339f) % Mathf.Tau;

			bool esPalmera = (tipo == 4) || (tipo == 0 && sc < 1.24f && (i % 7 == 0));
			float scXZ = sc;
			float scY = sc * (esPalmera ? (0.90f + ((i * 23) % 22) * 0.01f) : (0.94f + ((i * 17) % 14) * 0.01f));

			// Evitar que el follaje o tronco atraviese paredes/ventanas de casas o edificios:
			// medir distancia exacta al polígono del edificio más cercano, empujar suavemente si hay espacio o podar copa
			if (_mundoRef != null)
			{
				float radioHojaBase = esPalmera ? 2.55f : 3.35f;
				Vector2 pXZ = new Vector2(pos.X, pos.Z);
				EvaluarDistanciaEdificiosArbol(pXZ, out float distPared, out Vector2 dirFuera, out bool dentroEd);

				if (dentroEd || distPared < radioHojaBase * scXZ + 0.42f)
				{
					// Intentar desplazar suavemente lejos de la fachada sin invadir la calzada ni otro edificio
					if (dirFuera.LengthSquared() > 0.01f && (dentroEd || distPared < 2.9f))
					{
						float empuje = dentroEd ? 2.4f : Mathf.Clamp(radioHojaBase * scXZ + 0.48f - distPared, 0.55f, 2.15f);
						Vector2 cand = pXZ + dirFuera * empuje;
						bool enCalzada = _mundoRef.PuntoEnInterseccion(cand, 0.6f) ||
							(_mundoRef.ObtenerCalzadaCercana(cand, 2.5f, out _, out _, out _, out float dLat, out float hwAsf, out _, out _) && Mathf.Abs(dLat) <= hwAsf + 0.25f);
						if (!enCalzada)
						{
							EvaluarDistanciaEdificiosArbol(cand, out float distCand, out _, out bool dentroCand);
							if (!dentroCand && distCand > distPared + 0.25f)
							{
								pXZ = cand;
								pos.X = cand.X;
								pos.Z = cand.Y;
								pos.Y = _mundoRef.ObtenerAlturaSuelo(pos.X, pos.Z);
								distPared = distCand;
								dentroEd = false;
							}
						}
					}

					if (dentroEd || distPared < 1.35f)
					{
						arbolesOmitidosPared++;
						continue;
					}

					float maxScXZ = (distPared - 0.42f) / radioHojaBase;
					if (maxScXZ < 0.46f)
					{
						arbolesOmitidosPared++;
						continue;
					}
					if (scXZ > maxScXZ)
					{
						scXZ = maxScXZ;
						scY = Mathf.Min(scY, Mathf.Max(scXZ * 1.25f, 0.65f));
						arbolesRecortadosPared++;
					}
				}
			}

			int colIdx = esPalmera
				? 4
				: ((tipo >= 0 && tipo < ColoresArboles.Length && tipo != 4) ? tipo : Mathf.PosMod(tipo, 4));
			Color cBase = ColoresArboles[colIdx];
			float varTone = 0.88f + ((i * 29) % 24) * 0.01f;
			Color cFinal = new Color(
				Mathf.Min(1.0f, cBase.R * varTone),
				Mathf.Min(1.0f, cBase.G * varTone),
				Mathf.Min(1.0f, cBase.B * varTone)
			);

			Vector2I cKey = new Vector2I(Mathf.FloorToInt(pos.X / ChunkArbolesSize), Mathf.FloorToInt(pos.Z / ChunkArbolesSize));
			var dict = esPalmera ? chunksPalmeras : chunksFrondosos;
			if (!dict.TryGetValue(cKey, out var lista))
			{
				lista = new List<(Vector3 pos, float scXZ, float scY, int colIdx, float yaw, Color col, int seedIdx)>();
				dict[cKey] = lista;
			}
			lista.Add((pos, scXZ, scY, colIdx, yaw, cFinal, i));
		}
		if (arbolesRecortadosPared > 0 || arbolesOmitidosPared > 0)
		{
			TelemetriaLive.Info("ARBOLES", $"Anti-clipping fachadas: {arbolesRecortadosPared} copas podadas, {arbolesOmitidosPared} troncos pegados a muros retirados.");
		}

		bool usarLigeroArbol = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		// Materiales PBR compartidos: Corteza real CC0 + Follaje Tropical y Palmeras con Alpha Scissor y brisa GPU
		var matCorteza = new StandardMaterial3D
		{
			AlbedoColor = Colors.White,
			VertexColorUseAsAlbedo = true,
			Roughness = 0.94f,
			Metallic = 0.0f,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
		};
		var texCorteza = ResourceLoader.Load<Texture2D>("res://texturas_pbr/corteza_albedo.png");
		var normCorteza = usarLigeroArbol ? null : ResourceLoader.Load<Texture2D>("res://texturas_pbr/corteza_normal.png");
		if (texCorteza != null) matCorteza.AlbedoTexture = texCorteza;
		if (normCorteza != null)
		{
			matCorteza.NormalEnabled = true;
			matCorteza.NormalTexture = normCorteza;
			matCorteza.NormalScale = 1.15f;
		}

		var shaderFollaje = ResourceLoader.Load<Shader>("res://shaders/follaje_maracay.gdshader");
		Material matCopaArbol = CrearMaterialFollaje(shaderFollaje, "res://texturas_pbr/hojas_tropical_albedo.png", "res://texturas_pbr/hojas_tropical_normal.png", 0.068f, 1.50f, usarLigeroArbol);
		Material matCopaPalma = CrearMaterialFollaje(shaderFollaje, "res://texturas_pbr/palma_hoja_albedo.png", "res://texturas_pbr/palma_hoja_normal.png", 0.125f, 1.35f, usarLigeroArbol);
		_matCopaArbol = matCopaArbol as ShaderMaterial;
		_matCopaPalma = matCopaPalma as ShaderMaterial;

		// Colisión segmentada por chunk espacial (evita 1 StaticBody3D gigante con 3700 shapes en Jolt)
		var colBodiesPorChunk = new Dictionary<Vector2I, StaticBody3D>();
		StaticBody3D ObtenerColBodyChunk(Vector2I ck)
		{
			if (!colBodiesPorChunk.TryGetValue(ck, out var b))
			{
				b = new StaticBody3D { Name = $"ColisionArboles_{ck.X}_{ck.Y}" };
				b.SetMeta("is_arboles_ambient", true);
				colBodiesPorChunk[ck] = b;
			}
			return b;
		}
		var shapeTroncoArbol = new CylinderShape3D { Radius = 0.34f, Height = 3.2f };
		SphereShape3D shapeCopaArbol = null; // Solo tronco sólido: las hojas a 4m jamás deben enganchar el techo del autobús ni derribar hileras!
		var shapeTroncoPalma = new CylinderShape3D { Radius = 0.26f, Height = 5.2f };
		SphereShape3D shapeCopaPalma = null;

		ArrayMesh meshTroncoArbol = CrearMallaTroncoArbol(usarLigeroArbol);
		ArrayMesh meshCopaArbol = CrearMallaCopaFrondosa(usarLigeroArbol);
		ArrayMesh meshTroncoPalma = CrearMallaTroncoPalmera(usarLigeroArbol);
		ArrayMesh meshCopaPalma = CrearMallaCopaPalmera(usarLigeroArbol);
		bool esGpuIntegrada = usarLigeroArbol;
		var sombraObj = esGpuIntegrada ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
		float visArboles = _esMovil ? 88.0f : (esGpuIntegrada ? 115.0f : 0.0f);

		// 1. Árboles frondosos en chunks de 140x140m (corrige culling por centro en origen y optimiza Android/FETRARAGUA)
		foreach (var kv in chunksFrondosos)
		{
			var lista = kv.Value;
			if (lista.Count == 0) continue;

			float sumX = 0.0f, sumZ = 0.0f;
			foreach (var it in lista) { sumX += it.pos.X; sumZ += it.pos.Z; }
			Vector3 chunkOrigin = new Vector3(sumX / lista.Count, 0.0f, sumZ / lista.Count);

			var mmTronco = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				Mesh = meshTroncoArbol,
				InstanceCount = lista.Count
			};
			var mmCopa = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				UseColors = true,
				Mesh = meshCopaArbol,
				InstanceCount = lista.Count
			};

			for (int i = 0; i < lista.Count; i++)
			{
				var it = lista[i];
				Basis rot = Basis.FromEuler(new Vector3(0.0f, it.yaw, 0.0f));
				Transform3D xf = new Transform3D(rot.Scaled(new Vector3(it.scXZ, it.scY, it.scXZ)), it.pos - chunkOrigin);
				mmTronco.SetInstanceTransform(i, xf);
				mmCopa.SetInstanceTransform(i, xf);
				mmCopa.SetInstanceColor(i, it.col);

				var colChunk = ObtenerColBodyChunk(kv.Key);
				var colT = new CollisionShape3D { Shape = shapeTroncoArbol, Position = it.pos + new Vector3(0, 1.55f * it.scY, 0), Scale = Vector3.One * it.scXZ };
				colChunk.AddChild(colT);
				CollisionShape3D colC = null;
				if (!_esMovil && shapeCopaArbol != null)
				{
					colC = new CollisionShape3D { Shape = shapeCopaArbol, Position = it.pos + new Vector3(0, 4.15f * it.scY, 0), Scale = Vector3.One * it.scXZ };
					colChunk.AddChild(colC);
				}

				_arboles.Add(new ArbolEstado
				{
					Indice = i,
					EsPalmera = false,
					MmTronco = mmTronco,
					MmCopa = mmCopa,
					Pos = it.pos,
					Escala = it.scXZ,
					ColorCopa = it.col,
					// Resistencia proporcional al área transversal del tronco (Escala²): un .50 BMG requiere varios tiros!
					Hp = Mathf.Clamp(95.0f * (it.scXZ * it.scXZ), 70.0f, 260.0f),
					ColTronco = colT,
					ColCopa = colC
				});
			}

			AddChild(new MultiMeshInstance3D { Name = $"Arboles_Troncos_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmTronco, MaterialOverride = matCorteza, CastShadow = sombraObj, VisibilityRangeEnd = visArboles });
			AddChild(new MultiMeshInstance3D { Name = $"Arboles_Copas_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmCopa, MaterialOverride = matCopaArbol, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visArboles });
		}

		// 2. Palmeras tropicales en chunks de 140x140m (Chaguaramo / Palma criolla)
		foreach (var kv in chunksPalmeras)
		{
			var lista = kv.Value;
			if (lista.Count == 0) continue;

			float sumX = 0.0f, sumZ = 0.0f;
			foreach (var it in lista) { sumX += it.pos.X; sumZ += it.pos.Z; }
			Vector3 chunkOrigin = new Vector3(sumX / lista.Count, 0.0f, sumZ / lista.Count);

			var mmTronco = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				Mesh = meshTroncoPalma,
				InstanceCount = lista.Count
			};
			var mmCopa = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				UseColors = true,
				Mesh = meshCopaPalma,
				InstanceCount = lista.Count
			};

			for (int i = 0; i < lista.Count; i++)
			{
				var it = lista[i];
				Basis rot = Basis.FromEuler(new Vector3(0.0f, it.yaw, 0.0f));
				Transform3D xf = new Transform3D(rot.Scaled(new Vector3(it.scXZ, it.scY, it.scXZ)), it.pos - chunkOrigin);
				mmTronco.SetInstanceTransform(i, xf);
				mmCopa.SetInstanceTransform(i, xf);
				mmCopa.SetInstanceColor(i, it.col);

				var colChunkP = ObtenerColBodyChunk(kv.Key);
				var colT = new CollisionShape3D { Shape = shapeTroncoPalma, Position = it.pos + new Vector3(0, 2.60f * it.scY, 0), Scale = Vector3.One * it.scXZ };
				colChunkP.AddChild(colT);
				CollisionShape3D colC = null;
				if (!_esMovil && shapeCopaPalma != null)
				{
					colC = new CollisionShape3D { Shape = shapeCopaPalma, Position = it.pos + new Vector3(0.28f * it.scXZ * Mathf.Sin(it.yaw), 5.30f * it.scY, 0.28f * it.scXZ * Mathf.Cos(it.yaw)), Scale = Vector3.One * it.scXZ };
					colChunkP.AddChild(colC);
				}

				_arboles.Add(new ArbolEstado
				{
					Indice = i,
					EsPalmera = true,
					MmTronco = mmTronco,
					MmCopa = mmCopa,
					Pos = it.pos,
					Escala = it.scXZ,
					ColorCopa = it.col,
					// Palmera de tronco más esbelto pero fibroso
					Hp = Mathf.Clamp(72.0f * (it.scXZ * it.scXZ), 55.0f, 180.0f),
					ColTronco = colT,
					ColCopa = colC
				});
			}

			AddChild(new MultiMeshInstance3D { Name = $"Palmeras_Troncos_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmTronco, MaterialOverride = matCorteza, CastShadow = sombraObj, VisibilityRangeEnd = visArboles });
			AddChild(new MultiMeshInstance3D { Name = $"Palmeras_Hojas_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmCopa, MaterialOverride = matCopaPalma, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visArboles });
		}

		foreach (var cb in colBodiesPorChunk.Values)
		{
			AddChild(cb);
		}
	}

	private void EvaluarDistanciaEdificiosArbol(Vector2 pXZ, out float distMin, out Vector2 dirFuera, out bool dentroEdificio)
	{
		distMin = 999.0f;
		dirFuera = Vector2.Zero;
		dentroEdificio = false;
		if (_mundoRef == null) return;

		foreach (var ed in _mundoRef.ObtenerEdificiosCercanosEnChunks(new Vector3(pXZ.X, 0.0f, pXZ.Y), 18.0f))
		{
			if (ed.Footprint == null || ed.Footprint.Length < 3) continue;
			if (pXZ.X < ed.MinX - 8.0f || pXZ.X > ed.MaxX + 8.0f || pXZ.Y < ed.MinZ - 8.0f || pXZ.Y > ed.MaxZ + 8.0f) continue;

			if (EdificioInterior.PuntoEnPoligono(pXZ, ed.Footprint))
			{
				dentroEdificio = true;
				distMin = 0.0f;
				Vector2 dOut = pXZ - ed.CentroXZ;
				dirFuera = dOut.LengthSquared() > 0.001f ? dOut.Normalized() : Vector2.Right;
				return;
			}

			int n = ed.Footprint.Length;
			for (int k = 0; k < n; k++)
			{
				Vector2 a = ed.Footprint[k];
				Vector2 b = ed.Footprint[(k + 1) % n];
				Vector2 ab = b - a;
				float lenSq = ab.LengthSquared();
				float t = lenSq < 1e-6f ? 0.0f : Mathf.Clamp((pXZ - a).Dot(ab) / lenSq, 0.0f, 1.0f);
				Vector2 closest = a + ab * t;
				Vector2 diff = pXZ - closest;
				float d = diff.Length();
				if (d < distMin)
				{
					distMin = d;
					dirFuera = d > 1e-4f ? (diff / d) : (pXZ - ed.CentroXZ).Normalized();
				}
			}
		}
	}

	private static Material CrearMaterialFollaje(Shader shader, string rutaAlbedo, string rutaNormal, float vientoAmp, float vientoVel, bool esMovil)
	{
		var texAlb = ResourceLoader.Load<Texture2D>(rutaAlbedo);
		var texNorm = esMovil ? null : ResourceLoader.Load<Texture2D>(rutaNormal);
		if (shader != null)
		{
			var sm = new ShaderMaterial { Shader = shader };
			if (texAlb != null) sm.SetShaderParameter("tex_albedo", texAlb);
			if (texNorm != null) sm.SetShaderParameter("tex_normal", texNorm);
			sm.SetShaderParameter("viento_amp", vientoAmp);
			sm.SetShaderParameter("viento_vel", vientoVel);
			sm.SetShaderParameter("modo_movil", esMovil);
			return sm;
		}
		return new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			AlbedoTexture = texAlb,
			Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
			AlphaScissorThreshold = 0.44f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			Roughness = 0.72f
		};
	}

	private static void EmitirTuboRama(SurfaceTool st, Vector3[] centros, float[] radios, Color[] colores, int lados, float uvVScale)
	{
		if (centros.Length < 2) return;
		var anillos = new Vector3[centros.Length][];
		var normales = new Vector3[centros.Length][];
		float[] vDist = new float[centros.Length];

		for (int r = 0; r < centros.Length; r++)
		{
			vDist[r] = (r == 0) ? 0.0f : vDist[r - 1] + centros[r].DistanceTo(centros[r - 1]);
			Vector3 tan = (r == 0)
				? (centros[1] - centros[0]).Normalized()
				: (r == centros.Length - 1 ? (centros[r] - centros[r - 1]).Normalized() : (centros[r + 1] - centros[r - 1]).Normalized());
			Vector3 refUp = Mathf.Abs(tan.Y) < 0.92f ? Vector3.Up : Vector3.Right;
			Vector3 right = refUp.Cross(tan).Normalized();
			Vector3 fwd = tan.Cross(right).Normalized();

			anillos[r] = new Vector3[lados + 1];
			normales[r] = new Vector3[lados + 1];
			for (int s = 0; s <= lados; s++)
			{
				float ang = (s / (float)lados) * Mathf.Tau;
				Vector3 n = (right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang)).Normalized();
				normales[r][s] = n;
				anillos[r][s] = centros[r] + n * radios[r];
			}
		}

		for (int r = 0; r + 1 < centros.Length; r++)
		{
			Color c0 = colores[r];
			Color c1 = colores[r + 1];
			float v0 = vDist[r] * uvVScale;
			float v1 = vDist[r + 1] * uvVScale;
			for (int s = 0; s < lados; s++)
			{
				float u0 = s / (float)lados;
				float u1 = (s + 1) / (float)lados;

				Vector3 b0 = anillos[r][s], b1 = anillos[r][s + 1];
				Vector3 t0 = anillos[r + 1][s], t1 = anillos[r + 1][s + 1];
				Vector3 nb0 = normales[r][s], nb1 = normales[r][s + 1];
				Vector3 nt0 = normales[r + 1][s], nt1 = normales[r + 1][s + 1];

				st.SetNormal(nb0); st.SetColor(c0); st.SetUV(new Vector2(u0, v0)); st.AddVertex(b0);
				st.SetNormal(nb1); st.SetColor(c0); st.SetUV(new Vector2(u1, v0)); st.AddVertex(b1);
				st.SetNormal(nt1); st.SetColor(c1); st.SetUV(new Vector2(u1, v1)); st.AddVertex(t1);

				st.SetNormal(nb0); st.SetColor(c0); st.SetUV(new Vector2(u0, v0)); st.AddVertex(b0);
				st.SetNormal(nt1); st.SetColor(c1); st.SetUV(new Vector2(u1, v1)); st.AddVertex(t1);
				st.SetNormal(nt0); st.SetColor(c1); st.SetUV(new Vector2(u0, v1)); st.AddVertex(t0);
			}
		}
	}

	private static ArrayMesh CrearMallaTroncoArbol(bool esMovil)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Tronco principal con raíces ensanchadas y curva orgánica natural
		Vector3[] troncoPts = esMovil
			? new[]
			{
				new Vector3(0.00f, -0.15f, 0.00f),
				new Vector3(0.05f, 1.15f, 0.03f),
				new Vector3(0.04f, 2.35f, -0.02f),
				new Vector3(0.00f, 3.25f, 0.00f)
			}
			: new[]
			{
				new Vector3(0.00f, -0.15f, 0.00f),
				new Vector3(0.03f, 0.55f, 0.02f),
				new Vector3(0.08f, 1.55f, 0.04f),
				new Vector3(0.04f, 2.55f, -0.02f),
				new Vector3(0.00f, 3.25f, 0.00f)
			};
		float[] troncoRads = esMovil
			? new[] { 0.38f, 0.23f, 0.18f, 0.12f }
			: new[] { 0.38f, 0.26f, 0.21f, 0.18f, 0.12f };
		Color[] troncoCols = esMovil
			? new[]
			{
				new Color(0.55f, 0.52f, 0.48f),
				new Color(0.84f, 0.82f, 0.80f),
				new Color(0.74f, 0.72f, 0.70f),
				new Color(0.62f, 0.60f, 0.58f)
			}
			: new[]
			{
				new Color(0.55f, 0.52f, 0.48f),
				new Color(0.76f, 0.74f, 0.72f),
				new Color(0.88f, 0.86f, 0.84f),
				new Color(0.74f, 0.72f, 0.70f),
				new Color(0.62f, 0.60f, 0.58f)
			};
		EmitirTuboRama(st, troncoPts, troncoRads, troncoCols, lados: esMovil ? 5 : 7, uvVScale: 0.65f);

		// Ramas principales extendiéndose hacia los lóbulos de la copa (3 en móvil -> -64% tris, 5 en PC)
		int numRamas = esMovil ? 3 : 5;
		for (int b = 0; b < numRamas; b++)
		{
			float ang = b * (Mathf.Tau / numRamas) + 0.35f;
			Vector3 dirXZ = new Vector3(Mathf.Cos(ang), 0.0f, Mathf.Sin(ang));
			float yStart = 2.15f + (b % 2) * 0.35f;
			float reach = 1.38f + (b % 3) * 0.24f;
			float yEnd = 3.85f + (b % 3) * 0.32f;

			Vector3[] ramaPts = esMovil
				? new[]
				{
					new Vector3(0.03f, yStart, 0.0f) + dirXZ * 0.08f,
					dirXZ * reach + new Vector3(0.0f, yEnd, 0.0f)
				}
				: new[]
				{
					new Vector3(0.03f, yStart, 0.0f) + dirXZ * 0.08f,
					dirXZ * (reach * 0.52f) + new Vector3(0.0f, Mathf.Lerp(yStart, yEnd, 0.56f), 0.0f),
					dirXZ * reach + new Vector3(0.0f, yEnd, 0.0f)
				};
			float[] ramaRads = esMovil ? new[] { 0.135f, 0.055f } : new[] { 0.135f, 0.090f, 0.048f };
			Color[] ramaCols = esMovil
				? new[] { new Color(0.68f, 0.66f, 0.64f), new Color(0.54f, 0.52f, 0.50f) }
				: new[] { new Color(0.68f, 0.66f, 0.64f), new Color(0.64f, 0.62f, 0.60f), new Color(0.54f, 0.52f, 0.50f) };
			EmitirTuboRama(st, ramaPts, ramaRads, ramaCols, lados: esMovil ? 4 : 5, uvVScale: 0.80f);
		}

		if (!esMovil) st.GenerateTangents();
		return st.Commit();
	}

	private static void EmitirTarjetaHojaPlana(
		SurfaceTool st, Vector3 centro, Basis rot, float ancho, float alto,
		Vector3 centroCopa, float aoBase, float pesoViento)
	{
		// Quad ligero de 2 triángulos con normales esféricas suaves (ideal para Mali-G52: -50% tris por tarjeta)
		float hw = ancho * 0.5f;
		float hh = alto * 0.5f;
		Vector3[] lp =
		{
			new Vector3(-hw, -hh, 0.0f),
			new Vector3(hw, -hh, 0.0f),
			new Vector3(-hw, hh, 0.0f),
			new Vector3(hw, hh, 0.0f)
		};
		Vector2[] uvs = { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
		Vector3[] wp = new Vector3[4];
		Vector3[] wn = new Vector3[4];
		Color[] wc = new Color[4];
		Vector2 uv2 = new Vector2(pesoViento, 0.0f);
		for (int i = 0; i < 4; i++)
		{
			wp[i] = centro + rot * lp[i];
			Vector3 dirOut = wp[i] - centroCopa + new Vector3(0.0f, 0.85f, 0.0f);
			wn[i] = dirOut.LengthSquared() > 1e-4f ? dirOut.Normalized() : Vector3.Up;
			float aoH = Mathf.Clamp(aoBase + (wp[i].Y - centroCopa.Y) * 0.08f, 0.40f, 1.16f);
			wc[i] = new Color(aoH, aoH, aoH, 1.0f);
		}
		int[] idx = { 0, 2, 3, 0, 3, 1 };
		for (int k = 0; k < 6; k++)
		{
			int vi = idx[k];
			st.SetNormal(wn[vi]);
			st.SetColor(wc[vi]);
			st.SetUV(uvs[vi]);
			st.SetUV2(uv2);
			st.AddVertex(wp[vi]);
		}
	}

	private static void EmitirTarjetaHojaCurva(
		SurfaceTool st, Vector3 centro, Basis rot, float ancho, float alto, float curvatura,
		Vector3 centroCopa, float aoBase, float pesoViento)
	{
		// Tarjeta doblada suavemente en 2x1 (4 triángulos) con normales esféricas hacia afuera de la copa (0 efecto cartón!)
		float hw = ancho * 0.5f;
		float hh = alto * 0.5f;
		Vector3[] lp =
		{
			new Vector3(-hw, -hh, -curvatura),
			new Vector3(0.0f, -hh, curvatura * 0.45f),
			new Vector3(hw, -hh, -curvatura),
			new Vector3(-hw, hh, -curvatura * 0.6f),
			new Vector3(0.0f, hh, curvatura * 0.65f),
			new Vector3(hw, hh, -curvatura * 0.6f)
		};
		Vector2[] uvs =
		{
			new Vector2(0.0f, 1.0f), new Vector2(0.5f, 1.0f), new Vector2(1.0f, 1.0f),
			new Vector2(0.0f, 0.0f), new Vector2(0.5f, 0.0f), new Vector2(1.0f, 0.0f)
		};

		Vector3[] wp = new Vector3[6];
		Vector3[] wn = new Vector3[6];
		Color[] wc = new Color[6];
		Vector2[] uv2s = new Vector2[6];
		for (int i = 0; i < 6; i++)
		{
			wp[i] = centro + rot * lp[i];
			Vector3 dirOut = wp[i] - centroCopa + new Vector3(0.0f, 0.85f, 0.0f);
			wn[i] = dirOut.LengthSquared() > 1e-4f ? dirOut.Normalized() : Vector3.Up;
			float aoH = Mathf.Clamp(aoBase + (wp[i].Y - centroCopa.Y) * 0.08f, 0.38f, 1.16f);
			wc[i] = new Color(aoH, aoH, aoH, 1.0f);
			float edgeW = (i == 1 || i == 4) ? pesoViento * 0.65f : pesoViento;
			uv2s[i] = new Vector2(edgeW, 0.0f);
		}

		int[] idx = { 0, 3, 4, 0, 4, 1, 1, 4, 5, 1, 5, 2 };
		for (int k = 0; k < idx.Length; k++)
		{
			int vi = idx[k];
			st.SetNormal(wn[vi]);
			st.SetColor(wc[vi]);
			st.SetUV(uvs[vi]);
			st.SetUV2(uv2s[vi]);
			st.AddVertex(wp[vi]);
		}
	}

	private static ArrayMesh CrearMallaCopaFrondosa(bool esMovil)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		var rng = new Random(202638);
		Vector3 centroCopa = new Vector3(0.0f, 4.15f, 0.0f);

		if (esMovil)
		{
			// Copa frondosa optimizada para Android (14 tarjetas amplias = 28 tris/árbol en vez de 152 tris, -63% overdraw alfa!)
			for (int i = 0; i < 4; i++)
			{
				float ang = i * (Mathf.Tau / 4.0f) + 0.35f;
				float r = 0.65f + (float)rng.NextDouble() * 0.50f;
				float y = 3.55f + (float)rng.NextDouble() * 0.95f;
				Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
				Basis rot = Basis.FromEuler(new Vector3(Mathf.DegToRad(-28.0f + (float)rng.NextDouble() * 56.0f), ang + 0.8f, 0.0f));
				float tam = 2.65f + (float)rng.NextDouble() * 0.45f;
				EmitirTarjetaHojaPlana(st, c, rot, tam, tam, centroCopa, 0.60f, 0.40f);
			}
			for (int i = 0; i < 6; i++)
			{
				float ang = i * (Mathf.Tau / 6.0f) + (float)(rng.NextDouble() * 0.25);
				float r = 1.55f + (float)rng.NextDouble() * 0.55f;
				float y = 3.40f + (i % 2) * 0.65f;
				Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
				Basis rot = Basis.FromEuler(new Vector3(Mathf.DegToRad(-46.0f + (float)rng.NextDouble() * 34.0f), ang + Mathf.Pi * 0.5f, 0.0f));
				float tam = 2.55f + (float)rng.NextDouble() * 0.48f;
				EmitirTarjetaHojaPlana(st, c, rot, tam, tam * 0.94f, centroCopa, 0.82f, 0.85f);
			}
			for (int i = 0; i < 4; i++)
			{
				float ang = i * (Mathf.Tau / 4.0f) + 0.78f;
				float r = (i == 0) ? 0.15f : (1.05f + (float)rng.NextDouble() * 0.75f);
				float y = 5.35f - r * 0.28f;
				Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
				Basis rot = Basis.FromEuler(new Vector3(Mathf.DegToRad(-78.0f + (float)rng.NextDouble() * 18.0f), ang + 0.5f, 0.0f));
				float tam = 2.55f + (float)rng.NextDouble() * 0.55f;
				EmitirTarjetaHojaPlana(st, c, rot, tam, tam, centroCopa, 0.98f, 1.0f);
			}
			return st.Commit();
		}

		// Capa 1: Núcleo interno sombreado (8 tarjetas densas que dan volumen profundo y 0 huecos vacíos)
		for (int i = 0; i < 8; i++)
		{
			float ang = i * (Mathf.Tau / 8.0f) + (float)(rng.NextDouble() * 0.45);
			float r = 0.55f + (float)rng.NextDouble() * 0.65f;
			float y = 3.45f + (float)rng.NextDouble() * 1.15f;
			Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
			Basis rot = Basis.FromEuler(new Vector3(
				Mathf.DegToRad(-40.0f + (float)rng.NextDouble() * 80.0f),
				ang + (float)(rng.NextDouble() * 1.4),
				Mathf.DegToRad(-30.0f + (float)rng.NextDouble() * 60.0f)
			));
			float tam = 2.05f + (float)rng.NextDouble() * 0.55f;
			EmitirTarjetaHojaCurva(st, c, rot, tam, tam, 0.24f, centroCopa, 0.52f + (float)rng.NextDouble() * 0.14f, 0.35f);
		}

		// Capa 2: 16 tarjetas perimetrales en 6 lóbulos frondosos (silueta orgánica de mango/samán a nivel de calle y dron)
		for (int i = 0; i < 16; i++)
		{
			float ang = i * (Mathf.Tau / 16.0f) + (float)(rng.NextDouble() * 0.22 - 0.11);
			float lobulo = 1.0f + 0.16f * Mathf.Sin(ang * 5.0f);
			float r = (1.55f + (float)rng.NextDouble() * 0.68f) * lobulo;
			float y = 3.20f + (i % 3) * 0.52f + (float)rng.NextDouble() * 0.45f;
			Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
			// Inclinar mirando hacia afuera y algo hacia el cielo para lucir lleno desde arriba y desde la acera
			Basis rot = Basis.FromEuler(new Vector3(
				Mathf.DegToRad(-58.0f + (float)rng.NextDouble() * 44.0f),
				ang + Mathf.Pi * 0.5f + (float)(rng.NextDouble() * 0.6 - 0.3),
				Mathf.DegToRad(-24.0f + (float)rng.NextDouble() * 48.0f)
			));
			float tam = 1.95f + (float)rng.NextDouble() * 0.58f;
			EmitirTarjetaHojaCurva(st, c, rot, tam, tam * 0.94f, 0.28f, centroCopa, 0.78f + (float)rng.NextDouble() * 0.18f, 0.85f);
		}

		// Capa 3: 14 tarjetas de domo superior soleado (vista aérea/dron súper frondosa con relieve natural)
		for (int i = 0; i < 14; i++)
		{
			float ang = i * 2.39996f; // Ángulo áureo para distribución uniforme sin líneas
			float r = (i < 3) ? (0.18f + i * 0.28f) : (0.95f + (float)rng.NextDouble() * 1.15f);
			float y = 5.45f - r * 0.34f + (float)rng.NextDouble() * 0.42f;
			Vector3 c = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
			Basis rot = Basis.FromEuler(new Vector3(
				Mathf.DegToRad(-82.0f + (float)rng.NextDouble() * 26.0f), // Casi horizontales mirando +Y
				ang + (float)(rng.NextDouble() * 1.2),
				Mathf.DegToRad(-20.0f + (float)rng.NextDouble() * 40.0f)
			));
			float tam = 1.85f + (float)rng.NextDouble() * 0.65f;
			EmitirTarjetaHojaCurva(st, c, rot, tam, tam, 0.22f, centroCopa, 0.94f + (float)rng.NextDouble() * 0.18f, 1.0f);
		}

		st.GenerateTangents();
		return st.Commit();
	}

	private static ArrayMesh CrearMallaTroncoPalmera(bool esMovil)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Tronco alto esbelto y suavemente arqueado (típico chaguaramo / cocotero de patio en Maracay)
		int segs = esMovil ? 5 : 8;
		var pts = new Vector3[segs + 1];
		var rads = new float[segs + 1];
		var cols = new Color[segs + 1];
		for (int i = 0; i <= segs; i++)
		{
			float t = i / (float)segs;
			float y = -0.15f + t * 5.45f;
			float bend = Mathf.Sin(t * Mathf.Pi * 0.72f) * 0.38f;
			pts[i] = new Vector3(bend * 0.45f, y, bend);
			rads[i] = Mathf.Lerp(0.25f, 0.115f, Mathf.Pow(t, 0.65f));
			// Base ensanchada y cogollo superior verdoso-marrón
			if (i == 0) rads[i] = 0.29f;
			if (i == segs) rads[i] = 0.15f;
			float sh = (i == 0) ? 0.55f : (i >= segs - 1 ? 0.72f : 0.88f);
			cols[i] = (i == segs) ? new Color(0.36f, 0.48f, 0.24f) : new Color(sh, sh * 0.96f, sh * 0.90f);
		}
		EmitirTuboRama(st, pts, rads, cols, lados: esMovil ? 5 : 7, uvVScale: 1.05f);
		if (!esMovil) st.GenerateTangents();
		return st.Commit();
	}

	private static ArrayMesh CrearMallaCopaPalmera(bool esMovil)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Base del cogollo coincide con el tope del tronco curvo en t=1.0
		float bendTop = Mathf.Sin(Mathf.Pi * 0.72f) * 0.38f;
		Vector3 origen = new Vector3(bendTop * 0.45f, 5.22f, bendTop);

		// En móvil: 9 frondas planas curvas × 3 segs = 54 tris (vs 240 tris en PC -> -78% tris!)
		var tiers = esMovil
			? new (int count, float len, float width, float startPitchDeg, float droopDeg, float ao, float phase)[]
			{
				(4, 2.65f, 1.38f, 18.0f, 60.0f, 0.80f, 0.10f),
				(3, 2.75f, 1.40f, 40.0f, 54.0f, 0.98f, 0.62f),
				(2, 2.10f, 1.15f, 62.0f, 42.0f, 1.12f, 1.10f),
			}
			: new (int count, float len, float width, float startPitchDeg, float droopDeg, float ao, float phase)[]
			{
				(5, 2.55f, 1.24f, 16.0f, 62.0f, 0.76f, 0.10f),
				(6, 2.75f, 1.32f, 36.0f, 58.0f, 0.96f, 0.55f),
				(4, 2.05f, 1.08f, 60.0f, 44.0f, 1.12f, 0.95f),
			};

		int segs = esMovil ? 3 : 4;
		foreach (var tier in tiers)
		{
			for (int f = 0; f < tier.count; f++)
			{
				float yaw = tier.phase + f * (Mathf.Tau / tier.count) + ((f % 2 == 0) ? 0.11f : -0.09f);
				Vector3 dirXZ = new Vector3(Mathf.Cos(yaw), 0.0f, Mathf.Sin(yaw));
				Vector3 side = new Vector3(-dirXZ.Z, 0.0f, dirXZ.X);

				Vector3[] cPts = new Vector3[segs + 1];
				Vector3[] lPts = new Vector3[segs + 1];
				Vector3[] rPts = new Vector3[segs + 1];
				Vector3[] norms = new Vector3[segs + 1];

				Vector3 cur = origen;
				float segLen = tier.len / segs;
				for (int s = 0; s <= segs; s++)
				{
					float t = s / (float)segs;
					float pitchRad = Mathf.DegToRad(tier.startPitchDeg - tier.droopDeg * (t * t));
					if (s > 0)
					{
						float midT = (s - 0.5f) / segs;
						float midPitch = Mathf.DegToRad(tier.startPitchDeg - tier.droopDeg * (midT * midT));
						cur += (dirXZ * Mathf.Cos(midPitch) + Vector3.Up * Mathf.Sin(midPitch)) * segLen;
					}
					float w = tier.width * 0.5f * (0.45f + 0.55f * Mathf.Sin(t * Mathf.Pi * 0.85f + 0.15f));
					float vFoldDrop = esMovil ? 0.0f : (w * 0.24f);
					Vector3 nUp = (-dirXZ * Mathf.Sin(pitchRad) + Vector3.Up * Mathf.Cos(pitchRad)).Normalized();

					cPts[s] = cur;
					lPts[s] = cur - side * w - nUp * vFoldDrop;
					rPts[s] = cur + side * w - nUp * vFoldDrop;
					norms[s] = (nUp + Vector3.Up * 0.35f).Normalized();
				}

				for (int s = 0; s < segs; s++)
				{
					float t0 = s / (float)segs;
					float t1 = (s + 1) / (float)segs;
					float v0 = 1.0f - t0;
					float v1 = 1.0f - t1;
					float ao0 = Mathf.Clamp(tier.ao * (0.72f + 0.32f * t0), 0.45f, 1.15f);
					float ao1 = Mathf.Clamp(tier.ao * (0.72f + 0.32f * t1), 0.45f, 1.15f);
					Color col0 = new Color(ao0, ao0, ao0, 1.0f);
					Color col1 = new Color(ao1, ao1, ao1, 1.0f);
					Vector2 wv0 = new Vector2(t0 * t0 * 1.1f, 0.0f);
					Vector2 wv1 = new Vector2(t1 * t1 * 1.1f, 0.0f);

					if (esMovil)
					{
						// Cinta plana directa izq -> der (2 tris por segmento en vez de 4)
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.0f, v0)); st.SetUV2(wv0); st.AddVertex(lPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(0.0f, v1)); st.SetUV2(wv1); st.AddVertex(lPts[s + 1]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(1.0f, v1)); st.SetUV2(wv1); st.AddVertex(rPts[s + 1]);

						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.0f, v0)); st.SetUV2(wv0); st.AddVertex(lPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(1.0f, v1)); st.SetUV2(wv1); st.AddVertex(rPts[s + 1]);
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(1.0f, v0)); st.SetUV2(wv0); st.AddVertex(rPts[s]);
					}
					else
					{
						// Mitad izquierda (centro -> izq)
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.5f, v0)); st.SetUV2(wv0); st.AddVertex(cPts[s]);
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.0f, v0)); st.SetUV2(wv0); st.AddVertex(lPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(0.0f, v1)); st.SetUV2(wv1); st.AddVertex(lPts[s + 1]);

						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.5f, v0)); st.SetUV2(wv0); st.AddVertex(cPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(0.0f, v1)); st.SetUV2(wv1); st.AddVertex(lPts[s + 1]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(0.5f, v1)); st.SetUV2(wv1); st.AddVertex(cPts[s + 1]);

						// Mitad derecha (centro -> der)
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.5f, v0)); st.SetUV2(wv0); st.AddVertex(cPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(0.5f, v1)); st.SetUV2(wv1); st.AddVertex(cPts[s + 1]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(1.0f, v1)); st.SetUV2(wv1); st.AddVertex(rPts[s + 1]);

						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(0.5f, v0)); st.SetUV2(wv0); st.AddVertex(cPts[s]);
						st.SetNormal(norms[s + 1]); st.SetColor(col1); st.SetUV(new Vector2(1.0f, v1)); st.SetUV2(wv1); st.AddVertex(rPts[s + 1]);
						st.SetNormal(norms[s]); st.SetColor(col0); st.SetUV(new Vector2(1.0f, v0)); st.SetUV2(wv0); st.AddVertex(rPts[s]);
					}
				}
			}
		}

		if (!esMovil) st.GenerateTangents();
		return st.Commit();
	}

	private static ArrayMesh CrearMallaPosteCompleto()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// 1. Fuste tubular cónico hundido -0.45m bajo la base (jamás flota en pendientes/aceras) hasta 7.35m
		const int lados = 6;
		const float yBot = -0.45f;
		const float yTop = 7.35f;
		const float rBot = 0.115f;
		const float rTop = 0.068f;
		for (int i = 0; i < lados; i++)
		{
			float a0 = i * (Mathf.Tau / lados);
			float a1 = (i + 1) * (Mathf.Tau / lados);
			Vector3 n0 = new Vector3(Mathf.Cos(a0), 0.0f, Mathf.Sin(a0));
			Vector3 n1 = new Vector3(Mathf.Cos(a1), 0.0f, Mathf.Sin(a1));
			Vector3 b0 = new Vector3(n0.X * rBot, yBot, n0.Z * rBot);
			Vector3 b1 = new Vector3(n1.X * rBot, yBot, n1.Z * rBot);
			Vector3 t0 = new Vector3(n0.X * rTop, yTop, n0.Z * rTop);
			Vector3 t1 = new Vector3(n1.X * rTop, yTop, n1.Z * rTop);
			st.SetNormal(n0); st.AddVertex(b0);
			st.SetNormal(n1); st.AddVertex(b1);
			st.SetNormal(n1); st.AddVertex(t1);
			st.SetNormal(n0); st.AddVertex(b0);
			st.SetNormal(n1); st.AddVertex(t1);
			st.SetNormal(n0); st.AddVertex(t0);
		}

		// Helper para emitir cajas de la cruceta metálica y sus 3 aisladores
		void EmitirCaja(Vector3 c, Vector3 half)
		{
			Vector3[] v =
			{
				c + new Vector3(-half.X, -half.Y,  half.Z),
				c + new Vector3( half.X, -half.Y,  half.Z),
				c + new Vector3( half.X,  half.Y,  half.Z),
				c + new Vector3(-half.X,  half.Y,  half.Z),
				c + new Vector3(-half.X, -half.Y, -half.Z),
				c + new Vector3( half.X, -half.Y, -half.Z),
				c + new Vector3( half.X,  half.Y, -half.Z),
				c + new Vector3(-half.X,  half.Y, -half.Z),
			};
			(int a, int b, int cI, int d, Vector3 n)[] caras =
			{
				(0,1,2,3, Vector3.Back),
				(5,4,7,6, Vector3.Forward),
				(4,0,3,7, Vector3.Left),
				(1,5,6,2, Vector3.Right),
				(3,2,6,7, Vector3.Up),
				(4,5,1,0, Vector3.Down),
			};
			foreach (var f in caras)
			{
				st.SetNormal(f.n); st.AddVertex(v[f.a]);
				st.SetNormal(f.n); st.AddVertex(v[f.b]);
				st.SetNormal(f.n); st.AddVertex(v[f.cI]);
				st.SetNormal(f.n); st.AddVertex(v[f.a]);
				st.SetNormal(f.n); st.AddVertex(v[f.cI]);
				st.SetNormal(f.n); st.AddVertex(v[f.d]);
			}
		}

		// 2. Cruceta horizontal transversal (eje Z local = perpendicular a la calle) a Y = 6.50m
		EmitirCaja(new Vector3(0.0f, 6.50f, 0.0f), new Vector3(0.048f, 0.048f, 0.36f));
		// 3. Tres aisladores físicos sobre la cruceta donde aterrizan los 3 cables (-0.26, 0, +0.26)
		EmitirCaja(new Vector3(0.0f, 6.59f, -0.26f), new Vector3(0.032f, 0.048f, 0.032f));
		EmitirCaja(new Vector3(0.0f, 6.62f,  0.00f), new Vector3(0.034f, 0.072f, 0.034f));
		EmitirCaja(new Vector3(0.0f, 6.59f,  0.26f), new Vector3(0.032f, 0.048f, 0.032f));

		return st.Commit();
	}

	private void ConstruirPostes(List<float[]> datos)
	{
		int count = datos.Count;
		TotalPostes = count;
		_postes.Clear();
		_nodosPostesHalos.Clear();
		_nodosPostesConos.Clear();

		var meshPosteCompleto = CrearMallaPosteCompleto();
		var matAcero = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.58f, 0.60f), Roughness = 0.55f, Metallic = 0.45f };
		var meshBrazo = new BoxMesh { Size = new Vector3(0.22f, 0.12f, 1.65f) };
		_matLampPoste = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.84f, 0.86f, 0.88f),
			Roughness = 0.42f,
			Metallic = 0.35f,
			EmissionEnabled = false,
			Emission = new Color(1.0f, 0.86f, 0.50f),
			EmissionEnergyMultiplier = 4.6f
		};

		// Halos cálidos suaves en el suelo bajo cada poste
		float haloSz = _esMovil ? 9.2f : 12.0f;
		var meshHalo = new PlaneMesh { Size = new Vector2(haloSz, haloSz), SubdivideWidth = 1, SubdivideDepth = 1 };
		var shHalo = new Shader
		{
			Code = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
void fragment() {
	vec2 p = UV * 2.0 - vec2(1.0);
	float d2 = dot(p, p);
	if (d2 >= 1.0) discard;
	float t = 1.0 - sqrt(d2);
	float g = t * t * t;
	ALBEDO = vec3(1.0, 0.82, 0.44) * g * 0.62;
	ALPHA = g * 0.62;
}"
		};
		var matHalo = new ShaderMaterial { Shader = shHalo };

		var meshCono = new CylinderMesh
		{
			TopRadius = 0.32f,
			BottomRadius = 3.90f,
			Height = 6.90f,
			RadialSegments = 8,
			Rings = 1,
			CapTop = false,
			CapBottom = false
		};
		var shCono = new Shader
		{
			Code = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
varying float v_y;
void vertex() {
	v_y = VERTEX.y;
}
void fragment() {
	float t = clamp((v_y / 3.45) * 0.5 + 0.5, 0.0, 1.0);
	float borde = pow(abs(dot(normalize(NORMAL), normalize(VIEW))), 1.45);
	float foco = pow(t, 3.0) * 0.55;
	float haz = smoothstep(0.0, 0.28, t) * (0.10 + 0.16 * t);
	float alpha = (foco + haz) * borde;
	ALBEDO = vec3(1.0, 0.84, 0.48) * alpha;
	ALPHA = alpha;
}"
		};
		var matCono = new ShaderMaterial { Shader = shCono };

		// 1. Pre-construir todos los PosteEstado con altura corregida al terreno real (0 postes flotando!) y agrupar en chunks espaciales de 96m
		var chunks = new Dictionary<Vector2I, List<PosteEstado>>();
		int postesReasentados = 0;
		for (int i = 0; i < count; i++)
		{
			var d = datos[i];
			float px = d[0];
			float py = d[1];
			float pz = d[2];
			if (_mundoRef != null)
			{
				float ySuelo = _mundoRef.ObtenerAlturaSuelo(px, pz);
				if (Mathf.Abs(py - ySuelo) > 0.14f)
				{
					py = ySuelo;
					postesReasentados++;
				}
			}
			Vector3 pos = new Vector3(px, py, pz);
			float yaw = d.Length > 3 ? d[3] : 0.0f;

			var estado = new PosteEstado
			{
				Indice = i,
				Pos = pos,
				Yaw = yaw,
				Hp = 120.0f
			};
			_postes.Add(estado);

			Vector2I cKey = new Vector2I(Mathf.FloorToInt(pos.X / ChunkPostesSize), Mathf.FloorToInt(pos.Z / ChunkPostesSize));
			if (!chunks.TryGetValue(cKey, out var lista))
			{
				lista = new List<PosteEstado>(12);
				chunks[cKey] = lista;
			}
			lista.Add(estado);
		}

		bool esMovil = _esMovil;
		bool esIntPoste = esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		// Rango de visibilidad de postes siempre >= visCables + 173m para que NUNCA quede un cable visible sin sus 2 postes!
		float visPostes = esMovil ? 285.0f : (esIntPoste ? 310.0f : 420.0f);
		float visHalos = esMovil ? 95.0f : (esIntPoste ? 115.0f : 220.0f);
		var shapePoste = new CylinderShape3D { Radius = 0.34f, Height = 7.4f };

		foreach (var kv in chunks)
		{
			var lista = kv.Value;
			if (lista.Count == 0) continue;

			float sumX = 0.0f, sumY = 0.0f, sumZ = 0.0f;
			for (int k = 0; k < lista.Count; k++)
			{
				sumX += lista[k].Pos.X;
				sumY += lista[k].Pos.Y;
				sumZ += lista[k].Pos.Z;
			}
			Vector3 chunkOrigin = new Vector3(sumX / lista.Count, sumY / lista.Count, sumZ / lista.Count);

			var mmTubos = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshPosteCompleto, InstanceCount = lista.Count };
			var mmBrazos = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshBrazo, InstanceCount = lista.Count };
			var mmHalos = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshHalo, InstanceCount = lista.Count };
			var mmConos = esIntPoste ? null : new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshCono, InstanceCount = lista.Count };

			var colChunk = new StaticBody3D { Name = $"ColisionPostes_{kv.Key.X}_{kv.Key.Y}" };
			colChunk.SetMeta("is_postes_ambient", true);

			for (int k = 0; k < lista.Count; k++)
			{
				var p = lista[k];
				p.IndiceLocal = k;
				p.ChunkOrigin = chunkOrigin;
				p.MmTubo = mmTubos;
				p.MmBrazo = mmBrazos;
				p.MmHalo = mmHalos;
				p.MmCono = mmConos;

				Basis rot = Basis.FromEuler(new Vector3(0.0f, p.Yaw, 0.0f));
				Vector3 lp = p.Pos - chunkOrigin;
				mmTubos.SetInstanceTransform(k, new Transform3D(rot, lp));
				mmBrazos.SetInstanceTransform(k, new Transform3D(rot, lp + rot * new Vector3(0.0f, 7.25f, -0.75f)));
				mmHalos.SetInstanceTransform(k, new Transform3D(Basis.Identity, lp + rot * new Vector3(0.0f, 0.36f, -1.55f)));
				mmConos?.SetInstanceTransform(k, new Transform3D(Basis.Identity, lp + rot * new Vector3(0.0f, 3.74f, -1.35f)));

				var colP = new CollisionShape3D
				{
					Shape = shapePoste,
					Position = p.Pos + new Vector3(0.0f, 3.65f, 0.0f)
				};
				colChunk.AddChild(colP);
				p.ColPoste = colP;
			}

			AddChild(new MultiMeshInstance3D { Name = $"Postes_Tubos_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmTubos, MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPostes });
			AddChild(new MultiMeshInstance3D { Name = $"Postes_Luminarias_{kv.Key.X}_{kv.Key.Y}", Position = chunkOrigin, Multimesh = mmBrazos, MaterialOverride = _matLampPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPostes });

			var nodoHalo = new MultiMeshInstance3D
			{
				Name = $"Postes_Halos_{kv.Key.X}_{kv.Key.Y}",
				Position = chunkOrigin,
				Multimesh = mmHalos,
				MaterialOverride = matHalo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visHalos,
				Visible = false
			};
			AddChild(nodoHalo);
			_nodosPostesHalos.Add(nodoHalo);

			if (mmConos != null)
			{
				var nodoCono = new MultiMeshInstance3D
				{
					Name = $"Postes_Conos_{kv.Key.X}_{kv.Key.Y}",
					Position = chunkOrigin,
					Multimesh = mmConos,
					MaterialOverride = matCono,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = visHalos,
					Visible = false
				};
				AddChild(nodoCono);
				_nodosPostesConos.Add(nodoCono);
			}

			AddChild(colChunk);
		}

		if (postesReasentados > 0)
			TelemetriaLive.Info("POSTES", $"Postes chunked en {chunks.Count} bloques de {ChunkPostesSize:F0}m (reasentados al terreno={postesReasentados}).");

		// Pool dinámico de OmniLight3D reales solo en PC con GPU dedicada (4 postes más cercanos)
		int numLuces = (esMovil || GestorGraficosMaracay.EsGpuIntegradaActual) ? 0 : 4;
		_poolLucesPostes = new OmniLight3D[numLuces];
		for (int k = 0; k < _poolLucesPostes.Length; k++)
		{
			var luz = new OmniLight3D
			{
				Name = $"LuzPosteDinamica_{k}",
				LightColor = new Color(1.0f, 0.83f, 0.48f),
				LightEnergy = 2.6f,
				OmniRange = 19.0f,
				OmniAttenuation = 1.4f,
				ShadowEnabled = false,
				Visible = false
			};
			AddChild(luz);
			_poolLucesPostes[k] = luz;
		}
	}

	/// <summary>
	/// Modula en GPU la amplitud y velocidad del viento sobre todo el follaje y palmeras de Maracay (0 draw calls extra).
	/// </summary>
	public void ActualizarVientoFollaje(float intensidadViento01)
	{
		float f = Mathf.Clamp(intensidadViento01, 0.0f, 1.0f);
		if (Mathf.Abs(f - _ultimoVientoFollaje) < 0.02f) return;
		_ultimoVientoFollaje = f;
		if (_matCopaArbol != null)
		{
			_matCopaArbol.SetShaderParameter("viento_amp", Mathf.Lerp(0.068f, 0.48f, f));
			_matCopaArbol.SetShaderParameter("viento_vel", Mathf.Lerp(1.50f, 5.80f, f));
		}
		if (_matCopaPalma != null)
		{
			_matCopaPalma.SetShaderParameter("viento_amp", Mathf.Lerp(0.125f, 0.68f, f));
			_matCopaPalma.SetShaderParameter("viento_vel", Mathf.Lerp(1.35f, 6.20f, f));
		}
	}

	/// <summary>
	/// Busca un poste o árbol intacto cercano para atraer descargas eléctricas reales de la Tormenta Extrema.
	/// </summary>
	public bool BuscarObjetivoAltoParaRayo(Vector3 centro, float radio, out Vector3 puntoAlto)
	{
		puntoAlto = centro;
		float rSq = radio * radio;
		float mejorDistSq = rSq;
		bool encontro = false;

		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			float dx = p.Pos.X - centro.X;
			float dz = p.Pos.Z - centro.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < mejorDistSq)
			{
				mejorDistSq = dSq;
				puntoAlto = p.Pos + Vector3.Up * 6.8f;
				encontro = true;
			}
		}

		if (!encontro)
		{
			for (int i = 0; i < _arboles.Count; i++)
			{
				var a = _arboles[i];
				if (a.Destruido) continue;
				float dx = a.Pos.X - centro.X;
				float dz = a.Pos.Z - centro.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq < mejorDistSq)
				{
					mejorDistSq = dSq;
					puntoAlto = a.Pos + Vector3.Up * 5.2f;
					encontro = true;
				}
			}
		}

		return encontro;
	}

	/// <summary>
	/// Impacto directo de rayo intenso sobre el tendido eléctrico: derriba el poste golpeado y propaga un arco
	/// de alto voltaje por los tramos conectados, tumbando postes vecinos, reventando transformadores y tumbando cables.
	/// </summary>
	public bool DestruirLineaElectricaPorRayo(Vector3 punto, GestorDestruccion gestor)
	{
		int mejorIdx = -1;
		float mejorDSq = 26.0f * 26.0f;
		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			float dx = p.Pos.X - punto.X;
			float dz = p.Pos.Z - punto.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < mejorDSq)
			{
				mejorDSq = dSq;
				mejorIdx = i;
			}
		}
		if (mejorIdx < 0) return false;

		var pCentral = _postes[mejorIdx];
		// Recopilar el poste impactado + hasta 2 postes vecinos conectados por la misma línea eléctrica!
		var objetivos = new List<PosteEstado> { pCentral };
		if (pCentral.TramosConectados != null)
		{
			foreach (int idxTramo in pCentral.TramosConectados)
			{
				if (idxTramo < 0 || idxTramo >= _tramosCable.Count) continue;
				var tr = _tramosCable[idxTramo];
				int otro = tr.PosteA == mejorIdx ? tr.PosteB : tr.PosteA;
				if (otro >= 0 && otro < _postes.Count && !_postes[otro].Derribado && !objetivos.Contains(_postes[otro]))
				{
					objetivos.Add(_postes[otro]);
					if (objetivos.Count >= 3) break;
				}
			}
		}

		foreach (var po in objetivos)
		{
			Vector3 posTop = po.Pos + Vector3.Up * 6.5f;
			DanarPosteEnPunto(po.Pos + Vector3.Up * 2.0f, 340.0f, gestor);
			if (gestor != null)
			{
				gestor.CrearFlashLuzTemporal(posTop, 42.0f, 11.5f, 0.34f);
				gestor.RegistrarZonaFuego(po.Pos + Vector3.Up * 0.25f, 2.8f, 18.0f, 0.95f, "cortocircuito eléctrico");
				// Lluvia de chispas de arco eléctrico azul-blanco en el transformador y cables caídos
				for (int s = 0; s < 5; s++)
				{
					Vector3 vel = new Vector3((float)GD.RandRange(-9.5, 9.5), (float)GD.RandRange(2.5, 10.5), (float)GD.RandRange(-9.5, 9.5));
					gestor.CrearPuffVfx(posTop, vel, 0.28f, 1.55f, 0.42f, new Color(0.58f, 0.90f, 1.0f, 0.96f), esFuego: true);
				}
			}
		}
		return true;
	}

	/// <summary>
	/// Enciende o apaga automáticamente todos los postes de alumbrado público según el horario/clima de Maracay.
	/// </summary>
	public void ActualizarLucesPostes(bool encendidas, float factorOscuridad, Camera3D cam)
	{
		if (_lucesPostesEncendidas != encendidas)
		{
			_lucesPostesEncendidas = encendidas;
			if (_matLampPoste != null) _matLampPoste.EmissionEnabled = encendidas;
			foreach (var mCan in _matsCanopyLuz)
			{
				if (mCan != null)
				{
					mCan.EmissionEnabled = encendidas;
					mCan.AlbedoColor = encendidas ? new Color(1.0f, 0.97f, 0.88f) : new Color(0.76f, 0.78f, 0.80f);
				}
			}
			for (int i = 0; i < _nodosPostesHalos.Count; i++)
				if (_nodosPostesHalos[i] != null) _nodosPostesHalos[i].Visible = encendidas;
			// En móvil y GPUs integradas (Intel HD) omitir conos volumétricos aditivos (ahorra fuerte overdraw nocturno)
			bool mostrarConos = encendidas && !_esMovil && !GestorGraficosMaracay.EsGpuIntegradaActual;
			for (int i = 0; i < _nodosPostesConos.Count; i++)
				if (_nodosPostesConos[i] != null) _nodosPostesConos[i].Visible = mostrarConos;
			if (!encendidas && _poolLucesPostes != null)
			{
				foreach (var l in _poolLucesPostes) if (l != null) l.Visible = false;
			}
		}

		if (!encendidas || _poolLucesPostes == null || _poolLucesPostes.Length == 0 || cam == null || _postes.Count == 0) return;

		_acumPoolLuces += (float)GetProcessDeltaTime();
		if (_acumPoolLuces < 0.35f) return;
		_acumPoolLuces = 0.0f;

		int n = _poolLucesPostes.Length;
		Vector3 camPos = cam.GlobalPosition;
		Span<int> mejores = stackalloc int[n];
		Span<float> mejoresDistSq = stackalloc float[n];
		for (int k = 0; k < n; k++) { mejores[k] = -1; mejoresDistSq[k] = 55.0f * 55.0f; }

		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			float dSq = p.Pos.DistanceSquaredTo(camPos);
			if (dSq >= mejoresDistSq[n - 1]) continue;

			int ins = n - 1;
			while (ins > 0 && dSq < mejoresDistSq[ins - 1])
			{
				mejoresDistSq[ins] = mejoresDistSq[ins - 1];
				mejores[ins] = mejores[ins - 1];
				ins--;
			}
			mejoresDistSq[ins] = dSq;
			mejores[ins] = i;
		}

		float energia = Mathf.Lerp(1.6f, 2.8f, Mathf.Clamp(factorOscuridad, 0.0f, 1.0f));
		for (int k = 0; k < n; k++)
		{
			var luz = _poolLucesPostes[k];
			if (mejores[k] >= 0)
			{
				var p = _postes[mejores[k]];
				Basis rot = Basis.FromEuler(new Vector3(0, p.Yaw, 0));
				luz.GlobalPosition = p.Pos + rot * new Vector3(0.0f, 6.75f, -1.45f);
				luz.LightEnergy = energia;
				luz.Visible = true;
			}
			else
			{
				luz.Visible = false;
			}
		}
	}

	private void ConstruirCarros(List<float[]> datos)
	{
		var mundo = GetParent() as Mundo;
		_puntosCarrosIniciales.Clear();
		_carros.Clear();

		foreach (var d in datos)
		{
			if (d == null || d.Length < 3) continue;
			float cy = d[1];
			if (mundo != null)
			{
				float sy = mundo.ObtenerAlturaSuelo(d[0], d[2]);
				if (Mathf.Abs(cy - sy) > 0.18f) cy = sy;
			}
			Vector3 pos = new Vector3(d[0], cy, d[2]);
			float yaw = d.Length > 3 ? d[3] : 0.0f;
			int colIdx = d.Length > 4 ? (int)d[4] : _puntosCarrosIniciales.Count;
			_puntosCarrosIniciales.Add((pos, yaw, colIdx, false));
		}

		// Inyectar autos recargando en paralelo a los surtidores + pista despejada de la gasolinera
		Vector2 bayBus = new Vector2(AutobusSectorZero.PosicionEstacionamientoNocturno.X, AutobusSectorZero.PosicionEstacionamientoNocturno.Z);
		foreach (var est in _estaciones)
		{
			var candidatos = new List<(Vector3 pos, float yaw, int colIdx)>();
			float yawParalelo = est.Yaw + Mathf.Pi * 0.5f;
			for (int si = 0; si < est.Surtidores.Count; si++)
			{
				var sr = est.Surtidores[si];
				float sideSign = (si % 2 == 0) ? 1.0f : -1.0f;
				Vector3 posPumpCar = sr.Pos + est.Rot * new Vector3(0.0f, 0.0f, sideSign * 2.45f);
				float yawCar = sideSign > 0.0f ? yawParalelo : yawParalelo + Mathf.Pi;
				candidatos.Add((posPumpCar, yawCar, (si * 2) % ColoresCarros.Length));
			}

			(float lx, float lz, float yawAbs, int col)[] periferia =
			{
				(-est.Largo * 0.58f, -est.Ancho * 0.30f, yawParalelo, 1),
				( est.Largo * 0.58f,  est.Ancho * 0.30f, yawParalelo + Mathf.Pi, 2),
			};
			foreach (var pf in periferia)
			{
				Vector3 pW = est.Centro + est.Rot * new Vector3(pf.lx, 0.0f, pf.lz);
				candidatos.Add((pW, pf.yawAbs, pf.col));
			}

			foreach (var cand in candidatos)
			{
				float sy = mundo != null ? mundo.ObtenerAlturaSuelo(cand.pos.X, cand.pos.Z) : est.Centro.Y;
				Vector3 p = new Vector3(cand.pos.X, sy, cand.pos.Z);
				Vector2 p2 = new Vector2(p.X, p.Z);
				if (p2.DistanceTo(bayBus) < 12.5f) continue;

				bool libre = true;
				foreach (var ex in _puntosCarrosIniciales)
				{
					float dx = ex.Pos.X - p.X, dz = ex.Pos.Z - p.Z;
					if (dx * dx + dz * dz < 4.5f * 4.5f) { libre = false; break; }
				}
				if (libre && mundo != null)
				{
					libre = mundo.ObbDentroDeCalzadaLibre(p2, cand.yaw, 1.05f, 2.55f, 0.10f, permitirEnPatioGasolinera: true);
				}
				if (libre)
				{
					_puntosCarrosIniciales.Add((p, cand.yaw, cand.colIdx, true));
				}
			}
		}

		TotalCarros = _puntosCarrosIniciales.Count;
	}

	private static bool CirculoIntersectaObb2D(Vector2 centroObb, Vector2 right, Vector2 back, float halfW, float halfL, Vector2 pCirc, float radio)
	{
		Vector2 d = pCirc - centroObb;
		float lx = d.Dot(right);
		float lz = d.Dot(back);
		float cx = Mathf.Clamp(lx, -halfW, halfW);
		float cz = Mathf.Clamp(lz, -halfL, halfL);
		float dx = lx - cx;
		float dz = lz - cz;
		return dx * dx + dz * dz <= radio * radio;
	}

	private static bool ObbsIntersectan2D(
		Vector2 cA, Vector2 rA, Vector2 bA, float hwA, float hlA,
		Vector2 cB, Vector2 rB, Vector2 bB, float hwB, float hlB)
	{
		Vector2 diff = cB - cA;
		Span<Vector2> axes = stackalloc Vector2[4];
		axes[0] = rA;
		axes[1] = bA;
		axes[2] = rB;
		axes[3] = bB;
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

	public bool ObbIntersectaObstaculoUrbano(Vector2 centro, float yaw, float halfW, float halfL, float margen = 0.24f)
	{
		Vector2 right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
		Vector2 back = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));

		for (int i = 0; i < _surtidores.Count; i++)
		{
			var s = _surtidores[i];
			if (s.Explotado) continue;
			Vector2 s2 = new Vector2(s.Pos.X, s.Pos.Z);
			if (s2.DistanceSquaredTo(centro) > 36.0f) continue;
			Vector2 sr = new Vector2(Mathf.Cos(s.Yaw), -Mathf.Sin(s.Yaw));
			Vector2 sb = new Vector2(Mathf.Sin(s.Yaw), Mathf.Cos(s.Yaw));
			if (ObbsIntersectan2D(centro, right, back, halfW, halfL, s2, sr, sb, 1.22f + margen, 0.69f + margen))
				return true;
		}

		for (int i = 0; i < _estaciones.Count; i++)
		{
			var est = _estaciones[i];
			Vector2 e2 = new Vector2(est.Centro.X, est.Centro.Z);
			if (e2.DistanceSquaredTo(centro) > 625.0f) continue;
			for (int c = 0; c < est.Columnas.Count; c++)
			{
				Vector3 cw = est.Centro + est.Rot * est.Columnas[c].LocalPos;
				if (CirculoIntersectaObb2D(centro, right, back, halfW, halfL, new Vector2(cw.X, cw.Z), 0.34f + margen))
					return true;
			}
			if (est.NodoTotem != null)
			{
				if (CirculoIntersectaObb2D(centro, right, back, halfW, halfL, new Vector2(est.PosTotem.X, est.PosTotem.Z), 0.90f + margen))
					return true;
			}
		}

		for (int i = 0; i < _postes.Count; i++)
		{
			var p = _postes[i];
			if (p.Derribado) continue;
			Vector2 p2 = new Vector2(p.Pos.X, p.Pos.Z);
			if (p2.DistanceSquaredTo(centro) > 25.0f) continue;
			if (CirculoIntersectaObb2D(centro, right, back, halfW, halfL, p2, 0.28f + margen))
				return true;
		}

		for (int i = 0; i < _arboles.Count; i++)
		{
			var a = _arboles[i];
			if (a.Destruido) continue;
			Vector2 a2 = new Vector2(a.Pos.X, a.Pos.Z);
			if (a2.DistanceSquaredTo(centro) > 36.0f) continue;
			if (CirculoIntersectaObb2D(centro, right, back, halfW, halfL, a2, 0.48f + margen))
				return true;
		}

		for (int i = 0; i < _semaforos.Count; i++)
		{
			var sm = _semaforos[i];
			if (sm.Derribado) continue;
			Vector2 s2 = new Vector2(sm.Pos.X, sm.Pos.Z);
			if (s2.DistanceSquaredTo(centro) > 25.0f) continue;
			if (CirculoIntersectaObb2D(centro, right, back, halfW, halfL, s2, 0.32f + margen))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Tanques de agua venezolanos (azules y negros) sobre techos y platabandas — chunked espacialmente para culling fiable + colisión destructible + gravedad al colapsar.
	/// </summary>
	private void ConstruirTanquesTecho(List<float[]> datos)
	{
		int count = datos.Count;
		_tanquesTecho.Clear();
		var meshTanque = new CylinderMesh { TopRadius = 0.56f, BottomRadius = 0.62f, Height = 1.38f, RadialSegments = _esMovil ? 6 : 8, Rings = 1 };
		var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.45f, Metallic = 0.08f };
		Color azul = new Color(0.11f, 0.46f, 0.84f);
		Color negro = new Color(0.14f, 0.15f, 0.17f);

		var colBody = new StaticBody3D { Name = "ColisionTanquesTecho" };
		colBody.SetMeta("is_tanques_techo_ambient", true);

		const float chunkSz = 160.0f;
		var chunks = new Dictionary<Vector2I, List<TanqueTechoEstado>>();
		for (int i = 0; i < count; i++)
		{
			var d = datos[i];
			float sc = d.Length > 3 ? d[3] : 1.0f;
			int colTipo = d.Length > 4 ? (int)d[4] : 0;
			Color col = colTipo == 0 ? azul : negro;
			float yTanque = d[1];
			if (_mundoRef != null)
			{
				foreach (var edT in _mundoRef.ObtenerEdificiosCercanosEnChunks(new Vector3(d[0], d[1], d[2]), 18.0f))
				{
					if (edT.Footprint != null && edT.Footprint.Length >= 3 && EdificioInterior.PuntoEnPoligono(new Vector2(d[0], d[2]), edT.Footprint))
					{
						if (Mathf.Abs(yTanque - edT.TopY) > 0.08f) yTanque = edT.TopY;
						break;
					}
				}
			}
			Vector3 basePos = new Vector3(d[0], yTanque, d[2]);
			Vector3 pos = new Vector3(d[0], yTanque + 0.68f * sc, d[2]);

			var colShape = new CollisionShape3D
			{
				Shape = new CylinderShape3D { Radius = 0.62f * sc, Height = 1.38f * sc },
				Position = pos
			};
			colBody.AddChild(colShape);

			bool esAzul = colTipo == 0;
			var t = new TanqueTechoEstado
			{
				Indice = i,
				BasePos = basePos,
				Pos = pos,
				Escala = sc,
				Color = col,
				EsAzul = esAzul,
				// ~28% de los pipotes azules de azotea esconden un Botiquín 1ros Auxilios secreto (sin ningún indicador)
				TieneBotiquinOculto = esAzul && GD.Randf() < 0.28f,
				Hp = 28.0f,
				ColTanque = colShape
			};
			_tanquesTecho.Add(t);

			Vector2I ck = new Vector2I(Mathf.FloorToInt(pos.X / chunkSz), Mathf.FloorToInt(pos.Z / chunkSz));
			if (!chunks.TryGetValue(ck, out var lst)) { lst = new List<TanqueTechoEstado>(16); chunks[ck] = lst; }
			lst.Add(t);
		}

		float visTanques = _esMovil ? 185.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 210.0f : 320.0f);
		foreach (var kv in chunks)
		{
			var lst = kv.Value;
			if (lst.Count == 0) continue;
			float sx = 0.0f, sy = 0.0f, sz = 0.0f;
			for (int k = 0; k < lst.Count; k++) { sx += lst[k].Pos.X; sy += lst[k].Pos.Y; sz += lst[k].Pos.Z; }
			Vector3 orig = new Vector3(sx / lst.Count, sy / lst.Count, sz / lst.Count);
			var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = meshTanque, InstanceCount = lst.Count };
			for (int k = 0; k < lst.Count; k++)
			{
				var t = lst[k];
				t.IndiceLocal = k;
				t.ChunkOrigin = orig;
				t.MmTanque = mm;
				mm.SetInstanceTransform(k, new Transform3D(Basis.Identity.Scaled(Vector3.One * t.Escala), t.Pos - orig));
				mm.SetInstanceColor(k, t.Color);
			}
			AddChild(new MultiMeshInstance3D { Name = $"Techos_TanquesAgua_{kv.Key.X}_{kv.Key.Y}", Position = orig, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visTanques });
		}
		AddChild(colBody);
	}

	/// <summary>
	/// Casetas técnicas y cuartos de ascensor sobre azoteas de edificios de 3+ pisos — chunked espacialmente + colisión destructible + colapso.
	/// </summary>
	private void ConstruirCasetasTecho(List<float[]> datos)
	{
		int count = datos.Count;
		_casetasTecho.Clear();
		var meshCaseta = new BoxMesh { Size = Vector3.One };
		var mat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.75f, 0.72f), Roughness = 0.90f };

		var colBody = new StaticBody3D { Name = "ColisionCasetasTecho" };
		colBody.SetMeta("is_casetas_techo_ambient", true);

		const float chunkSz = 160.0f;
		var chunks = new Dictionary<Vector2I, List<CasetaTechoEstado>>();
		for (int i = 0; i < count; i++)
		{
			var d = datos[i];
			float sx = d.Length > 3 ? d[3] : 3.2f;
			float sy = d.Length > 4 ? d[4] : 2.0f;
			float sz = d.Length > 5 ? d[5] : 2.6f;
			float yaw = d.Length > 6 ? d[6] : 0.0f;
			float yCaseta = d[1];
			if (_mundoRef != null)
			{
				foreach (var edC in _mundoRef.ObtenerEdificiosCercanosEnChunks(new Vector3(d[0], d[1], d[2]), 18.0f))
				{
					if (edC.Footprint != null && edC.Footprint.Length >= 3 && EdificioInterior.PuntoEnPoligono(new Vector2(d[0], d[2]), edC.Footprint))
					{
						if (Mathf.Abs(yCaseta - edC.TopY) > 0.08f) yCaseta = edC.TopY - 0.03f;
						break;
					}
				}
			}
			Vector3 basePos = new Vector3(d[0], yCaseta, d[2]);
			Vector3 pos = new Vector3(d[0], yCaseta + sy * 0.5f, d[2]);
			Basis rot = Basis.FromEuler(new Vector3(0, yaw, 0));

			var colShape = new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(sx, sy, sz) },
				Transform = new Transform3D(rot, pos)
			};
			colBody.AddChild(colShape);

			var c = new CasetaTechoEstado
			{
				Indice = i,
				BasePos = basePos,
				Pos = pos,
				Tam = new Vector3(sx, sy, sz),
				Yaw = yaw,
				Hp = 55.0f,
				ColCaseta = colShape
			};
			_casetasTecho.Add(c);

			Vector2I ck = new Vector2I(Mathf.FloorToInt(pos.X / chunkSz), Mathf.FloorToInt(pos.Z / chunkSz));
			if (!chunks.TryGetValue(ck, out var lst)) { lst = new List<CasetaTechoEstado>(8); chunks[ck] = lst; }
			lst.Add(c);
		}

		float visCasetas = _esMovil ? 185.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 210.0f : 320.0f);
		foreach (var kv in chunks)
		{
			var lst = kv.Value;
			if (lst.Count == 0) continue;
			float cx = 0.0f, cy = 0.0f, cz = 0.0f;
			for (int k = 0; k < lst.Count; k++) { cx += lst[k].Pos.X; cy += lst[k].Pos.Y; cz += lst[k].Pos.Z; }
			Vector3 orig = new Vector3(cx / lst.Count, cy / lst.Count, cz / lst.Count);
			var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshCaseta, InstanceCount = lst.Count };
			for (int k = 0; k < lst.Count; k++)
			{
				var c = lst[k];
				c.IndiceLocal = k;
				c.ChunkOrigin = orig;
				c.MmCaseta = mm;
				Basis rot = Basis.FromEuler(new Vector3(0.0f, c.Yaw, 0.0f));
				mm.SetInstanceTransform(k, new Transform3D(rot.Scaled(c.Tam), c.Pos - orig));
			}
			AddChild(new MultiMeshInstance3D { Name = $"Techos_CasetasAscensor_{kv.Key.X}_{kv.Key.Y}", Position = orig, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visCasetas });
		}
		AddChild(colBody);
	}

	private static bool Segmentos2DIntersectan(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
	{
		static bool Ccw(Vector2 p, Vector2 q, Vector2 r) => (r.Y - p.Y) * (q.X - p.X) > (q.Y - p.Y) * (r.X - p.X);
		return (Ccw(a, c, d) != Ccw(b, c, d)) && (Ccw(a, b, c) != Ccw(a, b, d));
	}

	private bool CableAtraviesaEdificio(Vector3 posA, Vector3 posB)
	{
		if (_mundoRef == null) return false;
		Vector2 a2 = new Vector2(posA.X, posA.Z);
		Vector2 b2 = new Vector2(posB.X, posB.Z);
		Vector2 mid2 = (a2 + b2) * 0.5f;
		float dist = a2.DistanceTo(b2);
		float minCableY = Mathf.Min(posA.Y, posB.Y) + 5.65f;
		float minX = Mathf.Min(a2.X, b2.X);
		float maxX = Mathf.Max(a2.X, b2.X);
		float minZ = Mathf.Min(a2.Y, b2.Y);
		float maxZ = Mathf.Max(a2.Y, b2.Y);

		foreach (var ed in _mundoRef.ObtenerEdificiosCercanosEnChunks(new Vector3(mid2.X, 0.0f, mid2.Y), dist * 0.52f + 12.0f))
		{
			if (ed.Clase == "muro_perimetral" || ed.Footprint == null || ed.Footprint.Length < 3) continue;
			if (ed.TopY < minCableY) continue;
			if (maxX < ed.MinX || minX > ed.MaxX || maxZ < ed.MinZ || minZ > ed.MaxZ) continue;
			if (EdificioInterior.PuntoEnPoligono(mid2, ed.Footprint)) return true;
			int n = ed.Footprint.Length;
			for (int k = 0; k < n; k++)
			{
				if (Segmentos2DIntersectan(a2, b2, ed.Footprint[k], ed.Footprint[(k + 1) % n]))
					return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Tendido eléctrico aéreo conectado poste-a-poste sobre crucetas reales con aisladores,
	/// filtrado contra edificios/cruces diagonales irreales y chunked espacialmente para garantizar
	/// que jamás aparezcan cables flotando sin postes ni cortados a mitad de cuadra.
	/// </summary>
	private void ConstruirTendidoElectrico(List<float[]> postes, List<int[]> cables)
	{
		_tramosCable.Clear();
		_chunksCables.Clear();
		foreach (var p in _postes)
			p.TramosConectados = null;

		const int vertsPorCinta = (CableSegs + 1) * 2;
		const int vertsPorLinea = vertsPorCinta * 2;
		const int vertsPorTramo = CableLineas * vertsPorLinea;
		const int indicesPorCinta = CableSegs * 6;
		const int indicesPorTramo = CableLineas * 2 * indicesPorCinta;

		// 1. Filtrar tramos válidos, eliminar saltos diagonales irreales y cables que atraviesan edificios
		var tramosPorChunk = new Dictionary<Vector2I, List<TramoCableEstado>>();
		var edgesVistos = new HashSet<long>();
		int filtradosEdificio = 0;
		int filtradosGeometria = 0;

		foreach (var edge in cables)
		{
			if (edge == null || edge.Length < 2) continue;
			int ia = edge[0];
			int ib = edge[1];
			if (ia < 0 || ib < 0 || ia >= _postes.Count || ib >= _postes.Count || ia == ib) continue;

			long eKey = ia < ib ? (((long)ia << 32) | (uint)ib) : (((long)ib << 32) | (uint)ia);
			if (!edgesVistos.Add(eKey)) continue;

			PosteEstado pA = _postes[ia];
			PosteEstado pB = _postes[ib];
			Vector3 aBase = pA.Pos;
			Vector3 bBase = pB.Pos;
			Vector2 dXZ = new Vector2(bBase.X - aBase.X, bBase.Z - aBase.Z);
			float dist = dXZ.Length();
			if (dist < 5.5f || dist > 62.0f) { filtradosGeometria++; continue; }

			Vector2 uXZ = dXZ / dist;
			float armDot = Mathf.Sin(pA.Yaw) * Mathf.Sin(pB.Yaw) + Mathf.Cos(pA.Yaw) * Mathf.Cos(pB.Yaw);
			float alignA = Mathf.Abs(uXZ.X * Mathf.Cos(pA.Yaw) - uXZ.Y * Mathf.Sin(pA.Yaw));
			float alignB = Mathf.Abs(uXZ.X * Mathf.Cos(pB.Yaw) - uXZ.Y * Mathf.Sin(pB.Yaw));

			// Rechazar cruces diagonales largos entre aceras opuestas o saltos de esquina desalineados
			if (armDot < -0.5f && dist > 38.0f) { filtradosGeometria++; continue; }
			if (dist > 34.0f && (alignA < 0.52f || alignB < 0.52f)) { filtradosGeometria++; continue; }
			if (CableAtraviesaEdificio(aBase, bBase)) { filtradosEdificio++; continue; }

			Vector2 perpXZ = new Vector2(-uXZ.Y, uXZ.X);
			Vector3 sideDir = new Vector3(perpXZ.X, 0.0f, perpXZ.Y);
			float sagNormal = Mathf.Clamp(dist * 0.015f, 0.28f, 0.62f);

			// Orientar el orden de los 3 hilos sobre cada cruceta para que los 3 cables corran paralelos sin cruzarse
			Vector3 crossA = Basis.FromEuler(new Vector3(0.0f, pA.Yaw, 0.0f)) * Vector3.Back;
			Vector3 crossB = Basis.FromEuler(new Vector3(0.0f, pB.Yaw, 0.0f)) * Vector3.Back;
			float signA = crossA.Dot(sideDir) >= 0.0f ? 1.0f : -1.0f;
			float signB = crossB.Dot(sideDir) >= 0.0f ? 1.0f : -1.0f;

			int tramoIdx = _tramosCable.Count;
			var tramo = new TramoCableEstado
			{
				PosteA = ia,
				PosteB = ib,
				SideDir = sideDir,
				SignCrucetaA = signA,
				SignCrucetaB = signB,
				Dist = dist,
				SagNormal = sagNormal
			};
			_tramosCable.Add(tramo);

			pA.TramosConectados ??= new List<int>(3);
			pA.TramosConectados.Add(tramoIdx);
			pB.TramosConectados ??= new List<int>(3);
			pB.TramosConectados.Add(tramoIdx);

			Vector3 mid = (aBase + bBase) * 0.5f;
			Vector2I ck = new Vector2I(Mathf.FloorToInt(mid.X / ChunkPostesSize), Mathf.FloorToInt(mid.Z / ChunkPostesSize));
			if (!tramosPorChunk.TryGetValue(ck, out var lst)) { lst = new List<TramoCableEstado>(12); tramosPorChunk[ck] = lst; }
			lst.Add(tramo);
		}

		TotalCablesElectricos = _tramosCable.Count;
		if (_tramosCable.Count == 0) return;

		var matCable = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.08f, 0.09f, 0.11f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};

		bool esInt = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		// Siempre estrictamente menor que visPostes (margen >= 173m) -> imposible ver un cable sin sus 2 postes!
		float visCables = _esMovil ? 112.0f : (esInt ? 135.0f : 230.0f);

		foreach (var kv in tramosPorChunk)
		{
			var lista = kv.Value;
			if (lista.Count == 0) continue;

			float sx = 0.0f, sy = 0.0f, sz = 0.0f;
			for (int i = 0; i < lista.Count; i++)
			{
				Vector3 mid = (_postes[lista[i].PosteA].Pos + _postes[lista[i].PosteB].Pos) * 0.5f;
				sx += mid.X; sy += mid.Y + 6.4f; sz += mid.Z;
			}
			Vector3 chunkOrigin = new Vector3(sx / lista.Count, sy / lista.Count, sz / lista.Count);

			var ch = new CablesChunk
			{
				ChunkOrigin = chunkOrigin,
				Mesh = new ArrayMesh(),
				Verts = new Vector3[lista.Count * vertsPorTramo],
				Indices = new int[lista.Count * indicesPorTramo],
				Sucio = true
			};

			int idxCursor = 0;
			for (int ti = 0; ti < lista.Count; ti++)
			{
				var tramo = lista[ti];
				tramo.Chunk = ch;
				tramo.VertBase = ti * vertsPorTramo;
				RecalcularTramoCable(tramo);

				for (int linea = 0; linea < CableLineas; linea++)
				{
					int baseH = tramo.VertBase + linea * vertsPorLinea;
					int baseV = baseH + vertsPorCinta;
					for (int cinta = 0; cinta < 2; cinta++)
					{
						int vBase = cinta == 0 ? baseH : baseV;
						for (int s = 0; s < CableSegs; s++)
						{
							int v0 = vBase + s * 2;
							int v1 = v0 + 1;
							int v2 = v0 + 2;
							int v3 = v0 + 3;
							ch.Indices[idxCursor++] = v0;
							ch.Indices[idxCursor++] = v2;
							ch.Indices[idxCursor++] = v3;
							ch.Indices[idxCursor++] = v0;
							ch.Indices[idxCursor++] = v3;
							ch.Indices[idxCursor++] = v1;
						}
					}
				}
			}

			ch.Nodo = new MeshInstance3D
			{
				Name = $"TendidoElectrico_{kv.Key.X}_{kv.Key.Y}",
				Position = chunkOrigin,
				Mesh = ch.Mesh,
				MaterialOverride = matCable,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visCables
			};
			AddChild(ch.Nodo);
			_chunksCables.Add(ch);
		}

		RefrescarMallasCablesSucias();
		TelemetriaLive.Info("POSTES", $"Tendido eléctrico: {_tramosCable.Count} tramos en {_chunksCables.Count} chunks (filtrados: edificios={filtradosEdificio}, geom={filtradosGeometria}).");
	}

	/// <summary>
	/// Semáforos reales y destructibles en cruces #15 (Calle Aragua / Av. Ramón Narváez / Av. David Concepción)
	/// y #29 (Av. Bolívar / Av. Ramón Narváez, esquina Bomba de Gasolina), sincronizados con reloj real VET.
	/// </summary>
	private void ConstruirSemaforos(List<float[]> datos)
	{
		TotalSemaforos = datos.Count;
		_semaforos.Clear();

		_matSemRojoOn = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.14f, 0.10f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matSemRojoOff = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.05f, 0.05f), Roughness = 0.6f };
		_matSemAmbarOn = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.78f, 0.10f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matSemAmbarOff = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.18f, 0.04f), Roughness = 0.6f };
		_matSemVerdeOn = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.96f, 0.36f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matSemVerdeOff = new StandardMaterial3D { AlbedoColor = new Color(0.04f, 0.22f, 0.08f), Roughness = 0.6f };

		var matPoste = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.27f, 0.30f), Metallic = 0.55f, Roughness = 0.45f };
		var matCaja = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.72f, 0.10f), Roughness = 0.42f };
		var matFondo = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.09f, 0.10f), Roughness = 0.7f };

		var meshPoste = new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.14f, Height = 6.2f, RadialSegments = 8, Rings = 1 };
		var meshBrazo = new BoxMesh { Size = new Vector3(4.0f, 0.16f, 0.16f) };
		var meshCajaMain = new BoxMesh { Size = new Vector3(0.46f, 1.18f, 0.34f) };
		var meshFondo = new BoxMesh { Size = new Vector3(0.38f, 1.06f, 0.08f) };
		var meshLente = new CylinderMesh { TopRadius = 0.125f, BottomRadius = 0.125f, Height = 0.08f, RadialSegments = 10, Rings = 1 };

		var colBody = new StaticBody3D { Name = "ColisionSemaforos" };
		colBody.SetMeta("is_semaforos_ambient", true);
		var shapePoste = new CylinderShape3D { Radius = 0.22f, Height = 6.2f };
		var shapeBrazo = new BoxShape3D { Size = new Vector3(4.0f, 0.36f, 0.36f) };

		float visSem = _esMovil ? 115.0f : 0.0f;
		for (int i = 0; i < datos.Count; i++)
		{
			var d = datos[i];
			float ySem = d[1];
			if (_mundoRef != null)
			{
				float ySueloSem = _mundoRef.ObtenerAlturaSuelo(d[0], d[2]);
				if (Mathf.Abs(ySem - ySueloSem) > 0.25f) ySem = ySueloSem;
			}
			Vector3 pos = new Vector3(d[0], ySem, d[2]);
			float yaw = d.Length > 3 ? d[3] : 0.0f;
			int fase = d.Length > 4 ? (int)d[4] : 0;
			int cruceId = d.Length > 5 ? (int)d[5] : 15;
			Basis rot = Basis.FromEuler(new Vector3(0, yaw, 0));

			var nodo = new Node3D
			{
				Name = $"Semaforo_Cruce{cruceId}_{i}",
				Position = pos,
				Rotation = new Vector3(0, yaw, 0)
			};

			nodo.AddChild(new MeshInstance3D { Mesh = meshPoste, Position = new Vector3(0, 3.1f, 0), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visSem });
			nodo.AddChild(new MeshInstance3D { Mesh = meshBrazo, Position = new Vector3(-1.9f, 5.75f, 0), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visSem });

			// Dos cabezales de semáforo: principal sobre la vía (brazo -3.1m) y auxiliar en el poste (3.65m altura)
			var lentesR = new MeshInstance3D[2];
			var lentesA = new MeshInstance3D[2];
			var lentesV = new MeshInstance3D[2];
			Vector3[] cabezalPos = { new Vector3(-3.15f, 5.55f, 0.10f), new Vector3(-0.35f, 3.65f, 0.16f) };

			for (int cIdx = 0; cIdx < 2; cIdx++)
			{
				var cab = new Node3D { Position = cabezalPos[cIdx] };
				cab.AddChild(new MeshInstance3D { Mesh = meshCajaMain, MaterialOverride = matCaja, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visSem });
				cab.AddChild(new MeshInstance3D { Mesh = meshFondo, Position = new Vector3(0, 0, 0.15f), MaterialOverride = matFondo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visSem });

				lentesR[cIdx] = new MeshInstance3D
				{
					Mesh = meshLente,
					Position = new Vector3(0, 0.34f, 0.18f),
					Rotation = new Vector3(Mathf.DegToRad(90.0f), 0, 0),
					MaterialOverride = _matSemRojoOff,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = visSem
				};
				lentesA[cIdx] = new MeshInstance3D
				{
					Mesh = meshLente,
					Position = new Vector3(0, 0.0f, 0.18f),
					Rotation = new Vector3(Mathf.DegToRad(90.0f), 0, 0),
					MaterialOverride = _matSemAmbarOff,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = visSem
				};
				lentesV[cIdx] = new MeshInstance3D
				{
					Mesh = meshLente,
					Position = new Vector3(0, -0.34f, 0.18f),
					Rotation = new Vector3(Mathf.DegToRad(90.0f), 0, 0),
					MaterialOverride = _matSemVerdeOff,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = visSem
				};
				cab.AddChild(lentesR[cIdx]);
				cab.AddChild(lentesA[cIdx]);
				cab.AddChild(lentesV[cIdx]);
				nodo.AddChild(cab);
			}

			AddChild(nodo);

			var colP = new CollisionShape3D { Shape = shapePoste, Position = pos + new Vector3(0, 3.1f, 0) };
			var colB = new CollisionShape3D { Shape = shapeBrazo, Transform = new Transform3D(rot, pos + rot * new Vector3(-1.9f, 5.75f, 0)) };
			colBody.AddChild(colP);
			colBody.AddChild(colB);

			_semaforos.Add(new SemaforoEstado
			{
				Indice = i,
				Pos = pos,
				Yaw = yaw,
				Fase = fase,
				CruceId = cruceId,
				Hp = 100.0f,
				Nodo = nodo,
				LentesRojas = lentesR,
				LentesAmbar = lentesA,
				LentesVerdes = lentesV,
				ColPoste = colP,
				ColBrazo = colB
			});
		}

		AddChild(colBody);
		ActualizarSemaforos(1.0f);
	}

	private void ActualizarSemaforos(float dt)
	{
		if (_semaforos.Count == 0) return;
		_acumSemaforos += dt;
		if (_acumSemaforos < 0.25f) return;
		_acumSemaforos = 0.0f;

		// Ciclo determinístico sincronizado al reloj real VET de Maracay (UTC-4)
		double vetSeg = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0) - 14400.0;
		double segDia = vetSeg - Math.Floor(vetSeg / 86400.0) * 86400.0;
		int horaVet = (int)(segDia / 3600.0);
		bool modoNocturnoIntermitente = horaVet >= 0 && horaVet < 5;

		int estadoFase0;
		int estadoFase1;
		if (modoNocturnoIntermitente)
		{
			bool blinkOn = ((int)segDia % 2) == 0;
			estadoFase0 = blinkOn ? 1 : -2;
			estadoFase1 = blinkOn ? 1 : -2;
		}
		else
		{
			double tCiclo = vetSeg - Math.Floor(vetSeg / 64.0) * 64.0;
			// Fase 0: 0..27 Verde, 27..31 Ámbar, 31..64 Rojo
			if (tCiclo < 27.0) estadoFase0 = 0;
			else if (tCiclo < 31.0) estadoFase0 = 1;
			else estadoFase0 = 2;

			// Fase 1: 0..32 Rojo, 32..59 Verde, 59..63 Ámbar, 63..64 Rojo
			if (tCiclo < 32.0) estadoFase1 = 2;
			else if (tCiclo < 59.0) estadoFase1 = 0;
			else if (tCiclo < 63.0) estadoFase1 = 1;
			else estadoFase1 = 2;
		}

		foreach (var s in _semaforos)
		{
			if (s.Derribado) continue;
			int nuevoEstado = (s.Fase == 0) ? estadoFase0 : estadoFase1;
			if (s.EstadoActual == nuevoEstado) continue;
			s.EstadoActual = nuevoEstado;

			var mR = nuevoEstado == 2 ? _matSemRojoOn : _matSemRojoOff;
			var mA = nuevoEstado == 1 ? _matSemAmbarOn : _matSemAmbarOff;
			var mV = nuevoEstado == 0 ? _matSemVerdeOn : _matSemVerdeOff;
			for (int k = 0; k < 2; k++)
			{
				if (s.LentesRojas != null && s.LentesRojas[k] != null) s.LentesRojas[k].MaterialOverride = mR;
				if (s.LentesAmbar != null && s.LentesAmbar[k] != null) s.LentesAmbar[k].MaterialOverride = mA;
				if (s.LentesVerdes != null && s.LentesVerdes[k] != null) s.LentesVerdes[k].MaterialOverride = mV;
			}
		}
	}

	/// <summary>
	/// Estación de Servicio / Bomba de Gasolina abierta en cruce #29 (Av. Bolívar x Av. Ramón Narváez):
	/// techo metálico con columnas reales, letrero luminoso y 4 surtidores de combustible explosivos.
	/// </summary>
	private void ConstruirEstacionesServicio(List<Mundo.GasStationDto> estaciones)
	{
		_surtidores.Clear();
		_estaciones.Clear();
		_estacionesActivas.Clear();
		_matsCanopyLuz.Clear();

		var matTecho = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.92f, 0.90f), Roughness = 0.45f, Metallic = 0.20f };
		var matFranjaRoja = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.14f, 0.14f), Roughness = 0.38f };
		var matColumna = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.87f, 0.89f), Roughness = 0.48f, Metallic = 0.35f };
		var matIsla = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.47f, 0.48f), Roughness = 0.88f };
		var matSurtidor = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.16f, 0.15f), Roughness = 0.35f, Metallic = 0.25f };
		var matPantalla = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.13f, 0.16f), Roughness = 0.25f };
		var matTapaCisterna = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.26f, 0.28f), Roughness = 0.58f, Metallic = 0.62f };
		var matBordeAlerta = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.72f, 0.10f), Roughness = 0.52f };
		var matPanelLuz = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.76f, 0.78f, 0.80f),
			EmissionEnabled = false,
			Emission = new Color(1.0f, 0.96f, 0.84f),
			EmissionEnergyMultiplier = 2.4f
		};
		_matsCanopyLuz.Add(matPanelLuz);

		var colEstructuras = new StaticBody3D { Name = "ColisionEstacionServicio" };
		colEstructuras.SetMeta("is_estructura_gasolinera", true);
		var colSurtidores = new StaticBody3D { Name = "ColisionSurtidoresGasolina" };
		colSurtidores.SetMeta("is_surtidor_gasolina", true);

		int surfIdx = 0;
		foreach (var gs in estaciones)
		{
			if (gs?.Pos == null || gs.Pos.Length < 3) continue;
			Vector3 pos = new Vector3(gs.Pos[0], gs.Pos[1], gs.Pos[2]);
			float yaw = gs.Yaw;
			float largo = gs.Length > 8.0f ? gs.Length : 24.0f;
			float ancho = gs.Width > 3.0f ? gs.Width : 8.6f;
			float alto = gs.Height > 3.0f ? gs.Height : 5.4f;
			Basis rot = Basis.FromEuler(new Vector3(0, yaw, 0));

			var nodoGs = new Node3D
			{
				Name = "EstacionServicio_Coromoto29",
				Position = pos,
				Rotation = new Vector3(0, yaw, 0)
			};

			var estEstado = new EstacionServicioEstado
			{
				Centro = pos,
				Yaw = yaw,
				Rot = rot,
				Largo = largo,
				Ancho = ancho,
				Alto = alto,
				NodoRaiz = nodoGs
			};

			// Techo canopy dividido en 2 mitades pre-fracturadas (idéntico visualmente, pero se parte y colapsa en V al explotar)
			float mitadL = largo * 0.5f;
			var meshTechoMitad = new BoxMesh { Size = new Vector3(mitadL, 0.65f, ancho) };
			var meshFranjaMitad = new BoxMesh { Size = new Vector3(mitadL + 0.08f, 0.38f, ancho + 0.16f) };
			var meshLuzMitad = new BoxMesh { Size = new Vector3(mitadL - 0.7f, 0.06f, ancho - 1.4f) };

			float visGs = _esMovil ? 155.0f : 0.0f;
			Node3D CrearMitadCanopy(string nombre, float offsetX)
			{
				var nMitad = new Node3D { Name = nombre, Position = new Vector3(offsetX, alto, 0.0f) };
				nMitad.AddChild(new MeshInstance3D { Name = "LosaTecho", Mesh = meshTechoMitad, Position = Vector3.Zero, MaterialOverride = matTecho, VisibilityRangeEnd = visGs });
				nMitad.AddChild(new MeshInstance3D { Name = "FranjaRoja", Mesh = meshFranjaMitad, Position = new Vector3(0.0f, -0.38f, 0.0f), MaterialOverride = matFranjaRoja, VisibilityRangeEnd = visGs });
				nMitad.AddChild(new MeshInstance3D { Name = "PanelLuz", Mesh = meshLuzMitad, Position = new Vector3(0.0f, -0.56f, 0.0f), MaterialOverride = matPanelLuz, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visGs });
				nodoGs.AddChild(nMitad);
				return nMitad;
			}

			estEstado.CanopyMitadIzq = CrearMitadCanopy("CanopyMitadIzq", -mitadL * 0.5f);
			estEstado.CanopyMitadDer = CrearMitadCanopy("CanopyMitadDer", mitadL * 0.5f);

			// Colisión de techo canopy (se desactiva al volar la estructura)
			var colCanopy = new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(largo, 0.95f, ancho) },
				Transform = new Transform3D(rot, pos + rot * new Vector3(0, alto - 0.1f, 0))
			};
			colEstructuras.AddChild(colCanopy);
			estEstado.ColCanopy = colCanopy;

			// 2 bocas de registro de los tanques subterráneos de combustible en la pista (referencia visual realista)
			var meshTapa = new CylinderMesh { TopRadius = 0.58f, BottomRadius = 0.62f, Height = 0.06f, RadialSegments = 10, Rings = 1 };
			var meshAro = new CylinderMesh { TopRadius = 0.72f, BottomRadius = 0.74f, Height = 0.03f, RadialSegments = 10, Rings = 1 };
			foreach (float lx in new[] { -largo * 0.16f, largo * 0.16f })
			{
				Vector3 localBoca = new Vector3(lx, 0.04f, ancho * 0.24f);
				nodoGs.AddChild(new MeshInstance3D { Mesh = meshAro, Position = localBoca, MaterialOverride = matBordeAlerta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visGs });
				nodoGs.AddChild(new MeshInstance3D { Mesh = meshTapa, Position = localBoca + Vector3.Up * 0.02f, MaterialOverride = matTapaCisterna, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visGs });
				estEstado.PosBocasCisterna.Add(pos + rot * localBoca);
			}

			// 4 columnas metálicas espaciadas (paso vehicular 100% abierto por debajo; se quiebran al detonar)
			float colH = alto - 0.4f;
			var meshCol = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.28f, Height = colH, RadialSegments = 10, Rings = 1 };
			var shapeCol = new CylinderShape3D { Radius = 0.30f, Height = colH };
			foreach (float cxOff in new[] { -largo * 0.32f, largo * 0.32f })
			{
				foreach (float czOff in new[] { -ancho * 0.36f, ancho * 0.36f })
				{
					Vector3 localP = new Vector3(cxOff, colH * 0.5f, czOff);
					var mCol = new MeshInstance3D { Mesh = meshCol, Position = localP, MaterialOverride = matColumna, VisibilityRangeEnd = visGs };
					nodoGs.AddChild(mCol);
					var cCol = new CollisionShape3D { Shape = shapeCol, Transform = new Transform3D(rot, pos + rot * localP) };
					colEstructuras.AddChild(cCol);
					estEstado.Columnas.Add(new ColumnaEstacion { Mesh = mCol, Col = cCol, LocalPos = localP });
				}
			}

			// Tótem monolito de precios en esquina hacia cruce #29 (se derriba y calcina en la explosión)
			if (gs.SignPos != null && gs.SignPos.Length >= 3)
			{
				Vector3 sPos = new Vector3(gs.SignPos[0], gs.SignPos[1], gs.SignPos[2]);
				var totem = new Node3D { Name = "Totem_Gasolinera", Position = sPos, Rotation = new Vector3(0, yaw - 0.4f, 0) };
				totem.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f, 4.6f, 0.42f) }, Position = new Vector3(0, 2.3f, 0), MaterialOverride = matFranjaRoja, VisibilityRangeEnd = visGs });
				totem.AddChild(new Label3D
				{
					Text = "E/S LA COROMOTO\nGASOLINA",
					Position = new Vector3(0, 3.6f, 0.24f),
					PixelSize = 0.012f,
					FontSize = 36,
					OutlineSize = 6,
					Modulate = new Color(1.0f, 0.96f, 0.72f),
					Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
					VisibilityRangeEnd = _esMovil ? 85.0f : 220.0f
				});
				AddChild(totem);
				var colTot = new CollisionShape3D
				{
					Shape = new BoxShape3D { Size = new Vector3(1.55f, 4.6f, 0.46f) },
					Transform = new Transform3D(Basis.FromEuler(new Vector3(0, yaw - 0.4f, 0)), sPos + new Vector3(0, 2.3f, 0))
				};
				colEstructuras.AddChild(colTot);
				estEstado.NodoTotem = totem;
				estEstado.ColTotem = colTot;
				estEstado.PosTotem = sPos;
			}

			AddChild(nodoGs);
			_estaciones.Add(estEstado);

			// 4 surtidores explosivos sobre sus islas de concreto (conectados a los tanques subterráneos)
			if (gs.Pumps != null)
			{
				var meshIsla = new BoxMesh { Size = new Vector3(2.4f, 0.24f, 1.35f) };
				var meshBomba = new BoxMesh { Size = new Vector3(0.95f, 1.55f, 0.62f) };
				var meshDisp = new BoxMesh { Size = new Vector3(0.76f, 0.56f, 0.66f) };
				var shapeIsla = new BoxShape3D { Size = new Vector3(2.44f, 0.30f, 1.38f) };
				var shapeBomba = new BoxShape3D { Size = new Vector3(1.10f, 1.75f, 0.75f) };

				foreach (var pm in gs.Pumps)
				{
					if (pm == null || pm.Length < 3) continue;
					Vector3 pPos = new Vector3(pm[0], pm[1], pm[2]);
					float pYaw = pm.Length > 3 ? pm[3] : yaw;
					Basis pRot = Basis.FromEuler(new Vector3(0, pYaw, 0));

					var nPump = new Node3D { Name = $"SurtidorGasolina_{surfIdx}", Position = pPos, Rotation = new Vector3(0, pYaw, 0) };
					var mIsla = new MeshInstance3D { Mesh = meshIsla, Position = new Vector3(0, 0.12f, 0), MaterialOverride = matIsla, VisibilityRangeEnd = visGs };
					nPump.AddChild(mIsla);
					var mCuerpo = new MeshInstance3D { Mesh = meshBomba, Position = new Vector3(0, 1.00f, 0), MaterialOverride = matSurtidor, VisibilityRangeEnd = visGs };
					nPump.AddChild(mCuerpo);
					var mDisp = new MeshInstance3D { Mesh = meshDisp, Position = new Vector3(0, 1.25f, 0), MaterialOverride = matPantalla, VisibilityRangeEnd = visGs };
					nPump.AddChild(mDisp);
					AddChild(nPump);

					var colIsla = new CollisionShape3D { Shape = shapeIsla, Transform = new Transform3D(pRot, pPos + new Vector3(0, 0.15f, 0)) };
					colEstructuras.AddChild(colIsla);
					var colP = new CollisionShape3D { Shape = shapeBomba, Transform = new Transform3D(pRot, pPos + new Vector3(0, 0.95f, 0)) };
					colSurtidores.AddChild(colP);

					var surt = new SurtidorEstado
					{
						Indice = surfIdx,
						Pos = pPos,
						Yaw = pYaw,
						Hp = 36.0f,
						NodoVisual = nPump,
						CuerpoMesh = mCuerpo,
						PantallaMesh = mDisp,
						IslaMesh = mIsla,
						ColSurtidor = colP,
						Estacion = estEstado
					};
					_surtidores.Add(surt);
					estEstado.Surtidores.Add(surt);
					surfIdx++;
				}
			}
		}

		TotalSurtidores = _surtidores.Count;
		AddChild(colEstructuras);
		AddChild(colSurtidores);
	}
}

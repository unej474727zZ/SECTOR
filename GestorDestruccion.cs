using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Motor central de destrucción masiva optimizado para Intel HD Graphics 4600 + Jolt Physics.
/// Maneja explosiones, proyectiles RPG, cargas C4, presupuesto estricto de escombros rígidos y VFX livianos.
/// </summary>
public partial class GestorDestruccion : Node3D
{
	[Export] public int MaxEscombrosActivos = 110;
	[Export] public int MaxVfxActivos = 55;

	public BoxMesh MallaCuboUnitario { get; private set; }
	public SphereMesh MallaEsferaVfx { get; private set; }

	public Material MaterialBloqueDanado { get; private set; }
	public StandardMaterial3D MaterialColumnaConcreto { get; private set; }
	public StandardMaterial3D MaterialConcretoDanado { get; private set; }
	public StandardMaterial3D MaterialLosaInterior { get; private set; }
	public StandardMaterial3D MaterialPisoInterior { get; private set; }

	private Material[] _materialesFachada;
	private Material[] _materialesTecho;
	private Material _matLadrilloRojo;
	private StandardMaterial3D _matEscombroConcreto;
	private StandardMaterial3D _matEscombroElectro;
	private StandardMaterial3D _matEscombroMadera;
	private StandardMaterial3D _matTroncoArbol;
	private StandardMaterial3D _matEscombroTanqueAzul;
	private StandardMaterial3D _matEscombroTanqueNegro;
	private StandardMaterial3D _matCohete;
	private StandardMaterial3D _matC4Cuerpo;
	private StandardMaterial3D _matC4LedOn;
	private StandardMaterial3D _matC4LedOff;
	private CylinderMesh _mallaTanqueAgua;
	private CylinderMesh _mallaTroncoEscombro;
	private SphereMesh _mallaFollajeEscombro;
	private QuadMesh _mallaMarcaMelee;
	private StandardMaterial3D _matMarcaCuchillo;
	private StandardMaterial3D _matMarcaEstocada;
	private StandardMaterial3D _matMarcaPalanca;
	private StandardMaterial3D _matMarcaMotosierra;
	// Agujeros de bala y cráteres distintos por calibre/arma y tipo de superficie (pre-horneados 1 vez)
	private StandardMaterial3D _matBalaSmgConcreto;
	private StandardMaterial3D _matBalaRifleConcreto;
	private StandardMaterial3D _matBalaMagnumConcreto;
	private StandardMaterial3D _matBala50AeConcreto;
	private StandardMaterial3D _matBala50BmgConcreto;
	private StandardMaterial3D _matBalaMetalPequena;
	private StandardMaterial3D _matBalaMetalPesada;
	private StandardMaterial3D _matBalaMadera;
	private StandardMaterial3D _matCraterHeat;
	private StandardMaterial3D _matCraterExplosion;
	private StandardMaterial3D _matQuemaduraM67;
	private readonly List<MarcaMeleeActiva> _marcasBala = new();
	private int _maxMarcasBala = 480;
	private int _cursorOffsetBala = 0;
	private readonly Dictionary<ulong, Vector3[]> _cacheCarasMalla = new();
	private SphereShape3D _shapeCalorLlamarada;
	private sealed class MarcaMeleeActiva
	{
		public MeshInstance3D Nodo;
		public Vector3 EscalaInicial;
		public float TiempoRestante;
	}
	private readonly List<MarcaMeleeActiva> _marcasMelee = new();
	private int _maxMarcasMelee = 120;

	private MultiMeshInstance3D _mmiHuellasOruga;
	private MultiMesh _mmHuellasOruga;
	private int _maxHuellasOruga = 360;
	private int _cursorHuellaOruga = 0;
	private float[] _edadHuellaOruga;
	private Color[] _colorBaseHuellaOruga;
	private bool[] _activaHuellaOruga;
	private Transform3D[] _tfBaseHuellaOruga;
	private float _acumTickOrugas = 0.0f;

	private sealed class TanqueAguaFisico
	{
		public int Id;
		public RigidBody3D Cuerpo;
		public Color ColorTanque;
		public float Escala;
		public float Hp = 28.0f;
		public float Edad;
		public bool Destruido;
		public bool Dormido;
	}

	private readonly List<TanqueAguaFisico> _tanquesAguaFisicos = new();
	private int _nextTanqueAguaId = 1;

	private Mundo _mundo;
	private Jugador _jugador;
	private AudioDestruccion _audio;
	private GestorCombate _combate;

	public void AsignarCombate(GestorCombate combate) => _combate = combate;
	public void MostrarAlertaCombate(string texto, float duracion = 2.6f) => _combate?.MostrarAlerta(texto, duracion);

	public AudioDestruccion Audio => _audio;
	public int EscombrosActivos => _escombros.Count;
	public int C4Plantados => _cargasC4.Count;

	private sealed class EscombroInfo
	{
		public RigidBody3D Cuerpo;
		public float Edad;
		public bool Dormido;
		public float CooldownGolpeJugador;
		public float HalfY;
	}
	private int _indiceChequeoDormidos = 0;
	private int _tickEscombrosMovil = 0;
	private static readonly bool _esMovilDest = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

	private sealed class ZonaFuego
	{
		public Vector3 Pos;
		public float Radio;
		public float TiempoRestante;
		public float DuracionInicial;
		public float Intensidad;
		public string Fuente;
		public float AcumVfx;
	}
	private readonly List<ZonaFuego> _zonasFuego = new();
	private const int MaxZonasFuego = 24;

	/// <summary>
	/// Registra una zona de fuego activo persistente (llamas en el suelo, cráteres de bombardeo, restos de carros/motos).
	/// Si ya existe un foco muy próximo, se fusiona y refuerza en lugar de apilar duplicados.
	/// </summary>
	public void RegistrarZonaFuego(Vector3 pos, float radio, float duracion, float intensidad, string fuente)
	{
		radio = Mathf.Clamp(radio, 1.4f, 18.0f);
		duracion = Mathf.Clamp(duracion, 2.5f, 120.0f);
		intensidad = Mathf.Clamp(intensidad, 0.4f, 2.0f);

		float mergeDistSq = (radio * 0.65f) * (radio * 0.65f);
		for (int i = 0; i < _zonasFuego.Count; i++)
		{
			var z = _zonasFuego[i];
			if (z.Pos.DistanceSquaredTo(pos) <= mergeDistSq)
			{
				z.Radio = Mathf.Max(z.Radio, radio);
				z.TiempoRestante = Mathf.Max(z.TiempoRestante, duracion);
				z.DuracionInicial = Mathf.Max(z.DuracionInicial, duracion);
				z.Intensidad = Mathf.Max(z.Intensidad, intensidad);
				return;
			}
		}

		if (_zonasFuego.Count >= MaxZonasFuego)
		{
			_zonasFuego.RemoveAt(0);
		}
		_zonasFuego.Add(new ZonaFuego
		{
			Pos = pos,
			Radio = radio,
			TiempoRestante = duracion,
			DuracionInicial = duracion,
			Intensidad = intensidad,
			Fuente = string.IsNullOrEmpty(fuente) ? "incendio" : fuente,
			AcumVfx = 0.0f
		});
	}

	/// <summary>
	/// Evalúa el calor térmico real en cualquier punto del mundo (0 = normal, ~0.1..2.0 = fuego activo).
	/// Incluye zonas de incendio persistentes, carros/surtidores/gasolineras ardiendo y motos en llamas.
	/// </summary>
	public float EvaluarCalorEnPunto(Vector3 punto, out Vector3 origenFuego, out string fuente, MotoUrbana excluirMoto = null)
	{
		float maxCalor = 0.0f;
		origenFuego = Vector3.Zero;
		fuente = "";

		// 1. Zonas de fuego registradas (lanzallamas, cráteres satelitales, carros/motos/explosiones)
		for (int i = 0; i < _zonasFuego.Count; i++)
		{
			var z = _zonasFuego[i];
			if (z.TiempoRestante <= 0.0f) continue;
			float dy = punto.Y - z.Pos.Y;
			if (dy < -1.8f || dy > 5.2f) continue;
			float dx = punto.X - z.Pos.X;
			float dz = punto.Z - z.Pos.Z;
			float dist = Mathf.Sqrt(dx * dx + dz * dz + dy * dy * 0.45f);
			if (dist >= z.Radio) continue;
			float fracVida = Mathf.Clamp(z.TiempoRestante / Mathf.Max(0.1f, z.DuracionInicial), 0.25f, 1.0f);
			float falloff = Mathf.Pow(1.0f - dist / z.Radio, 1.25f);
			float calor = falloff * z.Intensidad * Mathf.Lerp(0.55f, 1.0f, fracVida);
			if (calor > maxCalor)
			{
				maxCalor = calor;
				origenFuego = z.Pos;
				fuente = z.Fuente;
			}
		}

		// 2. Incendios ambientales (carros ardiendo, surtidores y gasolineras en llamas)
		if (_mundo?.Ambientacion != null)
		{
			float calAmb = _mundo.Ambientacion.EvaluarCalorAmbiental(punto, out Vector3 oriAmb, out string fueAmb);
			if (calAmb > maxCalor)
			{
				maxCalor = calAmb;
				origenFuego = oriAmb;
				fuente = fueAmb;
			}
		}

		// 3. Motos en llamas (fuego real de tanque de gasolina)
		var motos = _mundo?.ObtenerMotos();
		if (motos != null)
		{
			for (int i = 0; i < motos.Count; i++)
			{
				var m = motos[i];
				if (m == null || !IsInstanceValid(m) || m == excluirMoto || m.Destruida || !m.EnFuego) continue;
				Vector3 pm = m.GlobalPosition + Vector3.Up * 0.65f;
				const float rMoto = 2.85f;
				float dSq = punto.DistanceSquaredTo(pm);
				if (dSq >= rMoto * rMoto) continue;
				float falloff = Mathf.Pow(1.0f - Mathf.Sqrt(dSq) / rMoto, 1.25f);
				float calor = falloff * 1.15f;
				if (calor > maxCalor)
				{
					maxCalor = calor;
					origenFuego = pm;
					fuente = "moto en llamas";
				}
			}
		}

		return maxCalor;
	}

	private void ActualizarZonasFuego(float dt)
	{
		if (_zonasFuego.Count == 0) return;
		float factorLluvia = 1.0f + (_mundo?.Clima?.IntensidadLluvia ?? 0.0f) * 0.70f;
		for (int i = _zonasFuego.Count - 1; i >= 0; i--)
		{
			var z = _zonasFuego[i];
			z.TiempoRestante -= dt * factorLluvia;
			if (z.TiempoRestante <= 0.0f)
			{
				_zonasFuego.RemoveAt(i);
				continue;
			}
			z.AcumVfx += dt;
			float intervalo = z.Radio > 4.5f ? 0.14f : 0.20f;
			if (z.AcumVfx >= intervalo)
			{
				z.AcumVfx = 0.0f;
				float frac = Mathf.Clamp(z.TiempoRestante / Mathf.Max(0.1f, z.DuracionInicial), 0.2f, 1.0f);
				float rad = z.Radio * 0.55f;
				Vector3 off = new Vector3((float)GD.RandRange(-rad, rad), 0.12f, (float)GD.RandRange(-rad, rad));
				CrearPuffVfx(
					z.Pos + off,
					new Vector3((float)GD.RandRange(-0.4, 0.4), (float)GD.RandRange(1.8, 3.4), (float)GD.RandRange(-0.4, 0.4)),
					0.32f * frac,
					Mathf.Clamp(z.Radio * 0.42f * frac, 0.75f, 2.4f),
					0.42f,
					new Color(1.0f, (float)GD.RandRange(0.32, 0.56), 0.06f, 0.88f),
					true
				);
				if (GD.Randf() < 0.45f)
				{
					CrearPuffVfx(
						z.Pos + off + Vector3.Up * 0.45f,
						Vector3.Up * (float)GD.RandRange(2.2, 3.8),
						0.45f,
						Mathf.Clamp(z.Radio * 0.65f, 1.1f, 3.2f),
						0.95f,
						new Color(0.14f, 0.14f, 0.15f, 0.52f),
						false
					);
				}
			}
		}
	}

	private sealed class VfxPuff
	{
		public MeshInstance3D Nodo;
		public StandardMaterial3D Mat;
		public Vector3 Velocidad;
		public float Edad;
		public float Duracion;
		public float EscalaInicial;
		public float EscalaFinal;
		public Color ColorBase;
	}

	private sealed class CoheteActivo
	{
		public Node3D Nodo;
		public Vector3 Posicion;
		public Vector3 Velocidad;
		public float Vida;
		public float AcumHumo;
	}

	private int _sigIdC4 = 1;
	private sealed class CargaC4
	{
		public int Id;
		public Node3D Nodo;
		public MeshInstance3D Led;
		public Vector3 Posicion;
		public Vector3 Normal;
		public float TiempoParpadeo;
		public bool PendienteDetonar;
		public float RetardoDetonar;
	}

	public void ObtenerC4Activos(List<(int Id, Vector3 Pos, Vector3 Normal)> salida)
	{
		salida.Clear();
		for (int i = 0; i < _cargasC4.Count; i++)
		{
			var c = _cargasC4[i];
			if (c != null && !c.PendienteDetonar)
			{
				salida.Add((c.Id, c.Posicion, c.Normal));
			}
		}
	}

	private sealed class GranadaActiva
	{
		public Node3D Nodo;
		public MeshInstance3D Led;
		public MeshInstance3D Paracaidas;
		public Vector3 Posicion;
		public Vector3 Velocidad;
		public float Mecha;
		public float Edad;
		public bool EsAntitanqueRkg3;
		public bool EsHumo;
	}

	private sealed class NubeHumoTactico
	{
		public Vector3 Centro;
		public float RadioMax = 7.6f; // ~15.2m de diámetro real
		public float RadioActual = 1.2f;
		public float Edad = 0.0f;
		public float Duracion = 26.0f; // ~26 segundos de pantalla densa realista M18
		public Node3D Contenedor;
		public readonly List<(MeshInstance3D mesh, Vector3 offsetBase, float radioBase, float fase)> Globos = new();
		public StandardMaterial3D MatDenso;
		public StandardMaterial3D MatBorde;
	}

	private readonly List<NubeHumoTactico> _nubesHumo = new();

	private sealed class MisilAtgmActivo
	{
		public Node3D Nodo;
		public Vector3 Posicion;
		public Vector3 Velocidad;
		public Vector3 Objetivo;
		public bool EnPicada;
		public float Edad;
		public float AcumHumo;
	}

	public enum OrigenExplosion
	{
		Estandar = 0,
		Granada = 1,
		CoheteRpg = 2,
		C4 = 3,
		Carro = 4,
		GranadaAt = 5,
		Atgm = 6,
		BombonaGas = 7,
		GasolineraColosal = 8,
		AtaqueSatelite = 9,
		CanonTanque = 10,
		MeteoritoCatastrofico = 11,
		Terremoto = 12
	}

	private sealed class OndaChoqueVfx
	{
		public MeshInstance3D Nodo;
		public StandardMaterial3D Mat;
		public float Edad;
		public float Duracion;
		public float EscalaFinal;
	}

	private sealed class LuzFlashTemporal
	{
		public OmniLight3D Luz;
		public float Edad;
		public float Duracion;
		public float EnergiaIni;
	}

	private readonly List<OndaChoqueVfx> _ondasChoque = new();
	private readonly List<LuzFlashTemporal> _lucesFlash = new();
	private ulong _hitstopFinTicksMsec = 0;
	private bool _hitstopActivo = false;

	public void ActivarHitstop(float duracionSeg = 0.05f)
	{
		_hitstopActivo = true;
		_hitstopFinTicksMsec = Time.GetTicksMsec() + (ulong)Mathf.RoundToInt(Mathf.Clamp(duracionSeg, 0.02f, 0.12f) * 1000.0f);
		Engine.TimeScale = 0.06;
	}

	public override void _Process(double delta)
	{
		if (_hitstopActivo && Time.GetTicksMsec() >= _hitstopFinTicksMsec)
		{
			Engine.TimeScale = 1.0;
			_hitstopActivo = false;
		}
		if (_marcasMelee.Count > 0)
		{
			float dt = (float)delta;
			for (int i = _marcasMelee.Count - 1; i >= 0; i--)
			{
				var m = _marcasMelee[i];
				if (m.Nodo == null || !IsInstanceValid(m.Nodo))
				{
					_marcasMelee.RemoveAt(i);
					continue;
				}
				m.TiempoRestante -= dt;
				if (m.TiempoRestante <= 0.0f)
				{
					m.Nodo.QueueFree();
					_marcasMelee.RemoveAt(i);
				}
				else if (m.TiempoRestante < 1.2f)
				{
					float f = Mathf.Clamp(m.TiempoRestante / 1.2f, 0.02f, 1.0f);
					m.Nodo.Scale = m.EscalaInicial * f;
				}
			}
		}
		if (_marcasBala.Count > 0)
		{
			float dtB = (float)delta;
			for (int i = _marcasBala.Count - 1; i >= 0; i--)
			{
				var mb = _marcasBala[i];
				if (mb.Nodo == null || !IsInstanceValid(mb.Nodo))
				{
					_marcasBala.RemoveAt(i);
					continue;
				}
				mb.TiempoRestante -= dtB;
				if (mb.TiempoRestante <= 0.0f)
				{
					mb.Nodo.QueueFree();
					_marcasBala.RemoveAt(i);
				}
				else if (mb.TiempoRestante < 2.0f)
				{
					float f = Mathf.Clamp(mb.TiempoRestante / 2.0f, 0.02f, 1.0f);
					mb.Nodo.Scale = mb.EscalaInicial * f;
				}
			}
		}
		ActualizarDesvanecimientoHuellasOrugas((float)delta);
	}

	private void ActualizarDesvanecimientoHuellasOrugas(float dt)
	{
		if (_mmHuellasOruga == null || _activaHuellaOruga == null) return;
		_acumTickOrugas += dt;
		if (_acumTickOrugas < 0.35f) return;
		float paso = _acumTickOrugas;
		_acumTickOrugas = 0.0f;

		for (int i = 0; i < _maxHuellasOruga; i++)
		{
			if (!_activaHuellaOruga[i]) continue;
			_edadHuellaOruga[i] += paso;
			float edad = _edadHuellaOruga[i];
			if (edad >= 56.0f)
			{
				_activaHuellaOruga[i] = false;
				_mmHuellasOruga.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero));
				_mmHuellasOruga.SetInstanceColor(i, new Color(0, 0, 0, 0));
			}
			else if (edad > 48.0f)
			{
				float fade = Mathf.Clamp(1.0f - (edad - 48.0f) / 8.0f, 0.0f, 1.0f);
				Color cb = _colorBaseHuellaOruga[i];
				_mmHuellasOruga.SetInstanceColor(i, new Color(cb.R, cb.G, cb.B, cb.A * fade));
			}
		}
	}

	public override void _ExitTree()
	{
		if (_hitstopActivo)
		{
			Engine.TimeScale = 1.0;
			_hitstopActivo = false;
		}
	}

	// Pool híbrido de "corotos" despiertos (muebles/TV/bombonas): comparte presupuesto de CPU Jolt con los escombros
	private readonly Queue<CorotoReactivo> _corotosDespiertos = new();
	[Export] public int MaxCorotosDespiertos = 36;

	public void RegistrarCorotoEnPool(CorotoReactivo coroto)
	{
		if (coroto == null) return;
		_corotosDespiertos.Enqueue(coroto);
		while (_corotosDespiertos.Count > MaxCorotosDespiertos)
		{
			var viejo = _corotosDespiertos.Dequeue();
			if (viejo != null && IsInstanceValid(viejo) && !viejo.Destruido)
			{
				viejo.LinearVelocity = Vector3.Zero;
				viejo.AngularVelocity = Vector3.Zero;
				viejo.Freeze = true;
			}
		}
	}

	public void SpawnFragmentoVidrio(Vector3 pos, Vector3 tam, Material mat, Vector3 velocidad)
	{
		SpawnEscombroCaja(pos, tam, mat, velocidad, masa: 1.5f);
	}

	public void SpawnHojaPuertaArrancada(Vector3 pos, Basis orientacion, Vector3 tam, Material mat, Vector3 velocidad)
	{
		SpawnEscombroCaja(pos, tam, mat, velocidad, masa: 14.0f);
	}

	private readonly Queue<EscombroInfo> _escombros = new();
	private readonly List<VfxPuff> _vfx = new();
	public readonly struct ProyectilAmenaza
	{
		public readonly Vector3 Posicion;
		public readonly Vector3 Velocidad;
		public readonly string Etiqueta;
		public ProyectilAmenaza(Vector3 pos, Vector3 vel, string etiqueta)
		{
			Posicion = pos;
			Velocidad = vel;
			Etiqueta = etiqueta;
		}
	}

	public void RecolectarProyectilesAmenaza(List<ProyectilAmenaza> destino)
	{
		if (destino == null) return;
		foreach (var c in _cohetes)
		{
			destino.Add(new ProyectilAmenaza(c.Posicion, c.Velocidad, "COHETE RPG"));
		}
		foreach (var m in _atgms)
		{
			destino.Add(new ProyectilAmenaza(m.Posicion, m.Velocidad, "MISIL ATGM"));
		}
	}

	private readonly List<CoheteActivo> _cohetes = new();
	private readonly List<MisilAtgmActivo> _atgms = new();
	private readonly List<CargaC4> _cargasC4 = new();
	private readonly List<GranadaActiva> _granadas = new();

	private static readonly Color[] ColoresFachada =
	{
		new Color(0.85f, 0.80f, 0.71f),
		new Color(0.77f, 0.45f, 0.31f),
		new Color(0.88f, 0.87f, 0.84f),
		new Color(0.85f, 0.74f, 0.49f),
		new Color(0.72f, 0.76f, 0.79f),
		new Color(0.80f, 0.63f, 0.53f),
		new Color(0.70f, 0.79f, 0.73f),
		new Color(0.76f, 0.72f, 0.67f),
	};

	private static readonly Color[] ColoresTecho =
	{
		new Color(0.45f, 0.44f, 0.42f), // 0: Platabanda concreto gris claro
		new Color(0.68f, 0.36f, 0.24f), // 1: Teja criolla / arcilla terracota viva
		new Color(0.64f, 0.67f, 0.71f), // 2: Zinc / acerolit metálico claro
		new Color(0.36f, 0.36f, 0.35f), // 3: Impermeabilizado oscuro
	};

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "GestorDestruccion";

		bool esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		bool esIntegrada = !esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		if (esMovil)
		{
			MaxEscombrosActivos = 20;
			MaxVfxActivos = 14;
			MaxCorotosDespiertos = 10;
		}
		else if (esIntegrada)
		{
			MaxEscombrosActivos = 30;
			MaxVfxActivos = 22;
			MaxCorotosDespiertos = 14;
		}

		_audio = new AudioDestruccion { Name = "AudioDestruccion" };
		AddChild(_audio);

		InicializarRecursosCompartidos();
	}

	private void InicializarRecursosCompartidos()
	{
		MallaCuboUnitario = new BoxMesh { Size = Vector3.One };
		MallaEsferaVfx = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 8, Rings = 5 };

		var shaderFachada = ResourceLoader.Load<Shader>(_esMovilDest
			? "res://shaders/fachada_maracay_movil.gdshader"
			: "res://shaders/fachada_maracay.gdshader");
		var shaderLadrillo = ResourceLoader.Load<Shader>("res://shaders/ladrillo_roto.gdshader");
		var texLadrillo = ResourceLoader.Load<Texture2D>("res://texturas_pbr/ladrillo_albedo.png");
		var normLadrillo = _esMovilDest ? null : ResourceLoader.Load<Texture2D>("res://texturas_pbr/ladrillo_normal.png");

		bool usarLigeroDest = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile") || GestorGraficosMaracay.EsGpuIntegradaActual;
		_materialesFachada = new Material[ColoresFachada.Length];
		for (int i = 0; i < ColoresFachada.Length; i++)
		{
			if (shaderFachada != null)
			{
				var sm = new ShaderMaterial { Shader = shaderFachada };
				sm.SetShaderParameter("es_destructible", true);
				sm.SetShaderParameter("albedo_tint", ColoresFachada[i]);
				sm.SetShaderParameter("modo_movil", usarLigeroDest);
				Mundo.AsignarTexturasPbrFachada(sm);
				_materialesFachada[i] = sm;
			}
			else
			{
				_materialesFachada[i] = CrearMat(ColoresFachada[i], 0.90f);
			}
		}

		_materialesTecho = new Material[ColoresTecho.Length];
		for (int i = 0; i < ColoresTecho.Length; i++)
		{
			if (shaderFachada != null)
			{
				var smTecho = new ShaderMaterial { Shader = shaderFachada };
				smTecho.SetShaderParameter("es_destructible", true);
				smTecho.SetShaderParameter("albedo_tint", ColoresTecho[i]);
				smTecho.SetShaderParameter("modo_movil", usarLigeroDest);
				Mundo.AsignarTexturasPbrFachada(smTecho);
				_materialesTecho[i] = smTecho;
			}
			else
			{
				_materialesTecho[i] = CrearMat(ColoresTecho[i], 0.94f);
			}
		}

		// Bloque de arcilla rojo venezolano PBR con mortero de cemento al agrietarse el friso
		if (shaderLadrillo != null)
		{
			var smDanado = new ShaderMaterial { Shader = shaderLadrillo };
			smDanado.SetShaderParameter("hollin", 0.30f);
			if (texLadrillo != null) smDanado.SetShaderParameter("tex_ladrillo", texLadrillo);
			if (normLadrillo != null) smDanado.SetShaderParameter("normal_tex", normLadrillo);
			MaterialBloqueDanado = smDanado;

			var smEsc = new ShaderMaterial { Shader = shaderLadrillo };
			smEsc.SetShaderParameter("hollin", 0.16f);
			if (texLadrillo != null) smEsc.SetShaderParameter("tex_ladrillo", texLadrillo);
			if (normLadrillo != null) smEsc.SetShaderParameter("normal_tex", normLadrillo);
			_matLadrilloRojo = smEsc;
		}
		else
		{
			MaterialBloqueDanado = CrearMat(new Color(0.58f, 0.24f, 0.16f), 0.96f);
			_matLadrilloRojo = CrearMat(new Color(0.64f, 0.27f, 0.17f), 0.95f);
		}

		MaterialColumnaConcreto = CrearMat(new Color(0.60f, 0.61f, 0.59f), 0.92f);
		MaterialConcretoDanado = CrearMat(new Color(0.32f, 0.31f, 0.30f), 0.96f);
		MaterialLosaInterior = CrearMat(new Color(0.54f, 0.53f, 0.50f), 0.94f);
		MaterialPisoInterior = CrearMat(new Color(0.36f, 0.35f, 0.34f), 0.95f);
		_matEscombroConcreto = CrearMat(new Color(0.52f, 0.51f, 0.49f), 0.95f);
		_matEscombroElectro = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.90f, 0.92f), Roughness = 0.35f, Metallic = 0.32f };
		_matEscombroMadera = CrearMat(new Color(0.50f, 0.34f, 0.20f), 0.85f);
		_matTroncoArbol = CrearMat(new Color(0.32f, 0.21f, 0.13f), 0.94f);
		_matEscombroTanqueAzul = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.46f, 0.84f), Roughness = 0.45f, Metallic = 0.08f };
		_matEscombroTanqueNegro = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.17f), Roughness = 0.45f, Metallic = 0.08f };
		_mallaTanqueAgua = new CylinderMesh { TopRadius = 0.56f, BottomRadius = 0.62f, Height = 1.38f, RadialSegments = 10, Rings = 1 };
		_mallaTroncoEscombro = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.14f, Height = 1.0f, RadialSegments = 7, Rings = 1 };
		_mallaFollajeEscombro = new SphereMesh { Radius = 0.32f, Height = 0.52f, RadialSegments = 7, Rings = 4 };

		_matCohete = CrearMat(new Color(0.22f, 0.30f, 0.18f), 0.55f);
		_matC4Cuerpo = CrearMat(new Color(0.24f, 0.27f, 0.22f), 0.70f);
		_matC4LedOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.12f, 0.10f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_matC4LedOff = CrearMat(new Color(0.28f, 0.05f, 0.05f), 0.5f);

		_maxMarcasMelee = usarLigeroDest ? 80 : 130;
		_mallaMarcaMelee = new QuadMesh { Size = Vector2.One };
		_matMarcaCuchillo = CrearMaterialMarcaMelee(128, 48, 2.1f, 7.4f, 2.3f, 0.42f, esPalanca: false);
		_matMarcaEstocada = CrearMaterialMarcaMelee(96, 48, 4.2f, 10.8f, 1.65f, 0.35f, esPalanca: false);
		_matMarcaPalanca = CrearMaterialMarcaMelee(96, 64, 5.0f, 14.0f, 1.9f, 1.25f, esPalanca: true);
		_matMarcaMotosierra = CrearMaterialMarcaMotosierra();
		_maxMarcasBala = usarLigeroDest ? 220 : 480;
		_matBalaSmgConcreto = CrearMaterialAgujeroConcreto(96, pitR: 0.12f, spallR: 0.42f, numGrietas: 3, semilla: 11, hollin: 0.08f, tintCobrizo: true);
		_matBalaRifleConcreto = CrearMaterialAgujeroConcreto(96, pitR: 0.14f, spallR: 0.50f, numGrietas: 5, semilla: 23, hollin: 0.14f, tintCobrizo: false);
		_matBalaMagnumConcreto = CrearMaterialAgujeroConcreto(96, pitR: 0.21f, spallR: 0.58f, numGrietas: 5, semilla: 37, hollin: 0.18f, tintCobrizo: false);
		_matBala50AeConcreto = CrearMaterialAgujeroConcreto(112, pitR: 0.27f, spallR: 0.68f, numGrietas: 7, semilla: 53, hollin: 0.24f, tintCobrizo: false);
		_matBala50BmgConcreto = CrearMaterialAgujeroConcreto(128, pitR: 0.34f, spallR: 0.78f, numGrietas: 9, semilla: 71, hollin: 0.42f, tintCobrizo: false);
		_matBalaMetalPequena = CrearMaterialAgujeroMetal(96, pitR: 0.30f, rimR: 0.78f, semilla: 19);
		_matBalaMetalPesada = CrearMaterialAgujeroMetal(96, pitR: 0.36f, rimR: 0.86f, semilla: 41);
		_matBalaMadera = CrearMaterialAgujeroMadera(80, semilla: 29);
		_matCraterHeat = CrearMaterialCraterExplosivo(128, pitR: 0.20f, hollinR: 0.88f, moltenRim: true, numRayos: 12, semilla: 83);
		_matCraterExplosion = CrearMaterialCraterExplosivo(128, pitR: 0.34f, hollinR: 0.94f, moltenRim: false, numRayos: 14, semilla: 97);
		_matQuemaduraM67 = CrearMaterialCraterExplosivo(112, pitR: 0.08f, hollinR: 0.86f, moltenRim: false, numRayos: 10, semilla: 61);
		_shapeCalorLlamarada = new SphereShape3D { Radius = 2.30f };
		InicializarHuellasOrugas(usarLigeroDest);
	}

	private void InicializarHuellasOrugas(bool usarLigero)
	{
		_maxHuellasOruga = usarLigero ? 280 : 460;
		_cursorHuellaOruga = 0;
		_edadHuellaOruga = new float[_maxHuellasOruga];
		_colorBaseHuellaOruga = new Color[_maxHuellasOruga];
		_activaHuellaOruga = new bool[_maxHuellasOruga];
		_tfBaseHuellaOruga = new Transform3D[_maxHuellasOruga];

		var matOruga = new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			VertexColorUseAsAlbedo = true,
			AlbedoTexture = CrearTexturaHuellaOruga(),
			AlbedoColor = Colors.White,
			Roughness = 0.94f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Back
		};

		var plano = new PlaneMesh { Size = new Vector2(0.58f, 0.94f), Material = matOruga };
		_mmHuellasOruga = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = plano,
			InstanceCount = _maxHuellasOruga
		};

		var tfOculto = new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
		var colOculto = new Color(0, 0, 0, 0);
		for (int i = 0; i < _maxHuellasOruga; i++)
		{
			_mmHuellasOruga.SetInstanceTransform(i, tfOculto);
			_mmHuellasOruga.SetInstanceColor(i, colOculto);
		}

		_mmiHuellasOruga = new MultiMeshInstance3D
		{
			Name = "HuellasOrugasTanqueMMI",
			Multimesh = _mmHuellasOruga,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			GIMode = GeometryInstance3D.GIModeEnum.Disabled,
			VisibilityRangeEnd = 95.0f,
			CustomAabb = new Aabb(new Vector3(-2500.0f, -200.0f, -2500.0f), new Vector3(5000.0f, 800.0f, 5000.0f))
		};
		AddChild(_mmiHuellasOruga);
	}

	private static ImageTexture CrearTexturaHuellaOruga()
	{
		const int w = 64;
		const int h = 128;
		byte[] bytes = new byte[w * h * 4];
		for (int y = 0; y < h; y++)
		{
			float ny = (y / (float)(h - 1)) * 2.0f - 1.0f;
			float featherV = Mathf.Clamp((1.0f - Mathf.Abs(ny)) / 0.18f, 0.0f, 1.0f);
			// 6 eslabones/garras RMSh a lo largo del tramo
			float phase = (y / (float)h) * 6.0f * Mathf.Tau;
			float barra = Mathf.Sin(phase);
			bool esGarra = barra > 0.08f;

			for (int x = 0; x < w; x++)
			{
				int idx = (y * w + x) * 4;
				float nx = (x / (float)(w - 1)) * 2.0f - 1.0f;
				float featherH = Mathf.Clamp((1.0f - Mathf.Abs(nx)) / 0.10f, 0.0f, 1.0f);

				// Canaleta central estrecha de los dientes guía de la oruga
				bool enCanalCentral = Mathf.Abs(nx) < 0.14f;
				float grano = 0.88f + 0.12f * Mathf.Sin(x * 1.7f + y * 0.9f);

				float alfa;
				if (enCanalCentral)
				{
					alfa = esGarra ? 0.24f : 0.10f;
				}
				else if (esGarra)
				{
					float pico = Mathf.Clamp((barra - 0.08f) / 0.92f, 0.0f, 1.0f);
					alfa = (0.64f + 0.30f * pico) * grano;
				}
				else
				{
					// Surco entre garras (marca tenue de presión)
					alfa = 0.22f * grano;
				}

				// Refuerzo de bordes exteriores de zapata metálica
				if (Mathf.Abs(nx) > 0.72f && Mathf.Abs(nx) < 0.92f)
				{
					alfa = Mathf.Min(1.0f, alfa + 0.14f);
				}

				float aFinal = Mathf.Clamp(alfa * featherV * featherH, 0.0f, 1.0f);
				byte v = (byte)Mathf.RoundToInt(Mathf.Lerp(210.0f, 255.0f, grano));
				bytes[idx] = v;
				bytes[idx + 1] = v;
				bytes[idx + 2] = v;
				bytes[idx + 3] = (byte)Mathf.RoundToInt(aFinal * 255.0f);
			}
		}
		var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
		return ImageTexture.CreateFromImage(img);
	}

	public void RegistrarHuellaOrugaTanque(Vector3 posSuelo, Vector3 normalSuelo, Vector3 dirAvance, Color tinte)
	{
		if (_mmHuellasOruga == null || _activaHuellaOruga == null) return;
		Vector3 up = normalSuelo.LengthSquared() > 0.001f ? normalSuelo.Normalized() : Vector3.Up;
		Vector3 fwd = dirAvance - up * dirAvance.Dot(up);
		if (fwd.LengthSquared() < 0.0001f)
		{
			fwd = Vector3.Forward - up * Vector3.Forward.Dot(up);
			if (fwd.LengthSquared() < 0.0001f) fwd = Vector3.Right;
		}
		fwd = fwd.Normalized();
		Vector3 right = fwd.Cross(up).Normalized();
		fwd = up.Cross(right).Normalized();

		var tf = new Transform3D(new Basis(right, up, -fwd), posSuelo + up * 0.024f);
		int idx = _cursorHuellaOruga;
		_cursorHuellaOruga = (_cursorHuellaOruga + 1) % _maxHuellasOruga;

		_activaHuellaOruga[idx] = true;
		_edadHuellaOruga[idx] = 0.0f;
		_colorBaseHuellaOruga[idx] = tinte;
		_tfBaseHuellaOruga[idx] = tf;
		_mmHuellasOruga.SetInstanceTransform(idx, tf);
		_mmHuellasOruga.SetInstanceColor(idx, tinte);
	}

	private static StandardMaterial3D CrearMaterialMarcaMelee(int w, int h, float slotHalfBase, float bevelHalfBase, float exponenteTaper, float jagAmp, bool esPalanca)
	{
		byte[] bytes = new byte[w * h * 4];
		float centerY = (h - 1) * 0.5f;
		float centerX = (w - 1) * 0.5f;
		float halfSpan = Mathf.Max(1.0f, centerX - 2.0f);

		for (int y = 0; y < h; y++)
		{
			float dy = Mathf.Abs(y - centerY);
			for (int x = 0; x < w; x++)
			{
				int idx = (y * w + x) * 4;
				float nx = (x - centerX) / halfSpan;
				float taper = Mathf.Clamp(1.0f - Mathf.Pow(Mathf.Abs(nx), exponenteTaper), 0.0f, 1.0f);
				if (taper <= 0.01f) continue;

				float jag = (Mathf.Sin(x * 0.45f) * 0.6f + Mathf.Cos(x * 1.18f) * 0.4f) * jagAmp;
				float slotHalfW = Mathf.Max(0.45f, slotHalfBase + jag) * taper;
				float bevelHalfW = Mathf.Max(slotHalfW + 0.8f, bevelHalfBase + Mathf.Abs(jag) * 1.35f) * taper;

				if (dy <= slotHalfW)
				{
					float edgeMix = slotHalfW > 0.1f ? Mathf.Clamp(dy / slotHalfW, 0.0f, 1.0f) : 0.0f;
					byte cr = (byte)Mathf.RoundToInt(Mathf.Lerp(7.0f, 22.0f, edgeMix));
					byte cg = (byte)Mathf.RoundToInt(Mathf.Lerp(6.0f, 19.0f, edgeMix));
					byte cb = (byte)Mathf.RoundToInt(Mathf.Lerp(6.0f, 18.0f, edgeMix));
					byte ca = (byte)Mathf.RoundToInt(Mathf.Clamp(0.95f * (0.72f + 0.28f * taper), 0.0f, 1.0f) * 255.0f);
					bytes[idx] = cr;
					bytes[idx + 1] = cg;
					bytes[idx + 2] = cb;
					bytes[idx + 3] = ca;
				}
				else if (dy <= bevelHalfW)
				{
					float t = (dy - slotHalfW) / Mathf.Max(0.25f, bevelHalfW - slotHalfW);
					float fade = Mathf.Pow(Mathf.Clamp(1.0f - t, 0.0f, 1.0f), 1.55f) * taper;
					bytes[idx] = esPalanca ? (byte)78 : (byte)56;
					bytes[idx + 1] = esPalanca ? (byte)72 : (byte)50;
					bytes[idx + 2] = esPalanca ? (byte)66 : (byte)46;
					bytes[idx + 3] = (byte)Mathf.RoundToInt(fade * (esPalanca ? 0.68f : 0.64f) * 255.0f);
				}
			}
		}

		var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
		var tex = ImageTexture.CreateFromImage(img);
		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = tex,
			AlbedoColor = Colors.White,
			Roughness = 0.88f,
			Metallic = 0.0f
		};
	}

	private static StandardMaterial3D CrearMaterialMarcaMotosierra()
	{
		// Réplica fiel de cut_mark_tex / cut_mark_mat de o_s_s_vr/scripts/weapons/chainsaw_weapon.gd:
		// ranura dentada carbonizada al centro con borde incandescente naranja-ámbar por fricción.
		const int w = 128;
		const int h = 48;
		byte[] bytes = new byte[w * h * 4];
		float centerY = (h - 1) * 0.5f;
		float centerX = (w - 1) * 0.5f;
		float halfSpan = Mathf.Max(1.0f, centerX - 2.0f);

		for (int y = 0; y < h; y++)
		{
			float dy = Mathf.Abs(y - centerY);
			for (int x = 0; x < w; x++)
			{
				int idx = (y * w + x) * 4;
				float nx = (x - centerX) / halfSpan;
				float taper = Mathf.Clamp(1.0f - Mathf.Pow(Mathf.Abs(nx), 2.1f), 0.0f, 1.0f);
				if (taper <= 0.01f) continue;

				float teeth = (Mathf.Sin(x * 0.95f) * 0.65f + Mathf.Cos(x * 1.95f) * 0.35f) * 0.85f;
				float slotHalfW = Mathf.Max(0.75f, 2.95f + teeth) * taper;
				float emberHalfW = (slotHalfW + 3.6f + Mathf.Abs(teeth) * 0.8f) * taper;
				float outerHalfW = (emberHalfW + 4.2f) * taper;

				if (dy <= slotHalfW)
				{
					byte c = (byte)Mathf.RoundToInt(Mathf.Lerp(10.0f, 26.0f, dy / Mathf.Max(0.2f, slotHalfW)));
					bytes[idx] = c;
					bytes[idx + 1] = (byte)(c / 2 + 2);
					bytes[idx + 2] = (byte)(c / 3);
					bytes[idx + 3] = (byte)Mathf.RoundToInt(Mathf.Clamp(0.96f * (0.75f + 0.25f * taper), 0.0f, 1.0f) * 255.0f);
				}
				else if (dy <= emberHalfW)
				{
					float t = (dy - slotHalfW) / Mathf.Max(0.2f, emberHalfW - slotHalfW);
					float glow = Mathf.Pow(Mathf.Clamp(1.0f - t, 0.0f, 1.0f), 1.15f) * taper;
					bytes[idx] = (byte)Mathf.RoundToInt(Mathf.Lerp(255.0f, 210.0f, t));
					bytes[idx + 1] = (byte)Mathf.RoundToInt(Mathf.Lerp(135.0f, 56.0f, t));
					bytes[idx + 2] = (byte)Mathf.RoundToInt(Mathf.Lerp(26.0f, 8.0f, t));
					bytes[idx + 3] = (byte)Mathf.RoundToInt(Mathf.Clamp(glow * 0.92f, 0.0f, 1.0f) * 255.0f);
				}
				else if (dy <= outerHalfW)
				{
					float t = (dy - emberHalfW) / Mathf.Max(0.2f, outerHalfW - emberHalfW);
					float soot = Mathf.Pow(Mathf.Clamp(1.0f - t, 0.0f, 1.0f), 1.6f) * taper;
					bytes[idx] = 38;
					bytes[idx + 1] = 28;
					bytes[idx + 2] = 22;
					bytes[idx + 3] = (byte)Mathf.RoundToInt(soot * 0.56f * 255.0f);
				}
			}
		}

		var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
		var tex = ImageTexture.CreateFromImage(img);
		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = tex,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
	}

	private static float Hash2D(int x, int y, int seed)
	{
		int n = x * 374761393 + y * 668265263 + seed * 1442695041;
		n = (n ^ (n >> 13)) * 1274126177;
		return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0f;
	}

	private static StandardMaterial3D CrearMaterialAgujeroConcreto(int sz, float pitR, float spallR, int numGrietas, int semilla, float hollin, bool tintCobrizo)
	{
		byte[] bytes = new byte[sz * sz * 4];
		float half = (sz - 1) * 0.5f;
		float[] crackAng = new float[numGrietas];
		float[] crackLen = new float[numGrietas];
		for (int c = 0; c < numGrietas; c++)
		{
			crackAng[c] = (c / (float)Math.Max(1, numGrietas)) * Mathf.Tau + (Hash2D(c, 1, semilla) - 0.5f) * 0.55f;
			crackLen[c] = spallR * (0.85f + Hash2D(c, 2, semilla) * 0.55f);
		}

		for (int y = 0; y < sz; y++)
		{
			for (int x = 0; x < sz; x++)
			{
				float nx = (x - half) / half;
				float ny = (y - half) / half;
				float r = Mathf.Sqrt(nx * nx + ny * ny);
				float ang = Mathf.Atan2(ny, nx);
				float jagged = Mathf.Sin(ang * 5.0f + semilla) * 0.06f + Mathf.Cos(ang * 11.0f - semilla * 1.3f) * 0.045f
					+ (Hash2D(x >> 1, y >> 1, semilla) - 0.5f) * 0.08f;
				float rJ = r + jagged;
				float cr = 0, cg = 0, cb = 0, ca = 0;

				// Grietas radiales sutiles saliendo del cráter de spalling
				float minCrack = 99.0f;
				for (int c = 0; c < numGrietas; c++)
				{
					float da = Mathf.Abs(Mathf.Wrap(ang - crackAng[c], -Mathf.Pi, Mathf.Pi));
					if (da < 0.14f && r <= crackLen[c])
					{
						float wobble = Mathf.Sin(r * 16.0f + c * 2.1f) * 0.015f;
						float distLine = Mathf.Abs(da * r + wobble);
						float fadeC = Mathf.Clamp(1.0f - r / crackLen[c], 0.0f, 1.0f);
						if (distLine < 0.022f * (0.4f + 0.6f * fadeC))
						{
							minCrack = Mathf.Min(minCrack, distLine / Mathf.Max(0.005f, fadeC));
						}
					}
				}

				if (rJ <= pitR)
				{
					// Núcleo oscuro profundo (agujero / cavidad interna del bloque)
					float t = Mathf.Clamp(rJ / Mathf.Max(0.01f, pitR), 0.0f, 1.0f);
					cr = Mathf.Lerp(10.0f, 44.0f, t * t);
					cg = Mathf.Lerp(9.0f, 40.0f, t * t);
					cb = Mathf.Lerp(9.0f, 38.0f, t * t);
					ca = 0.96f;
				}
				else if (rJ <= spallR)
				{
					// Corona de concreto descascarado/pulverizado (más clara que el friso, con hollín opcional para .50/12.7mm)
					float t = (rJ - pitR) / Mathf.Max(0.02f, spallR - pitR);
					float chipNoise = 0.78f + 0.44f * Hash2D(x >> 1, y >> 1, semilla + 7);
					float baseL = Mathf.Lerp(92.0f, 188.0f, Mathf.Pow(t, 0.7f)) * chipNoise;
					float sootMix = hollin * (1.0f - t);
					cr = Mathf.Lerp(baseL, 28.0f, sootMix);
					cg = Mathf.Lerp(baseL * 0.97f, 25.0f, sootMix);
					cb = Mathf.Lerp(baseL * 0.91f, 23.0f, sootMix);
					if (tintCobrizo && t < 0.35f)
					{
						cr = Mathf.Lerp(cr, 165.0f, 0.35f);
						cg = Mathf.Lerp(cg, 118.0f, 0.35f);
						cb = Mathf.Lerp(cb, 86.0f, 0.35f);
					}
					ca = Mathf.Clamp((1.0f - Mathf.Pow(t, 1.75f)) * 0.90f, 0.0f, 0.92f);
				}

				if (minCrack < 0.06f && r > pitR * 0.7f)
				{
					float ac = Mathf.Clamp(0.84f * (1.0f - minCrack / 0.06f), 0.0f, 0.85f);
					if (ac > ca * 0.7f)
					{
						cr = Mathf.Lerp(cr, 20.0f, 0.82f);
						cg = Mathf.Lerp(cg, 18.0f, 0.82f);
						cb = Mathf.Lerp(cb, 18.0f, 0.82f);
						ca = Mathf.Max(ca, ac);
					}
				}

				int idx = (y * sz + x) * 4;
				bytes[idx] = (byte)Mathf.Clamp(Mathf.RoundToInt(cr), 0, 255);
				bytes[idx + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(cg), 0, 255);
				bytes[idx + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(cb), 0, 255);
				bytes[idx + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(ca * 255.0f), 0, 255);
			}
		}

		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = ImageTexture.CreateFromImage(Image.CreateFromData(sz, sz, false, Image.Format.Rgba8, bytes)),
			AlbedoColor = Colors.White,
			Roughness = 0.94f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
	}

	private static StandardMaterial3D CrearMaterialAgujeroMetal(int sz, float pitR, float rimR, int semilla)
	{
		byte[] bytes = new byte[sz * sz * 4];
		float half = (sz - 1) * 0.5f;
		float lipR = pitR + 0.14f;
		for (int y = 0; y < sz; y++)
		{
			for (int x = 0; x < sz; x++)
			{
				float nx = (x - half) / half;
				float ny = (y - half) / half;
				float r = Mathf.Sqrt(nx * nx + ny * ny);
				float ang = Mathf.Atan2(ny, nx);
				float jag = Mathf.Sin(ang * 7.0f + semilla) * 0.065f
					+ Mathf.Cos(ang * 13.0f - semilla * 0.7f) * 0.042f
					+ (Hash2D(x >> 1, y >> 1, semilla) - 0.5f) * 0.045f;
				float rJ = r + jag;
				float cr = 0, cg = 0, cb = 0, ca = 0;
				if (rJ <= pitR)
				{
					// Perforación profunda negra de chapa rasgada
					float t = Mathf.Clamp(rJ / Mathf.Max(0.01f, pitR), 0.0f, 1.0f);
					cr = Mathf.Lerp(5.0f, 20.0f, t * t);
					cg = Mathf.Lerp(5.0f, 22.0f, t * t);
					cb = Mathf.Lerp(7.0f, 26.0f, t * t);
					ca = 0.99f;
				}
				else if (rJ <= lipR)
				{
					// Labio metálico brillante rasgado alrededor de la perforación (visible en carros oscuros/rojos)
					float t = (rJ - pitR) / Mathf.Max(0.02f, lipR - pitR);
					float brillo = Mathf.Lerp(242.0f, 175.0f, t) * (0.90f + 0.14f * Hash2D(x >> 1, y >> 1, semilla + 5));
					cr = brillo; cg = brillo * 1.01f; cb = brillo * 1.05f;
					ca = 0.96f;
				}
				else if (rJ <= rimR)
				{
					// Halo oscuro de abolladura, pintura saltada y hollín de pólvora (alto contraste sobre carros blancos!)
					float t = (rJ - lipR) / Mathf.Max(0.02f, rimR - lipR);
					float grain = 0.78f + 0.36f * Hash2D(x >> 1, y >> 1, semilla + 11);
					float soot = Mathf.Lerp(32.0f, 74.0f, t) * grain;
					cr = soot; cg = soot * 0.98f; cb = soot * 0.96f;
					ca = Mathf.Clamp(Mathf.Pow(1.0f - t, 1.35f) * 0.88f, 0.0f, 0.90f);
				}
				int idx = (y * sz + x) * 4;
				bytes[idx] = (byte)Mathf.Clamp(Mathf.RoundToInt(cr), 0, 255);
				bytes[idx + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(cg), 0, 255);
				bytes[idx + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(cb), 0, 255);
				bytes[idx + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(ca * 255.0f), 0, 255);
			}
		}
		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = ImageTexture.CreateFromImage(Image.CreateFromData(sz, sz, false, Image.Format.Rgba8, bytes)),
			AlbedoColor = Colors.White,
			Roughness = 0.42f,
			Metallic = 0.32f,
			RenderPriority = 2,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
	}

	private static StandardMaterial3D CrearMaterialAgujeroMadera(int sz, int semilla)
	{
		byte[] bytes = new byte[sz * sz * 4];
		float half = (sz - 1) * 0.5f;
		for (int y = 0; y < sz; y++)
		{
			for (int x = 0; x < sz; x++)
			{
				float nx = (x - half) / half;
				float ny = (y - half) / half;
				// Estiramiento horizontal para astillado de veta
				float r = Mathf.Sqrt(nx * nx * 0.75f + ny * ny * 1.35f);
				float ang = Mathf.Atan2(ny, nx);
				float splinter = Mathf.Abs(Mathf.Sin(ang * 9.0f + semilla)) * 0.14f;
				float rJ = r - splinter * 0.5f;
				float cr = 0, cg = 0, cb = 0, ca = 0;
				if (rJ <= 0.22f)
				{
					cr = 18.0f; cg = 11.0f; cb = 6.0f; ca = 0.96f;
				}
				else if (rJ <= 0.62f)
				{
					float t = (rJ - 0.22f) / 0.40f;
					cr = Mathf.Lerp(148.0f, 108.0f, t);
					cg = Mathf.Lerp(104.0f, 70.0f, t);
					cb = Mathf.Lerp(62.0f, 40.0f, t);
					ca = Mathf.Clamp((1.0f - t) * 0.85f, 0.0f, 0.88f);
				}
				int idx = (y * sz + x) * 4;
				bytes[idx] = (byte)Mathf.Clamp(Mathf.RoundToInt(cr), 0, 255);
				bytes[idx + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(cg), 0, 255);
				bytes[idx + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(cb), 0, 255);
				bytes[idx + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(ca * 255.0f), 0, 255);
			}
		}
		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = ImageTexture.CreateFromImage(Image.CreateFromData(sz, sz, false, Image.Format.Rgba8, bytes)),
			AlbedoColor = Colors.White,
			Roughness = 0.92f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
	}

	private static StandardMaterial3D CrearMaterialCraterExplosivo(int sz, float pitR, float hollinR, bool moltenRim, int numRayos, int semilla)
	{
		byte[] bytes = new byte[sz * sz * 4];
		float half = (sz - 1) * 0.5f;
		for (int y = 0; y < sz; y++)
		{
			for (int x = 0; x < sz; x++)
			{
				float nx = (x - half) / half;
				float ny = (y - half) / half;
				float r = Mathf.Sqrt(nx * nx + ny * ny);
				float ang = Mathf.Atan2(ny, nx);
				float rays = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * (numRayos * 0.5f) + semilla)), 3.0f) * 0.24f
					+ (Hash2D(x >> 2, y >> 2, semilla) - 0.5f) * 0.14f;
				float rJ = r - rays * 0.65f;
				float cr = 0, cg = 0, cb = 0, ca = 0;
				if (rJ <= pitR)
				{
					cr = 10.0f; cg = 8.0f; cb = 8.0f; ca = 0.98f;
				}
				else if (moltenRim && rJ <= pitR + 0.12f)
				{
					float t = (rJ - pitR) / 0.12f;
					cr = Mathf.Lerp(178.0f, 52.0f, t);
					cg = Mathf.Lerp(78.0f, 34.0f, t);
					cb = Mathf.Lerp(26.0f, 22.0f, t);
					ca = 0.94f;
				}
				else if (rJ <= hollinR)
				{
					float start = moltenRim ? pitR + 0.12f : pitR;
					float t = (rJ - start) / Mathf.Max(0.05f, hollinR - start);
					float dust = Hash2D(x >> 1, y >> 1, semilla + 13);
					float baseL = Mathf.Lerp(20.0f, 76.0f, t) * (0.72f + 0.45f * dust);
					cr = baseL; cg = baseL * 0.95f; cb = baseL * 0.90f;
					ca = Mathf.Clamp(Mathf.Pow(1.0f - t, 1.35f) * 0.90f, 0.0f, 0.90f);
				}
				int idx = (y * sz + x) * 4;
				bytes[idx] = (byte)Mathf.Clamp(Mathf.RoundToInt(cr), 0, 255);
				bytes[idx + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(cg), 0, 255);
				bytes[idx + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(cb), 0, 255);
				bytes[idx + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(ca * 255.0f), 0, 255);
			}
		}
		return new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoTexture = ImageTexture.CreateFromImage(Image.CreateFromData(sz, sz, false, Image.Format.Rgba8, bytes)),
			AlbedoColor = Colors.White,
			Roughness = 0.96f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
	}

	private static float CalcularCaidaBalistica(int armaSlot, float dist, float alcance)
	{
		if (armaSlot == 4) return 1.0f; // Minigun intacta
		float inicioCaida = armaSlot switch
		{
			0 => 110.0f, // M16A2 5.56mm
			1 => 35.0f,  // Desert Eagle .50 AE
			2 => 32.0f,  // Dual SMGs 9mm
			3 => 550.0f, // Sniper .50 BMG
			7 => 450.0f, // Twin DShK 12.7x108mm
			16 => 30.0f, // Revolver .44 Magnum
			_ => 80.0f
		};
		float minFactor = armaSlot switch
		{
			0 => 0.52f,
			1 => 0.45f,
			2 => 0.42f,
			3 => 0.62f,
			7 => 0.58f,
			16 => 0.45f,
			_ => 0.50f
		};
		if (dist <= inicioCaida) return 1.0f;
		float t = Mathf.Clamp((dist - inicioCaida) / Mathf.Max(1.0f, alcance - inicioCaida), 0.0f, 1.0f);
		return Mathf.Lerp(1.0f, minFactor, t);
	}

	private static float ObtenerDanoEstructuralBaseArma(int armaSlot, float danoFallback)
	{
		return armaSlot switch
		{
			0 => 4.5f,   // M16A2 5.56mm (~107 tiros para tumbar 1 pared de bloque 480 HP)
			1 => 9.5f,   // Desert Eagle .50 AE (~51 tiros)
			2 => 1.6f,   // Dual SMGs 9mm (~300 tiros)
			3 => 38.0f,  // Sniper .50 BMG (~13 tiros pared, ~29 columna)
			4 => 174.4f, // Minigun M134: SIN CAMBIOS (misma proporción exacta que 16.71 vs 46 HP!)
			7 => 22.0f,  // Twin DShK 12.7x108mm (~22 balas / 11 ráfagas dobles)
			16 => 5.5f,  // Revolver .44 Magnum (~88 tiros)
			_ => Mathf.Max(1.5f, (danoFallback / 28.0f) * 4.5f)
		};
	}

	private static float ObtenerDanoArbolArma(int armaSlot, float danoFallback)
	{
		// Calibrado contra árbol real (~70-260 HP según grosor Escala² del tronco)
		return armaSlot switch
		{
			0 => 1.4f,  // M16A2 5.56mm (8-14" penetración -> decenas/cientos de tiros en tronco maduro)
			1 => 1.8f,  // Desert Eagle .50 AE
			2 => 0.4f,  // Dual SMGs 9mm (2-5" penetración -> impráctico tumbar árbol)
			3 => 16.0f, // Sniper .50 BMG (pasa lado a lado pero requiere ~6-16 tiros según grosor!)
			4 => 6.0f,  // Minigun M134 (cadencia masiva corta troncos rápido)
			7 => 11.0f, // Twin DShK 12.7x108mm (~9-22 tiros)
			16 => 1.0f, // Revolver .44 Magnum
			_ => Mathf.Clamp((danoFallback / 28.0f) * 1.4f, 0.4f, 16.0f)
		};
	}

	private static float ObtenerDanoPosteArma(int armaSlot, float danoFallback)
	{
		// Postes de acero/concreto (120 HP) y semáforos (100 HP)
		return armaSlot switch
		{
			0 => 2.2f,
			1 => 4.5f,
			2 => 0.8f,
			3 => 18.0f, // ~7 tiros .50 BMG para partir un poste
			4 => 8.0f,
			7 => 12.0f,
			16 => 2.5f,
			_ => Mathf.Clamp((danoFallback / 28.0f) * 2.2f, 0.8f, 18.0f)
		};
	}

	private static float ObtenerDanoVehiculoArma(int armaSlot, float danoFallback)
	{
		// Realismo: ninguna bala hace explotar un carro de 1 tiro; .50 BMG / 12.7mm perforan bloque de motor/chasis
		return armaSlot switch
		{
			0 => 10.0f, // M16A2 5.56mm
			1 => 18.0f, // Desert Eagle .50 AE
			2 => 5.0f,  // Dual SMGs 9mm
			3 => 42.0f, // Sniper .50 BMG (inutiliza motor tras varios tiros, sin explosión de Hollywood)
			4 => 12.0f, // Minigun M134
			7 => 26.0f, // Twin DShK 12.7mm
			16 => 14.0f,// Revolver .44 Magnum
			_ => Mathf.Clamp((danoFallback / 28.0f) * 10.0f, 5.0f, 42.0f)
		};
	}

	public void CrearMarcaImpactoVehiculo(Vector3 pos, Vector3 normal, bool enLlamas, float escala, Node col = null)
	{
		if (_mallaMarcaMelee == null) return;
		Vector3 n = normal.LengthSquared() > 0.001f ? normal.Normalized() : Vector3.Up;
		Vector3 upRef = Mathf.Abs(n.Dot(Vector3.Up)) > 0.94f ? Vector3.Forward : Vector3.Up;
		Vector3 right = n.Cross(upRef).Normalized();
		Vector3 up = right.Cross(n).Normalized();
		float rot = (float)GD.RandRange(0.0, Mathf.Tau);
		Vector3 uAxis = right * Mathf.Cos(rot) + up * Mathf.Sin(rot);
		Vector3 vAxis = -right * Mathf.Sin(rot) + up * Mathf.Cos(rot);
		StandardMaterial3D mat = enLlamas ? _matCraterExplosion : _matQuemaduraM67;
		InsertarDecalBala(pos, n, uAxis * escala, vAxis * escala, col, mat, duracion: 95.0f, visRange: 80.0f);
	}

	private Vector3[] ObtenerCarasMalla(Mesh mesh)
	{
		if (mesh == null) return null;
		ulong id = mesh.GetInstanceId();
		if (_cacheCarasMalla.TryGetValue(id, out var faces)) return faces;
		faces = mesh.GetFaces();
		_cacheCarasMalla[id] = faces ?? Array.Empty<Vector3>();
		return _cacheCarasMalla[id];
	}

	private static bool RayIntersectsAabb(Vector3 ro, Vector3 rd, Aabb box)
	{
		Vector3 bMin = box.Position;
		Vector3 bMax = box.Position + box.Size;
		float tMin = 0.0f;
		float tMax = 1e6f;

		for (int axis = 0; axis < 3; axis++)
		{
			float o = axis == 0 ? ro.X : (axis == 1 ? ro.Y : ro.Z);
			float d = axis == 0 ? rd.X : (axis == 1 ? rd.Y : rd.Z);
			float mn = axis == 0 ? bMin.X : (axis == 1 ? bMin.Y : bMin.Z);
			float mx = axis == 0 ? bMax.X : (axis == 1 ? bMax.Y : bMax.Z);

			if (Mathf.Abs(d) < 1e-7f)
			{
				if (o < mn || o > mx) return false;
			}
			else
			{
				float invD = 1.0f / d;
				float t1 = (mn - o) * invD;
				float t2 = (mx - o) * invD;
				if (t1 > t2) (t1, t2) = (t2, t1);
				if (t1 > tMin) tMin = t1;
				if (t2 < tMax) tMax = t2;
				if (tMin > tMax) return false;
			}
		}
		return tMax >= 0.0f;
	}

	private static bool ResolverRaizVisualVehiculo(Node col, out Node3D raizVisual, out bool usarMeshHitComoPadre)
	{
		raizVisual = null;
		usarMeshHitComoPadre = false;
		if (col == null || !IsInstanceValid(col)) return false;

		if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano vu && IsInstanceValid(vu))
		{
			raizVisual = vu.ObtenerRaizModelo() ?? vu;
			return true;
		}
		if (col is TanqueT72 tanq)
		{
			raizVisual = tanq;
			usarMeshHitComoPadre = true;
			return true;
		}
		if (col is MiniTanquePuma puma)
		{
			raizVisual = puma;
			usarMeshHitComoPadre = true;
			return true;
		}
		if (col is MotoUrbana moto)
		{
			raizVisual = moto;
			return true;
		}
		if (col is PickupTorretaM2 pick)
		{
			raizVisual = pick;
			return true;
		}
		if (col is Node3D n3 && col.HasMeta("mision_vehiculo_nombre"))
		{
			raizVisual = n3;
			return true;
		}
		return false;
	}

	private void RecorrerMallasProyeccion(
		Node actual,
		Vector3 rayOrigin,
		Vector3 rayDir,
		ref float bestDist,
		ref Vector3 bestPos,
		ref Vector3 bestNormLocal,
		ref MeshInstance3D bestMi)
	{
		if (actual == null || !IsInstanceValid(actual)) return;
		if (actual is Node3D n3 && !n3.Visible) return;

		string nm = actual.Name.ToString();
		if (nm.Contains("Cabina1P", StringComparison.OrdinalIgnoreCase)
			|| nm.Contains("ParabrisasRojo", StringComparison.OrdinalIgnoreCase)
			|| nm.Contains("ConductorVisual", StringComparison.OrdinalIgnoreCase)
			|| nm.Contains("Haz", StringComparison.OrdinalIgnoreCase)
			|| nm.Contains("Flash", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		if (actual is MeshInstance3D mi
			&& mi.Mesh != null
			&& mi.Mesh != _mallaMarcaMelee
			&& !mi.HasMeta("es_marca_impacto"))
		{
			bool saltar = false;
			if (mi.MaterialOverride is StandardMaterial3D sm)
			{
				if (sm.DepthDrawMode == BaseMaterial3D.DepthDrawModeEnum.Disabled
					|| (sm.Transparency == BaseMaterial3D.TransparencyEnum.Alpha && sm.AlbedoColor.A < 0.12f))
				{
					saltar = true;
				}
			}

			if (!saltar)
			{
				Transform3D xf = mi.GlobalTransform;
				if (Mathf.Abs(xf.Basis.Determinant()) > 1e-7f)
				{
					Transform3D inv = xf.AffineInverse();
					Vector3 lo = inv * rayOrigin;
					Vector3 ldRaw = inv.Basis * rayDir;
					float ldLen = ldRaw.Length();
					if (ldLen > 1e-6f)
					{
						Vector3 ld = ldRaw / ldLen;
						Aabb box = mi.GetAabb().Grow(0.03f);
						if (RayIntersectsAabb(lo, ld, box))
						{
							Vector3[] faces = ObtenerCarasMalla(mi.Mesh);
							if (faces != null && faces.Length >= 3)
							{
								const float eps = 1e-6f;
								for (int i = 0; i + 2 < faces.Length; i += 3)
								{
									Vector3 v0 = faces[i];
									Vector3 e1 = faces[i + 1] - v0;
									Vector3 e2 = faces[i + 2] - v0;
									Vector3 h = ld.Cross(e2);
									float a = e1.Dot(h);
									if (Mathf.Abs(a) < eps) continue;
									float f = 1.0f / a;
									Vector3 s = lo - v0;
									float u = f * s.Dot(h);
									if (u < -0.001f || u > 1.001f) continue;
									Vector3 q = s.Cross(e1);
									float v = f * ld.Dot(q);
									if (v < -0.001f || u + v > 1.001f) continue;
									float tLocal = f * e2.Dot(q);
									if (tLocal < 0.0f) continue;
									float distWorld = tLocal / ldLen;
									if (distWorld > bestDist) continue;
									Vector3 nLocal = e1.Cross(e2);
									if (nLocal.LengthSquared() < 1e-10f) continue;
									bestDist = distWorld;
									bestPos = xf * (lo + ld * tLocal);
									bestNormLocal = nLocal;
									bestMi = mi;
								}
							}
						}
					}
				}
			}
		}

		int count = actual.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			RecorrerMallasProyeccion(actual.GetChild(i), rayOrigin, rayDir, ref bestDist, ref bestPos, ref bestNormLocal, ref bestMi);
		}
	}

	private bool ProyectarSobreMallaVisual(
		Vector3 hitPos,
		Vector3 hitNormal,
		Vector3 dirDisparo,
		Node col,
		out Vector3 outPos,
		out Vector3 outNormal,
		out Node3D outPadre)
	{
		outPos = hitPos;
		Vector3 dir = dirDisparo.LengthSquared() > 0.0001f
			? dirDisparo.Normalized()
			: (hitNormal.LengthSquared() > 0.001f ? -hitNormal.Normalized() : Vector3.Forward);
		outNormal = hitNormal.LengthSquared() > 0.001f ? hitNormal.Normalized() : -dir;
		if (outNormal.Dot(-dir) < 0.0f) outNormal = -outNormal;
		outPadre = null;

		if (!ResolverRaizVisualVehiculo(col, out Node3D raizVisual, out bool usarMeshHitComoPadre) || raizVisual == null || !IsInstanceValid(raizVisual))
		{
			return false;
		}
		outPadre = raizVisual;

		// Retroceder 2.2m antes del collider simplificado para interceptar primero la piel exterior pintada del GLB
		Vector3 rayOrigin = hitPos - dir * 2.2f;
		float bestDist = 4.6f;
		Vector3 bestPos = hitPos;
		Vector3 bestNormLocal = Vector3.Up;
		MeshInstance3D bestMi = null;

		RecorrerMallasProyeccion(raizVisual, rayOrigin, dir, ref bestDist, ref bestPos, ref bestNormLocal, ref bestMi);
		if (bestMi == null) return false;

		Vector3 nWorld = (bestMi.GlobalTransform.Basis.Inverse().Transposed() * bestNormLocal).Normalized();
		if (nWorld.LengthSquared() < 0.001f) nWorld = outNormal;
		if (nWorld.Dot(-dir) < 0.0f) nWorld = -nWorld;

		outPos = bestPos;
		outNormal = nWorld;

		bool esRueda = bestMi.Name.ToString().Contains("Wheel", StringComparison.OrdinalIgnoreCase);
		if ((usarMeshHitComoPadre || esRueda) && bestMi.GlobalTransform.Basis.Determinant() > 1e-5f)
		{
			Vector3 sc = bestMi.GlobalTransform.Basis.Scale;
			float minS = Mathf.Min(Mathf.Abs(sc.X), Mathf.Min(Mathf.Abs(sc.Y), Mathf.Abs(sc.Z)));
			float maxS = Mathf.Max(Mathf.Abs(sc.X), Mathf.Max(Mathf.Abs(sc.Y), Mathf.Abs(sc.Z)));
			if (minS > 0.05f && maxS < 20.0f)
			{
				outPadre = bestMi;
			}
		}
		return true;
	}

	public void CrearMarcaBala(Vector3 hitPos, Vector3 hitNormal, Vector3 dirDisparo, Node col, int armaSlot, bool esMetal = false, bool esMadera = false)
	{
		if (_mallaMarcaMelee == null) return;
		ProyectarSobreMallaVisual(hitPos, hitNormal, dirDisparo, col, out Vector3 posReal, out Vector3 n, out Node3D padreVeh);
		Vector3 upRef = Mathf.Abs(n.Dot(Vector3.Up)) > 0.94f ? Vector3.Forward : Vector3.Up;
		Vector3 right = n.Cross(upRef).Normalized();
		Vector3 up = right.Cross(n).Normalized();

		// Rotación y micro-escala aleatorias para que ningún agujero parezca clonado
		float rot = (float)GD.RandRange(0.0, Mathf.Tau);
		float cosR = Mathf.Cos(rot);
		float sinR = Mathf.Sin(rot);
		Vector3 uAxis = right * cosR + up * sinR;
		Vector3 vAxis = -right * sinR + up * cosR;

		StandardMaterial3D mat;
		float tam;
		if (esMetal)
		{
			bool pesado = armaSlot == 1 || armaSlot == 3 || armaSlot == 4 || armaSlot == 7 || armaSlot == 16;
			mat = pesado ? _matBalaMetalPesada : _matBalaMetalPequena;
			tam = armaSlot switch
			{
				2 => (float)GD.RandRange(0.095, 0.135),  // Dual SMGs 9mm
				0 => (float)GD.RandRange(0.115, 0.160),  // M16A2 5.56mm
				16 => (float)GD.RandRange(0.145, 0.195), // Revolver .44 Magnum
				4 => (float)GD.RandRange(0.145, 0.200),  // Minigun M134
				1 => (float)GD.RandRange(0.170, 0.235),  // Dual Desert Eagle .50 AE
				3 => (float)GD.RandRange(0.220, 0.300),  // Sniper .50 BMG
				7 => (float)GD.RandRange(0.200, 0.285),  // Twin DShK / M2 / Tanque MG / Araña 30mm
				_ => (float)GD.RandRange(0.115, 0.165)
			};
		}
		else if (esMadera)
		{
			mat = _matBalaMadera;
			tam = armaSlot == 3 || armaSlot == 7 ? (float)GD.RandRange(0.14, 0.22) : (float)GD.RandRange(0.08, 0.13);
		}
		else
		{
			switch (armaSlot)
			{
				case 2: // 9mm SMG
					mat = _matBalaSmgConcreto;
					tam = (float)GD.RandRange(0.085, 0.125);
					break;
				case 0: // 5.56mm M16A2
					mat = _matBalaRifleConcreto;
					tam = (float)GD.RandRange(0.11, 0.155);
					break;
				case 16: // .44 Magnum
					mat = _matBalaMagnumConcreto;
					tam = (float)GD.RandRange(0.145, 0.205);
					break;
				case 1: // .50 AE Desert Eagle
					mat = _matBala50AeConcreto;
					tam = (float)GD.RandRange(0.20, 0.275);
					break;
				case 3: // .50 BMG Sniper
				case 7: // 12.7x108mm Twin DShK / NSVT
					mat = _matBala50BmgConcreto;
					tam = (float)GD.RandRange(0.30, 0.43);
					break;
				case 4: // Minigun
					mat = _matBalaRifleConcreto;
					tam = (float)GD.RandRange(0.14, 0.20);
					break;
				default:
					mat = _matBalaRifleConcreto;
					tam = (float)GD.RandRange(0.11, 0.16);
					break;
			}
		}

		InsertarDecalBala(posReal, n, uAxis * tam, vAxis * tam, col, mat, duracion: 95.0f, visRange: 75.0f, padreForzado: padreVeh);
	}

	public void CrearCraterExplosion(Vector3 pos, Vector3 normal, OrigenExplosion origen, Node col = null)
	{
		if (_mallaMarcaMelee == null) return;
		Vector3 n = normal.LengthSquared() > 0.001f ? normal.Normalized() : Vector3.Up;
		Vector3 upRef = Mathf.Abs(n.Dot(Vector3.Up)) > 0.94f ? Vector3.Forward : Vector3.Up;
		Vector3 right = n.Cross(upRef).Normalized();
		Vector3 up = right.Cross(n).Normalized();
		float rot = (float)GD.RandRange(0.0, Mathf.Tau);
		Vector3 uAxis = right * Mathf.Cos(rot) + up * Mathf.Sin(rot);
		Vector3 vAxis = -right * Mathf.Sin(rot) + up * Mathf.Cos(rot);

		StandardMaterial3D mat;
		float tam;
		switch (origen)
		{
			case OrigenExplosion.Granada:
				mat = _matQuemaduraM67;
				tam = (float)GD.RandRange(0.70, 0.98);
				break;
			case OrigenExplosion.GranadaAt:
				mat = _matCraterHeat;
				tam = (float)GD.RandRange(0.58, 0.80);
				break;
			case OrigenExplosion.CoheteRpg:
				mat = _matCraterHeat;
				tam = (float)GD.RandRange(0.88, 1.25);
				break;
			case OrigenExplosion.Atgm:
				mat = _matCraterExplosion;
				tam = (float)GD.RandRange(1.30, 1.75);
				break;
			case OrigenExplosion.C4:
				mat = _matCraterExplosion;
				tam = (float)GD.RandRange(1.40, 1.88);
				break;
			case OrigenExplosion.CanonTanque:
				mat = _matCraterExplosion;
				tam = (float)GD.RandRange(1.65, 2.25);
				break;
			default:
				return;
		}
		InsertarDecalBala(pos, n, uAxis * tam, vAxis * tam, col, mat, duracion: 115.0f, visRange: 96.0f);
	}

	private void InsertarDecalBala(Vector3 hitPos, Vector3 n, Vector3 uVec, Vector3 vVec, Node col, StandardMaterial3D mat, float duracion, float visRange, Node3D padreForzado = null)
	{
		if (mat == null || _mallaMarcaMelee == null) return;
		while (_marcasBala.Count >= _maxMarcasBala)
		{
			var viejo = _marcasBala[0];
			_marcasBala.RemoveAt(0);
			if (viejo.Nodo != null && IsInstanceValid(viejo.Nodo)) viejo.Nodo.QueueFree();
		}

		float layerOff = (padreForzado != null ? 0.015f : 0.012f) + ((_cursorOffsetBala++) % 8) * 0.0012f;
		var worldTf = new Transform3D(new Basis(uVec, vVec, n), hitPos + n * layerOff);
		Node3D padre = this;
		if (padreForzado != null && IsInstanceValid(padreForzado) && Mathf.Abs(padreForzado.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = padreForzado;
		}
		else if (col is Node3D n3 && IsInstanceValid(n3)
			&& (col is CorotoReactivo || col is VehiculoUrbano || col is MotoUrbana || col is TanqueT72 || col is MiniTanquePuma || col is PickupTorretaM2 || col is PiezaEstructural || PuertaInteractiva.ResolverDesdeCollider(col) != null)
			&& Mathf.Abs(n3.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = n3;
		}

		var mesh = new MeshInstance3D
		{
			Mesh = _mallaMarcaMelee,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			GIMode = GeometryInstance3D.GIModeEnum.Disabled,
			VisibilityRangeEnd = visRange
		};
		mesh.SetMeta("es_marca_impacto", true);
		padre.AddChild(mesh);
		mesh.Transform = padre == this ? worldTf : (padre.GlobalTransform.AffineInverse() * worldTf);
		_marcasBala.Add(new MarcaMeleeActiva
		{
			Nodo = mesh,
			EscalaInicial = mesh.Scale,
			TiempoRestante = duracion
		});
	}

	private void CrearChispasMotosierra(Vector3 hitPos, Vector3 hitNormal, bool esSuperficieDura)
	{
		Vector3 n = hitNormal.LengthSquared() > 0.001f ? hitNormal.Normalized() : Vector3.Up;
		int count = esSuperficieDura ? 3 : 2;
		for (int i = 0; i < count; i++)
		{
			Vector3 vel = n * (float)GD.RandRange(2.4, 4.6)
				+ new Vector3((float)GD.RandRange(-1.8, 1.8), (float)GD.RandRange(0.8, 2.6), (float)GD.RandRange(-1.8, 1.8));
			Color col = esSuperficieDura
				? new Color(1.0f, (float)GD.RandRange(0.55, 0.88), 0.16f, 0.96f)
				: new Color(0.85f, 0.62f, 0.28f, 0.85f);
			CrearPuffVfx(hitPos + n * 0.05f, vel, esSuperficieDura ? 0.09f : 0.12f, 0.42f, 0.18f, col, esSuperficieDura);
		}
	}

	private void CrearMarcaMotosierra(Vector3 hitPos, Vector3 hitNormal, Vector3 dirAtaque, Node col)
	{
		if (_mallaMarcaMelee == null || _matMarcaMotosierra == null) return;
		ProyectarSobreMallaVisual(hitPos, hitNormal, dirAtaque, col, out Vector3 posProy, out Vector3 n, out Node3D padreVeh);
		Vector3 fwd = dirAtaque.LengthSquared() > 0.001f ? dirAtaque.Normalized() : Vector3.Forward;

		Vector3 camRight = fwd.Cross(Vector3.Up);
		if (camRight.LengthSquared() < 0.001f) camRight = Vector3.Right;
		camRight = camRight.Normalized();
		Vector3 camUp = camRight.Cross(fwd).Normalized();

		// Ranura de corte casi vertical con ligera variación diagonal (espada de motosierra vertical/inclinada)
		float ang = (float)GD.RandRange(-0.35, 0.35);
		Vector3 bladePlane = (camUp * Mathf.Cos(ang) + camRight * Mathf.Sin(ang)).Normalized();
		Vector3 cutTangent = bladePlane - n * bladePlane.Dot(n);
		if (cutTangent.LengthSquared() < 0.002f)
		{
			cutTangent = camRight - n * camRight.Dot(n);
			if (cutTangent.LengthSquared() < 0.002f) cutTangent = camUp - n * camUp.Dot(n);
		}
		cutTangent = cutTangent.Normalized();
		Vector3 bitangent = n.Cross(cutTangent).Normalized();
		cutTangent = bitangent.Cross(n).Normalized();

		float len = (float)GD.RandRange(0.28, 0.40);
		float wid = (float)GD.RandRange(0.065, 0.095);

		while (_marcasMelee.Count >= _maxMarcasMelee)
		{
			var viejo = _marcasMelee[0];
			_marcasMelee.RemoveAt(0);
			if (viejo.Nodo != null && IsInstanceValid(viejo.Nodo)) viejo.Nodo.QueueFree();
		}

		Vector3 posMarca = posProy + n * 0.017f;
		var worldTf = new Transform3D(new Basis(cutTangent * len, bitangent * wid, n), posMarca);

		Node3D padre = this;
		if (padreVeh != null && IsInstanceValid(padreVeh) && Mathf.Abs(padreVeh.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = padreVeh;
		}
		else if (col is Node3D n3 && IsInstanceValid(n3)
			&& (col is CorotoReactivo || col is VehiculoUrbano || col is MotoUrbana || col is TanqueT72 || col is PiezaEstructural || PuertaInteractiva.ResolverDesdeCollider(col) != null)
			&& Mathf.Abs(n3.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = n3;
		}

		var mesh = new MeshInstance3D
		{
			Mesh = _mallaMarcaMelee,
			MaterialOverride = _matMarcaMotosierra,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			GIMode = GeometryInstance3D.GIModeEnum.Disabled,
			VisibilityRangeEnd = 48.0f
		};
		mesh.SetMeta("es_marca_impacto", true);
		padre.AddChild(mesh);
		mesh.Transform = padre == this ? worldTf : (padre.GlobalTransform.AffineInverse() * worldTf);

		_marcasMelee.Add(new MarcaMeleeActiva
		{
			Nodo = mesh,
			EscalaInicial = mesh.Scale,
			TiempoRestante = 36.0f
		});
	}

	private static StandardMaterial3D CrearMat(Color c, float roughness)
	{
		return new StandardMaterial3D { AlbedoColor = c, Roughness = roughness, Metallic = 0.0f };
	}

	public Material ObtenerMaterialFachada(int idx) => _materialesFachada[Mathf.PosMod(idx, _materialesFachada.Length)];
	public Material[] ObtenerMaterialesFachada() => _materialesFachada;
	public Color ObtenerColorFachada(int idx) => ColoresFachada[Mathf.PosMod(idx, ColoresFachada.Length)];
	public Material ObtenerMaterialTecho(int idx) => _materialesTecho[Mathf.PosMod(idx, _materialesTecho.Length)];

	// -----------------------------------------------------------------------
	// 1. Disparo de Fusil 7.62mm (destrucción precisa panel por panel)
	// -----------------------------------------------------------------------
	public void ProcesarDisparoFusil(Vector3 origen, Vector3 direccion, Rid excluirJugador, Vector3? origenVisual = null, float dano = 28.0f, float alcance = 220.0f, bool esPesado = false, int armaSlotAudio = 0, bool silenciarAudio = false, Vector3? posAudioRemoto = null, float boostDemencia = 0.0f, int nivelDemencia = 1, bool disparoSilenciado = false)
	{
		if (!disparoSilenciado) _combate?.DesatarCaos("disparos del jugador");
		if (!silenciarAudio) _audio?.ReproducirDisparoArma(armaSlotAudio, posAudioRemoto, boostDemencia, nivelDemencia, disparoSilenciado);

		var spaceState = GetWorld3D().DirectSpaceState;
		Vector3 iniTrazador = origenVisual ?? (origen + direccion * 0.8f - Vector3.Up * 0.12f);
		Vector3 viento = _mundo?.Clima?.ObtenerVectorVientoMundo() ?? Vector3.Zero;
		float vientoSpd = viento.Length();
		bool aplicarViento = vientoSpd >= 2.2f && alcance >= 35.0f && (_jugador == null || !_jugador.EnModoAr);

		var exclBala = new Godot.Collections.Array<Rid> { excluirJugador };
		Godot.Collections.Dictionary hit = new();
		Vector3 destino = origen + direccion * alcance;
		Vector3 puntoFin = destino;
		Vector3 dirPasoActual = direccion.Normalized();

		if (!aplicarViento)
		{
			var query = PhysicsRayQueryParameters3D.Create(origen, destino);
			query.Exclude = exclBala;

			// Penetración realista a través de cercas de malla ciclón / alambre (ej. Fetraragua):
			// una cerca delgada de alambre jamás detiene un disparo de fusil o francotirador .50 cal!
			for (int pasoMalla = 0; pasoMalla < 4; pasoMalla++)
			{
				hit = spaceState.IntersectRay(query);
				if (hit.Count == 0) break;
				if (hit["collider"].Obj is Node colMalla && colMalla.HasMeta("es_malla_permeable_balas"))
				{
					Vector3 pMalla = hit["position"].AsVector3();
					Vector3 nMalla = hit["normal"].AsVector3();
					CrearPuffVfx(pMalla, nMalla * 1.4f + Vector3.Up * 0.4f, 0.08f, 0.28f, 0.14f, new Color(1.0f, 0.88f, 0.45f, 0.90f), true);
					if (colMalla is CollisionObject3D coMalla) exclBala.Add(coMalla.GetRid());
					query.Exclude = exclBala;
					query.From = pMalla + direccion * 0.08f;
					continue;
				}
				break;
			}
			puntoFin = hit.Count > 0 ? hit["position"].AsVector3() : destino;
		}
		else
		{
			// Balística real por viento (desvío lateral, caída extra en contraviento y turbulencia huracanada)
			float velBala = armaSlotAudio == 3 ? 520.0f : 340.0f;
			Vector3 dirFwdH = new Vector3(dirPasoActual.X, 0.0f, dirPasoActual.Z);
			float vFrente = dirFwdH.LengthSquared() > 0.001f ? viento.Dot(dirFwdH.Normalized()) : 0.0f;
			Vector3 vLat = viento - (dirFwdH.LengthSquared() > 0.001f ? dirFwdH.Normalized() * vFrente : Vector3.Zero);
			float multCal = armaSlotAudio == 3 ? 0.56f : 0.82f;
			float factorContra = vFrente < 0.0f ? Mathf.Clamp(-vFrente / 24.0f, 0.0f, 1.0f) : 0.0f;
			float factorFavor = vFrente > 0.0f ? Mathf.Clamp(vFrente / 24.0f, 0.0f, 1.0f) : 0.0f;

			Vector3 posA = origen;
			Vector3 velVec = dirPasoActual * (velBala * (1.0f - factorContra * 0.20f + factorFavor * 0.06f));
			float gravEff = (9.8f + factorContra * 14.5f - factorFavor * 2.2f) * multCal;
			float turb = vientoSpd > 16.0f ? Mathf.Clamp((vientoSpd - 16.0f) * 0.00055f, 0.0f, 0.0085f) : 0.0f;

			const int maxSegs = 8;
			float maxAlc = Mathf.Min(alcance, 480.0f);
			float dtSeg = (maxAlc / maxSegs) / Mathf.Max(80.0f, velBala);
			Vector3 prevVis = iniTrazador;

			for (int seg = 0; seg < maxSegs; seg++)
			{
				velVec += (vLat * (4.2f * multCal) + Vector3.Down * gravEff) * dtSeg;
				if (turb > 0.0f)
				{
					velVec += new Vector3(
						(float)GD.RandRange(-turb, turb),
						(float)GD.RandRange(-turb * 0.7f, turb * 0.7f),
						(float)GD.RandRange(-turb, turb)) * velBala;
				}
				Vector3 posB = posA + velVec * dtSeg;
				dirPasoActual = (posB - posA).Normalized();

				var query = PhysicsRayQueryParameters3D.Create(posA, posB);
				query.Exclude = exclBala;
				for (int pasoMalla = 0; pasoMalla < 4; pasoMalla++)
				{
					hit = spaceState.IntersectRay(query);
					if (hit.Count == 0) break;
					if (hit["collider"].Obj is Node colMalla && colMalla.HasMeta("es_malla_permeable_balas"))
					{
						Vector3 pMalla = hit["position"].AsVector3();
						Vector3 nMalla = hit["normal"].AsVector3();
						CrearPuffVfx(pMalla, nMalla * 1.4f + Vector3.Up * 0.4f, 0.08f, 0.28f, 0.14f, new Color(1.0f, 0.88f, 0.45f, 0.90f), true);
						if (colMalla is CollisionObject3D coMalla) exclBala.Add(coMalla.GetRid());
						query.Exclude = exclBala;
						query.From = pMalla + dirPasoActual * 0.08f;
						continue;
					}
					break;
				}

				if (hit.Count > 0)
				{
					puntoFin = hit["position"].AsVector3();
					break;
				}
				puntoFin = posB;
				if (seg % 2 == 1 && posB.DistanceSquaredTo(prevVis) > 9.0f)
				{
					_combate?.CrearTrazadora(prevVis, posB, esEnemiga: false);
					prevVis = posB;
				}
				posA = posB;
			}
			// Completar el último segmento si no impactó
			if (hit.Count == 0 && alcance > maxAlc)
			{
				Vector3 posExtra = posA + dirPasoActual * (alcance - maxAlc);
				var qExtra = PhysicsRayQueryParameters3D.Create(posA, posExtra);
				qExtra.Exclude = exclBala;
				hit = spaceState.IntersectRay(qExtra);
				puntoFin = hit.Count > 0 ? hit["position"].AsVector3() : posExtra;
			}
			iniTrazador = prevVis;
		}
		direccion = dirPasoActual;

		// Si la bala impacta directamente una mina C4 plantada, la detona junto con las minas cercanas
		CargaC4 c4Impactado = BuscarC4EnTrayectoria(origen, puntoFin);
		if (c4Impactado != null)
		{
			Vector3 posC4 = c4Impactado.Posicion;
			if (c4Impactado.Nodo != null && IsInstanceValid(c4Impactado.Nodo)) c4Impactado.Nodo.QueueFree();
			_cargasC4.Remove(c4Impactado);
			_combate?.CrearTrazadora(iniTrazador, posC4, esEnemiga: false);
			DetonarExplosion(posC4, radio: 9.8f, danoMax: 360.0f, fuerzaImpulso: 20.0f, OrigenExplosion.C4, c4InicialEnCadena: 1);
			return;
		}

		_combate?.CrearTrazadora(iniTrazador, puntoFin, esEnemiga: false);
		if (hit.Count == 0)
		{
			// En Modo AR (edificios ocultos): simular impacto/explosión realista a distancia de sala con SFX dedicado ElevenLabs!
			if (_jugador != null && _jugador.EnModoAr && !silenciarAudio)
			{
				float distAr = armaSlotAudio switch
				{
					7 => (float)GD.RandRange(6.2, 8.8),  // Twin DShK 12.7mm
					3 => (float)GD.RandRange(7.5, 11.0), // Sniper .50
					_ => (float)GD.RandRange(5.0, 8.0)
				};
				Vector3 posImpAr = origen + direccion * distAr;
				if (armaSlotAudio == 7)
				{
					// Explosión de munición pesada 12.7mm HE en AR (bola de fuego + humo + chispas + sacudida leve)
					CrearPuffVfx(posImpAr, Vector3.Up * 1.4f - direccion * 0.8f, 0.45f, 2.35f, 0.30f, new Color(1.0f, 0.56f, 0.12f, 0.94f), true);
					CrearPuffVfx(posImpAr, Vector3.Up * 2.2f - direccion * 0.6f, 0.35f, 1.85f, 0.46f, new Color(0.28f, 0.25f, 0.22f, 0.72f), false);
					_jugador.AplicarSacudida(0.055f);
					_audio?.ReproducirImpactoArArma(7, 0.045f);
				}
				else if (armaSlotAudio == 3)
				{
					CrearPuffVfx(posImpAr, Vector3.Up * 1.2f - direccion * 1.2f, 0.36f, 1.70f, 0.26f, new Color(1.0f, 0.82f, 0.28f, 0.94f), true);
					CrearPuffVfx(posImpAr, Vector3.Up * 1.6f, 0.28f, 1.25f, 0.40f, new Color(0.75f, 0.72f, 0.68f, 0.65f), false);
					_jugador.AplicarSacudida(0.04f);
					_audio?.ReproducirImpactoArArma(3, 0.035f);
				}
				else
				{
					CrearPuffVfx(posImpAr, -direccion * 1.4f + Vector3.Up * 0.6f, 0.14f, 0.62f, 0.20f, new Color(1.0f, 0.86f, 0.38f, 0.92f), true);
					CrearPuffVfx(posImpAr, Vector3.Up * 0.8f, 0.12f, 0.46f, 0.30f, new Color(0.82f, 0.80f, 0.76f, 0.55f), false);
					_audio?.ReproducirImpactoArArma(armaSlotAudio, 0.03f);
				}
			}
			return;
		}
		if (_jugador != null && _jugador.EnModoAr && !silenciarAudio && (armaSlotAudio == 7 || armaSlotAudio == 3))
		{
			if (armaSlotAudio == 7)
			{
				CrearPuffVfx(puntoFin, Vector3.Up * 1.5f, 0.42f, 2.20f, 0.28f, new Color(1.0f, 0.54f, 0.12f, 0.94f), true);
			}
			_audio?.ReproducirImpactoArArma(armaSlotAudio, 0.0f);
		}

		Vector3 hitPos = puntoFin;
		Vector3 hitNormal = hit["normal"].AsVector3();
		Node col = hit["collider"].Obj as Node;
		float distImpacto = origen.DistanceTo(hitPos);
		float falloffDist = CalcularCaidaBalistica(armaSlotAudio, distImpacto, alcance);
		float danoEff = dano * falloffDist;
		float danoEstructural = ObtenerDanoEstructuralBaseArma(armaSlotAudio, dano) * falloffDist;
		float factorEst = danoEff / 28.0f;

		// Impacto sobre otro jugador conectado en sala multijugador
		if (col is JugadorRemoto remoto && !remoto.EstaMuerto)
		{
			CrearPuffVfx(hitPos, hitNormal * 1.5f + Vector3.Up * 0.5f, 0.18f, 0.55f, 0.25f, new Color(0.95f, 0.18f, 0.14f, 0.85f), true);
			_audio?.ReproducirImpacto();
			RedMultijugador.Instancia?.NotificarDanoAPeer(remoto.PeerId, danoEff * 0.92f);
			_jugador?.MostrarConfirmacionImpacto(false);
			return;
		}

		// Impacto directo sobre tanque (fusiles ligeros dañan ópticas/partes expuestas; .50cal/DShK/Minigun dañan blindaje, orugas y motor)
		if (col is TanqueT72 tanq)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.2f, esPesado ? 0.30f : 0.16f, 0.58f, 0.24f, new Color(1.0f, 0.85f, 0.35f, 0.92f), true);
			_audio?.ReproducirImpacto();
			tanq.RecibirImpactoTactico(hitPos, direccion, TanqueT72.TipoImpactoAntitanque.BalaFusil, 1.0f, danoEff, esPesado);
			CrearMarcaBala(hitPos, hitNormal, direccion, tanq, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(tanq.Destruido);
			return;
		}

		// Impacto directo sobre Moto Urbana (daño físico realista según calibre y zona de impacto; cero explosión instantánea por balas)
		if (col is MotoUrbana motoHit)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.4f + Vector3.Up * 0.7f, esPesado ? 0.28f : 0.16f, 0.58f, 0.24f, new Color(1.0f, 0.84f, 0.28f, 0.94f), true);
			_audio?.ReproducirImpacto();
			var tipoM = (armaSlotAudio == 3 || armaSlotAudio == 7 || armaSlotAudio == 4)
				? MotoUrbana.TipoDanoMoto.BalaPesada
				: ((armaSlotAudio == 1 || armaSlotAudio == 16) ? MotoUrbana.TipoDanoMoto.BalaCalibreMedio : MotoUrbana.TipoDanoMoto.BalaLigera);
			float danoMoto = ObtenerDanoVehiculoArma(armaSlotAudio, danoEff) * falloffDist;
			bool dest = motoHit.RecibirDano(danoMoto, hitPos, direccion * (esPesado ? 10.0f : 4.0f), tipoM, desdeRed: false, origenAtacante: origen);
			CrearMarcaBala(hitPos, hitNormal, direccion, motoHit, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(dest);
			return;
		}

		// Impacto directo sobre Vehículo Urbano real (autos de calle/tráfico/cocheras y Autobús SECTOR ZERO)
		if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano vehHit)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.3f + Vector3.Up * 0.8f, esPesado ? 0.28f : 0.18f, 0.62f, 0.26f, new Color(1.0f, 0.78f, 0.24f, 0.92f), true);
			_audio?.ReproducirImpacto();
			var tipoV = (armaSlotAudio == 3 || armaSlotAudio == 7 || armaSlotAudio == 4 || armaSlotAudio == 1) ? VehiculoUrbano.TipoDanoVehiculo.BalaPesada : VehiculoUrbano.TipoDanoVehiculo.BalaLigera;
			float danoVeh = ObtenerDanoVehiculoArma(armaSlotAudio, danoEff) * falloffDist;
			bool dest = vehHit.RecibirDano(danoVeh, hitPos, direccion * (esPesado ? 14.0f : 5.0f), tipoV, this);
			if (!vehHit.Desintegrado) CrearMarcaBala(hitPos, hitNormal, direccion, vehHit, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(dest);
			return;
		}

		// Impacto directo sobre vehículo de misión (Minivan / SUV fugitivo)
		if (col != null && col.HasMeta("mision_vehiculo_nombre") && _mundo?.DirectorMision != null &&
			_mundo.DirectorMision.NotificarImpactoBalaVehiculo(col, hitPos, danoEff))
		{
			_audio?.ReproducirImpacto();
			CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(false);
			return;
		}

		// Impacto sobre escombro rompible de rescate en Misión 03 Apocalipsis
		if (col is MisionApocalipsisDirector.EscombroRescateApocalipsis escApo)
		{
			bool roto = escApo.RecibirGolpe(danoEff);
			_jugador?.MostrarConfirmacionImpacto(roto);
			return;
		}

		// Impacto directo sobre generadores de escudo / cajas de suministro de Operación Perímetro Real AR
		if (col is OperacionPerimetroAr.GeneradorEscudoAr genAr)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			bool destGen = genAr.RecibirDano(danoEff, hitPos);
			_jugador?.MostrarConfirmacionImpacto(destGen);
			return;
		}
		if (col is OperacionPerimetroAr.CajaSuministroAr cajaAr)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			cajaAr.Abrir(hitPos);
			_jugador?.MostrarConfirmacionImpacto(true);
			return;
		}

		// Impacto directo sobre tanque de gasolina explosivo en COLISIÓN AR
		if (col != null && col.HasMeta("colision_gas_tank_id") && _mundo?.ModoAr?.ColisionAr != null)
		{
			int tid = (int)col.GetMeta("colision_gas_tank_id");
			_mundo.ModoAr.ColisionAr.NotificarImpactoTanqueGas(tid, hitPos, porFuegoOChispa: false);
			_audio?.ReproducirImpacto();
			_jugador?.MostrarConfirmacionImpacto(true);
			return;
		}

		// Impacto directo sobre NPC de la estampida AR "COLISIÓN"
		if (col is ColisionArNpc npcColision)
		{
			bool murioCol = npcColision.RecibirDano(danoEff, hitPos, direccion, esSierra: false);
			_audio?.ReproducirImpacto();
			_jugador?.MostrarConfirmacionImpacto(murioCol);
			return;
		}

		// Impacto directo sobre soldado enemigo o enemigo procedural AR (drones, torretas, orbes)
		if (col is EnemigoArProcedural eneAr)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			CrearPuffVfx(hitPos, hitNormal * 2.0f + Vector3.Up * 0.4f, 0.16f, 0.52f, 0.22f, new Color(1.0f, 0.85f, 0.28f, 0.94f), true);
			bool murioAr = eneAr.RecibirDano(danoEff, hitPos, direccion * (4.5f * factorEst), esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murioAr);
			return;
		}
		if (col is EnemigoIA enemigo)
		{
			CrearPuffVfx(hitPos, hitNormal * 1.5f + Vector3.Up * 0.5f, 0.18f, 0.55f, 0.25f, new Color(0.95f, 0.18f, 0.14f, 0.85f), true);
			bool murio = enemigo.RecibirDano(danoEff, hitPos, direccion * (4.0f * factorEst), esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
			return;
		}

		else if (col is CivilPanico civil && !civil.Muerto)
		{
			CrearPuffVfx(hitPos, hitNormal * 1.5f + Vector3.Up * 0.5f, 0.18f, 0.52f, 0.24f, new Color(0.95f, 0.16f, 0.12f, 0.88f), true);
			_audio?.ReproducirImpacto();
			bool murio = civil.RecibirDano(danoEff, hitPos, direccion * (4.2f * factorEst), esExplosion: false, deJugador: true);
			_jugador?.MostrarConfirmacionImpacto(murio);
			return;
		}

		// Impacto sobre personal, vigilantes o clientes de Minas Grill
		if (col is MinasGrillNpc mgNpc && !mgNpc.Muerto)
		{
			CrearPuffVfx(hitPos, hitNormal * 1.5f + Vector3.Up * 0.5f, 0.18f, 0.52f, 0.24f, new Color(0.95f, 0.16f, 0.12f, 0.88f), true);
			_audio?.ReproducirImpacto();
			bool murio = mgNpc.RecibirDano(danoEff, hitPos, direccion * (4.2f * factorEst), esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
			return;
		}

		// Impacto sobre NPCs de Panadería, Carpintería y locales interactivos
		if (col is NpcHitoInteractivo npcHito && !npcHito.Muerto)
		{
			CrearPuffVfx(hitPos, hitNormal * 1.5f + Vector3.Up * 0.5f, 0.18f, 0.52f, 0.24f, new Color(0.95f, 0.16f, 0.12f, 0.88f), true);
			_audio?.ReproducirImpacto();
			bool murio = npcHito.RecibirDano(danoEff, hitPos, direccion * (4.2f * factorEst), esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
			return;
		}

		// Impacto sobre carro parqueado (balas perforan/inutilizan sin explosión de Hollywood; AP/API .50/12.7 baja prob. de incendio lento)
		if (col != null && col.HasMeta("is_carros_ambient") && _mundo?.Ambientacion != null)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.08f, hitNormal * 2.2f + Vector3.Up * 1.1f,
				0.20f, 0.72f, 0.30f, new Color(1.0f, 0.65f, 0.18f, 0.90f), true);
			_audio?.ReproducirImpacto();
			CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			float danoCarAmb = ObtenerDanoVehiculoArma(armaSlotAudio, danoEff) * falloffDist;
			bool esIncend = armaSlotAudio == 3 || armaSlotAudio == 7 || armaSlotAudio == 4;
			if (_mundo.Ambientacion.DanarCarroEnPunto(hitPos, danoCarAmb, this, esBala: true, permiteIgnicionIncendiaria: esIncend))
			{
				_jugador?.MostrarConfirmacionImpacto(false);
			}
			return;
		}

		// Impacto sobre árbol (daño calibrado por calibre vs grosor real Escala² del tronco!)
		if (col != null && col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			float danoArbol = ObtenerDanoArbolArma(armaSlotAudio, danoEff) * falloffDist;
			bool cayo = _mundo.Ambientacion.DanarArbolEnPunto(hitPos, danoArbol, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMadera: true);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre poste de alumbrado (calibrado por calibre vs poste acero/concreto 120 HP!)
		if (col != null && col.HasMeta("is_postes_ambient") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			float danoPoste = ObtenerDanoPosteArma(armaSlotAudio, danoEff) * falloffDist;
			bool cayo = _mundo.Ambientacion.DanarPosteEnPunto(hitPos, danoPoste, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre tramo de reja perimetral destructible (Parque Santos Michelena)
		if (col != null && col.HasMeta("is_reja_parque") && _mundo?.ParqueSantos != null)
		{
			_audio?.ReproducirImpacto();
			bool cayo = _mundo.ParqueSantos.DanarRejaPorCollider(col, 26.0f * factorEst, direccion, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre módulos destructibles de los estadios (José Pérez Colmenares / Olímpico Hermanos Ghersi Páez)
		if (col != null && col.HasMeta("is_estadio_destructible") && _mundo?.Estadios != null)
		{
			_audio?.ReproducirImpacto();
			bool cayo = _mundo.Estadios.DanarModuloPorCollider(col, 28.0f * factorEst, direccion * 10.0f, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre sombrilla/quiosco, farola/poste o banca del Parque Santos Michelena
		if (col != null && col.HasMeta("is_mobiliario_parque") && _mundo?.ParqueSantos != null)
		{
			_audio?.ReproducirImpacto();
			bool cayo = _mundo.ParqueSantos.DanarMobiliarioPorCollider(col, 28.0f * factorEst, direccion * 10.0f, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre semáforo vial (cruces #15 y #29)
		if (col != null && col.HasMeta("is_semaforos_ambient") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			float danoSem = ObtenerDanoPosteArma(armaSlotAudio, danoEff) * falloffDist;
			bool cayo = _mundo.Ambientacion.DanarSemaforoEnPunto(hitPos, danoSem, this);
			if (!cayo) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(cayo);
			return;
		}

		// Impacto sobre surtidor de Bomba de Gasolina (E/S La Coromoto #29)
		if (col != null && col.HasMeta("is_surtidor_gasolina") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			if (_mundo.Ambientacion.DanarSurtidorEnPunto(hitPos, 24.0f * factorEst, this))
			{
				_jugador?.MostrarConfirmacionImpacto(false);
			}
			return;
		}

		// Impacto sobre tanque de agua en azotea (estático MultiMesh)
		if (col != null && col.HasMeta("is_tanques_techo_ambient") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			bool rompio = _mundo.Ambientacion.DanarTanqueTechoEnPunto(hitPos, 18.0f * factorEst, direccion, this);
			if (!rompio) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(rompio);
			return;
		}

		// Impacto sobre caseta técnica en azotea (estática MultiMesh)
		if (col != null && col.HasMeta("is_casetas_techo_ambient") && _mundo?.Ambientacion != null)
		{
			_audio?.ReproducirImpacto();
			bool rompio = _mundo.Ambientacion.DanarCasetaTechoEnPunto(hitPos, 18.0f * factorEst, direccion, this);
			if (!rompio) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio);
			_jugador?.MostrarConfirmacionImpacto(rompio);
			return;
		}

		// Impacto sobre tanque de agua físico que cayó por gravedad
		if (col != null && col.HasMeta("tanque_agua_dinamico_id"))
		{
			int tid = (int)col.GetMeta("tanque_agua_dinamico_id");
			_audio?.ReproducirImpacto();
			bool rompio = DanarTanqueAguaDinamico(tid, 18.0f * factorEst, hitPos, direccion);
			if (!rompio) CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio, esMetal: true);
			_jugador?.MostrarConfirmacionImpacto(rompio);
			return;
		}

		// --- Interiores: puertas, vidrios de ventana y corotos reactivos ---
		var puertaHit = PuertaInteractiva.ResolverDesdeCollider(col);
		if (puertaHit != null)
		{
			bool esMaderaP = puertaHit.Tipo == TipoPuertaInteractiva.PuertaInteriorMadera;
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 1.4f + Vector3.Up * 0.5f, 0.14f, 0.55f, 0.28f,
				esMaderaP ? new Color(0.74f, 0.56f, 0.34f, 0.85f) : new Color(1.0f, 0.85f, 0.45f, 0.85f), !esMaderaP);
			_audio?.ReproducirImpacto();
			bool arranco = puertaHit.RecibirDano(18.0f * factorEst, hitPos, direccion * 6.0f, this);
			if (!arranco) CrearMarcaBala(hitPos, hitNormal, direccion, puertaHit, armaSlotAudio, esMetal: !esMaderaP, esMadera: esMaderaP);
			_jugador?.MostrarConfirmacionImpacto(arranco);
			return;
		}
		if (col is VidrioRompible vidrioHit)
		{
			bool rompio = vidrioHit.RecibirDano(10.0f * factorEst, hitPos, direccion, this);
			_jugador?.MostrarConfirmacionImpacto(rompio);
			return;
		}
		if (col is CorotoReactivo corotoHit)
		{
			_audio?.ReproducirImpacto();
			bool esMetalC = corotoHit.Tipo == TipoCoroto.BombonaGas || corotoHit.Tipo == TipoCoroto.Cocina || corotoHit.Tipo == TipoCoroto.Electrodomestico;
			bool destruyo = corotoHit.RecibirImpacto(18.0f * factorEst, hitPos, direccion, this);
			if (!destruyo) CrearMarcaBala(hitPos, hitNormal, direccion, corotoHit, armaSlotAudio, esMetal: esMetalC, esMadera: !esMetalC);
			_jugador?.MostrarConfirmacionImpacto(destruyo);
			return;
		}

		CrearPuffVfx(hitPos + hitNormal * 0.08f, hitNormal * 1.4f + Vector3.Up * 0.8f,
			esPesado ? 0.28f : 0.18f, esPesado ? 0.95f : 0.65f, 0.35f, new Color(0.76f, 0.68f, 0.58f, 0.75f), false);
		_audio?.ReproducirImpacto();

		if (col is PiezaEstructural piezaDirecta)
		{
			piezaDirecta.RecibirDano(danoEstructural, hitPos, direccion * (4.5f * factorEst), this, true);
			if (!piezaDirecta.Destruida) CrearMarcaBala(hitPos, hitNormal, direccion, piezaDirecta, armaSlotAudio);
			_jugador?.MostrarConfirmacionImpacto(piezaDirecta.Destruida);
			return;
		}

		// Si pegó a un edificio intacto dentro de un chunk estático, lo convertimos en destructible al instante
		if (col != null && (col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id")) && _mundo != null)
		{
			var edDest = col.HasMeta("interior_building_id")
				? _mundo.ConvertirADestructiblePorId((int)col.GetMeta("interior_building_id"))
				: _mundo.ConvertirADestructibleEnPunto(hitPos, hitNormal);
			if (edDest != null)
			{
				PiezaEstructural masCercana = BuscarPiezaMasCercana(edDest, hitPos, 3.5f);
				if (masCercana != null)
				{
					masCercana.RecibirDano(danoEstructural, hitPos, direccion * (4.5f * factorEst), this, true);
					if (!masCercana.Destruida) CrearMarcaBala(hitPos, hitNormal, direccion, masCercana, armaSlotAudio);
					_jugador?.MostrarConfirmacionImpacto(masCercana.Destruida);
					return;
				}
			}
			CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio);
			return;
		}

		// Asfalto, acera, suelo o cualquier otra superficie sólida: dejar agujero realista por calibre
		CrearMarcaBala(hitPos, hitNormal, direccion, col, armaSlotAudio);

		// Si impactó un escombro/fragmento (en el aire o en el suelo), re-impactar o estallar!
		if (col is RigidBody3D rb)
		{
			if (ProcesarImpactoEnEscombro(rb, hitPos, direccion, esCorte: false, esPesado: factorEst >= 1.5f, esDisparo: true, out bool fueAereo, out _))
			{
				if (fueAereo) _jugador?.NotificarAcrobaciaEscombroAereo("🎯 TIRO AÉREO", 10);
			}
			else
			{
				rb.Freeze = false;
				rb.ApplyImpulse(direccion * (8.0f * factorEst), hitPos - rb.GlobalPosition);
			}
		}
	}

	public void ProcesarLlamarada(Vector3 origen, Vector3 direccion, Rid excluirJugador, Vector3? origenVisual = null, Vector3? posAudioRemoto = null, int nivelDemencia = 0, float factorDemencia = 0.0f, float potencia = 1.0f)
	{
		_combate?.DesatarCaos("lanzallamas del jugador");
		_audio?.NotificarLlamaradaActiva(posAudioRemoto);
		Vector3 ini = origenVisual ?? (origen + direccion * 0.85f - Vector3.Up * 0.12f);

		float alcanceLlama = 14.5f;
		if (nivelDemencia >= 1)
		{
			float escPot = Mathf.Clamp(potencia, 0.35f, 1.0f);
			alcanceLlama = (nivelDemencia switch { 4 => 27.0f, 3 => 23.0f, 2 => 19.5f, _ => 16.0f }) * Mathf.Lerp(0.68f, 1.0f, escPot);
			float velMult = Mathf.Lerp(1.05f, 1.85f, factorDemencia) * Mathf.Lerp(0.70f, 1.0f, escPot);
			float tamMult = Mathf.Lerp(1.0f, 1.72f, factorDemencia) * Mathf.Lerp(0.72f, 1.0f, escPot);
			float tHue = (Time.GetTicksMsec() * 0.0018f) % 1.0f;

			Color colNucleo, colMedio, colHalo;
			if (nivelDemencia >= 4)
			{
				// MK-4 DEMENCIA TOTAL: plasma arcoíris/ultravioleta-cian-blanco psicodélico gigante!
				colNucleo = Color.FromHsv(tHue, 0.55f, 1.0f); colNucleo.A = 0.98f;
				colMedio = Color.FromHsv((tHue + 0.32f) % 1.0f, 0.96f, 1.0f); colMedio.A = 0.94f;
				colHalo = Color.FromHsv((tHue + 0.66f) % 1.0f, 0.98f, 1.0f); colHalo.A = 0.88f;
			}
			else if (nivelDemencia == 3)
			{
				// MK-3 INFERNO: magenta neón + plasma cian eléctrico + oro ardiente!
				colNucleo = new Color(0.20f, 0.98f, 1.00f, 0.96f);
				colMedio = new Color(0.98f, 0.16f, 1.00f, 0.92f);
				colHalo = new Color(1.00f, 0.82f, 0.14f, 0.86f);
			}
			else if (nivelDemencia == 2)
			{
				// MK-2 OVERDRIVE: núcleo azul-cian de plasma + aura fuego dorado intenso!
				colNucleo = new Color(0.24f, 0.90f, 1.00f, 0.95f);
				colMedio = new Color(1.00f, 0.64f, 0.10f, 0.90f);
				colHalo = new Color(1.00f, 0.24f, 0.08f, 0.84f);
			}
			else
			{
				colNucleo = new Color(1.00f, 0.72f, 0.16f, 0.94f);
				colMedio = new Color(1.00f, 0.42f, 0.06f, 0.88f);
				colHalo = new Color(0.95f, 0.18f, 0.04f, 0.80f);
			}

			CrearPuffVfx(ini, direccion * (16.0f * velMult) + Vector3.Up * 1.4f, 0.26f * tamMult, 1.15f * tamMult, 0.42f, colNucleo, true);
			CrearPuffVfx(ini + direccion * (2.6f * tamMult), direccion * (14.5f * velMult) + Vector3.Up * 2.1f, 0.38f * tamMult, 1.55f * tamMult, 0.50f, colMedio, true);
			if (nivelDemencia >= 2)
			{
				Vector3 spreadV = new Vector3((float)GD.RandRange(-2.6, 2.6), (float)GD.RandRange(1.2, 3.6), (float)GD.RandRange(-2.6, 2.6));
				CrearPuffVfx(ini + direccion * (5.2f * tamMult), direccion * (13.0f * velMult) + spreadV, 0.44f * tamMult, 1.85f * tamMult, 0.56f, colHalo, true);
			}
		}
		else
		{
			CrearPuffVfx(ini, direccion * 14.0f + Vector3.Up * 1.4f, 0.24f, 1.05f, 0.36f, new Color(1.0f, 0.54f, 0.10f, 0.92f), true);
			CrearPuffVfx(ini + direccion * 2.2f, direccion * 11.0f + Vector3.Up * 2.2f, 0.36f, 1.35f, 0.44f, new Color(1.0f, 0.28f, 0.06f, 0.85f), true);
		}

		var spaceState = GetWorld3D().DirectSpaceState;
		var query = PhysicsRayQueryParameters3D.Create(origen, origen + direccion * alcanceLlama);
		query.Exclude = new Godot.Collections.Array<Rid> { excluirJugador };
		var hit = spaceState.IntersectRay(query);

		Vector3 focoCalor = origen + direccion * 7.5f;
		Node colDirecto = null;
		if (hit.Count > 0)
		{
			Vector3 hitPos = hit["position"].AsVector3();
			focoCalor = hitPos;
			Node col = hit["collider"].Obj as Node;
			colDirecto = col;
			CrearPuffVfx(hitPos, Vector3.Up * 2.4f, 0.34f, 1.25f, 0.42f, new Color(1.0f, 0.42f, 0.08f, 0.88f), true);
			RegistrarZonaFuego(hitPos, radio: 2.35f, duracion: 8.5f, intensidad: 1.05f, fuente: "llamas de lanzallamas");

			if (col != null && col.HasMeta("colision_gas_tank_id") && _mundo?.ModoAr?.ColisionAr != null)
			{
				_mundo.ModoAr.ColisionAr.NotificarImpactoTanqueGas((int)col.GetMeta("colision_gas_tank_id"), hitPos, porFuegoOChispa: true);
				_jugador?.MostrarConfirmacionImpacto(true);
			}
			else if (col is ColisionArNpc npcColLlama)
			{
				bool murioFuego = npcColLlama.RecibirFuego(28.0f, hitPos, direccion);
				_jugador?.MostrarConfirmacionImpacto(murioFuego);
			}
			else if (col is OperacionPerimetroAr.GeneradorEscudoAr genLlama)
			{
				_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
				bool destG = genLlama.RecibirDano(24.0f, hitPos);
				_jugador?.MostrarConfirmacionImpacto(destG);
			}
			else if (col is OperacionPerimetroAr.CajaSuministroAr cajaLlama)
			{
				_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
				cajaLlama.Abrir(hitPos);
				_jugador?.MostrarConfirmacionImpacto(true);
			}
			else if (col is EnemigoArProcedural eneArLlama)
			{
				_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
				bool murioAr = eneArLlama.RecibirDano(24.0f, hitPos, direccion * 2.2f, esExplosion: false);
				_jugador?.MostrarConfirmacionImpacto(murioAr);
			}
			else if (col is EnemigoIA enemigo)
			{
				bool murio = enemigo.RecibirDano(20.0f, hitPos, direccion * 2.0f, esExplosion: false);
				_jugador?.MostrarConfirmacionImpacto(murio);
			}
			else if (col is CivilPanico civilLlama && !civilLlama.Muerto)
			{
				bool murio = civilLlama.RecibirDano(24.0f, hitPos, direccion * 2.2f, esExplosion: false, deJugador: true);
				_jugador?.MostrarConfirmacionImpacto(murio);
			}
			else if (col is MinasGrillNpc mgLlama && !mgLlama.Muerto)
			{
				bool murio = mgLlama.RecibirDano(24.0f, hitPos, direccion * 2.2f, esExplosion: false);
				_jugador?.MostrarConfirmacionImpacto(murio);
			}
			else if (col is NpcHitoInteractivo npcHitoLlama && !npcHitoLlama.Muerto)
			{
				bool murio = npcHitoLlama.RecibirDano(24.0f, hitPos, direccion * 2.2f, esExplosion: false);
				_jugador?.MostrarConfirmacionImpacto(murio);
			}
			else if (col is JugadorRemoto remoto && !remoto.EstaMuerto)
			{
				RedMultijugador.Instancia?.NotificarDanoAPeer(remoto.PeerId, 16.0f);
				_jugador?.MostrarConfirmacionImpacto(false);
			}
			else if (col is MotoUrbana motoLlama)
			{
				bool dest = motoLlama.RecibirDano(24.0f, hitPos, direccion * 2.0f, MotoUrbana.TipoDanoMoto.Lanzallamas, desdeRed: false, origenAtacante: origen);
				_jugador?.MostrarConfirmacionImpacto(dest);
			}
			else if (col is TanqueT72 tanqLlama && !tanqLlama.Destruido)
			{
				tanqLlama.RecibirImpactoTactico(hitPos, direccion, TanqueT72.TipoImpactoAntitanque.BalaFusil, 1.0f, 34.0f, esPesado: true);
				_jugador?.MostrarConfirmacionImpacto(tanqLlama.Destruido);
			}
			else if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano vehLlama)
			{
				bool dest = vehLlama.RecibirDano(28.0f, hitPos, direccion * 2.5f, VehiculoUrbano.TipoDanoVehiculo.Lanzallamas, this);
				_jugador?.MostrarConfirmacionImpacto(dest);
			}
			else if (col is CorotoReactivo corotoLlama && !corotoLlama.Destruido)
			{
				bool dest = corotoLlama.RecibirFuego(28.0f, hitPos, direccion, this);
				_jugador?.MostrarConfirmacionImpacto(dest);
			}
			else if (col != null && col.HasMeta("is_carros_ambient") && _mundo?.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarCarroEnPunto(hitPos, 24.0f, this);
			}
			else if (col != null && col.HasMeta("is_surtidor_gasolina") && _mundo?.Ambientacion != null)
			{
				_mundo.Ambientacion.DanarSurtidorEnPunto(hitPos, 32.0f, this);
			}
			else if (col != null && col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
			{
				bool derribado = _mundo.Ambientacion.IncendiarArbolEnPunto(hitPos, 16.0f, this);
				_jugador?.MostrarConfirmacionImpacto(derribado);
			}
		}

		// Ignición térmica de área alrededor del chorro / impacto: garantiza detonar bombonas de gas e incendiar árboles al rociar cerca
		if (_shapeCalorLlamarada != null)
		{
			var qCalor = new PhysicsShapeQueryParameters3D
			{
				Shape = _shapeCalorLlamarada,
				Transform = new Transform3D(Basis.Identity, focoCalor),
				Exclude = new Godot.Collections.Array<Rid> { excluirJugador }
			};
			var cercanos = spaceState.IntersectShape(qCalor, 16);
			bool arbolYaPrendido = colDirecto != null && colDirecto.HasMeta("is_arboles_ambient");
			foreach (var item in cercanos)
			{
				if (!item.TryGetValue("collider", out var cVar)) continue;
				Node n = cVar.Obj as Node;
				if (n == null || n == colDirecto) continue;
				if (n is CorotoReactivo corotoCerca && !corotoCerca.Destruido)
				{
					bool dest = corotoCerca.RecibirFuego(18.0f, corotoCerca.GlobalPosition, direccion, this);
					if (dest) _jugador?.MostrarConfirmacionImpacto(true);
				}
				else if (n is MotoUrbana motoCerca && !motoCerca.Destruida)
				{
					bool dest = motoCerca.RecibirDano(16.0f, motoCerca.GlobalPosition + Vector3.Up * 0.4f, direccion * 1.5f, MotoUrbana.TipoDanoMoto.Lanzallamas, desdeRed: false, origenAtacante: origen);
					if (dest) _jugador?.MostrarConfirmacionImpacto(true);
				}
				else if (VehiculoUrbano.ResolverDesdeCollider(n, out _, out _) is VehiculoUrbano vehCerca && !vehCerca.Destruido)
				{
					bool dest = vehCerca.RecibirDano(18.0f, focoCalor, direccion * 1.5f, VehiculoUrbano.TipoDanoVehiculo.Lanzallamas, this);
					if (dest) _jugador?.MostrarConfirmacionImpacto(true);
				}
				else if (!arbolYaPrendido && n.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
				{
					arbolYaPrendido = true;
					_mundo.Ambientacion.IncendiarArbolEnPunto(focoCalor, 10.0f, this, 3.6f);
				}
				else if (n.HasMeta("is_surtidor_gasolina") && _mundo?.Ambientacion != null)
				{
					_mundo.Ambientacion.DanarSurtidorEnPunto(focoCalor, 18.0f, this);
				}
			}
			if (!arbolYaPrendido && _mundo?.Ambientacion != null)
			{
				_mundo.Ambientacion.IncendiarArbolEnPunto(focoCalor, 10.0f, this, 3.2f);
			}
		}
	}

	public void ProcesarCorteMotosierra(Vector3 origen, Vector3 direccion, Rid excluirJugador, Vector3? origenVisual = null, Vector3? posAudioRemoto = null)
	{
		_combate?.DesatarCaos("motosierra del jugador");
		var spaceState = GetWorld3D().DirectSpaceState;
		var query = PhysicsRayQueryParameters3D.Create(origen, origen + direccion * 3.5f);
		query.Exclude = new Godot.Collections.Array<Rid> { excluirJugador };
		var hit = spaceState.IntersectRay(query);
		if (hit.Count == 0)
		{
			if (_jugador != null && _jugador.EnModoAr)
			{
				Vector3 punta = origen + direccion * 1.65f;
				CrearPuffVfx(punta, (-direccion + Vector3.Up * 0.8f).Normalized() * 2.2f, 0.14f, 0.55f, 0.22f, new Color(1.0f, 0.72f, 0.18f, 0.92f), true);
				_audio?.ReproducirImpactoArArma(6, 0.0f);
			}
			return;
		}
		_audio?.NotificarCorteMotosierra(posAudioRemoto);

		Vector3 hitPos = hit["position"].AsVector3();
		Vector3 hitNormal = hit["normal"].AsVector3();
		Node col = hit["collider"].Obj as Node;

		if (col != null && col.HasMeta("colision_gas_tank_id") && _mundo?.ModoAr?.ColisionAr != null)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 3.8f + Vector3.Up * 1.8f, 0.22f, 0.78f, 0.28f, new Color(1.0f, 0.86f, 0.20f, 0.96f), true);
			_audio?.ReproducirImpacto();
			_mundo.ModoAr.ColisionAr.NotificarImpactoTanqueGas((int)col.GetMeta("colision_gas_tank_id"), hitPos, porFuegoOChispa: true);
			_jugador?.MostrarConfirmacionImpacto(true);
		}
		else if (col is MisionApocalipsisDirector.EscombroRescateApocalipsis escApoSierra)
		{
			_audio?.ReproducirImpacto();
			bool roto = escApoSierra.RecibirGolpe(55.0f);
			_jugador?.MostrarConfirmacionImpacto(roto);
		}
		else if (col is OperacionPerimetroAr.GeneradorEscudoAr genSierra)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			_audio?.ReproducirImpacto();
			bool destG = genSierra.RecibirDano(54.0f, hitPos);
			_jugador?.MostrarConfirmacionImpacto(destG);
		}
		else if (col is OperacionPerimetroAr.CajaSuministroAr cajaSierra)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			cajaSierra.Abrir(hitPos);
			_jugador?.MostrarConfirmacionImpacto(true);
		}
		else if (col is ColisionArNpc npcColSierra)
		{
			_audio?.ReproducirImpacto();
			bool murioColS = npcColSierra.RecibirDano(62.0f, hitPos, direccion, esSierra: true);
			_jugador?.MostrarConfirmacionImpacto(murioColS);
		}
		else if (col is EnemigoArProcedural eneArSierra)
		{
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 3.0f + Vector3.Up * 1.1f, 0.18f, 0.60f, 0.24f, new Color(1.0f, 0.84f, 0.25f, 0.95f), true);
			_audio?.ReproducirImpacto();
			bool murioAr = eneArSierra.RecibirDano(54.0f, hitPos, direccion * 6.5f, esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murioAr);
		}
		else if (col is EnemigoIA enemigo)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.8f + Vector3.Up * 1.1f, 0.16f, 0.58f, 0.24f, new Color(0.78f, 0.08f, 0.06f, 0.92f), false);
			_audio?.ReproducirImpacto();
			bool murio = enemigo.RecibirDano(46.0f, hitPos, direccion * 6.0f, esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
		}
		else if (col is CivilPanico civilSierra && !civilSierra.Muerto)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.8f + Vector3.Up * 1.1f, 0.16f, 0.58f, 0.24f, new Color(0.78f, 0.08f, 0.06f, 0.92f), false);
			_audio?.ReproducirImpacto();
			bool murio = civilSierra.RecibirDano(52.0f, hitPos, direccion * 6.0f, esExplosion: false, deJugador: true);
			_jugador?.MostrarConfirmacionImpacto(murio);
		}
		else if (col is MinasGrillNpc mgSierra && !mgSierra.Muerto)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.8f + Vector3.Up * 1.1f, 0.16f, 0.58f, 0.24f, new Color(0.78f, 0.08f, 0.06f, 0.92f), false);
			_audio?.ReproducirImpacto();
			bool murio = mgSierra.RecibirDano(52.0f, hitPos, direccion * 6.0f, esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
		}
		else if (col is NpcHitoInteractivo npcHitoSierra && !npcHitoSierra.Muerto)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.8f + Vector3.Up * 1.1f, 0.16f, 0.58f, 0.24f, new Color(0.78f, 0.08f, 0.06f, 0.92f), false);
			_audio?.ReproducirImpacto();
			bool murio = npcHitoSierra.RecibirDano(52.0f, hitPos, direccion * 6.0f, esExplosion: false);
			_jugador?.MostrarConfirmacionImpacto(murio);
		}
		else if (col is JugadorRemoto remoto && !remoto.EstaMuerto)
		{
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.8f + Vector3.Up * 1.1f, 0.16f, 0.58f, 0.24f, new Color(0.78f, 0.08f, 0.06f, 0.92f), false);
			_audio?.ReproducirImpacto();
			RedMultijugador.Instancia?.NotificarDanoAPeer(remoto.PeerId, 38.0f);
			_jugador?.MostrarConfirmacionImpacto(false);
		}
		else if (col is MotoUrbana motoSierra)
		{
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			bool dest = motoSierra.RecibirDano(34.0f, hitPos, direccion * 5.0f, MotoUrbana.TipoDanoMoto.Motosierra, desdeRed: false, origenAtacante: origen);
			CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
			_jugador?.MostrarConfirmacionImpacto(dest);
		}
		else if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano vehSierra)
		{
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			bool dest = vehSierra.RecibirDano(38.0f, hitPos, direccion * 5.0f, VehiculoUrbano.TipoDanoVehiculo.Motosierra, this);
			if (!vehSierra.Desintegrado) CrearMarcaMotosierra(hitPos, hitNormal, direccion, vehSierra);
			_jugador?.MostrarConfirmacionImpacto(dest);
		}
		else if (col is VidrioRompible vidrio && !vidrio.Roto)
		{
			vidrio.Romper(hitPos, direccion, this);
			_jugador?.MostrarConfirmacionImpacto(true);
		}
		else if (PuertaInteractiva.ResolverDesdeCollider(col) is PuertaInteractiva puerta)
		{
			bool esPuertaMadera = puerta.Tipo == TipoPuertaInteractiva.PuertaInteriorMadera;
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: !esPuertaMadera);
			if (esPuertaMadera) _audio?.ReproducirImpacto();
			else _audio?.ReproducirChispaElectrica(hitPos);
			bool dest = esPuertaMadera && puerta.RecibirDano(32.0f, hitPos, direccion * 5.0f, this);
			if (!dest) CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
			_jugador?.MostrarConfirmacionImpacto(dest);
		}
		else if (col is TanqueT72 tanqSierra)
		{
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			tanqSierra.RecibirImpactoTactico(hitPos, direccion, TanqueT72.TipoImpactoAntitanque.BalaFusil, 1.0f, 22.0f, esPesado: true);
			CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
			_jugador?.MostrarConfirmacionImpacto(tanqSierra.Destruido);
		}
		else if (col is PiezaEstructural || (col != null && (col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id"))))
		{
			// Motosierra NO derriba paredes de concreto/bloque ni blindaje pesado: rebota con chispas y marca incandescente (o_s_s_vr)
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
		}
		else if (col != null && col.HasMeta("is_carros_ambient") && _mundo?.Ambientacion != null)
		{
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			bool dest = _mundo.Ambientacion.DanarCarroEnPunto(hitPos, 35.0f, this);
			if (!dest) CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
		}
		else if (col != null && col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
		{
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: false);
			_audio?.ReproducirImpacto();
			bool dest = _mundo.Ambientacion.DanarArbolEnPunto(hitPos, 35.0f, this);
			if (!dest) CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
		}
		else if (col is CorotoReactivo coroto && !coroto.Destruido)
		{
			bool esAcero = coroto.Tipo == TipoCoroto.BombonaGas || coroto.Tipo == TipoCoroto.Cocina || coroto.Tipo == TipoCoroto.Electrodomestico;
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: esAcero);
			if (esAcero) _audio?.ReproducirChispaElectrica(hitPos);
			else _audio?.ReproducirImpacto();
			bool dest = coroto.RecibirImpacto(40.0f, hitPos, direccion, this);
			if (!dest) CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
			_jugador?.MostrarConfirmacionImpacto(dest);
		}
		else if (col is RigidBody3D rbSierra && rbSierra.HasMeta("es_escombro_interactivo"))
		{
			if (ProcesarImpactoEnEscombro(rbSierra, hitPos, direccion, esCorte: true, esPesado: true, esDisparo: false, out bool fueAereo, out bool partido))
			{
				if (fueAereo) _jugador?.NotificarAcrobaciaEscombroAereo(partido ? "✂ CORTE AÉREO SIERRA" : "✂ PULVERIZADO AÉREO", partido ? 15 : 10);
				_jugador?.MostrarConfirmacionImpacto(true);
			}
		}
		else
		{
			// Asfalto, acera, poste, concreto o suelo: chispas + marca incandescente de sierra sin daño estructural
			CrearChispasMotosierra(hitPos, hitNormal, esSuperficieDura: true);
			_audio?.ReproducirChispaElectrica(hitPos);
			CrearMarcaMotosierra(hitPos, hitNormal, direccion, col);
		}
	}

	private void CrearMarcaMelee(Vector3 hitPos, Vector3 hitNormal, Vector3 dirAtaque, Node col, bool esPalanca, int comboIdx)
	{
		if (_mallaMarcaMelee == null) return;
		ProyectarSobreMallaVisual(hitPos, hitNormal, dirAtaque, col, out Vector3 posProy, out Vector3 n, out Node3D padreVeh);
		Vector3 fwd = dirAtaque.LengthSquared() > 0.001f ? dirAtaque.Normalized() : Vector3.Forward;

		Vector3 camRight = fwd.Cross(Vector3.Up);
		if (camRight.LengthSquared() < 0.001f) camRight = Vector3.Right;
		camRight = camRight.Normalized();
		Vector3 camUp = camRight.Cross(fwd).Normalized();

		Vector3 bladePlaneVec;
		if (esPalanca)
		{
			bladePlaneVec = comboIdx == 0
				? (camRight * 0.72f + camUp * 0.69f).Normalized()
				: (camRight * 0.94f - camUp * 0.34f).Normalized();
		}
		else
		{
			bladePlaneVec = comboIdx switch
			{
				0 => (-camRight * 0.84f + camUp * 0.54f).Normalized(),
				1 => (camRight * 0.82f + camUp * 0.57f).Normalized(),
				_ => (camUp * 0.90f + camRight * 0.43f).Normalized(),
			};
		}

		Vector3 cutTangent = bladePlaneVec - n * bladePlaneVec.Dot(n);
		if (cutTangent.LengthSquared() < 0.002f)
		{
			cutTangent = camRight - n * camRight.Dot(n);
			if (cutTangent.LengthSquared() < 0.002f)
			{
				cutTangent = camUp - n * camUp.Dot(n);
			}
		}
		cutTangent = cutTangent.Normalized();
		Vector3 bitangent = n.Cross(cutTangent).Normalized();
		cutTangent = bitangent.Cross(n).Normalized();

		float len, wid;
		StandardMaterial3D mat;
		if (esPalanca)
		{
			len = (float)GD.RandRange(0.22, 0.30);
			wid = (float)GD.RandRange(0.075, 0.105);
			mat = _matMarcaPalanca;
		}
		else if (comboIdx == 2)
		{
			len = (float)GD.RandRange(0.14, 0.19);
			wid = (float)GD.RandRange(0.055, 0.080);
			mat = _matMarcaEstocada;
		}
		else
		{
			len = (float)GD.RandRange(0.24, 0.34);
			wid = (float)GD.RandRange(0.055, 0.085);
			mat = _matMarcaCuchillo;
		}

		while (_marcasMelee.Count >= _maxMarcasMelee)
		{
			var viejo = _marcasMelee[0];
			_marcasMelee.RemoveAt(0);
			if (viejo.Nodo != null && IsInstanceValid(viejo.Nodo)) viejo.Nodo.QueueFree();
		}

		Vector3 posMarca = posProy + n * 0.016f;
		var worldTf = new Transform3D(new Basis(cutTangent * len, bitangent * wid, n), posMarca);

		Node3D padre = this;
		if (padreVeh != null && IsInstanceValid(padreVeh) && Mathf.Abs(padreVeh.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = padreVeh;
		}
		else if (col is Node3D n3 && IsInstanceValid(n3)
			&& (col is CorotoReactivo || col is VehiculoUrbano || col is MotoUrbana || col is TanqueT72 || col is PiezaEstructural || PuertaInteractiva.ResolverDesdeCollider(col) != null)
			&& Mathf.Abs(n3.GlobalTransform.Basis.Determinant()) > 1e-6f)
		{
			padre = n3;
		}

		var mesh = new MeshInstance3D
		{
			Mesh = _mallaMarcaMelee,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			GIMode = GeometryInstance3D.GIModeEnum.Disabled,
			VisibilityRangeEnd = 42.0f
		};
		mesh.SetMeta("es_marca_impacto", true);
		padre.AddChild(mesh);
		mesh.Transform = padre == this ? worldTf : (padre.GlobalTransform.AffineInverse() * worldTf);

		_marcasMelee.Add(new MarcaMeleeActiva
		{
			Nodo = mesh,
			EscalaInicial = mesh.Scale,
			TiempoRestante = 36.0f
		});
	}

	public void ProcesarAtaqueMelee(Vector3 origen, Vector3 direccion, Rid excluirJugador, bool esPalanca, int comboIdx, Vector3? origenVisual = null)
	{
		_audio?.ReproducirSwingMelee(esPalanca, origen);
		var world = GetWorld3D();
		if (world == null) return;
		var spaceState = world.DirectSpaceState;

		bool esEstocada = !esPalanca && comboIdx == 2;
		float alcance = esPalanca ? 2.85f : (esEstocada ? 2.70f : 2.45f);
		float danoNpc = esPalanca ? 999.0f : (esEstocada ? 82.0f : 62.0f);
		float empuje = esPalanca ? 10.5f : (esEstocada ? 5.6f : 4.2f);
		var excl = new Godot.Collections.Array<Rid> { excluirJugador };

		// 1. Raycast frontal exacto desde la mira (prioritario: nunca sustituye el objetivo al que apuntas)
		var query = PhysicsRayQueryParameters3D.Create(origen, origen + direccion * alcance);
		query.CollisionMask = uint.MaxValue;
		query.Exclude = excl;
		var hit = spaceState.IntersectRay(query);
		if (hit.Count == 0 && _jugador != null && _jugador.EnModoAr)
		{
			Vector3 posCorteAr = origen + direccion * 1.45f;
			CrearPuffVfx(posCorteAr, Vector3.Up * 0.9f - direccion * 0.8f, 0.12f, 0.46f, 0.20f, new Color(1.0f, 0.88f, 0.42f, 0.90f), true);
			_audio?.ReproducirImpactoArArma(esPalanca ? 18 : 17, 0.02f);
		}

		Node col = hit.Count > 0 ? hit["collider"].Obj as Node : null;
		Vector3 hitPos = hit.Count > 0 ? hit["position"].AsVector3() : (origen + direccion * (alcance * 0.72f));
		Vector3 hitNormal = hit.Count > 0 ? hit["normal"].AsVector3() : -direccion;

		// 2. Solo si el rayo central dio al aire, barrido de esfera para asistir cortes cercanos en movimiento
		if (col == null)
		{
			var sq = new PhysicsShapeQueryParameters3D
			{
				Shape = new SphereShape3D { Radius = esPalanca ? 0.48f : 0.38f },
				Transform = new Transform3D(Basis.Identity, origen + direccion * (alcance * 0.58f)),
				CollideWithBodies = true,
				CollideWithAreas = false,
				CollisionMask = uint.MaxValue,
				Exclude = excl
			};
			var shapeHits = spaceState.IntersectShape(sq, 10);
			float mejorDistSq = float.MaxValue;
			Node mejorSoft = null;
			Vector3 mejorPos = hitPos;
			Vector3 mejorNormal = hitNormal;
			foreach (var d in shapeHits)
			{
				if (!d.ContainsKey("collider") || d["collider"].Obj is not Node cand) continue;
				bool esPrioritario = cand is EnemigoIA or CivilPanico or MinasGrillNpc or NpcHitoInteractivo or TonyMemeNpc or JugadorRemoto or VidrioRompible or CorotoReactivo or MotoUrbana
					|| PuertaInteractiva.ResolverDesdeCollider(cand) != null
					|| VehiculoUrbano.ResolverDesdeCollider(cand, out _, out _) != null
					|| cand.HasMeta("tanque_agua_dinamico_id");
				if (!esPrioritario) continue;
				Vector3 pCand = cand is Node3D n3 ? (n3.GlobalPosition + Vector3.Up * 0.95f) : hitPos;
				float distSq = origen.DistanceSquaredTo(pCand);
				if (distSq >= mejorDistSq) continue;
				var qLos = PhysicsRayQueryParameters3D.Create(origen, pCand);
				qLos.CollisionMask = uint.MaxValue;
				qLos.Exclude = excl;
				var hLos = spaceState.IntersectRay(qLos);
				if (hLos.Count > 0 && hLos["collider"].Obj is Node blk && blk != cand && (blk is PiezaEstructural || blk is StaticBody3D)) continue;
				mejorDistSq = distSq;
				mejorSoft = cand;
				mejorPos = hLos.Count > 0 && hLos["collider"].Obj as Node == cand ? hLos["position"].AsVector3() : pCand;
				mejorNormal = hLos.Count > 0 && hLos["collider"].Obj as Node == cand ? hLos["normal"].AsVector3() : -direccion;
			}
			if (mejorSoft != null)
			{
				col = mejorSoft;
				hitPos = mejorPos;
				hitNormal = mejorNormal;
			}
		}

		if (col == null) return;

		Vector3 imp = direccion * empuje + Vector3.Up * (esPalanca ? 2.8f : 1.1f);
		bool esSuperficieMetal = false;
		bool dejarMarcaSuperficie = true;
		bool audioYaReproducido = false;

		if (col is MisionApocalipsisDirector.EscombroRescateApocalipsis escApoMelee)
		{
			dejarMarcaSuperficie = false;
			bool roto = escApoMelee.RecibirGolpe(esPalanca ? 80.0f : 40.0f);
			_jugador?.MostrarConfirmacionImpacto(roto);
		}
		else if (col is OperacionPerimetroAr.GeneradorEscudoAr genMelee)
		{
			dejarMarcaSuperficie = false;
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			bool destG = genMelee.RecibirDano(danoNpc * 1.1f, hitPos);
			_jugador?.MostrarConfirmacionImpacto(destG);
		}
		else if (col is OperacionPerimetroAr.CajaSuministroAr cajaMelee)
		{
			dejarMarcaSuperficie = false;
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			cajaMelee.Abrir(hitPos);
			_jugador?.MostrarConfirmacionImpacto(true);
		}
		else if (col is EnemigoArProcedural eneArMelee)
		{
			dejarMarcaSuperficie = false;
			_mundo?.ModoAr?.OperacionAr?.RegistrarImpactoJugador();
			bool murioAr = eneArMelee.RecibirDano(danoNpc * 1.1f, hitPos, imp, esExplosion: esPalanca);
			_jugador?.MostrarConfirmacionImpacto(murioAr);
			CrearPuffVfx(hitPos, hitNormal * 2.5f + Vector3.Up * 0.8f, 0.14f, 0.48f, 0.22f, new Color(0.86f, 0.86f, 0.28f, 0.94f), true);
		}
		else if (col is EnemigoIA enemigo)
		{
			dejarMarcaSuperficie = false;
			_combate?.DesatarCaos(esPalanca ? "palanca del jugador" : "cuchillo del jugador");
			bool murio = enemigo.RecibirDano(danoNpc, hitPos, imp, esExplosion: esPalanca);
			_jugador?.MostrarConfirmacionImpacto(murio);
			if (esPalanca && murio) _combate?.MostrarAlerta("💥 ¡NOQUEO DE 1 GOLPE CON PALANCA!", 1.8f);
			CrearPuffVfx(hitPos, hitNormal * 2.2f + Vector3.Up * 0.8f, 0.12f, 0.45f, 0.22f, new Color(0.86f, 0.10f, 0.10f, 0.90f), false);
		}
		else if (col is CivilPanico civil && !civil.Muerto)
		{
			dejarMarcaSuperficie = false;
			_combate?.DesatarCaos(esPalanca ? "palanca del jugador" : "cuchillo del jugador");
			bool murio = civil.RecibirDano(danoNpc, hitPos, imp, esExplosion: esPalanca, deJugador: true);
			_jugador?.MostrarConfirmacionImpacto(murio);
			if (esPalanca && murio) _combate?.MostrarAlerta("💥 ¡NOQUEO DE 1 GOLPE CON PALANCA!", 1.6f);
			CrearPuffVfx(hitPos, hitNormal * 2.2f + Vector3.Up * 0.8f, 0.12f, 0.45f, 0.22f, new Color(0.86f, 0.10f, 0.10f, 0.90f), false);
		}
		else if (col is MinasGrillNpc mgNpc && !mgNpc.Muerto)
		{
			dejarMarcaSuperficie = false;
			_combate?.DesatarCaos(esPalanca ? "palanca del jugador" : "cuchillo del jugador");
			bool murio = mgNpc.RecibirDano(danoNpc, hitPos, imp, esExplosion: esPalanca);
			_jugador?.MostrarConfirmacionImpacto(murio);
			if (esPalanca && murio) _combate?.MostrarAlerta("💥 ¡NOQUEO DE 1 GOLPE CON PALANCA!", 1.6f);
			CrearPuffVfx(hitPos, hitNormal * 2.2f + Vector3.Up * 0.8f, 0.12f, 0.45f, 0.22f, new Color(0.86f, 0.10f, 0.10f, 0.90f), false);
		}
		else if (col is NpcHitoInteractivo npcHitoM && !npcHitoM.Muerto)
		{
			dejarMarcaSuperficie = false;
			_combate?.DesatarCaos(esPalanca ? "palanca del jugador" : "cuchillo del jugador");
			bool murio = npcHitoM.RecibirDano(danoNpc, hitPos, imp, esExplosion: esPalanca);
			_jugador?.MostrarConfirmacionImpacto(murio);
			if (esPalanca && murio) _combate?.MostrarAlerta("💥 ¡NOQUEO DE 1 GOLPE CON PALANCA!", 1.6f);
			CrearPuffVfx(hitPos, hitNormal * 2.2f + Vector3.Up * 0.8f, 0.12f, 0.45f, 0.22f, new Color(0.86f, 0.10f, 0.10f, 0.90f), false);
		}
		else if (col is TonyMemeNpc tony)
		{
			dejarMarcaSuperficie = false;
			tony.RecibirGolpeKungFu(danoNpc, imp, esPalanca, esPalanca);
			_jugador?.MostrarConfirmacionImpacto(esPalanca);
			if (esPalanca) _combate?.MostrarAlerta("💥 ¡TONY NOQUEADO DE 1 GOLPE CON PALANCA!", 1.8f);
		}
		else if (col is JugadorRemoto remoto && !remoto.EstaMuerto)
		{
			dejarMarcaSuperficie = false;
			RedMultijugador.Instancia?.NotificarDanoAPeer(remoto.PeerId, danoNpc * 0.72f);
			remoto.EjecutarAccionKungFu(esPalanca ? "kf_knockback" : "kf_hit_chest", esPalanca ? 0.75f : 0.40f);
			_jugador?.MostrarConfirmacionImpacto(false);
		}
		else if (col is VidrioRompible vidrio && !vidrio.Roto)
		{
			dejarMarcaSuperficie = false;
			audioYaReproducido = true;
			vidrio.RecibirDano(esPalanca ? 75.0f : 45.0f, hitPos, direccion, this);
			_jugador?.MostrarConfirmacionImpacto(true);
		}
		else if (PuertaInteractiva.ResolverDesdeCollider(col) is PuertaInteractiva puerta)
		{
			bool esPuertaMetal = puerta.Tipo != TipoPuertaInteractiva.PuertaInteriorMadera;
			esSuperficieMetal = esPuertaMetal;
			bool arranco = false;
			if (esPalanca || !esPuertaMetal)
			{
				float danoPuerta = !esPalanca
					? 6.0f
					: (puerta.Tipo switch
					{
						TipoPuertaInteractiva.PuertaInteriorMadera => 26.0f,
						TipoPuertaInteractiva.PuertaResidencial => 18.0f,
						_ => 14.0f
					});
				arranco = puerta.RecibirDano(danoPuerta, hitPos, direccion * (esPalanca ? 8.5f : 2.6f), this);
			}
			dejarMarcaSuperficie = !arranco;
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.1f + Vector3.Up * 0.6f, 0.12f, 0.45f, 0.22f,
				esPuertaMetal ? new Color(1.0f, 0.86f, 0.30f, 0.92f) : new Color(0.74f, 0.56f, 0.34f, 0.84f), esPuertaMetal);
			_jugador?.MostrarConfirmacionImpacto(arranco);
		}
		else if (col is CorotoReactivo coroto && !coroto.Destruido)
		{
			bool rompio = coroto.RecibirImpacto(0.0f, hitPos, direccion, this, esExplosion: false, esGolpeMano: false, esCuchillo: !esPalanca, esPalanca: esPalanca);
			esSuperficieMetal = coroto.Tipo == TipoCoroto.BombonaGas || coroto.Tipo == TipoCoroto.Cocina || coroto.Tipo == TipoCoroto.Electrodomestico;
			dejarMarcaSuperficie = !rompio;
			if (coroto.Tipo != TipoCoroto.SofaYCama && coroto.Tipo != TipoCoroto.BombonaGas && coroto.Tipo != TipoCoroto.Cocina && coroto.Tipo != TipoCoroto.Electrodomestico)
			{
				CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 1.6f + Vector3.Up * 0.45f, 0.11f, 0.40f, 0.22f, new Color(0.76f, 0.62f, 0.42f, 0.78f), false);
			}
			_jugador?.MostrarConfirmacionImpacto(rompio);
		}
		else if (col is RigidBody3D rbEscMelee && rbEscMelee.HasMeta("es_escombro_interactivo"))
		{
			dejarMarcaSuperficie = false;
			audioYaReproducido = true;
			if (ProcesarImpactoEnEscombro(rbEscMelee, hitPos, direccion, esCorte: !esPalanca, esPesado: esPalanca, esDisparo: false, out bool fueAereo, out bool partido))
			{
				if (fueAereo) _jugador?.NotificarAcrobaciaEscombroAereo(!esPalanca ? (partido ? "✂ CORTE AÉREO" : "✂ PULVERIZADO AÉREO") : "💥 BATEO AÉREO", 15);
				_jugador?.MostrarConfirmacionImpacto(true);
			}
		}
		else if (col.HasMeta("tanque_agua_dinamico_id"))
		{
			int tid = (int)col.GetMeta("tanque_agua_dinamico_id");
			bool rompio = DanarTanqueAguaDinamico(tid, esPalanca ? 42.0f : 20.0f, hitPos, direccion);
			if (col is RigidBody3D rbTq) rbTq.ApplyCentralImpulse(imp * (esPalanca ? 3.5f : 1.5f));
			dejarMarcaSuperficie = !rompio;
			_jugador?.MostrarConfirmacionImpacto(rompio);
		}
		else if (col.HasMeta("is_tanques_techo_ambient") && _mundo?.Ambientacion != null)
		{
			bool rompio = _mundo.Ambientacion.DanarTanqueTechoEnPunto(hitPos, esPalanca ? 42.0f : 20.0f, direccion, this);
			dejarMarcaSuperficie = !rompio;
			_jugador?.MostrarConfirmacionImpacto(rompio);
		}
		else if (col is MotoUrbana moto)
		{
			esSuperficieMetal = true;
			bool dest = moto.RecibirGolpeMelee(esPalanca, hitPos, imp, this);
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.5f + Vector3.Up * 0.9f, 0.12f, 0.46f, 0.20f, new Color(1.0f, 0.84f, 0.26f, 0.94f), true);
			_jugador?.MostrarConfirmacionImpacto(dest);
		}
		else if (VehiculoUrbano.ResolverDesdeCollider(col, out _, out _) is VehiculoUrbano veh)
		{
			bool dest = veh.RecibirGolpeMelee(esPalanca, hitPos, hitNormal, imp, this, out bool rompioVidrio, out bool ponchCaucho);
			if (rompioVidrio || ponchCaucho)
			{
				dejarMarcaSuperficie = false;
				audioYaReproducido = true;
			}
			else
			{
				esSuperficieMetal = true;
				CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.5f + Vector3.Up * 0.9f, 0.13f, 0.48f, 0.20f, new Color(1.0f, 0.84f, 0.26f, 0.94f), true);
			}
			_jugador?.MostrarConfirmacionImpacto(dest || rompioVidrio || ponchCaucho);
		}
		else if (col is TanqueT72 tanqMelee)
		{
			esSuperficieMetal = true;
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.8f + Vector3.Up * 0.9f, 0.13f, 0.46f, 0.20f, new Color(1.0f, 0.86f, 0.30f, 0.95f), true);
			if (esPalanca && !tanqMelee.Destruido)
			{
				tanqMelee.RecibirImpactoTactico(hitPos, direccion, TanqueT72.TipoImpactoAntitanque.BalaFusil, 1.0f, 12.0f, esPesado: false);
				_jugador?.MostrarConfirmacionImpacto(tanqMelee.Destruido);
			}
		}
		else if (col.HasMeta("is_carros_ambient") && _mundo?.Ambientacion != null)
		{
			bool dest = _mundo.Ambientacion.DanarCarroMelee(hitPos, hitNormal, esPalanca, this, out bool rompioVidrio);
			if (rompioVidrio)
			{
				dejarMarcaSuperficie = false;
				audioYaReproducido = true;
			}
			else
			{
				esSuperficieMetal = true;
				CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.4f + Vector3.Up * 0.9f, 0.13f, 0.46f, 0.20f, new Color(1.0f, 0.84f, 0.26f, 0.94f), true);
			}
			_jugador?.MostrarConfirmacionImpacto(dest || rompioVidrio);
		}
		else if (col.HasMeta("is_surtidor_gasolina"))
		{
			esSuperficieMetal = true;
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.2f + Vector3.Up * 0.8f, 0.12f, 0.42f, 0.18f, new Color(1.0f, 0.86f, 0.32f, 0.90f), true);
		}
		else if (col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
		{
			_mundo.Ambientacion.DanarArbolEnPunto(hitPos, esPalanca ? 28.0f : 14.0f, this);
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 1.8f + Vector3.Up * 0.6f, 0.13f, 0.45f, 0.24f, new Color(0.55f, 0.38f, 0.22f, 0.88f), false);
		}
		else if (col is PiezaEstructural)
		{
			// Realismo venezolano: ni cuchillo ni palanca rompen bloque frisado, concreto, losas o platabandas — solo dejan marcas y polvo
			esSuperficieMetal = true;
			dejarMarcaSuperficie = true;
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.0f + Vector3.Up * 0.6f, 0.12f, 0.44f, 0.22f,
				new Color(0.84f, 0.80f, 0.74f, 0.68f), false);
		}
		else if ((col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id") || col.HasMeta("is_casetas_techo_ambient")) && _mundo != null)
		{
			// Nunca convertir ni dañar estructuras, platabandas o casetas de azotea con cuchillo/palanca — solo marcas y polvo
			esSuperficieMetal = true;
			dejarMarcaSuperficie = true;
			CrearPuffVfx(hitPos + hitNormal * 0.06f, hitNormal * 2.0f + Vector3.Up * 0.6f, 0.12f, 0.44f, 0.22f,
				new Color(0.84f, 0.80f, 0.74f, 0.68f), false);
		}
		else
		{
			esSuperficieMetal = true;
			CrearPuffVfx(hitPos + hitNormal * 0.05f, hitNormal * 2.0f + Vector3.Up * 0.6f, 0.12f, 0.42f, 0.20f, new Color(0.92f, 0.84f, 0.52f, 0.78f), true);
		}

		if (dejarMarcaSuperficie)
		{
			CrearMarcaMelee(hitPos, hitNormal, direccion, col, esPalanca, comboIdx);
		}
		if (!audioYaReproducido)
		{
			_audio?.ReproducirImpactoMelee(esPalanca, esSuperficieMetal, hitPos);
		}
	}

	private CargaC4 BuscarC4EnTrayectoria(Vector3 origen, Vector3 fin)
	{
		if (_cargasC4.Count == 0) return null;
		Vector3 seg = fin - origen;
		float lenSq = seg.LengthSquared();
		if (lenSq < 1e-4f) return null;

		CargaC4 mejor = null;
		float mejorDistOrigen = float.MaxValue;
		foreach (var c4 in _cargasC4)
		{
			if (c4 == null) continue;
			float dOrig = c4.Posicion.DistanceTo(origen);
			if (dOrig < 1.1f) continue;

			float t = Mathf.Clamp((c4.Posicion - origen).Dot(seg) / lenSq, 0.0f, 1.0f);
			Vector3 proj = origen + seg * t;
			if (proj.DistanceSquaredTo(c4.Posicion) <= 0.42f * 0.42f && dOrig < mejorDistOrigen)
			{
				mejorDistOrigen = dOrig;
				mejor = c4;
			}
		}
		return mejor;
	}

	private static PiezaEstructural BuscarPiezaMasCercana(EdificioDestructible ed, Vector3 punto, float maxDist)
	{
		PiezaEstructural mejor = null;
		float mejorSq = maxDist * maxDist;
		foreach (var pz in ed.ObtenerPiezas())
		{
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida) continue;
			float dSq = pz.GlobalPosition.DistanceSquaredTo(punto);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = pz;
			}
		}
		return mejor;
	}

	// -----------------------------------------------------------------------
	// 2. Lanzacohetes RPG-7 (proyectil físico con estela de humo y explosión masiva)
	// -----------------------------------------------------------------------
	public void LanzarCoheteRpg(Vector3 origen, Vector3 direccion)
	{
		_combate?.DesatarCaos("lanzacohetes RPG");
		_audio?.ReproducirRpgLanzar();

		var nodo = new Node3D { Name = "CoheteRPG", Position = origen };
		var cuerpo = new MeshInstance3D
		{
			Mesh = MallaCuboUnitario,
			Scale = new Vector3(0.11f, 0.11f, 0.65f),
			MaterialOverride = _matCohete,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		nodo.AddChild(cuerpo);

		var puntaFuego = new MeshInstance3D
		{
			Mesh = MallaEsferaVfx,
			Scale = new Vector3(0.22f, 0.22f, 0.22f),
			Position = new Vector3(0, 0, 0.36f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.65f, 0.15f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			}
		};
		nodo.AddChild(puntaFuego);
		AddChild(nodo);

		if (direccion.LengthSquared() > 0.001f)
		{
			nodo.LookAt(origen + direccion, Vector3.Up);
		}

		_cohetes.Add(new CoheteActivo
		{
			Nodo = nodo,
			Posicion = origen,
			Velocidad = direccion.Normalized() * 52.0f,
			Vida = 4.5f,
			AcumHumo = 0.0f
		});
	}

	// -----------------------------------------------------------------------
	// 3. Cargas C4 remotas (demolición controlada de columnas y edificios)
	// -----------------------------------------------------------------------
	public bool PlantarC4(Vector3 origen, Vector3 direccion, Rid excluirJugador)
	{
		if (!CalcularPuntoC4(origen, direccion, excluirJugador, out Vector3 hitPos, out Vector3 hitNormal))
		{
			return false;
		}
		PlantarC4EnPunto(hitPos, hitNormal);
		return true;
	}

	public bool CalcularPuntoC4(Vector3 origen, Vector3 direccion, Rid excluirJugador, out Vector3 hitPos, out Vector3 hitNormal)
	{
		var spaceState = GetWorld3D().DirectSpaceState;
		Vector3 destino = origen + direccion * 8.5f;
		var query = PhysicsRayQueryParameters3D.Create(origen, destino);
		query.Exclude = new Godot.Collections.Array<Rid> { excluirJugador };

		var hit = spaceState.IntersectRay(query);
		if (hit.Count == 0)
		{
			hitPos = Vector3.Zero;
			hitNormal = Vector3.Up;
			return false;
		}

		hitPos = hit["position"].AsVector3();
		hitNormal = hit["normal"].AsVector3();
		return true;
	}

	public void PlantarC4EnPunto(Vector3 hitPos, Vector3 hitNormal)
	{
		var nodo = new Node3D { Name = "CargaC4", Position = hitPos + hitNormal * 0.07f };
		// Orientar bloque C4 pegado a la superficie
		Vector3 upRef = Mathf.Abs(hitNormal.Dot(Vector3.Up)) > 0.92f ? Vector3.Forward : Vector3.Up;
		nodo.LookAtFromPosition(nodo.Position, nodo.Position + hitNormal, upRef);

		nodo.AddChild(new MeshInstance3D
		{
			Mesh = MallaCuboUnitario,
			Scale = new Vector3(0.26f, 0.18f, 0.10f),
			MaterialOverride = _matC4Cuerpo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		var led = new MeshInstance3D
		{
			Mesh = MallaCuboUnitario,
			Scale = new Vector3(0.055f, 0.055f, 0.055f),
			Position = new Vector3(0.06f, 0.04f, -0.05f),
			MaterialOverride = _matC4LedOn,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		nodo.AddChild(led);
		AddChild(nodo);

		_cargasC4.Add(new CargaC4
		{
			Id = _sigIdC4++,
			Nodo = nodo,
			Led = led,
			Posicion = hitPos,
			Normal = hitNormal.LengthSquared() > 0.01f ? hitNormal.Normalized() : Vector3.Up,
			TiempoParpadeo = 0.0f,
			PendienteDetonar = false,
			RetardoDetonar = 0.0f
		});

		_audio?.ReproducirC4Beep();
	}

	public void DetonarTodosC4()
	{
		if (_cargasC4.Count == 0) return;
		_combate?.DesatarCaos("detonación C4");
		float retardo = 0.0f;
		foreach (var c4 in _cargasC4)
		{
			if (!c4.PendienteDetonar)
			{
				c4.PendienteDetonar = true;
				c4.RetardoDetonar = retardo;
				retardo += 0.08f; // Detonación en cadena espectacular
			}
		}
	}

	// -----------------------------------------------------------------------
	// 3B. Granadas (M67 Frag estándar y RKG-3 Antitanque HEAT con paracaídas) + Suelta vertical FPV
	// -----------------------------------------------------------------------
	public void LanzarGranada(Vector3 origen, Vector3 direccion, bool esAntitanqueRkg3 = false, bool soltarVerticalDesdeDron = false)
	{
		_combate?.DesatarCaos("granada del jugador");
		_audio?.ReproducirLanzarGranada();

		var nodo = new Node3D { Name = esAntitanqueRkg3 ? "GranadaRKG3" : "GranadaFrag", Position = origen };
		var matCuerpo = esAntitanqueRkg3
			? CrearMat(new Color(0.28f, 0.36f, 0.18f), 0.52f)
			: _matCohete;
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = esAntitanqueRkg3 ? MallaCuboUnitario : MallaEsferaVfx,
			Scale = esAntitanqueRkg3 ? new Vector3(0.14f, 0.36f, 0.14f) : new Vector3(0.22f, 0.28f, 0.22f),
			MaterialOverride = matCuerpo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		var led = new MeshInstance3D
		{
			Mesh = MallaEsferaVfx,
			Scale = Vector3.One * 0.10f,
			Position = new Vector3(0, 0.16f, 0),
			MaterialOverride = _matC4LedOn,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		nodo.AddChild(led);

		MeshInstance3D paracaidas = null;
		if (esAntitanqueRkg3)
		{
			paracaidas = new MeshInstance3D
			{
				Name = "ParacaidasRKG3",
				Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.42f, Height = 0.28f, RadialSegments = 8, Rings = 1 },
				Position = new Vector3(0.0f, 0.48f, 0.0f),
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.96f, 0.98f), Roughness = 0.85f }
			};
			nodo.AddChild(paracaidas);
		}
		AddChild(nodo);

		Vector3 dirNorm = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Forward;
		Vector3 velIni = soltarVerticalDesdeDron
			? new Vector3(dirNorm.X * 2.2f, -3.5f, dirNorm.Z * 2.2f)
			: (dirNorm + Vector3.Up * (esAntitanqueRkg3 ? 0.48f : 0.28f)).Normalized() * (esAntitanqueRkg3 ? 19.5f : 22.0f);

		_granadas.Add(new GranadaActiva
		{
			Nodo = nodo,
			Led = led,
			Paracaidas = paracaidas,
			Posicion = origen,
			Velocidad = velIni,
			Mecha = esAntitanqueRkg3 ? 4.20f : 2.15f,
			Edad = 0.0f,
			EsAntitanqueRkg3 = esAntitanqueRkg3,
			EsHumo = false
		});
	}

	public void LanzarGranadaHumo(Vector3 origen, Vector3 direccion, bool soltarVerticalDesdeDron = false)
	{
		_audio?.ReproducirLanzarGranada();

		var nodo = new Node3D { Name = "GranadaHumoM18", Position = origen };
		var matCuerpo = CrearMat(new Color(0.28f, 0.34f, 0.28f), 0.55f);
		var matBanda = CrearMat(new Color(0.92f, 0.92f, 0.88f), 0.45f);
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.07f, Height = 0.24f, RadialSegments = 8 },
			MaterialOverride = matCuerpo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.073f, BottomRadius = 0.073f, Height = 0.06f, RadialSegments = 8 },
			Position = new Vector3(0.0f, 0.04f, 0.0f),
			MaterialOverride = matBanda,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		AddChild(nodo);

		Vector3 dirNorm = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Forward;
		Vector3 velIni = soltarVerticalDesdeDron
			? new Vector3(dirNorm.X * 2.2f, -3.5f, dirNorm.Z * 2.2f)
			: (dirNorm + Vector3.Up * 0.30f).Normalized() * 21.0f;

		_granadas.Add(new GranadaActiva
		{
			Nodo = nodo,
			Led = null,
			Paracaidas = null,
			Posicion = origen,
			Velocidad = velIni,
			Mecha = 1.65f,
			Edad = 0.0f,
			EsAntitanqueRkg3 = false,
			EsHumo = true
		});
	}

	private void DesplegarNubeHumo(Vector3 centro)
	{
		bool esMovilHumo = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		int maxNubes = esMovilHumo ? 3 : 5;
		while (_nubesHumo.Count >= maxNubes)
		{
			var vieja = _nubesHumo[0];
			_nubesHumo.RemoveAt(0);
			if (vieja.Contenedor != null && IsInstanceValid(vieja.Contenedor)) vieja.Contenedor.QueueFree();
		}

		float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(centro.X, centro.Z) : centro.Y;
		if (centro.Y < ySuelo + 0.15f) centro.Y = ySuelo + 0.15f;

		var cont = new Node3D { Name = "PantallaHumoM18", Position = centro };
		AddChild(cont);

		var matDenso = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.84f, 0.86f, 0.88f, 0.94f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			Roughness = 1.0f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
		};
		var matBorde = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.76f, 0.79f, 0.82f, 0.84f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			Roughness = 1.0f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex
		};

		// Bote metálico humeante en el suelo
		cont.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.065f, BottomRadius = 0.065f, Height = 0.22f, RadialSegments = 8 },
			Position = new Vector3(0.0f, 0.10f, 0.0f),
			RotationDegrees = new Vector3(85.0f, (float)GD.RandRange(0.0, 360.0), 0.0f),
			MaterialOverride = CrearMat(new Color(0.28f, 0.34f, 0.28f), 0.6f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		var nube = new NubeHumoTactico
		{
			Centro = centro,
			RadioMax = 7.6f,   // 15.2 m de diámetro real de cobertura
			RadioActual = 1.1f,
			Edad = 0.0f,
			Duracion = 26.0f,  // 26 segundos de cobertura espesa realista
			Contenedor = cont,
			MatDenso = matDenso,
			MatBorde = matBorde
		};

		int totalGlobos = esMovilHumo ? 16 : 24;
		var rng = new Random((int)(Time.GetTicksUsec() & 0x7FFFFFFF));
		for (int k = 0; k < totalGlobos; k++)
		{
			bool esNucleo = k < totalGlobos / 2;
			float ang = (float)k / totalGlobos * Mathf.Tau * 2.3f + (float)(rng.NextDouble() * 0.45);
			float rNorm = esNucleo ? (float)(rng.NextDouble() * 0.52) : (0.48f + (float)rng.NextDouble() * 0.46f);
			float yOff = esNucleo ? (1.1f + (float)rng.NextDouble() * 2.2f) : (0.9f + (float)rng.NextDouble() * 2.8f);
			Vector3 off = new Vector3(Mathf.Cos(ang) * rNorm * nube.RadioMax, yOff, Mathf.Sin(ang) * rNorm * nube.RadioMax);
			float rGlobo = esNucleo ? (2.9f + (float)rng.NextDouble() * 1.1f) : (2.3f + (float)rng.NextDouble() * 1.0f);

			var mi = new MeshInstance3D
			{
				Mesh = MallaEsferaVfx,
				MaterialOverride = esNucleo ? matDenso : matBorde,
				Position = off * 0.15f,
				Scale = Vector3.One * 0.5f,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			cont.AddChild(mi);
			nube.Globos.Add((mi, off, rGlobo, (float)(rng.NextDouble() * Mathf.Tau)));
		}

		_nubesHumo.Add(nube);
		CrearPuffVfx(centro + Vector3.Up * 0.35f, Vector3.Up * 2.8f, 0.65f, 3.2f, 1.4f, new Color(0.86f, 0.88f, 0.90f, 0.85f), false);
	}

	private void ActualizarNubesHumo(float dt)
	{
		if (_nubesHumo.Count == 0) return;

		for (int i = _nubesHumo.Count - 1; i >= 0; i--)
		{
			var n = _nubesHumo[i];
			n.Edad += dt;
			if (n.Edad >= n.Duracion)
			{
				if (n.Contenedor != null && IsInstanceValid(n.Contenedor)) n.Contenedor.QueueFree();
				_nubesHumo.RemoveAt(i);
				continue;
			}

			// Expansión rápida inicial (0..2.8s), meseta densa (2.8..21s), disipación gradual (21..26s)
			float tExp = Mathf.Clamp(n.Edad / 2.8f, 0.0f, 1.0f);
			float easeExp = 1.0f - (1.0f - tExp) * (1.0f - tExp);
			float tFade = n.Edad > (n.Duracion - 5.2f)
				? Mathf.Clamp((n.Duracion - n.Edad) / 5.2f, 0.0f, 1.0f)
				: 1.0f;

			n.RadioActual = Mathf.Lerp(1.2f, n.RadioMax, easeExp) * (0.85f + 0.15f * tFade);

			Color cD = n.MatDenso.AlbedoColor;
			cD.A = 0.94f * tFade * Mathf.Clamp(n.Edad * 2.2f, 0.25f, 1.0f);
			n.MatDenso.AlbedoColor = cD;

			Color cB = n.MatBorde.AlbedoColor;
			cB.A = 0.84f * tFade * Mathf.Clamp(n.Edad * 1.8f, 0.20f, 1.0f);
			n.MatBorde.AlbedoColor = cB;

			float vientoX = n.Edad * 0.16f;
			Vector3 vientoM = _mundo?.Clima?.ObtenerVectorVientoMundo() ?? Vector3.Zero;
			float vOffX = vientoX + vientoM.X * n.Edad * 0.09f;
			float vOffZ = vientoM.Z * n.Edad * 0.09f;
			for (int g = 0; g < n.Globos.Count; g++)
			{
				var (mi, offBase, rBase, fase) = n.Globos[g];
				if (!IsInstanceValid(mi)) continue;
				float osc = Mathf.Sin(n.Edad * 0.95f + fase) * 0.42f;
				float oscY = Mathf.Cos(n.Edad * 0.72f + fase) * 0.28f;
				float riseFade = (1.0f - tFade) * 1.9f;
				mi.Position = offBase * easeExp + new Vector3(vOffX + osc, oscY + riseFade, vOffZ + Mathf.Cos(n.Edad * 0.65f + fase) * 0.35f);
				float sc = rBase * (0.28f + 0.72f * easeExp) * (1.0f + (1.0f - tFade) * 0.35f);
				mi.Scale = new Vector3(sc, sc * 0.82f, sc);
			}
		}
	}

	/// <summary>
	/// Devuelve true si un rayo visual (p.ej. de un enemigo o francotirador) atraviesa una pantalla de humo densa activa.
	/// </summary>
	public bool SegmentoBloqueadoPorHumo(Vector3 a, Vector3 b)
	{
		if (_nubesHumo.Count == 0) return false;
		Vector3 ab = b - a;
		float lenSq = ab.LengthSquared();
		if (lenSq < 1e-4f) return false;

		for (int i = 0; i < _nubesHumo.Count; i++)
		{
			var n = _nubesHumo[i];
			if (n.Edad < 0.9f || n.Edad > n.Duracion - 3.2f) continue;
			Vector3 c = n.Centro + new Vector3(n.Edad * 0.16f, 2.2f, 0.0f);
			float t = Mathf.Clamp((c - a).Dot(ab) / lenSq, 0.0f, 1.0f);
			Vector3 closest = a + ab * t;
			float dx = closest.X - c.X;
			float dz = closest.Z - c.Z;
			float dy = Mathf.Abs(closest.Y - c.Y);
			float r = n.RadioActual * 0.96f;
			if (dx * dx + dz * dz <= r * r && dy <= 4.4f) return true;
		}
		return false;
	}

	/// <summary>
	/// Intensidad [0..1] de neblina espesa cuando la cámara entra físicamente dentro de una nube de humo M18.
	/// </summary>
	public float ObtenerDensidadHumoEnPunto(Vector3 pos)
	{
		if (_nubesHumo.Count == 0) return 0.0f;
		float maxD = 0.0f;
		for (int i = 0; i < _nubesHumo.Count; i++)
		{
			var n = _nubesHumo[i];
			if (n.Edad < 0.4f) continue;
			float tFade = n.Edad > (n.Duracion - 5.2f) ? Mathf.Clamp((n.Duracion - n.Edad) / 5.2f, 0.0f, 1.0f) : 1.0f;
			Vector3 c = n.Centro + new Vector3(n.Edad * 0.16f, 2.1f, 0.0f);
			float dx = pos.X - c.X;
			float dz = pos.Z - c.Z;
			float dy = Mathf.Abs(pos.Y - c.Y);
			if (dy > 4.2f) continue;
			float distXZ = Mathf.Sqrt(dx * dx + dz * dz);
			float r = Mathf.Max(1.0f, n.RadioActual * 0.95f);
			if (distXZ < r)
			{
				float d = Mathf.Clamp(1.0f - (distXZ / r) * 0.72f, 0.0f, 1.0f) * tFade;
				if (d > maxD) maxD = d;
			}
		}
		return maxD;
	}

	// -----------------------------------------------------------------------
	// 3C. Misil Antitanque Guiado ATGM Javelin (Top-Attack Tándem)
	// -----------------------------------------------------------------------
	public void LanzarMisilAtgm(Vector3 origen, Vector3 direccion, Vector3 objetivoWorld)
	{
		_combate?.DesatarCaos("misil ATGM");
		_audio?.ReproducirJavelinLanzar();

		var nodo = new Node3D { Name = "MisilJavelinATGM", Position = origen };
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = MallaCuboUnitario,
			Scale = new Vector3(0.14f, 0.14f, 0.95f),
			MaterialOverride = CrearMat(new Color(0.24f, 0.34f, 0.22f), 0.45f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = MallaEsferaVfx,
			Scale = Vector3.One * 0.26f,
			Position = new Vector3(0, 0, 0.48f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.72f, 0.20f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }
		});
		AddChild(nodo);

		Vector3 dirIni = (direccion.Normalized() + Vector3.Up * 0.85f).Normalized();
		_atgms.Add(new MisilAtgmActivo
		{
			Nodo = nodo,
			Posicion = origen,
			Velocidad = dirIni * 42.0f,
			Objetivo = objetivoWorld,
			EnPicada = false,
			Edad = 0.0f,
			AcumHumo = 0.0f
		});
	}

	// -----------------------------------------------------------------------
	// 4. Explosión Masiva (reacción en cadena con C4 acumulado, onda expansiva, derrumbes y VFX)
	// -----------------------------------------------------------------------
	public void DetonarExplosion(
		Vector3 centro,
		float radio,
		float danoMax,
		float fuerzaImpulso,
		OrigenExplosion origen = OrigenExplosion.Estandar,
		int c4InicialEnCadena = 0,
		bool silenciarAudio = false,
		VehiculoUrbano vehiculoOrigen = null,
		float danoEstructuralMax = -1.0f,
		Vector3? normalSuperficie = null,
		Node nodoSuperficie = null)
	{
		float danoEstBase = danoEstructuralMax >= 0.0f ? danoEstructuralMax : danoMax;
		// 0. Reacción en cadena lógica: cualquier explosión (granada, RPG, carro u otro C4)
		// detona las minas C4 dentro de su radio y acumula todo el explosivo en una sola mega-explosión.
		List<CargaC4> c4Atrapadas = RecolectarC4EnCadena(centro, radio + 1.4f);
		int c4Total = c4InicialEnCadena + c4Atrapadas.Count;

		if (c4Atrapadas.Count > 0)
		{
			// Centrar la mega-explosión ponderando las cargas detonadas
			Vector3 sumaPos = (origen == OrigenExplosion.C4 && c4InicialEnCadena > 0) ? centro * c4InicialEnCadena : centro * 0.65f;
			float pesoTotal = (origen == OrigenExplosion.C4 && c4InicialEnCadena > 0) ? c4InicialEnCadena : 0.65f;
			foreach (var c4 in c4Atrapadas)
			{
				sumaPos += c4.Posicion;
				pesoTotal += 1.0f;
			}
			centro = sumaPos / Mathf.Max(0.1f, pesoTotal);
		}

		if (c4Total > 0)
		{
			float cargaEquiv = c4Total + (origen == OrigenExplosion.C4 ? 0.0f : 0.65f);
			radio = Mathf.Clamp(6.8f * Mathf.Pow(cargaEquiv, 0.42f), radio, 28.0f);
			danoMax = Mathf.Max(danoMax, 340.0f * Mathf.Pow(cargaEquiv, 0.72f));
			danoEstBase = Mathf.Max(danoEstBase, 780.0f * Mathf.Pow(cargaEquiv, 0.76f));
			fuerzaImpulso = Mathf.Clamp(Mathf.Max(fuerzaImpulso, 20.0f * Mathf.Pow(cargaEquiv, 0.35f)), fuerzaImpulso, 58.0f);
		}
		bool enAr = _jugador != null && _jugador.EnModoAr;
		if (!enAr && normalSuperficie.HasValue && origen != OrigenExplosion.GasolineraColosal)
		{
			CrearCraterExplosion(centro, normalSuperficie.Value, origen, nodoSuperficie);
		}

		float escalaBlast = Mathf.Clamp(radio / 9.5f, 1.0f, 4.2f);
		bool esColosalGas = origen == OrigenExplosion.GasolineraColosal;
		bool esAtaqueSatelite = origen == OrigenExplosion.AtaqueSatelite;
		bool esMeteorito = origen == OrigenExplosion.MeteoritoCatastrofico;
		if (esColosalGas)
		{
			_combate?.MostrarAlerta($"💥 ¡DETONACIÓN COLOSAL DE TANQUES SUBTERRÁNEOS — ESTACIÓN DESTRUIDA! (Radio {radio:F0} m)", 4.6f);
		}
		else if (c4Total >= 2 || (c4Atrapadas.Count >= 1 && origen != OrigenExplosion.C4))
		{
			_combate?.MostrarAlerta($"¡DETONACIÓN ACUMULADA x{c4Total} C4! (Radio {radio:F0} m)", 2.6f);
		}

		// 1. En Modo AR la ciudad 3D está oculta: jamás convertir edificios invisibles en cientos de RigidBody3D!
		var recienConvertidos = enAr ? null : _mundo?.AsegurarEdificiosDestructiblesEnRadio(centro, radio + ((esColosalGas || esMeteorito) ? 4.5f : 0.6f));

		// 1A. Si el misil/cohete/explosivo impactó directamente una puerta, arrancarla de bisagras de inmediato!
		if (!enAr && PuertaInteractiva.ResolverDesdeCollider(nodoSuperficie) is PuertaInteractiva puertaImpactada && !puertaImpactada.Arrancada)
		{
			Vector3 dirPu = normalSuperficie.HasValue ? -normalSuperficie.Value : Vector3.Up;
			puertaImpactada.ArrancarDeBisagras((dirPu + Vector3.Up * 0.45f).Normalized() * Mathf.Max(14.0f, fuerzaImpulso), this);
		}

		// 1B. Interiores reales: revienta vidrios, arranca puertas y despierta/daña corotos (bombonas en cadena)
		if (!enAr) _mundo?.Interiores?.AplicarExplosionEnInteriores(centro, radio, danoMax, fuerzaImpulso);

		// 2. Audio + Sacudida de cámara proporcional a la distancia y al explosivo acumulado
		float distJugador = _jugador != null ? _jugador.GlobalPosition.DistanceTo(centro) : 10.0f;
		float factorDist = esColosalGas
			? (1.0f / (1.0f + distJugador * 0.012f))
			: (1.0f / (1.0f + distJugador * 0.042f));
		if (esColosalGas)
		{
			if (!silenciarAudio) _audio?.ReproducirExplosionColosal(factorDist);
			if (distJugador < 150.0f) ActivarHitstop(0.05f);
			_jugador?.AplicarSacudida(factorDist * 2.55f);
		}
		else if (esAtaqueSatelite)
		{
			if (!silenciarAudio) _audio?.ReproducirExplosionSatelite(factorDist, escalaBlast);
			_jugador?.AplicarSacudida(factorDist * 1.45f);
		}
		else if (origen == OrigenExplosion.Granada)
		{
			if (!silenciarAudio)
			{
				_audio?.ReproducirGranada(factorDist, escalaBlast);
				if (c4Atrapadas.Count > 0) _audio?.ReproducirExplosion(factorDist, escalaBlast);
			}
			_jugador?.AplicarSacudida(factorDist * 0.75f * Mathf.Clamp(Mathf.Sqrt(escalaBlast), 1.0f, 2.2f));
		}
		else
		{
			if (!silenciarAudio)
			{
				_audio?.ReproducirExplosion(factorDist, escalaBlast);
				if (_jugador != null && _jugador.EnModoAr) _audio?.ReproducirExplosionAr(escalaBlast);
			}
			_jugador?.AplicarSacudida(factorDist * 0.75f * Mathf.Clamp(Mathf.Sqrt(escalaBlast), 1.0f, 2.2f));
		}

		// 3. VFX de bola de fuego + nube densa de polvo / hongo colosal de combustible
		if (esColosalGas)
		{
			// ExplosionGasolineraVfx maneja las icospheres facetadas, onda de 50m, escombros cinemáticos e incendio 4 min.
			// Añadimos solo el destello naranja extra para bañar de luz las fachadas low poly de La Coromoto.
			CrearFlashLuzTemporal(centro + Vector3.Up * 5.0f, 88.0f, 20.0f, 0.55f);
		}
		else
		{
			if (esAtaqueSatelite || origen == OrigenExplosion.BombonaGas || radio >= 9.2f)
			{
				CrearOndaChoqueHorizontal(centro + Vector3.Up * 0.45f, radio * 1.25f, 0.46f);
				CrearFlashLuzTemporal(centro + Vector3.Up * 3.0f, esAtaqueSatelite ? 52.0f : 38.0f, esAtaqueSatelite ? 12.0f : 9.5f, esAtaqueSatelite ? 0.62f : 0.42f);
			}
			CrearPuffVfx(centro, Vector3.Up * (1.5f * escalaBlast), 0.8f * escalaBlast, radio * 0.90f, 0.28f * Mathf.Sqrt(escalaBlast), new Color(1.0f, 0.56f, 0.12f, 0.94f), true);
			CrearPuffVfx(centro + Vector3.Up * 0.5f, Vector3.Up * (2.5f * escalaBlast), 0.6f * escalaBlast, radio * 0.60f, 0.20f * Mathf.Sqrt(escalaBlast), new Color(1.0f, 0.92f, 0.48f, 0.96f), true);
			if (escalaBlast > 1.35f)
			{
				CrearPuffVfx(centro + Vector3.Up * 1.4f, Vector3.Up * (4.2f * escalaBlast), 1.0f * escalaBlast, radio * 1.08f, 0.42f * escalaBlast, new Color(1.0f, 0.42f, 0.08f, 0.86f), true);
			}

			int numHumos = enAr ? Math.Min(4, 3 + c4Total / 3) : Math.Min(12, 6 + c4Total);
			for (int i = 0; i < numHumos; i++)
			{
				Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.2, 1.2), (float)GD.RandRange(-1.0, 1.0)).Normalized();
				CrearPuffVfx(
					centro + dir * (float)GD.RandRange(0.4, 2.2 * escalaBlast),
					dir * (float)GD.RandRange(2.5, 5.5) * escalaBlast + Vector3.Up * (2.2f * escalaBlast),
					1.2f * Mathf.Sqrt(escalaBlast),
					(float)GD.RandRange(4.0, 7.2) * escalaBlast,
					(float)GD.RandRange(1.1, 1.9) * Mathf.Sqrt(escalaBlast),
					new Color(0.55f, 0.50f, 0.44f, 0.72f),
					false
				);
			}
		}

		// 4. Aplicar daño a todas las piezas estructurales dentro del radio
		float radioSq = radio * radio;
		var afectados = new HashSet<EdificioDestructible>();
		bool huboDestruccion = false;

		if (_mundo != null && !enAr)
		{
			foreach (var ed in _mundo.ObtenerEdificiosDestructibles())
			{
				if (ed == null || !IsInstanceValid(ed)) continue;
				// Filtro rápido por AABB 2D del edificio
				var r = ed.Registro;
				if (centro.X < r.MinX - radio - 2.0f || centro.X > r.MaxX + radio + 2.0f) continue;
				if (centro.Z < r.MinZ - radio - 2.0f || centro.Z > r.MaxZ + radio + 2.0f) continue;

				// Arrancar/dañar puertas propias del edificio destructible (antes quedaban intactas frente a RPG/ATGM!)
				ed.AplicarExplosionAPuertasPropias(centro, radio, danoMax, fuerzaImpulso, this);

				foreach (var pz in ed.ObtenerPiezas())
				{
					if (pz == null || !IsInstanceValid(pz) || pz.Destruida) continue;

					Vector3 delta = pz.GlobalPosition - centro;
					float halfExt = Mathf.Min(2.8f, pz.TamanoAprox.Length() * 0.36f);
					float distCentro = delta.Length();
					float dist = Mathf.Max(0.0f, distCentro - halfExt);
					if (dist > radio) continue;

					float falloff = 1.0f - (dist / radio);
					float dano = danoEstBase * (0.30f + 0.70f * falloff);
					Vector3 dirEmpuje = distCentro > 0.1f ? (delta / distCentro) : Vector3.Up;
					Vector3 imp = (dirEmpuje + Vector3.Up * 0.45f).Normalized() * (fuerzaImpulso * (0.4f + 0.6f * falloff));

					if (pz.RecibirDano(dano, centro, imp, this, evaluarColapso: false))
					{
						huboDestruccion = true;
					}
					afectados.Add(ed);
				}
			}
		}

		if (huboDestruccion)
		{
			_jugador?.MostrarConfirmacionImpacto(true);
		}

		// 4B. Daño explosivo radial a NPCs, enemigos AR procedurales y (solo fuera de AR) props de la ciudad
		_combate?.AplicarExplosionAEnemigos(centro, radio, danoMax, fuerzaImpulso);
		_mundo?.ModoAr?.AplicarExplosionAEnemigosAr(centro, radio, danoMax, fuerzaImpulso);
		if (!enAr)
		{
			if (!esColosalGas)
			{
				_mundo?.Ambientacion?.AplicarExplosionACarros(centro, radio, danoMax, this);
				_mundo?.Ambientacion?.AplicarExplosionAEstaciones(centro, radio, danoMax, this);
				_mundo?.Ambientacion?.AplicarExplosionAArbolesYPostes(centro, radio, danoMax, this);
				_mundo?.Ambientacion?.AplicarExplosionATechos(centro, radio, danoMax, fuerzaImpulso, this);
			}
			_mundo?.Ambientacion?.ActivarPanicoPorExplosion(centro, radio, origen);
			_mundo?.MinasGrill?.NotificarExplosion(centro, radio);
			_mundo?.HitosCoromoto?.NotificarExplosion(centro, radio);
			_mundo?.DirectorMision?.NotificarExplosionMision(centro, radio);
			_mundo?.Vehiculos?.AplicarExplosionAVehiculos(centro, radio, danoMax, fuerzaImpulso, this, origen, vehiculoOrigen);
			_mundo?.ParqueSantos?.AplicarExplosionAReja(centro, radio, danoMax, fuerzaImpulso, this);
			_mundo?.ParqueSantos?.AplicarExplosionAMobiliario(centro, radio, danoMax, fuerzaImpulso, this);
			_mundo?.Estadios?.AplicarExplosion(centro, radio, danoMax, fuerzaImpulso, this);
			_mundo?.Senalizacion?.AplicarExplosionAPostes(centro, radio, this);
			AplicarExplosionATanquesAguaDinamicos(centro, radio, danoMax, fuerzaImpulso);
		}

		var tanques = _mundo?.ObtenerTanques();
		if (tanques != null && origen != OrigenExplosion.Carro)
		{
			float reach = esColosalGas ? 22.0f : ((origen == OrigenExplosion.Granada || origen == OrigenExplosion.GranadaAt) ? 4.6f : 5.8f);
			float reachSq = reach * reach;
			TanqueT72.TipoImpactoAntitanque tipoT = origen switch
			{
				OrigenExplosion.Granada => TanqueT72.TipoImpactoAntitanque.GranadaFrag,
				OrigenExplosion.GranadaAt => TanqueT72.TipoImpactoAntitanque.GranadaRkg3,
				OrigenExplosion.C4 => TanqueT72.TipoImpactoAntitanque.MinaC4,
				OrigenExplosion.CoheteRpg => TanqueT72.TipoImpactoAntitanque.CoheteRpg,
				OrigenExplosion.CanonTanque => TanqueT72.TipoImpactoAntitanque.CoheteRpg,
				OrigenExplosion.Atgm => TanqueT72.TipoImpactoAntitanque.MisilAtgm,
				OrigenExplosion.GasolineraColosal => TanqueT72.TipoImpactoAntitanque.MisilAtgm,
				OrigenExplosion.AtaqueSatelite => TanqueT72.TipoImpactoAntitanque.MisilAtgm,
				_ => TanqueT72.TipoImpactoAntitanque.GranadaFrag
			};
			float c4Equiv = esColosalGas ? 4.0f : Mathf.Max(1.0f, c4Total);
			foreach (var t in tanques)
			{
				if (t == null || !IsInstanceValid(t) || t.Destruido) continue;
				Vector3 refT = t.GlobalPosition + Vector3.Up * 1.3f;
				if (centro.DistanceSquaredTo(refT) <= reachSq)
				{
					t.RecibirImpactoTactico(centro, (refT - centro).Normalized(), tipoT, c4Equiv);
				}
			}
		}

		// 4C. Daño explosivo físico real a Motos Urbanas dentro del radio de onda (intactas y destruidas vuelan en pedazos!)
		var motosExp = _mundo?.ObtenerMotos();
		if (motosExp != null)
		{
			bool esExpPesada = origen == OrigenExplosion.CoheteRpg || origen == OrigenExplosion.Atgm || origen == OrigenExplosion.C4
				|| origen == OrigenExplosion.Granada || origen == OrigenExplosion.GranadaAt || origen == OrigenExplosion.CanonTanque
				|| origen == OrigenExplosion.GasolineraColosal || origen == OrigenExplosion.AtaqueSatelite;
			float radioMoto = esColosalGas ? 24.0f : Mathf.Max(radio * 1.15f, 6.0f);
			float radioMotoSq = radioMoto * radioMoto;
			for (int i = motosExp.Count - 1; i >= 0; i--)
			{
				var m = motosExp[i];
				if (m == null || !IsInstanceValid(m)) continue;
				Vector3 refM = m.GlobalPosition + Vector3.Up * 0.65f;
				float dSq = centro.DistanceSquaredTo(refM);
				if (dSq > radioMotoSq) continue;
				float dist = Mathf.Sqrt(dSq);
				float falloff = Mathf.Clamp(1.0f - (dist / radioMoto), 0.15f, 1.0f);
				float danoMoto = danoMax * falloff * 0.95f;
				Vector3 emp = (refM - centro);
				emp = (emp.LengthSquared() > 0.01f ? emp.Normalized() : Vector3.Up) * (fuerzaImpulso * falloff * 0.9f);
				if (esExpPesada && dist <= Mathf.Max(3.6f, radio * 0.72f))
				{
					m.VolarEnPedazosPorExplosivo(centro, emp);
				}
				else if (!m.Destruida)
				{
					m.RecibirDano(danoMoto, centro, emp, MotoUrbana.TipoDanoMoto.Explosion, desdeRed: false, origenAtacante: centro);
				}
			}
		}

		// 4D. Consecuencias físicas reales al avatar local (onda expansiva + esquirlas + cobertura de paredes + bombardeo satelital)
		AplicarExplosionAJugador(centro, radio, danoMax, fuerzaImpulso, origen);

		// 4E. Focos de incendio persistentes dejados por explosiones calientes/combustibles
		if (esAtaqueSatelite)
		{
			RegistrarZonaFuego(centro, radio: 6.5f, duracion: 24.0f, intensidad: 1.45f, fuente: "incendio de bombardeo satelital");
		}
		else if (origen == OrigenExplosion.Carro)
		{
			RegistrarZonaFuego(centro, radio: 3.9f, duracion: 32.0f, intensidad: 1.25f, fuente: "carro incendiado");
		}
		else if (origen == OrigenExplosion.BombonaGas)
		{
			RegistrarZonaFuego(centro, radio: 5.2f, duracion: 22.0f, intensidad: 1.45f, fuente: "fuga de gas en llamas");
		}
		else if (origen == OrigenExplosion.C4 || origen == OrigenExplosion.CoheteRpg || origen == OrigenExplosion.Atgm || origen == OrigenExplosion.CanonTanque)
		{
			RegistrarZonaFuego(centro, radio: 2.8f, duracion: 10.5f, intensidad: 0.95f, fuente: "fuego de explosión");
		}

		// 5. Evaluar estabilidad y posibles derrumbes en cadena de cada edificio afectado
		foreach (var ed in afectados)
		{
			if (ed != null && IsInstanceValid(ed))
			{
				ed.EvaluarIntegridad(this);
			}
		}

		// 5B. Revertir al chunk estático los edificios cuyo borde solo rozó el radio pero quedaron 100% intactos
		_mundo?.RevertirDestructiblesIntactos(recienConvertidos);

		// 6. Empujar escombros existentes cercanos con la onda expansiva
		foreach (var esc in _escombros)
		{
			if (!PuedeAplicarImpulsoFisico(esc.Cuerpo)) continue;
			Vector3 delta = esc.Cuerpo.GlobalPosition - centro;
			float dSq = delta.LengthSquared();
			if (dSq > radioSq * 1.4f) continue;

			float dist = Mathf.Max(0.5f, Mathf.Sqrt(dSq));
			esc.Cuerpo.Freeze = false;
			esc.Dormido = false;
			esc.Edad = 0.0f;
			Vector3 imp = (delta / dist + Vector3.Up * 0.55f).Normalized() * (fuerzaImpulso * 0.9f / (1.0f + dist * 0.25f));
			esc.Cuerpo.ApplyCentralImpulse(imp * esc.Cuerpo.Mass);
		}
	}

	private static bool PuedeAplicarImpulsoFisico(RigidBody3D rb)
	{
		return rb != null && GodotObject.IsInstanceValid(rb) && rb.IsInsideTree() && !rb.IsQueuedForDeletion()
			&& PhysicsServer3D.BodyGetSpace(rb.GetRid()).IsValid;
	}

	public void NotificarDerrumbeEstructural(Vector3 centro, int pisos)
	{
		float distJugador = _jugador != null ? _jugador.GlobalPosition.DistanceTo(centro) : 10.0f;
		float factorDist = distJugador >= 170.0f
			? 0.0f
			: (1.0f / (1.0f + distJugador * 0.03f)) * Mathf.Clamp(1.0f - (distJugador - 110.0f) / 60.0f, 0.0f, 1.0f);
		if (factorDist > 0.08f)
		{
			_audio?.ReproducirDerrumbe(factorDist);
			_jugador?.AplicarSacudida(factorDist * (0.55f + pisos * 0.12f));
		}
		_combate?.AplicarDerrumbeAEnemigos(centro, 10.5f);

		// Aplastamiento físico por derrumbe estructural sobre el jugador si quedó debajo o pegado al edificio
		if (_jugador != null && IsInstanceValid(_jugador) && !_jugador.EstaMuerto && !_jugador.EnModoDron && !_jugador.EnTanque)
		{
			float radioDerrumbe = 10.5f + pisos * 0.75f;
			Vector3 posJ = _jugador.GlobalPosition + Vector3.Up * 1.0f;
			Vector3 delta = posJ - centro;
			float dist = delta.Length();
			if (dist < radioDerrumbe)
			{
				float prox = 1.0f - (dist / radioDerrumbe);
				float dano = Mathf.Clamp(prox * (68.0f + pisos * 14.0f), 14.0f, 118.0f);
				Vector3 dir = dist > 0.2f ? (delta / dist) : Vector3.Up;
				Vector3 emp = new Vector3(dir.X, 0.35f, dir.Z).Normalized() * (6.0f + prox * 11.0f);
				_jugador.RecibirImpactoEscombro(dano, centro, emp, "¡TE APLASTÓ UN DERRUMBE!");
			}
		}

		var motosDerr = _mundo?.ObtenerMotos();
		if (motosDerr != null)
		{
			for (int i = motosDerr.Count - 1; i >= 0; i--)
			{
				var m = motosDerr[i];
				if (m == null || !IsInstanceValid(m) || m.Destruida) continue;
				if (m.GlobalPosition.DistanceSquaredTo(centro) <= 9.5f * 9.5f)
				{
					m.RecibirDano(240.0f, centro, Vector3.Down * 12.0f, MotoUrbana.TipoDanoMoto.Explosion, desdeRed: false, origenAtacante: centro);
				}
			}
		}

		// Gran polvareda al caer el edificio
		for (int i = 0; i < 5; i++)
		{
			Vector3 off = new Vector3((float)GD.RandRange(-4.5, 4.5), (float)GD.RandRange(0.5, 3.0), (float)GD.RandRange(-4.5, 4.5));
			CrearPuffVfx(
				centro + off,
				new Vector3(off.X * 0.5f, (float)GD.RandRange(1.8, 3.8), off.Z * 0.5f),
				2.2f,
				(float)GD.RandRange(7.5, 11.5),
				(float)GD.RandRange(1.6, 2.4),
				new Color(0.62f, 0.56f, 0.49f, 0.68f),
				false
			);
		}
	}

	// -----------------------------------------------------------------------
	// 5. Generador de Escombros Jolt Physics con presupuesto controlado (Intel HD 4600)
	// -----------------------------------------------------------------------
	public void GenerarEscombrosDePieza(PiezaEstructural pieza, Vector3 origenFuerza, Vector3 impulsoBase)
	{
		Vector3 centro = pieza.GlobalPosition;
		DespertarEscombrosEnArea(centro, Mathf.Max(4.8f, pieza.TamanoAprox.Length() + 2.5f));
		int cantidad = pieza.Tipo == TipoPiezaEstructural.Losa ? 3 : 4;
		Material mat = (pieza.Tipo == TipoPiezaEstructural.Pared) ? _matLadrilloRojo : _matEscombroConcreto;

		for (int i = 0; i < cantidad; i++)
		{
			Vector3 tam = pieza.Tipo == TipoPiezaEstructural.Losa
				? new Vector3((float)GD.RandRange(0.65, 1.35), 0.28f, (float)GD.RandRange(0.65, 1.35))
				: new Vector3((float)GD.RandRange(0.32, 0.72), (float)GD.RandRange(0.26, 0.58), (float)GD.RandRange(0.24, 0.44));

			Vector3 jitter = new Vector3((float)GD.RandRange(-0.9, 0.9), (float)GD.RandRange(-0.8, 0.8), (float)GD.RandRange(-0.9, 0.9));
			Vector3 pos = centro + jitter;

			Vector3 dir = (pos - origenFuerza);
			if (dir.LengthSquared() < 0.04f) dir = Vector3.Up;
			dir = dir.Normalized();

			Vector3 vel = impulsoBase * (float)GD.RandRange(0.55, 1.15)
				+ dir * (float)GD.RandRange(2.0, 5.5)
				+ Vector3.Up * (float)GD.RandRange(1.0, 4.0);

			SpawnEscombroCaja(pos, tam, mat, vel, masa: tam.X * tam.Y * tam.Z * 60.0f);
		}

		// Pequeña nube de polvo al romperse el panel
		CrearPuffVfx(centro, Vector3.Up * 1.4f, 0.7f, 2.8f, 0.75f, new Color(0.66f, 0.58f, 0.50f, 0.62f), false);
	}

	public void ConvertirPiezaEnEscombroCayendo(PiezaEstructural pieza, Vector3 empujeInicial)
	{
		DespertarEscombrosEnArea(pieza.GlobalPosition, Mathf.Max(4.8f, pieza.TamanoAprox.Length() + 2.5f));
		Vector3 tam = new Vector3(
			Mathf.Clamp(pieza.TamanoAprox.X * 0.75f, 0.45f, 2.6f),
			Mathf.Clamp(pieza.TamanoAprox.Y * 0.75f, 0.26f, 2.2f),
			Mathf.Clamp(pieza.TamanoAprox.Z * 0.75f, 0.30f, 2.6f)
		);
		Material mat = (pieza.Tipo == TipoPiezaEstructural.Pared) ? _matLadrilloRojo : _matEscombroConcreto;
		SpawnEscombroCaja(pieza.GlobalPosition, tam, mat, empujeInicial, masa: Mathf.Clamp(tam.X * tam.Y * tam.Z * 40.0f, 4.0f, 45.0f));
	}

	private void SpawnEscombroCaja(Vector3 pos, Vector3 tam, Material mat, Vector3 velocidadInicial, float masa, int nivelCorte = 0, string tipoMaterial = "")
	{
		// Reciclar el escombro más antiguo si alcanzamos el presupuesto de Intel HD 4600
		while (_escombros.Count >= MaxEscombrosActivos)
		{
			var viejo = _escombros.Dequeue();
			if (viejo.Cuerpo != null && IsInstanceValid(viejo.Cuerpo))
			{
				viejo.Cuerpo.QueueFree();
			}
		}

		var rb = new RigidBody3D
		{
			Position = pos,
			Mass = Mathf.Clamp(masa, 1.0f, 45.0f),
			LinearVelocity = velocidadInicial,
			AngularVelocity = new Vector3((float)GD.RandRange(-6.0, 6.0), (float)GD.RandRange(-6.0, 6.0), (float)GD.RandRange(-6.0, 6.0)),
			LinearDamp = 0.25f,
			AngularDamp = 0.35f
		};

		string tipoRes = !string.IsNullOrEmpty(tipoMaterial)
			? tipoMaterial
			: (mat == _matEscombroMadera || mat == _matTroncoArbol ? "madera"
				: (mat == _matEscombroElectro ? "metal"
					: (mat == _matEscombroTanqueAzul || mat == _matEscombroTanqueNegro ? "plastico" : "concreto")));
		Color colMat = mat is StandardMaterial3D sm ? sm.AlbedoColor : new Color(0.55f, 0.54f, 0.52f);
		rb.SetMeta("es_escombro_interactivo", true);
		rb.SetMeta("escombro_forma", "caja");
		rb.SetMeta("escombro_tipo", tipoRes);
		rb.SetMeta("escombro_nivel", nivelCorte);
		rb.SetMeta("escombro_tam", tam);
		rb.SetMeta("escombro_color", colMat);

		rb.AddChild(new MeshInstance3D
		{
			Mesh = MallaCuboUnitario,
			Scale = tam,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = GestorGraficosMaracay.EsGpuIntegradaActual ? 95.0f : 165.0f
		});
		rb.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = tam }
		});

		AddChild(rb);
		_escombros.Enqueue(new EscombroInfo { Cuerpo = rb, Edad = 0.0f, Dormido = false, HalfY = Mathf.Max(0.14f, tam.Y * 0.5f) });
	}

	public void CrearEscombrosExplosionCarro(Vector3 centro, Color? colorPintura = null, bool esAutobus = false, bool voladuraTotal = false)
	{
		Color colBase = colorPintura ?? new Color(0.55f, 0.22f, 0.16f);
		Color colPanelQuemado = new Color(colBase.R * 0.65f + 0.08f, colBase.G * 0.65f + 0.06f, colBase.B * 0.65f + 0.05f);
		var matPanel = new StandardMaterial3D { AlbedoColor = colPanelQuemado, Roughness = 0.72f, Metallic = 0.30f };
		var matCaucho = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.11f, 0.12f), Roughness = 0.88f, Metallic = 0.08f };
		var matBrasa = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.32f, 0.18f, 0.12f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.36f, 0.06f),
			EmissionEnergyMultiplier = 1.6f,
			Roughness = 0.85f
		};

		// Llantas/cauchos saliendo disparados y girando por el aire
		int numRuedas = voladuraTotal ? (esAutobus ? 4 : 3) : (esAutobus ? 3 : 2);
		for (int w = 0; w < numRuedas; w++)
		{
			Vector3 dirW = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.75, 1.75), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			float velW = voladuraTotal ? (float)GD.RandRange(12.0, 21.0) : (float)GD.RandRange(9.5, 16.5);
			SpawnEscombroCilindro(centro + dirW * 0.85f, esAutobus ? 0.36f : 0.28f, 0.24f, matCaucho, dirW * velW, masa: 9.0f);
		}

		// Paneles de carrocería (capó, puertas, techo, defensas) en el color del auto + chatarra incandescente
		int numPiezas = voladuraTotal ? (esAutobus ? 12 : 9) : (esAutobus ? 8 : 6);
		for (int i = 0; i < numPiezas; i++)
		{
			bool esPanel = (i % 2 == 0);
			Vector3 tam = esPanel
				? new Vector3((float)GD.RandRange(0.55, voladuraTotal ? 1.35 : 1.15), 0.10f, (float)GD.RandRange(0.45, voladuraTotal ? 1.15 : 0.95))
				: new Vector3((float)GD.RandRange(0.28, 0.72), (float)GD.RandRange(0.16, 0.38), (float)GD.RandRange(0.28, 0.68));
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.65, 1.95), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			Material matP = esPanel ? matPanel : ((i % 3 == 1) ? matBrasa : MaterialConcretoDanado);
			float velP = voladuraTotal ? (float)GD.RandRange(11.0, 22.5) : (float)GD.RandRange(8.5, 17.5);
			SpawnEscombroCaja(centro + dir * 0.65f, tam, matP, dir * velP, masa: esPanel ? 7.5f : 5.5f);
		}

		// Bola de fuego densa + chispazos radiales inconfundibles de explosión vehicular
		float sc = (esAutobus ? 1.55f : 1.0f) * (voladuraTotal ? 1.28f : 1.0f);
		CrearPuffVfx(centro, Vector3.Up * 3.4f * sc, 0.95f * sc, 6.2f * sc, 0.44f, new Color(1.0f, 0.88f, 0.38f, 0.98f), true);
		CrearPuffVfx(centro + Vector3.Up * 0.6f, Vector3.Up * 4.8f * sc, 1.3f * sc, 8.2f * sc, 0.66f, new Color(1.0f, 0.42f, 0.06f, 0.96f), true);
		CrearPuffVfx(centro + Vector3.Up * 1.2f, Vector3.Up * 5.5f * sc, 1.6f * sc, 9.8f * sc, 1.65f, new Color(0.14f, 0.14f, 0.15f, 0.80f), false);
	}

	/// <summary>
	/// Lanza vigas de acero, planchas del techo canopy, franja roja y columnas destrozadas al explotar una estación de servicio.
	/// </summary>
	public void CrearEscombrosEstacionGasolina(Vector3 centro, Basis rot, float largo, float ancho, float alto)
	{
		var matTechoQuemado = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.74f, 0.70f), Roughness = 0.62f, Metallic = 0.28f };
		var matFranjaRoja = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.12f, 0.10f), Roughness = 0.55f, Metallic = 0.25f };
		var matAceroCarbon = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Roughness = 0.70f, Metallic = 0.45f };

		bool esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		int numPlanchas = esMovil ? 10 : 16;

		// Planchas gigantes del techo canopy + fascia roja volando por los aires
		for (int i = 0; i < numPlanchas; i++)
		{
			float lx = (float)GD.RandRange(-largo * 0.45f, largo * 0.45f);
			float lz = (float)GD.RandRange(-ancho * 0.45f, ancho * 0.45f);
			Vector3 pos = centro + rot * new Vector3(lx, alto + (float)GD.RandRange(-0.4f, 0.5f), lz);

			bool esRoja = (i % 3 == 0);
			bool esViga = (i % 4 == 1);
			Vector3 tam = esViga
				? new Vector3((float)GD.RandRange(2.4, 4.4), 0.34f, 0.42f)
				: new Vector3((float)GD.RandRange(1.8, 3.6), 0.26f, (float)GD.RandRange(1.4, 2.8));

			Vector3 dirOut = (pos - centro);
			dirOut.Y = 0.0f;
			dirOut = dirOut.LengthSquared() > 0.05f ? dirOut.Normalized() : Vector3.Right;
			Vector3 vel = dirOut * (float)GD.RandRange(10.0, 24.0) + Vector3.Up * (float)GD.RandRange(12.0, 26.0);

			SpawnEscombroCaja(pos, tam, esRoja ? matFranjaRoja : (esViga ? matAceroCarbon : matTechoQuemado), vel, masa: 26.0f);
		}

		// Secciones superiores de las 4 columnas metálicas arrancadas
		foreach (float cxOff in new[] { -largo * 0.32f, largo * 0.32f })
		{
			foreach (float czOff in new[] { -ancho * 0.36f, ancho * 0.36f })
			{
				Vector3 posCol = centro + rot * new Vector3(cxOff, alto * 0.62f, czOff);
				Vector3 dirC = (posCol - centro);
				dirC.Y = 0.0f;
				dirC = dirC.LengthSquared() > 0.05f ? dirC.Normalized() : Vector3.Forward;
				Vector3 velC = dirC * (float)GD.RandRange(11.0, 19.0) + Vector3.Up * (float)GD.RandRange(9.0, 17.0);
				SpawnEscombroCaja(posCol, new Vector3(0.46f, 2.8f, 0.46f), matAceroCarbon, velC, masa: 32.0f);
			}
		}
	}

	public void CrearOndaChoqueHorizontal(Vector3 centro, float radioFinal, float duracion)
	{
		var mat = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.78f, 0.44f, 0.85f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		var nodo = new MeshInstance3D
		{
			Name = "OndaChoqueColosal",
			Mesh = new TorusMesh { InnerRadius = 0.86f, OuterRadius = 1.0f, Rings = 24, RingSegments = 6 },
			Position = centro,
			Scale = new Vector3(2.0f, 0.6f, 2.0f),
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		AddChild(nodo);
		_ondasChoque.Add(new OndaChoqueVfx
		{
			Nodo = nodo,
			Mat = mat,
			Edad = 0.0f,
			Duracion = Mathf.Max(0.2f, duracion),
			EscalaFinal = radioFinal
		});
	}

	public void CrearFlashLuzTemporal(Vector3 centro, float alcance, float energia, float duracion)
	{
		var luz = new OmniLight3D
		{
			Name = "FlashExplosionColosal",
			Position = centro,
			LightColor = new Color(1.0f, 0.64f, 0.22f),
			LightEnergy = energia,
			OmniRange = alcance,
			OmniAttenuation = 1.15f,
			ShadowEnabled = false
		};
		AddChild(luz);
		_lucesFlash.Add(new LuzFlashTemporal
		{
			Luz = luz,
			Edad = 0.0f,
			Duracion = Mathf.Max(0.15f, duracion),
			EnergiaIni = energia
		});
	}

	public void CrearEscombrosArbol(Vector3 centro, Color colCopa)
	{
		// Nube de hojas / flores del color real de la copa (samán verde, apamate rosado o araguaney amarillo)
		for (int i = 0; i < 6; i++)
		{
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.25, 1.35), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			CrearPuffVfx(centro + dir * 0.8f, dir * 3.8f + Vector3.Up * 1.8f, 0.85f, 3.3f, 1.20f,
				new Color(colCopa.R, colCopa.G, colCopa.B, 0.88f), false);
		}

		// 3 troncos/ramas cilíndricas de madera (corteza marrón real, jamás ladrillo!)
		for (int i = 0; i < 3; i++)
		{
			float largo = (float)GD.RandRange(0.70, 1.35);
			float radio = (float)GD.RandRange(0.09, 0.15);
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.45, 1.35), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			SpawnEscombroCilindro(centro + dir * 0.45f, radio, largo, _matTroncoArbol, dir * (float)GD.RandRange(4.2, 9.2), masa: 5.5f);
		}

		// 2 matas/ramas con follaje del color de la copa del árbol
		var matHoja = CrearMat(colCopa, 0.92f);
		for (int i = 0; i < 2; i++)
		{
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.35, 1.25), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			SpawnEscombroFollaje(centro + Vector3.Up * 0.6f + dir * 0.55f, (float)GD.RandRange(0.85, 1.30), matHoja, dir * (float)GD.RandRange(3.5, 7.5));
		}
	}

	private void SpawnEscombroCilindro(Vector3 pos, float radio, float largo, Material mat, Vector3 velocidadInicial, float masa, int nivelCorte = 0)
	{
		while (_escombros.Count >= MaxEscombrosActivos)
		{
			var viejo = _escombros.Dequeue();
			if (viejo.Cuerpo != null && IsInstanceValid(viejo.Cuerpo)) viejo.Cuerpo.QueueFree();
		}

		var rb = new RigidBody3D
		{
			Position = pos,
			Mass = Mathf.Clamp(masa, 1.0f, 35.0f),
			LinearVelocity = velocidadInicial,
			AngularVelocity = new Vector3((float)GD.RandRange(-5.5, 5.5), (float)GD.RandRange(-5.5, 5.5), (float)GD.RandRange(-5.5, 5.5)),
			LinearDamp = 0.28f,
			AngularDamp = 0.38f
		};
		Color colMat = mat is StandardMaterial3D sm ? sm.AlbedoColor : new Color(0.36f, 0.24f, 0.14f);
		rb.SetMeta("es_escombro_interactivo", true);
		rb.SetMeta("escombro_forma", "cilindro");
		rb.SetMeta("escombro_tipo", "madera");
		rb.SetMeta("escombro_nivel", nivelCorte);
		rb.SetMeta("escombro_tam", new Vector3(radio, largo, radio));
		rb.SetMeta("escombro_color", colMat);
		rb.AddChild(new MeshInstance3D
		{
			Mesh = _mallaTroncoEscombro,
			Scale = new Vector3(radio / 0.125f, largo, radio / 0.125f),
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		rb.AddChild(new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = radio, Height = largo }
		});
		AddChild(rb);
		_escombros.Enqueue(new EscombroInfo { Cuerpo = rb, Edad = 0.0f, Dormido = false, HalfY = Mathf.Max(0.15f, largo * 0.5f) });
	}

	private void SpawnEscombroFollaje(Vector3 pos, float escala, Material mat, Vector3 velocidadInicial, int nivelCorte = 0)
	{
		while (_escombros.Count >= MaxEscombrosActivos)
		{
			var viejo = _escombros.Dequeue();
			if (viejo.Cuerpo != null && IsInstanceValid(viejo.Cuerpo)) viejo.Cuerpo.QueueFree();
		}

		var rb = new RigidBody3D
		{
			Position = pos,
			Mass = Mathf.Max(0.6f, 1.6f * escala),
			LinearVelocity = velocidadInicial,
			AngularVelocity = new Vector3((float)GD.RandRange(-4.0, 4.0), (float)GD.RandRange(-4.0, 4.0), (float)GD.RandRange(-4.0, 4.0)),
			LinearDamp = 0.45f,
			AngularDamp = 0.55f
		};
		Color colMat = mat is StandardMaterial3D sm ? sm.AlbedoColor : new Color(0.25f, 0.72f, 0.30f);
		rb.SetMeta("es_escombro_interactivo", true);
		rb.SetMeta("escombro_forma", "follaje");
		rb.SetMeta("escombro_tipo", "follaje");
		rb.SetMeta("escombro_nivel", nivelCorte);
		rb.SetMeta("escombro_tam", new Vector3(escala, escala, escala));
		rb.SetMeta("escombro_color", colMat);
		rb.AddChild(new MeshInstance3D
		{
			Mesh = _mallaFollajeEscombro,
			Scale = Vector3.One * escala,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		rb.AddChild(new CollisionShape3D
		{
			Shape = new SphereShape3D { Radius = 0.28f * escala }
		});
		AddChild(rb);
		_escombros.Enqueue(new EscombroInfo { Cuerpo = rb, Edad = 0.0f, Dormido = false, HalfY = Mathf.Max(0.20f, 0.28f * escala) });
	}

	/// <summary>
	/// Re-golpear o re-cortar en el aire (o en el suelo) cualquier trozo/tronco/follaje/escombro desprendido:
	/// - Con filo (Katana, Motosierra, Cuchillo): parte el pedazo en 2 sub-mitades reales que salen volando a los lados (o lo pulveriza si ya era sub-mitad).
	/// - Con golpe contundente (Puños, Patadas, Palanca) o disparo: lo batea con impulso explosivo o lo hace estallar en partículas si es golpe pesado.
	/// </summary>
	public bool ProcesarImpactoEnEscombro(RigidBody3D rb, Vector3 hitPos, Vector3 dirGolpe, bool esCorte, bool esPesado, bool esDisparo, out bool fueAereo, out bool partido)
	{
		fueAereo = false;
		partido = false;
		if (rb == null || !IsInstanceValid(rb) || !rb.HasMeta("es_escombro_interactivo")) return false;
		if (rb.HasMeta("escombro_cortado_ya")) return false;

		Vector3 pos = rb.GlobalPosition;
		float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) : 0.0f;
		fueAereo = (pos.Y - ySuelo) > 0.34f || rb.LinearVelocity.LengthSquared() > 2.0f;

		// Si golpeas/cortas una pila de madera apilada del concurso en el suelo, TODA la pila salta al aire en abanico!
		if (rb.HasMeta("escombro_pila_concurso") && !fueAereo)
		{
			rb.RemoveMeta("escombro_pila_concurso");
			Vector3 fwdPop = dirGolpe.LengthSquared() > 0.001f ? dirGolpe.Normalized() : Vector3.Forward;
			Vector3 sidePop = fwdPop.Cross(Vector3.Up);
			sidePop = sidePop.LengthSquared() > 0.001f ? sidePop.Normalized() : Vector3.Right;
			int kPop = 0;
			foreach (var otro in _escombros)
			{
				var orb = otro?.Cuerpo;
				if (orb == null || !IsInstanceValid(orb) || orb == rb || !orb.HasMeta("escombro_pila_concurso")) continue;
				if (orb.GlobalPosition.DistanceSquaredTo(pos) > 2.4f * 2.4f) continue;
				orb.RemoveMeta("escombro_pila_concurso");
				orb.Freeze = false;
				orb.Sleeping = false;
				otro.Dormido = false;
				otro.Edad = 0.0f;
				float lat = ((kPop % 2 == 0) ? 1.0f : -1.0f) * (0.65f + (kPop * 0.25f));
				orb.LinearVelocity = Vector3.Up * (float)GD.RandRange(7.4, 9.5) + fwdPop * (float)GD.RandRange(0.6, 1.5) + sidePop * lat;
				orb.AngularVelocity = new Vector3((float)GD.RandRange(-4.5, 4.5), (float)GD.RandRange(-3.5, 3.5), (float)GD.RandRange(-4.5, 4.5));
				kPop++;
			}
		}

		string forma = rb.HasMeta("escombro_forma") ? rb.GetMeta("escombro_forma").AsString() : "caja";
		string tipo = rb.HasMeta("escombro_tipo") ? rb.GetMeta("escombro_tipo").AsString() : "concreto";
		int nivel = rb.HasMeta("escombro_nivel") ? rb.GetMeta("escombro_nivel").AsInt32() : 0;
		Vector3 tam = rb.HasMeta("escombro_tam") ? rb.GetMeta("escombro_tam").AsVector3() : new Vector3(0.4f, 0.4f, 0.4f);
		Color colBase = rb.HasMeta("escombro_color") ? rb.GetMeta("escombro_color").AsColor() : new Color(0.55f, 0.54f, 0.52f);

		Vector3 fwd = dirGolpe.LengthSquared() > 0.001f ? dirGolpe.Normalized() : Vector3.Forward;
		Vector3 side = fwd.Cross(Vector3.Up);
		side = side.LengthSquared() > 0.001f ? side.Normalized() : Vector3.Right;

		bool esMetal = tipo == "metal";
		bool esVidrio = tipo == "vidrio";
		Color colVfx = esCorte && !esDisparo
			? (esMetal ? new Color(1.0f, 0.88f, 0.30f, 0.95f) : new Color(colBase.R, colBase.G, colBase.B, 0.92f))
			: new Color(colBase.R, colBase.G, colBase.B, 0.86f);

		// Partir o pulverizar si es filo (Katana / Motosierra / Cuchillo) o golpe pesado sobre material frágil/madera/follaje
		bool debePartir = esCorte || (esPesado && (tipo == "follaje" || tipo == "vidrio" || tipo == "madera" || tipo == "plastico"));

		if (debePartir)
		{
			rb.SetMeta("escombro_cortado_ya", true);
			Vector3 velBase = rb.LinearVelocity * 0.35f + fwd * (esPesado ? 6.8f : 4.8f) + Vector3.Up * (fueAereo ? 3.2f : 2.6f);

			// Destello de corte y nube de astillas/pétalos/cristales
			if (esCorte)
			{
				CrearPuffVfx(hitPos, Vector3.Up * 1.1f + fwd * 1.4f, 0.14f, 0.62f, 0.22f, new Color(0.32f, 1.0f, 0.64f, 0.95f), true);
			}
			int nPuffs = tipo == "follaje" ? 5 : 3;
			for (int i = 0; i < nPuffs; i++)
			{
				Vector3 dP = (fwd * 0.5f + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.2, 1.1), (float)GD.RandRange(-1.0, 1.0))).Normalized();
				CrearPuffVfx(pos + dP * 0.12f, dP * (float)GD.RandRange(2.2, 5.2), 0.16f, 0.88f, 0.42f, colVfx, esMetal);
			}

			if (esVidrio) _audio?.ReproducirVidrioRoto(pos);
			else if (esMetal) _audio?.ReproducirChispaElectrica(pos);
			else _audio?.ReproducirImpacto();

			// Si es nivel 0 y suficientemente grande: dividir en 2 mitades reales que salen despedidas!
			bool puedeSubdividir = nivel == 0 && (forma == "follaje" ? tam.X >= 0.55f : (forma == "cilindro" ? tam.Y >= 0.48f : tam.Length() >= 0.42f));
			if (puedeSubdividir)
			{
				partido = true;
				Material matHijo = tipo == "madera" ? _matTroncoArbol : CrearMat(colBase, esMetal ? 0.45f : 0.90f);
				for (int s = -1; s <= 1; s += 2)
				{
					Vector3 offset = side * (0.16f * s);
					Vector3 velHijo = velBase + side * (s * (float)GD.RandRange(2.4, 4.4)) + Vector3.Up * (float)GD.RandRange(0.6, 1.8);
					if (forma == "cilindro")
					{
						SpawnEscombroCilindro(pos + offset, tam.X * 0.88f, tam.Y * 0.52f, matHijo, velHijo, rb.Mass * 0.48f, nivelCorte: 1);
					}
					else if (forma == "follaje")
					{
						SpawnEscombroFollaje(pos + offset, tam.X * 0.58f, matHijo, velHijo, nivelCorte: 1);
					}
					else
					{
						Vector3 tamH = new Vector3(
							Mathf.Max(0.12f, tam.X * 0.58f),
							Mathf.Max(0.12f, tam.Y * 0.72f),
							Mathf.Max(0.12f, tam.Z * 0.72f)
						);
						SpawnEscombroCaja(pos + offset, tamH, matHijo, velHijo, rb.Mass * 0.48f, nivelCorte: 1, tipoMaterial: tipo);
					}
				}
			}

			rb.QueueFree();
			return true;
		}
		else
		{
			// Bateo contundente en el aire (puños, patadas ligeras, bala): sale disparado girando con estela!
			rb.Freeze = false;
			rb.Sleeping = false;
			float fuerza = esDisparo ? 10.5f : (esPesado ? 14.5f : 9.8f);
			Vector3 imp = (fwd * fuerza + Vector3.Up * (fueAereo ? 4.8f : 3.6f)) * Mathf.Clamp(rb.Mass, 1.0f, 8.0f);
			rb.ApplyCentralImpulse(imp);
			rb.ApplyTorqueImpulse(side * (fuerza * 0.8f));
			CrearPuffVfx(hitPos, fwd * 2.4f + Vector3.Up * 1.1f, 0.14f, 0.58f, 0.28f, colVfx, esMetal);
			if (esMetal) _audio?.ReproducirChispaElectrica(pos);
			else _audio?.ReproducirImpacto();
			return true;
		}
	}

	/// <summary>
	/// Genera una pila de troncos y tablones de madera apilados (Concurso de Corte Aéreo):
	/// el primer golpe, corte o Patada Baja lanza toda la pila al aire en abanico para rebanarla en vuelo!
	/// </summary>
	public void SpawnPilaMaderaConcurso(Vector3 centro, int piezas = 6)
	{
		float yS = _mundo != null ? _mundo.ObtenerAlturaSuelo(centro.X, centro.Z) : centro.Y;
		int count = Mathf.Clamp(piezas, 3, 8);
		for (int i = 0; i < count; i++)
		{
			int fila = i < 3 ? 0 : (i < 5 ? 1 : 2);
			int colIdx = fila == 0 ? (i - 1) : (fila == 1 ? (i - 3) : 0);
			float xOff = fila == 0 ? (colIdx * 0.34f) : (fila == 1 ? (colIdx == 0 ? -0.17f : 0.17f) : 0.0f);
			float yOff = 0.14f + fila * 0.24f;
			Vector3 p = new Vector3(centro.X + xOff, yS + yOff, centro.Z + (float)GD.RandRange(-0.10, 0.10));

			bool esTronco = (i % 2 == 0);
			if (esTronco)
			{
				SpawnEscombroCilindro(p, 0.13f, 0.88f, _matTroncoArbol, new Vector3(0.0f, 0.2f, 0.0f), masa: 3.4f, nivelCorte: 0);
			}
			else
			{
				SpawnEscombroCaja(p, new Vector3(0.24f, 0.16f, 0.92f), _matEscombroMadera, new Vector3(0.0f, 0.2f, 0.0f), masa: 3.0f, nivelCorte: 0, tipoMaterial: "madera");
			}
			// Marcar la pieza recién creada como parte de la pila del concurso
			EscombroInfo ultimo = null;
			foreach (var e in _escombros) ultimo = e;
			if (ultimo?.Cuerpo != null && IsInstanceValid(ultimo.Cuerpo))
			{
				ultimo.Cuerpo.SetMeta("escombro_pila_concurso", true);
				ultimo.Cuerpo.Rotation = new Vector3(Mathf.Pi * 0.5f, (float)GD.RandRange(-0.18, 0.18), 0.0f);
			}
		}
		CrearPuffVfx(new Vector3(centro.X, yS + 0.3f, centro.Z), Vector3.Up * 1.4f, 0.28f, 1.1f, 0.38f, new Color(0.86f, 0.70f, 0.42f, 0.72f), false);
	}

	/// <summary>
	/// Patada Baja Lanzadora: levanta todos los escombros/troncos/madera apilada cerca del suelo frente al jugador
	/// en un arco vertical limpio (+7.8 a +9.6 m/s) para cortarlos en pleno aire!
	/// </summary>
	public int LanzarEscombrosAlAireDesdePatada(Vector3 origen, Vector3 fwd, float radio = 3.8f)
	{
		Vector3 dirF = new Vector3(fwd.X, 0.0f, fwd.Z);
		dirF = dirF.LengthSquared() > 0.001f ? dirF.Normalized() : Vector3.Forward;
		Vector3 side = dirF.Cross(Vector3.Up);
		side = side.LengthSquared() > 0.001f ? side.Normalized() : Vector3.Right;

		float rSq = radio * radio;
		int lanzados = 0;
		foreach (var esc in _escombros)
		{
			var rb = esc?.Cuerpo;
			if (rb == null || !IsInstanceValid(rb) || !rb.HasMeta("es_escombro_interactivo")) continue;
			if (rb.HasMeta("escombro_cortado_ya")) continue;

			Vector3 p = rb.GlobalPosition;
			Vector3 d = p - origen;
			float dXZSq = d.X * d.X + d.Z * d.Z;
			if (dXZSq > rSq || Mathf.Abs(d.Y) > 2.2f) continue;

			// Debe estar frente o muy cerca del pie (nunca detrás lejos)
			if (dXZSq > 0.64f)
			{
				Vector2 dNorm = new Vector2(d.X, d.Z).Normalized();
				if (dNorm.Dot(new Vector2(dirF.X, dirF.Z)) < -0.15f) continue;
			}

			rb.RemoveMeta("escombro_pila_concurso");
			rb.Freeze = false;
			rb.Sleeping = false;
			esc.Dormido = false;
			esc.Edad = 0.0f;

			float abanico = ((lanzados % 2 == 0) ? 1.0f : -1.0f) * Mathf.Clamp(0.45f + lanzados * 0.22f, 0.45f, 1.85f);
			rb.LinearVelocity = Vector3.Up * (float)GD.RandRange(7.8, 9.7) + dirF * (float)GD.RandRange(1.0, 2.0) + side * abanico;
			rb.AngularVelocity = new Vector3((float)GD.RandRange(-5.0, 5.0), (float)GD.RandRange(-3.5, 3.5), (float)GD.RandRange(-5.0, 5.0));
			lanzados++;
		}

		if (lanzados > 0)
		{
			CrearPuffVfx(origen + dirF * 1.15f + Vector3.Up * 0.25f, Vector3.Up * 2.8f + dirF * 1.6f, 0.28f, 1.25f, 0.36f, new Color(0.95f, 0.86f, 0.54f, 0.82f), false);
			_audio?.ReproducirImpacto();
		}
		return lanzados;
	}

	/// <summary>
	/// Combo Especial Slow-Mo ("TORMENTA DE CORTES"):
	/// Onda de choque dorada/esmeralda + estelas luminosas ligeras que rebanan TODOS los escombros
	/// y golpean enemigos en un radio de 8m simultáneamente.
	/// </summary>
	public int EjecutarTormentaDeCortesAereos(Vector3 centro, Vector3 fwd, float radio = 8.0f)
	{
		Vector3 dirF = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		CrearOndaChoqueHorizontal(centro + Vector3.Up * 1.1f, radio * 1.15f, 0.65f);
		CrearOndaChoqueHorizontal(centro + Vector3.Up * 1.9f, radio * 0.85f, 0.48f);
		CrearFlashLuzTemporal(centro + Vector3.Up * 1.4f, radio * 1.5f, 5.5f, 0.35f);

		// Estelas luminosas radiales optimizadas (6 puffs rápidos)
		for (int k = 0; k < 6; k++)
		{
			float ang = k * (Mathf.Tau / 6.0f);
			Vector3 dR = new Vector3(Mathf.Cos(ang), 0.22f, Mathf.Sin(ang));
			CrearPuffVfx(centro + Vector3.Up * 1.15f + dR * 1.2f, dR * 6.5f, 0.24f, 1.25f, 0.42f,
				(k % 2 == 0) ? new Color(0.24f, 1.0f, 0.68f, 0.96f) : new Color(1.0f, 0.88f, 0.22f, 0.96f), true);
		}

		// Snapshot de escombros en el radio para rebanarlos todos sin mutar la colección mientras iteramos
		var objetivos = new List<RigidBody3D>();
		float rSq = radio * radio;
		foreach (var esc in _escombros)
		{
			var rb = esc?.Cuerpo;
			if (rb == null || !IsInstanceValid(rb) || !rb.HasMeta("es_escombro_interactivo") || rb.HasMeta("escombro_cortado_ya")) continue;
			if (rb.GlobalPosition.DistanceSquaredTo(centro) <= rSq)
			{
				objetivos.Add(rb);
			}
		}

		int cortados = 0;
		foreach (var rb in objetivos)
		{
			if (!IsInstanceValid(rb)) continue;
			Vector3 dirObj = (rb.GlobalPosition - centro);
			dirObj = dirObj.LengthSquared() > 0.01f ? dirObj.Normalized() : dirF;
			if (ProcesarImpactoEnEscombro(rb, rb.GlobalPosition, dirObj, esCorte: true, esPesado: true, esDisparo: false, out _, out _))
			{
				cortados++;
			}
		}

		// También rebana hostiles cercanos dentro de 6.5m!
		_combate?.AplicarExplosionAEnemigos(centro + Vector3.Up * 1.0f, 6.5f, 140.0f, 10.0f);
		return cortados;
	}

	public void CrearEscombrosPoste(Vector3 centro)
	{
		for (int i = 0; i < 3; i++)
		{
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.4, 1.2), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			CrearPuffVfx(centro + dir * 0.4f, dir * 3.2f, 0.35f, 1.6f, 0.45f, new Color(1.0f, 0.86f, 0.32f, 0.95f), true);
		}
		for (int i = 0; i < 3; i++)
		{
			Vector3 tam = new Vector3(0.18f, 0.85f, 0.18f);
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.4, 1.2), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			SpawnEscombroCaja(centro + dir * 0.3f, tam, MaterialConcretoDanado, dir * (float)GD.RandRange(5.0, 10.0), masa: 5.0f);
		}
	}

	public void SpawnEscombrosCoroto(Vector3 centro, Vector3 tamMetric, TipoCoroto tipo, Vector3 dirImpacto)
	{
		Material mat = tipo switch
		{
			TipoCoroto.Electrodomestico => _matEscombroElectro,
			TipoCoroto.Televisor => MaterialConcretoDanado,
			_ => _matEscombroMadera
		};
		Vector3 baseDir = dirImpacto.LengthSquared() > 0.01f ? dirImpacto.Normalized() : Vector3.Up;
		int count = tipo == TipoCoroto.Electrodomestico ? 4 : 3;
		for (int i = 0; i < count; i++)
		{
			Vector3 tam = new Vector3(
				Mathf.Clamp(tamMetric.X * (float)GD.RandRange(0.28, 0.52), 0.16f, 0.65f),
				Mathf.Clamp(tamMetric.Y * (float)GD.RandRange(0.24, 0.48), 0.14f, 0.60f),
				Mathf.Clamp(tamMetric.Z * (float)GD.RandRange(0.28, 0.52), 0.14f, 0.55f)
			);
			Vector3 dir = (baseDir * 0.6f + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.35, 1.25), (float)GD.RandRange(-1.0, 1.0))).Normalized();
			SpawnEscombroCaja(centro + dir * 0.25f, tam, mat, dir * (float)GD.RandRange(3.5, 9.5), masa: Mathf.Clamp(tam.X * tam.Y * tam.Z * 55.0f, 2.0f, 16.0f));
		}
	}

	public void CrearEscombrosMetalicos(Vector3 centro, Vector3 tamRef, int cantidad = 4)
	{
		CrearPuffVfx(centro, Vector3.Up * 1.8f, 0.45f, 2.2f, 0.45f, new Color(1.0f, 0.80f, 0.32f, 0.92f), true);
		CrearPuffVfx(centro + Vector3.Up * 0.3f, Vector3.Up * 2.0f, 0.9f, 3.6f, 1.15f, new Color(0.42f, 0.40f, 0.38f, 0.72f), false);
		for (int i = 0; i < cantidad; i++)
		{
			Vector3 tam = new Vector3(
				Mathf.Clamp(tamRef.X * 0.35f, 0.25f, 1.1f),
				Mathf.Clamp(tamRef.Y * 0.28f, 0.18f, 0.9f),
				Mathf.Clamp(tamRef.Z * 0.35f, 0.25f, 1.1f)
			);
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.2, 1.1), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			SpawnEscombroCaja(centro + dir * 0.4f, tam, MaterialConcretoDanado, dir * (float)GD.RandRange(3.0, 8.5), masa: 10.0f);
		}
	}

	public void CrearEscombrosConcreto(Vector3 centro, Vector3 tamRef, int cantidad = 4)
	{
		CrearPuffVfx(centro, Vector3.Up * 1.6f, 0.9f, 3.8f, 1.05f, new Color(0.66f, 0.62f, 0.56f, 0.72f), false);
		for (int i = 0; i < cantidad; i++)
		{
			Vector3 tam = new Vector3(
				Mathf.Clamp(tamRef.X * (float)GD.RandRange(0.25, 0.45), 0.35f, 1.35f),
				Mathf.Clamp(tamRef.Y * (float)GD.RandRange(0.22, 0.42), 0.24f, 1.05f),
				Mathf.Clamp(tamRef.Z * (float)GD.RandRange(0.25, 0.45), 0.35f, 1.35f)
			);
			Vector3 dir = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.15, 1.1), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			SpawnEscombroCaja(centro + dir * 0.5f, tam, _matEscombroConcreto, dir * (float)GD.RandRange(2.5, 8.0), masa: 12.0f);
		}
		// Dejar ocasionalmente 1 ladrillo/escombro agarrable (1.8 kg) en la calle para recoger o lanzar
		if (_mundo != null && _corotosDespiertos.Count < 45 && GD.Randf() < 0.45f)
		{
			var ladrillo = new CorotoReactivo();
			_mundo.AddChild(ladrillo);
			Vector3 posL = centro + new Vector3((float)GD.RandRange(-0.8, 0.8), 0.35f, (float)GD.RandRange(-0.8, 0.8));
			ladrillo.Inicializar(0, 0, TipoCoroto.ObjetoLiviano, "LADRILLO / ESCOMBRO", "", posL, (float)GD.RandRange(0.0, Mathf.Tau), new Vector3(0.24f, 0.10f, 0.12f), 1.8f, 16.0f, this, subTipoLiviano: 0);
			ladrillo.DespertarYEmpujar(new Vector3((float)GD.RandRange(-2.5, 2.5), 2.8f, (float)GD.RandRange(-2.5, 2.5)), posL, this);
		}
	}

	public void SpawnEscombrosTanqueAgua(Vector3 centro, float escala, Color colorTanque, Vector3 dirImpacto)
	{
		bool esAzul = colorTanque.B > 0.45f;
		Material matFrag = esAzul ? _matEscombroTanqueAzul : _matEscombroTanqueNegro;

		// Gran salpicadura de agua (chorros celeste/blanco al reventar el tanque!)
		for (int i = 0; i < 6; i++)
		{
			Vector3 dirAgua = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.25, 1.35), (float)GD.RandRange(-1.0, 1.0)).Normalized();
			Color colAgua = (i % 2 == 0) ? new Color(0.42f, 0.80f, 1.0f, 0.80f) : new Color(0.84f, 0.95f, 1.0f, 0.76f);
			CrearPuffVfx(
				centro + dirAgua * (0.35f * escala),
				dirAgua * (float)GD.RandRange(3.2, 7.2) + Vector3.Down * 1.8f,
				0.48f * escala,
				2.35f * escala,
				(float)GD.RandRange(0.55, 1.05),
				colAgua,
				false
			);
		}

		Vector3 baseDir = dirImpacto.LengthSquared() > 0.01f ? dirImpacto.Normalized() : Vector3.Up;
		for (int i = 0; i < 4; i++)
		{
			Vector3 tam = new Vector3(
				(float)GD.RandRange(0.28, 0.55) * escala,
				(float)GD.RandRange(0.32, 0.62) * escala,
				0.10f * escala
			);
			Vector3 dir = (baseDir * 0.55f + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(0.3, 1.2), (float)GD.RandRange(-1.0, 1.0))).Normalized();
			SpawnEscombroCaja(centro + dir * 0.35f, tam, matFrag, dir * (float)GD.RandRange(4.0, 10.5), masa: 3.5f * escala);
		}
	}

	/// <summary>
	/// Convierte un tanque de agua de azotea en un cuerpo rígido Jolt real que cae por gravedad,
	/// rueda sobre escombros y revienta en agua + fragmentos si recibe impactos o explosiones.
	/// </summary>
	public void SpawnTanqueAguaCayendo(Vector3 pos, float escala, Color colorTanque, Vector3 velInicial)
	{
		while (_tanquesAguaFisicos.Count >= 18)
		{
			var viejo = _tanquesAguaFisicos[0];
			_tanquesAguaFisicos.RemoveAt(0);
			if (viejo.Cuerpo != null && IsInstanceValid(viejo.Cuerpo)) viejo.Cuerpo.QueueFree();
		}

		bool esAzul = colorTanque.B > 0.45f;
		Material mat = esAzul ? _matEscombroTanqueAzul : _matEscombroTanqueNegro;
		int id = _nextTanqueAguaId++;

		var rb = new RigidBody3D
		{
			Name = $"TanqueAguaFisico_{id}",
			Position = pos,
			Mass = Mathf.Clamp(22.0f * escala, 10.0f, 42.0f),
			LinearVelocity = velInicial,
			AngularVelocity = new Vector3((float)GD.RandRange(-3.2, 3.2), (float)GD.RandRange(-2.5, 2.5), (float)GD.RandRange(-3.2, 3.2)),
			LinearDamp = 0.22f,
			AngularDamp = 0.30f
		};
		rb.SetMeta("tanque_agua_dinamico_id", id);

		rb.AddChild(new MeshInstance3D
		{
			Mesh = _mallaTanqueAgua,
			Scale = Vector3.One * escala,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		rb.AddChild(new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = 0.60f * escala, Height = 1.38f * escala }
		});
		AddChild(rb);

		_tanquesAguaFisicos.Add(new TanqueAguaFisico
		{
			Id = id,
			Cuerpo = rb,
			ColorTanque = colorTanque,
			Escala = escala,
			Hp = 26.0f
		});
	}

	public bool DanarTanqueAguaDinamico(int id, float dano, Vector3 puntoImpacto, Vector3 dir)
	{
		for (int i = _tanquesAguaFisicos.Count - 1; i >= 0; i--)
		{
			var t = _tanquesAguaFisicos[i];
			if (t.Id != id || t.Destruido || t.Cuerpo == null || !IsInstanceValid(t.Cuerpo)) continue;

			t.Hp -= dano;
			t.Cuerpo.Freeze = false;
			t.Dormido = false;
			t.Edad = 0.0f;
			t.Cuerpo.ApplyImpulse((dir.Normalized() + Vector3.Up * 0.25f) * 14.0f, puntoImpacto - t.Cuerpo.GlobalPosition);

			// Chorro de agua en el impacto de bala
			CrearPuffVfx(puntoImpacto, -dir.Normalized() * 2.2f + Vector3.Up * 0.8f, 0.20f, 0.95f, 0.38f, new Color(0.55f, 0.88f, 1.0f, 0.82f), false);

			if (t.Hp <= 0.0f)
			{
				Vector3 pos = t.Cuerpo.GlobalPosition;
				t.Destruido = true;
				t.Cuerpo.QueueFree();
				_tanquesAguaFisicos.RemoveAt(i);
				SpawnEscombrosTanqueAgua(pos, t.Escala, t.ColorTanque, dir);
				return true;
			}
			return false;
		}
		return false;
	}

	private void AplicarExplosionATanquesAguaDinamicos(Vector3 centro, float radio, float danoMax, float fuerzaImpulso)
	{
		float rMax = radio + 2.5f;
		float rSq = rMax * rMax;
		for (int i = _tanquesAguaFisicos.Count - 1; i >= 0; i--)
		{
			var t = _tanquesAguaFisicos[i];
			if (t.Destruido || t.Cuerpo == null || !IsInstanceValid(t.Cuerpo))
			{
				_tanquesAguaFisicos.RemoveAt(i);
				continue;
			}
			Vector3 pos = t.Cuerpo.GlobalPosition;
			Vector3 delta = pos - centro;
			float dSq = delta.LengthSquared();
			if (dSq > rSq) continue;

			float dist = Mathf.Max(0.35f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - dist / rMax, 0.1f, 1.0f);
			Vector3 dir = delta / dist;
			t.Hp -= danoMax * 0.65f * falloff;
			if (t.Hp <= 0.0f)
			{
				t.Destruido = true;
				t.Cuerpo.QueueFree();
				_tanquesAguaFisicos.RemoveAt(i);
				SpawnEscombrosTanqueAgua(pos, t.Escala, t.ColorTanque, dir);
			}
			else if (PuedeAplicarImpulsoFisico(t.Cuerpo))
			{
				t.Cuerpo.Freeze = false;
				t.Dormido = false;
				t.Edad = 0.0f;
				t.Cuerpo.ApplyCentralImpulse((dir + Vector3.Up * 0.55f).Normalized() * fuerzaImpulso * t.Cuerpo.Mass * 0.5f);
			}
		}
	}

	private void ActualizarTanquesAguaFisicos(float dt)
	{
		for (int i = _tanquesAguaFisicos.Count - 1; i >= 0; i--)
		{
			var t = _tanquesAguaFisicos[i];
			if (t.Destruido || t.Cuerpo == null || !IsInstanceValid(t.Cuerpo))
			{
				_tanquesAguaFisicos.RemoveAt(i);
				continue;
			}
			if (t.Dormido) continue;
			t.Edad += dt;
			if (t.Edad > 5.5f && t.Cuerpo.LinearVelocity.LengthSquared() < 0.06f && t.Cuerpo.AngularVelocity.LengthSquared() < 0.08f)
			{
				if (TieneSoporteDebajo(t.Cuerpo, 0.72f * t.Escala + 0.35f))
				{
					t.Cuerpo.Freeze = true;
					t.Dormido = true;
				}
				else
				{
					t.Edad = 2.0f;
				}
			}
		}
	}

	private readonly Stack<VfxPuff> _poolVfxLibres = new();

	public void CrearPuffVfx(Vector3 pos, Vector3 vel, float escIni, float escFin, float dur, Color col, bool esFuego)
	{
		VfxPuff slot = null;
		if (_vfx.Count >= MaxVfxActivos)
		{
			// Reciclar el puff más antiguo en sitio (0 QueueFree, 0 allocs!)
			slot = _vfx[0];
			_vfx.RemoveAt(0);
		}
		else
		{
			while (_poolVfxLibres.Count > 0)
			{
				var cand = _poolVfxLibres.Pop();
				if (cand?.Nodo != null && IsInstanceValid(cand.Nodo) && cand.Mat != null)
				{
					slot = cand;
					break;
				}
			}
		}

		if (slot == null || slot.Nodo == null || !IsInstanceValid(slot.Nodo) || slot.Mat == null)
		{
			var mat = new StandardMaterial3D
			{
				AlbedoColor = col,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = esFuego ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerVertex,
				Roughness = 1.0f
			};
			var mesh = new MeshInstance3D
			{
				Mesh = MallaEsferaVfx,
				Position = pos,
				Scale = Vector3.One * escIni,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			AddChild(mesh);
			slot = new VfxPuff { Nodo = mesh, Mat = mat };
		}
		else
		{
			slot.Mat.AlbedoColor = col;
			slot.Mat.ShadingMode = esFuego ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerVertex;
			slot.Nodo.Position = pos;
			slot.Nodo.Scale = Vector3.One * escIni;
			slot.Nodo.Visible = true;
		}

		slot.Velocidad = vel;
		slot.Edad = 0.0f;
		slot.Duracion = dur;
		slot.EscalaInicial = escIni;
		slot.EscalaFinal = escFin;
		slot.ColorBase = col;
		_vfx.Add(slot);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		ActualizarCohetes(dt);
		ActualizarAtgms(dt);
		ActualizarC4(dt);
		ActualizarGranadas(dt);
		ActualizarNubesHumo(dt);
		ActualizarEscombros(dt);
		ActualizarTanquesAguaFisicos(dt);
		ActualizarZonasFuego(dt);
		ActualizarVfx(dt);
	}

	/// <summary>
	/// Aplica física real de explosiones al avatar local:
	/// - Onda expansiva (sobrepresión inversa cuadrática) + radio extendido de esquirlas metálicas.
	/// - Atenuación real si un muro/edificio bloquea la línea de visión directa (cobertura táctica).
	/// - Protección real de blindaje si el jugador está dentro del T-72; exposición parcial en moto.
	/// </summary>
	private void AplicarExplosionAJugador(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, OrigenExplosion origen)
	{
		if (_jugador == null || !IsInstanceValid(_jugador) || _jugador.EstaMuerto || _jugador.EnModoDron) return;
		// Desastres catastróficos (Meteorito y Terremoto) JAMÁS matan al avatar: solo sacudida épica y espectáculo!
		if (origen == OrigenExplosion.MeteoritoCatastrofico || origen == OrigenExplosion.Terremoto)
		{
			_jugador.AplicarSacudida(1.15f);
			return;
		}

		Vector3 posJugador = _jugador.GlobalPosition + Vector3.Up * 1.05f;
		Vector3 delta = posJugador - centro;
		float dist = delta.Length();

		bool esSatelite = origen == OrigenExplosion.AtaqueSatelite;
		bool esColosal = origen == OrigenExplosion.GasolineraColosal;
		float radioOnda = esColosal ? Mathf.Max(radio * 1.45f, 34.0f) : Mathf.Max(radio * 1.15f, 6.0f);
		float radioEsquirlas = esColosal ? 52.0f : (esSatelite ? Mathf.Max(radio * 1.75f, 26.0f) : radio * 1.68f);

		if (dist >= radioEsquirlas) return;

		// Comprobar cobertura sólida (pared/edificio entre el epicentro y el avatar)
		float factorCoberturaOnda = 1.0f;
		float factorCoberturaEsquirla = 1.0f;
		if (dist > 1.25f)
		{
			var space = GetWorld3D().DirectSpaceState;
			var q = PhysicsRayQueryParameters3D.Create(centro + Vector3.Up * 0.35f, posJugador);
			var excl = new Godot.Collections.Array<Rid> { _jugador.GetRid() };
			if (_jugador.EnTanque && _jugador.TanqueActual != null) excl.Add(_jugador.TanqueActual.GetRid());
			if (_jugador.EnMoto && _jugador.MotoActual != null) excl.Add(_jugador.MotoActual.GetRid());
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				// Un muro detiene la metralla directa y atenúa la onda expansiva (pero no la anula si estás pegado)
				factorCoberturaOnda = 0.42f;
				factorCoberturaEsquirla = 0.12f;
			}
		}

		float proxOnda = dist < radioOnda ? Mathf.Pow(1.0f - dist / radioOnda, 1.55f) : 0.0f;
		float proxEsquirla = Mathf.Pow(1.0f - dist / radioEsquirlas, 1.35f);

		float escalaBase = Mathf.Clamp(danoMax / 240.0f, 0.55f, 2.15f);
		float danoOnda = proxOnda * 96.0f * escalaBase * factorCoberturaOnda;
		float danoEsquirla = proxEsquirla * 34.0f * escalaBase * factorCoberturaEsquirla;
		float danoTotal = danoOnda + danoEsquirla;

		// Protección real de vehículos: blindaje del T-72 absorbe la metralla y gran parte de la onda; la moto expone al piloto
		if (_jugador.EnTanque)
		{
			danoTotal = danoOnda * 0.14f;
			if (danoTotal < 5.0f) return;
		}
		else if (_jugador.EnMoto)
		{
			danoTotal *= 0.80f;
		}

		if (danoTotal < 3.5f) return;

		danoTotal = Mathf.Clamp(danoTotal, 4.0f, esColosal || esSatelite ? 135.0f : 112.0f);
		bool soloEsquirlas = proxOnda <= 0.04f;
		Vector3 dirEmpuje = dist > 0.15f ? (delta / dist) : Vector3.Up;
		float magEmpuje = Mathf.Clamp((proxOnda * fuerzaImpulso * 0.72f + proxEsquirla * 3.5f) * factorCoberturaOnda, 2.5f, 22.0f);
		Vector3 impulso = new Vector3(dirEmpuje.X, Mathf.Clamp(dirEmpuje.Y + 0.42f, 0.25f, 0.85f), dirEmpuje.Z).Normalized() * magEmpuje;

		string etiqueta = origen switch
		{
			OrigenExplosion.AtaqueSatelite => "BOMBARDEO SATELITAL",
			OrigenExplosion.GasolineraColosal => "EXPLOSIÓN DE GASOLINERA",
			OrigenExplosion.C4 => "EXPLOSIÓN C-4",
			OrigenExplosion.CoheteRpg => "IMPACTO RPG-7",
			OrigenExplosion.CanonTanque => "CAÑONAZO 125mm",
			OrigenExplosion.Atgm => "MISIL ATGM",
			OrigenExplosion.Granada => "GRANADA M67",
			OrigenExplosion.GranadaAt => "GRANADA RKG-3",
			OrigenExplosion.Carro => "EXPLOSIÓN DE VEHÍCULO",
			OrigenExplosion.BombonaGas => "BOMBONA DE GAS",
			_ => "EXPLOSIÓN"
		};

		_jugador.RecibirImpactoExplosion(danoTotal, centro, impulso, soloEsquirlas, etiqueta, esSatelite);
	}

	private void ActualizarGranadas(float dt)
	{
		if (_granadas.Count == 0) return;
		var spaceState = GetWorld3D().DirectSpaceState;

		for (int i = _granadas.Count - 1; i >= 0; i--)
		{
			var g = _granadas[i];
			g.Edad += dt;
			g.Mecha -= dt;

			if (g.EsAntitanqueRkg3)
			{
				// RKG-3 despliega su paracaídas estabilizador y cae casi verticalmente sobre techos/motores
				if (g.Edad >= 0.16f)
				{
					if (g.Paracaidas != null && !g.Paracaidas.Visible) g.Paracaidas.Visible = true;
					g.Velocidad.X *= Mathf.Max(0.0f, 1.0f - dt * 4.8f);
					g.Velocidad.Z *= Mathf.Max(0.0f, 1.0f - dt * 4.8f);
					g.Velocidad.Y = Mathf.MoveToward(g.Velocidad.Y, -10.5f, 22.0f * dt);
				}
				else
				{
					g.Velocidad += Vector3.Down * 14.0f * dt;
				}
			}
			else
			{
				g.Velocidad += Vector3.Down * 18.5f * dt;
			}
			// Viento real empujando granadas/humo en vuelo (ignorado bajo techo)
			if (_mundo?.Clima != null && !_mundo.Clima.PuntoBajoTechoEdificio(g.Posicion + Vector3.Up * 0.4f))
			{
				Vector3 vM = _mundo.Clima.ObtenerVectorVientoMundo();
				if (vM.LengthSquared() > 1.0f) g.Velocidad += vM * (g.EsAntitanqueRkg3 ? 0.24f : 0.12f) * dt;
			}

			Vector3 sigPos = g.Posicion + g.Velocidad * dt;
			var query = PhysicsRayQueryParameters3D.Create(g.Posicion, sigPos);
			if (_jugador != null)
			{
				query.Exclude = new Godot.Collections.Array<Rid> { _jugador.GetRid() };
			}
			var hit = spaceState.IntersectRay(query);
			if (hit.Count > 0)
			{
				Vector3 hitPos = hit["position"].AsVector3();
				Vector3 n = hit["normal"].AsVector3();
				if (g.EsAntitanqueRkg3)
				{
					// RKG-3 detona al impacto (espoleta instantánea HEAT al tocar el objetivo!)
					if (g.Nodo != null && IsInstanceValid(g.Nodo)) g.Nodo.QueueFree();
					_granadas.RemoveAt(i);
					DetonarExplosion(hitPos + n * 0.12f, radio: 10.2f, danoMax: 380.0f, fuerzaImpulso: 25.0f, OrigenExplosion.GranadaAt, danoEstructuralMax: 1180.0f, normalSuperficie: n, nodoSuperficie: hit["collider"].Obj as Node);
					continue;
				}
				g.Posicion = hitPos + n * 0.14f;
				g.Velocidad = g.Velocidad.Bounce(n) * 0.46f;
				if (g.Velocidad.Length() < 1.2f) g.Velocidad = Vector3.Zero;
				else _audio?.ReproducirImpacto();
			}
			else
			{
				g.Posicion = sigPos;
			}

			if (g.Nodo != null && IsInstanceValid(g.Nodo))
			{
				g.Nodo.GlobalPosition = g.Posicion;
				if (g.EsAntitanqueRkg3 && g.Edad >= 0.16f)
				{
					g.Nodo.Rotation = Vector3.Zero; // Paracaídas mantiene carga hueca apuntando recto abajo
				}
				else
				{
					g.Nodo.RotateX(dt * 9.0f);
					g.Nodo.RotateZ(dt * 6.0f);
				}
			}
			if (g.Led != null && IsInstanceValid(g.Led))
			{
				bool on = ((int)(g.Edad * (g.Mecha < 0.7f ? 22.0f : 8.0f)) % 2) == 0;
				g.Led.MaterialOverride = on ? _matC4LedOn : _matC4LedOff;
			}

			if (g.Mecha <= 0.0f)
			{
				Vector3 posExp = g.Posicion;
				bool esRkg = g.EsAntitanqueRkg3;
				bool esHumo = g.EsHumo;
				if (g.Nodo != null && IsInstanceValid(g.Nodo)) g.Nodo.QueueFree();
				_granadas.RemoveAt(i);
				if (esHumo)
				{
					DesplegarNubeHumo(posExp);
				}
				else
				{
					Vector3 nM = Vector3.Up;
					Node colM = null;
					var hM = spaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(posExp + Vector3.Up * 0.25f, posExp + Vector3.Down * 1.15f));
					if (hM.Count > 0) { nM = hM["normal"].AsVector3(); colM = hM["collider"].Obj as Node; }
					// Granadas con poder real de demolición: M67 abre boquetes en casas/paredes y RKG-3 demuele estructuras y blindaje!
					DetonarExplosion(posExp, radio: esRkg ? 10.2f : 9.6f, danoMax: esRkg ? 380.0f : 310.0f, fuerzaImpulso: esRkg ? 25.0f : 22.0f, esRkg ? OrigenExplosion.GranadaAt : OrigenExplosion.Granada, danoEstructuralMax: esRkg ? 1180.0f : 760.0f, normalSuperficie: hM.Count > 0 ? nM : (Vector3?)null, nodoSuperficie: colM);
				}
			}
		}
	}

	private void ActualizarCohetes(float dt)
	{
		if (_cohetes.Count == 0) return;
		var spaceState = GetWorld3D().DirectSpaceState;

		for (int i = _cohetes.Count - 1; i >= 0; i--)
		{
			var c = _cohetes[i];
			c.Vida -= dt;
			c.Velocidad += Vector3.Down * 3.8f * dt; // Ligera caída balística realista

			// Verificar Sistema de Protección Activa (APS Trophy) en cualquier tanque cercano al vuelo
			var tanques = _mundo?.ObtenerTanques();
			bool interceptado = false;
			if (tanques != null)
			{
				Vector3 dirVuelo = c.Velocidad.Normalized();
				foreach (var t in tanques)
				{
					if (t != null && IsInstanceValid(t) && t.IntentarInterceptarAps(c.Posicion, dirVuelo, esTopAttack: false))
					{
						if (c.Nodo != null && IsInstanceValid(c.Nodo)) c.Nodo.QueueFree();
						_cohetes.RemoveAt(i);
						interceptado = true;
						break;
					}
				}
			}
			if (interceptado) continue;

			Vector3 sigPos = c.Posicion + c.Velocidad * dt;
			var query = PhysicsRayQueryParameters3D.Create(c.Posicion, sigPos);
			if (_jugador != null)
			{
				query.Exclude = new Godot.Collections.Array<Rid> { _jugador.GetRid() };
			}

			var hit = spaceState.IntersectRay(query);
			bool impactoSalaAr = _jugador != null && _jugador.EnModoAr && c.Posicion.DistanceSquaredTo(_jugador.GlobalPosition) >= 9.0f * 9.0f;
			if (hit.Count > 0 || c.Vida <= 0.0f || impactoSalaAr)
			{
				Vector3 posImpacto = hit.Count > 0 ? hit["position"].AsVector3() : sigPos;
				Vector3? nRpg = hit.Count > 0 ? hit["normal"].AsVector3() : (Vector3?)null;
				Node colRpg = hit.Count > 0 ? hit["collider"].Obj as Node : null;
				if (c.Nodo != null && IsInstanceValid(c.Nodo)) c.Nodo.QueueFree();
				_cohetes.RemoveAt(i);
				// PG-7VL HEAT 93mm: alto poder de demolición y onda expansiva contundente contra vehículos y edificios
				DetonarExplosion(posImpacto, radio: 8.8f, danoMax: 340.0f, fuerzaImpulso: 26.0f, OrigenExplosion.CoheteRpg, danoEstructuralMax: 1120.0f, normalSuperficie: nRpg, nodoSuperficie: colRpg);
				continue;
			}

			c.Posicion = sigPos;
			if (c.Nodo != null && IsInstanceValid(c.Nodo))
			{
				c.Nodo.GlobalPosition = sigPos;
				if (c.Velocidad.LengthSquared() > 0.1f)
				{
					c.Nodo.LookAt(sigPos + c.Velocidad, Vector3.Up);
				}
			}

			c.AcumHumo += dt;
			if (c.AcumHumo >= 0.035f)
			{
				c.AcumHumo = 0.0f;
				CrearPuffVfx(sigPos, Vector3.Up * 0.6f, 0.22f, 1.35f, 0.55f, new Color(0.84f, 0.82f, 0.78f, 0.58f), false);
			}
		}
	}

	private void ActualizarAtgms(float dt)
	{
		if (_atgms.Count == 0) return;
		var spaceState = GetWorld3D().DirectSpaceState;

		for (int i = _atgms.Count - 1; i >= 0; i--)
		{
			var m = _atgms[i];
			m.Edad += dt;

			Vector3 apex = m.Objetivo + Vector3.Up * 32.0f;
			Vector3 targetActual = m.EnPicada ? m.Objetivo : apex;
			if (!m.EnPicada && (new Vector2(m.Posicion.X - m.Objetivo.X, m.Posicion.Z - m.Objetivo.Z).Length() < 12.0f || m.Edad >= 0.95f))
			{
				m.EnPicada = true;
			}

			Vector3 dirDeseada = (targetActual - m.Posicion).Normalized();
			float speed = m.EnPicada ? 64.0f : 44.0f;
			m.Velocidad = m.Velocidad.Normalized().Lerp(dirDeseada, Mathf.Clamp(dt * 8.5f, 0.0f, 1.0f)).Normalized() * speed;

			// En picada verifica APS (zona ciega superior casi inmune)
			if (m.EnPicada && _mundo?.ObtenerTanques() != null)
			{
				bool interceptado = false;
				foreach (var t in _mundo.ObtenerTanques())
				{
					if (t != null && IsInstanceValid(t) && t.IntentarInterceptarAps(m.Posicion, m.Velocidad.Normalized(), esTopAttack: true))
					{
						if (m.Nodo != null && IsInstanceValid(m.Nodo)) m.Nodo.QueueFree();
						_atgms.RemoveAt(i);
						interceptado = true;
						break;
					}
				}
				if (interceptado) continue;
			}

			Vector3 sigPos = m.Posicion + m.Velocidad * dt;
			var query = PhysicsRayQueryParameters3D.Create(m.Posicion, sigPos);
			if (_jugador != null) query.Exclude = new Godot.Collections.Array<Rid> { _jugador.GetRid() };

			var hit = spaceState.IntersectRay(query);
			if (hit.Count > 0 || m.Posicion.DistanceSquaredTo(m.Objetivo) < 2.2f * 2.2f || m.Edad > 8.5f)
			{
				Vector3 posImp = hit.Count > 0 ? hit["position"].AsVector3() : m.Objetivo;
				Vector3? nAtgm = hit.Count > 0 ? hit["normal"].AsVector3() : Vector3.Up;
				Node colAtgm = hit.Count > 0 ? hit["collider"].Obj as Node : null;
				if (m.Nodo != null && IsInstanceValid(m.Nodo)) m.Nodo.QueueFree();
				_atgms.RemoveAt(i);
				// Tándem doble destello: precursor ERA + penetración principal Top-Attack (8.4 kg HEAT Javelin)
				CrearPuffVfx(posImp + Vector3.Up * 0.4f, Vector3.Up * 3.0f, 0.6f, 2.8f, 0.20f, new Color(1.0f, 0.95f, 0.72f, 0.96f), true);
				DetonarExplosion(posImp, radio: 11.5f, danoMax: 560.0f, fuerzaImpulso: 34.0f, OrigenExplosion.Atgm, danoEstructuralMax: 1650.0f, normalSuperficie: nAtgm, nodoSuperficie: colAtgm);
				continue;
			}

			m.Posicion = sigPos;
			if (m.Nodo != null && IsInstanceValid(m.Nodo))
			{
				m.Nodo.GlobalPosition = sigPos;
				m.Nodo.LookAt(sigPos + m.Velocidad, Vector3.Up);
			}
			m.AcumHumo += dt;
			if (m.AcumHumo >= 0.025f)
			{
				m.AcumHumo = 0.0f;
				CrearPuffVfx(sigPos, Vector3.Up * 0.8f, 0.28f, 1.65f, 0.62f, new Color(0.92f, 0.90f, 0.86f, 0.65f), false);
			}
		}
	}

	private void ActualizarC4(float dt)
	{
		if (_cargasC4.Count == 0) return;

		var tanques = _mundo?.ObtenerTanques();
		for (int i = _cargasC4.Count - 1; i >= 0; i--)
		{
			if (i >= _cargasC4.Count) continue;
			var c4 = _cargasC4[i];
			c4.TiempoParpadeo += dt;

			// Sensor magnético / presión de mina antitanque C-4 tras 1.0s de armado
			if (!c4.PendienteDetonar && c4.TiempoParpadeo > 1.0f && tanques != null)
			{
				foreach (var t in tanques)
				{
					if (t == null || !IsInstanceValid(t) || t.Destruido || t.Velocity.Length() < 0.75f) continue;
					if (c4.Posicion.DistanceSquaredTo(t.GlobalPosition + Vector3.Up * 0.6f) < 2.85f * 2.85f)
					{
						c4.PendienteDetonar = true;
						c4.RetardoDetonar = 0.0f;
						break;
					}
				}
			}

			if (c4.Led != null && IsInstanceValid(c4.Led))
			{
				bool encendido = ((int)(c4.TiempoParpadeo * (c4.PendienteDetonar ? 18.0f : 4.0f)) % 2) == 0;
				c4.Led.MaterialOverride = encendido ? _matC4LedOn : _matC4LedOff;
			}

			if (c4.PendienteDetonar)
			{
				c4.RetardoDetonar -= dt;
				if (c4.RetardoDetonar <= 0.0f)
				{
					Vector3 pos = c4.Posicion;
					if (c4.Nodo != null && IsInstanceValid(c4.Nodo)) c4.Nodo.QueueFree();
					_cargasC4.RemoveAt(i);
					// C4 (RDX): carga de demolición pesada; cada mina adicional acumula energía en cadena
					DetonarExplosion(pos, radio: 10.5f, danoMax: 440.0f, fuerzaImpulso: 28.0f, OrigenExplosion.C4, c4InicialEnCadena: 1, danoEstructuralMax: 1350.0f, normalSuperficie: Vector3.Up);
					i = Math.Min(i, _cargasC4.Count);
				}
			}
		}
	}

	private List<CargaC4> RecolectarC4EnCadena(Vector3 centroInicial, float radioInicial)
	{
		var atrapadas = new List<CargaC4>();
		if (_cargasC4.Count == 0) return atrapadas;

		var cola = new Queue<(Vector3 pos, float radio)>();
		cola.Enqueue((centroInicial, radioInicial));

		while (cola.Count > 0 && _cargasC4.Count > 0)
		{
			var (c, r) = cola.Dequeue();
			float rSq = r * r;
			for (int i = _cargasC4.Count - 1; i >= 0; i--)
			{
				var c4 = _cargasC4[i];
				if (c4.Posicion.DistanceSquaredTo(c) <= rSq)
				{
					if (c4.Nodo != null && IsInstanceValid(c4.Nodo)) c4.Nodo.QueueFree();
					_cargasC4.RemoveAt(i);
					atrapadas.Add(c4);
					// Cada mina detonada propaga la reacción en cadena hasta ~10.8m
					cola.Enqueue((c4.Posicion, 10.8f));
				}
			}
		}
		return atrapadas;
	}

	/// <summary>
	/// Descongela y aparta/arolla cualquier escombro físico (incluso los dormidos bajo Y=1.0m) alrededor de las orugas de un tanque.
	/// </summary>
	public void EmpujarEscombrosPorTanque(Vector3 posTanque, Vector3 dirMov, float radioXZ, float rapidez)
	{
		if (_escombros.Count == 0) return;
		Vector3 focoFrente = posTanque + dirMov * 2.1f;
		float rSq = radioXZ * radioXZ;
		Vector3 derecha = new Vector3(-dirMov.Z, 0.0f, dirMov.X);
		if (derecha.LengthSquared() < 0.01f) derecha = Vector3.Right;
		else derecha = derecha.Normalized();

		foreach (var esc in _escombros)
		{
			if (esc?.Cuerpo == null || !IsInstanceValid(esc.Cuerpo)) continue;
			Vector3 p = esc.Cuerpo.GlobalPosition;
			if (Mathf.Abs(p.Y - (posTanque.Y + 0.9f)) > 2.6f) continue;

			float dx1 = p.X - posTanque.X, dz1 = p.Z - posTanque.Z;
			float dx2 = p.X - focoFrente.X, dz2 = p.Z - focoFrente.Z;
			float d1Sq = dx1 * dx1 + dz1 * dz1;
			float d2Sq = dx2 * dx2 + dz2 * dz2;
			if (d1Sq > rSq && d2Sq > rSq) continue;

			// Despertar escombro congelado y lanzarlo a los costados/adelante para que las orugas jamás queden encalladas
			esc.Cuerpo.Freeze = false;
			esc.Dormido = false;
			esc.Edad = 0.0f;

			Vector3 rel = p - posTanque;
			rel.Y = 0.0f;
			float lado = rel.Dot(derecha) >= 0.0f ? 1.0f : -1.0f;
			Vector3 dirEmpuje = (dirMov * 0.85f + derecha * (lado * 0.95f) + Vector3.Up * 0.55f).Normalized();
			float velImp = Mathf.Max(11.0f, rapidez * 1.15f);
			esc.Cuerpo.LinearVelocity = dirEmpuje * velImp;

			// Si quedó atrapado exactamente debajo del casco, desactivar su colisión contra las orugas para liberar el tanque
			if (d1Sq < 2.25f * 2.25f && p.Y < posTanque.Y + 1.05f)
			{
				esc.Cuerpo.CollisionLayer = 0;
				esc.Cuerpo.CollisionMask = 0;
			}
		}
	}

	private bool TieneSoporteDebajo(RigidBody3D cuerpo, float distAbajo)
	{
		if (cuerpo == null || !IsInstanceValid(cuerpo) || !cuerpo.IsInsideTree()) return false;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return true;
		Vector3 origen = cuerpo.GlobalPosition;
		Vector3 fin = origen - Vector3.Up * Mathf.Max(0.45f, distAbajo);
		var q = PhysicsRayQueryParameters3D.Create(origen, fin);
		q.Exclude = new Godot.Collections.Array<Rid> { cuerpo.GetRid() };
		return space.IntersectRay(q).Count > 0;
	}

	/// <summary>
	/// Despierta cualquier escombro, tanque de agua o coroto congelado encima o cerca de una pieza destruida
	/// para que caiga por gravedad inmediatamente (cero bloques o losas flotando en el aire).
	/// </summary>
	public void DespertarEscombrosEnArea(Vector3 centro, float radio)
	{
		float rSq = radio * radio;
		foreach (var esc in _escombros)
		{
			if (esc?.Cuerpo == null || !IsInstanceValid(esc.Cuerpo) || !esc.Dormido) continue;
			Vector3 p = esc.Cuerpo.GlobalPosition;
			if (p.Y < centro.Y - 2.5f || p.Y > centro.Y + 14.0f) continue;
			float dx = p.X - centro.X;
			float dz = p.Z - centro.Z;
			if (dx * dx + dz * dz > rSq) continue;

			if (PuedeAplicarImpulsoFisico(esc.Cuerpo))
			{
				esc.Cuerpo.Freeze = false;
				esc.Dormido = false;
				esc.Edad = 0.0f;
				esc.Cuerpo.ApplyCentralImpulse(Vector3.Down * (0.35f * esc.Cuerpo.Mass));
			}
		}

		foreach (var t in _tanquesAguaFisicos)
		{
			if (t == null || t.Destruido || !PuedeAplicarImpulsoFisico(t.Cuerpo) || !t.Dormido) continue;
			Vector3 p = t.Cuerpo.GlobalPosition;
			if (p.Y < centro.Y - 2.5f || p.Y > centro.Y + 14.0f) continue;
			float dx = p.X - centro.X;
			float dz = p.Z - centro.Z;
			if (dx * dx + dz * dz > rSq) continue;

			t.Cuerpo.Freeze = false;
			t.Dormido = false;
			t.Edad = 0.0f;
			t.Cuerpo.ApplyCentralImpulse(Vector3.Down * (0.45f * t.Cuerpo.Mass));
		}

		_mundo?.Interiores?.DespertarCorotosEnArea(centro, radio);
	}

	/// <summary>
	/// Aplica fuerzas físicas de viento huracanado y vórtice de Tornado EF-4 sobre escombros rígidos,
	/// tanques de agua dinámicos y corotos despiertos dentro del área afectada.
	/// </summary>
	public void AplicarFuerzasClimaExtremo(
		Vector3 vientoVec,
		bool tornadoActivo,
		Vector3 centroTornado,
		float radioTornado,
		float fuerzaTornado,
		float dt)
	{
		float vientoMagSq = vientoVec.LengthSquared();
		float rSq = radioTornado * radioTornado;

		foreach (var esc in _escombros)
		{
			if (esc?.Cuerpo == null || !IsInstanceValid(esc.Cuerpo)) continue;
			var rb = esc.Cuerpo;
			if (!PuedeAplicarImpulsoFisico(rb)) continue;
			Vector3 p = rb.GlobalPosition;

			if (tornadoActivo)
			{
				float dx = centroTornado.X - p.X;
				float dz = centroTornado.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq < rSq && p.Y < centroTornado.Y + 46.0f)
				{
					float dist = Mathf.Sqrt(dSq);
					float factor = Mathf.Clamp(1.0f - dist / radioTornado, 0.0f, 1.0f);
					Vector3 hacia = dist > 0.3f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
					Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
					if (esc.Dormido)
					{
						rb.Freeze = false;
						esc.Dormido = false;
						esc.Edad = 0.0f;
					}
					float lift = dist < 18.0f ? (22.0f * (1.0f - dist / 18.0f)) : (5.0f * factor);
					Vector3 acel = (hacia * (16.0f * factor) + tang * (24.0f * factor * factor) + Vector3.Up * lift) * fuerzaTornado;
					if (rb.LinearVelocity.Length() < 26.0f)
					{
						rb.ApplyCentralImpulse(acel * rb.Mass * dt);
					}
					continue;
				}
			}

			if (!esc.Dormido && vientoMagSq > 36.0f && rb.Mass < 180.0f && rb.LinearVelocity.Length() < 12.0f)
			{
				rb.ApplyCentralImpulse(vientoVec * (0.28f * rb.Mass * dt));
			}
		}

		foreach (var c in _corotosDespiertos)
		{
			if (c == null || !IsInstanceValid(c) || c.Destruido) continue;
			if (!PuedeAplicarImpulsoFisico(c)) continue;
			Vector3 p = c.GlobalPosition;

			if (tornadoActivo)
			{
				float dx = centroTornado.X - p.X;
				float dz = centroTornado.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq < rSq && p.Y < centroTornado.Y + 40.0f)
				{
					float dist = Mathf.Sqrt(dSq);
					float factor = Mathf.Clamp(1.0f - dist / radioTornado, 0.0f, 1.0f);
					Vector3 hacia = dist > 0.3f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
					Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
					if (c.Freeze) c.Freeze = false;
					float lift = dist < 16.0f ? (19.0f * (1.0f - dist / 16.0f)) : (4.0f * factor);
					Vector3 imp = (hacia * (14.0f * factor) + tang * (20.0f * factor * factor) + Vector3.Up * lift) * (Mathf.Clamp(c.Mass, 2.0f, 65.0f) * dt * fuerzaTornado);
					if (c.LinearVelocity.Length() < 22.0f)
					{
						c.ApplyCentralImpulse(imp);
					}
					continue;
				}
			}

			if (!c.Freeze && vientoMagSq > 49.0f && c.Mass <= 22.0f && c.LinearVelocity.Length() < 10.0f)
			{
				c.ApplyCentralImpulse(vientoVec * (0.22f * c.Mass * dt));
			}
		}
	}

	private void ActualizarEscombros(float dt)
	{
		bool revisarGolpeJugador = _jugador != null && IsInstanceValid(_jugador) && !_jugador.EstaMuerto && !_jugador.EnModoDron && !_jugador.EnTanque;
		Vector3 posJugador = revisarGolpeJugador ? (_jugador.GlobalPosition + Vector3.Up * 1.0f) : Vector3.Zero;

		// Revisión rotativa ultra-ligera: en móvil solo cada 6 ticks y máx 2 escombros dormidos (evita 168 raycasts/s inútiles contra el terreno 67k tris)
		bool chequearDormidosEsteTick = !_esMovilDest || ((++_tickEscombrosMovil % 6) == 0);
		int maxDormidosTick = _esMovilDest ? 2 : 6;
		int idx = 0;
		int revisadosDormidos = 0;
		int total = _escombros.Count;
		int startIdx = total > 0 ? (_indiceChequeoDormidos % total) : 0;

		foreach (var esc in _escombros)
		{
			int curIdx = idx++;
			if (esc.Cuerpo == null || !IsInstanceValid(esc.Cuerpo)) continue;

			if (esc.Dormido)
			{
				if (chequearDormidosEsteTick && revisadosDormidos < maxDormidosTick && (curIdx >= startIdx || (startIdx + maxDormidosTick > total && curIdx < (startIdx + maxDormidosTick) % total)))
				{
					revisadosDormidos++;
					if (!TieneSoporteDebajo(esc.Cuerpo, esc.HalfY + 0.36f) && PuedeAplicarImpulsoFisico(esc.Cuerpo))
					{
						esc.Cuerpo.Freeze = false;
						esc.Dormido = false;
						esc.Edad = 0.0f;
						esc.Cuerpo.ApplyCentralImpulse(Vector3.Down * (0.40f * esc.Cuerpo.Mass));
					}
				}
				continue;
			}

			esc.Edad += dt;
			if (esc.CooldownGolpeJugador > 0.0f) esc.CooldownGolpeJugador -= dt;

			// Impacto cinético real de escombros cayendo o volando contra el jugador (E = 0.5 * m * v²)
			if (revisarGolpeJugador && esc.CooldownGolpeJugador <= 0.0f)
			{
				Vector3 vel = esc.Cuerpo.LinearVelocity;
				float speedSq = vel.LengthSquared();
				if (speedSq >= 4.2f * 4.2f)
				{
					Vector3 pe = esc.Cuerpo.GlobalPosition;
					if (pe.DistanceSquaredTo(posJugador) <= 1.22f * 1.22f)
					{
						float v = Mathf.Sqrt(speedSq);
						float masa = Mathf.Clamp(esc.Cuerpo.Mass, 1.5f, 38.0f);
						float energia = 0.5f * masa * speedSq;
						float dano = Mathf.Clamp(energia * 0.048f, 6.0f, 54.0f);
						Vector3 emp = (vel / v) * Mathf.Clamp(v * 0.42f, 2.5f, 9.5f);
						_jugador.RecibirImpactoEscombro(dano, pe, emp, "¡TE GOLPEÓ UN ESCOMBRO!");
						esc.CooldownGolpeJugador = 0.90f;
					}
				}
			}

			// Dormir escombros asentados tras 2.2s SOLO si descansan sobre una superficie sólida real debajo
			if (esc.Edad > 2.2f && esc.Cuerpo.LinearVelocity.LengthSquared() < 0.08f && esc.Cuerpo.AngularVelocity.LengthSquared() < 0.10f)
			{
				if (TieneSoporteDebajo(esc.Cuerpo, esc.HalfY + 0.36f))
				{
					esc.Cuerpo.Freeze = true;
					esc.Dormido = true;
				}
				else
				{
					esc.Edad = 2.0f;
				}
			}
		}
		if (total > 0 && chequearDormidosEsteTick) _indiceChequeoDormidos = (_indiceChequeoDormidos + maxDormidosTick) % total;
	}

	private void ActualizarVfx(float dt)
	{
		for (int i = _vfx.Count - 1; i >= 0; i--)
		{
			var p = _vfx[i];
			p.Edad += dt;
			if (p.Edad >= p.Duracion || p.Nodo == null || !IsInstanceValid(p.Nodo))
			{
				if (p.Nodo != null && IsInstanceValid(p.Nodo))
				{
					p.Nodo.Visible = false;
					_poolVfxLibres.Push(p);
				}
				_vfx.RemoveAt(i);
				continue;
			}

			float t = p.Edad / p.Duracion;
			p.Nodo.Position += p.Velocidad * dt;
			p.Velocidad *= (1.0f - 1.8f * dt);
			float s = Mathf.Lerp(p.EscalaInicial, p.EscalaFinal, Mathf.Sqrt(t));
			p.Nodo.Scale = Vector3.One * s;

			Color c = p.ColorBase;
			c.A = p.ColorBase.A * (1.0f - t);
			p.Mat.AlbedoColor = c;
		}

		for (int i = _ondasChoque.Count - 1; i >= 0; i--)
		{
			var o = _ondasChoque[i];
			o.Edad += dt;
			if (o.Edad >= o.Duracion || o.Nodo == null || !IsInstanceValid(o.Nodo))
			{
				if (o.Nodo != null && IsInstanceValid(o.Nodo)) o.Nodo.QueueFree();
				_ondasChoque.RemoveAt(i);
				continue;
			}
			float t = o.Edad / o.Duracion;
			float r = Mathf.Lerp(2.0f, o.EscalaFinal, 1.0f - Mathf.Pow(1.0f - t, 2.2f));
			o.Nodo.Scale = new Vector3(r, Mathf.Lerp(1.6f, 0.35f, t), r);
			Color c = o.Mat.AlbedoColor;
			c.A = 0.85f * (1.0f - t) * (1.0f - t);
			o.Mat.AlbedoColor = c;
		}

		for (int i = _lucesFlash.Count - 1; i >= 0; i--)
		{
			var lf = _lucesFlash[i];
			lf.Edad += dt;
			if (lf.Edad >= lf.Duracion || lf.Luz == null || !IsInstanceValid(lf.Luz))
			{
				if (lf.Luz != null && IsInstanceValid(lf.Luz)) lf.Luz.QueueFree();
				_lucesFlash.RemoveAt(i);
				continue;
			}
			float t = lf.Edad / lf.Duracion;
			lf.Luz.LightEnergy = lf.EnergiaIni * (1.0f - t) * (1.0f - t);
		}
	}
}

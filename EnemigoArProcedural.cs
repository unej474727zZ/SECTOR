using Godot;
using System;
using System.Collections.Generic;

public enum TipoEnemigoAr
{
	DronTactico = 0,
	DronKamikaze = 1,
	DronPesado = 2,
	TorretaTripode = 3,
	OrbeCentinela = 4,
	AranaMecanica = 5,
	MiniHeliArtillado = 6,
	DronNodriza = 7,
}

/// <summary>
/// Roster completo de 8 enemigos AR 100% procedurales (cero modelos .glb externos, mínimo costo GPU en Moto G15):
/// 1. DronTactico       — Quadcopter con aros protectores, luces de navegación, láser de aviso y caída en espiral en llamas.
/// 2. DronKamikaze      — FPV compacto parpadeante que pita cada vez más rápido (beep C4) y se lanza en picada explosiva.
/// 3. DronPesado        — Hexacóptero blindado con escudo holográfico rompible, ráfagas triples y gran onda expansiva.
/// 4. TorretaTripode    — Trípode de piso con aro de escaneo, cañón doble con retroceso y láser 3 fases (cian→amarillo→rojo).
/// 5. OrbeCentinela     — Núcleo flotante con 3 anillos giroscópicos que esquiva/teletransporta lateralmente al recibir impacto.
/// 6. AranaMecanica     — Araña-bot cuadrúpeda en el piso con 4 patas articuladas animadas y salto táctico al acercarse.
/// 7. MiniHeliArtillado — Helicóptero cañonero miniatura (rotor principal + cola + patines + pods) con ráfagas y micro-cohetes.
/// 8. DronNodriza       — Jefe aéreo octagonal con escudo energético que despliega drones kamikaze periódicamente.
/// </summary>
public partial class EnemigoArProcedural : CharacterBody3D
{
	public TipoEnemigoAr Tipo { get; private set; }
	public float Hp { get; private set; } = 45.0f;
	public float HpMax { get; private set; } = 45.0f;
	public float EscudoHp { get; private set; } = 0.0f;
	public float EscudoMax { get; private set; } = 0.0f;
	public bool Muerto { get; private set; } = false;
	public bool EnCaidaFatal { get; private set; } = false;

	public bool EsVolador => Tipo != TipoEnemigoAr.TorretaTripode && Tipo != TipoEnemigoAr.AranaMecanica;
	public bool EsAmenazaUrgente => Tipo == TipoEnemigoAr.DronKamikaze || Tipo == TipoEnemigoAr.DronNodriza || _fijandoBlanco;
	public Color ColorIndicador360 => Tipo switch
	{
		TipoEnemigoAr.DronKamikaze => new Color(1.00f, 0.88f, 0.14f),
		TipoEnemigoAr.DronPesado => new Color(0.28f, 0.94f, 1.00f),
		TipoEnemigoAr.TorretaTripode => new Color(0.22f, 0.96f, 0.78f),
		TipoEnemigoAr.OrbeCentinela => new Color(1.00f, 0.30f, 0.92f),
		TipoEnemigoAr.AranaMecanica => new Color(1.00f, 0.42f, 0.14f),
		TipoEnemigoAr.MiniHeliArtillado => new Color(1.00f, 0.56f, 0.18f),
		TipoEnemigoAr.DronNodriza => new Color(1.00f, 0.74f, 0.16f),
		_ => new Color(1.00f, 0.24f, 0.24f),
	};

	public event Action<Vector3> AlDesplegarKamikaze;
	public event Action<EnemigoArProcedural, bool> AlMorir;
	public Func<Vector3> ObtenerObjetivoPersonalizado { get; set; }
	public bool OrbitarObjetivoPersonalizado { get; set; } = false;
	public Action<float, Vector3> AlDanarObjetivoPersonalizado { get; set; }
	public bool EscudoInvulnerablePorGeneradores { get; set; } = false;
	public bool EsJefeMision { get; set; } = false;
	private float _cooldownAvisoGeneradores = 0.0f;

	private Jugador _jugador;
	private GestorCombate _combate;
	private GestorDestruccion _gestor;

	// Visuales animados
	private Node3D _cuerpo;
	private readonly List<Node3D> _rotores = new();
	private Node3D _rotorCola;
	private readonly List<Node3D> _anillosGiro = new();
	private readonly List<Node3D> _patasArana = new();
	private Node3D _cabezaTorreta;
	private Node3D _canonesTorreta;
	private MeshInstance3D _ojoLed;
	private MeshInstance3D _mallaEscudo;
	private StandardMaterial3D _matEscudoInst;
	private MeshInstance3D _laser;
	private StandardMaterial3D _matOjo;
	private StandardMaterial3D _matLaser;
	private MeshInstance3D _barraHpFill;
	private StandardMaterial3D _matBarraHp;
	private MeshInstance3D _barraEscudoFill;
	private Label3D _etiqueta;

	// Micro-cohetes visibles lanzados por MiniHeliArtillado
	private sealed class MicroCoheteAr
	{
		public MeshInstance3D Nodo;
		public Vector3 Vel;
		public float Vida;
		public float AcumHumo;
	}
	private readonly List<MicroCoheteAr> _cohetesActivos = new();

	// Recursos compartidos ultra-livianos (0 duplicación de mallas)
	private static BoxMesh _boxUnit;
	private static SphereMesh _sphereLow;
	private static CylinderMesh _cylLow;
	private static TorusMesh _torusLow;
	private static TorusMesh _torusGuard;
	private static ArrayMesh _meshRotorCruz;
	private static StandardMaterial3D _matChasisOscuro;
	private static StandardMaterial3D _matMetalGris;
	private static StandardMaterial3D _matAmarilloKam;
	private static StandardMaterial3D _matBlindadoPesado;
	private static StandardMaterial3D _matHeliVerde;
	private static StandardMaterial3D _matCabinaVidrio;
	private static StandardMaterial3D _matOroNodriza;
	private static StandardMaterial3D _matAranaRoja;
	private static StandardMaterial3D _matEscudoCian;
	private static StandardMaterial3D _matRotor;
	private static StandardMaterial3D _matOrbeMetal;
	private static StandardMaterial3D _matNavVerde;
	private static StandardMaterial3D _matNavRojo;
	private static StandardMaterial3D _matCoheteBrillante;
	private static StandardMaterial3D _matBarraEscudo;

	// IA y estado de combate
	private float _anguloOrbita = 0.0f;
	private float _velOrbita = 0.75f;
	private float _radioOrbita = 5.8f;
	private float _alturaRelObj = 2.2f;
	private float _faseBob = 0.0f;
	private float _tiempoVida = 0.0f;

	private float _cooldownDisparo = 1.6f;
	private float _timerAvisoLaser = 0.0f;
	private float _durAvisoLaser = 0.55f;
	private bool _fijandoBlanco = false;
	private int _rafagaRestante = 0;
	private float _timerEntreBalas = 0.0f;
	private float _retrocesoCanon = 0.0f;
	private float _cooldownCoheteHeli = 4.2f;
	private float _cooldownSpawnNodriza = 5.5f;
	private float _cooldownSaltoArana = 2.4f;
	private float _velSaltoYArana = 0.0f;
	private float _offsetYArana = 0.0f;

	private float _timerFlashGolpe = 0.0f;
	private float _timerFlashEscudo = 0.0f;
	private float _timerBeepKam = 0.0f;
	private float _velRotor = 28.0f;
	private float _timerCaida = 0.0f;
	private float _acumHumoCaida = 0.0f;
	private float _acumHumoDano = 0.0f;
	private Vector3 _velCaida = Vector3.Zero;
	private Vector3 _giroCaida = Vector3.Zero;
	private Vector3 _knockback = Vector3.Zero;
	private float _cooldownEsquivaOrbe = 0.0f;
	private int _puntosBaja = 140;
	private string _nombreBase = "DRON";

	private static void AsegurarRecursosCompartidos()
	{
		if (_boxUnit != null) return;
		_boxUnit = new BoxMesh { Size = Vector3.One };
		_sphereLow = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 10, Rings = 6 };
		_cylLow = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1.0f, RadialSegments = 8 };
		_torusLow = new TorusMesh { InnerRadius = 0.72f, OuterRadius = 0.85f, Rings = 14, RingSegments = 6 };
		_torusGuard = new TorusMesh { InnerRadius = 0.21f, OuterRadius = 0.25f, Rings = 10, RingSegments = 5 };

		// Malla única de hélice en cruz (1 draw call por rotor en lugar de 2!)
		var stRot = new SurfaceTool();
		stRot.Begin(Mesh.PrimitiveType.Triangles);
		stRot.AppendFrom(_boxUnit, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(0.44f, 0.015f, 0.055f)), Vector3.Zero));
		stRot.AppendFrom(_boxUnit, 0, new Transform3D(Basis.Identity.Scaled(new Vector3(0.055f, 0.015f, 0.44f)), Vector3.Zero));
		_meshRotorCruz = stRot.Commit();

		_matChasisOscuro = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.16f, 0.21f), Metallic = 0.58f, Roughness = 0.38f };
		_matMetalGris = new StandardMaterial3D { AlbedoColor = new Color(0.50f, 0.54f, 0.60f), Metallic = 0.76f, Roughness = 0.30f };
		_matAmarilloKam = new StandardMaterial3D { AlbedoColor = new Color(1.00f, 0.80f, 0.12f), Metallic = 0.32f, Roughness = 0.42f };
		_matBlindadoPesado = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.28f, 0.36f), Metallic = 0.70f, Roughness = 0.34f };
		_matHeliVerde = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.33f, 0.24f), Metallic = 0.48f, Roughness = 0.42f };
		_matCabinaVidrio = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.64f, 0.82f), Metallic = 0.85f, Roughness = 0.14f };
		_matOroNodriza = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.66f, 0.18f), Metallic = 0.78f, Roughness = 0.26f };
		_matAranaRoja = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.12f, 0.12f), Metallic = 0.52f, Roughness = 0.36f };
		_matEscudoCian = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.22f, 0.94f, 1.00f, 0.72f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};
		_matRotor = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.82f, 0.88f, 0.96f, 0.76f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		_matOrbeMetal = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.40f, 0.50f), Metallic = 0.86f, Roughness = 0.20f };
		_matNavVerde = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.20f, 1.00f, 0.42f) };
		_matNavRojo = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.00f, 0.18f, 0.18f) };
		_matCoheteBrillante = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.00f, 0.68f, 0.18f) };
		_matBarraEscudo = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 0.94f, 1.00f), NoDepthTest = true };
	}

	private static void MirarSeguro(Node3D nodo, Vector3 origen, Vector3 destino)
	{
		Vector3 d = destino - origen;
		if (d.LengthSquared() < 0.0004f) return;
		Vector3 dir = d.Normalized();
		Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.94f ? Vector3.Right : Vector3.Up;
		nodo.LookAtFromPosition(origen, destino, up);
	}

	public void Inicializar(
		TipoEnemigoAr tipo,
		Vector3 posInicial,
		float anguloOrbitaIni,
		Jugador jugador,
		GestorCombate combate,
		GestorDestruccion gestor)
	{
		AsegurarRecursosCompartidos();
		Tipo = tipo;
		_jugador = jugador;
		_combate = combate;
		_gestor = gestor;
		_anguloOrbita = anguloOrbitaIni;
		_faseBob = (float)GD.RandRange(0.0, Mathf.Tau);

		CollisionLayer = 1;
		CollisionMask = 0; // Movimiento 100% libre en AR sin colisionadores fantasmas
		GlobalPosition = posInicial;

		switch (tipo)
		{
			case TipoEnemigoAr.DronTactico:
				HpMax = Hp = 46.0f;
				_radioOrbita = (float)GD.RandRange(4.8, 7.6);
				_alturaRelObj = (float)GD.RandRange(1.75, 3.30);
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * (float)GD.RandRange(0.45, 0.78);
				_cooldownDisparo = (float)GD.RandRange(1.2, 2.2);
				_durAvisoLaser = 0.55f;
				_puntosBaja = 150;
				_nombreBase = "🛸 DRON CAZADOR";
				break;
			case TipoEnemigoAr.DronKamikaze:
				HpMax = Hp = 28.0f;
				_radioOrbita = (float)GD.RandRange(6.8, 9.5);
				_alturaRelObj = (float)GD.RandRange(1.30, 2.35);
				_velOrbita = 0.0f;
				_cooldownDisparo = 99.0f;
				_puntosBaja = 220;
				_nombreBase = "💥 KAMIKAZE FPV";
				break;
			case TipoEnemigoAr.DronPesado:
				HpMax = Hp = 115.0f;
				EscudoMax = EscudoHp = 65.0f;
				_radioOrbita = (float)GD.RandRange(5.8, 8.2);
				_alturaRelObj = (float)GD.RandRange(2.20, 3.60);
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.30f;
				_cooldownDisparo = (float)GD.RandRange(1.6, 2.6);
				_durAvisoLaser = 0.65f;
				_puntosBaja = 300;
				_nombreBase = "🛡️ DRON ESCUDO";
				break;
			case TipoEnemigoAr.TorretaTripode:
				HpMax = Hp = 95.0f;
				_radioOrbita = (float)GD.RandRange(4.8, 7.2);
				_alturaRelObj = 0.0f;
				_velOrbita = 0.0f;
				_cooldownDisparo = (float)GD.RandRange(1.4, 2.3);
				_durAvisoLaser = 0.75f;
				_puntosBaja = 210;
				_nombreBase = "🔫 TORRETA AR";
				break;
			case TipoEnemigoAr.OrbeCentinela:
				HpMax = Hp = 70.0f;
				_radioOrbita = (float)GD.RandRange(5.2, 7.8);
				_alturaRelObj = (float)GD.RandRange(1.90, 3.20);
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.62f;
				_cooldownDisparo = (float)GD.RandRange(1.3, 2.2);
				_durAvisoLaser = 0.45f;
				_puntosBaja = 240;
				_nombreBase = "🔮 ORBE CENTINELA";
				break;
			case TipoEnemigoAr.AranaMecanica:
				HpMax = Hp = 68.0f;
				_radioOrbita = (float)GD.RandRange(5.5, 8.0);
				_alturaRelObj = 0.0f;
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.55f;
				_cooldownDisparo = (float)GD.RandRange(1.5, 2.4);
				_durAvisoLaser = 0.42f;
				_puntosBaja = 210;
				_nombreBase = "🕷️ ARAÑA-BOT";
				break;
			case TipoEnemigoAr.MiniHeliArtillado:
				HpMax = Hp = 130.0f;
				_radioOrbita = (float)GD.RandRange(6.8, 9.6);
				_alturaRelObj = (float)GD.RandRange(2.85, 4.30);
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.48f;
				_cooldownDisparo = (float)GD.RandRange(1.6, 2.5);
				_durAvisoLaser = 0.50f;
				_cooldownCoheteHeli = (float)GD.RandRange(3.2, 5.2);
				_puntosBaja = 340;
				_nombreBase = "🚁 MINI-HELI CAÑONERO";
				break;
			case TipoEnemigoAr.DronNodriza:
				HpMax = Hp = 190.0f;
				EscudoMax = EscudoHp = 110.0f;
				_radioOrbita = (float)GD.RandRange(7.4, 9.8);
				_alturaRelObj = (float)GD.RandRange(3.10, 4.40);
				_velOrbita = (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.22f;
				_cooldownDisparo = (float)GD.RandRange(1.8, 2.8);
				_durAvisoLaser = 0.70f;
				_cooldownSpawnNodriza = 5.5f;
				_puntosBaja = 450;
				_nombreBase = "👑 DRON NODRIZA";
				break;
		}

		Name = $"EnemigoAr_{tipo}";
		ConstruirGeometria();
		ConstruirHudFlotante();
	}

	public void ConfigurarEscaladoMision(float multHp, float multEscudo, string nombrePersonalizado = null, int puntosPersonalizados = -1)
	{
		HpMax = Mathf.Max(15.0f, HpMax * multHp);
		Hp = HpMax;
		if (EscudoMax > 0.0f)
		{
			EscudoMax = Mathf.Max(20.0f, EscudoMax * multEscudo);
			EscudoHp = EscudoMax;
		}
		if (!string.IsNullOrEmpty(nombrePersonalizado))
		{
			_nombreBase = nombrePersonalizado;
			if (_etiqueta != null) _etiqueta.Text = _nombreBase;
		}
		if (puntosPersonalizados > 0) _puntosBaja = puntosPersonalizados;
		ActualizarBarras();
	}

	public void RomperEscudoPorGeneradores()
	{
		EscudoInvulnerablePorGeneradores = false;
		EscudoHp = 0.0f;
		if (_mallaEscudo != null) _mallaEscudo.Visible = false;
		if (_barraEscudoFill != null) _barraEscudoFill.Visible = false;
		_gestor?.CrearOndaChoqueHorizontal(GlobalPosition, 5.2f, 0.36f);
		_gestor?.CrearFlashLuzTemporal(GlobalPosition, 16.0f, 9.0f, 0.25f);
		_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
		ActualizarBarras();
	}

	private void AgregarRotorEn(Node3D padre, Vector3 pos, float esc, bool conProtector)
	{
		padre.AddChild(new MeshInstance3D
		{
			Mesh = _cylLow,
			Position = pos + new Vector3(0.0f, 0.035f, 0.0f) * esc,
			Scale = new Vector3(0.09f, 0.07f, 0.09f) * esc,
			MaterialOverride = _matChasisOscuro,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		if (conProtector)
		{
			padre.AddChild(new MeshInstance3D
			{
				Mesh = _torusGuard,
				Position = pos + new Vector3(0.0f, 0.06f, 0.0f) * esc,
				Scale = Vector3.One * esc,
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
		var hub = new Node3D { Position = pos + new Vector3(0.0f, 0.085f, 0.0f) * esc };
		hub.AddChild(new MeshInstance3D
		{
			Mesh = _meshRotorCruz,
			Scale = Vector3.One * esc,
			MaterialOverride = _matRotor,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		padre.AddChild(hub);
		_rotores.Add(hub);
	}

	private void ConstruirGeometria()
	{
		_cuerpo = new Node3D { Name = "CuerpoProcedural" };
		AddChild(_cuerpo);

		Color colOjo = ColorIndicador360;
		_matOjo = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = colOjo,
		};
		_matLaser = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(colOjo.R, colOjo.G, colOjo.B, 0.72f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};

		float colRadio = 0.62f;
		float colAlto = 0.56f;
		Vector3 colOffset = Vector3.Zero;

		if (Tipo == TipoEnemigoAr.DronTactico || Tipo == TipoEnemigoAr.DronKamikaze)
		{
			bool kam = Tipo == TipoEnemigoAr.DronKamikaze;
			float esc = kam ? 0.86f : 1.08f;
			colRadio = 0.64f * esc;
			colAlto = 0.44f * esc;

			// Fuselaje central + placa superior
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Scale = new Vector3(0.42f, 0.16f, 0.54f) * esc,
				MaterialOverride = kam ? _matAmarilloKam : _matChasisOscuro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Position = new Vector3(0.0f, 0.11f, 0.02f) * esc,
				Scale = new Vector3(0.28f, 0.07f, 0.34f) * esc,
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			// 4 brazos en X + rotores + aros protectores
			Vector3[] posBrazos =
			{
				new Vector3(-0.36f, 0.03f, -0.36f) * esc,
				new Vector3( 0.36f, 0.03f, -0.36f) * esc,
				new Vector3(-0.36f, 0.03f,  0.36f) * esc,
				new Vector3( 0.36f, 0.03f,  0.36f) * esc,
			};
			for (int b = 0; b < posBrazos.Length; b++)
			{
				Vector3 pb = posBrazos[b];
				float yaw = Mathf.Atan2(pb.X, pb.Z);
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = pb * 0.52f,
					Rotation = new Vector3(0.0f, yaw, 0.0f),
					Scale = new Vector3(0.055f, 0.045f, 0.52f) * esc,
					MaterialOverride = _matMetalGris,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				AgregarRotorEn(_cuerpo, pb, esc, conProtector: !kam);
				// Luces de navegación (rojo izq / verde der)
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _sphereLow,
					Position = pb + new Vector3(0.0f, -0.04f, 0.0f) * esc,
					Scale = Vector3.One * (0.065f * esc),
					MaterialOverride = (pb.X < 0.0f) ? _matNavRojo : _matNavVerde,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}

			// Gimbal inferior / ojiva explosiva kamikaze
			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = kam ? new Vector3(0.0f, 0.0f, -0.34f) * esc : new Vector3(0.0f, -0.10f, -0.24f) * esc,
				Scale = Vector3.One * (kam ? 0.24f : 0.17f) * esc,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_ojoLed);
		}
		else if (Tipo == TipoEnemigoAr.DronPesado || Tipo == TipoEnemigoAr.DronNodriza)
		{
			bool nodriza = Tipo == TipoEnemigoAr.DronNodriza;
			float esc = nodriza ? 1.85f : 1.38f;
			colRadio = 0.78f * esc;
			colAlto = 0.52f * esc;

			// Cuerpo central cilíndrico blindado + anillo exterior
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Scale = new Vector3(0.74f, 0.24f, 0.74f) * esc,
				MaterialOverride = nodriza ? _matOroNodriza : _matBlindadoPesado,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _torusLow,
				Scale = new Vector3(0.68f, 0.28f, 0.68f) * esc,
				MaterialOverride = nodriza ? _matChasisOscuro : _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			// 6 brazos (hexacóptero) o 4 turbinas gruesas para Nodriza
			int nBrazos = nodriza ? 4 : 6;
			for (int k = 0; k < nBrazos; k++)
			{
				float a = k * (Mathf.Tau / nBrazos) + (nodriza ? Mathf.Pi * 0.25f : 0.0f);
				Vector3 pb = new Vector3(Mathf.Cos(a) * 0.62f, 0.04f, Mathf.Sin(a) * 0.62f) * esc;
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = pb * 0.54f,
					Rotation = new Vector3(0.0f, -a, 0.0f),
					Scale = new Vector3(0.54f, 0.06f, 0.08f) * esc,
					MaterialOverride = _matMetalGris,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				AgregarRotorEn(_cuerpo, pb, esc * 0.82f, conProtector: true);
			}

			// Doble cañón ventral / compuerta de drones
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Position = new Vector3(-0.16f, -0.14f, -0.32f) * esc,
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				Scale = new Vector3(0.06f, 0.36f, 0.06f) * esc,
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Position = new Vector3(0.16f, -0.14f, -0.32f) * esc,
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				Scale = new Vector3(0.06f, 0.36f, 0.06f) * esc,
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(0.0f, 0.02f, -0.38f) * esc,
				Scale = Vector3.One * (0.20f * esc),
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_ojoLed);

			// Escudo de energía holográfico rompible!
			_matEscudoInst = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = nodriza ? new Color(1.00f, 0.78f, 0.22f, 0.26f) : new Color(0.22f, 0.94f, 1.00f, 0.26f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_mallaEscudo = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Scale = new Vector3(1.68f, 0.88f, 1.68f) * esc,
				MaterialOverride = _matEscudoInst,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_mallaEscudo);

			var aroE = new MeshInstance3D
			{
				Mesh = _torusLow,
				Scale = new Vector3(1.06f, 0.45f, 1.06f) * esc,
				MaterialOverride = _matEscudoCian,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(aroE);
			_anillosGiro.Add(aroE);
		}
		else if (Tipo == TipoEnemigoAr.TorretaTripode)
		{
			colRadio = 0.65f;
			colAlto = 1.44f;
			colOffset = new Vector3(0.0f, 0.72f, 0.0f);

			for (int k = 0; k < 3; k++)
			{
				float a = k * (Mathf.Tau / 3.0f);
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = new Vector3(Mathf.Cos(a) * 0.36f, 0.44f, Mathf.Sin(a) * 0.36f),
					Rotation = new Vector3(Mathf.Sin(a) * 0.52f, 0.0f, -Mathf.Cos(a) * 0.52f),
					Scale = new Vector3(0.09f, 1.04f, 0.09f),
					MaterialOverride = _matMetalGris,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}
			// Aro luminoso de escaneo en el piso
			var aroBase = new MeshInstance3D
			{
				Mesh = _torusLow,
				Position = new Vector3(0.0f, 0.06f, 0.0f),
				Scale = new Vector3(0.80f, 0.22f, 0.80f),
				MaterialOverride = _matEscudoCian,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(aroBase);
			_anillosGiro.Add(aroBase);

			_cabezaTorreta = new Node3D { Position = new Vector3(0.0f, 0.98f, 0.0f) };
			_cabezaTorreta.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Scale = new Vector3(0.46f, 0.32f, 0.58f),
				MaterialOverride = _matChasisOscuro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_canonesTorreta = new Node3D();
			_canonesTorreta.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Position = new Vector3(-0.12f, 0.0f, -0.48f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				Scale = new Vector3(0.075f, 0.56f, 0.075f),
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_canonesTorreta.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Position = new Vector3(0.12f, 0.0f, -0.48f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				Scale = new Vector3(0.075f, 0.56f, 0.075f),
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cabezaTorreta.AddChild(_canonesTorreta);

			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(0.0f, 0.19f, -0.20f),
				Scale = Vector3.One * 0.18f,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cabezaTorreta.AddChild(_ojoLed);
			_cuerpo.AddChild(_cabezaTorreta);
		}
		else if (Tipo == TipoEnemigoAr.OrbeCentinela)
		{
			colRadio = 0.68f;
			colAlto = 1.24f;
			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Scale = Vector3.One * 0.58f,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_ojoLed);

			// 3 anillos giroscópicos contrarrotantes
			Vector3[] rots = { Vector3.Zero, new Vector3(90.0f, 0.0f, 0.0f), new Vector3(45.0f, 0.0f, 45.0f) };
			float[] escs = { 0.72f, 0.86f, 1.00f };
			for (int r = 0; r < 3; r++)
			{
				var an = new MeshInstance3D
				{
					Mesh = _torusLow,
					RotationDegrees = rots[r],
					Scale = Vector3.One * escs[r],
					MaterialOverride = (r == 1) ? _matEscudoCian : _matOrbeMetal,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				};
				_cuerpo.AddChild(an);
				_anillosGiro.Add(an);
			}
		}
		else if (Tipo == TipoEnemigoAr.AranaMecanica)
		{
			colRadio = 0.72f;
			colAlto = 0.90f;
			colOffset = new Vector3(0.0f, 0.45f, 0.0f);

			// Cuerpo central acorazado de la araña-bot
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(0.0f, 0.50f, 0.0f),
				Scale = new Vector3(0.68f, 0.42f, 0.82f),
				MaterialOverride = _matAranaRoja,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(-0.12f, 0.54f, -0.36f),
				Scale = Vector3.One * 0.13f,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_ojoLed);
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(0.12f, 0.54f, -0.36f),
				Scale = Vector3.One * 0.13f,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			// 4 patas articuladas (pivote en cadera para animación de caminata real!)
			float[] angPatas = { -45.0f, 45.0f, -135.0f, 135.0f };
			foreach (float deg in angPatas)
			{
				var pivPata = new Node3D
				{
					Position = new Vector3(0.0f, 0.48f, 0.0f),
					RotationDegrees = new Vector3(0.0f, deg, 0.0f),
				};
				// Fémur hacia afuera y arriba
				pivPata.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = new Vector3(0.32f, 0.10f, 0.0f),
					RotationDegrees = new Vector3(0.0f, 0.0f, 22.0f),
					Scale = new Vector3(0.46f, 0.08f, 0.09f),
					MaterialOverride = _matMetalGris,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				// Tibia hacia abajo hasta el piso
				pivPata.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = new Vector3(0.58f, -0.18f, 0.0f),
					RotationDegrees = new Vector3(0.0f, 0.0f, -68.0f),
					Scale = new Vector3(0.64f, 0.07f, 0.08f),
					MaterialOverride = _matChasisOscuro,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				_cuerpo.AddChild(pivPata);
				_patasArana.Add(pivPata);
			}
		}
		else // MiniHeliArtillado
		{
			colRadio = 0.88f;
			colAlto = 0.74f;

			// Fuselaje principal + cabina de vidrio cian
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Scale = new Vector3(0.52f, 0.42f, 1.18f),
				MaterialOverride = _matHeliVerde,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Position = new Vector3(0.0f, 0.04f, -0.58f),
				RotationDegrees = new Vector3(-24.0f, 0.0f, 0.0f),
				Scale = new Vector3(0.44f, 0.28f, 0.44f),
				MaterialOverride = _matCabinaVidrio,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			// Botalón de cola + estabilizador vertical
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Position = new Vector3(0.0f, 0.06f, 0.96f),
				Scale = new Vector3(0.14f, 0.14f, 1.15f),
				MaterialOverride = _matHeliVerde,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Position = new Vector3(0.0f, 0.22f, 1.48f),
				Scale = new Vector3(0.06f, 0.42f, 0.20f),
				MaterialOverride = _matChasisOscuro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			// Patines inferiores + pods de cohetes laterales
			foreach (float sx in new[] { -0.34f, 0.34f })
			{
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _boxUnit,
					Position = new Vector3(sx, -0.30f, -0.05f),
					Scale = new Vector3(0.05f, 0.05f, 1.05f),
					MaterialOverride = _matMetalGris,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				_cuerpo.AddChild(new MeshInstance3D
				{
					Mesh = _cylLow,
					Position = new Vector3(sx * 1.25f, -0.06f, -0.12f),
					RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
					Scale = new Vector3(0.16f, 0.44f, 0.16f),
					MaterialOverride = _matChasisOscuro,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}
			// Mástil + Rotor principal grande
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _cylLow,
				Position = new Vector3(0.0f, 0.30f, 0.0f),
				Scale = new Vector3(0.08f, 0.24f, 0.08f),
				MaterialOverride = _matMetalGris,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			var rotorMain = new Node3D { Position = new Vector3(0.0f, 0.40f, 0.0f) };
			rotorMain.AddChild(new MeshInstance3D
			{
				Mesh = _meshRotorCruz,
				Scale = new Vector3(5.11f, 1.66f, 5.11f),
				MaterialOverride = _matRotor,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(rotorMain);
			_rotores.Add(rotorMain);

			// Rotor antipar de cola (gira en X)
			_rotorCola = new Node3D { Position = new Vector3(0.09f, 0.28f, 1.50f) };
			_rotorCola.AddChild(new MeshInstance3D
			{
				Mesh = _boxUnit,
				Scale = new Vector3(0.02f, 0.44f, 0.06f),
				MaterialOverride = _matRotor,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_cuerpo.AddChild(_rotorCola);

			_ojoLed = new MeshInstance3D
			{
				Mesh = _sphereLow,
				Position = new Vector3(0.0f, -0.14f, -0.62f),
				Scale = Vector3.One * 0.18f,
				MaterialOverride = _matOjo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			_cuerpo.AddChild(_ojoLed);
		}

		// Consolidar sub-mallas estáticas directas de _cuerpo por material (reduce ~75% los draw calls por enemigo AR!)
		ConsolidarMallasEstaticasCuerpo();

		// Haz láser de fijación de blanco (compartido por todos los que disparan)
		if (Tipo != TipoEnemigoAr.DronKamikaze)
		{
			_laser = new MeshInstance3D
			{
				Mesh = _boxUnit,
				Scale = new Vector3(0.022f, 0.022f, 1.0f),
				Visible = false,
				MaterialOverride = _matLaser,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_laser);
		}

		AddChild(new CollisionShape3D
		{
			Position = colOffset,
			Shape = new CylinderShape3D { Radius = colRadio, Height = colAlto }
		});
	}

	private void ConsolidarMallasEstaticasCuerpo()
	{
		if (_cuerpo == null) return;
		var excluidos = new HashSet<Node>();
		if (_ojoLed != null) excluidos.Add(_ojoLed);
		if (_mallaEscudo != null) excluidos.Add(_mallaEscudo);
		foreach (var an in _anillosGiro)
		{
			if (an != null) excluidos.Add(an);
		}

		var estaticas = new List<MeshInstance3D>();
		foreach (Node h in _cuerpo.GetChildren())
		{
			if (h is MeshInstance3D mi && mi.Mesh != null && mi.GetChildCount() == 0 && !excluidos.Contains(mi))
			{
				estaticas.Add(mi);
			}
		}
		if (estaticas.Count <= 1) return;

		var grupos = new Dictionary<Material, SurfaceTool>();
		var ordenMats = new List<Material>();
		foreach (var mi in estaticas)
		{
			if (mi.Mesh.GetSurfaceCount() <= 0) continue;
			Material mat = mi.MaterialOverride ?? mi.Mesh.SurfaceGetMaterial(0) ?? _matChasisOscuro;
			if (!grupos.TryGetValue(mat, out var st))
			{
				st = new SurfaceTool();
				st.Begin(Mesh.PrimitiveType.Triangles);
				grupos[mat] = st;
				ordenMats.Add(mat);
			}
			st.AppendFrom(mi.Mesh, 0, mi.Transform);
		}
		if (ordenMats.Count == 0) return;

		var merged = new ArrayMesh();
		int idx = 0;
		foreach (var mat in ordenMats)
		{
			grupos[mat].Commit(merged);
			merged.SurfaceSetMaterial(idx, mat);
			idx++;
		}

		foreach (var mi in estaticas)
		{
			mi.QueueFree();
		}
		_cuerpo.AddChild(new MeshInstance3D
		{
			Name = "ChasisConsolidadoAr",
			Mesh = merged,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void ConstruirHudFlotante()
	{
		float yTag = Tipo switch
		{
			TipoEnemigoAr.TorretaTripode => 1.72f,
			TipoEnemigoAr.AranaMecanica => 1.24f,
			TipoEnemigoAr.DronNodriza => 1.38f,
			TipoEnemigoAr.DronPesado => 1.12f,
			TipoEnemigoAr.MiniHeliArtillado => 1.12f,
			_ => 0.86f,
		};

		_etiqueta = new Label3D
		{
			Text = _nombreBase,
			Position = new Vector3(0.0f, yTag + 0.20f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0023f,
			FontSize = 24,
			OutlineSize = 6,
			Modulate = ColorIndicador360.Lightened(0.26f),
			OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.95f),
		};
		AddChild(_etiqueta);

		_matBarraHp = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.32f, 1.00f, 0.44f),
			NoDepthTest = true,
		};
		_barraHpFill = new MeshInstance3D
		{
			Mesh = _boxUnit,
			Position = new Vector3(0.0f, yTag - 0.04f, 0.0f),
			Scale = new Vector3(0.84f, 0.075f, 0.04f),
			MaterialOverride = _matBarraHp,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(_barraHpFill);

		if (EscudoMax > 0.0f)
		{
			_barraEscudoFill = new MeshInstance3D
			{
				Mesh = _boxUnit,
				Position = new Vector3(0.0f, yTag + 0.06f, 0.0f),
				Scale = new Vector3(0.84f, 0.06f, 0.04f),
				MaterialOverride = _matBarraEscudo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_barraEscudoFill);
		}
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false)
	{
		if (Muerto) return false;
		if (EnCaidaFatal)
		{
			ExplotarYMorir(porIntercepcionAerea: false);
			return true;
		}

		// 1. Escudo de energía rompible primero (DronPesado / DronNodriza)
		if (EscudoHp > 0.0f)
		{
			if (EscudoInvulnerablePorGeneradores)
			{
				_timerFlashEscudo = 0.22f;
				_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
				_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.1f, 0.24f, 0.90f, 0.24f, new Color(1.00f, 0.86f, 0.22f, 0.94f), true);
				if (_cooldownAvisoGeneradores <= 0.0f)
				{
					_cooldownAvisoGeneradores = 2.6f;
					_combate?.MostrarAlerta("⚡ ¡ESCUDO PROTEGIDO! DESTRUYE LOS GENERADORES ORBITALES CIAN PRIMERO", 2.0f);
				}
				return false;
			}
			float absDano = esExplosion ? dano * 1.25f : dano;
			EscudoHp = Mathf.Max(0.0f, EscudoHp - absDano);
			_timerFlashEscudo = 0.16f;
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.2f, 0.22f, 0.85f, 0.24f, new Color(0.28f, 0.94f, 1.00f, 0.92f), true);

			if (EscudoHp <= 0.0f)
			{
				if (_mallaEscudo != null) _mallaEscudo.Visible = false;
				if (_barraEscudoFill != null) _barraEscudoFill.Visible = false;
				_combate?.MostrarAlerta($"⚡ ¡ESCUDO DE {_nombreBase} ROTO!", 1.5f);
				_gestor?.CrearOndaChoqueHorizontal(GlobalPosition, 2.8f, 0.26f);
			}
			else
			{
				ActualizarBarras();
				return false;
			}
		}

		// 2. Daño al blindaje / estructura
		Hp -= dano;
		_timerFlashGolpe = 0.12f;
		if (EsVolador)
		{
			_knockback += impulso * (esExplosion ? 0.85f : 0.35f);
			if (_knockback.Length() > 14.0f) _knockback = _knockback.Normalized() * 14.0f;
		}

		// Orbe Centinela: esquiva lateral con teletransporte violeta
		if (Tipo == TipoEnemigoAr.OrbeCentinela && Hp > 0.0f && _cooldownEsquivaOrbe <= 0.0f && !esExplosion)
		{
			_cooldownEsquivaOrbe = 1.55f;
			_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 1.0f, 0.26f, 0.95f, 0.28f, new Color(0.95f, 0.30f, 1.0f, 0.88f), true);
			_anguloOrbita += (GD.Randf() > 0.5f ? 1.0f : -1.0f) * 0.65f;
		}

		ActualizarBarras();

		if (Hp <= 0.0f)
		{
			bool kamAereo = Tipo == TipoEnemigoAr.DronKamikaze && _jugador != null && GlobalPosition.DistanceTo(_jugador.GlobalPosition) > 2.2f;
			if (!EsJefeMision && (!EsVolador || Tipo == TipoEnemigoAr.DronKamikaze || esExplosion))
			{
				ExplotarYMorir(porIntercepcionAerea: kamAereo);
			}
			else
			{
				// Caída dramática girando en llamas hasta estrellarse y explotar!
				EnCaidaFatal = true;
				_timerCaida = EsJefeMision ? 1.55f : 1.35f;
				_velCaida = (impulso * (EsJefeMision ? 0.22f : 0.42f)) + new Vector3((float)GD.RandRange(-2.2, 2.2), EsJefeMision ? 2.4f : 1.8f, (float)GD.RandRange(-2.2, 2.2));
				_giroCaida = new Vector3((float)GD.RandRange(-7, 7), (float)GD.RandRange(-11, 11), (float)GD.RandRange(-7, 7));
				if (_laser != null) _laser.Visible = false;
				if (_etiqueta != null) _etiqueta.Text = EsJefeMision ? "🔥 ¡NODRIZA CAYENDO!" : "⚠ ¡DERRIBADO!";
				_gestor?.Audio?.ReproducirBaja(EsJefeMision);
			}
			return true;
		}
		return false;
	}

	private void ActualizarBarras()
	{
		if (_barraHpFill != null && _matBarraHp != null)
		{
			float ratio = Mathf.Clamp(Hp / Mathf.Max(1.0f, HpMax), 0.0f, 1.0f);
			_barraHpFill.Scale = new Vector3(Mathf.Max(0.02f, 0.84f * ratio), 0.075f, 0.04f);
			_matBarraHp.AlbedoColor = ratio > 0.55f
				? new Color(0.32f, 1.00f, 0.44f)
				: (ratio > 0.25f ? new Color(1.00f, 0.86f, 0.20f) : new Color(1.00f, 0.22f, 0.16f));
		}
		if (_barraEscudoFill != null && EscudoMax > 0.0f)
		{
			float ratioE = Mathf.Clamp(EscudoHp / EscudoMax, 0.0f, 1.0f);
			_barraEscudoFill.Visible = ratioE > 0.005f;
			_barraEscudoFill.Scale = new Vector3(Mathf.Max(0.02f, 0.84f * ratioE), 0.06f, 0.04f);
		}
	}

	private void LimpiarCohetes()
	{
		foreach (var c in _cohetesActivos)
		{
			if (c.Nodo != null && IsInstanceValid(c.Nodo)) c.Nodo.QueueFree();
		}
		_cohetesActivos.Clear();
	}

	public override void _ExitTree()
	{
		LimpiarCohetes();
	}

	private void ExplotarYMorir(bool porIntercepcionAerea)
	{
		if (Muerto) return;
		Muerto = true;
		LimpiarCohetes();

		Vector3 pos = GlobalPosition + (!EsVolador ? Vector3.Up * 0.65f : Vector3.Zero);
		float esc = Tipo switch
		{
			TipoEnemigoAr.DronNodriza => 1.95f,
			TipoEnemigoAr.DronPesado => 1.55f,
			TipoEnemigoAr.MiniHeliArtillado => 1.50f,
			TipoEnemigoAr.DronKamikaze => 1.25f,
			_ => 1.00f,
		};

		_gestor?.CrearPuffVfx(pos, Vector3.Up * 2.4f, 0.48f * esc, 2.5f * esc, 0.36f, new Color(1.0f, 0.54f, 0.12f, 0.96f), true);
		_gestor?.CrearPuffVfx(pos + Vector3.Up * 0.2f, Vector3.Up * 3.2f, 0.36f * esc, 1.7f * esc, 0.24f, new Color(1.0f, 0.94f, 0.56f, 0.96f), true);
		for (int i = 0; i < 5; i++)
		{
			Vector3 d = new Vector3((float)GD.RandRange(-1, 1), (float)GD.RandRange(0.2, 1.1), (float)GD.RandRange(-1, 1)).Normalized();
			_gestor?.CrearPuffVfx(pos, d * (3.4f * esc), 0.28f * esc, 1.6f * esc, 0.72f, new Color(0.30f, 0.28f, 0.26f, 0.74f), false);
		}
		if (esc >= 1.2f)
		{
			_gestor?.CrearOndaChoqueHorizontal(pos, 4.5f * esc, 0.38f);
			_gestor?.CrearFlashLuzTemporal(pos, 18.0f * esc, 8.0f, 0.28f);
		}
		_gestor?.Audio?.ReproducirExplosionAr(esc);
		_gestor?.Audio?.ReproducirBaja(Tipo == TipoEnemigoAr.DronNodriza || porIntercepcionAerea);

		int pts = porIntercepcionAerea ? _puntosBaja + 100 : _puntosBaja;
		_combate?.AgregarPuntos(pts);
		string msg = porIntercepcionAerea
			? $"🎯 ¡KAMIKAZE INTERCEPTADO EN EL AIRE! (+{pts} pts)"
			: $"💥 {_nombreBase} DESTRUIDO (+{pts} pts)";
		_combate?.MostrarAlerta(msg, 1.65f);
		AlMorir?.Invoke(this, porIntercepcionAerea);
		QueueFree();
	}

	public override void _Process(double delta)
	{
		if (Muerto) return;
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);
		_tiempoVida += dt;
		if (_cooldownEsquivaOrbe > 0.0f) _cooldownEsquivaOrbe -= dt;
		if (_cooldownAvisoGeneradores > 0.0f) _cooldownAvisoGeneradores -= dt;

		ActualizarCohetesHeli(dt);

		// Animar rotores, rotor de cola y anillos giroscópicos
		for (int i = 0; i < _rotores.Count; i++)
		{
			float dir = (i % 2 == 0) ? 1.0f : -1.0f;
			_rotores[i].RotateY(dt * _velRotor * dir * (EnCaidaFatal ? 0.35f : 1.0f));
		}
		if (_rotorCola != null) _rotorCola.RotateX(dt * 34.0f);
		for (int i = 0; i < _anillosGiro.Count; i++)
		{
			_anillosGiro[i].RotateY(dt * (i % 2 == 0 ? 2.4f : -3.2f));
			if (Tipo == TipoEnemigoAr.OrbeCentinela)
				_anillosGiro[i].RotateX(dt * (i == 0 ? 1.8f : (i == 1 ? -2.4f : 2.9f)));
		}

		// Barras HP/Escudo siempre mirando a la cámara de forma segura
		Camera3D cam = GetViewport()?.GetCamera3D();
		if (cam != null)
		{
			if (_barraHpFill != null) MirarSeguro(_barraHpFill, _barraHpFill.GlobalPosition, cam.GlobalPosition);
			if (_barraEscudoFill != null && _barraEscudoFill.Visible)
				MirarSeguro(_barraEscudoFill, _barraEscudoFill.GlobalPosition, cam.GlobalPosition);
		}

		// Flash de daño / escudo
		if (_timerFlashGolpe > 0.0f)
		{
			_timerFlashGolpe -= dt;
			if (_matOjo != null) _matOjo.AlbedoColor = _timerFlashGolpe > 0.0f ? Colors.White : ColorIndicador360;
		}
		if (_timerFlashEscudo > 0.0f && _matEscudoInst != null)
		{
			_timerFlashEscudo -= dt;
			bool nodriza = Tipo == TipoEnemigoAr.DronNodriza;
			_matEscudoInst.AlbedoColor = _timerFlashEscudo > 0.0f
				? new Color(0.95f, 1.00f, 1.00f, 0.65f)
				: (nodriza ? new Color(1.00f, 0.78f, 0.22f, 0.26f) : new Color(0.22f, 0.94f, 1.00f, 0.26f));
		}

		// Humo de daño cuando baja de 50% HP en unidades aéreas
		if (EsVolador && !EnCaidaFatal && Hp < HpMax * 0.50f)
		{
			_acumHumoDano += dt;
			if (_acumHumoDano >= 0.16f)
			{
				_acumHumoDano = 0.0f;
				_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 0.8f, 0.14f, 0.55f, 0.45f, new Color(0.22f, 0.22f, 0.24f, 0.62f), false);
			}
		}

		// Fase de caída fatal en llamas
		if (EnCaidaFatal)
		{
			_timerCaida -= dt;
			_velCaida.Y -= 11.8f * dt;
			GlobalPosition += _velCaida * dt;
			_cuerpo.Rotation += _giroCaida * dt;
			_acumHumoCaida += dt;
			if (_acumHumoCaida >= 0.075f)
			{
				_acumHumoCaida = 0.0f;
				_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 1.2f, 0.22f, 0.92f, 0.48f, new Color(0.96f, 0.46f, 0.12f, 0.86f), true);
			}
			float ySuelo = _jugador != null ? _jugador.GlobalPosition.Y + 0.12f : -2.0f;
			if (GlobalPosition.Y <= ySuelo || _timerCaida <= 0.0f)
			{
				ExplotarYMorir(porIntercepcionAerea: false);
			}
			return;
		}

		if (_jugador == null || !IsInstanceValid(_jugador)) return;

		Vector3 posJug = _jugador.GlobalPosition;
		Vector3 blancoJug = posJug + Vector3.Up * 1.28f;
		Vector3 blancoObj = ObtenerObjetivoPersonalizado != null ? ObtenerObjetivoPersonalizado() : blancoJug;
		Vector3 posRefSuelo = (OrbitarObjetivoPersonalizado && ObtenerObjetivoPersonalizado != null)
			? new Vector3(blancoObj.X, posJug.Y, blancoObj.Z)
			: posJug;

		if (_knockback.LengthSquared() > 0.01f)
		{
			GlobalPosition += _knockback * dt;
			_knockback = _knockback.Lerp(Vector3.Zero, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
		}

		switch (Tipo)
		{
			case TipoEnemigoAr.DronKamikaze:
				ProcesarKamikaze(dt, blancoObj);
				return;
			case TipoEnemigoAr.TorretaTripode:
				ProcesarTorreta(dt, posJug, blancoObj);
				return;
			case TipoEnemigoAr.AranaMecanica:
				ProcesarArana(dt, posRefSuelo, blancoObj);
				return;
		}

		// Órbita aérea 360° (DronTactico, DronPesado, OrbeCentinela, MiniHeliArtillado, DronNodriza)
		_anguloOrbita += _velOrbita * dt;
		float bob = Mathf.Sin(_tiempoVida * 2.1f + _faseBob) * 0.34f;
		Vector3 posObj = posRefSuelo + new Vector3(
			Mathf.Cos(_anguloOrbita) * _radioOrbita,
			_alturaRelObj + bob,
			Mathf.Sin(_anguloOrbita) * _radioOrbita);
		GlobalPosition = GlobalPosition.Lerp(posObj, Mathf.Clamp(dt * 2.6f, 0.0f, 1.0f));

		Vector3 dirMirar = blancoObj - GlobalPosition;
		if (dirMirar.LengthSquared() > 0.01f)
		{
			float yaw = Mathf.Atan2(-dirMirar.X, -dirMirar.Z);
			float bankZ = (Tipo == TipoEnemigoAr.MiniHeliArtillado) ? Mathf.DegToRad(-12.0f * Mathf.Sign(_velOrbita)) : (Hp < HpMax * 0.5f ? Mathf.DegToRad(14.0f) : 0.0f);
			float pitchX = (Tipo == TipoEnemigoAr.MiniHeliArtillado) ? Mathf.DegToRad(-10.0f) : 0.0f;
			Rotation = new Vector3(pitchX, Mathf.LerpAngle(Rotation.Y, yaw, dt * 6.0f), Mathf.Lerp(Rotation.Z, bankZ, dt * 4.0f));
		}

		ProcesarDisparoLaser(dt, GlobalPosition, blancoObj);

		// Mini-Heli: lanza micro-cohete visible cada pocos segundos
		if (Tipo == TipoEnemigoAr.MiniHeliArtillado)
		{
			_cooldownCoheteHeli -= dt;
			if (_cooldownCoheteHeli <= 0.0f)
			{
				_cooldownCoheteHeli = (float)GD.RandRange(4.2, 6.2);
				LanzarMicroCoheteHeli(blancoObj);
			}
		}

		// Dron Nodriza: despliega un Dron Kamikaze nuevo si sigue viva
		if (Tipo == TipoEnemigoAr.DronNodriza)
		{
			_cooldownSpawnNodriza -= dt;
			if (_cooldownSpawnNodriza <= 0.0f)
			{
				_cooldownSpawnNodriza = 7.5f;
				Vector3 posDrop = GlobalPosition + Vector3.Down * 0.9f;
				_gestor?.CrearPuffVfx(posDrop, Vector3.Down * 1.5f, 0.35f, 1.35f, 0.35f, new Color(1.0f, 0.78f, 0.20f, 0.90f), true);
				AlDesplegarKamikaze?.Invoke(posDrop);
			}
		}
	}

	private void ProcesarKamikaze(float dt, Vector3 blancoJug)
	{
		Vector3 dir = blancoJug - GlobalPosition;
		float dist = dir.Length();
		if (dist < 1.45f)
		{
			if (AlDanarObjetivoPersonalizado != null)
				AlDanarObjetivoPersonalizado(16.0f, GlobalPosition);
			else
				_jugador?.RecibirDano(12.0f, GlobalPosition);
			ExplotarYMorir(porIntercepcionAerea: false);
			return;
		}

		float vel = Mathf.Lerp(2.8f, 6.4f, Mathf.Clamp((9.5f - dist) / 8.0f, 0.0f, 1.0f));
		Vector3 step = (dir / Mathf.Max(0.1f, dist)) * vel * dt;
		Vector3 lat = new Vector3(-dir.Z, 0.0f, dir.X);
		if (lat.LengthSquared() > 0.001f) lat = lat.Normalized() * (Mathf.Sin(_tiempoVida * 5.2f) * 1.0f * dt);
		GlobalPosition += step + lat;

		float yaw = Mathf.Atan2(-dir.X, -dir.Z);
		Rotation = new Vector3(Mathf.DegToRad(-18.0f), yaw, 0.0f);

		_acumHumoDano += dt;
		if (_acumHumoDano >= 0.09f)
		{
			_acumHumoDano = 0.0f;
			_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 0.5f, 0.12f, 0.42f, 0.32f, new Color(1.0f, 0.58f, 0.14f, 0.72f), true);
		}

		// Parpadeo + pitido C4 acelerado al acercarse
		float intBeep = Mathf.Clamp(dist / 13.0f, 0.15f, 0.60f);
		_timerBeepKam -= dt;
		if (_timerBeepKam <= 0.0f)
		{
			_timerBeepKam = intBeep;
			if (_matOjo != null)
				_matOjo.AlbedoColor = (_matOjo.AlbedoColor.G > 0.5f) ? new Color(1.0f, 0.08f, 0.06f) : new Color(1.0f, 0.90f, 0.12f);
			if (dist < 8.5f) _gestor?.Audio?.ReproducirC4Beep();
		}
	}

	private void ProcesarTorreta(float dt, Vector3 posJug, Vector3 blancoJug)
	{
		GlobalPosition = new Vector3(GlobalPosition.X, posJug.Y + 0.02f, GlobalPosition.Z);
		if (_cabezaTorreta != null)
		{
			Vector3 dT = blancoJug - _cabezaTorreta.GlobalPosition;
			float yawT = Mathf.Atan2(-dT.X, -dT.Z);
			_cabezaTorreta.Rotation = new Vector3(0.0f, Mathf.LerpAngle(_cabezaTorreta.Rotation.Y, yawT, dt * 7.0f), 0.0f);
		}
		if (_canonesTorreta != null)
		{
			_retrocesoCanon = Mathf.MoveToward(_retrocesoCanon, 0.0f, dt * 1.4f);
			_canonesTorreta.Position = new Vector3(0.0f, 0.0f, _retrocesoCanon);
		}
		ProcesarDisparoLaser(dt, _cabezaTorreta != null ? _cabezaTorreta.GlobalPosition : GlobalPosition + Vector3.Up * 0.95f, blancoJug);
	}

	private void ProcesarArana(float dt, Vector3 posJug, Vector3 blancoJug)
	{
		Vector3 delta = posJug - GlobalPosition;
		delta.Y = 0.0f;
		float dist = delta.Length();
		Vector3 dir = dist > 0.05f ? (delta / dist) : Vector3.Forward;
		Vector3 lat = new Vector3(-dir.Z, 0.0f, dir.X);

		// Avanza en zigzag y mantiene rango cercano agresivo (2.8–5.5m)
		float velAvance = dist > 5.2f ? 3.2f : (dist < 2.6f ? -1.4f : 0.8f);
		Vector3 mov = (dir * velAvance + lat * (Mathf.Sin(_tiempoVida * 2.8f + _faseBob) * 2.1f)) * dt;

		// Salto táctico al acercarse
		_cooldownSaltoArana -= dt;
		if (_offsetYArana <= 0.001f && dist < 5.0f && dist > 2.4f && _cooldownSaltoArana <= 0.0f)
		{
			_velSaltoYArana = 4.6f;
			_cooldownSaltoArana = (float)GD.RandRange(2.4, 3.8);
		}
		if (_offsetYArana > 0.0f || _velSaltoYArana > 0.0f)
		{
			_offsetYArana += _velSaltoYArana * dt;
			_velSaltoYArana -= 13.5f * dt;
			if (_offsetYArana <= 0.0f)
			{
				_offsetYArana = 0.0f;
				_velSaltoYArana = 0.0f;
			}
		}

		Vector3 nuevaPos = GlobalPosition + mov;
		GlobalPosition = new Vector3(nuevaPos.X, posJug.Y + 0.02f + _offsetYArana, nuevaPos.Z);
		float yaw = Mathf.Atan2(-dir.X, -dir.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, dt * 8.0f), 0.0f);

		// Animar las 4 patas articuladas en marcha cuadrúpeda real
		for (int i = 0; i < _patasArana.Count; i++)
		{
			float fase = _tiempoVida * 12.0f + (i % 2 == 0 ? 0.0f : Mathf.Pi);
			Vector3 rDeg = _patasArana[i].RotationDegrees;
			rDeg.Z = Mathf.Sin(fase) * (_offsetYArana > 0.05f ? 28.0f : 16.0f);
			_patasArana[i].RotationDegrees = rDeg;
		}

		ProcesarDisparoLaser(dt, GlobalPosition + Vector3.Up * 0.55f, blancoJug);
	}

	private void LanzarMicroCoheteHeli(Vector3 blancoJug)
	{
		Vector3 origen = GlobalPosition + Vector3.Down * 0.25f;
		Vector3 dir = (blancoJug - origen).Normalized();
		var nodo = new MeshInstance3D
		{
			Mesh = _sphereLow,
			Scale = new Vector3(0.14f, 0.14f, 0.36f),
			MaterialOverride = _matCoheteBrillante,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		GetParent()?.AddChild(nodo);
		MirarSeguro(nodo, origen, blancoJug);
		_cohetesActivos.Add(new MicroCoheteAr { Nodo = nodo, Vel = dir * 13.5f, Vida = 2.4f, AcumHumo = 0.0f });
		_gestor?.Audio?.ReproducirRpgLanzar();
	}

	private void ActualizarCohetesHeli(float dt)
	{
		for (int i = _cohetesActivos.Count - 1; i >= 0; i--)
		{
			var c = _cohetesActivos[i];
			c.Vida -= dt;
			if (c.Nodo == null || !IsInstanceValid(c.Nodo) || c.Vida <= 0.0f)
			{
				if (c.Nodo != null && IsInstanceValid(c.Nodo)) c.Nodo.QueueFree();
				_cohetesActivos.RemoveAt(i);
				continue;
			}
			c.Nodo.GlobalPosition += c.Vel * dt;
			c.AcumHumo += dt;
			if (c.AcumHumo >= 0.06f)
			{
				c.AcumHumo = 0.0f;
				_gestor?.CrearPuffVfx(c.Nodo.GlobalPosition, Vector3.Up * 0.4f, 0.12f, 0.45f, 0.34f, new Color(0.95f, 0.65f, 0.24f, 0.78f), true);
			}
			if (_jugador != null && IsInstanceValid(_jugador))
			{
				Vector3 posJ = _jugador.GlobalPosition + Vector3.Up * 1.15f;
				if (c.Nodo.GlobalPosition.DistanceSquaredTo(posJ) < 1.45f * 1.45f)
				{
					Vector3 impPos = c.Nodo.GlobalPosition;
					_gestor?.CrearPuffVfx(impPos, Vector3.Up * 1.6f, 0.35f, 1.8f, 0.32f, new Color(1.0f, 0.52f, 0.12f, 0.94f), true);
					_gestor?.Audio?.ReproducirExplosionAr(0.75f);
					_jugador.RecibirDano(9.0f, impPos);
					c.Nodo.QueueFree();
					_cohetesActivos.RemoveAt(i);
				}
			}
		}
	}

	private void ProcesarDisparoLaser(float dt, Vector3 origen, Vector3 blancoJug)
	{
		if (_rafagaRestante > 0)
		{
			_timerEntreBalas -= dt;
			if (_timerEntreBalas <= 0.0f)
			{
				_rafagaRestante--;
				_timerEntreBalas = (Tipo == TipoEnemigoAr.DronPesado || Tipo == TipoEnemigoAr.MiniHeliArtillado) ? 0.14f : 0.18f;
				_retrocesoCanon = 0.12f;
				DispararTrazadora(origen, blancoJug);
			}
			return;
		}

		if (_fijandoBlanco)
		{
			_timerAvisoLaser -= dt;
			if (_laser != null)
			{
				_laser.Visible = true;
				Vector3 d = blancoJug - origen;
				float len = Mathf.Clamp(d.Length(), 0.5f, 34.0f);
				Vector3 mid = origen + (d / Mathf.Max(0.1f, d.Length())) * (len * 0.5f);
				MirarSeguro(_laser, mid, blancoJug);
				float prog = 1.0f - Mathf.Clamp(_timerAvisoLaser / Mathf.Max(0.1f, _durAvisoLaser), 0.0f, 1.0f);
				_laser.Scale = new Vector3(0.020f + prog * 0.018f, 0.020f + prog * 0.018f, len);
				if (_matLaser != null)
				{
					_matLaser.AlbedoColor = prog > 0.65f
						? new Color(1.0f, 0.12f, 0.08f, 0.92f)
						: (prog > 0.32f ? new Color(1.0f, 0.88f, 0.18f, 0.78f) : new Color(0.24f, 0.96f, 1.0f, 0.64f));
				}
			}
			if (_timerAvisoLaser <= 0.0f)
			{
				_fijandoBlanco = false;
				if (_laser != null) _laser.Visible = false;
				_rafagaRestante = Tipo switch
				{
					TipoEnemigoAr.DronPesado => 3,
					TipoEnemigoAr.MiniHeliArtillado => 4,
					TipoEnemigoAr.DronNodriza => 3,
					TipoEnemigoAr.TorretaTripode => 2,
					TipoEnemigoAr.OrbeCentinela => 2,
					_ => 1,
				};
				_timerEntreBalas = 0.0f;
				_cooldownDisparo = (float)GD.RandRange(1.8, 3.2);
			}
			return;
		}

		_cooldownDisparo -= dt;
		if (_cooldownDisparo <= 0.0f && origen.DistanceSquaredTo(blancoJug) <= 24.0f * 24.0f)
		{
			_fijandoBlanco = true;
			_timerAvisoLaser = _durAvisoLaser;
		}
	}

	private void DispararTrazadora(Vector3 origen, Vector3 blancoJug)
	{
		Vector3 dir = (blancoJug - origen).Normalized();
		float disp = 0.085f;
		dir = (dir + new Vector3(
			(float)GD.RandRange(-disp, disp),
			(float)GD.RandRange(-disp * 0.6f, disp * 0.6f),
			(float)GD.RandRange(-disp, disp))).Normalized();
		Vector3 fin = origen + dir * Mathf.Min(24.0f, origen.DistanceTo(blancoJug) + 4.0f);
		_combate?.CrearTrazadora(origen, fin, esEnemiga: true);
		_gestor?.Audio?.ReproducirDisparoEnemigo(0.45f);
		float dmg = (Tipo == TipoEnemigoAr.DronPesado || Tipo == TipoEnemigoAr.DronNodriza) ? 5.0f : 3.0f;
		if (AlDanarObjetivoPersonalizado != null)
			AlDanarObjetivoPersonalizado(dmg, origen);
		else
			_jugador?.RecibirDano(dmg, origen);
	}
}

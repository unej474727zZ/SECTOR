using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Controlador del Autobús Único de La Coromoto ("SECTOR ZERO LA COROMOTO"):
/// - Recorre constantemente en circuito cerrado las avenidas y calles principales de todo el mapa (6:00 AM - 10:00 PM) recogiendo y bajando pasajeros.
/// - Se guarda de noche (10:00 PM - 6:00 AM) en la bahía lateral abierta junto a la Bomba de Gasolina E/S La Coromoto.
/// - Recoge y baja pasajeros en paradas reales; letrero LED frontal 3D "SECTOR ZERO LA COROMOTO".
/// - 100% físico y abordable: si sacas al chofer con [E], la mayoría de pasajeros huye en pánico y alguno queda nervioso adentro;
///   puedes conducirlo normalmente, o hacerlo sufrir explosiones, choques, vuelcos, derrumbes y aplastamiento del tanque.
/// </summary>
public partial class AutobusSectorZero : Node3D
{
	// Bahía lateral abierta y a nivel de calzada junto a E/S La Coromoto (Av. Bolívar, 17m de los surtidores, 0 brocales cerrados)
	public static readonly Vector3 PosicionEstacionamientoNocturno = new Vector3(141.5f, 5.27f, 456.0f);
	public const float YawEstacionamientoNocturno = 1.871f;

	// Circuito cerrado verificado sobre el grafo de calles de sector_maracay.json (0 intersecciones con edificios)
	private static readonly Vector2[] RutaLoopXZ =
	{
		new( 158.9f,  468.6f), // 0  PARADA: E/S La Coromoto (Terminal Av. Bolívar / Narváez)
		new( 132.3f,  462.2f), // 1  Av. Bolívar
		new(  97.0f,  456.8f), // 2  Av. Bolívar
		new(  35.9f,  442.4f), // 3  Av. Bolívar / Calle Aragua
		new(  54.7f,  364.7f), // 4  Calle Aragua
		new(  53.6f,  358.0f), // 5  Calle Aragua
		new(  43.5f,  353.0f), // 6  Av. 101 / Calle Aragua
		new( -40.7f,  337.5f), // 7  PARADA: Av. 101 / Diario El Siglo
		new(-110.0f,  321.8f), // 8  Av. 101 / Calle Colón
		new(-112.8f,  300.6f), // 9  Av. 101 / Calle Colón
		new(-203.5f,  288.7f), // 10 Av. 101 / Calle Mérida
		new(-339.1f,  262.8f), // 11 PARADA: Calle Brasil / Av. 101
		new(-341.3f,  172.7f), // 12 Av. 102 / Calle Brasil
		new(-203.8f,  188.5f), // 13 Av. 102 / Calle Mérida
		new(-203.6f,  107.7f), // 14 Av. 103 / Calle Mérida
		new(-199.6f,   19.9f), // 15 Av. 104 / Calle Mérida
		new(-192.0f,   20.1f), // 16 Av. 104 / Calle Mérida
		new(-131.8f,   26.2f), // 17 Av. 104 / Calle Colón
		new(-133.3f,   13.4f), // 18 PARADA: Iglesia Ntra. Sra. de Coromoto / Av. 104
		new(-138.6f,  -49.2f), // 19 Calle Colón / Calle Málaga
		new(-139.6f,  -60.2f), // 20 Av. 105 / Calle Colón
		new(-142.5f, -121.1f), // 21 Calle Brasil / Calle Colón
		new(-144.1f, -151.5f), // 22 Av. 105A / Calle Colón
		new(-148.8f, -196.1f), // 23 Calle Colón / Calle Viloria
		new(-151.5f, -222.8f), // 24 Av. 106 / Calle Colón
		new(-160.3f, -335.8f), // 25 Av. 107 / Calle Colón
		new(-162.9f, -372.5f), // 26 PARADA: FETRARAGUA / Calle Aragua (Tu Casa #70)
		new(  -2.7f, -358.3f), // 27 Calle Aragua / Calle Costanera
		new( 262.4f, -322.8f), // 28 Calle Aragua / Calle España
		new( 330.4f, -310.7f), // 29 PARADA: Av. Ramón Narváez / Calle Aragua
		new( 279.2f,  -82.6f), // 30 Av. Ramón Narváez / Calle Brasil
		new( 247.7f,   60.1f), // 31 PARADA: Residencias Coromoto / Av. Ramón Narváez
		new( 197.0f,  270.9f), // 32 Av. 102 / Av. Ramón Narváez
		new( 163.9f,  442.6f), // 33 Av. Bolívar / Av. Ramón Narváez
	};

	private static readonly Dictionary<int, string> NombresParadas = new()
	{
		{  0, "Terminal E/S La Coromoto" },
		{  7, "Av. 101 · Diario El Siglo" },
		{ 11, "Calle Brasil · Av. 101" },
		{ 18, "Iglesia Coromoto · Av. 104" },
		{ 26, "FETRARAGUA · Calle Aragua" },
		{ 29, "Av. Ramón Narváez Norte" },
		{ 31, "Residencias Coromoto" },
	};

	private sealed class PasajeroSentado
	{
		public Node3D Raiz;
		public int IndiceAsiento;
		public bool Nervioso;
		public float Fase;
	}

	public static IReadOnlyList<Vector2> PuntosRuta => RutaLoopXZ;
	public VehiculoUrbano Bus { get; private set; }
	public Vector3 PosicionActual => (Bus != null && IsInstanceValid(Bus)) ? Bus.GlobalPosition : PosicionEstacionamientoNocturno;
	public bool EnParada => _enParada;
	public bool GuardadoDeNoche => _guardadoDeNoche;
	public float VelocidadKmhActual => (Bus != null && IsInstanceValid(Bus)) ? Bus.VelocidadKmh : 0.0f;

	public string ObtenerProximaParadaNombre()
	{
		for (int step = 0; step < RutaLoopXZ.Length; step++)
		{
			int idx = (_wpActual + step) % RutaLoopXZ.Length;
			if (NombresParadas.TryGetValue(idx, out string nom)) return nom;
		}
		return "La Coromoto";
	}

	public string ObtenerEstadoMapa()
	{
		if (Bus == null || !IsInstanceValid(Bus) || Bus.Destruido) return "DESTRUIDO";
		if (Bus.OcupadoPorJugador) return $"CONDUCIDO POR TI ({Bus.VelocidadKmh:F0} km/h)";
		if (_guardadoDeNoche || !EnHorarioServicio) return "GUARDADO NOCHE (E/S La Coromoto)";
		if (_enParada) return $"EN PARADA · {ObtenerProximaParadaNombre()}";
		if (!Bus.TieneConductorNpc) return "DETENIDO (SIN CHOFER)";
		return $"EN RUTA ({Bus.VelocidadKmh:F0} km/h) -> {ObtenerProximaParadaNombre()}";
	}
	public bool EnHorarioServicio
	{
		get
		{
			float h = _clima?.HoraDecimal ?? 12.0f;
			return h >= 6.0f && h < 22.0f;
		}
	}

	private Mundo _mundo;
	private ClimaMaracay _clima;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private bool _esMovil;

	private SubViewport _vpLetrero;
	private int _framesLetreroPend = 3;

	private struct PuntoRutaSuave
	{
		public Vector2 Pos;
		public int ParadaWpIdx; // >= 0 si es parada oficial de pasajeros (sobre el asfalto recto!)
		public float VelMaxMs;
	}

	private readonly List<PuntoRutaSuave> _rutaSuave = new();
	private int _idxSuave = 0;
	private int _wpActual = 1;
	private float _timerParada = 0.0f;
	private bool _enParada = false;
	private bool _yendoAGuardar = false;
	private bool _guardadoDeNoche = false;
	private float _timerAtasco = 0.0f;
	private float _timerBloqueoObstaculo = 0.0f;
	private float _timerBypassObstaculo = 0.0f;
	private float _evasionLateralBus = 0.0f;
	private float _cooldownBocinaBus = 0.0f;
	private bool _jugEnTechoPrev = false;
	private bool _maniobraTechoActiva = false;
	private float _timerManiobraTecho = 0.0f;
	private float _faseManiobraTecho = 0.0f;
	private float _cooldownEmpujeTecho = 0.0f;
	private Vector3 _ultimaPosChequeo = Vector3.Zero;
	private Godot.Collections.Array<Rid> _exclBus;

	private readonly List<PasajeroSentado> _pasajerosABordo = new();
	private float _acumHibernacionBus = 0.0f;
	private bool _busHibernandoMovil = false;

	private int MaxPasajeros => _esMovil ? 2 : 4;

	private static readonly Vector3[] AsientosLocales =
	{
		new Vector3( 0.72f, 1.32f, -1.65f),
		new Vector3(-0.72f, 1.32f, -0.55f),
		new Vector3( 0.72f, 1.32f,  0.65f),
		new Vector3(-0.72f, 1.32f,  1.85f),
		new Vector3( 0.72f, 1.32f,  2.95f),
	};

	public void Inicializar(
		PackedScene escenaBus,
		Mundo mundo,
		ClimaMaracay clima,
		GestorDestruccion gestor,
		GestorCombate combate,
		bool esMovil)
	{
		_mundo = mundo;
		_clima = clima;
		_gestor = gestor;
		_combate = combate;
		_esMovil = esMovil;
		Name = "SistemaAutobusSectorZero";

		ConstruirBahiaNocturna();
		ConstruirRutaSuave();

		bool deDiaEnServicio = EnHorarioServicio;
		Vector3 posIni;
		float yawIni;
		if (deDiaEnServicio && _rutaSuave.Count >= 4)
		{
			// Iniciar ya en plena ruta sobre Calle Colón llegando a la parada FETRARAGUA / Calle Aragua para verlo circulando de inmediato!
			_idxSuave = BuscarIndiceCercanoEnRutaSuave(RutaLoopXZ[25]);
			_wpActual = 26;
			Vector2 p0 = _rutaSuave[_idxSuave].Pos;
			Vector2 p1 = _rutaSuave[(_idxSuave + 1) % _rutaSuave.Count].Pos;
			float sy = mundo.ObtenerAlturaSuelo(p0.X, p0.Y);
			posIni = new Vector3(p0.X, sy + 0.34f, p0.Y);
			Vector2 dir = (p1 - p0).Normalized();
			yawIni = Mathf.Atan2(-dir.X, -dir.Y);
			_idxSuave = (_idxSuave + 1) % _rutaSuave.Count;
		}
		else
		{
			float sy = mundo.ObtenerAlturaSuelo(PosicionEstacionamientoNocturno.X, PosicionEstacionamientoNocturno.Z);
			posIni = new Vector3(PosicionEstacionamientoNocturno.X, sy + 0.28f, PosicionEstacionamientoNocturno.Z);
			yawIni = YawEstacionamientoNocturno;
			_guardadoDeNoche = true;
		}

		Bus = new VehiculoUrbano();
		AddChild(Bus);
		Bus.Inicializar(
			VehiculoUrbano.TipoVehiculoUrbano.AutobusSectorZero,
			escenaBus,
			mundo,
			gestor,
			combate,
			posIni,
			yawIni,
			Colors.White,
			iniciarDormido: !deDiaEnServicio,
			tieneConductorNpc: deDiaEnServicio,
			esMovil: esMovil
		);

		_ultimaPosChequeo = posIni;
		ConstruirLetreroFrontal();

		if (deDiaEnServicio)
		{
			int iniPas = _esMovil ? 2 : 3;
			for (int k = 0; k < iniPas; k++) AgregarPasajeroSentado();
		}

		Bus.AlTomarControlJugador = AlJugadorTomarAutobus;
		Bus.AlDestruirse = AlDestruirseAutobus;
		TelemetriaLive.Info("AUTOBUS", deDiaEnServicio
			? $"Autobús SECTOR ZERO en SERVICIO DIURNO desde ({posIni.X:F1},{posIni.Z:F1}) -> {ObtenerProximaParadaNombre()}"
			: $"Autobús SECTOR ZERO GUARDADO NOCHE en E/S La Coromoto ({posIni.X:F1},{posIni.Z:F1})");
	}

	private void ConstruirBahiaNocturna()
	{
		float x = PosicionEstacionamientoNocturno.X;
		float z = PosicionEstacionamientoNocturno.Z;
		float sy = _mundo.ObtenerAlturaSuelo(x, z);

		var bay = new Node3D
		{
			Name = "BahiaNocturnaBusSectorZero",
			Position = new Vector3(x, sy + 0.03f, z),
			Rotation = new Vector3(0.0f, YawEstacionamientoNocturno, 0.0f)
		};
		AddChild(bay);

		var matLinea = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.96f, 0.78f, 0.14f, 0.92f),
			Roughness = 0.7f
		};
		// Marco de estacionamiento del autobús (3.6m x 11.4m)
		bay.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.02f, 11.4f) }, Position = new Vector3(-1.85f, 0, 0), MaterialOverride = matLinea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bay.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.02f, 11.4f) }, Position = new Vector3(1.85f, 0, 0), MaterialOverride = matLinea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bay.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.84f, 0.02f, 0.14f) }, Position = new Vector3(0, 0, -5.7f), MaterialOverride = matLinea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bay.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.84f, 0.02f, 0.14f) }, Position = new Vector3(0, 0, 5.7f), MaterialOverride = matLinea, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Poste con aviso de terminal
		var matPoste = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.28f, 0.32f), Metallic = 0.6f, Roughness = 0.5f };
		bay.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 2.8f, RadialSegments = 8 }, Position = new Vector3(2.35f, 1.4f, -4.5f), MaterialOverride = matPoste, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		var lbl = new Label3D
		{
			Text = "PARADA TERMINAL\nSECTOR ZERO LA COROMOTO\nSERVICIO 6:00 AM - 10:00 PM",
			Position = new Vector3(2.35f, 2.75f, -4.5f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 26,
			Modulate = new Color(1.0f, 0.86f, 0.25f),
			OutlineSize = 6,
			OutlineModulate = new Color(0.05f, 0.06f, 0.08f)
		};
		bay.AddChild(lbl);
	}

	private void ConstruirLetreroFrontal()
	{
		if (Bus == null) return;

		_vpLetrero = new SubViewport
		{
			Size = new Vector2I(512, 96),
			TransparentBg = false,
			Disable3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always
		};
		AddChild(_vpLetrero);

		var fondo = new ColorRect
		{
			Color = new Color(0.04f, 0.05f, 0.07f, 1.0f),
			Size = new Vector2(512, 96)
		};
		_vpLetrero.AddChild(fondo);

		var marco = new ColorRect
		{
			Color = new Color(0.95f, 0.58f, 0.08f, 1.0f),
			Position = new Vector2(6, 6),
			Size = new Vector2(500, 4)
		};
		_vpLetrero.AddChild(marco);

		var lbl = new Label
		{
			Text = "SECTOR ZERO LA COROMOTO",
			Position = new Vector2(0, 12),
			Size = new Vector2(512, 78),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		lbl.AddThemeFontSizeOverride("font_size", 32);
		lbl.AddThemeColorOverride("font_color", new Color(1.0f, 0.84f, 0.16f));
		lbl.AddThemeConstantOverride("outline_size", 4);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.06f, 0.0f));
		_vpLetrero.AddChild(lbl);

		// Caja y pantalla LED sobre el parabrisas mirando hacia adelante (-Z)
		var cajaLetrero = new MeshInstance3D
		{
			Name = "CajaLetreroRuta",
			Mesh = new BoxMesh { Size = new Vector3(1.94f, 0.36f, 0.08f) },
			Position = new Vector3(0.0f, 2.66f, -5.19f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.06f), Roughness = 0.6f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		Bus.AddChild(cajaLetrero);

		var matPantalla = new StandardMaterial3D
		{
			AlbedoTexture = _vpLetrero.GetTexture(),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Roughness = 1.0f
		};
		var pantalla = new MeshInstance3D
		{
			Name = "LetreroRutaSectorZero",
			Mesh = new QuadMesh { Size = new Vector2(1.88f, 0.32f) },
			Position = new Vector3(0.0f, 2.66f, -5.235f),
			Rotation = new Vector3(0.0f, Mathf.Pi, 0.0f),
			MaterialOverride = matPantalla,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		Bus.AddChild(pantalla);
	}

	private void AgregarPasajeroSentado()
	{
		if (Bus == null || Bus.Destruido || _pasajerosABordo.Count >= MaxPasajeros) return;

		int asiento = 0;
		for (int a = 0; a < AsientosLocales.Length; a++)
		{
			bool usado = false;
			foreach (var p in _pasajerosABordo)
			{
				if (p.IndiceAsiento == a) { usado = true; break; }
			}
			if (!usado) { asiento = a; break; }
		}

		var raiz = new Node3D
		{
			Name = $"PasajeroBus_{asiento}",
			Position = AsientosLocales[asiento]
		};
		Bus.AddChild(raiz);

		Color[] ropas =
		{
			new(0.88f, 0.24f, 0.22f), new(0.20f, 0.62f, 0.92f), new(0.95f, 0.78f, 0.18f),
			new(0.22f, 0.76f, 0.42f), new(0.88f, 0.38f, 0.68f), new(0.92f, 0.92f, 0.94f)
		};
		var box = new BoxMesh { Size = Vector3.One };
		raiz.AddChild(new MeshInstance3D
		{
			Mesh = box,
			Position = new Vector3(0.0f, 0.24f, 0.0f),
			Scale = new Vector3(0.36f, 0.42f, 0.22f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = ropas[(int)(GD.Randi() % (uint)ropas.Length)], Roughness = 0.85f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		raiz.AddChild(new MeshInstance3D
		{
			Mesh = box,
			Position = new Vector3(0.0f, 0.56f, 0.0f),
			Scale = new Vector3(0.21f, 0.22f, 0.21f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.80f, 0.60f, 0.45f), Roughness = 0.78f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		raiz.AddChild(new MeshInstance3D
		{
			Mesh = box,
			Position = new Vector3(0.0f, 0.68f, 0.0f),
			Scale = new Vector3(0.23f, 0.08f, 0.23f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.10f, 0.09f), Roughness = 0.90f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		_pasajerosABordo.Add(new PasajeroSentado
		{
			Raiz = raiz,
			IndiceAsiento = asiento,
			Nervioso = false,
			Fase = (float)GD.RandRange(0.0, Mathf.Tau)
		});
	}

	private void BajarUnPasajero(CivilPanico.ModoComportamientoCivil modo, float duracion = 16.0f)
	{
		if (_pasajerosABordo.Count == 0 || Bus == null) return;
		int idx = _pasajerosABordo.Count - 1;
		var pas = _pasajerosABordo[idx];
		_pasajerosABordo.RemoveAt(idx);
		if (pas.Raiz != null && IsInstanceValid(pas.Raiz)) pas.Raiz.QueueFree();

		// Aparece junto a la puerta derecha delantera del autobús
		Vector3 posPuerta = Bus.GlobalPosition
			+ Bus.GlobalTransform.Basis.X * (Bus.Spec.Dim.X * 0.5f + 1.15f)
			- Bus.GlobalTransform.Basis.Z * (Bus.Spec.Dim.Z * 0.34f);
		float sy = _mundo.ObtenerAlturaSuelo(posPuerta.X, posPuerta.Z);
		posPuerta.Y = sy + 0.18f;

		var cv = _mundo?.Ambientacion?.SpawnearCivilPanicoEn(posPuerta, Bus.GlobalPosition, modo, duracion);
		if (cv != null && modo == CivilPanico.ModoComportamientoCivil.CaminandoCalmado)
		{
			Vector3 alejarAcera = Bus.GlobalTransform.Basis.X + Bus.GlobalTransform.Basis.Z * (float)GD.RandRange(-0.5, 0.5);
			cv.EstablecerDestinoCaminata(alejarAcera);
		}
	}

	public void NotificarSpawnJugadorABordo()
	{
		_enParada = false;
		_guardadoDeNoche = false;
		_yendoAGuardar = false;
	}

	private void AlJugadorTomarAutobus(Jugador j)
	{
		_enParada = false;
		_guardadoDeNoche = false;
		_yendoAGuardar = false;

		if (_pasajerosABordo.Count == 0) return;

		// Reacción mixta calibrada según recursos:
		// - La mayoría baja corriendo en pánico o gritando (usando pool acotado CivilPanico).
		// - Como mucho 1 pasajero (rara vez 2 en PC, 0-1 en móvil) se queda sentado temblando nervioso adentro.
		int dejarAdentro = _pasajerosABordo.Count >= 2 ? 1 : 0;
		int porBajar = _pasajerosABordo.Count - dejarAdentro;
		for (int i = 0; i < porBajar; i++)
		{
			var modo = (i % 2 == 0)
				? CivilPanico.ModoComportamientoCivil.PanicoBrazosArriba
				: CivilPanico.ModoComportamientoCivil.GritandoHuyendo;
			BajarUnPasajero(modo, 28.0f);
		}
		foreach (var p in _pasajerosABordo)
		{
			p.Nervioso = true;
		}
		if (porBajar > 0)
		{
			_combate?.MostrarAlerta("🏃 ¡PASAJEROS DEL AUTOBÚS HUYEN EN PÁNICO!", 2.5f);
		}
	}

	private void AlDestruirseAutobus()
	{
		while (_pasajerosABordo.Count > 0)
		{
			var p = _pasajerosABordo[_pasajerosABordo.Count - 1];
			_pasajerosABordo.RemoveAt(_pasajerosABordo.Count - 1);
			if (p.Raiz != null && IsInstanceValid(p.Raiz)) p.Raiz.QueueFree();
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;

		// Congelar SubViewport del letrero LED tras 3 frames para consumir 0 GPU por frame!
		if (_framesLetreroPend > 0 && _vpLetrero != null)
		{
			_framesLetreroPend--;
			if (_framesLetreroPend == 0)
			{
				_vpLetrero.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
			}
		}

		if (Bus == null || !IsInstanceValid(Bus) || Bus.Destruido) return;

		// Animar pasajeros nerviosos sentados dentro (si queda alguno al tomar o chocar el bus)
		for (int i = 0; i < _pasajerosABordo.Count; i++)
		{
			var p = _pasajerosABordo[i];
			if (p.Raiz == null || !IsInstanceValid(p.Raiz)) continue;
			if (p.Nervioso)
			{
				p.Fase += dt * 15.0f;
				p.Raiz.Rotation = new Vector3(Mathf.Sin(p.Fase) * 0.09f, Mathf.Sin(p.Fase * 0.7f) * 0.25f, Mathf.Cos(p.Fase * 1.3f) * 0.08f);
			}
		}

		// Si el bus arde o está volcado, evacuar a los pasajeros sentados que quedaban
		if ((Bus.Ardiendo || Bus.GlobalTransform.Basis.Y.Y < 0.45f) && _pasajerosABordo.Count > 0)
		{
			while (_pasajerosABordo.Count > 0)
			{
				BajarUnPasajero(CivilPanico.ModoComportamientoCivil.PanicoBrazosArriba, 26.0f);
			}
		}

		if (Bus.OcupadoPorJugador || Bus.Ardiendo)
		{
			return;
		}

		bool enServicio = EnHorarioServicio;

		// Transición a servicio continuo a las 6:00 AM (evaluar ANTES de !TieneConductorNpc para que siempre despierte al amanecer!)
		if (enServicio && _guardadoDeNoche)
		{
			_guardadoDeNoche = false;
			_yendoAGuardar = false;
			_enParada = false;
			_idxSuave = BuscarIndiceCercanoEnRutaSuave(new Vector2(Bus.GlobalPosition.X, Bus.GlobalPosition.Z));
			_wpActual = 1;
			_timerAtasco = 0.0f;
			Bus.DespertarFisica();
			Bus.EstablecerConductorNpcActivo(true);
			int iniPas = _esMovil ? 2 : 3;
			for (int k = 0; k < iniPas; k++) AgregarPasajeroSentado();
			TelemetriaLive.Info("AUTOBUS", $"Autobús SECTOR ZERO inició ruta continua (6:00 AM - 10:00 PM) -> {ObtenerProximaParadaNombre()}");
		}

		// Si está guardado de noche y sigue fuera de horario (10:00 PM - 6:00 AM)
		if (!enServicio && _guardadoDeNoche)
		{
			Bus.AplicarPilotoAutobusSuave(new Vector2(Bus.GlobalPosition.X, Bus.GlobalPosition.Z), 0.0f, frenarTotal: true, dt);
			return;
		}

		// Si ya perdió su chofer NPC (p. ej. el jugador lo sacó), el piloto automático no interviene
		if (!Bus.TieneConductorNpc)
		{
			return;
		}

		// Salir de servicio a las 10:00 PM -> dirigirse a bahía lateral E/S La Coromoto y guardarse
		if (!enServicio && !_yendoAGuardar)
		{
			_yendoAGuardar = true;
			_enParada = false;
		}

		Vector3 pos = Bus.GlobalPosition;
		Vector2 posXZ = new Vector2(pos.X, pos.Z);

		// En móvil: hibernar física del autobús cuando está lejos del jugador (>110m) y avanzarlo sobre el spline sin Jolt ni chunk rebuilds remotos!
		if (_esMovil && _mundo != null && _rutaSuave.Count >= 4 && !_yendoAGuardar)
		{
			Node3D jugBus = (Node3D)_combate?.JugadorPrincipal ?? _mundo.GetNodeOrNull<Node3D>("Jugador");
			if (jugBus != null && IsInstanceValid(jugBus))
			{
				float distJugSq = jugBus.GlobalPosition.DistanceSquaredTo(pos);
				if (distJugSq > (_busHibernandoMovil ? 100.0f * 100.0f : 115.0f * 115.0f))
				{
					if (!_busHibernandoMovil)
					{
						_busHibernandoMovil = true;
						Bus.LinearVelocity = Vector3.Zero;
						Bus.AngularVelocity = Vector3.Zero;
						Bus.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
						Bus.Freeze = true;
					}
					_acumHibernacionBus += dt;
					if (_acumHibernacionBus >= 0.45f)
					{
						_acumHibernacionBus = 0.0f;
						_idxSuave = (_idxSuave + 1) % _rutaSuave.Count;
						Vector2 ptH = _rutaSuave[_idxSuave].Pos;
						Vector2 ptNextH = _rutaSuave[(_idxSuave + 1) % _rutaSuave.Count].Pos;
						Vector2 dirH = (ptNextH - ptH);
						float yawH = dirH.LengthSquared() > 0.001f ? Mathf.Atan2(-dirH.X, -dirH.Y) : Bus.GlobalRotation.Y;
						float syH = _mundo.ObtenerAlturaSuelo(ptH.X, ptH.Y);
						Bus.GlobalPosition = new Vector3(ptH.X, syH + 0.14f, ptH.Y);
						Bus.GlobalRotation = new Vector3(0.0f, yawH, 0.0f);
					}
					return;
				}
				else if (_busHibernandoMovil)
				{
					_busHibernandoMovil = false;
					Bus.Freeze = false;
					Bus.DespertarFisica();
					_timerAtasco = 0.0f;
					_ultimaPosChequeo = Bus.GlobalPosition;
				}
			}
		}

		if (_enParada)
		{
			_timerParada -= dt;
			Bus.AplicarPilotoAutobusSuave(posXZ, 0.0f, frenarTotal: true, dt);
			if (_timerParada <= 0.0f)
			{
				_enParada = false;
				if (_rutaSuave.Count > 0) _idxSuave = (_idxSuave + 1) % _rutaSuave.Count;
				_wpActual = (_wpActual + 1) % RutaLoopXZ.Length;
				Bus.DespertarFisica();
				TelemetriaLive.Info("AUTOBUS", $"Saliendo de parada -> {ObtenerProximaParadaNombre()} (pasajeros={_pasajerosABordo.Count})");
			}
			return;
		}

		if (_rutaSuave.Count < 4) return;

		// Destino en horario nocturno (entrando a bahía abierta de E/S La Coromoto)
		if (_yendoAGuardar)
		{
			Vector2 bayXZ = new Vector2(PosicionEstacionamientoNocturno.X, PosicionEstacionamientoNocturno.Z);
			float distBahia = posXZ.DistanceTo(bayXZ);
			if (distBahia < 32.0f)
			{
				if (distBahia < 4.5f)
				{
					_yendoAGuardar = false;
					_guardadoDeNoche = true;
					Bus.AplicarPilotoAutobusSuave(bayXZ, 0.0f, frenarTotal: true, dt);
					while (_pasajerosABordo.Count > 0) BajarUnPasajero(CivilPanico.ModoComportamientoCivil.CaminandoCalmado, 14.0f);
					Bus.EstablecerConductorNpcActivo(false);
					return;
				}
				float velBay = Mathf.Clamp(distBahia * 0.35f, 2.2f, 5.0f);
				Bus.AplicarPilotoAutobusSuave(bayXZ, velBay, frenarTotal: false, dt);
				return;
			}
		}

		// Avanzar índice sobre el spline redondeado de asfalto (sin salirse jamás hacia la acera!)
		for (int step = 0; step < 3; step++)
		{
			var nodoAct = _rutaSuave[_idxSuave];
			float distNodo = posXZ.DistanceTo(nodoAct.Pos);
			float umbral = nodoAct.ParadaWpIdx >= 0 ? 4.2f : 5.5f;
			if (distNodo < umbral)
			{
				if (!_yendoAGuardar && nodoAct.ParadaWpIdx >= 0)
				{
					_wpActual = nodoAct.ParadaWpIdx;
					_enParada = true;
					_timerParada = 5.2f;
					_timerAtasco = 0.0f;
					Bus.AplicarPilotoAutobusSuave(nodoAct.Pos, 0.0f, frenarTotal: true, dt);

					// Subir y bajar pasajeros limpiamente al borde derecho del asfalto (sin subir el bus a la acera!)
					if (_pasajerosABordo.Count > 0 && GD.Randf() < 0.80f)
					{
						BajarUnPasajero(CivilPanico.ModoComportamientoCivil.CaminandoCalmado, 14.0f);
					}
					int suben = _esMovil ? 1 : (int)(GD.Randi() % 2) + 1;
					for (int k = 0; k < suben; k++) AgregarPasajeroSentado();
					return;
				}
				_idxSuave = (_idxSuave + 1) % _rutaSuave.Count;
			}
			else
			{
				break;
			}
		}

		// Sincronizar nombre de próxima parada para el mapa [M]
		for (int s = 0; s < _rutaSuave.Count; s++)
		{
			int k = (_idxSuave + s) % _rutaSuave.Count;
			if (_rutaSuave[k].ParadaWpIdx >= 0)
			{
				_wpActual = _rutaSuave[k].ParadaWpIdx;
				break;
			}
		}

		// Calcular punto lookahead (~9.0m adelante sobre el spline redondeado) y velocidad objetivo suave
		Vector2 lookaheadXZ = ObtenerLookaheadSuave(posXZ, 9.0f, out float velPerfilMs);

		// Detectar si el jugador se subió al techo del autobús:
		// 100% sigue avanzando (jamás se frena por tener alguien arriba) y en 35% de los casos maniobra brusco para tumbarlo!
		var jugTecho = _combate?.JugadorPrincipal;
		bool jugEnTecho = jugTecho != null && IsInstanceValid(jugTecho) && !jugTecho.EstaMuerto && !jugTecho.EnVehiculo && !jugTecho.EnModoDron && Bus.JugadorEstaSobreTecho(jugTecho);
		if (jugEnTecho && !_jugEnTechoPrev)
		{
			if (GD.Randf() < 0.35f)
			{
				_maniobraTechoActiva = true;
				_timerManiobraTecho = 3.8f;
				_faseManiobraTecho = (float)GD.RandRange(0.0, Mathf.Tau);
				_cooldownEmpujeTecho = 0.55f;
				_gestor?.Audio?.ReproducirBocinaCarro(Bus.GlobalPosition, esBus: true);
				_combate?.MostrarAlerta("🚌 ¡EL CHOFER DEL AUTOBÚS MANIOBRA BRUSCO PARA TUMBARTE DEL TECHO!", 2.8f);
			}
		}
		else if (!jugEnTecho)
		{
			_maniobraTechoActiva = false;
		}
		_jugEnTechoPrev = jugEnTecho;

		if (_maniobraTechoActiva && jugEnTecho)
		{
			_timerManiobraTecho -= dt;
			_faseManiobraTecho += dt * 7.2f;
			_cooldownEmpujeTecho -= dt;
			Vector3 frBus3 = -Bus.GlobalTransform.Basis.Z;
			Vector2 frBus2 = new Vector2(frBus3.X, frBus3.Z);
			if (frBus2.LengthSquared() > 0.001f) frBus2 = frBus2.Normalized();
			Vector2 derBus2 = new Vector2(-frBus2.Y, frBus2.X);
			float zigSign = Mathf.Sin(_faseManiobraTecho);
			lookaheadXZ += derBus2 * (zigSign * 2.55f);
			bool frenazoBrusco = _timerManiobraTecho > 1.55f && _timerManiobraTecho < 2.05f;
			velPerfilMs = frenazoBrusco ? 0.5f : Mathf.Max(velPerfilMs, 8.6f);

			if (_cooldownEmpujeTecho <= 0.0f && Bus.VelocidadKmh >= 8.0f)
			{
				_cooldownEmpujeTecho = 1.15f;
				_gestor?.Audio?.ReproducirBocinaCarro(Bus.GlobalPosition, esBus: true);
				Vector3 dirLat3 = new Vector3(derBus2.X, 0.0f, derBus2.Y) * (zigSign >= 0.0f ? -1.0f : 1.0f);
				Vector3 dirFwd3 = new Vector3(frBus2.X, 0.0f, frBus2.Y);
				Vector3 empTumbar = dirLat3 * 6.8f + dirFwd3 * (frenazoBrusco ? 5.6f : 1.8f) + Vector3.Up * 3.4f;
				jugTecho.EmpujarDesdeTechoVehiculo(empTumbar, "🚌 ¡EL BANDAZO DEL AUTOBÚS TE SACUDIÓ DEL TECHO!");
			}
			if (_timerManiobraTecho <= 0.0f) _maniobraTechoActiva = false;
		}

		// Sensor frontal amplio (3 rayos bajos a altura de parachoques + chequeo geométrico anti-arrastre): frena SIEMPRE ante autos (incluidos deportivos bajos) y jamás arrastra vehículos!
		if (_cooldownBocinaBus > 0.0f) _cooldownBocinaBus -= dt;
		if (_timerBypassObstaculo > 0.0f) _timerBypassObstaculo -= dt;
		float distObst = DetectarObstaculoFrontal(out bool esJugadorObst, out float ladoObstBus);
		bool permitirBypass = _timerBypassObstaculo > 0.0f && !esJugadorObst && distObst > 3.6f && Mathf.Abs(_evasionLateralBus) >= 0.95f;
		if (distObst < 8.2f && !permitirBypass)
		{
			_timerBloqueoObstaculo += dt;
			if (_timerBloqueoObstaculo >= 0.85f && _cooldownBocinaBus <= 0.0f)
			{
				_gestor?.Audio?.ReproducirBocinaCarro(Bus.GlobalPosition, esBus: true);
				_cooldownBocinaBus = (float)GD.RandRange(3.8, 5.8);
			}
			// Solo intentar esquive lateral si existe margen real (>3.4m) y carril de asfalto despejado (jamás embestir ni arrastrar un auto!)
			if (!esJugadorObst && distObst >= 3.4f && _timerBloqueoObstaculo >= 2.4f)
			{
				_timerBloqueoObstaculo = 0.0f;
				float candEv = ladoObstBus >= 0.0f ? -1.45f : 1.45f;
				Vector3 frChk = -Bus.GlobalTransform.Basis.Z;
				Vector2 frChk2 = new Vector2(frChk.X, frChk.Z);
				if (frChk2.LengthSquared() > 0.001f) frChk2 = frChk2.Normalized();
				Vector2 derChk2 = new Vector2(-frChk2.Y, frChk2.X);
				Vector2 ptCand = posXZ + frChk2 * 5.0f + derChk2 * candEv;
				float yawChk = Mathf.Atan2(-frChk2.X, -frChk2.Y);
				if (_mundo != null && !_mundo.ObbDentroDeCalzadaLibre(ptCand, yawChk, Bus.Spec.Dim.X * 0.48f, Bus.Spec.Dim.Z * 0.44f, 0.08f, false))
				{
					float altEv = -candEv;
					Vector2 ptAlt = posXZ + frChk2 * 5.0f + derChk2 * altEv;
					candEv = _mundo.ObbDentroDeCalzadaLibre(ptAlt, yawChk, Bus.Spec.Dim.X * 0.48f, Bus.Spec.Dim.Z * 0.44f, 0.08f, false) ? altEv : 0.0f;
				}
				if (Mathf.Abs(candEv) >= 0.95f)
				{
					_evasionLateralBus = candEv;
					_timerBypassObstaculo = 2.8f;
				}
				else
				{
					// Sin espacio lateral seguro -> mantener freno firme esperando a que el otro vehículo se mueva
					Bus.AplicarPilotoAutobusSuave(lookaheadXZ, 0.0f, frenarTotal: true, dt);
					return;
				}
			}
			else
			{
				Bus.AplicarPilotoAutobusSuave(lookaheadXZ, 0.0f, frenarTotal: true, dt);
				return;
			}
		}
		else
		{
			_timerBloqueoObstaculo = 0.0f;
		}

		if (_timerBypassObstaculo > 0.0f)
		{
			Vector3 frB = -Bus.GlobalTransform.Basis.Z;
			Vector2 frB2 = new Vector2(frB.X, frB.Z);
			if (frB2.LengthSquared() > 0.001f) frB2 = frB2.Normalized();
			Vector2 derB2 = new Vector2(-frB2.Y, frB2.X);
			lookaheadXZ += derB2 * _evasionLateralBus;
			velPerfilMs = Mathf.Min(velPerfilMs, 4.4f);
		}
		else if (distObst < 19.0f)
		{
			float factorSeg = Mathf.Clamp((distObst - 7.6f) / 11.4f, 0.0f, 1.0f);
			velPerfilMs = Mathf.Min(velPerfilMs, Mathf.Lerp(1.6f, 7.6f, factorSeg));
		}

		// Anti-atasco inteligente: si quedó trabado o inclinado contra acera > 4.5s (y no es bloqueado por el jugador), reincorporar limpio sobre el eje de asfalto
		_timerAtasco += dt;
		if (_timerAtasco >= 4.5f)
		{
			_timerAtasco = 0.0f;
			bool inclinadoOTrabado = pos.DistanceSquaredTo(_ultimaPosChequeo) < 2.2f || Bus.GlobalTransform.Basis.Y.Y < 0.88f;
			if (inclinadoOTrabado && (!esJugadorObst || distObst > 10.0f))
			{
				_idxSuave = (_idxSuave + 2) % _rutaSuave.Count;
				Vector2 pt = _rutaSuave[_idxSuave].Pos;
				Vector2 ptNext = _rutaSuave[(_idxSuave + 1) % _rutaSuave.Count].Pos;
				Vector2 dirSeg = (ptNext - pt).Normalized();
				float newYaw = Mathf.Atan2(-dirSeg.X, -dirSeg.Y);
				float syRoad = _mundo.ObtenerAlturaSuelo(pt.X, pt.Y);
				var spBus = GetWorld3D()?.DirectSpaceState;
				if (spBus != null)
				{
					var qB = PhysicsRayQueryParameters3D.Create(new Vector3(pt.X, syRoad + 0.75f, pt.Y), new Vector3(pt.X, syRoad - 0.80f, pt.Y));
					qB.CollisionMask = 1;
					qB.Exclude = _exclBus ?? (_exclBus = new Godot.Collections.Array<Rid> { Bus.GetRid() });
					var hB = spBus.IntersectRay(qB);
					if (hB.Count > 0 && hB["collider"].Obj is not VehiculoUrbano && hB["normal"].AsVector3().Y >= 0.85f)
					{
						float hyBus = hB["position"].AsVector3().Y;
						if (Mathf.Abs(hyBus - syRoad) <= 0.45f) syRoad = hyBus;
					}
				}
				Bus.LinearVelocity = Vector3.Zero;
				Bus.AngularVelocity = Vector3.Zero;
				Bus.GlobalRotation = new Vector3(0.0f, newYaw, 0.0f);
				Bus.GlobalPosition = new Vector3(pt.X, syRoad + 0.14f, pt.Y);
				_timerBypassObstaculo = 0.0f;
				_evasionLateralBus = 0.0f;
				TelemetriaLive.Info("AUTOBUS", $"Reincorporación suave a calzada ({pt.X:F1},{pt.Y:F1}) -> {ObtenerProximaParadaNombre()}");
			}
			_ultimaPosChequeo = pos;
		}

		Bus.AplicarPilotoAutobusSuave(lookaheadXZ, velPerfilMs, frenarTotal: false, dt);
	}

	private void ConstruirRutaSuave()
	{
		_rutaSuave.Clear();
		int n = RutaLoopXZ.Length;
		if (n < 3) return;

		// 1. Generar curva continua con esquinas redondeadas (Bezier cuadrática dentro de la intersección, nunca sobre aceras)
		const float velRecta = 7.6f; // ~27.4 km/h crucero urbano realista y estable
		const float velCurva = 3.1f; // ~11.2 km/h giro amplio y ultraestable sin vuelcos
		var temp = new List<PuntoRutaSuave>(260);

		for (int i = 0; i < n; i++)
		{
			Vector2 pPrev = RutaLoopXZ[(i - 1 + n) % n];
			Vector2 pCur = RutaLoopXZ[i];
			Vector2 pNext = RutaLoopXZ[(i + 1) % n];

			Vector2 vIn = pCur - pPrev;
			Vector2 vOut = pNext - pCur;
			float lIn = vIn.Length();
			float lOut = vOut.Length();
			if (lIn < 0.5f || lOut < 0.5f) continue;

			Vector2 dIn = vIn / lIn;
			Vector2 dOut = vOut / lOut;
			float dot = Mathf.Clamp(dIn.Dot(dOut), -1.0f, 1.0f);

			bool esEsquinaCerrada = dot < 0.92f;
			float radioTrim = esEsquinaCerrada ? Mathf.Min(8.5f, Mathf.Min(lIn * 0.36f, lOut * 0.36f)) : 0.0f;

			// Punto de parada oficial: si cae en esquina, colocarla 14m adentro del tramo recto saliente (100% sobre asfalto recto, nunca en la acera ni en el cruce!)
			int paradaEnCur = NombresParadas.ContainsKey(i) ? i : -1;

			if (esEsquinaCerrada && radioTrim >= 2.0f)
			{
				Vector2 cStart = pCur - dIn * radioTrim;
				Vector2 cEnd = pCur + dOut * radioTrim;
				int pasos = 6;
				for (int s = 0; s <= pasos; s++)
				{
					float t = (float)s / pasos;
					float om = 1.0f - t;
					Vector2 q = om * om * cStart + 2.0f * om * t * pCur + t * t * cEnd;
					temp.Add(new PuntoRutaSuave { Pos = q, ParadaWpIdx = -1, VelMaxMs = velCurva });
				}
				if (paradaEnCur >= 0)
				{
					float distParada = Mathf.Min(14.5f, lOut * 0.45f);
					if (distParada > radioTrim + 2.0f)
					{
						temp.Add(new PuntoRutaSuave { Pos = pCur + dOut * distParada, ParadaWpIdx = paradaEnCur, VelMaxMs = 4.0f });
					}
					else
					{
						var last = temp[temp.Count - 1];
						last.ParadaWpIdx = paradaEnCur;
						temp[temp.Count - 1] = last;
					}
				}
			}
			else
			{
				temp.Add(new PuntoRutaSuave { Pos = pCur, ParadaWpIdx = paradaEnCur, VelMaxMs = paradaEnCur >= 0 ? 4.2f : velRecta });
			}
		}

		// 2. Subdividir tramos largos cada ~8.5m para seguimiento láser del centro de la calzada
		for (int i = 0; i < temp.Count; i++)
		{
			var a = temp[i];
			var b = temp[(i + 1) % temp.Count];
			_rutaSuave.Add(a);
			float d = a.Pos.DistanceTo(b.Pos);
			if (d > 10.0f)
			{
				int sub = Mathf.FloorToInt(d / 8.5f);
				for (int k = 1; k < sub; k++)
				{
					float t = (float)k / sub;
					_rutaSuave.Add(new PuntoRutaSuave
					{
						Pos = a.Pos.Lerp(b.Pos, t),
						ParadaWpIdx = -1,
						VelMaxMs = velRecta
					});
				}
			}
		}

		// 3. Perfil de frenado suave anticipado antes de cada curva cerrada o parada (22m antes!)
		int m = _rutaSuave.Count;
		for (int i = 0; i < m; i++)
		{
			if (_rutaSuave[i].ParadaWpIdx >= 0 || _rutaSuave[i].VelMaxMs < 4.5f)
			{
				float distAcum = 0.0f;
				int cur = i;
				for (int back = 1; back <= 6; back++)
				{
					int prev = (cur - 1 + m) % m;
					distAcum += _rutaSuave[cur].Pos.DistanceTo(_rutaSuave[prev].Pos);
					if (distAcum > 24.0f) break;
					float vLim = Mathf.Lerp(_rutaSuave[i].ParadaWpIdx >= 0 ? 2.6f : 3.6f, velRecta, Mathf.Clamp(distAcum / 24.0f, 0.0f, 1.0f));
					var pt = _rutaSuave[prev];
					if (vLim < pt.VelMaxMs)
					{
						pt.VelMaxMs = vLim;
						_rutaSuave[prev] = pt;
					}
					cur = prev;
				}
			}
		}
	}

	private int BuscarIndiceCercanoEnRutaSuave(Vector2 posXZ)
	{
		int best = 0;
		float bestSq = float.MaxValue;
		for (int i = 0; i < _rutaSuave.Count; i++)
		{
			float dSq = _rutaSuave[i].Pos.DistanceSquaredTo(posXZ);
			if (dSq < bestSq)
			{
				bestSq = dSq;
				best = i;
			}
		}
		return best;
	}

	private Vector2 ObtenerLookaheadSuave(Vector2 posXZ, float distLookahead, out float velObjetivoMs)
	{
		int m = _rutaSuave.Count;
		velObjetivoMs = _rutaSuave[_idxSuave].VelMaxMs;
		Vector2 prev = posXZ;
		float acum = 0.0f;
		int idx = _idxSuave;
		for (int step = 0; step < 8; step++)
		{
			Vector2 pt = _rutaSuave[idx].Pos;
			velObjetivoMs = Mathf.Min(velObjetivoMs, _rutaSuave[idx].VelMaxMs);
			float seg = prev.DistanceTo(pt);
			if (acum + seg >= distLookahead && seg > 0.05f)
			{
				float rem = (distLookahead - acum) / seg;
				return prev.Lerp(pt, Mathf.Clamp(rem, 0.0f, 1.0f));
			}
			acum += seg;
			prev = pt;
			if (_rutaSuave[idx].ParadaWpIdx >= 0 && !_yendoAGuardar)
			{
				return pt; // No pasar el lookahead más allá de una parada donde debemos detenernos
			}
			idx = (idx + 1) % m;
		}
		return _rutaSuave[idx].Pos;
	}

	private float DetectarObstaculoFrontal(out bool esJugador, out float ladoObstaculo)
	{
		esJugador = false;
		ladoObstaculo = 0.0f;
		if (Bus == null) return 999.0f;
		Vector3 fr3 = -Bus.GlobalTransform.Basis.Z;
		Vector3 frente = new Vector3(fr3.X, 0.0f, fr3.Z);
		if (frente.LengthSquared() < 0.001f) frente = Vector3.Forward; else frente = frente.Normalized();
		Vector3 der = new Vector3(-frente.Z, 0.0f, frente.X);

		float minDist = 999.0f;
		const float rangoMax = 21.0f;

		// 1. Chequeo geométrico rápido contra el jugador EN LA CALLE (NUNCA frenar si está subido en el techo del autobús!)
		var jug = _combate?.JugadorPrincipal;
		if (jug != null && IsInstanceValid(jug) && !jug.EstaMuerto && !jug.EnVehiculo && !jug.EnModoDron && !Bus.JugadorEstaSobreTecho(jug))
		{
			float dyJug = jug.GlobalPosition.Y - Bus.GlobalPosition.Y;
			if (dyJug >= -1.2f && dyJug <= Bus.Spec.Dim.Y * 0.65f)
			{
				Vector3 dj = jug.GlobalPosition - Bus.GlobalPosition;
				dj.Y = 0.0f;
				float lon = dj.Dot(frente) - Bus.Spec.Dim.Z * 0.52f;
				float lat = Mathf.Abs(dj.Dot(der));
				if (lon > 0.0f && lon < rangoMax && lat < Bus.Spec.Dim.X * 0.52f + 0.65f)
				{
					minDist = Mathf.Min(minDist, lon);
					esJugador = true;
					ladoObstaculo = dj.Dot(der);
				}
			}
		}

		var activos = _mundo?.Vehiculos?.ObtenerVehiculosActivos();
		if (activos != null)
		{
			for (int i = 0; i < activos.Count; i++)
			{
				var otro = activos[i];
				if (otro == null || otro == Bus || !IsInstanceValid(otro)) continue;
				Vector3 dv = otro.GlobalPosition - Bus.GlobalPosition;
				dv.Y = 0.0f;
				float lon = dv.Dot(frente) - (Bus.Spec.Dim.Z + otro.Spec.Dim.Z) * 0.5f;
				float latSigned = dv.Dot(der);
				float lat = Mathf.Abs(latSigned);
				// Jamás ignorar un carro pegado o metido debajo del parachoques frontal (lon hasta -2.4m!)
				if (lon <= -2.4f || lon >= rangoMax) continue;

				// Ignorar tráfico en sentido contrario solo cuando circula claramente en el otro carril
				Vector3 otroF3 = -otro.GlobalTransform.Basis.Z;
				Vector3 otroFrH = new Vector3(otroF3.X, 0.0f, otroF3.Z);
				if (otroFrH.LengthSquared() > 0.001f) otroFrH = otroFrH.Normalized();
				float dirDot = frente.Dot(otroFrH);
				if (dirDot < -0.55f && lat > 2.35f) continue;

				bool esEstacionado = otro.Freeze && !otro.EsDeTraficoNpc && !otro.OcupadoPorJugador;
				float anchoSeg = esEstacionado
					? (Bus.Spec.Dim.X + otro.Spec.Dim.X) * 0.42f + 0.15f
					: (Bus.Spec.Dim.X + otro.Spec.Dim.X) * 0.49f + 0.34f;
				if (lat >= anchoSeg) continue;

				if (lon < minDist)
				{
					minDist = Mathf.Max(0.05f, lon);
					esJugador = otro.OcupadoPorJugador;
					ladoObstaculo = latSigned;
				}
			}
		}

		// 2. Barrido de 3 rayos frontales bajos (0.58m = altura de parachoques: detecta deportivos bajos y motos!) hasta 21m
		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			float[] lats = { 0.0f, -1.28f, 1.28f };
			var excl = _exclBus ?? (_exclBus = new Godot.Collections.Array<Rid> { Bus.GetRid() });
			for (int r = 0; r < 3; r++)
			{
				Vector3 origen = Bus.GlobalPosition + Vector3.Up * 0.58f + frente * (Bus.Spec.Dim.Z * 0.48f) + der * lats[r];
				var q = PhysicsRayQueryParameters3D.Create(origen, origen + frente * rangoMax);
				q.CollisionMask = 1;
				q.Exclude = excl;
				var hit = space.IntersectRay(q);
				if (hit.Count == 0) continue;
				if (hit["collider"].Obj is Node col)
				{
					float d = origen.DistanceTo(hit["position"].AsVector3());
					if (col is Jugador jugHit)
					{
						if (!Bus.JugadorEstaSobreTecho(jugHit) && d < minDist) { minDist = d; esJugador = true; }
					}
					else if (col is VehiculoUrbano vuHit)
					{
						Vector3 dvH = vuHit.GlobalPosition - Bus.GlobalPosition;
						dvH.Y = 0.0f;
						float latH = Mathf.Abs(dvH.Dot(der));
						Vector3 oF3 = -vuHit.GlobalTransform.Basis.Z;
						Vector3 oFH = new Vector3(oF3.X, 0.0f, oF3.Z);
						if (oFH.LengthSquared() > 0.001f) oFH = oFH.Normalized();
						if (frente.Dot(oFH) < -0.55f && latH > 2.35f) continue;
						bool esEst = vuHit.Freeze && !vuHit.EsDeTraficoNpc && !vuHit.OcupadoPorJugador;
						if (esEst && latH >= (Bus.Spec.Dim.X + vuHit.Spec.Dim.X) * 0.42f + 0.15f) continue;
						if (d < minDist) { minDist = d; esJugador = vuHit.OcupadoPorJugador; ladoObstaculo = dvH.Dot(der); }
					}
					else if (col is TanqueT72 || col is MotoUrbana)
					{
						if (d < minDist) { minDist = d; esJugador = false; }
					}
				}
			}
		}

		return minDist;
	}
}

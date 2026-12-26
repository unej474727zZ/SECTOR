using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Minitanque de infantería SPz Puma (res://assets/models/vehicles/spz_puma.glb).
/// - Pivotes limpios Y-up (_pivoteTorreta / _pivoteCanon con Reparent) idénticos a TanqueT72.cs:
///   corrige el espacio Z-up del FBX original de Sketchfab para que la torreta gire horizontalmente 360°.
/// - Sin TopLevel en _chasisVisual ni en _camara: sincronización 1:1 en ProcesarEntradaConductor(dt),
///   eliminando cualquier desfase o sensación de inercia suelta.
/// - Dispara ÚNICAMENTE balas pesadas de cañón automático 30 mm (sin misiles).
/// - Soporta volcadura cinemática real al ser embestido por el Tanque T-72.
/// </summary>
public partial class MiniTanquePuma : CharacterBody3D
{
	public struct ObjetivoAutoFireInfo
	{
		public Node3D Nodo;
		public float AlturaApunte;
		public Node ColliderObjetivo;
		public string Etiqueta;
	}

	public bool Ocupado { get; private set; } = false;
	public bool Volcado { get; private set; } = false;
	public bool Destruido { get; private set; } = false;
	public bool EnVolcadura { get; private set; } = false;
	public float VelocidadActual => new Vector2(Velocity.X, Velocity.Z).Length();
	public float Salud { get; private set; } = 650.0f;
	public float SaludMax { get; private set; } = 650.0f;
	public float MultiplicadorZoom => _zoomMult;
	public bool AutoFireHabilitado { get; set; } = true;
	public bool AutoFireEnganchado { get; private set; } = false;
	public string NombreObjetivoAutoFire { get; private set; } = "";
	public Vector3? PuntoObjetivoAutoFire { get; private set; } = null;
	public Func<Vector3, Vector3, ObjetivoAutoFireInfo?> ProveedorObjetivoAutoFire;
	public Func<Node, Vector3, Vector3, float, bool> CallbackImpactoBalaMision;

	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private Jugador _piloto;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private Node3D _chasisVisual;
	private Node3D _modeloRaiz;
	private Node3D _pivoteTorreta;
	private Node3D _pivoteCanon;
	private Node3D _bocaCanon;
	private Camera3D _camara;
	private AudioStreamPlayer _audioCanon;
	private AudioStreamPlayer _audioFlip;
	private AudioStream _sfxCanon;
	private AudioStream _sfxFlip;

	// Cámara, torreta y auto-anclaje (patrón exacto de TanqueT72.cs)
	private bool _camaraPrimeraPersona = false;
	private float _camYaw = 0.0f;
	private float _camPitch = -0.20f;
	private float _zoomMult = 1.0f;
	private float _fovObjetivo = 74.0f;
	private float _yawTorreta = 0.0f;
	private float _pitchCanon = 0.0f;
	private bool _torretaLibre = false;
	private float _tiempoSinMoverTorreta = 0.0f;
	private float _pitchSuspension = 0.0f;
	private float _rollSuspension = 0.0f;
	private float _cooldownDisparo = 0.0f;
	private float _acumEmbestida = 0.0f;
	private float _acumPolvo = 0.0f;
	private float _acumHumo = 0.0f;
	private float _cooldownSonidoChoque = 0.0f;

	// Autofire inteligente: la torreta apunta y dispara sola al detectar enemigos sin quitar el control de conducción
	private float _acumScanAutoFire = 0.0f;
	private float _acumCheckLosAuto = 0.0f;
	private ObjetivoAutoFireInfo? _objetivoAutoActual = null;
	private bool _autoFireLineaLibre = false;

	// Estado de volcadura cinemática por embestida de T-72
	private float _volcaduraTimer = 0.0f;
	private float _volcaduraDuracion = 1.85f;
	private Vector3 _volcaduraVel = Vector3.Zero;
	private float _volcaduraLado = 1.0f;
	private Action _alTerminarVolcadura;
	private bool _casaDerrumbadaEnVolcadura = false;
	private float _cooldownDerrumbeCasaVolcadura = 0.0f;
	private readonly HashSet<ulong> _excepcionesObstaculosPuma = new();
	private bool _esMovil = false;

	// Luces delanteras/traseras (emissive + conos livianos + 1 SpotLight solo PC)
	private StandardMaterial3D _matFaroDel;
	private StandardMaterial3D _matLuzTras;
	private MeshInstance3D _hazIzq;
	private MeshInstance3D _hazDer;
	private SpotLight3D _spotFaroPc;
	private bool _lucesActivas = false;
	private float _acumLuces = 0.4f;

	public void Inicializar(Mundo mundo, GestorDestruccion gestor, GestorCombate combate, Vector3 pos, float yawRad)
	{
		_mundo = mundo;
		_gestor = gestor;
		_combate = combate;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		Name = "MiniTanquePuma";
		CollisionLayer = 1;
		CollisionMask = 1;
		FloorMaxAngle = Mathf.DegToRad(48.0f);
		FloorSnapLength = 0.65f;
		MaxSlides = 6;
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		_camYaw = yawRad;

		ConstruirColision();
		ConstruirModelo();
		ConstruirLuces();
		ConstruirCamaraYAudio();

		if (_mundo != null) _mundo.MiniTanqueActivo = this;
	}

	private void ConstruirColision()
	{
		// Casco blindado con base biselada a 45° (mismo diseño que TanqueT72.cs, escalado al SPz Puma)
		var hullPts = new Vector3[]
		{
			// Base inferior estrecha (y = 0.04)
			new Vector3(-1.05f, 0.04f, -2.05f),
			new Vector3( 1.05f, 0.04f, -2.05f),
			new Vector3(-1.05f, 0.04f,  2.15f),
			new Vector3( 1.05f, 0.04f,  2.15f),
			// Cintura media completa (y = 0.56) -> rampa natural de 45°
			new Vector3(-1.24f, 0.56f, -2.42f),
			new Vector3( 1.24f, 0.56f, -2.42f),
			new Vector3(-1.24f, 0.56f,  2.52f),
			new Vector3( 1.24f, 0.56f,  2.52f),
			// Techo del casco y base torreta (y = 2.05)
			new Vector3(-1.20f, 2.05f, -2.28f),
			new Vector3( 1.20f, 2.05f, -2.28f),
			new Vector3(-1.20f, 2.05f,  2.38f),
			new Vector3( 1.20f, 2.05f,  2.38f),
		};
		AddChild(new CollisionShape3D
		{
			Name = "ColisionPuma",
			Shape = new ConvexPolygonShape3D { Points = hullPts }
		});
	}

	private void ConstruirModelo()
	{
		// Hijo directo del CharacterBody3D (igual que TanqueT72.cs, sin TopLevel)
		_chasisVisual = new Node3D { Name = "ChasisVisual" };
		AddChild(_chasisVisual);

		const string rutaGlb = "res://assets/models/vehicles/spz_puma.glb";
		if (ResourceLoader.Exists(rutaGlb))
		{
			var escena = ResourceLoader.Load<PackedScene>(rutaGlb);
			if (escena != null)
			{
				_modeloRaiz = escena.Instantiate<Node3D>();
				_modeloRaiz.Name = "SpzPumaGlb";
				// El GLB mide ~146u en X (frente +X, puerta trasera doorback1 en -X).
				// Escalar a 0.036 => ~5.26m largo x 2.81m ancho x 3.05m alto (minitanque compacto).
				// Rotar +90° Y para alinear +X del GLB con -Z (frente) en Godot.
				_modeloRaiz.Scale = Vector3.One * 0.036f;
				_modeloRaiz.Rotation = new Vector3(0.0f, Mathf.Pi * 0.5f, 0.0f);
				_chasisVisual.AddChild(_modeloRaiz);
				DesactivarSombrasRecursivo(_chasisVisual);

				Node3D nodoTurret = BuscarNodoPorNombre(_modeloRaiz, "turret");
				Node3D nodoGunRot = BuscarNodoPorNombre(_modeloRaiz, "gun_rot");

				// Pivotes limpios en espacio Y-up (Basis.Identity => +Y arriba, -Z adelante, +X elevación),
				// eliminando el eje Z-up del FBX original de Sketchfab mediante Reparent(..., true).
				Vector3 posPivoteTorreta = new Vector3(-0.3008f, 1.3475f, 0.9128f);
				if (nodoTurret != null && IsInsideTree())
				{
					posPivoteTorreta = _chasisVisual.ToLocal(nodoTurret.GlobalPosition);
				}
				_pivoteTorreta = new Node3D
				{
					Name = "PivoteTorreta",
					Position = posPivoteTorreta,
					Rotation = Vector3.Zero
				};
				_chasisVisual.AddChild(_pivoteTorreta);

				if (nodoTurret != null)
				{
					nodoTurret.Reparent(_pivoteTorreta, true);
				}

				Vector3 posPivoteCanon = new Vector3(0.2873f, 0.3913f, -0.3652f);
				if (nodoGunRot != null && IsInsideTree())
				{
					posPivoteCanon = _pivoteTorreta.ToLocal(nodoGunRot.GlobalPosition);
				}
				_pivoteCanon = new Node3D
				{
					Name = "PivoteCanon",
					Position = posPivoteCanon,
					Rotation = Vector3.Zero
				};
				_pivoteTorreta.AddChild(_pivoteCanon);

				if (nodoGunRot != null)
				{
					nodoGunRot.Reparent(_pivoteCanon, true);
				}
			}
		}

		// Fallback visual si por alguna razón no existiera el GLB
		if (_modeloRaiz == null)
		{
			var matCasco = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.33f, 0.24f), Roughness = 0.72f };
			_chasisVisual.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.5f, 1.15f, 4.9f) },
				Position = new Vector3(0.0f, 0.78f, 0.0f),
				MaterialOverride = matCasco
			});
			_pivoteTorreta = new Node3D { Name = "PivoteTorreta", Position = new Vector3(0.0f, 1.55f, -0.35f) };
			_pivoteTorreta.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(1.4f, 0.65f, 1.9f) },
				MaterialOverride = matCasco
			});
			_chasisVisual.AddChild(_pivoteTorreta);
			_pivoteCanon = new Node3D { Name = "PivoteCanon", Position = new Vector3(0.0f, 0.15f, -0.95f) };
			_pivoteCanon.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 2.2f) },
				Position = new Vector3(0.0f, 0.0f, -1.1f),
				MaterialOverride = matCasco
			});
			_pivoteTorreta.AddChild(_pivoteCanon);
		}

		// Punto de boca del cañón automático 30 mm (malla 'gun' se extiende 62.63u * 0.036 = 2.25m hacia -Z desde gun_rot)
		_bocaCanon = new Node3D { Name = "BocaCanon30mm", Position = new Vector3(0.0f, 0.0f, -2.30f) };
		_pivoteCanon.AddChild(_bocaCanon);
	}

	private static void DesactivarSombrasRecursivo(Node n)
	{
		if (n is MeshInstance3D mi)
		{
			mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}
		foreach (var c in n.GetChildren()) DesactivarSombrasRecursivo(c);
	}

	private void ConstruirLuces()
	{
		if (_chasisVisual == null) return;
		_matFaroDel = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.96f, 0.94f, 0.86f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.94f, 0.78f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.18f,
		};
		_matLuzTras = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.45f, 0.06f, 0.05f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.12f, 0.08f),
			EmissionEnergyMultiplier = 0.0f,
			Roughness = 0.22f,
		};

		var meshDel = new BoxMesh { Size = new Vector3(0.24f, 0.14f, 0.10f) };
		var meshTras = new BoxMesh { Size = new Vector3(0.26f, 0.12f, 0.10f) };
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(-0.92f, 1.18f, -2.52f), MaterialOverride = _matFaroDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshDel, Position = new Vector3(0.92f, 1.18f, -2.52f), MaterialOverride = _matFaroDel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(-0.95f, 1.15f, 2.52f), MaterialOverride = _matLuzTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_chasisVisual.AddChild(new MeshInstance3D { Mesh = meshTras, Position = new Vector3(0.95f, 1.15f, 2.52f), MaterialOverride = _matLuzTras, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var matHaz = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.94f, 0.72f, 0.11f),
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var meshHaz = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.82f, Height = 6.2f, RadialSegments = 8 };
		_hazIzq = new MeshInstance3D
		{
			Mesh = meshHaz,
			Position = new Vector3(-0.92f, 1.05f, -5.6f),
			Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		_hazDer = new MeshInstance3D
		{
			Mesh = meshHaz,
			Position = new Vector3(0.92f, 1.05f, -5.6f),
			Rotation = new Vector3(-Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
		};
		_chasisVisual.AddChild(_hazIzq);
		_chasisVisual.AddChild(_hazDer);

		if (!_esMovil)
		{
			_spotFaroPc = new SpotLight3D
			{
				Position = new Vector3(0.0f, 1.25f, -2.55f),
				Rotation = new Vector3(Mathf.DegToRad(-7.0f), 0.0f, 0.0f),
				LightColor = new Color(1.0f, 0.94f, 0.78f),
				LightEnergy = 3.2f,
				SpotRange = 36.0f,
				SpotAngle = 40.0f,
				ShadowEnabled = false,
				Visible = false,
			};
			_chasisVisual.AddChild(_spotFaroPc);
		}
	}

	private void ActualizarLucesEstado()
	{
		bool encender = !Destruido && (((_mundo?.Clima?.FactorOscuridad ?? 0.0f) >= 0.14f) || ((_mundo?.Clima?.HoraDecimal ?? 12.0f) >= 17.55f));
		if (encender == _lucesActivas) return;
		_lucesActivas = encender;
		if (_matFaroDel != null) _matFaroDel.EmissionEnergyMultiplier = encender ? 3.8f : 0.0f;
		if (_matLuzTras != null) _matLuzTras.EmissionEnergyMultiplier = encender ? 2.6f : 0.0f;
		if (_hazIzq != null) _hazIzq.Visible = encender;
		if (_hazDer != null) _hazDer.Visible = encender;
		if (_spotFaroPc != null) _spotFaroPc.Visible = encender;
	}

	private static Node3D BuscarNodoPorNombre(Node raiz, string nombreExacto)
	{
		if (raiz == null) return null;
		foreach (var child in raiz.GetChildren())
		{
			if (child is Node3D n3 && string.Equals(n3.Name, nombreExacto, StringComparison.OrdinalIgnoreCase))
				return n3;
			var sub = BuscarNodoPorNombre(child, nombreExacto);
			if (sub != null) return sub;
		}
		return null;
	}

	private void ConstruirCamaraYAudio()
	{
		// SIN TopLevel = true (idéntico a TanqueT72.cs)
		_camara = new Camera3D
		{
			Name = "CamaraPuma",
			Fov = 74.0f,
			Far = _esMovil ? 180.0f : 1200.0f,
			Current = false,
		};
		AddChild(_camara);

		_audioCanon = new AudioStreamPlayer { Name = "AudioCanonPuma", VolumeDb = -1.5f };
		_audioFlip = new AudioStreamPlayer { Name = "AudioFlipPuma", VolumeDb = 1.0f };
		AddChild(_audioCanon);
		AddChild(_audioFlip);

		if (ResourceLoader.Exists("res://assets/audio/mision1/puma_autocannon_30mm.wav"))
			_sfxCanon = ResourceLoader.Load<AudioStream>("res://assets/audio/mision1/puma_autocannon_30mm.wav");
		if (ResourceLoader.Exists("res://assets/audio/mision1/puma_flip_crash.wav"))
			_sfxFlip = ResourceLoader.Load<AudioStream>("res://assets/audio/mision1/puma_flip_crash.wav");
	}

	public void Entrar(Jugador piloto)
	{
		if (Volcado || EnVolcadura || Destruido) return;
		_piloto = piloto;
		Ocupado = true;
		_torretaLibre = false;
		_tiempoSinMoverTorreta = 0.0f;
		_yawTorreta = 0.0f;
		_pitchCanon = 0.0f;
		if (_pivoteTorreta != null) _pivoteTorreta.Rotation = Vector3.Zero;
		if (_pivoteCanon != null) _pivoteCanon.Rotation = Vector3.Zero;
		_camYaw = Rotation.Y;
		_camPitch = -0.20f;
		_fovObjetivo = 74.0f;
		_zoomMult = 1.0f;
		_camaraPrimeraPersona = false;
		if (_camara != null)
		{
			_camara.Fov = 74.0f;
			_camara.Current = true;
		}
		ActualizarCamara(0.016f);
		TelemetriaLive.Info("PUMA", $"Jugador abordó SPz Puma en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public void Salir()
	{
		Ocupado = false;
		_piloto = null;
		if (_camara != null) _camara.Current = false;
		_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
		TelemetriaLive.Info("PUMA", $"Jugador descendió del SPz Puma en ({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1})");
	}

	public Vector3 ObtenerPuntoDesembarque()
	{
		Vector3 derecha = GlobalTransform.Basis.X;
		Vector3 izq = -derecha;
		var space = GetWorld3D().DirectSpaceState;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };

		foreach (Vector3 candOff in new[] { izq * 3.1f, derecha * 3.1f, GlobalTransform.Basis.Z * 4.0f })
		{
			Vector3 origen = GlobalPosition + Vector3.Up * 1.4f;
			Vector3 dest = origen + candOff;
			var q = PhysicsRayQueryParameters3D.Create(origen, dest);
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0)
			{
				float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(dest.X, dest.Z) + 0.2f : GlobalPosition.Y + 0.2f;
				return new Vector3(dest.X, Mathf.Max(GlobalPosition.Y + 0.12f, ySuelo), dest.Z);
			}
		}
		return GlobalPosition + Vector3.Up * 2.4f;
	}

	public float ObtenerFactorZoom() => _camara != null ? Mathf.Clamp(_camara.Fov / 74.0f, 0.30f, 1.0f) : 1.0f;
	public float ObtenerMultiplicadorZoom() => _zoomMult;

	public void AjustarZoom(float deltaWheel)
	{
		float dir = deltaWheel > 0 ? 1.15f : 0.87f;
		_zoomMult = Mathf.Clamp(_zoomMult * dir, 1.0f, 3.2f);
		_fovObjetivo = Mathf.Clamp(74.0f / _zoomMult, 23.0f, 74.0f);
	}

	public void AjustarZoomFov(float deltaFov)
	{
		_fovObjetivo = Mathf.Clamp(_fovObjetivo + deltaFov, 23.0f, 74.0f);
		_zoomMult = Mathf.Clamp(74.0f / _fovObjetivo, 1.0f, 3.2f);
	}

	public void ResetearZoom()
	{
		_fovObjetivo = 74.0f;
		_zoomMult = 1.0f;
	}

	public void AlternarCamara()
	{
		_camaraPrimeraPersona = !_camaraPrimeraPersona;
		_combate?.MostrarAlerta(_camaraPrimeraPersona ? "CÁMARA ARTILLERO 1ª PERSONA (30mm)" : "CÁMARA TÁCTICA 3ª PERSONA", 1.6f);
	}

	/// <summary>
	/// Misma firma y lógica de auto-anclaje que TanqueT72.RotarCamara().
	/// </summary>
	public void RotarCamara(Vector2 deltaPx, float sensibilidad)
	{
		if (!Ocupado || EnVolcadura || Volcado) return;
		if (deltaPx.LengthSquared() > 0.0001f)
		{
			_torretaLibre = true;
			_tiempoSinMoverTorreta = 0.0f;
		}
		_camYaw -= deltaPx.X * sensibilidad;
		_camPitch = Mathf.Clamp(_camPitch - deltaPx.Y * sensibilidad, Mathf.DegToRad(-42.0f), Mathf.DegToRad(26.0f));
	}

	public void RotarTorretaPorInput(Vector2 relMouse)
	{
		RotarCamara(relMouse, 0.0028f * ObtenerFactorZoom());
	}

	public void RotarCamaraTactil(Vector2 rel, float sensRadPerPx)
	{
		RotarCamara(rel, sensRadPerPx);
	}

	public void ProcesarEntradaMovil(Vector2 move, bool turbo, bool freno, bool disparar)
	{
		// Mantenido por compatibilidad; el flujo unificado usa ProcesarEntradaConductor desde Jugador._PhysicsProcess.
	}

	public void IniciarVolcaduraPorTanque(Vector3 dirImpacto, Action alTerminarVolcadura)
	{
		if (EnVolcadura || Volcado) return;
		EnVolcadura = true;
		_volcaduraTimer = 0.0f;
		_casaDerrumbadaEnVolcadura = false;
		_cooldownDerrumbeCasaVolcadura = 0.0f;
		_alTerminarVolcadura = alTerminarVolcadura;
		_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
		Vector3 dir = new Vector3(dirImpacto.X, 0.0f, dirImpacto.Z);
		if (dir.LengthSquared() < 0.01f) dir = GlobalTransform.Basis.X;
		dir = dir.Normalized();
		_volcaduraVel = dir * 13.5f + Vector3.Up * 6.8f;
		float sideDot = dir.Dot(GlobalTransform.Basis.X);
		_volcaduraLado = sideDot >= 0.0f ? -1.0f : 1.0f;

		if (_sfxFlip != null && _audioFlip != null)
		{
			_audioFlip.Stream = _sfxFlip;
			_audioFlip.Play();
		}
		_gestor?.DetonarExplosion(GlobalPosition + Vector3.Up * 1.1f, 3.5f, 0.0f, 0.0f);
	}

	public void IniciarVolcaduraPorCamioneta(Vector3 dirImpacto, Action alTerminarVolcadura)
	{
		if (EnVolcadura || Volcado) return;
		EnVolcadura = true;
		_volcaduraTimer = 0.0f;
		_volcaduraDuracion = 1.75f;
		_casaDerrumbadaEnVolcadura = false;
		_cooldownDerrumbeCasaVolcadura = 0.0f;
		_alTerminarVolcadura = alTerminarVolcadura;
		AutoFireEnganchado = false;
		NombreObjetivoAutoFire = "";
		PuntoObjetivoAutoFire = null;
		_objetivoAutoActual = null;
		_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
		Vector3 dir = new Vector3(dirImpacto.X, 0.0f, dirImpacto.Z);
		if (dir.LengthSquared() < 0.01f) dir = GlobalTransform.Basis.X;
		dir = dir.Normalized();
		_volcaduraVel = dir * 11.5f + Vector3.Up * 6.4f;
		float sideDot = dir.Dot(GlobalTransform.Basis.X);
		_volcaduraLado = sideDot >= 0.0f ? -1.0f : 1.0f;

		if (_sfxFlip != null && _audioFlip != null)
		{
			_audioFlip.Stream = _sfxFlip;
			_audioFlip.Play();
		}
		_gestor?.DetonarExplosion(GlobalPosition + Vector3.Up * 1.1f, 3.8f, 0.0f, 0.0f);
	}

	public void ProcesarEntradaConductor(Vector2 inputDir, bool turbo, bool disparar, float dt, bool frenando = false)
	{
		if (Destruido || Volcado || EnVolcadura || !Ocupado)
		{
			_gestor?.Audio?.ActualizarAudioTanque(false, 0.0f);
			ActualizarCamara(dt);
			return;
		}

		// Zona muerta horizontal al avanzar recto en joystick táctil (idéntico a TanqueT72)
		if (_esMovil && Mathf.Abs(inputDir.Y) > 0.45f && Mathf.Abs(inputDir.X) < 0.14f)
		{
			inputDir.X = 0.0f;
		}

		// Giro sensible a velocidad (firme en ciudad y preciso a alta velocidad, sin ser brusco ni aguado)
		float velNormGiro = Mathf.Clamp(new Vector2(Velocity.X, Velocity.Z).Length() / 24.0f, 0.0f, 1.0f);
		float velGiro = Mathf.Lerp(turbo ? 2.15f : 1.80f, turbo ? 1.55f : 1.32f, velNormGiro * 0.65f);
		float factorReversa = (!frenando && inputDir.Y > 0.15f) ? -1.0f : 1.0f;
		float deltaYaw = -inputDir.X * factorReversa * velGiro * dt;
		if (Mathf.Abs(deltaYaw) > 0.000001f) RotateY(deltaYaw);

		Vector3 frente = -GlobalTransform.Basis.Z;
		frente.Y = 0.0f;
		if (frente.LengthSquared() > 0.001f) frente = frente.Normalized();

		// Rendimiento en pendientes y barro/lodo (idéntico a TanqueT72)
		float factorPendiente = 1.0f;
		float factorTerreno = 1.0f;
		if (IsOnFloor())
		{
			Vector3 fn = GetFloorNormal();
			float sinPend = Mathf.Clamp(-frente.Dot(new Vector3(fn.X, 0.0f, fn.Z)), -0.7f, 0.7f);
			if (sinPend > 0.06f) factorPendiente = Mathf.Clamp(1.0f - (sinPend - 0.05f) * 1.10f, 0.60f, 1.0f);
			if (_mundo?.Ambientacion != null)
			{
				var sup = _mundo.Ambientacion.EvaluarSuperficieEn(GlobalPosition, _mundo.Clima?.HumedadSuperficie ?? 0.0f);
				if (sup.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo)
				{
					factorTerreno = 0.80f;
					if (Velocity.Length() > 3.5f && GD.Randf() < 0.25f)
					{
						_gestor?.CrearPuffVfx(GlobalPosition - frente * 2.4f + Vector3.Up * 0.3f, Vector3.Up * 1.4f - frente * 2.0f, 0.24f, 0.95f, 0.45f, new Color(0.28f, 0.19f, 0.10f, 0.72f), false);
					}
				}
			}
		}

		// Tracción firme y ágil de orugas SIN patinaje lateral (23 m/s normal, 30 m/s turbo)
		float velMax = (turbo ? 30.0f : 23.0f) * factorPendiente * factorTerreno;
		float acel = (turbo ? 32.0f : 22.0f) * factorPendiente * factorTerreno;
		float throttle = !frenando ? -inputDir.Y : 0.0f;
		float velObj = throttle >= 0.0f ? throttle * velMax : throttle * (velMax * 0.65f);

		Vector3 vel = Velocity;
		Vector2 horiz = new Vector2(vel.X, vel.Z);
		Vector2 dirHoriz = new Vector2(frente.X, frente.Z);
		float velProy = horiz.Dot(dirHoriz);
		float nuevaProy;
		if (frenando)
		{
			nuevaProy = Mathf.MoveToward(velProy, 0.0f, 46.0f * dt);
		}
		else
		{
			bool contraMarcha = (throttle > 0.05f && velProy < -0.5f) || (throttle < -0.05f && velProy > 0.5f);
			float tasa = contraMarcha ? 42.0f : (Mathf.Abs(throttle) > 0.05f ? acel : 22.0f);
			nuevaProy = Mathf.MoveToward(velProy, velObj, tasa * dt);
		}

		// Auto-anclaje universal (PC y móvil): idéntico a TanqueT72.cs
		_tiempoSinMoverTorreta += dt;
		bool usandoDireccion = !frenando && inputDir.LengthSquared() > 0.04f;
		if (_torretaLibre && usandoDireccion && _tiempoSinMoverTorreta >= 0.18f)
		{
			_torretaLibre = false;
		}
		if (!_torretaLibre)
		{
			_camYaw += deltaYaw;
			_camYaw = Mathf.LerpAngle(_camYaw, Rotation.Y, Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f));
		}

		Vector2 velFinal2D = dirHoriz * nuevaProy;
		vel.X = velFinal2D.X;
		vel.Z = velFinal2D.Y;

		if (!IsOnFloor()) vel.Y = Mathf.Clamp(vel.Y - _gravedad * 1.35f * dt, -24.0f, 1.6f);
		else vel.Y = -0.35f;

		// Barrido PREVENTIVO ANTES de MoveAndSlide(): un blindado de 31 toneladas JAMAŚ debe frenarse por un poste, árbol, semáforo, cerca ni auto!
		if (Mathf.Abs(throttle) > 0.05f || Mathf.Abs(nuevaProy) > 0.8f)
		{
			Vector3 dirMovPre = Mathf.Abs(throttle) > 0.05f ? frente * Mathf.Sign(throttle) : frente * Mathf.Sign(nuevaProy);
			float rapidezPre = Mathf.Max(5.5f, Mathf.Abs(nuevaProy));
			ProcesarBarridoObstaculos(dirMovPre, rapidezPre);
		}

		Vector3 posPrePuma = GlobalPosition;
		Velocity = vel;
		MoverConSubidaEscalon(frente, nuevaProy, dt, maxAlturaEscalon: 0.82f);

		// Blindaje anti-catapulta: un blindado de 31 toneladas JAMÁS puede salir disparado a las nubes por colisión con bordes/escombros!
		if (Velocity.Y > 1.6f) Velocity = new Vector3(Velocity.X, 1.6f, Velocity.Z);
		if (_mundo != null)
		{
			float yTerreno = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
			if (GlobalPosition.Y > yTerreno + 2.2f)
			{
				// Verificar que no esté simplemente sobre una losa/puente real; si está en el aire sin piso cercano, bajarlo a tierra!
				var spGuard = GetWorld3D()?.DirectSpaceState;
				bool pisoCerca = false;
				if (spGuard != null)
				{
					var qG = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.5f, GlobalPosition + Vector3.Down * 1.8f);
					qG.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
					pisoCerca = spGuard.IntersectRay(qG).Count > 0;
				}
				if (!pisoCerca)
				{
					GlobalPosition = new Vector3(GlobalPosition.X, Mathf.Min(GlobalPosition.Y, yTerreno + 1.15f), GlobalPosition.Z);
					Velocity = new Vector3(Velocity.X, Mathf.Min(Velocity.Y, -6.0f), Velocity.Z);
				}
			}
		}

		// Si un poste/árbol/semáforo/carro recién tocado intentó frenar 1 frame al blindado, excluir su colisión y conservar el empuje!
		if (Mathf.Abs(nuevaProy) > 1.5f && GetSlideCollisionCount() > 0)
		{
			Vector3 dirMovPost = frente * Mathf.Sign(nuevaProy);
			bool soloObstaculoLigero = false;
			for (int i = 0; i < GetSlideCollisionCount(); i++)
			{
				var slide = GetSlideCollision(i);
				if (Mathf.Abs(slide.GetNormal().Y) > 0.55f) continue;
				if (slide.GetCollider() is not Node colS) continue;
				bool esEdificioSolido = colS.HasMeta("is_building_chunk") || colS.HasMeta("interior_building_id") || colS.HasMeta("destructible_building_id") || colS is PiezaEstructural;
				if (!esEdificioSolido)
				{
					soloObstaculoLigero = true;
					RegistrarExcepcionPuma(colS);
					Vector3 shp = slide.GetPosition();
					if (colS.HasMeta("is_postes_ambient")) _mundo?.Ambientacion?.DanarPosteEnPunto(shp, 260.0f, _gestor);
					else if (colS.HasMeta("is_semaforos_ambient")) _mundo?.Ambientacion?.DanarSemaforoEnPunto(shp, 260.0f, _gestor);
					else if (colS.HasMeta("is_arboles_ambient")) _mundo?.Ambientacion?.DanarArbolEnPunto(shp, 260.0f, _gestor);
					else if (colS.HasMeta("is_carros_ambient")) _mundo?.Ambientacion?.DanarCarroEnPunto(shp, 260.0f, _gestor);
					else if (colS.HasMeta("is_reja_parque")) _mundo?.ParqueSantos?.DanarRejaPorCollider(colS, 260.0f, dirMovPost * 18.0f, _gestor);
					else if (colS.HasMeta("is_mobiliario_parque")) _mundo?.ParqueSantos?.DanarMobiliarioPorCollider(colS, 260.0f, dirMovPost * 18.0f, _gestor);
				}
			}
			if (soloObstaculoLigero)
			{
				Vector3 avP = GlobalPosition - posPrePuma;
				avP.Y = 0.0f;
				float esperadoP = Mathf.Abs(nuevaProy) * dt;
				if (avP.Length() < esperadoP * 0.55f)
				{
					Vector3 pAv = posPrePuma + dirMovPost * esperadoP;
					if (_mundo != null) pAv.Y = Mathf.Max(GlobalPosition.Y, _mundo.ObtenerAlturaSuelo(pAv.X, pAv.Z) + 0.04f);
					GlobalPosition = pAv;
				}
			}
		}

		// Suspensión visual al acelerar/frenar/girar
		float pitchObj = Mathf.Clamp((nuevaProy - velProy) * 0.035f, -0.055f, 0.055f);
		float rollObj = Mathf.Clamp(-inputDir.X * Mathf.Abs(nuevaProy) * 0.0045f, -0.05f, 0.05f);
		_pitchSuspension = Mathf.Lerp(_pitchSuspension, pitchObj, dt * 7.0f);
		_rollSuspension = Mathf.Lerp(_rollSuspension, rollObj, dt * 7.0f);

		// Alinear suavemente el chasis a la inclinación del terreno
		AjustarPendienteTerreno(dt);

		// Escaneo de objetivos para Autofire (sin interferir con la conducción manual del usuario)
		ActualizarScanAutoFire(dt);

		// Apuntado de torreta 360° y elevación de cañón (prioriza disparo manual; si no, autofire sobre enemigo detectado)
		bool disparoAutoListo = ActualizarTorretaYCanon(dt, disparar);

		// Polvo de orugas en movimiento
		if (Mathf.Abs(nuevaProy) > 3.0f)
		{
			_acumPolvo += dt;
			if (_acumPolvo >= 0.18f && IsOnFloor())
			{
				_acumPolvo = 0.0f;
				Vector3 atras = GlobalPosition - frente * 2.5f + Vector3.Up * 0.30f;
				_gestor?.CrearPuffVfx(atras, Vector3.Up * 1.0f - frente * 1.4f, 0.38f, 1.45f, 0.58f, new Color(0.56f, 0.52f, 0.46f, 0.40f), false);
			}
		}

		// Audio de blindado (mismo sistema que TanqueT72)
		_gestor?.Audio?.ActualizarAudioTanque(true, Mathf.Clamp(Mathf.Abs(nuevaProy) / 20.0f, 0.0f, 1.0f));

		// Disparo manual o Autofire automático al detectar enemigo (SOLO BALAS 30mm)
		if (disparar && _cooldownDisparo <= 0.0f)
		{
			DispararBala30mm();
		}
		else if (disparoAutoListo && _cooldownDisparo <= 0.0f && _objetivoAutoActual.HasValue && _objetivoAutoActual.Value.Nodo != null && IsInstanceValid(_objetivoAutoActual.Value.Nodo))
		{
			var obj = _objetivoAutoActual.Value;
			Vector3 aimAuto = obj.Nodo.GlobalPosition + Vector3.Up * obj.AlturaApunte;
			DispararBala30mmHacia(aimAuto, obj.ColliderObjetivo);
		}

		// Cámara actualizada directamente al final de ProcesarEntradaConductor (idéntico a TanqueT72.cs)
		ActualizarCamara(dt);
	}

	private void ActualizarScanAutoFire(float dt)
	{
		if (!AutoFireHabilitado || !Ocupado || EnVolcadura || Volcado || Destruido)
		{
			_objetivoAutoActual = null;
			AutoFireEnganchado = false;
			NombreObjetivoAutoFire = "";
			PuntoObjetivoAutoFire = null;
			_autoFireLineaLibre = false;
			return;
		}

		_acumScanAutoFire += dt;
		if (_acumScanAutoFire >= 0.10f || (_objetivoAutoActual.HasValue && (_objetivoAutoActual.Value.Nodo == null || !IsInstanceValid(_objetivoAutoActual.Value.Nodo))))
		{
			_acumScanAutoFire = 0.0f;
			Vector3 fwd = -GlobalTransform.Basis.Z;
			fwd.Y = 0.0f;
			fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;

			ObjetivoAutoFireInfo? elegido = ProveedorObjetivoAutoFire?.Invoke(GlobalPosition, fwd);

			// Fallback en Mundo Abierto: detectar enemigos IA vivos dentro de 78m
			if (!elegido.HasValue && _combate != null)
			{
				var lista = _combate.ObtenerEnemigosVivos();
				EnemigoIA mejorE = null;
				float bestDistSq = 78.0f * 78.0f;
				for (int i = 0; i < lista.Count; i++)
				{
					var e = lista[i];
					if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
					float dSq = GlobalPosition.DistanceSquaredTo(e.GlobalPosition);
					if (dSq < bestDistSq)
					{
						bestDistSq = dSq;
						mejorE = e;
					}
				}
				if (mejorE != null)
				{
					elegido = new ObjetivoAutoFireInfo
					{
						Nodo = mejorE,
						AlturaApunte = 1.25f,
						ColliderObjetivo = mejorE,
						Etiqueta = mejorE.EsPesado ? "HOSTIL PESADO" : "HOSTIL",
					};
				}
			}

			_objetivoAutoActual = elegido;
			if (elegido.HasValue && elegido.Value.Nodo != null && IsInstanceValid(elegido.Value.Nodo))
			{
				AutoFireEnganchado = true;
				NombreObjetivoAutoFire = elegido.Value.Etiqueta ?? "ENEMIGO";
				PuntoObjetivoAutoFire = elegido.Value.Nodo.GlobalPosition + Vector3.Up * elegido.Value.AlturaApunte;
			}
			else
			{
				AutoFireEnganchado = false;
				NombreObjetivoAutoFire = "";
				PuntoObjetivoAutoFire = null;
				_autoFireLineaLibre = false;
			}
		}

		// Verificación liviana de línea de visión (cada 0.14s) para no disparar a través de edificios sólidos
		if (_objetivoAutoActual.HasValue && _objetivoAutoActual.Value.Nodo != null && IsInstanceValid(_objetivoAutoActual.Value.Nodo))
		{
			var obj = _objetivoAutoActual.Value;
			Vector3 aimLive = obj.Nodo.GlobalPosition + Vector3.Up * obj.AlturaApunte;
			PuntoObjetivoAutoFire = aimLive;
			_acumCheckLosAuto += dt;
			if (_acumCheckLosAuto >= 0.14f)
			{
				_acumCheckLosAuto = 0.0f;
				var space = GetWorld3D()?.DirectSpaceState;
				if (space == null)
				{
					_autoFireLineaLibre = true;
				}
				else
				{
					Vector3 ori = _pivoteCanon != null ? _pivoteCanon.GlobalPosition + Vector3.Up * 0.25f : GlobalPosition + Vector3.Up * 2.15f;
					var q = PhysicsRayQueryParameters3D.Create(ori, aimLive);
					q.CollisionMask = 1 | 4;
					q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
					var hit = space.IntersectRay(q);
					if (hit.Count == 0)
					{
						_autoFireLineaLibre = true;
					}
					else
					{
						Node col = hit["collider"].Obj as Node;
						if (col == obj.ColliderObjetivo || col == obj.Nodo)
						{
							_autoFireLineaLibre = true;
						}
						else
						{
							bool esEdificio = col != null && (col.HasMeta("is_building_chunk") || col.HasMeta("interior_building_id") || col.HasMeta("destructible_building_id") || col is PiezaEstructural);
							Vector3 hp = hit["position"].AsVector3();
							_autoFireLineaLibre = !esEdificio || hp.DistanceTo(aimLive) <= 3.2f;
						}
					}
				}
			}
		}
		else
		{
			_autoFireLineaLibre = false;
		}
	}

	private bool ActualizarTorretaYCanon(float dt, bool dispararManual)
	{
		if (_pivoteTorreta == null || _pivoteCanon == null || _camara == null) return false;

		// Modo Autofire automático: la torreta gira independientemente 360° hacia el enemigo detectado
		// mientras el usuario conduce libremente con la cámara enfocada al camino.
		if (!dispararManual && AutoFireHabilitado && _objetivoAutoActual.HasValue && _objetivoAutoActual.Value.Nodo != null && IsInstanceValid(_objetivoAutoActual.Value.Nodo))
		{
			var obj = _objetivoAutoActual.Value;
			Vector3 aimWorldAuto = obj.Nodo.GlobalPosition + Vector3.Up * obj.AlturaApunte;
			Vector3 localAimAuto = _chasisVisual.GlobalTransform.AffineInverse() * aimWorldAuto;
			float targetYawAuto = Mathf.Atan2(-localAimAuto.X, -localAimAuto.Z);
			_yawTorreta = Mathf.RotateToward(_yawTorreta, targetYawAuto, Mathf.DegToRad(240.0f) * dt);
			_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

			Vector3 localCanonAuto = _pivoteTorreta.GlobalTransform.AffineInverse() * aimWorldAuto - _pivoteCanon.Position;
			float distHorizAuto = Mathf.Max(0.5f, new Vector2(localCanonAuto.X, localCanonAuto.Z).Length());
			float targetPitchAuto = Mathf.Clamp(Mathf.Atan2(localCanonAuto.Y, distHorizAuto), Mathf.DegToRad(-12.0f), Mathf.DegToRad(22.0f));
			_pitchCanon = Mathf.MoveToward(_pitchCanon, targetPitchAuto, Mathf.DegToRad(72.0f) * dt);
			_pivoteCanon.Rotation = new Vector3(_pitchCanon, 0.0f, 0.0f);

			float errYaw = Mathf.Abs(Mathf.Wrap(targetYawAuto - _yawTorreta, -Mathf.Pi, Mathf.Pi));
			return _autoFireLineaLibre && errYaw <= Mathf.DegToRad(16.0f);
		}

		// Con torreta anclada a la conducción (sin enemigo en rango): fijar torreta suavemente al frente del casco
		if (!_torretaLibre)
		{
			_yawTorreta = Mathf.RotateToward(_yawTorreta, 0.0f, Mathf.DegToRad(180.0f) * dt);
			_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

			float targetPitchAnclado = Mathf.Clamp(_camPitch + 0.14f, Mathf.DegToRad(-7.0f), Mathf.DegToRad(20.0f));
			_pitchCanon = Mathf.MoveToward(_pitchCanon, targetPitchAnclado, Mathf.DegToRad(48.0f) * dt);
			_pivoteCanon.Rotation = new Vector3(_pitchCanon, 0.0f, 0.0f);
			return false;
		}

		// Calcular punto lejano al que mira la cámara (rango largo 340m)
		Vector3 camDir = (Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f)) * Vector3.Forward).Normalized();
		Vector3 aimWorld = _camara.GlobalPosition + camDir * 340.0f;

		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(_camara.GlobalPosition + camDir * 6.0f, aimWorld);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hp = hit["position"].AsVector3();
			if (hp.DistanceTo(GlobalPosition) > 5.0f) aimWorld = hp;
		}

		// Orientar torreta en espacio local del chasis (Y-up garantizado por _pivoteTorreta)
		Vector3 localAim = _chasisVisual.GlobalTransform.AffineInverse() * aimWorld;
		float targetYaw = Mathf.Atan2(-localAim.X, -localAim.Z);
		_yawTorreta = Mathf.RotateToward(_yawTorreta, targetYaw, Mathf.DegToRad(120.0f) * dt);
		_pivoteTorreta.Rotation = new Vector3(0.0f, _yawTorreta, 0.0f);

		// Elevación del cañón (X-elevación garantizada por _pivoteCanon)
		Vector3 localCanonAim = _pivoteTorreta.GlobalTransform.AffineInverse() * aimWorld - _pivoteCanon.Position;
		float distHoriz = Mathf.Max(0.5f, new Vector2(localCanonAim.X, localCanonAim.Z).Length());
		float targetPitch = Mathf.Clamp(Mathf.Atan2(localCanonAim.Y, distHoriz), Mathf.DegToRad(-7.0f), Mathf.DegToRad(20.0f));
		_pitchCanon = Mathf.MoveToward(_pitchCanon, targetPitch, Mathf.DegToRad(48.0f) * dt);
		_pivoteCanon.Rotation = new Vector3(_pitchCanon, 0.0f, 0.0f);
		return false;
	}

	private void ActualizarCamara(float dt)
	{
		if (_camara == null) return;
		_camara.Fov = Mathf.Lerp(_camara.Fov, _fovObjetivo, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
		if (_camaraPrimeraPersona && _pivoteTorreta != null)
		{
			Basis camBasis = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
			Vector3 posOptica = _pivoteTorreta.GlobalPosition + Vector3.Up * 1.15f + camBasis.Z * -0.45f;
			_camara.GlobalPosition = posOptica;
			_camara.GlobalBasis = camBasis;
			return;
		}

		Basis orb = Basis.FromEuler(new Vector3(_camPitch, _camYaw, 0.0f));
		Vector3 pivote = GlobalPosition + Vector3.Up * 2.55f;
		Vector3 deseado = pivote + orb.Z * 8.4f + Vector3.Up * 0.55f;

		// Evitar que la cámara atraviese paredes de edificios (idéntico a TanqueT72.cs)
		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(pivote, deseado);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			Vector3 hp = hit["position"].AsVector3();
			Vector3 dir = (deseado - pivote).Normalized();
			deseado = hp - dir * 0.45f;
		}

		_camara.GlobalPosition = _camara.GlobalPosition.DistanceTo(deseado) > 25.0f
			? deseado
			: _camara.GlobalPosition.Lerp(deseado, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
		_camara.LookAt(pivote - orb.Z * 18.0f, Vector3.Up);
	}

	private void MoverConSubidaEscalon(Vector3 dirHoriz, float velLin, float dt, float maxAlturaEscalon)
	{
		Vector3 posAntes = GlobalPosition;
		MoveAndSlide();
		if (Velocity.Y > 1.6f) Velocity = new Vector3(Velocity.X, 1.6f, Velocity.Z);

		if (Mathf.Abs(velLin) < 0.35f) return;
		Vector3 avanceReal = GlobalPosition - posAntes;
		avanceReal.Y = 0.0f;
		float esperado = Mathf.Abs(velLin) * dt;
		if (esperado < 0.01f || avanceReal.Length() >= esperado * 0.72f) return;

		bool tocoCalleOEscalon = false;
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var col = GetSlideCollision(i);
			if (col.GetCollider() is Node n && n.HasMeta("is_road_surface"))
			{
				tocoCalleOEscalon = true;
				break;
			}
			// Solo subir escalones bajos de calzada/acera (NUNCA edificios, postes ni vehículos!)
			if (col.GetCollider() is Node nCol && !nCol.HasMeta("is_building_chunk") && !nCol.HasMeta("interior_building_id") && !nCol.HasMeta("destructible_building_id") && !(nCol is RigidBody3D) && Math.Abs(col.GetNormal().Y) < 0.65f)
			{
				tocoCalleOEscalon = true;
			}
		}
		if (!tocoCalleOEscalon) return;

		float ySueloBase = _mundo != null ? _mundo.ObtenerAlturaSuelo(posAntes.X, posAntes.Z) : posAntes.Y;
		if (posAntes.Y > ySueloBase + 1.35f) return; // Jamás encadenar escalones hacia el cielo!

		Vector3 pasoHoriz = dirHoriz * Mathf.Sign(velLin) * Mathf.Max(esperado, 0.42f);
		foreach (float h in new[] { 0.35f, Mathf.Min(0.75f, maxAlturaEscalon) })
		{
			Transform3D tArriba = GlobalTransform;
			tArriba.Origin = posAntes + Vector3.Up * h;
			if (!TestMove(tArriba, pasoHoriz))
			{
				Vector3 posSobre = tArriba.Origin + pasoHoriz;
				var space = GetWorld3D().DirectSpaceState;
				var q = PhysicsRayQueryParameters3D.Create(posSobre + Vector3.Up * 0.25f, posSobre + Vector3.Down * (h + 0.65f));
				q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
				var hit = space.IntersectRay(q);
				if (hit.Count > 0)
				{
					Vector3 hp = hit["position"].AsVector3();
					Vector3 hn = hit["normal"].AsVector3();
					if (hn.Y >= 0.72f && hp.Y - posAntes.Y >= -0.25f && hp.Y - posAntes.Y <= maxAlturaEscalon && hp.Y <= ySueloBase + 1.35f)
					{
						GlobalPosition = new Vector3(posSobre.X, hp.Y + 0.03f, posSobre.Z);
						return;
					}
				}
			}
		}
	}

	private void AjustarPendienteTerreno(float dt)
	{
		if (_chasisVisual == null) return;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 p0 = GlobalPosition + Vector3.Up * 1.4f;
		var q = PhysicsRayQueryParameters3D.Create(p0, p0 + Vector3.Down * 3.2f);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		float targetPitch = _pitchSuspension;
		float targetRoll = _rollSuspension;
		if (hit.Count > 0)
		{
			Vector3 n = hit["normal"].AsVector3();
			Vector3 localN = GlobalTransform.Basis.Inverse() * n;
			targetPitch += Mathf.Clamp(Mathf.Asin(Mathf.Clamp(localN.Z, -0.45f, 0.45f)), -0.35f, 0.35f);
			targetRoll += Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localN.X, -0.45f, 0.45f)), -0.35f, 0.35f);
		}
		Vector3 r = _chasisVisual.Rotation;
		r.X = Mathf.LerpAngle(r.X, targetPitch, dt * 8.0f);
		r.Z = Mathf.LerpAngle(r.Z, targetRoll, dt * 8.0f);
		_chasisVisual.Rotation = r;
	}

	private void RegistrarExcepcionPuma(Node colObj)
	{
		if (colObj is PhysicsBody3D pb && IsInstanceValid(pb))
		{
			if (_excepcionesObstaculosPuma.Add(pb.GetInstanceId()))
			{
				AddCollisionExceptionWith(pb);
			}
		}
	}

	private void ProcesarBarridoObstaculos(Vector3 dirMov, float rapidez)
	{
		if (_gestor == null || _mundo == null) return;

		_gestor.EmpujarEscombrosPorTanque(GlobalPosition, dirMov, 3.6f, rapidez);
		bool aplastoAmbDirecto = _mundo.Ambientacion != null && _mundo.Ambientacion.PasarPickupSobreObstaculos(
			GlobalPosition, dirMov, 3.4f, _gestor, out _, out _, out _);
		PhysicsBody3D bodyVeh = null;
		bool aplastoVehDirecto = _mundo.Vehiculos != null && _mundo.Vehiculos.BarrerVehiculosPorPickup(
			GlobalPosition, dirMov, rapidez, _gestor, out _, out _, out bodyVeh);
		if (bodyVeh != null) RegistrarExcepcionPuma(bodyVeh);
		bool aplastoVeh = aplastoVehDirecto || (_mundo.Vehiculos != null && _mundo.Vehiculos.AplicarBarridoTanque(GlobalPosition, dirMov, 3.0f, rapidez, _gestor));
		bool aplastoAmb = aplastoAmbDirecto || (_mundo.Ambientacion != null && _mundo.Ambientacion.AplastarPorTanqueEnArea(GlobalPosition, dirMov, 3.1f, _gestor));
		bool aplastoParque = _mundo.ParqueSantos != null && _mundo.ParqueSantos.AplastarMobiliarioPorTanque(GlobalPosition, dirMov, 3.2f, _gestor);
		_mundo.ParqueSantos?.DestruirObstaculosEnRuta(GlobalPosition, dirMov, 4.6f);
		bool aplastoSenal = _mundo.Senalizacion != null && _mundo.Senalizacion.AplastarPostesPorTanque(GlobalPosition, dirMov, 3.3f, _gestor);
		if (aplastoVeh || aplastoAmb || aplastoParque || aplastoSenal)
		{
			if (_cooldownSonidoChoque <= 0.0f) { _gestor.Audio?.ReproducirAplastamientoTanque(null); _cooldownSonidoChoque = 0.42f; }
			_piloto?.AplicarSacudida(0.14f);
		}

		// Contactos directos de MoveAndSlide (sin demoler edificios grandes)
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var slide = GetSlideCollision(i);
			if (slide.GetCollider() is not Node colSlide) continue;
			Vector3 shp = slide.GetPosition();
			if (colSlide.HasMeta("is_arboles_ambient")) _mundo.Ambientacion?.DanarArbolEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_postes_ambient")) _mundo.Ambientacion?.DanarPosteEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_semaforos_ambient")) _mundo.Ambientacion?.DanarSemaforoEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_mobiliario_parque")) _mundo.ParqueSantos?.DanarMobiliarioPorCollider(colSlide, 200.0f, dirMov * 12.0f, _gestor);
			else if (colSlide.HasMeta("is_reja_parque")) _mundo.ParqueSantos?.DanarRejaPorCollider(colSlide, 200.0f, dirMov * 12.0f, _gestor);
			else if (colSlide.HasMeta("is_carros_ambient")) _mundo.Ambientacion?.DanarCarroEnPunto(shp, 140.0f, _gestor);
			else if (colSlide.HasMeta("is_surtidor_gasolina")) _mundo.Ambientacion?.DanarSurtidorEnPunto(shp, 140.0f, _gestor);
			else if (colSlide is VidrioRompible vidSlide) vidSlide.Romper(shp, dirMov, _gestor);
			else if (colSlide is CorotoReactivo corSlide) corSlide.RecibirImpacto(160.0f, shp, dirMov, _gestor, esExplosion: true);
			else if (PuertaInteractiva.ResolverDesdeCollider(colSlide) is PuertaInteractiva pSlide) pSlide.ArrancarDeBisagras((dirMov + Vector3.Up * 0.35f) * Mathf.Max(12.0f, rapidez * 1.8f), _gestor);
			else if (colSlide is RigidBody3D rbSlide)
			{
				rbSlide.Freeze = false;
				rbSlide.LinearVelocity = (dirMov + Vector3.Up * 0.50f) * Mathf.Max(12.0f, rapidez * 1.25f);
			}
		}
	}

	public override void _Process(double delta)
	{
		float dtReal = Mathf.Clamp((float)delta / Mathf.Max(0.15f, (float)Engine.TimeScale), 0.001f, 0.06f);
		_acumLuces += dtReal;
		if (_acumLuces >= 0.35f)
		{
			_acumLuces = 0.0f;
			ActualizarLucesEstado();
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		if (_cooldownDisparo > 0.0f) _cooldownDisparo -= dt;
		if (_cooldownSonidoChoque > 0.0f) _cooldownSonidoChoque -= dt;

		// Volcadura cinemática espectacular: si el blindado de 31t atraviesa o cae en una casa, ¡la DERRUMBA proporcionalmente al golpe SIN herir al jugador!
		if (EnVolcadura)
		{
			_volcaduraTimer += dt;
			if (_cooldownDerrumbeCasaVolcadura > 0.0f) _cooldownDerrumbeCasaVolcadura -= dt;
			float t = Mathf.Clamp(_volcaduraTimer / _volcaduraDuracion, 0.0f, 1.0f);
			_volcaduraVel.Y -= _gravedad * 1.15f * dt;
			Vector3 pos = GlobalPosition + _volcaduraVel * dt;
			float suelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) : pos.Y;
			if (pos.Y < suelo + 0.05f)
			{
				pos.Y = suelo + 0.05f;
				_volcaduraVel.Y = Math.Abs(_volcaduraVel.Y) * 0.22f;
				_volcaduraVel.X *= 0.72f;
				_volcaduraVel.Z *= 0.72f;
			}
			GlobalPosition = pos;

			// Si el blindado volando golpea o penetra una casa/edificio, derrumbarla proporcionalmente al impacto (0 daño al jugador!)
			if (_mundo != null && _gestor != null && _cooldownDerrumbeCasaVolcadura <= 0.0f &&
				!_mundo.EstaLibreDeOtrosEdificios(pos.X, pos.Z, -1, 2.6f))
			{
				_cooldownDerrumbeCasaVolcadura = 0.45f;
				_casaDerrumbadaEnVolcadura = true;
				float velGolpe = Mathf.Clamp(_volcaduraVel.Length() / 12.0f, 0.65f, 1.35f);
				float radioImpacto = Mathf.Lerp(8.5f, 12.5f, velGolpe - 0.5f);
				float danoEst = 950.0f * velGolpe;
				// danoMax = 0.0f (avatar 100% ileso) | danoEstructuralMax = 950..1280 (derrumba paredes/techo de la casa golpeada!)
				_gestor.DetonarExplosion(pos + Vector3.Up * 1.8f, radioImpacto, 0.0f, 20.0f * velGolpe,
					GestorDestruccion.OrigenExplosion.Estandar, 0, silenciarAudio: false, null, danoEstructuralMax: danoEst);
				_gestor.CrearPuffVfx(pos + Vector3.Up * 2.0f, Vector3.Up * 3.8f, 1.6f, 5.2f, 1.8f, new Color(0.68f, 0.64f, 0.58f, 0.85f), false);
				// Frenar un poco la inercia por haber reventado los muros de la casa
				_volcaduraVel.X *= 0.68f;
				_volcaduraVel.Z *= 0.68f;
				TelemetriaLive.Info("PUMA", $"VOLCADURA_DERRUMBE_CASA | pos=({pos.X:F1},{pos.Z:F1}) vel={velGolpe:F2} radio={radioImpacto:F1}m");
			}

			float ease = 1.0f - Mathf.Pow(1.0f - t, 2.2f);
			if (_chasisVisual != null)
			{
				_chasisVisual.Rotation = new Vector3(
					Mathf.DegToRad(14.0f) * Mathf.Sin(t * Mathf.Pi),
					0.0f,
					Mathf.DegToRad(158.0f) * _volcaduraLado * ease
				);
				_chasisVisual.Position = new Vector3(0.0f, 1.45f * ease, 0.0f);
			}

			_acumHumo += dt;
			if (_acumHumo >= 0.10f)
			{
				_acumHumo = 0.0f;
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 1.3f, Vector3.Up * 2.2f, 0.6f, 2.2f, 0.65f, new Color(0.18f, 0.18f, 0.20f, 0.85f), false);
			}

			if (t >= 1.0f)
			{
				// Verificación final por si el reposo final quedó tocando una casa aún en pie
				if (!_casaDerrumbadaEnVolcadura && _mundo != null && _gestor != null &&
					!_mundo.EstaLibreDeOtrosEdificios(GlobalPosition.X, GlobalPosition.Z, -1, 3.0f))
				{
					_casaDerrumbadaEnVolcadura = true;
					_gestor.DetonarExplosion(GlobalPosition + Vector3.Up * 1.8f, 10.5f, 0.0f, 18.0f,
						GestorDestruccion.OrigenExplosion.Estandar, 0, silenciarAudio: false, null, danoEstructuralMax: 1100.0f);
				}
				EnVolcadura = false;
				Volcado = true;
				var cb = _alTerminarVolcadura;
				_alTerminarVolcadura = null;
				cb?.Invoke();
			}
			return;
		}

		// Humo persistente si quedó volcado
		if (Volcado)
		{
			_acumHumo += dt;
			if (_acumHumo >= 0.35f)
			{
				_acumHumo = 0.0f;
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 1.2f, Vector3.Up * 2.4f, 0.65f, 2.6f, 1.2f, new Color(0.14f, 0.14f, 0.16f, 0.72f), false);
			}
			return;
		}

		// Desocupado: gravedad suave y frenado natural (igual que TanqueT72)
		if (!Ocupado)
		{
			Vector3 v = Velocity;
			if (!IsOnFloor()) v.Y -= _gravedad * dt;
			v.X = Mathf.MoveToward(v.X, 0.0f, 16.0f * dt);
			v.Z = Mathf.MoveToward(v.Z, 0.0f, 16.0f * dt);
			Velocity = v;
			if (v.LengthSquared() > 0.001f || !IsOnFloor())
			{
				MoveAndSlide();
			}
		}
	}

	private void DispararBala30mmHacia(Vector3 puntoObjetivo, Node colliderDirecto)
	{
		_cooldownDisparo = 0.17f;
		if (_sfxCanon != null && _audioCanon != null)
		{
			_audioCanon.VolumeDb = -3.0f;
			_audioCanon.Stream = _sfxCanon;
			_audioCanon.PitchScale = (float)GD.RandRange(0.95, 1.09);
			_audioCanon.Play();
		}

		Vector3 bocaPos = _bocaCanon != null ? _bocaCanon.GlobalPosition : GlobalPosition + Vector3.Up * 2.1f;
		Vector3 dir = (puntoObjetivo - bocaPos);
		if (dir.LengthSquared() < 0.01f) dir = -GlobalTransform.Basis.Z;
		dir = (dir.Normalized() + new Vector3((float)GD.RandRange(-0.008, 0.008), (float)GD.RandRange(-0.006, 0.006), (float)GD.RandRange(-0.008, 0.008))).Normalized();
		Vector3 destino = puntoObjetivo;

		var space = GetWorld3D()?.DirectSpaceState;
		Node colHit = null;
		Vector3 normalHit = Vector3.Up;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(bocaPos, bocaPos + dir * (bocaPos.DistanceTo(puntoObjetivo) + 4.0f));
			q.CollisionMask = 1 | 4;
			q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				destino = hit["position"].AsVector3();
				normalHit = hit["normal"].AsVector3();
				colHit = hit["collider"].Obj as Node;
			}
		}

		// Si el raycast pasó rozando un collider angosto pero no chocó con pared de edificio, aplicar impacto al blanco enganchado
		bool bloqueadoPorEdificio = colHit != null && (colHit.HasMeta("is_building_chunk") || colHit.HasMeta("interior_building_id") || colHit.HasMeta("destructible_building_id") || colHit is PiezaEstructural);
		if (!bloqueadoPorEdificio && colliderDirecto != null && IsInstanceValid(colliderDirecto))
		{
			colHit = colliderDirecto;
			destino = puntoObjetivo;
		}

		_combate?.CrearTrazadora(bocaPos, destino, esEnemiga: false);
		_gestor?.CrearPuffVfx(bocaPos, dir * 5.0f, 0.20f, 0.65f, 0.11f, new Color(1.0f, 0.88f, 0.36f, 0.96f), true);
		AplicarImpactoBala30mm(colHit, destino, dir, normalHit);
	}

	private void DispararBala30mm()
	{
		_cooldownDisparo = 0.14f;
		if (_sfxCanon != null && _audioCanon != null)
		{
			_audioCanon.VolumeDb = -1.5f;
			_audioCanon.Stream = _sfxCanon;
			_audioCanon.PitchScale = (float)GD.RandRange(0.94, 1.07);
			_audioCanon.Play();
		}

		Vector3 origen = _camara != null ? _camara.GlobalPosition : GlobalPosition + Vector3.Up * 2.5f;
		Vector3 dir = _camara != null ? -_camara.GlobalTransform.Basis.Z : -GlobalTransform.Basis.Z;
		Vector3 destino = origen + dir * 240.0f;

		var space = GetWorld3D()?.DirectSpaceState;
		Node colHit = null;
		Vector3 normalHit = Vector3.Up;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(origen, destino);
			q.CollisionMask = 1 | 4;
			q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				destino = hit["position"].AsVector3();
				normalHit = hit["normal"].AsVector3();
				colHit = hit["collider"].Obj as Node;
			}
		}

		Vector3 bocaPos = _bocaCanon != null ? _bocaCanon.GlobalPosition : GlobalPosition + Vector3.Up * 2.1f;
		_combate?.CrearTrazadora(bocaPos, destino, esEnemiga: false);
		_gestor?.CrearPuffVfx(bocaPos, dir * 5.0f, 0.22f, 0.72f, 0.12f, new Color(1.0f, 0.86f, 0.34f, 0.96f), true);
		AplicarImpactoBala30mm(colHit, destino, dir, normalHit);
	}

	private void AplicarImpactoBala30mm(Node colHit, Vector3 destino, Vector3 dir, Vector3 normalHit)
	{
		if (colHit == null) return;
		bool impactoMision = CallbackImpactoBalaMision != null && CallbackImpactoBalaMision(colHit, destino, dir, 48.0f);
		if (!impactoMision)
		{
			if (colHit is EnemigoIA ene && !ene.Muerto)
			{
				ene.RecibirDano(65.0f, destino, dir * 14.0f, false, true);
			}
			else if (colHit is CivilPanico cv && !cv.Muerto)
			{
				cv.RecibirDano(65.0f, destino, dir * 14.0f, false);
			}
			else if (colHit is VidrioRompible vid && !vid.Roto)
			{
				vid.Romper(destino, dir * 12.0f, _gestor);
			}
			else if (colHit is CorotoReactivo cor && !cor.Destruido)
			{
				cor.RecibirImpacto(48.0f, destino, dir * 14.0f, _gestor);
			}
			else
			{
				var veh = VehiculoUrbano.ResolverDesdeCollider(colHit, out _, out _);
				if (veh != null && !veh.Destruido)
				{
					veh.RecibirDano(46.0f, destino, dir * 12.0f, VehiculoUrbano.TipoDanoVehiculo.BalaPesada, _gestor);
				}
				else if (_mundo?.ParqueSantos != null && _mundo.ParqueSantos.DanarRejaPorCollider(colHit, 60.0f, dir * 12.0f, _gestor))
				{
					// Reja destruida
				}
				else
				{
					_gestor?.CrearPuffVfx(destino, normalHit * 2.5f, 0.24f, 0.95f, 0.25f, new Color(1.0f, 0.78f, 0.36f, 0.92f), true);
				}
			}
		}
	}
}

using Godot;
using System;

/// <summary>
/// NPC táctico autónomo de La Coromoto: camina al azar por las calles reales del sector
/// y combate contra NPCs del bando rival (cascos rojos vs cascos azules), sin molestar ni disparar al jugador
/// ni generar ruido molesto de disparos.
/// </summary>
public partial class EnemigoIA : CharacterBody3D
{
	public bool EsPesado { get; private set; }
	public bool EsSniper { get; private set; }
	public bool ModoEmboscadaMision { get; private set; } = false;
	public bool EstaDisparandoAhora => _tiempoFlash > 0.0f || _balasEnRafaga > 0;
	public int EdificioAzoteaId { get; private set; } = -1;
	public int Bando { get; private set; }
	public float Hp { get; private set; }
	public float HpMax { get; private set; }
	public bool Muerto { get; private set; } = false;
	public bool MarcadoPorSonar => _tiempoEcoSonar > 0.0f;
	public float TiempoEcoSonar => _tiempoEcoSonar;
	public float TiempoEcoSonarMax => _tiempoEcoSonarMax;

	private Jugador _jugador;
	private GestorCombate _combate;
	private GestorDestruccion _gestorDest;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private float _velocidad;
	private float _danoBala;
	private float _cooldownRafaga;
	private int _balasEnRafaga;
	private float _cooldownEntreBalas;
	private float _tiempoFlash;
	private float _dirStrafe = 1.0f;
	private float _tiempoCambioStrafe = 2.0f;
	private float _anguloDesvio = 0.0f;
	private float _acumSensor = 0.0f;
	private float _tiempoAtascado = 0.0f;
	private Vector3 _ultimaPosChequeo;

	private Vector3 _centroAzotea;
	private float _radioAzotea = 3.2f;
	private float _alturaAzotea = 0.0f;

	private Vector3 _destinoPatrulla;
	private float _tiempoNuevoDestino = 0.0f;
	private EnemigoIA _objetivoNpc;
	private bool _tieneVisionObjetivo = false;
	private bool _tieneVisionJugador = false;
	private float _timerApuntadoJugador = 0.0f;
	private float _cooldownDisparoJugador = 2.6f;
	private float _intensidadEmboscada = 1.0f;
	private StandardMaterial3D _matHazLaser;
	private Godot.Collections.Array<Rid> _exclSelf;

	private float _tiempoEcoSonar = 0.0f;
	private float _tiempoEcoSonarMax = 8.0f;

	private MeshInstance3D _flashBoca;
	private MeshInstance3D _barraHp;
	private MeshInstance3D _siluetaSonar;
	private StandardMaterial3D _matSiluetaSonar;
	private MeshInstance3D _glintMira;
	private MeshInstance3D _hazLaser;
	private Node3D _cuerpoVisual;
	private bool _esMovil = false;
	private int _tickMovilLod = 0;

	public void Inicializar(Vector3 pos, bool pesado, int oleada, Jugador jugador, GestorCombate combate, GestorDestruccion gestorDest, int bando = 0)
	{
		EsPesado = pesado;
		EsSniper = false;
		EdificioAzoteaId = -1;
		Bando = bando;
		_jugador = jugador;
		_combate = combate;
		_gestorDest = gestorDest;

		HpMax = pesado ? 120.0f : 70.0f;
		Hp = HpMax;
		_velocidad = pesado ? 2.9f : 3.8f;
		_danoBala = pesado ? 14.0f : 10.0f;
		_cooldownRafaga = (float)GD.RandRange(0.9, 2.0);
		_dirStrafe = GD.Randf() > 0.5f ? 1.0f : -1.0f;

		Name = $"NPC_Bando{(bando == 0 ? "Rojo" : "Azul")}_{(pesado ? "Pesado" : "Asalto")}";
		Position = pos;
		_ultimaPosChequeo = pos;
		_destinoPatrulla = combate.ObtenerPuntoCalleAleatorio(pos, 110.0f);
		_tiempoNuevoDestino = (float)GD.RandRange(7.0, 14.0);

		ConstruirVisualYColision(combate);
	}

	public bool EsHostilAr { get; private set; } = false;

	/// <summary>
	/// Configura el enemigo para combate AR en espacios interiores/exteriores reales:
	/// siempre encara y presiona en rango cercano (3.5-7.8m), sin perderse tras edificios invisibles.
	/// </summary>
	public void ConfigurarModoAr()
	{
		EsHostilAr = true;
		ModoEmboscadaMision = true;
		_intensidadEmboscada = 0.85f;
		_velocidad = EsPesado ? 2.6f : 3.3f;
		_danoBala = EsPesado ? 5.0f : 3.5f;
		HpMax = EsPesado ? 92.0f : 56.0f;
		Hp = HpMax;
		_cooldownRafaga = (float)GD.RandRange(0.45, 1.05);
		_cooldownDisparoJugador = (float)GD.RandRange(0.35, 0.90);
		_tiempoCambioStrafe = (float)GD.RandRange(0.85, 1.65);
		_tieneVisionJugador = true;
	}

	/// <summary>
	/// Activa modo combate intenso de emboscada contra el jugador (Misión 01 Fase 7):
	/// alerta instantánea, flanqueo táctico agresivo, ráfagas intensas con trazadoras visibles y cobertura real.
	/// </summary>
	public void ConfigurarModoEmboscadaIntensa(float intensidad = 1.0f)
	{
		ModoEmboscadaMision = true;
		_intensidadEmboscada = Mathf.Clamp(intensidad, 0.8f, 1.8f);
		_velocidad = EsPesado ? 4.4f : 5.4f;
		_danoBala = EsPesado ? 8.0f : 6.0f;
		HpMax = EsPesado ? 135.0f : 82.0f;
		Hp = HpMax;
		_cooldownRafaga = (float)GD.RandRange(0.25, 0.75);
		_cooldownDisparoJugador = (float)GD.RandRange(0.20, 0.65);
		_tiempoCambioStrafe = (float)GD.RandRange(0.9, 1.8);
	}

	public void InicializarSniperAzotea(Vector3 pos, int edificioId, float radioAzotea, int oleada, Jugador jugador, GestorCombate combate, GestorDestruccion gestorDest, int bando = 0)
	{
		EsPesado = false;
		EsSniper = true;
		EdificioAzoteaId = edificioId;
		Bando = bando;
		_jugador = jugador;
		_combate = combate;
		_gestorDest = gestorDest;

		HpMax = 65.0f;
		Hp = HpMax;
		_velocidad = 1.6f;
		_danoBala = 34.0f;
		_cooldownRafaga = (float)GD.RandRange(1.6, 3.0);
		_dirStrafe = GD.Randf() > 0.5f ? 1.0f : -1.0f;

		_centroAzotea = pos;
		_radioAzotea = Mathf.Clamp(radioAzotea, 1.5f, 8.5f);
		_alturaAzotea = pos.Y;

		Name = $"NPC_Sniper_Azotea_{edificioId}";
		Position = pos;
		_ultimaPosChequeo = pos;
		_destinoPatrulla = pos;
		_tiempoNuevoDestino = (float)GD.RandRange(4.0, 8.0);

		ConstruirVisualYColision(combate);
	}

	public void ActivarEcoSonar(float duracion = 8.5f)
	{
		if (Muerto) return;
		_tiempoEcoSonar = Mathf.Max(_tiempoEcoSonar, duracion);
		_tiempoEcoSonarMax = Mathf.Max(_tiempoEcoSonarMax, duracion);
		if (_siluetaSonar != null) _siluetaSonar.Visible = true;
	}

	public string ObtenerEtiquetaNivelAltura(float sueloBaseY)
	{
		if (EsSniper)
		{
			float rel = Mathf.Max(3.0f, GlobalPosition.Y - sueloBaseY);
			return $"AZOTEA (+{rel:F0}m)";
		}
		float diff = GlobalPosition.Y - sueloBaseY;
		if (diff >= 3.2f) return $"PISO ALTO (+{diff:F0}m)";
		return "PLANTA BAJA";
	}

	private void ConstruirVisualYColision(GestorCombate combate)
	{
		float esc = EsPesado ? 1.12f : 1.0f;
		_cuerpoVisual = new Node3D { Name = "Visual", Scale = Vector3.One * esc };
		AddChild(_cuerpoVisual);

		var box = combate.MallaCaja;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		bool gpuLigera = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		var sombraBody = gpuLigera ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;

		// Cuerpo completo fusionado en 1 solo ArrayMesh compartido por arquetipo (1 draw call en vez de 7!)
		_cuerpoVisual.AddChild(new MeshInstance3D
		{
			Name = "CuerpoBatch",
			Mesh = combate.ObtenerMallaCuerpoNpc(Bando, EsPesado, EsSniper),
			MaterialOverride = combate.MatCuerpoNpcBatch,
			CastShadow = sombraBody,
			VisibilityRangeEnd = _esMovil ? 175.0f : 0.0f
		});

		if (EsSniper)
		{
			// Destello óptico (scope glint) + láser táctico rojo visible a distancia
			_glintMira = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, RadialSegments = 6, Rings = 4 },
				Position = new Vector3(0.26f, 1.26f, -0.58f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.94f, 0.62f, 0.92f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
				}
			};
			_cuerpoVisual.AddChild(_glintMira);

			_matHazLaser = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.14f, 0.14f, 0.48f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			};
			_hazLaser = new MeshInstance3D
			{
				Mesh = box,
				Scale = new Vector3(0.018f, 0.018f, 55.0f),
				Position = new Vector3(0.26f, 1.18f, -28.2f),
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = _matHazLaser
			};
			_cuerpoVisual.AddChild(_hazLaser);
		}

		// Silueta holográfica "Rayos X" visible a través de paredes cuando lo alcanza el Pulso de Sonar
		Color colEco = EsSniper
			? new Color(1.0f, 0.32f, 0.85f, 0.62f)
			: (Bando == 0 ? new Color(1.0f, 0.24f, 0.20f, 0.56f) : new Color(0.22f, 0.86f, 1.0f, 0.54f));
		_matSiluetaSonar = new StandardMaterial3D
		{
			AlbedoColor = colEco,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			NoDepthTest = true,
			RenderPriority = 12,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_siluetaSonar = new MeshInstance3D
		{
			Name = "SiluetaRayosX_Sonar",
			Mesh = new CapsuleMesh { Radius = 0.40f, Height = 1.84f, RadialSegments = 8, Rings = 3 },
			Position = new Vector3(0, 0.94f, 0),
			Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = _matSiluetaSonar
		};
		_cuerpoVisual.AddChild(_siluetaSonar);

		_flashBoca = new MeshInstance3D
		{
			Mesh = box,
			Scale = new Vector3(0.16f, 0.16f, 0.16f),
			Position = new Vector3(0.26f, 1.12f, EsSniper ? -1.08f : -0.74f),
			Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = combate.MatFlashDisparo
		};
		_cuerpoVisual.AddChild(_flashBoca);

		// Mini barra de vida flotante (solo visible cuando ha recibido daño)
		_barraHp = new MeshInstance3D
		{
			Mesh = box,
			Scale = new Vector3(0.75f, 0.08f, 0.04f),
			Position = new Vector3(0, 2.02f, 0),
			Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = combate.MatBarraHp
		};
		_cuerpoVisual.AddChild(_barraHp);

		// Cápsula de colisión Jolt Physics
		AddChild(new CollisionShape3D
		{
			Position = new Vector3(0, 0.90f * esc, 0),
			Shape = new CapsuleShape3D { Radius = 0.38f * esc, Height = 1.80f * esc }
		});
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false, bool deJugador = true)
	{
		if (Muerto) return false;

		bool headshot = !esExplosion && (puntoImpacto.Y >= GlobalPosition.Y + (EsPesado ? 1.52f : 1.36f));
		float danoFinal = headshot ? dano * 2.0f : dano;
		Hp -= danoFinal;

		if (_barraHp != null && Hp > 0.0f)
		{
			_barraHp.Visible = true;
			float frac = Mathf.Clamp(Hp / HpMax, 0.05f, 1.0f);
			_barraHp.Scale = new Vector3(0.75f * frac, 0.08f, 0.04f);
		}

		if (impulso.LengthSquared() > 0.1f)
		{
			Velocity += impulso * (esExplosion ? 0.65f : 0.18f);
		}

		if (Hp <= 0.0f)
		{
			Morir(headshot, esExplosion, deJugador);
			return true;
		}
		return false;
	}

	private void Morir(bool headshot, bool porExplosion, bool porJugador)
	{
		if (Muerto) return;
		Muerto = true;
		_combate?.NotificarMuerteEnemigo(this, GlobalPosition, headshot, porExplosion, porJugador);
		QueueFree();
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Muerto || _combate == null) return;
		float dt = (float)delta;

		// En móvil: enemigos lejanos (> 52m) en el suelo ejecutan física/MoveAndSlide a mitad de frecuencia (15 Hz) -> ahorra ~40% Phys Jolt
		if (_esMovil && _jugador != null && IsInstanceValid(_jugador) && IsOnFloor() && _tiempoFlash <= 0.0f && _tiempoEcoSonar <= 0.0f)
		{
			if (GlobalPosition.DistanceSquaredTo(_jugador.GlobalPosition) > 52.0f * 52.0f)
			{
				_tickMovilLod++;
				if ((_tickMovilLod & 1) == 1) return;
				dt *= 2.0f;
			}
		}

		if (_tiempoFlash > 0.0f)
		{
			_tiempoFlash -= dt;
			if (_tiempoFlash <= 0.0f && _flashBoca != null) _flashBoca.Visible = false;
		}

		// Actualizar silueta Rayos X del Pulso de Sonar
		if (_tiempoEcoSonar > 0.0f)
		{
			_tiempoEcoSonar = Mathf.Max(0.0f, _tiempoEcoSonar - dt);
			if (_siluetaSonar != null && _matSiluetaSonar != null)
			{
				if (_tiempoEcoSonar <= 0.0f)
				{
					_siluetaSonar.Visible = false;
				}
				else
				{
					_siluetaSonar.Visible = true;
					float fade = Mathf.Clamp(_tiempoEcoSonar / 1.8f, 0.0f, 1.0f);
					float pulse = 0.78f + 0.22f * Mathf.Sin((float)Time.GetTicksMsec() * 0.012f);
					Color c = _matSiluetaSonar.AlbedoColor;
					c.A = (EsSniper ? 0.68f : 0.56f) * fade * pulse;
					_matSiluetaSonar.AlbedoColor = c;
				}
			}
		}

		// Efecto óptico del Sniper de Azotea (destello de mira pulsante + muerte si colapsa su edificio)
		if (EsSniper)
		{
			if (_glintMira != null)
			{
				float g = 0.65f + 0.55f * Mathf.Abs(Mathf.Sin((float)Time.GetTicksMsec() * 0.0045f + GetInstanceId() * 0.1f));
				_glintMira.Scale = Vector3.One * g;
			}
			if (GlobalPosition.Y < _alturaAzotea - 5.2f)
			{
				Morir(false, true, true);
				return;
			}
		}

		if (!_combate.CombateActivo && !ModoEmboscadaMision)
		{
			if (_hazLaser != null) _hazLaser.Visible = false;
			Vector3 vQuiet = Velocity;
			if (!IsOnFloor()) vQuiet.Y -= _gravedad * dt;
			vQuiet.X = Mathf.MoveToward(vQuiet.X, 0.0f, 12.0f * dt);
			vQuiet.Z = Mathf.MoveToward(vQuiet.Z, 0.0f, 12.0f * dt);
			Velocity = vQuiet;
			MoveAndSlide();
			return;
		}

		// MODO EMBOSCADA INTENSA (Fase 7 Misión 01): combate activo directo contra el jugador!
		if (ModoEmboscadaMision && !EsSniper && _jugador != null && IsInstanceValid(_jugador))
		{
			ProcesarModoEmboscadaIntensa(dt);
			return;
		}

		// Validar si el NPC rival actual sigue vivo y en rango
		if (_objetivoNpc != null && (!IsInstanceValid(_objetivoNpc) || _objetivoNpc.Muerto))
		{
			_objetivoNpc = null;
			_tieneVisionObjetivo = false;
		}

		// Sensores cada 0.48s en móvil / 0.28s en PC (bajo costo de CPU)
		float intervaloSensor = _esMovil ? 0.48f : 0.28f;
		_acumSensor += dt;
		if (_acumSensor >= intervaloSensor)
		{
			_acumSensor = 0.0f;

			// Buscar rival de otro bando (Snipers escanean hasta 165m desde azoteas; infantería 48m)
			float rangoVision = EsSniper ? 165.0f : 48.0f;
			_objetivoNpc = _combate.BuscarObjetivoNpcRival(this, rangoVision);
			_tieneVisionObjetivo = _objetivoNpc != null && ComprobarLineaVisionNpc(_objetivoNpc);
			if (EsSniper)
			{
				_tieneVisionJugador = ComprobarLineaVisionJugador();
			}

			if (!EsSniper)
			{
				Vector3 refDir = ObtenerDireccionObjetivo();
				ActualizarSensorObstaculos(refDir);

				// Si quedó atascado contra esquina o escombro, elegir otro rumbo aleatorio
				if (GlobalPosition.DistanceSquaredTo(_ultimaPosChequeo) < 0.06f)
				{
					_tiempoAtascado += 0.28f;
					if (_tiempoAtascado > 1.1f)
					{
						_dirStrafe = -_dirStrafe;
						_destinoPatrulla = _combate.ObtenerPuntoCalleAleatorio(GlobalPosition, 110.0f);
						if (IsOnFloor()) Velocity = new Vector3(Velocity.X, 4.8f, Velocity.Z);
						_tiempoAtascado = 0.0f;
					}
				}
				else
				{
					_tiempoAtascado = 0.0f;
				}
				_ultimaPosChequeo = GlobalPosition;
			}
		}

		// Lógica dedicada de patrulla segura en azotea para Snipers
		if (EsSniper)
		{
			_tiempoNuevoDestino -= dt;
			if (_tiempoNuevoDestino <= 0.0f)
			{
				float ang = (float)GD.RandRange(0.0, Mathf.Tau);
				float rad = (float)GD.RandRange(0.4, _radioAzotea * 0.72f);
				_destinoPatrulla = _centroAzotea + new Vector3(Mathf.Cos(ang) * rad, 0.0f, Mathf.Sin(ang) * rad);
				_tiempoNuevoDestino = (float)GD.RandRange(4.0, 8.5);
			}

			bool apuntandoAJugador = _tieneVisionJugador && _jugador != null && IsInstanceValid(_jugador) && !_jugador.EstaMuerto && !_jugador.EnModoDron && !_jugador.ModoSandbox && !_jugador.EnInspectorSandbox;

			Vector3 dirSniper = apuntandoAJugador
				? ((_jugador.GlobalPosition - GlobalPosition) with { Y = 0.0f }).Normalized()
				: ((_objetivoNpc != null && _tieneVisionObjetivo)
					? ObtenerDireccionObjetivo()
					: (_jugador != null ? ((_jugador.GlobalPosition - GlobalPosition) with { Y = 0.0f }).Normalized() : Vector3.Forward));
			if (dirSniper.LengthSquared() < 0.01f) dirSniper = Vector3.Forward;
			float yawS = Mathf.Atan2(-dirSniper.X, -dirSniper.Z);
			Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawS, dt * 4.8f), 0.0f);

			if (_cooldownDisparoJugador > 0.0f) _cooldownDisparoJugador -= dt;
			bool listoParaApuntarJug = apuntandoAJugador && _cooldownDisparoJugador <= 0.0f;
			if (listoParaApuntarJug)
			{
				_timerApuntadoJugador += dt;
			}
			else
			{
				_timerApuntadoJugador = Mathf.Max(0.0f, _timerApuntadoJugador - dt * 1.6f);
			}

			if (_hazLaser != null)
			{
				bool mostrarLaser = apuntandoAJugador || (_objetivoNpc != null && _tieneVisionObjetivo);
				_hazLaser.Visible = mostrarLaser;
				if (mostrarLaser)
				{
					float altJugLaser = _jugador != null ? ObtenerAlturaBlancoJugador() : 1.15f;
					Vector3 targetPos = apuntandoAJugador
						? _jugador.GlobalPosition + Vector3.Up * altJugLaser
						: _objetivoNpc.GlobalPosition + Vector3.Up * 1.2f;
					Vector3 oriLaser = _cuerpoVisual.GlobalPosition + GlobalTransform.Basis * new Vector3(0.26f, 1.18f, -0.52f);
					Vector3 dL = targetPos - oriLaser;
					float distL = Mathf.Clamp(dL.Length(), 4.0f, 165.0f);
					Vector3 midL = oriLaser + dL.Normalized() * (distL * 0.5f);
					Vector3 upRef = Mathf.Abs(dL.Normalized().Dot(Vector3.Up)) > 0.96f ? Vector3.Right : Vector3.Up;
					_hazLaser.LookAtFromPosition(midL, targetPos, upRef);
					// Aviso visual claro en el último tramo de apuntado antes del disparo
					bool alertaFinal = listoParaApuntarJug && _timerApuntadoJugador >= 1.85f;
					float grosor = alertaFinal ? 0.030f : 0.018f;
					_hazLaser.Scale = new Vector3(grosor, grosor, distL);
					if (_matHazLaser != null)
					{
						_matHazLaser.AlbedoColor = alertaFinal
							? new Color(1.0f, 0.08f, 0.05f, 0.88f)
							: new Color(1.0f, 0.14f, 0.14f, 0.48f);
					}
				}
			}

			Vector3 dPatS = _destinoPatrulla - GlobalPosition;
			dPatS.Y = 0.0f;
			Vector3 velS = Velocity;
			if (!IsOnFloor()) velS.Y -= _gravedad * dt;
			if (dPatS.Length() > 0.45f && !apuntandoAJugador && !(_objetivoNpc != null && _tieneVisionObjetivo))
			{
				Vector3 nPat = dPatS.Normalized();
				velS.X = Mathf.Lerp(velS.X, nPat.X * _velocidad, dt * 5.0f);
				velS.Z = Mathf.Lerp(velS.Z, nPat.Z * _velocidad, dt * 5.0f);
			}
			else
			{
				velS.X = Mathf.MoveToward(velS.X, 0.0f, dt * 8.0f);
				velS.Z = Mathf.MoveToward(velS.Z, 0.0f, dt * 8.0f);
			}
			// Mantener dentro del perímetro seguro de la azotea
			Vector3 offCentro = new Vector3(GlobalPosition.X - _centroAzotea.X, 0.0f, GlobalPosition.Z - _centroAzotea.Z);
			if (offCentro.Length() > _radioAzotea)
			{
				Vector3 regreso = -offCentro.Normalized() * _velocidad;
				velS.X = regreso.X;
				velS.Z = regreso.Z;
			}
			Velocity = velS;
			MoveAndSlide();

			// Disparo de francotirador contra el jugador (aviso láser ~2.5s -> disparo real con EXACTAMENTE 25% de eficacia!)
			if (listoParaApuntarJug && _timerApuntadoJugador >= 2.55f)
			{
				DispararSniperContraJugador();
				_timerApuntadoJugador = 0.0f;
				_cooldownDisparoJugador = (float)GD.RandRange(3.2, 4.8);
			}
			else if (!apuntandoAJugador && _objetivoNpc != null && _tieneVisionObjetivo)
			{
				ProcesarDisparoContraNpc(dt, GlobalPosition.DistanceTo(_objetivoNpc.GlobalPosition));
			}
			if (GlobalPosition.Y < -20.0f) QueueFree();
			return;
		}

		// Cambiar destino aleatorio de caminata periódicamente o al llegar
		_tiempoNuevoDestino -= dt;
		Vector3 deltaPat = _destinoPatrulla - GlobalPosition;
		deltaPat.Y = 0.0f;
		if (_tiempoNuevoDestino <= 0.0f || deltaPat.LengthSquared() < 16.0f)
		{
			_destinoPatrulla = _combate.ObtenerPuntoCalleAleatorio(GlobalPosition, 125.0f);
			_tiempoNuevoDestino = (float)GD.RandRange(8.0, 16.0);
		}

		_tiempoCambioStrafe -= dt;
		if (_tiempoCambioStrafe <= 0.0f)
		{
			_tiempoCambioStrafe = (float)GD.RandRange(1.6, 3.0);
			_dirStrafe = -_dirStrafe;
		}

		Vector3 dirHaciaObj = ObtenerDireccionObjetivo();
		float yawObj = Mathf.Atan2(-dirHaciaObj.X, -dirHaciaObj.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawObj, dt * 6.5f), 0.0f);

		Vector3 dirMov;
		float velObj = _velocidad;
		if (_objetivoNpc != null && _tieneVisionObjetivo)
		{
			float distRival = GlobalPosition.DistanceTo(_objetivoNpc.GlobalPosition);
			if (distRival < 20.0f)
			{
				Vector3 lateral = new Vector3(-dirHaciaObj.Z, 0.0f, dirHaciaObj.X) * _dirStrafe;
				dirMov = distRival < 9.0f ? (lateral - dirHaciaObj * 0.5f).Normalized() : lateral;
				velObj = _velocidad * 0.65f;
			}
			else
			{
				dirMov = dirHaciaObj.Rotated(Vector3.Up, _anguloDesvio);
			}
			ProcesarDisparoContraNpc(dt, distRival);
		}
		else
		{
			// Caminata tranquila al azar por las calles de La Coromoto
			_balasEnRafaga = 0;
			dirMov = dirHaciaObj.Rotated(Vector3.Up, _anguloDesvio);
			velObj = _velocidad * 0.72f;
		}

		Vector3 vel = Velocity;
		if (!IsOnFloor()) vel.Y -= _gravedad * dt;
		vel.X = Mathf.Lerp(vel.X, dirMov.X * velObj, dt * 5.5f);
		vel.Z = Mathf.Lerp(vel.Z, dirMov.Z * velObj, dt * 5.5f);
		Velocity = vel;
		MoveAndSlide();

		if (GlobalPosition.Y < -20.0f)
		{
			QueueFree();
		}
	}

	private Vector3 ObtenerDireccionObjetivo()
	{
		Vector3 target = (_objetivoNpc != null && IsInstanceValid(_objetivoNpc) && !_objetivoNpc.Muerto)
			? _objetivoNpc.GlobalPosition
			: _destinoPatrulla;
		Vector3 delta = target - GlobalPosition;
		delta.Y = 0.0f;
		return delta.LengthSquared() > 0.04f ? delta.Normalized() : Vector3.Forward;
	}

	private Godot.Collections.Array<Rid> ObtenerExclSelf()
	{
		return _exclSelf ?? (_exclSelf = new Godot.Collections.Array<Rid> { GetRid() });
	}

	private float ObtenerAlturaBlancoJugador()
	{
		if (_jugador == null || !IsInstanceValid(_jugador)) return 1.18f;
		if (_jugador.EnVehiculo) return 1.15f;
		// En postura Prone (cuerpo a tierra), la cápsula física mide 0.65m (centro 0.325m): un muro/parapeto de 0.92m cubre 100% al avatar!
		return _jugador.EnProne ? 0.32f : 1.18f;
	}

	private bool EsColliderDelJugador(object col)
	{
		if (col == null || _jugador == null || !IsInstanceValid(_jugador)) return false;
		return col == _jugador
			|| (col is VehiculoUrbano vu && vu == _jugador.VehiculoActual)
			|| (col is MotoUrbana mo && mo == _jugador.MotoActual)
			|| (col is TanqueT72 tq && tq == _jugador.TanqueActual)
			|| (col is MiniTanquePuma pm && pm == _jugador.MiniTanqueActual)
			|| (col is PickupTorretaM2 pk && pk == _jugador.PickupTorretaActual);
	}

	private bool ComprobarLineaVisionJugador()
	{
		if (_jugador == null || !IsInstanceValid(_jugador) || _jugador.EstaMuerto || _jugador.EnModoDron || _jugador.ModoSandbox || _jugador.EnInspectorSandbox || _jugador.EscondidoEnTanqueAgua || DialogoMemeUi.EstaAbiertoGlobal)
			return false;
		if (EsSniper && _jugador.EnModoAr) return false;
		float distSq = GlobalPosition.DistanceSquaredTo(_jugador.GlobalPosition);
		if (EsHostilAr)
		{
			return distSq <= 42.0f * 42.0f && distSq >= 0.8f;
		}
		float minDist = ModoEmboscadaMision ? 1.2f : 12.0f;
		float maxDist = ModoEmboscadaMision ? 120.0f : 170.0f;
		if (distSq > maxDist * maxDist || distSq < minDist * minDist) return false;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 origen = GlobalPosition + new Vector3(0, 1.48f, 0);
		float altBase = ObtenerAlturaBlancoJugador();
		Vector3 destino = _jugador.GlobalPosition + new Vector3(0, altBase, 0);
		if (_gestorDest != null && _gestorDest.SegmentoBloqueadoPorHumo(origen, destino)) return false;

		// Comprobar tanto centro como parte superior real según postura (Prone = 0.30m/0.46m, De pie = 1.18m/1.50m)
		float[] alturasTest = _jugador.EnProne ? new[] { 0.30f, 0.46f } : new[] { altBase, 1.50f };
		foreach (float h in alturasTest)
		{
			Vector3 dstH = _jugador.GlobalPosition + new Vector3(0.0f, h, 0.0f);
			var q = PhysicsRayQueryParameters3D.Create(origen, dstH);
			q.CollisionMask = 1;
			q.Exclude = ObtenerExclSelf();
			var hit = space.IntersectRay(q);
			if (hit.Count == 0) return true;
			if (EsColliderDelJugador(hit["collider"].Obj)) return true;
		}
		return false;
	}

	private void DispararSniperContraJugador()
	{
		if (_jugador == null || !IsInstanceValid(_jugador) || _jugador.EstaMuerto || DialogoMemeUi.EstaAbiertoGlobal) return;

		Vector3 origen = GlobalPosition + new Vector3(0, 1.38f, 0) + (-GlobalTransform.Basis.Z) * 0.55f;
		float altBlanco = ObtenerAlturaBlancoJugador();
		Vector3 blancoBase = _jugador.GlobalPosition + new Vector3(0, altBlanco, 0);
		float dist = origen.DistanceTo(blancoBase);

		if (_flashBoca != null)
		{
			_flashBoca.Visible = true;
			_tiempoFlash = 0.08f;
		}
		float escalaDist = Mathf.Clamp(1.0f - (dist / 190.0f), 0.25f, 1.0f);
		_gestorDest?.Audio?.ReproducirDisparoEnemigo(escalaDist);

		// Regla exacta: del 100% de los disparos de francotirador lanzados al jugador, SOLO el 25% son eficaces!
		bool intentoEficaz = GD.Randf() < 0.25f;
		var space = GetWorld3D().DirectSpaceState;

		if (intentoEficaz)
		{
			Vector3 dir = (blancoBase - origen).Normalized();
			var q = PhysicsRayQueryParameters3D.Create(origen, origen + dir * Mathf.Min(185.0f, dist + 6.0f));
			q.CollisionMask = 1;
			q.Exclude = ObtenerExclSelf();
			var hit = space.IntersectRay(q);
			Vector3 puntoFin = blancoBase;
			bool golpeoJugador = false;

			if (hit.Count > 0)
			{
				puntoFin = hit["position"].AsVector3();
				var col = hit["collider"].Obj;
				if (EsColliderDelJugador(col))
				{
					golpeoJugador = true;
				}
				else
				{
					// El muro, parapeto, árbol o edificio detuvo la bala de forma 100% física!
					golpeoJugador = false;
					_gestorDest?.CrearPuffVfx(puntoFin, Vector3.Up * 1.2f, 0.14f, 0.55f, 0.35f, new Color(0.95f, 0.85f, 0.55f, 0.85f), true);
				}
			}
			else
			{
				// Verificar que absolutamente ningún muro bloquea el segmento exacto hasta el cuerpo del jugador
				var qCheck = PhysicsRayQueryParameters3D.Create(origen, blancoBase);
				qCheck.CollisionMask = 1;
				qCheck.Exclude = ObtenerExclSelf();
				var hitCheck = space.IntersectRay(qCheck);
				if (hitCheck.Count == 0 || EsColliderDelJugador(hitCheck["collider"].Obj))
				{
					golpeoJugador = !_jugador.EnProne;
				}
				else
				{
					puntoFin = hitCheck["position"].AsVector3();
					golpeoJugador = false;
					_gestorDest?.CrearPuffVfx(puntoFin, Vector3.Up * 1.2f, 0.14f, 0.55f, 0.35f, new Color(0.95f, 0.85f, 0.55f, 0.85f), true);
				}
			}

			_combate?.CrearTrazadora(origen, puntoFin, esEnemiga: true);

			if (golpeoJugador)
			{
				if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null)
				{
					_jugador.VehiculoActual.RecibirDano(26.0f, puntoFin, dir * 4.0f, VehiculoUrbano.TipoDanoVehiculo.BalaPesada, _gestorDest);
					_combate?.MostrarAlerta("🎯 ¡IMPACTO DE FRANCOTIRADOR EN TU VEHÍCULO!", 2.2f);
				}
				else if (_jugador.EnMoto && _jugador.MotoActual != null)
				{
					_jugador.MotoActual.RecibirDano(26.0f, puntoFin, dir * 4.5f, MotoUrbana.TipoDanoMoto.BalaCalibreMedio, desdeRed: false, origenAtacante: origen);
					_jugador.RecibirDano(14.0f, origen);
					_combate?.MostrarAlerta("🎯 ¡FRANCOTIRADOR IMPACTÓ TU MOTO!", 2.2f);
				}
				else if (_jugador.EnTanque && _jugador.TanqueActual != null)
				{
					_jugador.TanqueActual.RecibirImpactoTactico(puntoFin, dir, TanqueT72.TipoImpactoAntitanque.BalaFusil, 1.0f, 24.0f, esPesado: true);
					_combate?.MostrarAlerta("🎯 ¡FRANCOTIRADOR IMPACTÓ TU TANQUE T-72!", 2.0f);
				}
				else
				{
					_jugador.RecibirDano(24.0f, origen);
					_combate?.MostrarAlerta("🎯 ¡IMPACTO DE FRANCOTIRADOR! (-24 HP)", 2.4f);
				}
				TelemetriaLive.Info("SNIPER", $"Disparo eficaz (25%) desde azotea Ed#{EdificioAzoteaId} a {dist:F0}m");
			}
			return;
		}

		// 75% restante: disparo fallido cercano (pasa silbando cerca con trazadora e impacto visible en suelo/muro!)
		Vector3 dirBase = (blancoBase - origen).Normalized();
		Vector3 lat = dirBase.Cross(Vector3.Up);
		if (lat.LengthSquared() < 0.01f) lat = Vector3.Right; else lat = lat.Normalized();
		float lado = GD.Randf() < 0.5f ? -1.0f : 1.0f;
		Vector3 desvio = lat * (lado * (float)GD.RandRange(1.25, 2.85)) + Vector3.Up * (float)GD.RandRange(-0.45, 1.35);
		Vector3 dirFallo = ((blancoBase + desvio) - origen).Normalized();

		var qMiss = PhysicsRayQueryParameters3D.Create(origen, origen + dirFallo * 185.0f);
		qMiss.CollisionMask = 1;
		qMiss.Exclude = ObtenerExclSelf();
		var hitMiss = space.IntersectRay(qMiss);
		Vector3 finMiss = hitMiss.Count > 0 ? hitMiss["position"].AsVector3() : (origen + dirFallo * Mathf.Min(180.0f, dist + 18.0f));
		_combate?.CrearTrazadora(origen, finMiss, esEnemiga: true);
		if (hitMiss.Count > 0)
		{
			_gestorDest?.CrearPuffVfx(finMiss, Vector3.Up * 1.1f, 0.12f, 0.48f, 0.30f, new Color(0.88f, 0.80f, 0.62f, 0.78f), false);
		}
	}

	private bool ComprobarLineaVisionNpc(EnemigoIA rival)
	{
		if (rival == null || !IsInstanceValid(rival) || rival.Muerto) return false;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 origen = GlobalPosition + new Vector3(0, 1.48f, 0);
		Vector3 destino = rival.GlobalPosition + new Vector3(0, 1.35f, 0);
		if (_gestorDest != null && _gestorDest.SegmentoBloqueadoPorHumo(origen, destino)) return false;
		var q = PhysicsRayQueryParameters3D.Create(origen, destino);
		q.Exclude = ObtenerExclSelf();
		var hit = space.IntersectRay(q);
		if (hit.Count == 0) return true;
		return hit["collider"].Obj == rival;
	}

	private void ActualizarSensorObstaculos(Vector3 dirFrente)
	{
		var space = GetWorld3D().DirectSpaceState;
		Vector3 origen = GlobalPosition + new Vector3(0, 0.85f, 0);
		var excl = ObtenerExclSelf();

		bool Bloqueado(Vector3 d, float dist)
		{
			var q = PhysicsRayQueryParameters3D.Create(origen, origen + d * dist);
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			return hit.Count > 0;
		}

		if (!Bloqueado(dirFrente, 3.0f))
		{
			_anguloDesvio = 0.0f;
			return;
		}

		Vector3 izq = dirFrente.Rotated(Vector3.Up, Mathf.DegToRad(48.0f));
		Vector3 der = dirFrente.Rotated(Vector3.Up, Mathf.DegToRad(-48.0f));
		bool blIzq = Bloqueado(izq, 3.2f);
		bool blDer = Bloqueado(der, 3.2f);

		if (!blIzq && blDer) _anguloDesvio = Mathf.DegToRad(58.0f);
		else if (!blDer && blIzq) _anguloDesvio = Mathf.DegToRad(-58.0f);
		else _anguloDesvio = Mathf.DegToRad(82.0f * _dirStrafe);
	}

	private void ProcesarDisparoContraNpc(float dt, float dist)
	{
		if (_balasEnRafaga > 0)
		{
			_cooldownEntreBalas -= dt;
			if (_cooldownEntreBalas <= 0.0f)
			{
				DispararUnaBalaContraNpc(dist);
				_balasEnRafaga--;
				_cooldownEntreBalas = 0.18f;
			}
			return;
		}

		_cooldownRafaga -= dt;
		if (_cooldownRafaga <= 0.0f)
		{
			_balasEnRafaga = EsSniper ? 1 : 3;
			_cooldownEntreBalas = 0.0f;
			_cooldownRafaga = EsSniper ? (float)GD.RandRange(2.4, 4.0) : (float)GD.RandRange(1.5, 2.8);
		}
	}

	private void ProcesarModoEmboscadaIntensa(float dt)
	{
		if (_jugador.EstaMuerto)
		{
			Velocity = new Vector3(0.0f, IsOnFloor() ? 0.0f : Velocity.Y - _gravedad * dt, 0.0f);
			MoveAndSlide();
			return;
		}

		float intervaloS = _esMovil ? 0.34f : 0.22f;
		_acumSensor += dt;
		if (_acumSensor >= intervaloS)
		{
			_acumSensor = 0.0f;
			_tieneVisionJugador = ComprobarLineaVisionJugador();
			Vector3 dJ = (_jugador.GlobalPosition - GlobalPosition) with { Y = 0.0f };
			if (dJ.LengthSquared() > 0.04f) ActualizarSensorObstaculos(dJ.Normalized());

			if (GlobalPosition.DistanceSquaredTo(_ultimaPosChequeo) < 0.05f)
			{
				_tiempoAtascado += intervaloS;
				if (_tiempoAtascado > 0.85f)
				{
					_dirStrafe = -_dirStrafe;
					if (IsOnFloor()) Velocity = new Vector3(Velocity.X, 5.2f, Velocity.Z);
					_tiempoAtascado = 0.0f;
				}
			}
			else _tiempoAtascado = 0.0f;
			_ultimaPosChequeo = GlobalPosition;
		}

		_tiempoCambioStrafe -= dt;
		if (_tiempoCambioStrafe <= 0.0f)
		{
			_tiempoCambioStrafe = (float)GD.RandRange(0.95, 2.05);
			_dirStrafe = -_dirStrafe;
		}

		Vector3 deltaJ = _jugador.GlobalPosition - GlobalPosition;
		float distJ = deltaJ.Length();
		Vector3 dirH = new Vector3(deltaJ.X, 0.0f, deltaJ.Z);
		dirH = dirH.LengthSquared() > 0.01f ? dirH.Normalized() : Vector3.Forward;

		// Girar rápido para encarar al jugador siempre
		float yawTarget = Mathf.Atan2(-dirH.X, -dirH.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawTarget, Mathf.Clamp(dt * 11.5f, 0.0f, 1.0f)), 0.0f);

		// Movimiento táctico agresivo: avanzar presionando si está lejos, flanquear / strafear veloz en rango de tiroteo
		Vector3 lat = new Vector3(-dirH.Z, 0.0f, dirH.X) * _dirStrafe;
		Vector3 dirMov;
		float velObj;
		float distMinCombate = EsHostilAr ? 3.5f : 8.5f;
		float distMaxCombate = EsHostilAr ? 7.8f : 26.0f;
		if (!_tieneVisionJugador || distJ > distMaxCombate)
		{
			// Avanzar rodeando obstáculos y buscando línea de tiro franca
			dirMov = (dirH * 0.84f + lat * 0.42f).Normalized().Rotated(Vector3.Up, EsHostilAr ? 0.0f : _anguloDesvio);
			velObj = _velocidad * 1.08f;
		}
		else if (distJ < distMinCombate)
		{
			// Mantener distancia táctica flanqueando hacia atrás/costado
			dirMov = (lat * 0.82f - dirH * 0.55f).Normalized().Rotated(Vector3.Up, EsHostilAr ? 0.0f : _anguloDesvio * 0.5f);
			velObj = _velocidad * 0.90f;
		}
		else
		{
			// Combate a media distancia: strafe ágil con ligera presión hacia adelante
			dirMov = (lat * 0.86f + dirH * 0.36f).Normalized().Rotated(Vector3.Up, EsHostilAr ? 0.0f : _anguloDesvio * 0.5f);
			velObj = _velocidad * 0.88f;
		}

		Vector3 vel = Velocity;
		if (!IsOnFloor()) vel.Y -= _gravedad * dt;
		vel.X = Mathf.Lerp(vel.X, dirMov.X * velObj, Mathf.Clamp(dt * 8.5f, 0.0f, 1.0f));
		vel.Z = Mathf.Lerp(vel.Z, dirMov.Z * velObj, Mathf.Clamp(dt * 8.5f, 0.0f, 1.0f));
		Velocity = vel;
		MoveAndSlide();

		// Ráfagas automáticas intensas contra el jugador con trazadoras visibles, fuego de supresión y cobertura física real
		if (_tieneVisionJugador && distJ <= 92.0f)
		{
			if (_balasEnRafaga > 0)
			{
				_cooldownEntreBalas -= dt;
				if (_cooldownEntreBalas <= 0.0f)
				{
					DispararBalaEmboscadaContraJugador(distJ);
					_balasEnRafaga--;
					_cooldownEntreBalas = EsPesado ? 0.11f : 0.135f;
				}
			}
			else
			{
				_cooldownRafaga -= dt;
				if (_cooldownRafaga <= 0.0f)
				{
					_balasEnRafaga = EsPesado ? GD.RandRange(5, 7) : GD.RandRange(3, 5);
					_cooldownEntreBalas = 0.0f;
					_cooldownRafaga = (float)GD.RandRange(0.55, 1.25) / _intensidadEmboscada;
				}
			}
		}
		else
		{
			_balasEnRafaga = 0;
		}

		if (GlobalPosition.Y < -20.0f) QueueFree();
	}

	private void DispararBalaEmboscadaContraJugador(float dist)
	{
		if (_jugador == null || !IsInstanceValid(_jugador) || _jugador.EstaMuerto) return;

		Vector3 origen = GlobalPosition + new Vector3(0.0f, 1.38f, 0.0f) + (-GlobalTransform.Basis.Z) * 0.58f;
		float altBlanco = ObtenerAlturaBlancoJugador();
		Vector3 blanco = _jugador.GlobalPosition + new Vector3(0.0f, altBlanco, 0.0f);

		if (_flashBoca != null)
		{
			_flashBoca.Visible = true;
			_tiempoFlash = 0.065f;
		}

		float volDist = Mathf.Clamp(1.0f - (dist / 95.0f), 0.20f, 0.88f);
		if (_balasEnRafaga % 2 == 1) _gestorDest?.Audio?.ReproducirDisparoEnemigo(volDist * 0.72f);

		// Precisión intensa y emocionante (~30-36% de impacto directo si estás expuesto, 65% ráfagas de supresión rozando alrededor)
		bool disparoPreciso = GD.Randf() < (EsPesado ? 0.36f : 0.30f);
		Vector3 dir = (blanco - origen).Normalized();
		float disp = disparoPreciso
			? Mathf.Lerp(0.012f, 0.032f, Mathf.Clamp(dist / 75.0f, 0.0f, 1.0f))
			: Mathf.Lerp(0.065f, 0.115f, Mathf.Clamp(dist / 75.0f, 0.0f, 1.0f));
		dir = (dir + new Vector3(
			(float)GD.RandRange(-disp, disp),
			(float)GD.RandRange(-disp * 0.55f, disp * 0.65f),
			(float)GD.RandRange(-disp, disp)
		)).Normalized();

		var space = GetWorld3D().DirectSpaceState;
		Vector3 fin = origen + dir * Mathf.Min(110.0f, dist + 14.0f);
		var q = PhysicsRayQueryParameters3D.Create(origen, fin);
		q.CollisionMask = 1;
		q.Exclude = ObtenerExclSelf();
		var hit = space.IntersectRay(q);

		Vector3 puntoFin = fin;
		bool golpeoJugador = false;
		if (hit.Count > 0)
		{
			puntoFin = hit["position"].AsVector3();
			if (EsColliderDelJugador(hit["collider"].Obj))
			{
				golpeoJugador = true;
			}
			else
			{
				// Muro/cobertura física bloqueó el impacto: chispas/polvo real en la pared!
				_gestorDest?.CrearPuffVfx(puntoFin, Vector3.Up * 1.0f, 0.11f, 0.42f, 0.26f, new Color(0.95f, 0.86f, 0.58f, 0.85f), true);
			}
		}

		_combate?.CrearTrazadora(origen, puntoFin, esEnemiga: true);

		if (golpeoJugador)
		{
			if (_jugador.EnMoto && _jugador.MotoActual != null)
			{
				_jugador.MotoActual.RecibirDano(_danoBala * 1.4f, puntoFin, dir * 2.5f, MotoUrbana.TipoDanoMoto.BalaCalibreMedio, desdeRed: false, origenAtacante: origen);
				_jugador.RecibirDano(_danoBala * 0.75f, origen);
			}
			else if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null)
			{
				_jugador.VehiculoActual.RecibirDano(_danoBala * 1.4f, puntoFin, dir * 2.2f, VehiculoUrbano.TipoDanoVehiculo.BalaPesada, _gestorDest);
			}
			else
			{
				_jugador.RecibirDano(_danoBala, origen);
			}
		}
	}

	private void DispararUnaBalaContraNpc(float dist)
	{
		if (_objetivoNpc == null || !IsInstanceValid(_objetivoNpc) || _objetivoNpc.Muerto) return;

		Vector3 origen = GlobalPosition + new Vector3(0, 1.35f, 0) + (-GlobalTransform.Basis.Z) * 0.55f;
		Vector3 objetivo = _objetivoNpc.GlobalPosition + new Vector3(0, 1.25f, 0);

		float disp = EsSniper
			? Mathf.Lerp(0.008f, 0.022f, Mathf.Clamp(dist / 130.0f, 0.0f, 1.0f))
			: Mathf.Lerp(0.03f, 0.07f, Mathf.Clamp(dist / 45.0f, 0.0f, 1.0f));
		Vector3 dir = (objetivo - origen).Normalized();
		dir += new Vector3(
			(float)GD.RandRange(-disp, disp),
			(float)GD.RandRange(-disp * 0.6f, disp * 0.6f),
			(float)GD.RandRange(-disp, disp)
		);
		dir = dir.Normalized();

		if (_flashBoca != null)
		{
			_flashBoca.Visible = true;
			_tiempoFlash = 0.055f;
		}

		// Sin sonido molesto de disparos NPC (solo se ven las trazadoras y combates en la calle)
		var space = GetWorld3D().DirectSpaceState;
		Vector3 fin = origen + dir * (EsSniper ? 160.0f : 60.0f);
		var q = PhysicsRayQueryParameters3D.Create(origen, fin);
		q.Exclude = ObtenerExclSelf();
		var hit = space.IntersectRay(q);

		Vector3 puntoFin = fin;
		if (hit.Count > 0)
		{
			puntoFin = hit["position"].AsVector3();
			// Solo dañan a otros NPCs (NUNCA al jugador)
			if (hit["collider"].Obj is EnemigoIA otroNpc && otroNpc != this && otroNpc.Bando != Bando)
			{
				otroNpc.RecibirDano(_danoBala, puntoFin, dir * 1.6f, esExplosion: false, deJugador: false);
			}
			else if (hit["collider"].Obj is PiezaEstructural pz)
			{
				pz.RecibirDano(4.0f, puntoFin, dir * 1.5f, _gestorDest, true);
			}
		}

		_combate?.CrearTrazadora(origen, puntoFin, esEnemiga: Bando == 0);
	}
}

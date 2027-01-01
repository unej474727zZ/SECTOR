using Godot;
using System;

public enum TipoCoroto
{
	MuebleMadera = 0,
	SofaYCama = 1,
	Televisor = 2,
	Electrodomestico = 3,
	Cocina = 4,
	BombonaGas = 5,
	CajaComercial = 6,
	ObjetoLiviano = 7,
	Botiquin = 8
}

public enum CategoriaPesoCoroto
{
	Liviano = 0,    // <= 2.5 kg -> 1 mano, cabe en mochila (4 slots / 8 kg máx.)
	Pesado = 1,     // 2.5 .. 25 kg -> solo agarre a 2 manos (prohibido en mochila)
	Inamovible = 2  // > 25 kg -> demasiado pesado para levantar, solo empujar
}

/// <summary>
/// "Coroto" (mueble, artefacto, bombona u objeto liviano) 100% reactivo con Pool Híbrido Jolt Physics:
/// - Arranca con Freeze = true (0 CPU en Jolt mientras está quieto).
/// - Soporta agarre directo en mano (1 mano liviano / 2 manos pesado), guardado en mochila (<= 2.5 kg)
///   y lanzamiento físico real con energía cinética E = ½ m v² contra vidrios, enemigos, civiles, muros y bombonas.
/// - Reacciones realistas diferenciadas: TV echa chispas, Bombona silba (0.4s) o explota al impacto/tiro en el aire.
/// </summary>
public partial class CorotoReactivo : RigidBody3D
{
	public int EdificioId { get; private set; }
	public int Piso { get; private set; }
	public TipoCoroto Tipo { get; private set; }
	public string NombreDisplay { get; private set; } = "Coroto";
	public string RutaGlb { get; private set; } = "";
	public int SubTipoLiviano { get; private set; } = -1;
	public float Hp { get; private set; } = 35.0f;
	public float HpMax { get; private set; } = 35.0f;
	public bool Danado { get; private set; } = false;
	public bool Destruido { get; private set; } = false;
	public bool CargadoPorJugador { get; private set; } = false;
	public bool EnVueloLanzado { get; private set; } = false;
	public Vector3 TamanoMetric => _tamanoMetric;

	public CategoriaPesoCoroto CategoriaPeso => Mass <= 2.55f
		? CategoriaPesoCoroto.Liviano
		: (Mass <= 25.0f ? CategoriaPesoCoroto.Pesado : CategoriaPesoCoroto.Inamovible);
	public bool EsCargable => !Destruido && CategoriaPeso != CategoriaPesoCoroto.Inamovible;
	public bool CabeEnMochila => !Destruido && CategoriaPeso == CategoriaPesoCoroto.Liviano;

	private bool _mechaGasActiva = false;
	private float _tiempoMechaGas = 0.0f;
	private float _acumChispa = 0.0f;
	private float _tiempoActivo = 0.0f;
	private bool _despierto = false;
	private Vector3 _tamanoMetric = Vector3.One;
	private GestorDestruccion _gestor;
	private CollisionShape3D _colShape;
	private PhysicsBody3D _lanzadorExcepcion;
	private float _timerExcepcionLanzador = 0.0f;
	private float _tiempoEnVuelo = 0.0f;
	private Vector3 _posPrevVuelo;
	private bool _impactoVueloProcesado = false;

	public void Inicializar(
		int edificioId,
		int piso,
		TipoCoroto tipo,
		string nombreDisplay,
		string rutaGlb,
		Vector3 posBase,
		float yawRad,
		Vector3 tamanoMetric,
		float masaKg,
		float hpMax,
		GestorDestruccion gestor,
		int subTipoLiviano = -1,
		Material matOverride = null)
	{
		BibliotecaInteriores.AsegurarInicializado();
		EdificioId = edificioId;
		Piso = piso;
		Tipo = tipo;
		NombreDisplay = nombreDisplay;
		RutaGlb = rutaGlb ?? "";
		SubTipoLiviano = subTipoLiviano;
		Hp = hpMax;
		HpMax = hpMax;
		_tamanoMetric = tamanoMetric;
		_gestor = gestor;

		Name = $"Coroto_{edificioId}_P{piso}_{tipo}";
		Mass = Mathf.Clamp(masaKg, 0.25f, 65.0f);
		LinearDamp = Mass <= 2.55f ? 0.14f : 0.32f;
		AngularDamp = 0.40f;
		Freeze = true; // 0 CPU Jolt mientras nadie lo toque
		FreezeMode = FreezeModeEnum.Static;

		// Centramos el RigidBody3D en la mitad de la altura del objeto para física realista al voltearse
		Vector3 posCentro = posBase + new Vector3(0.0f, tamanoMetric.Y * 0.5f, 0.0f);
		Transform = new Transform3D(Basis.FromEuler(new Vector3(0.0f, yawRad, 0.0f)), posCentro);

		Node3D visual = null;
		if (tipo == TipoCoroto.BombonaGas)
		{
			visual = BibliotecaInteriores.CrearVisualBombonaGas(esAmarilla: ((edificioId + piso) % 2 == 0));
		}
		else if ((tipo == TipoCoroto.ObjetoLiviano || tipo == TipoCoroto.Botiquin) && string.IsNullOrEmpty(rutaGlb))
		{
			int st = subTipoLiviano >= 0 ? subTipoLiviano : (tipo == TipoCoroto.Botiquin ? 4 : 0);
			visual = BibliotecaInteriores.CrearVisualObjetoLiviano(st, tamanoMetric);
		}
		else if (!string.IsNullOrEmpty(rutaGlb))
		{
			visual = BibliotecaInteriores.InstanciarNormalizado(rutaGlb, tamanoMetric, pivoteBisagraIzq: false, preservarProporcion: tipo == TipoCoroto.ObjetoLiviano);
		}

		if (visual != null)
		{
			visual.Position = new Vector3(0.0f, -tamanoMetric.Y * 0.5f, 0.0f);
			if (matOverride != null) AplicarMaterialRecursivoCoroto(visual, matOverride);
			AddChild(visual);
		}
		else
		{
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = tamanoMetric },
				MaterialOverride = matOverride ?? BibliotecaInteriores.MatMaderaPuertaFallback,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		_colShape = new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(Mathf.Max(0.10f, tamanoMetric.X), Mathf.Max(0.08f, tamanoMetric.Y), Mathf.Max(0.10f, tamanoMetric.Z)) }
		};
		AddChild(_colShape);
		BodyEntered += OnBodyEntered;

		// Dormir _PhysicsProcess hasta que sea golpeado, empujado, lanzado o encienda mecha de gas (0 CPU idle!)
		SetPhysicsProcess(false);
	}

	private static void AplicarMaterialRecursivoCoroto(Node nodo, Material mat)
	{
		if (nodo is MeshInstance3D mi) mi.MaterialOverride = mat;
		foreach (Node ch in nodo.GetChildren()) AplicarMaterialRecursivoCoroto(ch, mat);
	}

	public void TomarEnMano()
	{
		if (Destruido) return;
		CargadoPorJugador = true;
		EnVueloLanzado = false;
		_impactoVueloProcesado = false;
		Freeze = true;
		ContactMonitor = false;
		ContinuousCd = false;
		LinearVelocity = Vector3.Zero;
		AngularVelocity = Vector3.Zero;
		CollisionLayer = 0;
		CollisionMask = 0;
		if (_colShape != null) _colShape.Disabled = true;
		if (!_mechaGasActiva) SetPhysicsProcess(false);
	}

	public void LanzarFisicamente(Vector3 posSalida, Vector3 velInicial, Vector3 velAngular, PhysicsBody3D lanzador, GestorDestruccion gestor = null)
	{
		if (Destruido) return;
		if (gestor != null) _gestor = gestor;
		CargadoPorJugador = false;
		EnVueloLanzado = true;
		_impactoVueloProcesado = false;
		_tiempoEnVuelo = 0.0f;
		_tiempoActivo = 0.0f;
		_posPrevVuelo = posSalida;

		CollisionLayer = 1;
		CollisionMask = 1 | 4; // Choca con mundo, edificios, vidrios, vehículos y NPCs (capa 4)
		if (_colShape != null) _colShape.Disabled = false;
		if (lanzador != null && IsInstanceValid(lanzador))
		{
			AddCollisionExceptionWith(lanzador);
			_lanzadorExcepcion = lanzador;
			_timerExcepcionLanzador = 0.28f;
		}

		GlobalPosition = posSalida;
		Freeze = false;
		ContinuousCd = true;
		ContactMonitor = true;
		MaxContactsReported = 6;
		LinearVelocity = velInicial;
		AngularVelocity = velAngular;

		if (!_despierto)
		{
			_despierto = true;
			_gestor?.RegistrarCorotoEnPool(this);
		}
		SetPhysicsProcess(true);
	}

	public void SoltarSuave(Vector3 posCentro, float yawRad, PhysicsBody3D lanzador, GestorDestruccion gestor = null)
	{
		if (Destruido) return;
		if (gestor != null) _gestor = gestor;
		CargadoPorJugador = false;
		EnVueloLanzado = false;
		_impactoVueloProcesado = false;
		_tiempoActivo = 0.0f;

		CollisionLayer = 1;
		CollisionMask = 1;
		if (_colShape != null) _colShape.Disabled = false;
		if (lanzador != null && IsInstanceValid(lanzador))
		{
			AddCollisionExceptionWith(lanzador);
			_lanzadorExcepcion = lanzador;
			_timerExcepcionLanzador = 0.30f;
		}

		GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(0.0f, yawRad, 0.0f)), posCentro);
		Freeze = false;
		ContinuousCd = false;
		ContactMonitor = false;
		LinearVelocity = new Vector3(0.0f, -0.45f, 0.0f);
		AngularVelocity = Vector3.Zero;

		if (!_despierto)
		{
			_despierto = true;
			_gestor?.RegistrarCorotoEnPool(this);
		}
		SetPhysicsProcess(true);
	}

	public void DespertarYEmpujar(Vector3 impulso, Vector3 puntoWorld, GestorDestruccion gestor = null)
	{
		if (Destruido || CargadoPorJugador) return;
		if (gestor != null) _gestor = gestor;
		SetPhysicsProcess(true);

		if (!_despierto)
		{
			_despierto = true;
			Freeze = false;
			_tiempoActivo = 0.0f;
			_gestor?.RegistrarCorotoEnPool(this);
		}
		else if (Freeze)
		{
			Freeze = false;
			_tiempoActivo = 0.0f;
		}

		Vector3 offset = puntoWorld == Vector3.Zero ? Vector3.Zero : (puntoWorld - GlobalPosition);
		if (offset.LengthSquared() > 2.25f) offset = Vector3.Zero;
		ApplyImpulse(impulso, offset);
	}

	private bool ProcesarImpactoMelee(bool esCuchillo, bool esPalanca, Vector3 puntoImpacto, Vector3 direccion)
	{
		Vector3 dirNorm = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Forward;
		float empuje = 0.0f;

		switch (Tipo)
		{
			case TipoCoroto.BombonaGas:
				// Acero grueso de bombona: cuchillo o palanca solo la golpean/empujan sin perforar ni detonar gas
				_gestor?.CrearPuffVfx(puntoImpacto, -dirNorm * 1.4f + Vector3.Up * 0.8f, 0.10f, 0.34f, 0.18f, new Color(1.0f, 0.86f, 0.34f, 0.90f), true);
				empuje = esPalanca ? 6.2f : 2.6f;
				break;

			case TipoCoroto.Cocina:
				// Acero/esmalte de cocina: jamás detona gas por golpe frío; cuchillo solo raya, palanca abolla/desarma mecánicamente
				_gestor?.CrearPuffVfx(puntoImpacto, -dirNorm * 1.3f + Vector3.Up * 0.7f, 0.10f, 0.36f, 0.18f, new Color(1.0f, 0.84f, 0.32f, 0.88f), true);
				if (esCuchillo)
				{
					empuje = 1.4f;
				}
				else
				{
					empuje = 3.8f;
					Hp -= 11.0f;
				}
				break;

			case TipoCoroto.SofaYCama:
				if (esCuchillo)
				{
					// Un cuchillo solo rasga tapicería (deja marca de corte + pelusa), nunca hace estallar un sofá
					_gestor?.CrearPuffVfx(puntoImpacto, -dirNorm * 0.9f + Vector3.Up * 0.5f, 0.10f, 0.40f, 0.28f, new Color(0.76f, 0.72f, 0.66f, 0.55f), false);
					empuje = 0.9f;
				}
				else
				{
					empuje = 2.8f;
					Hp -= 15.0f;
				}
				break;

			case TipoCoroto.Televisor:
				_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
				_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.2f - dirNorm * 1.1f, 0.14f, 0.72f, 0.28f, new Color(0.55f, 0.88f, 1.0f, 0.94f), true);
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.2f, Vector3.Up * 1.1f, 0.18f, 0.85f, 0.65f, new Color(0.18f, 0.18f, 0.20f, 0.68f), false);
				Danado = true;
				empuje = esPalanca ? 3.2f : 1.4f;
				Hp -= esPalanca ? 22.0f : 8.5f;
				break;

			case TipoCoroto.Electrodomestico:
				_gestor?.CrearPuffVfx(puntoImpacto, -dirNorm * 1.4f + Vector3.Up * 0.7f, 0.10f, 0.38f, 0.20f, new Color(1.0f, 0.86f, 0.32f, 0.90f), true);
				if (esCuchillo)
				{
					empuje = 1.1f;
				}
				else
				{
					empuje = 2.4f;
					Hp -= Mass <= 25.0f ? 14.0f : 7.5f;
				}
				break;

			case TipoCoroto.ObjetoLiviano when SubTipoLiviano == 1:
				_gestor?.Audio?.ReproducirVidrioRoto(GlobalPosition);
				Hp = 0.0f;
				empuje = 3.0f;
				break;

			case TipoCoroto.MuebleMadera:
			case TipoCoroto.CajaComercial:
				// La madera SÍ se astilla y parte con cuchillo, espada/katana o palanca!
				empuje = esPalanca ? 5.2f : 3.2f;
				_gestor?.CrearPuffVfx(puntoImpacto, -dirNorm * 1.6f + Vector3.Up * 1.1f, 0.14f, 0.58f, 0.34f, new Color(0.74f, 0.54f, 0.30f, 0.88f), false);
				if (esCuchillo)
				{
					Hp -= (Tipo == TipoCoroto.CajaComercial ? 24.0f : 18.0f);
				}
				else
				{
					Hp -= 34.0f;
				}
				break;

			default:
				empuje = esPalanca ? 4.8f : 2.2f;
				Hp -= esPalanca ? 22.0f : 5.0f;
				break;
		}

		if (!CargadoPorJugador && empuje > 0.1f)
		{
			DespertarYEmpujar((dirNorm + Vector3.Up * 0.16f).Normalized() * empuje, puntoImpacto, _gestor);
		}

		if (Hp <= 0.0f)
		{
			DestruirCoroto(dirNorm);
			return true;
		}
		return false;
	}

	public bool RecibirFuego(float danoFuego, Vector3 puntoImpacto, Vector3 direccion, GestorDestruccion gestor)
	{
		if (Destruido) return false;
		_gestor = gestor ?? _gestor;
		Hp -= danoFuego;

		Vector3 dir = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Up;
		if (Tipo == TipoCoroto.BombonaGas || Tipo == TipoCoroto.Cocina)
		{
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.8f, 0.22f, 0.95f, 0.34f, new Color(1.0f, 0.56f, 0.12f, 0.95f), true);
			if (!_mechaGasActiva)
			{
				ActivarFugaValvula(Tipo == TipoCoroto.BombonaGas ? 0.40f : 0.70f);
			}
			else if (_tiempoMechaGas > 0.28f)
			{
				_tiempoMechaGas = 0.28f;
			}
			if (Hp <= 0.0f || (Tipo == TipoCoroto.BombonaGas && (Hp <= 14.0f || EnVueloLanzado)))
			{
				DetonarGas();
				return true;
			}
			return false;
		}

		_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.4f, 0.20f, 0.85f, 0.40f, new Color(1.0f, 0.42f, 0.08f, 0.88f), true);
		if (Hp <= 0.0f)
		{
			DestruirCoroto(dir);
			return true;
		}
		return false;
	}

	public bool RecibirImpacto(float dano, Vector3 puntoImpacto, Vector3 direccion, GestorDestruccion gestor, bool esExplosion = false, bool esGolpeMano = false, bool esCuchillo = false, bool esPalanca = false, bool esKatana = false)
	{
		if (Destruido) return false;
		_gestor = gestor ?? _gestor;
		// Un puño o patada humana NO perfora acero de bombona de gas ni cocina (solo las empuja físicamente)
		if (esGolpeMano && (Tipo == TipoCoroto.BombonaGas || Tipo == TipoCoroto.Cocina))
		{
			Vector3 dirMano = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Forward;
			if (!CargadoPorJugador)
			{
				float empujeMano = Tipo == TipoCoroto.BombonaGas ? 5.2f : 3.0f;
				DespertarYEmpujar((dirMano + Vector3.Up * 0.18f).Normalized() * empujeMano, puntoImpacto, _gestor);
			}
			return false;
		}
		if (esCuchillo || esPalanca)
		{
			return ProcesarImpactoMelee(esCuchillo, esPalanca, puntoImpacto, direccion);
		}
		// La espada / katana rebana madera, cajas y muebles con astillas visibles (corta muebles de madera en 1-2 tajos!)
		float danoReal = dano;
		if (esKatana && (Tipo == TipoCoroto.MuebleMadera || Tipo == TipoCoroto.CajaComercial || Tipo == TipoCoroto.SofaYCama))
		{
			danoReal = Mathf.Max(dano * 1.85f, 36.0f);
			Vector3 dirK = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Forward;
			_gestor?.CrearPuffVfx(puntoImpacto, -dirK * 2.2f + Vector3.Up * 1.4f, 0.16f, 0.72f, 0.38f, new Color(0.76f, 0.54f, 0.28f, 0.92f), false);
			_gestor?.CrearPuffVfx(puntoImpacto, dirK * 1.5f + Vector3.Up * 1.6f, 0.10f, 0.44f, 0.26f, new Color(0.32f, 1.0f, 0.62f, 0.85f), true);
		}
		Hp -= danoReal;

		// Si le disparan a una bombona de gas EN EL AIRE (lanzada), ¡detona al instante!
		if (Tipo == TipoCoroto.BombonaGas && EnVueloLanzado)
		{
			DetonarGas();
			return true;
		}

		Vector3 dir = direccion.LengthSquared() > 0.001f ? direccion.Normalized() : Vector3.Up;
		if (!CargadoPorJugador)
		{
			float factorImp = esExplosion ? Mathf.Clamp(dano * 0.35f, 12.0f, 95.0f) : Mathf.Clamp(dano * 0.25f, 3.5f, 22.0f);
			DespertarYEmpujar((dir + Vector3.Up * 0.32f).Normalized() * factorImp, puntoImpacto, _gestor);
		}

		if (Tipo == TipoCoroto.Televisor)
		{
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.4f + dir * -1.2f, 0.16f, 0.85f, 0.32f, new Color(0.55f, 0.88f, 1.0f, 0.95f), true);
			_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.2f, Vector3.Up * 1.2f, 0.22f, 1.1f, 0.85f, new Color(0.18f, 0.18f, 0.20f, 0.75f), false);
			Danado = true;
		}
		else if (Tipo == TipoCoroto.BombonaGas || Tipo == TipoCoroto.Cocina)
		{
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			if (Hp <= 0.0f && (esExplosion || Hp <= -16.0f))
			{
				DetonarGas();
				return true;
			}
			if (!_mechaGasActiva && (Hp <= 18.0f || Tipo == TipoCoroto.BombonaGas))
			{
				ActivarFugaValvula(Hp <= 0.0f ? 0.40f : (Tipo == TipoCoroto.BombonaGas ? 0.75f : 1.10f));
			}
			else if (_mechaGasActiva && Hp <= 0.0f && _tiempoMechaGas > 0.35f)
			{
				_tiempoMechaGas = 0.35f;
			}
			return false;
		}
		else if (Tipo == TipoCoroto.Electrodomestico)
		{
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			_gestor?.CrearPuffVfx(puntoImpacto, dir * -1.4f + Vector3.Up * 0.8f, 0.16f, 0.72f, 0.28f, new Color(0.70f, 0.90f, 1.0f, 0.92f), true);
		}
		else
		{
			_gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 0.9f, 0.18f, 0.72f, 0.42f, new Color(0.68f, 0.56f, 0.42f, 0.68f), false);
		}

		// TODOS los corotos se destruyen al agotar su HP tanto por balas como por explosiones
		if (Hp <= 0.0f)
		{
			DestruirCoroto(dir);
			return true;
		}
		return false;
	}

	private void ActivarFugaValvula(float duracionSeg)
	{
		if (Destruido) return;
		_mechaGasActiva = true;
		_tiempoMechaGas = Mathf.Min(_tiempoMechaGas > 0.0f ? _tiempoMechaGas : duracionSeg, duracionSeg);
		SetPhysicsProcess(true);
		_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.35f, Vector3.Up * 2.6f, 0.22f, 1.05f, 0.42f, new Color(1.0f, 0.65f, 0.15f, 0.95f), true);
	}

	private void OnBodyEntered(Node body)
	{
		if (!EnVueloLanzado || Destruido || CargadoPorJugador) return;
		if (body == null || body == _lanzadorExcepcion) return;

		Vector3 vel = LinearVelocity;
		float rapidez = vel.Length();
		if (rapidez < 3.0f) return;

		ProcesarImpactoCinetico(body, GlobalPosition, vel, rapidez);
	}

	private void ProcesarImpactoCinetico(Node objetivo, Vector3 punto, Vector3 vel, float rapidez)
	{
		if (Destruido || objetivo == null) return;

		// Energía cinética real: E = ½ m v² (Joules)
		float energiaJ = 0.5f * Mass * rapidez * rapidez;
		Vector3 dir = rapidez > 0.05f ? vel / rapidez : Vector3.Forward;

		// 1. Vidrios / ventanas: cualquier objeto con suficiente energía (>= 15 J) lo revienta con esquirlas
		if (objetivo is VidrioRompible vidrio && !vidrio.Roto && energiaJ >= 15.0f)
		{
			vidrio.Romper(punto, dir, _gestor);
			LinearVelocity = vel * 0.78f;
			return;
		}

		// 2. Enemigos / civiles / NPCs de Minas Grill: daño y derribo según masa × velocidad
		if (objetivo is EnemigoIA enemigo && !enemigo.Muerto)
		{
			bool headshot = punto.Y >= enemigo.GlobalPosition.Y + 1.28f;
			float dano = Mathf.Clamp(energiaJ * 0.16f, 14.0f, 165.0f) * (headshot ? 1.85f : 1.0f);
			_gestor?.Audio?.ReproducirImpacto();
			_gestor?.CrearPuffVfx(punto, -dir * 1.4f + Vector3.Up * 0.6f, 0.18f, 0.58f, 0.28f, new Color(0.95f, 0.20f, 0.15f, 0.85f), true);
			enemigo.RecibirDano(dano, punto, dir * Mathf.Clamp(Mass * rapidez * 0.35f, 5.0f, 22.0f), esExplosion: false);
			EvaluarReaccionProyectilTrasGolpe(rapidez, energiaJ, dir, golpeDuro: false);
			return;
		}
		if (objetivo is CivilPanico civil && !civil.Muerto)
		{
			float dano = Mathf.Clamp(energiaJ * 0.18f, 16.0f, 165.0f);
			_gestor?.Audio?.ReproducirImpacto();
			civil.RecibirDano(dano, punto, dir * Mathf.Clamp(Mass * rapidez * 0.35f, 5.0f, 22.0f), esExplosion: false, deJugador: true);
			EvaluarReaccionProyectilTrasGolpe(rapidez, energiaJ, dir, golpeDuro: false);
			return;
		}
		if (objetivo is MinasGrillNpc mgNpc && !mgNpc.Muerto)
		{
			float dano = Mathf.Clamp(energiaJ * 0.18f, 16.0f, 165.0f);
			_gestor?.Audio?.ReproducirImpacto();
			mgNpc.RecibirDano(dano, punto, dir * Mathf.Clamp(Mass * rapidez * 0.35f, 5.0f, 22.0f), esExplosion: false);
			EvaluarReaccionProyectilTrasGolpe(rapidez, energiaJ, dir, golpeDuro: false);
			return;
		}
		if (objetivo is NpcHitoInteractivo npcHito && !npcHito.Muerto)
		{
			float dano = Mathf.Clamp(energiaJ * 0.18f, 16.0f, 165.0f);
			_gestor?.Audio?.ReproducirImpacto();
			npcHito.RecibirDano(dano, punto, dir * Mathf.Clamp(Mass * rapidez * 0.35f, 5.0f, 22.0f), esExplosion: false);
			EvaluarReaccionProyectilTrasGolpe(rapidez, energiaJ, dir, golpeDuro: false);
			return;
		}

		// 3. Otros corotos (ej. lanzar una silla contra una bombona o TV!)
		if (objetivo is CorotoReactivo otro && otro != this && !otro.Destruido && energiaJ >= 35.0f)
		{
			otro.RecibirImpacto(Mathf.Clamp(energiaJ * 0.08f, 10.0f, 80.0f), punto, dir, _gestor);
		}

		// 4. Vehículos / Muros / Suelo
		bool esVehiculo = objetivo is VehiculoUrbano || objetivo is MotoUrbana || objetivo is TanqueT72 ||
						  (objetivo is Node nObj && nObj.HasMeta("is_carros_ambient"));
		if (esVehiculo && energiaJ >= 65.0f)
		{
			if (objetivo is VehiculoUrbano veh)
				veh.RecibirDano(Mathf.Clamp(energiaJ * 0.05f, 8.0f, 45.0f), punto, dir * 6.0f, VehiculoUrbano.TipoDanoVehiculo.Choque, _gestor);
			else if (objetivo is Node nC && nC.HasMeta("is_carros_ambient"))
				_gestor?.CrearPuffVfx(punto, Vector3.Up * 1.6f, 0.20f, 0.70f, 0.30f, new Color(1.0f, 0.72f, 0.25f, 0.90f), true);
		}

		EvaluarReaccionProyectilTrasGolpe(rapidez, energiaJ, dir, golpeDuro: true, esVehiculo: esVehiculo);
	}

	private void EvaluarReaccionProyectilTrasGolpe(float rapidez, float energiaJ, Vector3 dir, bool golpeDuro, bool esVehiculo = false)
	{
		if (Destruido || _impactoVueloProcesado) return;
		_impactoVueloProcesado = true;

		// Bombona de gas lanzada: si golpea con fuerza contra muro/vehículo/suelo -> válvula rompe (silbido 0.4s) o detonación directa!
		if (Tipo == TipoCoroto.BombonaGas)
		{
			if ((rapidez >= 9.0f && (golpeDuro || esVehiculo)) || energiaJ >= 820.0f)
			{
				DetonarGas();
				return;
			}
			if (rapidez >= 5.2f || energiaJ >= 240.0f)
			{
				ActivarFugaValvula(0.40f);
				return;
			}
		}

		// Botella de vidrio: se rompe en pedazos al impacto fuerte
		if (Tipo == TipoCoroto.ObjetoLiviano && SubTipoLiviano == 1 && rapidez >= 7.0f)
		{
			_gestor?.Audio?.ReproducirVidrioRoto(GlobalPosition);
			_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 1.1f, 0.20f, 0.80f, 0.32f, new Color(0.60f, 0.92f, 0.68f, 0.78f), false);
			Destruido = true;
			QueueFree();
			return;
		}

		if (energiaJ >= 45.0f)
		{
			_gestor?.Audio?.ReproducirImpacto();
			_gestor?.CrearPuffVfx(GlobalPosition, Vector3.Up * 0.8f - dir * 0.6f, 0.16f, 0.65f, 0.32f, new Color(0.74f, 0.66f, 0.56f, 0.72f), false);
		}

		if (Tipo == TipoCoroto.Televisor && energiaJ >= 120.0f)
		{
			RecibirImpacto(40.0f, GlobalPosition, dir, _gestor);
		}
	}

	private void DestruirCoroto(Vector3 dirImpacto)
	{
		if (Destruido) return;
		Destruido = true;

		Vector3 centro = GlobalPosition;
		if (Tipo == TipoCoroto.Electrodomestico || Tipo == TipoCoroto.Televisor)
		{
			_gestor?.Audio?.ReproducirChispaElectrica(GlobalPosition);
			_gestor?.CrearPuffVfx(centro, Vector3.Up * 1.8f, 0.35f, 1.65f, 0.35f, new Color(0.68f, 0.90f, 1.0f, 0.95f), true);
			_gestor?.CrearPuffVfx(centro + Vector3.Up * 0.25f, Vector3.Up * 1.6f, 0.48f, 2.15f, 0.95f, new Color(0.24f, 0.24f, 0.26f, 0.78f), false);
		}
		else
		{
			_gestor?.CrearPuffVfx(centro, Vector3.Up * 1.4f, 0.42f, 1.85f, 0.65f, new Color(0.72f, 0.60f, 0.44f, 0.75f), false);
		}

		_gestor?.SpawnEscombrosCoroto(centro, _tamanoMetric, Tipo, dirImpacto);
		QueueFree();
	}

	private void DetonarGas()
	{
		if (Destruido) return;
		Destruido = true;
		Vector3 pos = GlobalPosition + Vector3.Up * 0.30f;
		bool esBombona = Tipo == TipoCoroto.BombonaGas;
		float radio = esBombona ? 11.8f : 8.6f;
		float dano = esBombona ? 380.0f : 250.0f;
		float impulso = esBombona ? 26.0f : 19.0f;
		float danoEst = esBombona ? 1120.0f : 740.0f;
		QueueFree();
		_gestor?.DetonarExplosion(pos, radio, dano, impulso, GestorDestruccion.OrigenExplosion.BombonaGas, danoEstructuralMax: danoEst);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;

		if (_timerExcepcionLanzador > 0.0f)
		{
			_timerExcepcionLanzador -= dt;
			if (_timerExcepcionLanzador <= 0.0f && _lanzadorExcepcion != null && IsInstanceValid(_lanzadorExcepcion))
			{
				RemoveCollisionExceptionWith(_lanzadorExcepcion);
				_lanzadorExcepcion = null;
			}
		}

		if (_mechaGasActiva && !Destruido)
		{
			_tiempoMechaGas -= dt;
			_acumChispa += dt;
			if (_acumChispa >= 0.09f)
			{
				_acumChispa = 0.0f;
				_gestor?.CrearPuffVfx(
					GlobalPosition + Vector3.Up * 0.30f,
					new Vector3((float)GD.RandRange(-1.4, 1.4), 3.0f, (float)GD.RandRange(-1.4, 1.4)),
					0.18f, 0.85f, 0.30f,
					new Color(1.0f, 0.58f, 0.12f, 0.96f),
					true
				);
			}
			if (_tiempoMechaGas <= 0.0f)
			{
				DetonarGas();
				return;
			}
		}

		if (CargadoPorJugador) return;

		// Barrido raycast en vuelo rápido para detectar vidrios delgados y NPCs (capa 4) sin tunneling
		if (EnVueloLanzado && !Destruido)
		{
			_tiempoEnVuelo += dt;
			Vector3 posAhora = GlobalPosition;
			Vector3 vel = LinearVelocity;
			float rapidez = vel.Length();
			if (rapidez >= 4.2f && _posPrevVuelo.DistanceSquaredTo(posAhora) > 0.01f)
			{
				var spaceV = GetWorld3D()?.DirectSpaceState;
				if (spaceV != null)
				{
					var excl = new Godot.Collections.Array<Rid> { GetRid() };
					if (_lanzadorExcepcion != null && IsInstanceValid(_lanzadorExcepcion)) excl.Add(_lanzadorExcepcion.GetRid());
					var qV = PhysicsRayQueryParameters3D.Create(_posPrevVuelo, posAhora + vel.Normalized() * 0.25f);
					qV.CollisionMask = 1 | 4;
					qV.Exclude = excl;
					var hitV = spaceV.IntersectRay(qV);
					if (hitV.Count > 0 && hitV["collider"].Obj is Node colV && (colV is VidrioRompible || colV is EnemigoIA || colV is CivilPanico || colV is MinasGrillNpc || colV is NpcHitoInteractivo))
					{
						ProcesarImpactoCinetico(colV, hitV["position"].AsVector3(), vel, rapidez);
						if (Destruido) return;
					}
				}
			}
			_posPrevVuelo = posAhora;

			if ((_tiempoEnVuelo > 0.35f && rapidez < 2.2f) || _tiempoEnVuelo > 4.5f)
			{
				EnVueloLanzado = false;
				ContinuousCd = false;
				ContactMonitor = false;
				CollisionMask = 1;
			}
		}

		if (_despierto && !Freeze)
		{
			_tiempoActivo += dt;
			if (!EnVueloLanzado && _tiempoActivo > 3.5f && LinearVelocity.LengthSquared() < 0.05f && AngularVelocity.LengthSquared() < 0.08f)
			{
				// Verificar que realmente está apoyado sobre una superficie antes de dormir (nunca congelar flotando en el aire)
				float alcanceSuelo = Mathf.Max(_tamanoMetric.X, Mathf.Max(_tamanoMetric.Y, _tamanoMetric.Z)) * 0.55f + 0.35f;
				var space = GetWorld3D()?.DirectSpaceState;
				if (space != null)
				{
					var q = PhysicsRayQueryParameters3D.Create(GlobalPosition, GlobalPosition + Vector3.Down * alcanceSuelo);
					q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
					var hit = space.IntersectRay(q);
					if (hit.Count > 0)
					{
						Freeze = true;
						if (!_mechaGasActiva && _timerExcepcionLanzador <= 0.0f) SetPhysicsProcess(false);
					}
					else
					{
						_tiempoActivo = 2.0f;
						ApplyCentralImpulse(Vector3.Down * Mass * 0.8f);
					}
				}
				else
				{
					Freeze = true;
					if (!_mechaGasActiva && _timerExcepcionLanzador <= 0.0f) SetPhysicsProcess(false);
				}
			}
		}
		else if (!_mechaGasActiva && _timerExcepcionLanzador <= 0.0f)
		{
			SetPhysicsProcess(false);
		}
	}
}

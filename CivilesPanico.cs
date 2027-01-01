using Godot;
using System;

/// <summary>
/// Civiles urbanos reactivos en La Coromoto:
/// - Reaccionan ante cualquier explosión, incendio o robo de vehículo corriendo en pánico y gritando.
/// - Tienen capa física 4 (detectable por balas, explosiones, fuego y atropellos, sin trabar al jugador).
/// - Salud real, headshot letal, caída física al morir y autolimpieza para cuidar CPU/RAM.
/// </summary>
public partial class CivilPanico : CharacterBody3D
{
	public enum ModoComportamientoCivil
	{
		PanicoBrazosArriba = 0,
		GritandoHuyendo = 1,
		CaminandoCalmado = 2,
	}

	private static BoxMesh _mallaCaja;
	private static StandardMaterial3D[] _matsRopa;
	private static StandardMaterial3D[] _matsPantalon;
	private static StandardMaterial3D[] _matsPiel;
	private static StandardMaterial3D[] _matsPelo;
	private static StandardMaterial3D _matBoca;
	private static StandardMaterial3D _matBarraHpBg;
	private static StandardMaterial3D _matBarraHp;
	private static bool _recursosListos = false;

	public bool Muerto { get; private set; } = false;
	public float Hp { get; private set; } = 50.0f;
	public float HpMax { get; private set; } = 50.0f;
	public ModoComportamientoCivil Modo { get; private set; } = ModoComportamientoCivil.PanicoBrazosArriba;
	public float TiempoVivo { get; private set; } = 0.0f;

	private Node3D _cuerpo;
	private Node3D _cabezaPivote;
	private Node3D _brazoIzqPivote;
	private Node3D _brazoDerPivote;
	private Node3D _piernaIzqPivote;
	private Node3D _piernaDerPivote;
	private MeshInstance3D _barraHp;
	private MeshInstance3D _barraHpBg;

	private float _escalaAltura = 1.0f;
	private float _gravedad = 18.0f;
	private float _velocidadSprint = 6.4f;
	private Vector3 _dirActual = Vector3.Forward;
	private float _timerCambioRumbo = 1.4f;
	private float _faseAnim = 0.0f;
	private float _freqAnim = 14.5f;
	private float _vidaRestante = 36.0f;
	private float _timerCadaver = 6.0f;
	private float _timerAtascado = 0.0f;
	private Vector3 _ultimaPos = Vector3.Zero;
	private bool _eliminado = false;
	private Vector3 _rotCaidaObjetivo = Vector3.Zero;
	private Vector3 _impulsoMuerte = Vector3.Zero;
	private Mundo _mundo;

	private static void AsegurarRecursos()
	{
		if (_recursosListos) return;
		_recursosListos = true;

		_mallaCaja = new BoxMesh { Size = Vector3.One };

		Color[] ropaCols =
		{
			new Color(0.95f, 0.22f, 0.20f),
			new Color(0.98f, 0.80f, 0.14f),
			new Color(0.16f, 0.62f, 0.96f),
			new Color(0.96f, 0.96f, 0.98f),
			new Color(0.94f, 0.34f, 0.68f),
			new Color(0.20f, 0.78f, 0.38f),
			new Color(0.98f, 0.48f, 0.12f),
			new Color(0.56f, 0.30f, 0.88f),
			new Color(0.14f, 0.24f, 0.44f),
			new Color(0.18f, 0.82f, 0.82f),
		};
		_matsRopa = new StandardMaterial3D[ropaCols.Length];
		for (int i = 0; i < ropaCols.Length; i++)
			_matsRopa[i] = new StandardMaterial3D { AlbedoColor = ropaCols[i], Roughness = 0.84f };

		Color[] pantCols =
		{
			new Color(0.15f, 0.22f, 0.36f),
			new Color(0.11f, 0.12f, 0.14f),
			new Color(0.54f, 0.46f, 0.34f),
			new Color(0.26f, 0.30f, 0.34f),
			new Color(0.28f, 0.42f, 0.64f),
		};
		_matsPantalon = new StandardMaterial3D[pantCols.Length];
		for (int i = 0; i < pantCols.Length; i++)
			_matsPantalon[i] = new StandardMaterial3D { AlbedoColor = pantCols[i], Roughness = 0.88f };

		Color[] pielCols =
		{
			new Color(0.88f, 0.70f, 0.56f),
			new Color(0.76f, 0.56f, 0.41f),
			new Color(0.62f, 0.42f, 0.29f),
			new Color(0.45f, 0.29f, 0.20f),
			new Color(0.94f, 0.78f, 0.66f),
		};
		_matsPiel = new StandardMaterial3D[pielCols.Length];
		for (int i = 0; i < pielCols.Length; i++)
			_matsPiel[i] = new StandardMaterial3D { AlbedoColor = pielCols[i], Roughness = 0.75f };

		Color[] peloCols =
		{
			new Color(0.08f, 0.07f, 0.07f),
			new Color(0.26f, 0.16f, 0.10f),
			new Color(0.74f, 0.58f, 0.26f),
			new Color(0.74f, 0.74f, 0.76f),
			new Color(0.48f, 0.18f, 0.12f),
		};
		_matsPelo = new StandardMaterial3D[peloCols.Length];
		for (int i = 0; i < peloCols.Length; i++)
			_matsPelo[i] = new StandardMaterial3D { AlbedoColor = peloCols[i], Roughness = 0.90f };

		_matBoca = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.03f, 0.03f), Roughness = 0.95f };
		_matBarraHpBg = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.10f, 0.80f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matBarraHp = new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.28f, 0.20f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
	}

	public void Inicializar(
		Vector3 posSpawn,
		Vector3 epicentroExplosion,
		Mundo mundo,
		bool esMovil,
		ModoComportamientoCivil modo = ModoComportamientoCivil.PanicoBrazosArriba,
		float duracionSeg = -1.0f)
	{
		AsegurarRecursos();
		_mundo = mundo;
		Modo = modo;
		_gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
		if (_gravedad < 5.0f) _gravedad = 18.0f;

		int perfil = (int)(GD.Randi() % 5);
		float escalaAltura = perfil switch
		{
			0 => (float)GD.RandRange(0.76, 0.86),
			1 => (float)GD.RandRange(0.92, 0.99),
			2 => (float)GD.RandRange(1.01, 1.11),
			3 => (float)GD.RandRange(0.88, 0.96),
			_ => (float)GD.RandRange(0.95, 1.05),
		};
		_escalaAltura = escalaAltura;
		float anchoHombros = perfil == 2 ? 1.06f : (perfil == 0 ? 0.86f : 0.96f);

		HpMax = perfil == 2 ? 60.0f : (perfil == 0 ? 40.0f : 50.0f);
		Hp = HpMax;

		if (modo == ModoComportamientoCivil.CaminandoCalmado)
		{
			_velocidadSprint = (float)GD.RandRange(1.65, 2.25);
			_freqAnim = _velocidadSprint * 3.1f;
		}
		else
		{
			_velocidadSprint = perfil == 3
				? (float)GD.RandRange(4.8, 5.9)
				: (float)GD.RandRange(5.8, 7.9);
			_freqAnim = _velocidadSprint * 2.35f;
		}

		_faseAnim = (float)GD.RandRange(0.0, Mathf.Tau);
		_vidaRestante = duracionSeg > 1.0f ? duracionSeg : (float)GD.RandRange(28.0, 42.0);
		_timerCambioRumbo = (float)GD.RandRange(0.75, 1.85);

		Name = $"CivilPanico_{GD.Randi() % 100000}";
		if (mundo != null)
		{
			posSpawn = mundo.AjustarPuntoASuperficieExacta(posSpawn, 2.5f, 5.0f, 0.01f);
		}
		Position = posSpawn;
		Velocity = Vector3.Zero;
		_ultimaPos = posSpawn;

		Vector3 away = posSpawn - epicentroExplosion;
		away.Y = 0.0f;
		if (away.LengthSquared() < 0.25f)
		{
			float ang0 = (float)GD.RandRange(0.0, Mathf.Tau);
			away = new Vector3(Mathf.Cos(ang0), 0.0f, Mathf.Sin(ang0));
		}
		else
		{
			away = away.Normalized();
			float desv = (float)GD.RandRange(-1.05, 1.05);
			away = away.Rotated(Vector3.Up, desv).Normalized();
		}
		_dirActual = away;
		Rotation = new Vector3(0.0f, Mathf.Atan2(-_dirActual.X, -_dirActual.Z), 0.0f);

		ConstruirModeloArticulado(escalaAltura, anchoHombros, perfil, esMovil);

		// Capa 4 (bit 2): detectable por raycasts de armas, lanzallamas, motosierra, retícula Y colisión sólida con el jugador!
		CollisionLayer = 4;
		CollisionMask = 1 | 4;
		FloorMaxAngle = Mathf.DegToRad(52.0f);
		FloorSnapLength = 0.35f;

		AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.88f * escalaAltura, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.32f * escalaAltura, Height = 1.76f * escalaAltura }
		});
	}

	public void EstablecerDestinoCaminata(Vector3 dirHorizontal)
	{
		dirHorizontal.Y = 0.0f;
		if (dirHorizontal.LengthSquared() > 0.001f)
		{
			_dirActual = dirHorizontal.Normalized();
			_timerCambioRumbo = 4.0f;
		}
	}

	private void ConstruirModeloArticulado(float esc, float anchoH, int perfil, bool esMovil)
	{
		var sombra = esMovil ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
		var matRopa = _matsRopa[(int)(GD.Randi() % (uint)_matsRopa.Length)];
		var matPant = _matsPantalon[(int)(GD.Randi() % (uint)_matsPantalon.Length)];
		var matPiel = _matsPiel[(int)(GD.Randi() % (uint)_matsPiel.Length)];
		var matPelo = perfil == 3
			? _matsPelo[3]
			: _matsPelo[(int)(GD.Randi() % (uint)_matsPelo.Length)];

		_cuerpo = new Node3D { Name = "CuerpoArticulado", Scale = new Vector3(esc * anchoH, esc, esc) };
		AddChild(_cuerpo);

		_cuerpo.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 1.04f, 0.0f),
			Scale = new Vector3(0.42f, 0.58f, 0.24f),
			MaterialOverride = matRopa,
			CastShadow = sombra
		});

		_cabezaPivote = new Node3D { Position = new Vector3(0.0f, 1.38f, 0.0f) };
		_cuerpo.AddChild(_cabezaPivote);

		_cabezaPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 0.14f, 0.0f),
			Scale = new Vector3(0.24f, 0.26f, 0.24f),
			MaterialOverride = matPiel,
			CastShadow = sombra
		});
		bool peloLargo = perfil == 1 || (perfil == 3 && GD.Randf() < 0.5f);
		_cabezaPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, peloLargo ? 0.20f : 0.26f, peloLargo ? 0.04f : 0.01f),
			Scale = new Vector3(0.26f, peloLargo ? 0.20f : 0.08f, peloLargo ? 0.27f : 0.25f),
			MaterialOverride = matPelo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabezaPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 0.08f, -0.125f),
			Scale = new Vector3(0.08f, Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.02f : 0.07f, 0.02f),
			MaterialOverride = _matBoca,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		_brazoIzqPivote = new Node3D { Position = new Vector3(-0.26f, 1.28f, 0.0f) };
		_cuerpo.AddChild(_brazoIzqPivote);
		_brazoIzqPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(-0.03f, 0.16f, 0.0f),
			Scale = new Vector3(0.11f, 0.30f, 0.11f),
			MaterialOverride = matRopa,
			CastShadow = sombra
		});
		_brazoIzqPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(-0.05f, 0.44f, -0.02f),
			Scale = new Vector3(0.095f, 0.32f, 0.095f),
			MaterialOverride = matPiel,
			CastShadow = sombra
		});

		_brazoDerPivote = new Node3D { Position = new Vector3(0.26f, 1.28f, 0.0f) };
		_cuerpo.AddChild(_brazoDerPivote);
		_brazoDerPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.03f, 0.16f, 0.0f),
			Scale = new Vector3(0.11f, 0.30f, 0.11f),
			MaterialOverride = matRopa,
			CastShadow = sombra
		});
		_brazoDerPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.05f, 0.44f, -0.02f),
			Scale = new Vector3(0.095f, 0.32f, 0.095f),
			MaterialOverride = matPiel,
			CastShadow = sombra
		});

		_piernaIzqPivote = new Node3D { Position = new Vector3(-0.11f, 0.74f, 0.0f) };
		_cuerpo.AddChild(_piernaIzqPivote);
		_piernaIzqPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, -0.36f, 0.0f),
			Scale = new Vector3(0.15f, 0.72f, 0.16f),
			MaterialOverride = matPant,
			CastShadow = sombra
		});

		_piernaDerPivote = new Node3D { Position = new Vector3(0.11f, 0.74f, 0.0f) };
		_cuerpo.AddChild(_piernaDerPivote);
		_piernaDerPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, -0.36f, 0.0f),
			Scale = new Vector3(0.15f, 0.72f, 0.16f),
			MaterialOverride = matPant,
			CastShadow = sombra
		});

		// Barra mínima de HP (oculta hasta recibir daño)
		_barraHpBg = new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 1.88f, 0.0f),
			Scale = new Vector3(0.58f, 0.06f, 0.02f),
			MaterialOverride = _matBarraHpBg,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_cuerpo.AddChild(_barraHpBg);
		_barraHp = new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 1.88f, -0.012f),
			Scale = new Vector3(0.54f, 0.045f, 0.02f),
			MaterialOverride = _matBarraHp,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_cuerpo.AddChild(_barraHp);
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false, bool deJugador = true)
	{
		if (Muerto || _eliminado) return false;

		if (Modo == ModoComportamientoCivil.CaminandoCalmado)
		{
			Modo = ModoComportamientoCivil.GritandoHuyendo;
			_velocidadSprint = Mathf.Max(_velocidadSprint, (float)GD.RandRange(6.0, 7.8));
			_freqAnim = _velocidadSprint * 2.35f;
		}
		_mundo?.Gestor?.Audio?.ReproducirPanicoMultitud(0.92f, GlobalPosition);

		bool headshot = !esExplosion && (puntoImpacto.Y >= GlobalPosition.Y + 1.32f * _escalaAltura);
		float danoFinal = headshot ? dano * 2.6f : dano;
		Hp -= danoFinal;

		if (Hp > 0.0f)
		{
			if (_barraHpBg != null) _barraHpBg.Visible = true;
			if (_barraHp != null)
			{
				_barraHp.Visible = true;
				float frac = Mathf.Clamp(Hp / Mathf.Max(1.0f, HpMax), 0.05f, 1.0f);
				_barraHp.Scale = new Vector3(0.54f * frac, 0.045f, 0.02f);
			}
			if (impulso.LengthSquared() > 0.1f)
			{
				Velocity += impulso * (esExplosion ? 0.85f : 0.35f);
			}
			// Acelera en pánico hacia adelante/alejándose si le disparan
			Vector3 huir = (GlobalPosition - puntoImpacto);
			huir.Y = 0.0f;
			if (huir.LengthSquared() > 0.05f)
			{
				_dirActual = huir.Normalized().Rotated(Vector3.Up, (float)GD.RandRange(-0.45, 0.45));
				_velocidadSprint = Mathf.Clamp(_velocidadSprint + 1.1f, 5.2f, 8.8f);
			}
			return false;
		}

		Morir(impulso, esExplosion);
		return true;
	}

	private void Morir(Vector3 impulso, bool porExplosion)
	{
		if (Muerto) return;
		Muerto = true;
		CollisionLayer = 0; // Cadáver en el suelo no bloquea disparos siguientes
		_timerCadaver = 5.5f;
		if (_barraHpBg != null) _barraHpBg.Visible = false;
		if (_barraHp != null) _barraHp.Visible = false;

		_impulsoMuerte = impulso.LengthSquared() > 0.1f
			? impulso.LimitLength(porExplosion ? 18.0f : 9.0f)
			: (-_dirActual * 2.5f);
		Velocity = _impulsoMuerte * 0.45f + Vector3.Up * (porExplosion ? 4.2f : 1.8f);

		float signo = GD.Randf() > 0.5f ? 1.0f : -1.0f;
		_rotCaidaObjetivo = new Vector3(signo * Mathf.DegToRad(86.0f), 0.0f, (float)GD.RandRange(-0.22, 0.22));
		_mundo?.Gestor?.Audio?.ReproducirGolpeNpcSuelo(GlobalPosition, retrasoSeg: 0.18f);
	}

	public void ReaccionarAExplosion(Vector3 centro, float radio)
	{
		if (_eliminado || Muerto) return;
		Vector3 delta = GlobalPosition - centro;
		float dist = delta.Length();
		if (dist < Mathf.Max(3.8f, radio * 0.62f))
		{
			float falloff = Mathf.Clamp(1.0f - dist / Mathf.Max(4.0f, radio * 0.72f), 0.25f, 1.0f);
			Vector3 imp = (delta.LengthSquared() > 0.05f ? delta.Normalized() : Vector3.Up) * (14.0f * falloff) + Vector3.Up * 5.0f;
			RecibirDano(115.0f * falloff, centro, imp, esExplosion: true, deJugador: false);
			return;
		}
		if (dist < radio * 2.9f)
		{
			if (Modo == ModoComportamientoCivil.CaminandoCalmado)
			{
				Modo = GD.Randf() < 0.55f ? ModoComportamientoCivil.PanicoBrazosArriba : ModoComportamientoCivil.GritandoHuyendo;
			}
			_mundo?.Gestor?.Audio?.ReproducirPanicoMultitud(Mathf.Clamp(1.0f - dist / 90.0f, 0.25f, 1.0f), GlobalPosition);
			delta.Y = 0.0f;
			if (delta.LengthSquared() > 0.05f)
			{
				_dirActual = delta.Normalized().Rotated(Vector3.Up, (float)GD.RandRange(-0.55, 0.55));
				_velocidadSprint = Mathf.Clamp(_velocidadSprint + 1.2f, 5.8f, 8.6f);
				_freqAnim = _velocidadSprint * 2.35f;
				_timerCambioRumbo = (float)GD.RandRange(0.9, 1.8);
				if (IsOnFloor()) Velocity = new Vector3(Velocity.X, 3.6f, Velocity.Z);
			}
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_eliminado) return;
		float dt = (float)delta;
		TiempoVivo += dt;

		if (Muerto)
		{
			_timerCadaver -= dt;
			if (_timerCadaver <= 0.0f)
			{
				_eliminado = true;
				QueueFree();
				return;
			}

			Vector3 vm = Velocity;
			if (!IsOnFloor()) vm.Y -= _gravedad * dt;
			else
			{
				vm.Y = -0.35f;
				vm.X = Mathf.MoveToward(vm.X, 0.0f, 18.0f * dt);
				vm.Z = Mathf.MoveToward(vm.Z, 0.0f, 18.0f * dt);
			}
			Velocity = vm;
			MoveAndSlide();

			if (_cuerpo != null)
			{
				_cuerpo.Rotation = _cuerpo.Rotation.Lerp(_rotCaidaObjetivo, Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f));
				_cuerpo.Position = _cuerpo.Position.Lerp(new Vector3(0.0f, 0.14f, 0.0f), Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f));
			}
			// Relajar brazos y piernas al caer muerto
			if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = _brazoIzqPivote.Rotation.Lerp(new Vector3(1.55f, 0.0f, 0.35f), Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			if (_brazoDerPivote != null) _brazoDerPivote.Rotation = _brazoDerPivote.Rotation.Lerp(new Vector3(1.45f, 0.0f, -0.35f), Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			if (_piernaIzqPivote != null) _piernaIzqPivote.Rotation = _piernaIzqPivote.Rotation.Lerp(Vector3.Zero, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			if (_piernaDerPivote != null) _piernaDerPivote.Rotation = _piernaDerPivote.Rotation.Lerp(Vector3.Zero, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			return;
		}

		_vidaRestante -= dt;
		if (_vidaRestante <= 0.0f)
		{
			_eliminado = true;
			QueueFree();
			return;
		}

		if (Modo != ModoComportamientoCivil.CaminandoCalmado)
		{
			_timerCambioRumbo -= dt;
			if (_timerCambioRumbo <= 0.0f)
			{
				_timerCambioRumbo = (float)GD.RandRange(0.90, 2.35);
				float giro = (float)GD.RandRange(-2.05, 2.05);
				if (Mathf.Abs(giro) < 0.45f) giro = giro >= 0.0f ? 0.85f : -0.85f;
				_dirActual = _dirActual.Rotated(Vector3.Up, giro).Normalized();
				if (IsOnFloor() && GD.Randf() < 0.22f)
				{
					Velocity = new Vector3(Velocity.X, 3.2f, Velocity.Z);
				}
			}
		}

		Vector3 vel = Velocity;
		if (!IsOnFloor())
		{
			vel.Y -= _gravedad * dt;
		}
		else if (vel.Y < 0.0f)
		{
			vel.Y = -0.35f;
		}

		vel.X = Mathf.Lerp(vel.X, _dirActual.X * _velocidadSprint, Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f));
		vel.Z = Mathf.Lerp(vel.Z, _dirActual.Z * _velocidadSprint, Mathf.Clamp(dt * 9.5f, 0.0f, 1.0f));
		Velocity = vel;
		MoveAndSlide();

		if (IsOnFloor() && !Muerto && (vel.X * vel.X + vel.Z * vel.Z) > 0.25f)
		{
			_mundo?.Clima?.Nieve?.RegistrarPasoNieve(GetInstanceId(), GlobalPosition, _dirActual, esProne: false);
		}

		if (IsOnWall())
		{
			Vector3 wn = GetWallNormal();
			wn.Y = 0.0f;
			if (wn.LengthSquared() > 0.01f)
			{
				Vector3 rebote = _dirActual.Bounce(wn.Normalized());
				rebote.Y = 0.0f;
				_dirActual = (rebote.LengthSquared() > 0.05f ? rebote.Normalized() : wn.Normalized())
					.Rotated(Vector3.Up, (float)GD.RandRange(-0.55, 0.55)).Normalized();
			}
			else
			{
				_dirActual = _dirActual.Rotated(Vector3.Up, Mathf.Pi * 0.72f).Normalized();
			}
		}

		_timerAtascado += dt;
		if (_timerAtascado >= 0.65f)
		{
			_timerAtascado = 0.0f;
			if (Modo != ModoComportamientoCivil.CaminandoCalmado && GlobalPosition.DistanceSquaredTo(_ultimaPos) < 0.22f)
			{
				float ang = (float)GD.RandRange(0.0, Mathf.Tau);
				_dirActual = new Vector3(Mathf.Cos(ang), 0.0f, Mathf.Sin(ang));
				if (IsOnFloor()) Velocity = new Vector3(Velocity.X, 4.0f, Velocity.Z);
			}
			_ultimaPos = GlobalPosition;
		}

		if (_mundo != null && !_mundo.EstaDentroDeAberturaSuelo(GlobalPosition.X, GlobalPosition.Z, 1.2f) &&
			GlobalPosition.Y < _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z) - 3.5f)
		{
			float sy = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
			GlobalPosition = new Vector3(GlobalPosition.X, sy + 0.35f, GlobalPosition.Z);
		}
		else if (_mundo != null && GlobalPosition.Y < _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z) - 32.0f)
		{
			// Red de seguridad solo si cayera al vacío fuera del fondo del abismo
			float sy = _mundo.ObtenerAlturaSuelo(GlobalPosition.X, GlobalPosition.Z);
			GlobalPosition = new Vector3(GlobalPosition.X, sy - 10.5f, GlobalPosition.Z);
			Velocity = Vector3.Zero;
		}

		float yawDest = Mathf.Atan2(-_dirActual.X, -_dirActual.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawDest, Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f)), 0.0f);

		_faseAnim += dt * _freqAnim;
		float sLeg = Mathf.Sin(_faseAnim);
		float sArm1 = Mathf.Sin(_faseAnim * 1.18f);
		float sArm2 = Mathf.Sin(_faseAnim * 1.18f + 1.85f);

		if (_piernaIzqPivote != null) _piernaIzqPivote.Rotation = new Vector3(sLeg * (Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.52f : 0.92f), 0.0f, 0.0f);
		if (_piernaDerPivote != null) _piernaDerPivote.Rotation = new Vector3(-sLeg * (Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.52f : 0.92f), 0.0f, 0.0f);

		if (Modo == ModoComportamientoCivil.PanicoBrazosArriba)
		{
			// Brazos arriba agitándose en pánico (\o/)
			if (_brazoIzqPivote != null)
				_brazoIzqPivote.Rotation = new Vector3(0.18f + sArm1 * 0.34f, 0.0f, 0.28f + Mathf.Cos(_faseAnim * 0.95f) * 0.24f);
			if (_brazoDerPivote != null)
				_brazoDerPivote.Rotation = new Vector3(0.18f + sArm2 * 0.34f, 0.0f, -0.28f - Mathf.Cos(_faseAnim * 0.95f + 1.1f) * 0.24f);
		}
		else if (Modo == ModoComportamientoCivil.GritandoHuyendo)
		{
			// Brazos semi-doblados bombeando en carrera / llevándose mano a la cabeza alternando
			if (_brazoIzqPivote != null)
				_brazoIzqPivote.Rotation = new Vector3(Mathf.Pi + sLeg * 0.72f, 0.0f, 0.14f);
			if (_brazoDerPivote != null)
				_brazoDerPivote.Rotation = new Vector3(Mathf.Pi - sLeg * 0.72f, 0.0f, -0.14f);
		}
		else
		{
			// Caminata calmada (brazos abajo balanceándose suave)
			if (_brazoIzqPivote != null)
				_brazoIzqPivote.Rotation = new Vector3(Mathf.Pi + sLeg * 0.32f, 0.0f, 0.08f);
			if (_brazoDerPivote != null)
				_brazoDerPivote.Rotation = new Vector3(Mathf.Pi - sLeg * 0.32f, 0.0f, -0.08f);
		}

		if (_cabezaPivote != null)
		{
			float headShake = Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.14f : 0.58f;
			_cabezaPivote.Rotation = new Vector3(
				0.06f * Mathf.Sin(_faseAnim * 1.5f),
				Mathf.Sin(_faseAnim * 0.42f) * headShake,
				Mathf.Sin(_faseAnim * 0.84f) * (Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.03f : 0.12f)
			);
		}

		if (_cuerpo != null)
		{
			float bounce = Modo == ModoComportamientoCivil.CaminandoCalmado ? 0.04f : 0.11f;
			_cuerpo.Position = new Vector3(0.0f, Mathf.Abs(sLeg) * bounce, 0.0f);
			_cuerpo.Rotation = new Vector3(Modo == ModoComportamientoCivil.CaminandoCalmado ? -0.04f : -0.15f, 0.0f, sLeg * 0.06f);
		}
	}
}

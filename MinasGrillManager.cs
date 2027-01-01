using Godot;
using System;
using System.Collections.Generic;

public enum RolMinasGrill
{
	VigilanteNocturno = 0,
	PersonalChef = 1,
	PersonalAtencion = 2,
	Cliente = 3
}

public enum HorarioMinasGrill
{
	CerradoNocturno = 0,     // 00:00 - 07:59 -> 2 vigilantes nocturnos fijos
	PreparacionPersonal = 1, // 08:00 - 09:59 -> Personal llega desde 8:00 AM
	AbiertoPublico = 2       // 10:00 - 23:59 -> Abierto al público todos los días
}

public enum PerfilDemograficoNpc
{
	HombreAdulto = 0,
	MujerAdulta = 1,
	JovenHombre = 2,
	JovenMujer = 3,
	Nino = 4,
	Nina = 5,
	Abuelo = 6,
	Abuela = 7
}

/// <summary>
/// NPC articulado ligero para Minas Grill (Vigilante nocturno, Chef parrillero, Cajero, Mesonero con bandeja
/// y Clientes de todas las edades y géneros: niños, jóvenes, mujeres, hombres y adultos mayores).
/// Misma capa de colisión (4) y silueta que CivilPanico para responder a armas, explosiones, tanque y retícula.
/// </summary>
public partial class MinasGrillNpc : CharacterBody3D
{
	public enum EstadoNpc
	{
		Patrullando = 0,
		CaminandoADestino = 1,
		Trabajando = 2,
		EsperandoEnCaja = 3,
		SentadoComiendo = 4,
		Retirandose = 5,
		Panico = 6
	}

	public RolMinasGrill Rol { get; private set; }
	public EstadoNpc Estado { get; private set; }
	public PerfilDemograficoNpc Perfil { get; private set; }
	public string NombreRolHud { get; private set; } = "MINAS GRILL";
	public string ActividadActual { get; private set; } = "En servicio";
	public float Hp { get; private set; } = 75.0f;
	public float HpMax { get; private set; } = 75.0f;
	public bool Muerto { get; private set; } = false;
	public bool Eliminado { get; private set; } = false;
	public int MesaAsignadaIdx { get; set; } = -1;
	public int SillaAsignadaIdx { get; set; } = -1;

	private static BoxMesh _mallaCaja;
	private static StandardMaterial3D[] _matsPiel;
	private static StandardMaterial3D[] _matsPelo;
	private static StandardMaterial3D _matPeloCanoso;
	private static StandardMaterial3D[] _matsRopaCliente;
	private static StandardMaterial3D[] _matsRopaMujer;
	private static StandardMaterial3D[] _matsRopaNino;
	private static StandardMaterial3D[] _matsPantCliente;
	private static StandardMaterial3D _matVigilanteAzul;
	private static StandardMaterial3D _matVigilantePant;
	private static StandardMaterial3D _matVigilanteChaleco;
	private static StandardMaterial3D _matChefBlanco;
	private static StandardMaterial3D _matChefDelantal;
	private static StandardMaterial3D _matMesoneroVinotinto;
	private static StandardMaterial3D _matBandejaAcero;
	private static StandardMaterial3D _matPolloDorado;
	private static StandardMaterial3D _matZapato;
	private static StandardMaterial3D _matLinternaCuerpo;
	private static StandardMaterial3D _matHazLinterna;
	private static StandardMaterial3D _matBarraBg;
	private static StandardMaterial3D _matBarraHp;
	private static bool _recursosListos = false;

	private Mundo _mundo;
	private MinasGrillManager _manager;
	private float _escalaAltura = 1.0f;
	private float _velCam = 1.75f;
	private float _faseAnim = 0.0f;
	private float _timerEstado = 0.0f;
	private float _timerCadaver = 5.5f;
	private float _timerAtascado = 0.0f;
	private Vector3 _ultimaPosAvance;
	private Vector3 _destinoActual;
	private float _yawSentado = 0.0f;
	private bool _requiereInteriorHidratado = false;
	private bool _esMesoneroConBandeja = false;
	private int _subIndiceRol = 0;

	private Node3D _cuerpo;
	private Node3D _cabezaPivote;
	private Node3D _brazoIzqPivote;
	private Node3D _brazoDerPivote;
	private Node3D _piernaIzqPivote;
	private Node3D _piernaDerPivote;
	private MeshInstance3D _barraHpBg;
	private MeshInstance3D _barraHp;
	private Vector3 _rotCaidaObjetivo;

	private readonly Queue<(Vector3 Destino, EstadoNpc SiguienteEstado, float Duracion, string Etiqueta, bool RequiereInterior, float YawAlLlegar)> _colaTareas = new();
	private EstadoNpc _pendienteEstadoLlegada = EstadoNpc.Trabajando;
	private float _pendienteDuracionLlegada = 10.0f;
	private float _pendienteYawLlegada = float.NaN;

	private static void AsegurarRecursosCompartidos()
	{
		if (_recursosListos) return;
		_recursosListos = true;

		_mallaCaja = new BoxMesh { Size = Vector3.One };
		_matsPiel = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.72f, 0.58f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.74f, 0.54f, 0.40f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.37f, 0.25f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.24f, 0.16f), Roughness = 0.80f },
		};
		_matsPelo = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.07f, 0.07f), Roughness = 0.88f },
			new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.13f, 0.07f), Roughness = 0.85f },
			new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.25f, 0.14f), Roughness = 0.84f },
			new StandardMaterial3D { AlbedoColor = new Color(0.64f, 0.48f, 0.22f), Roughness = 0.82f },
		};
		_matPeloCanoso = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.85f, 0.87f), Roughness = 0.84f };
		_matsRopaCliente = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.44f, 0.82f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.42f, 0.16f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.62f, 0.40f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.82f, 0.28f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.26f, 0.34f), Roughness = 0.80f },
			new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.18f, 0.22f), Roughness = 0.80f },
		};
		_matsRopaMujer = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.28f, 0.52f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.26f, 0.76f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.68f, 0.68f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.94f, 0.56f, 0.24f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.22f, 0.28f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.88f, 0.78f), Roughness = 0.78f },
		};
		_matsRopaNino = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.74f, 0.96f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.98f, 0.78f, 0.18f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.84f, 0.36f), Roughness = 0.78f },
			new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.40f, 0.64f), Roughness = 0.78f },
		};
		_matsPantCliente = new[]
		{
			new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.22f, 0.38f), Roughness = 0.86f },
			new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Roughness = 0.86f },
			new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.36f, 0.27f), Roughness = 0.86f },
			new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.34f, 0.44f), Roughness = 0.86f },
		};
		_matVigilanteAzul = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.14f, 0.32f), Roughness = 0.72f };
		_matVigilantePant = new StandardMaterial3D { AlbedoColor = new Color(0.06f, 0.08f, 0.16f), Roughness = 0.84f };
		_matVigilanteChaleco = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.82f, 0.14f),
			EmissionEnabled = true,
			Emission = new Color(0.92f, 0.78f, 0.12f),
			EmissionEnergyMultiplier = 0.45f,
			Roughness = 0.55f
		};
		_matChefBlanco = new StandardMaterial3D { AlbedoColor = new Color(0.94f, 0.95f, 0.96f), Roughness = 0.76f };
		_matChefDelantal = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.20f), Roughness = 0.84f };
		_matMesoneroVinotinto = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.10f, 0.12f), Roughness = 0.76f };
		_matBandejaAcero = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.80f, 0.84f), Metallic = 0.72f, Roughness = 0.28f };
		_matPolloDorado = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.42f, 0.14f), Roughness = 0.65f };
		_matZapato = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.07f, 0.07f), Roughness = 0.88f };
		_matLinternaCuerpo = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.20f, 0.22f), Roughness = 0.4f, Metallic = 0.6f };
		_matHazLinterna = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.96f, 0.76f, 0.22f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};
		_matBarraBg = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.08f, 0.85f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matBarraHp = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.90f, 0.42f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
	}

	public void Inicializar(
		Mundo mundo,
		MinasGrillManager manager,
		RolMinasGrill rol,
		int subIndice,
		Vector3 posInicial,
		bool esMovil,
		PerfilDemograficoNpc? perfilForzado = null,
		bool esMesoneroSalon = false)
	{
		AsegurarRecursosCompartidos();
		_mundo = mundo;
		_manager = manager;
		Rol = rol;
		_subIndiceRol = subIndice;
		_esMesoneroConBandeja = rol == RolMinasGrill.PersonalAtencion && esMesoneroSalon;
		_faseAnim = (float)GD.RandRange(0.0, Mathf.Tau);

		if (perfilForzado.HasValue)
		{
			Perfil = perfilForzado.Value;
		}
		else if (rol == RolMinasGrill.Cliente)
		{
			Perfil = (PerfilDemograficoNpc)(Mathf.Abs((int)(GD.Randi() % 8)));
		}
		else
		{
			Perfil = (subIndice % 2 == 0) ? PerfilDemograficoNpc.HombreAdulto : PerfilDemograficoNpc.MujerAdulta;
		}

		_escalaAltura = Perfil switch
		{
			PerfilDemograficoNpc.Nino or PerfilDemograficoNpc.Nina => (float)GD.RandRange(0.66, 0.75),
			PerfilDemograficoNpc.JovenMujer => (float)GD.RandRange(0.90, 0.96),
			PerfilDemograficoNpc.MujerAdulta => (float)GD.RandRange(0.92, 0.98),
			PerfilDemograficoNpc.Abuela => (float)GD.RandRange(0.88, 0.94),
			PerfilDemograficoNpc.Abuelo => (float)GD.RandRange(0.93, 0.99),
			PerfilDemograficoNpc.JovenHombre => (float)GD.RandRange(0.95, 1.02),
			_ => (rol == RolMinasGrill.VigilanteNocturno) ? 1.03f : (float)GD.RandRange(0.97, 1.05)
		};

		if (rol == RolMinasGrill.VigilanteNocturno)
		{
			Hp = HpMax = 110.0f;
			NombreRolHud = $"VIGILANTE NOCTURNO #{subIndice + 1} · MINAS GRILL";
			ActividadActual = subIndice == 0 ? "Ronda interior" : "Ronda exterior";
		}
		else if (rol == RolMinasGrill.PersonalChef)
		{
			Hp = HpMax = 75.0f;
			NombreRolHud = subIndice == 0 ? "CHEF PARRILLERO · MINAS GRILL" : $"COCINERO #{subIndice + 1} · MINAS GRILL";
			ActividadActual = "Asando pollos en brasa";
		}
		else if (rol == RolMinasGrill.PersonalAtencion)
		{
			Hp = HpMax = 75.0f;
			NombreRolHud = _esMesoneroConBandeja
				? $"MESONERO #{subIndice + 1} · MINAS GRILL"
				: $"CAJERO / DESPACHO #{subIndice + 1} · MINAS GRILL";
			ActividadActual = _esMesoneroConBandeja ? "Sirviendo mesas" : "Atendiendo pedidos en barra";
		}
		else
		{
			Hp = HpMax = (Perfil == PerfilDemograficoNpc.Nino || Perfil == PerfilDemograficoNpc.Nina) ? 50.0f : 65.0f;
			string etqPerfil = Perfil switch
			{
				PerfilDemograficoNpc.Nino => "NIÑO CLIENTE",
				PerfilDemograficoNpc.Nina => "NIÑA CLIENTA",
				PerfilDemograficoNpc.JovenMujer => "JOVEN CLIENTA",
				PerfilDemograficoNpc.JovenHombre => "JOVEN CLIENTE",
				PerfilDemograficoNpc.MujerAdulta => "CLIENTA",
				PerfilDemograficoNpc.Abuelo => "ABUELO CLIENTE",
				PerfilDemograficoNpc.Abuela => "ABUELA CLIENTA",
				_ => "CLIENTE"
			};
			NombreRolHud = $"{etqPerfil} · MINAS GRILL";
			ActividadActual = "Disfrutando en Minas Grill";
		}

		Name = $"MinasGrill_{rol}_{subIndice}_{GD.Randi() % 10000}";
		GlobalPosition = posInicial;
		_ultimaPosAvance = posInicial;
		CollisionLayer = 4; // Detectable por balas, explosiones, retícula Y colisión sólida con el jugador!
		CollisionMask = 1 | 4;
		FloorMaxAngle = Mathf.DegToRad(52.0f);
		FloorSnapLength = 0.35f;

		ConstruirModelo(esMovil);
		AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.88f * _escalaAltura, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.30f * _escalaAltura, Height = 1.76f * _escalaAltura }
		});
	}

	public void PosicionarDirectoEnEstado(Vector3 pos, EstadoNpc estado, float duracion, string actividad, float yawRad)
	{
		GlobalPosition = pos;
		_ultimaPosAvance = pos;
		_destinoActual = pos;
		Estado = estado;
		_timerEstado = duracion;
		ActividadActual = actividad;
		_yawSentado = yawRad;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
	}

	private void ConstruirModelo(bool esMovil)
	{
		var sombra = esMovil ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
		int seed = Mathf.Abs((int)(GD.Randi() % 197));
		var matPiel = _matsPiel[seed % _matsPiel.Length];
		bool esFemenino = Perfil == PerfilDemograficoNpc.MujerAdulta || Perfil == PerfilDemograficoNpc.JovenMujer ||
						  Perfil == PerfilDemograficoNpc.Nina || Perfil == PerfilDemograficoNpc.Abuela;
		bool esMayor = Perfil == PerfilDemograficoNpc.Abuelo || Perfil == PerfilDemograficoNpc.Abuela;
		bool esNino = Perfil == PerfilDemograficoNpc.Nino || Perfil == PerfilDemograficoNpc.Nina;
		var matPelo = esMayor ? _matPeloCanoso : _matsPelo[seed % _matsPelo.Length];

		StandardMaterial3D matTop = Rol switch
		{
			RolMinasGrill.VigilanteNocturno => _matVigilanteAzul,
			RolMinasGrill.PersonalChef => _matChefBlanco,
			RolMinasGrill.PersonalAtencion => _matMesoneroVinotinto,
			_ => esNino
				? _matsRopaNino[seed % _matsRopaNino.Length]
				: (esFemenino ? _matsRopaMujer[seed % _matsRopaMujer.Length] : _matsRopaCliente[seed % _matsRopaCliente.Length])
		};
		StandardMaterial3D matPant = Rol switch
		{
			RolMinasGrill.VigilanteNocturno => _matVigilantePant,
			RolMinasGrill.PersonalChef => _matChefDelantal,
			RolMinasGrill.PersonalAtencion => _matChefDelantal,
			_ => _matsPantCliente[(seed + 1) % _matsPantCliente.Length]
		};

		float anchoTorso = esFemenino ? 0.37f : (esNino ? 0.38f : 0.43f);
		_cuerpo = new Node3D { Name = "CuerpoArticulado", Scale = new Vector3(_escalaAltura, _escalaAltura, _escalaAltura) };
		AddChild(_cuerpo);

		// Torso
		_cuerpo.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 1.04f, 0.0f),
			Scale = new Vector3(anchoTorso, 0.58f, 0.23f),
			MaterialOverride = matTop,
			CastShadow = sombra
		});

		// Falda/vestido para parte de las mujeres y niñas clientas
		if (Rol == RolMinasGrill.Cliente && esFemenino && (seed % 2 == 0))
		{
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 0.69f, 0.0f),
				Scale = new Vector3(0.41f, 0.34f, 0.27f),
				MaterialOverride = matTop,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// Detalles de uniforme por rol
		if (Rol == RolMinasGrill.VigilanteNocturno)
		{
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 1.06f, 0.0f),
				Scale = new Vector3(0.44f, 0.10f, 0.255f),
				MaterialOverride = _matVigilanteChaleco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		else if (Rol == RolMinasGrill.PersonalChef || Rol == RolMinasGrill.PersonalAtencion)
		{
			_cuerpo.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 0.88f, -0.125f),
				Scale = new Vector3(0.34f, 0.48f, 0.03f),
				MaterialOverride = _matChefDelantal,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// Cabeza + peinado según género/edad o gorra/gorro de chef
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
		_cabezaPivote.AddChild(new MeshInstance3D
		{
			Mesh = _mallaCaja,
			Position = new Vector3(0.0f, 0.26f, 0.01f),
			Scale = new Vector3(0.26f, 0.08f, 0.25f),
			MaterialOverride = matPelo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		if (esFemenino && Rol != RolMinasGrill.PersonalChef)
		{
			// Melena larga / coleta trasera femenina
			_cabezaPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 0.11f, 0.12f),
				Scale = new Vector3(0.27f, 0.30f, 0.08f),
				MaterialOverride = matPelo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		if (Rol == RolMinasGrill.VigilanteNocturno)
		{
			_cabezaPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 0.30f, -0.02f),
				Scale = new Vector3(0.26f, 0.07f, 0.31f),
				MaterialOverride = _matVigilanteAzul,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		else if (Rol == RolMinasGrill.PersonalChef)
		{
			_cabezaPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.0f, 0.38f, 0.0f),
				Scale = new Vector3(0.23f, 0.20f, 0.23f),
				MaterialOverride = _matChefBlanco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// Brazos
		float xHombro = anchoTorso * 0.5f + 0.05f;
		_brazoIzqPivote = new Node3D { Position = new Vector3(-xHombro, 1.28f, 0.0f) };
		_cuerpo.AddChild(_brazoIzqPivote);
		_brazoIzqPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(-0.02f, -0.15f, 0.0f), Scale = new Vector3(0.105f, 0.28f, 0.105f), MaterialOverride = matTop, CastShadow = sombra });
		_brazoIzqPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(-0.02f, -0.40f, 0.0f), Scale = new Vector3(0.09f, 0.26f, 0.09f), MaterialOverride = matPiel, CastShadow = sombra });

		_brazoDerPivote = new Node3D { Position = new Vector3(xHombro, 1.28f, 0.0f) };
		_cuerpo.AddChild(_brazoDerPivote);
		_brazoDerPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.02f, -0.15f, 0.0f), Scale = new Vector3(0.105f, 0.28f, 0.105f), MaterialOverride = matTop, CastShadow = sombra });
		_brazoDerPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.02f, -0.40f, 0.0f), Scale = new Vector3(0.09f, 0.26f, 0.09f), MaterialOverride = matPiel, CastShadow = sombra });

		if (_esMesoneroConBandeja)
		{
			// Bandeja metálica de mesonero con pollo en brasa y bebidas!
			_brazoDerPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(-0.06f, -0.48f, -0.14f),
				Scale = new Vector3(0.36f, 0.025f, 0.28f),
				MaterialOverride = _matBandejaAcero,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			_brazoDerPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(-0.06f, -0.43f, -0.14f),
				Scale = new Vector3(0.16f, 0.09f, 0.14f),
				MaterialOverride = _matPolloDorado,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		else if (Rol == RolMinasGrill.VigilanteNocturno)
		{
			_brazoDerPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.02f, -0.52f, -0.09f),
				Scale = new Vector3(0.06f, 0.06f, 0.20f),
				MaterialOverride = _matLinternaCuerpo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			_brazoDerPivote.AddChild(new MeshInstance3D
			{
				Mesh = _mallaCaja,
				Position = new Vector3(0.02f, -0.52f, -0.88f),
				Scale = new Vector3(0.26f, 0.26f, 1.35f),
				MaterialOverride = _matHazLinterna,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// Piernas
		_piernaIzqPivote = new Node3D { Position = new Vector3(-0.105f, 0.74f, 0.0f) };
		_cuerpo.AddChild(_piernaIzqPivote);
		_piernaIzqPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, -0.34f, 0.0f), Scale = new Vector3(0.14f, 0.64f, 0.15f), MaterialOverride = matPant, CastShadow = sombra });
		_piernaIzqPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, -0.68f, -0.03f), Scale = new Vector3(0.15f, 0.08f, 0.23f), MaterialOverride = _matZapato, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_piernaDerPivote = new Node3D { Position = new Vector3(0.105f, 0.74f, 0.0f) };
		_cuerpo.AddChild(_piernaDerPivote);
		_piernaDerPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, -0.34f, 0.0f), Scale = new Vector3(0.14f, 0.64f, 0.15f), MaterialOverride = matPant, CastShadow = sombra });
		_piernaDerPivote.AddChild(new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, -0.68f, -0.03f), Scale = new Vector3(0.15f, 0.08f, 0.23f), MaterialOverride = _matZapato, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Barra HP oculta hasta daño
		_barraHpBg = new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, 1.88f, 0.0f), Scale = new Vector3(0.56f, 0.06f, 0.02f), MaterialOverride = _matBarraBg, Visible = false };
		_barraHp = new MeshInstance3D { Mesh = _mallaCaja, Position = new Vector3(0.0f, 1.88f, -0.012f), Scale = new Vector3(0.54f, 0.045f, 0.02f), MaterialOverride = _matBarraHp, Visible = false };
		_cuerpo.AddChild(_barraHpBg);
		_cuerpo.AddChild(_barraHp);
	}

	public void LimpiarTareas() => _colaTareas.Clear();

	public void EncolarTarea(Vector3 destino, EstadoNpc estadoAlLlegar, float duracionSeg, string etiqueta, bool requiereInterior = false, float yawAlLlegar = float.NaN)
	{
		_colaTareas.Enqueue((destino, estadoAlLlegar, duracionSeg, etiqueta, requiereInterior, yawAlLlegar));
		if (Estado != EstadoNpc.CaminandoADestino && Estado != EstadoNpc.Panico && _colaTareas.Count == 1)
		{
			IniciarSiguienteTarea();
		}
	}

	public void IniciarRetirada(Vector3 destinoExterior, string etiqueta = "Terminando turno")
	{
		if (Estado == EstadoNpc.Retirandose || Muerto || Eliminado) return;
		_colaTareas.Clear();
		Estado = EstadoNpc.Retirandose;
		_destinoActual = destinoExterior;
		_requiereInteriorHidratado = false;
		ActividadActual = etiqueta;
		_timerEstado = 18.0f;
	}

	private void IniciarSiguienteTarea()
	{
		if (_colaTareas.Count == 0) return;
		var t = _colaTareas.Dequeue();
		_destinoActual = t.Destino;
		_requiereInteriorHidratado = t.RequiereInterior;
		Estado = EstadoNpc.CaminandoADestino;
		ActividadActual = t.Etiqueta;
		_timerEstado = 0.0f;
		_timerAtascado = 0.0f;
		_ultimaPosAvance = GlobalPosition;
		_pendienteEstadoLlegada = t.SiguienteEstado;
		_pendienteDuracionLlegada = t.Duracion;
		_pendienteYawLlegada = t.YawAlLlegar;
	}

	public bool EstaLibreParaNuevaRutina => !Muerto && !Eliminado && Estado != EstadoNpc.Panico && Estado != EstadoNpc.Retirandose && _colaTareas.Count == 0 && _timerEstado <= 0.0f;

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false)
	{
		if (Muerto || Eliminado) return false;
		bool headshot = !esExplosion && (puntoImpacto.Y >= GlobalPosition.Y + 1.32f * _escalaAltura);
		Hp -= headshot ? dano * 2.5f : dano;

		if (Hp > 0.0f)
		{
			if (_barraHpBg != null) _barraHpBg.Visible = true;
			if (_barraHp != null)
			{
				_barraHp.Visible = true;
				float frac = Mathf.Clamp(Hp / Mathf.Max(1.0f, HpMax), 0.05f, 1.0f);
				_barraHp.Scale = new Vector3(0.54f * frac, 0.045f, 0.02f);
			}
			EntrarEnPanico(puntoImpacto);
			return false;
		}

		Morir(impulso, esExplosion);
		return true;
	}

	public void EntrarEnPanico(Vector3 origenPeligro)
	{
		if (Muerto || Eliminado) return;
		if (Estado != EstadoNpc.Panico)
		{
			_mundo?.Gestor?.Audio?.ReproducirPanicoMultitud(0.90f, GlobalPosition);
		}
		_colaTareas.Clear();
		Estado = EstadoNpc.Panico;
		ActividadActual = "¡Huyendo en pánico!";
		_timerEstado = 14.0f;
		_velCam = 5.4f;
		Vector3 away = GlobalPosition - origenPeligro;
		away.Y = 0.0f;
		if (away.LengthSquared() < 0.1f) away = new Vector3((float)GD.RandRange(-1.0, 1.0), 0.0f, (float)GD.RandRange(-1.0, 1.0));
		_destinoActual = GlobalPosition + away.Normalized() * 28.0f;
		RestaurarPosturaPie();
	}

	private void Morir(Vector3 impulso, bool porExplosion)
	{
		if (Muerto) return;
		Muerto = true;
		CollisionLayer = 0;
		_colaTareas.Clear();
		_timerCadaver = 5.5f;
		if (_barraHpBg != null) _barraHpBg.Visible = false;
		if (_barraHp != null) _barraHp.Visible = false;
		RestaurarPosturaPie();

		Vector3 imp = impulso.LengthSquared() > 0.1f ? impulso.LimitLength(porExplosion ? 16.0f : 8.0f) : Vector3.Back * 2.0f;
		Velocity = imp * 0.40f + Vector3.Up * (porExplosion ? 3.8f : 1.5f);
		float signo = GD.Randf() > 0.5f ? 1.0f : -1.0f;
		_rotCaidaObjetivo = new Vector3(signo * Mathf.DegToRad(86.0f), 0.0f, (float)GD.RandRange(-0.20, 0.20));
		_mundo?.Gestor?.Audio?.ReproducirGolpeNpcSuelo(GlobalPosition, 0.18f);
	}

	private void RestaurarPosturaPie()
	{
		if (_cuerpo != null) _cuerpo.Position = Vector3.Zero;
		if (_piernaIzqPivote != null) _piernaIzqPivote.Rotation = Vector3.Zero;
		if (_piernaDerPivote != null) _piernaDerPivote.Rotation = Vector3.Zero;
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Eliminado) return;
		// Dormir simulación física de clientes/mesoneros de Minas Grill cuando el jugador está lejos (> 70m) -> ahorra Jolt CPU
		if (!Muerto && Estado != EstadoNpc.Panico && _mundo != null)
		{
			var jugRef = _mundo.GetNodeOrNull<Node3D>("Jugador");
			if (jugRef != null && jugRef.GlobalPosition.DistanceSquaredTo(GlobalPosition) > 70.0f * 70.0f)
			{
				return;
			}
		}
		float dt = (float)delta;
		_faseAnim += dt * (Estado == EstadoNpc.Panico ? 14.0f : 6.2f);

		if (Muerto)
		{
			_timerCadaver -= dt;
			if (_timerCadaver <= 0.0f)
			{
				Eliminado = true;
				QueueFree();
				return;
			}
			Vector3 vm = Velocity;
			if (!IsOnFloor()) vm.Y -= 22.0f * dt;
			else
			{
				vm.Y = -0.35f;
				vm.X = Mathf.MoveToward(vm.X, 0.0f, 18.0f * dt);
				vm.Z = Mathf.MoveToward(vm.Z, 0.0f, 18.0f * dt);
			}
			Velocity = vm;
			MoveAndSlide();
			if (_cuerpo != null) _cuerpo.Rotation = _cuerpo.Rotation.Lerp(_rotCaidaObjetivo, Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f));
			return;
		}

		bool moviendose = false;
		if (Estado == EstadoNpc.CaminandoADestino || Estado == EstadoNpc.Patrullando || Estado == EstadoNpc.Retirandose || Estado == EstadoNpc.Panico)
		{
			bool bloquearEnUmbral = _requiereInteriorHidratado && !(_manager?.LocalHidratado ?? false);
			Vector3 target = bloquearEnUmbral ? (_manager?.ObtenerPuntoEsperaExterior() ?? GlobalPosition) : _destinoActual;

			Vector3 diff = target - GlobalPosition;
			diff.Y = 0.0f;
			float dist = diff.Length();

			if (dist > 0.45f)
			{
				moviendose = true;
				Vector3 dir = diff / dist;
				float velObj = Estado == EstadoNpc.Panico ? 5.6f : (Estado == EstadoNpc.Retirandose ? 2.45f : _velCam);
				float yawT = Mathf.Atan2(-dir.X, -dir.Z);
				Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawT, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f)), 0.0f);

				Vector3 v = Velocity;
				v.X = dir.X * velObj;
				v.Z = dir.Z * velObj;
				v.Y = IsOnFloor() ? -0.35f : (v.Y - 22.0f * dt);
				Velocity = v;
				MoveAndSlide();

				// Anti-atasco: si el NPC queda frenado por una silla o borde > 2.2s, lo desbloquea suavemente hacia su objetivo
				_timerAtascado += dt;
				if (_timerAtascado >= 2.2f)
				{
					if (GlobalPosition.DistanceSquaredTo(_ultimaPosAvance) < 0.25f)
					{
						Vector3 salto = GlobalPosition.Lerp(target, Mathf.Clamp(1.6f / Mathf.Max(1.6f, dist), 0.15f, 1.0f));
						salto.Y = Mathf.Max(target.Y + 0.05f, GlobalPosition.Y + 0.12f);
						GlobalPosition = salto;
					}
					_ultimaPosAvance = GlobalPosition;
					_timerAtascado = 0.0f;
				}
			}
			else if (!bloquearEnUmbral)
			{
				Velocity = Vector3.Zero;
				if (Estado == EstadoNpc.Retirandose || Estado == EstadoNpc.Panico)
				{
					Eliminado = true;
					QueueFree();
					return;
				}
				if (Estado == EstadoNpc.CaminandoADestino)
				{
					Estado = _pendienteEstadoLlegada;
					_timerEstado = _pendienteDuracionLlegada;
					_yawSentado = !float.IsNaN(_pendienteYawLlegada) ? _pendienteYawLlegada : Rotation.Y;
				}
			}
		}
		else
		{
			_timerEstado -= dt;
			Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, _yawSentado, Mathf.Clamp(dt * 7.0f, 0.0f, 1.0f)), 0.0f);
			if (_timerEstado <= 0.0f && _colaTareas.Count > 0)
			{
				RestaurarPosturaPie();
				IniciarSiguienteTarea();
			}
		}

		// Animación ligera
		if (Estado == EstadoNpc.SentadoComiendo)
		{
			if (_cuerpo != null) _cuerpo.Position = new Vector3(0.0f, -0.32f * _escalaAltura, 0.0f);
			if (_piernaIzqPivote != null) _piernaIzqPivote.Rotation = new Vector3(Mathf.DegToRad(84.0f), 0.0f, 0.0f);
			if (_piernaDerPivote != null) _piernaDerPivote.Rotation = new Vector3(Mathf.DegToRad(84.0f), 0.0f, 0.0f);
			float eat = (Mathf.Sin(_faseAnim * 0.7f) + 1.0f) * 0.5f;
			if (_brazoDerPivote != null) _brazoDerPivote.Rotation = new Vector3(Mathf.DegToRad(38.0f + eat * 28.0f), 0.0f, 0.0f);
			if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = new Vector3(Mathf.DegToRad(26.0f), 0.0f, 0.0f);
		}
		else if (moviendose)
		{
			RestaurarPosturaPie();
			float swing = Mathf.Sin(_faseAnim) * 0.52f;
			if (_piernaIzqPivote != null) _piernaIzqPivote.Rotation = new Vector3(swing, 0.0f, 0.0f);
			if (_piernaDerPivote != null) _piernaDerPivote.Rotation = new Vector3(-swing, 0.0f, 0.0f);
			if (Estado == EstadoNpc.Panico)
			{
				if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = new Vector3(Mathf.DegToRad(148.0f), 0.0f, -0.22f);
				if (_brazoDerPivote != null) _brazoDerPivote.Rotation = new Vector3(Mathf.DegToRad(148.0f), 0.0f, 0.22f);
			}
			else if (_esMesoneroConBandeja)
			{
				if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = new Vector3(-swing * 0.45f, 0.0f, 0.0f);
				if (_brazoDerPivote != null) _brazoDerPivote.Rotation = new Vector3(Mathf.DegToRad(72.0f), 0.0f, 0.0f);
			}
			else
			{
				if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = new Vector3(-swing * 0.65f, 0.0f, 0.0f);
				if (_brazoDerPivote != null)
					_brazoDerPivote.Rotation = Rol == RolMinasGrill.VigilanteNocturno
						? new Vector3(Mathf.DegToRad(62.0f), 0.0f, 0.0f)
						: new Vector3(swing * 0.65f, 0.0f, 0.0f);
			}
		}
		else
		{
			RestaurarPosturaPie();
			float idle = Mathf.Sin(_faseAnim * 0.45f) * 0.14f;
			if (_brazoDerPivote != null)
			{
				if (_esMesoneroConBandeja)
					_brazoDerPivote.Rotation = new Vector3(Mathf.DegToRad(74.0f), 0.0f, 0.0f);
				else if (Rol == RolMinasGrill.PersonalChef || Rol == RolMinasGrill.PersonalAtencion)
					_brazoDerPivote.Rotation = new Vector3(Mathf.DegToRad(48.0f) + idle, 0.0f, 0.0f);
				else
					_brazoDerPivote.Rotation = new Vector3(Rol == RolMinasGrill.VigilanteNocturno ? Mathf.DegToRad(58.0f) : 0.0f, 0.0f, 0.0f);
			}
			if (_brazoIzqPivote != null) _brazoIzqPivote.Rotation = Vector3.Zero;
		}
	}
}

/// <summary>
/// Administra la fachada realista y la operación dinámica estilo "cochera" de "Minas Grill" (Av. Bolívar):
/// - Fachada exterior fiel a la vida real (arcos chevron verde lima y marrón espresso, pilón vertical blanco MINAS GRILL,
///   rombo verde lima central, reja metálica baja con jardineras de ladrillo y terraza amplia sin rampa estorbosa).
/// - Truco de optimización tipo cochera: mientras nadie entre ni se pare frente al restaurante a mirar, el interior y los NPCs
///   se desactivan/ocultan (0 FPS de costo). Apenas el jugador se para enfrente o entra, aparece todo al instante:
///   20+ mesas llenas, cocineros, cajeros, mesoneros con bandejas y clientes de todas las edades y géneros!
/// </summary>
public partial class MinasGrillManager : Node3D
{
	public bool LocalHidratado { get; private set; } = false;
	public bool SalonDebeEstarActivo { get; private set; } = false;

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil;
	private Mundo.EdificioRegistro _reg;
	private InterioresManager.PlanAccesosEdificio _plan;
	private EdificioInterior.LayoutMinasGrill _layout;
	private Label3D _letreroEstado;
	private Node3D _fachadaRealista;
	private readonly List<PiezaEstructural> _piezasFachada = new();
	private readonly List<Node3D> _decoracionesFachada = new();
	private bool _fachadaColapsada = false;

	private readonly List<MinasGrillNpc> _vigilantes = new();
	private readonly List<MinasGrillNpc> _personal = new();
	private readonly List<MinasGrillNpc> _clientes = new();
	private readonly HashSet<(int mesa, int silla)> _sillasOcupadas = new();

	private float _acumLogica = 0.0f;
	private float _tiempoSinVer = 0.0f;
	private HorarioMinasGrill _ultimoHorario = (HorarioMinasGrill)(-1);
	private bool _yaAjustoPuertasHidratadas = false;
	private int _ultimoTurnoCliente = 0;

	public void Inicializar(Mundo mundo, Jugador jugador, bool esMovil)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "MinasGrillManager";

		_reg = _mundo?.ObtenerEdificioPorId(4);
		if (_reg == null || !EdificioInterior.EsEdificioMinasGrill(_reg))
		{
			foreach (var ed in _mundo?.ObtenerTodosLosEdificios() ?? Array.Empty<Mundo.EdificioRegistro>())
			{
				if (EdificioInterior.EsEdificioMinasGrill(ed)) { _reg = ed; break; }
			}
		}
		if (_reg == null) return;

		_plan = _mundo.Interiores?.ObtenerPlanAccesos(_reg.Id);
		_layout = EdificioInterior.CalcularLayoutMinasGrill(_reg, _plan, default, _esMovil);
		if (!_layout.Valido) return;

		ConstruirFachadaRealistaMinasGrill();

		// Spawnear NPC interactivo del meme "What's your name? / F*** you, Tony! / Ezekiel!" en la acera de enfrente de Minas Grill
		Vector2 posAceraEnfrente = ((_layout.EntradaPuertaXZ + _layout.EntradaSecundariaXZ) * 0.5f) + _layout.EntradaNormalExtXZ * 18.5f;
		float yAceraEnfrente = _mundo != null ? _mundo.ObtenerAlturaSuelo(posAceraEnfrente.X, posAceraEnfrente.Y) + 0.08f : _layout.PisoY;
		float yawHaciaMinas = Mathf.Atan2(_layout.EntradaNormalExtXZ.X, _layout.EntradaNormalExtXZ.Y);
		var tonyMeme = new TonyMemeNpc();
		AddChild(tonyMeme);
		tonyMeme.Inicializar(_mundo, _jugador, new Vector3(posAceraEnfrente.X, yAceraEnfrente, posAceraEnfrente.Y), yawHaciaMinas);

		TelemetriaLive.Info("MINAS_GRILL",
			$"Minas Grill realista inicializado (#{_reg.Id}): {_layout.Mesas.Count} mesas (perezosas), fachada Av. Bolívar + Ezekiel Meme NPC listos");
	}

	/// <summary>
	/// Construye la fachada emblemática real de Minas Grill (Av. Bolívar):
	/// - Pilón vertical blanco/crema a la izquierda con letras rojas verticales "MINAS" y "GRILL" abajo.
	/// - Dos amplios arcos angulares tipo chevron (^) verde lima eléctrico (#B8D61E) + borde marrón espresso (#4A352C).
	/// - Columnas marrón espresso con franjas verticales verde lima y el rombo verde lima central (◆).
	/// - Muro jardinera de ladrillo + reja metálica oscura central con matas, dejando las 2 bahías de acceso despejadas.
	/// - Terraza de acceso maciza y suave al ras de la acera (cero rampa estorbosa ni huecos donde se traben NPCs).
	/// </summary>
	private void ConstruirFachadaRealistaMinasGrill()
	{
		if (_reg == null || _reg.Footprint == null || _reg.Footprint.Length < 3 || _plan == null || _plan.Accesos.Count == 0) return;

		// Obtener la arista frontal que da a la Av. Bolívar (Edge 0)
		var accRef = _plan.Accesos[0];
		int idxArista = accRef.IndiceArista;
		var fp = _reg.Footprint;
		// Asegurar CW igual que EdificioInterior
		float area2 = 0.0f;
		for (int i = 0; i < fp.Length; i++) area2 += fp[i].X * fp[(i + 1) % fp.Length].Y - fp[(i + 1) % fp.Length].X * fp[i].Y;
		Vector2[] fpCW = fp;
		if (area2 < 0.0f)
		{
			fpCW = new Vector2[fp.Length];
			for (int i = 0; i < fp.Length; i++) fpCW[i] = fp[fp.Length - 1 - i];
			// Rebuscar arista más cercana a accRef.PosicionXZ
			float bestD = float.MaxValue;
			for (int i = 0; i < fpCW.Length; i++)
			{
				Vector2 m = (fpCW[i] + fpCW[(i + 1) % fpCW.Length]) * 0.5f;
				float d = m.DistanceSquaredTo(accRef.PosicionXZ);
				if (d < bestD) { bestD = d; idxArista = i; }
			}
		}

		Vector2 p0 = fpCW[idxArista];
		Vector2 p1 = fpCW[(idxArista + 1) % fpCW.Length];
		float len = p0.DistanceTo(p1);
		if (len < 12.0f) return;

		Vector2 dir2 = (p1 - p0) / len; // De derecha (u=0, Este) hacia izquierda (u=len, Oeste) mirando desde Av. Bolívar
		Vector2 outN2 = new Vector2(dir2.Y, -dir2.X);
		if (outN2.Dot(_layout.EntradaNormalExtXZ) < 0.0f) outN2 = -outN2;

		Vector3 xAxis = new Vector3(dir2.X, 0.0f, dir2.Y); // +X local = hacia la IZQUIERDA visto desde Av. Bolívar
		Vector3 zAxis = new Vector3(outN2.X, 0.0f, outN2.Y); // +Z local = hacia AFUERA (Av. Bolívar)
		Vector3 yAxis = Vector3.Up;
		// Ortogonalizar base derecha: X × Y debe dar Z (si no, ajustar X)
		if (xAxis.Cross(yAxis).Dot(zAxis) < 0.0f) xAxis = -xAxis;
		// Recalcular origen en el extremo derecho visto desde la calle (donde u=0 -> X=0, u=len -> X=-len o +len)
		// Para claridad: construimos nodo centrado en la arista frontal con:
		//   +X local = DERECHA al mirar la fachada desde Av. Bolívar
		//   -X local = IZQUIERDA al mirar la fachada desde Av. Bolívar (donde va el cartel MINAS GRILL!)
		//   +Y local = ARRIBA desde yBase
		//   +Z local = AFUERA hacia Av. Bolívar
		Vector3 rightLookingAtWall = yAxis.Cross(zAxis).Normalized(); // Al mirar hacia -Z, derecha es +X = Y × Z
		Basis facadeBasis = new Basis(rightLookingAtWall, yAxis, zAxis);

		Vector2 midFront = (p0 + p1) * 0.5f;
		float yPiso = _layout.PisoY;
		float yCalleMid = _mundo != null ? _mundo.ObtenerAlturaSuelo(midFront.X + outN2.X * 2.5f, midFront.Y + outN2.Y * 2.5f) : (yPiso - 0.5f);
		float yBase = Mathf.Min(yPiso, yCalleMid) - 0.15f;

		_fachadaRealista = new Node3D
		{
			Name = "FachadaRealistaMinasGrill",
			Transform = new Transform3D(facadeBasis, new Vector3(midFront.X, yPiso, midFront.Y))
		};
		AddChild(_fachadaRealista);

		// Materiales exactos tomados de la foto real de Minas Grill (img7)
		var matLima = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.87f, 0.12f), Roughness = 0.44f, Metallic = 0.10f };
		var matMarron = new StandardMaterial3D { AlbedoColor = new Color(0.29f, 0.21f, 0.18f), Roughness = 0.68f };
		var matMarronOsc = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.13f, 0.12f), Roughness = 0.52f, Metallic = 0.35f };
		var matPilonCrema = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.90f, 0.85f), Roughness = 0.52f };
		var matRayaCrema = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.72f, 0.66f), Roughness = 0.62f };
		var matLadrillo = new StandardMaterial3D { AlbedoColor = new Color(0.49f, 0.28f, 0.22f), Roughness = 0.86f };
		var matPlanta = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.46f, 0.16f), Roughness = 0.78f };
		var matTerraza = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.55f, 0.52f), Roughness = 0.88f };
		var matSombraTecho = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.11f, 0.11f), Roughness = 0.85f };
		Material matDanado = _mundo?.Gestor?.MaterialBloqueDanado ?? matLadrillo;

		float visDist = _esMovil ? 130.0f : 320.0f;

		PiezaEstructural Caja(string nombre, Vector3 pos, Vector3 tam, StandardMaterial3D mat, Vector3? rotDeg = null, float hp = 68.0f, TipoPiezaEstructural tipo = TipoPiezaEstructural.Pared, bool conColision = true)
		{
			var pieza = new PiezaEstructural
			{
				Name = nombre,
				Tipo = tipo,
				Piso = 0,
				Hp = hp,
				HpMax = hp,
				TamanoAprox = tam,
				ColorBase = mat != null ? mat.AlbedoColor : Colors.Gray,
				MaterialDanado = matDanado,
				Position = pos
			};
			if (rotDeg.HasValue) pieza.RotationDegrees = rotDeg.Value;
			var mi = new MeshInstance3D
			{
				Name = nombre + "_Mesh",
				Mesh = new BoxMesh { Size = tam },
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visDist
			};
			pieza.Malla = mi;
			pieza.AddChild(mi);
			if (conColision)
			{
				pieza.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tam } });
			}
			_fachadaRealista.AddChild(pieza);
			_piezasFachada.Add(pieza);
			return pieza;
		}

		// Función auxiliar para construir cada arco angular tipo chevron (^) verde lima + marrón
		void ConstruirArcoChevron(string prefijo, float xIni, float xFin, float yHombro, float yPico, float zFront)
		{
			float xMid = (xIni + xFin) * 0.5f;
			float halfSpan = Mathf.Abs(xFin - xIni) * 0.5f;
			float rise = yPico - yHombro;
			float segLen = Mathf.Sqrt(halfSpan * halfSpan + rise * rise) + 0.35f;
			float angDeg = Mathf.RadToDeg(Mathf.Atan2(rise, halfSpan));

			// Viga verde lima exterior (izquierda sube hacia el centro, derecha baja desde el centro)
			Caja($"{prefijo}_LimaIzq", new Vector3(xIni + halfSpan * 0.5f, (yHombro + yPico) * 0.5f + 0.32f, zFront + 0.24f),
				new Vector3(segLen, 1.05f, 0.52f), matLima, new Vector3(0, 0, +angDeg));
			Caja($"{prefijo}_LimaDer", new Vector3(xMid + halfSpan * 0.5f, (yHombro + yPico) * 0.5f + 0.32f, zFront + 0.24f),
				new Vector3(segLen, 1.05f, 0.52f), matLima, new Vector3(0, 0, -angDeg));

			// Cenefa marrón espresso debajo del chevron verde lima
			Caja($"{prefijo}_MarronIzq", new Vector3(xIni + halfSpan * 0.5f, (yHombro + yPico) * 0.5f - 0.50f, zFront + 0.16f),
				new Vector3(segLen, 0.85f, 0.44f), matMarron, new Vector3(0, 0, +angDeg));
			Caja($"{prefijo}_MarronDer", new Vector3(xMid + halfSpan * 0.5f, (yHombro + yPico) * 0.5f - 0.50f, zFront + 0.16f),
				new Vector3(segLen, 0.85f, 0.44f), matMarron, new Vector3(0, 0, -angDeg));

			// Marquesina sombreada interior sobre el vano de la bahía (da profundidad arquitectónica como en la foto real)
			Caja($"{prefijo}_TechoSombra", new Vector3(xMid, yHombro - 0.55f, zFront - 0.45f),
				new Vector3(halfSpan * 2.0f - 0.4f, 0.28f, 1.55f), matSombraTecho);
		}

		float halfW = len * 0.5f;
		float zF = 0.42f; // Ligeramente delante del muro base del edificio para tapar la textura genérica sin z-fighting
		float hCimiento = Mathf.Max(0.8f, yPiso - yBase);

		// 1. Friso superior marrón + verde lima cubriendo la altura superior del edificio para unificar la fachada comercial
		Caja("FrisoSuperiorMarron", new Vector3(0.0f, 8.6f, zF - 0.10f), new Vector3(len + 0.4f, 2.8f, 0.34f), matMarron);
		Caja("CornisaSuperiorLima", new Vector3(0.0f, 9.95f, zF + 0.08f), new Vector3(len + 0.6f, 0.36f, 0.48f), matLima);

		// 2. Ala izquierda extrema (-halfW .. -halfW+6.0): muro marrón con diagonal verde lima y pilastra de ladrillo
		float xAlaIzq = -halfW + 3.0f;
		Caja("AlaIzqPanel", new Vector3(xAlaIzq, 4.6f, zF), new Vector3(6.0f, 4.4f, 0.42f), matMarron);
		Caja("AlaIzqLimaDiag", new Vector3(xAlaIzq, 5.4f, zF + 0.18f), new Vector3(4.2f, 0.88f, 0.34f), matLima, new Vector3(0, 0, 22.0f));
		Caja("AlaIzqLadrillo", new Vector3(-halfW + 4.8f, 2.2f, zF + 0.16f), new Vector3(1.15f, 5.0f, 0.48f), matLadrillo);

		// 3. PILÓN VERTICAL EMBLEMÁTICO "MINAS GRILL" a la izquierda (igualito a img7!)
		float xPilon = -halfW + 7.2f;
		var pilonCuerpo = Caja("PilonCuerpoCrema", new Vector3(xPilon, 3.6f, zF + 0.42f), new Vector3(2.35f, 7.6f, 0.58f), matPilonCrema, null, 95.0f, TipoPiezaEstructural.Columna);
		Caja("PilonBaseLadrillo", new Vector3(xPilon, -hCimiento * 0.5f + 0.25f, zF + 0.46f), new Vector3(2.55f, hCimiento + 0.6f, 0.72f), matLadrillo, null, 85.0f, TipoPiezaEstructural.Columna);
		for (int ry = 0; ry < 9; ry++)
		{
			pilonCuerpo.AddChild(new MeshInstance3D
			{
				Name = $"PilonRaya_{ry}",
				Mesh = new BoxMesh { Size = new Vector3(2.26f, 0.06f, 0.03f) },
				Position = new Vector3(0.0f, (0.7f + ry * 0.72f) - 3.6f, 0.30f),
				MaterialOverride = matRayaCrema,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visDist
			});
		}
		pilonCuerpo.AddChild(new Label3D
		{
			Name = "LetreroVerticalMINAS",
			Text = "M\nI\nN\nA\nS",
			Position = new Vector3(0.0f, 4.35f - 3.6f, 0.36f),
			PixelSize = 0.0145f,
			FontSize = 68,
			LineSpacing = -10.0f,
			Modulate = new Color(0.84f, 0.08f, 0.08f),
			OutlineSize = 8,
			OutlineModulate = new Color(0.22f, 0.02f, 0.02f),
			VisibilityRangeEnd = visDist
		});
		pilonCuerpo.AddChild(new Label3D
		{
			Name = "LetreroGRILL",
			Text = "GRILL",
			Position = new Vector3(0.0f, 1.15f - 3.6f, 0.36f),
			PixelSize = 0.0115f,
			FontSize = 48,
			Modulate = new Color(0.14f, 0.14f, 0.16f),
			OutlineSize = 6,
			OutlineModulate = Colors.White,
			VisibilityRangeEnd = visDist
		});

		// 4. ARCO CHEVRON IZQUIERDO (bahía abierta izquierda, x = -halfW+8.6 .. -3.2)
		ConstruirArcoChevron("ArcoIzq", -halfW + 8.5f, -3.2f, yHombro: 5.2f, yPico: 7.2f, zFront: zF);

		// 5. SECCIÓN CENTRAL CON DOS COLUMNAS MARRÓN/LIMA + ROMBO VERDE LIMA (◆) (x = -3.2 .. +3.2)
		Caja("ColCentroIzq", new Vector3(-2.85f, 3.6f, zF + 0.34f), new Vector3(1.15f, 7.8f + hCimiento, 0.76f), matMarron);
		Caja("ColCentroIzqLima", new Vector3(-2.22f, 4.2f, zF + 0.42f), new Vector3(0.42f, 5.4f, 0.56f), matLima);
		Caja("ColCentroDer", new Vector3(+2.85f, 3.6f, zF + 0.34f), new Vector3(1.15f, 7.8f + hCimiento, 0.76f), matMarron);
		Caja("ColCentroDerLima", new Vector3(+2.22f, 4.2f, zF + 0.42f), new Vector3(0.42f, 5.4f, 0.56f), matLima);

		// Panel marrón central + ROMBO VERDE LIMA icónico + franjas horizontales lima
		Caja("PanelRomboCentro", new Vector3(0.0f, 5.55f, zF + 0.16f), new Vector3(4.8f, 3.3f, 0.42f), matMarron);
		Caja("RomboVerdeLima", new Vector3(0.0f, 5.75f, zF + 0.42f), new Vector3(1.65f, 1.65f, 0.24f), matLima, new Vector3(0, 0, 45.0f), 42.0f);
		var franjaCentro = Caja("FranjaCentroLima", new Vector3(0.0f, 3.72f, zF + 0.32f), new Vector3(4.9f, 0.72f, 0.36f), matLima, null, 52.0f);

		// 6. ARCO CHEVRON DERECHO PRINCIPAL (gran bahía abierta derecha, x = +3.2 .. +halfW-2.4)
		ConstruirArcoChevron("ArcoDer", +3.2f, halfW - 2.3f, yHombro: 5.2f, yPico: 7.5f, zFront: zF);

		// 7. PILAR TORRE DERECHO (verde lima + marrón + zócalo ladrillo)
		float xTorreDer = halfW - 1.3f;
		Caja("TorreDerMarron", new Vector3(xTorreDer, 3.8f, zF + 0.36f), new Vector3(1.85f, 8.6f + hCimiento, 0.78f), matMarron);
		Caja("TorreDerLima", new Vector3(xTorreDer - 0.25f, 4.4f, zF + 0.52f), new Vector3(1.15f, 7.2f, 0.56f), matLima);
		Caja("TorreDerLadrillo", new Vector3(xTorreDer, 0.55f, zF + 0.58f), new Vector3(2.0f, 1.6f + hCimiento, 0.86f), matLadrillo);

		// 8. Muro jardinera de ladrillo + Reja metálica oscura central (solo frente al bloque central de columnas para dejar ambas bahías 100% abiertas!)
		float zReja = zF + 1.35f;
		Caja("JardineraCentralLadrillo", new Vector3(0.0f, 0.22f - hCimiento * 0.35f, zReja), new Vector3(7.6f, 0.58f + hCimiento * 0.7f, 0.48f), matLadrillo, null, 60.0f, TipoPiezaEstructural.Baranda);
		var rejaCompleta = Caja("RejaMarcoSup", new Vector3(0.0f, 1.55f, zReja), new Vector3(7.5f, 2.08f, 0.14f), matMarronOsc, null, 38.0f, TipoPiezaEstructural.Baranda);
		// Reemplazar la malla sólida de la reja por el marco superior + inferior + barrotes manteniendo el BoxShape3D real
		if (rejaCompleta.Malla != null) rejaCompleta.Malla.Mesh = new BoxMesh { Size = new Vector3(7.5f, 0.12f, 0.14f) };
		if (rejaCompleta.Malla != null) rejaCompleta.Malla.Position = new Vector3(0.0f, 1.00f, 0.0f);
		rejaCompleta.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(7.5f, 0.10f, 0.14f) }, Position = new Vector3(0.0f, -1.00f, 0.0f), MaterialOverride = matMarronOsc, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visDist });
		for (int rx = -5; rx <= 5; rx++)
		{
			rejaCompleta.AddChild(new MeshInstance3D { Name = $"RejaBarrote_{rx}", Mesh = new BoxMesh { Size = new Vector3(0.08f, 2.05f, 0.08f) }, Position = new Vector3(rx * 0.72f, 0.0f, 0.0f), MaterialOverride = matMarronOsc, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visDist });
		}
		// Arbustos ornamentales verdes junto a la jardinera y el pilón
		foreach (float xMat in new[] { xPilon - 1.5f, xPilon + 1.5f, -3.4f, -1.6f, +1.6f, +3.4f })
		{
			var arb = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.52f, Height = 0.82f, RadialSegments = 7, Rings = 5 },
				Position = new Vector3(xMat, 0.52f, zReja + 0.36f),
				MaterialOverride = matPlanta,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visDist
			};
			_fachadaRealista.AddChild(arb);
			_decoracionesFachada.Add(arb);
		}

		// 9. Terraza de acceso maciza, amplia y suave (reemplaza la rampa angosta flotante -> cero NPCs trabados!)
		var terrazaBody = new StaticBody3D { Name = "TerrazaAccesoMinasGrill" };
		terrazaBody.SetMeta("is_road_surface", true);
		_fachadaRealista.AddChild(terrazaBody);
		float profApron = 3.8f;
		float desnivel = Mathf.Clamp(yPiso - yCalleMid, 0.05f, 1.45f);
		float angApron = Mathf.Atan2(desnivel, profApron);
		float thickApron = Mathf.Max(1.25f, desnivel + 0.95f);
		var rotApron = Basis.FromEuler(new Vector3(angApron, 0.0f, 0.0f)); // +Z hacia la calle baja suavemente
		Vector3 surfMid = new Vector3(0.0f, -desnivel * 0.5f, profApron * 0.5f);
		Vector3 centerApron = surfMid - rotApron.Y * (thickApron * 0.5f);
		var tamApron = new Vector3(len - 1.2f, thickApron, profApron + 0.35f);
		terrazaBody.Transform = new Transform3D(rotApron, centerApron);
		terrazaBody.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tamApron },
			MaterialOverride = matTerraza,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visDist
		});
		terrazaBody.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamApron } });

		// 10. Letrero de estado horario integrado en la fachada central
		_letreroEstado = new Label3D
		{
			Name = "EstadoHorarioMinasGrill",
			Position = new Vector3(0.0f, 0.0f, 0.24f),
			Text = "MINAS GRILL · ABIERTO · POLLOS EN BRASA",
			PixelSize = 0.0056f,
			FontSize = 30,
			Modulate = new Color(0.10f, 0.08f, 0.06f),
			OutlineSize = 4,
			OutlineModulate = new Color(0.95f, 0.98f, 0.72f),
			VisibilityRangeEnd = _esMovil ? 48.0f : 110.0f
		};
		franjaCentro.AddChild(_letreroEstado);
	}

	public Vector3 ObtenerPuntoEsperaExterior()
	{
		if (_layout == null || !_layout.Valido) return Vector3.Zero;
		float y = _mundo != null ? _mundo.ObtenerAlturaSuelo(_layout.AceraFrenteXZ.X, _layout.AceraFrenteXZ.Y) : _layout.PisoY;
		return new Vector3(_layout.AceraFrenteXZ.X, y, _layout.AceraFrenteXZ.Y);
	}

	private Vector3 PuntoEnPiso(Vector2 xz, bool enInterior)
	{
		float y = enInterior
			? _layout.PisoY + 0.02f
			: (_mundo != null ? _mundo.ObtenerAlturaSuelo(xz.X, xz.Y) : _layout.PisoY);
		return new Vector3(xz.X, y, xz.Y);
	}

	private HorarioMinasGrill CalcularHorarioActual(float hora)
	{
		if (hora >= 10.0f && hora < 24.0f) return HorarioMinasGrill.AbiertoPublico;
		if (hora >= 8.0f && hora < 10.0f) return HorarioMinasGrill.PreparacionPersonal;
		return HorarioMinasGrill.CerradoNocturno;
	}

	/// <summary>
	/// Truco de magia estilo cochera: devuelve true únicamente si el jugador está DENTRO de Minas Grill,
	/// o parado/circulando enfrente mirando hacia el restaurante (o muy cerca de la entrada).
	/// </summary>
	private bool EvaluarJugadorViendoODentro()
	{
		if (_jugador == null || !IsInstanceValid(_jugador) || _reg == null || _layout == null) return false;
		Vector3 posJug = _jugador.GlobalPosition;
		Vector2 pJug = new Vector2(posJug.X, posJug.Z);

		// 1. Dentro del AABB/huella de Minas Grill (con margen 4m)
		if (pJug.X >= _reg.MinX - 4.0f && pJug.X <= _reg.MaxX + 4.0f &&
			pJug.Y >= _reg.MinZ - 4.0f && pJug.Y <= _reg.MaxZ + 4.0f)
		{
			return true;
		}

		// 2. Cerca del frente mirando hacia las bahías abiertas (incluso parado al otro lado de la Av. Bolívar para echar un vistazo!)
		Vector2 centroFrente = (_layout.EntradaPuertaXZ + _layout.EntradaSecundariaXZ) * 0.5f;
		Vector2 delta = pJug - centroFrente;
		float dist = delta.Length();
		if (dist <= 18.0f) return true;
		if (dist > (_esMovil ? 30.0f : 42.0f)) return false;

		// Debe estar del lado frontal (Av. Bolívar)
		float enFrente = delta.Dot(_layout.EntradaNormalExtXZ);
		if (enFrente < -3.0f) return false;

		var cam = GetViewport()?.GetCamera3D();
		if (cam != null && IsInstanceValid(cam))
		{
			Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
			Vector2 camFwd2 = new Vector2(camFwd.X, camFwd.Z);
			if (camFwd2.LengthSquared() > 0.001f)
			{
				camFwd2 = camFwd2.Normalized();
				Vector2 haciaLocal = (centroFrente - pJug).Normalized();
				if (camFwd2.Dot(haciaLocal) >= 0.28f) return true;
			}
		}
		return false;
	}

	public void NotificarExplosion(Vector3 centro, float radio)
	{
		float reachSq = Mathf.Pow(Mathf.Max(14.0f, radio * 2.4f), 2.0f);
		void RevisarLista(List<MinasGrillNpc> lista)
		{
			foreach (var npc in lista)
			{
				if (npc == null || !IsInstanceValid(npc) || npc.Muerto || npc.Eliminado) continue;
				float dSq = npc.GlobalPosition.DistanceSquaredTo(centro);
				if (dSq > reachSq) continue;
				float dist = Mathf.Sqrt(dSq);
				if (dist < Mathf.Max(3.6f, radio * 0.6f))
				{
					Vector3 imp = (npc.GlobalPosition - centro).Normalized() * 12.0f + Vector3.Up * 4.0f;
					npc.RecibirDano(95.0f, centro, imp, esExplosion: true);
				}
				else
				{
					npc.EntrarEnPanico(centro);
				}
			}
		}
		RevisarLista(_vigilantes);
		RevisarLista(_personal);
		RevisarLista(_clientes);
	}

	public override void _Process(double delta)
	{
		if (_layout == null || !_layout.Valido || _reg == null) return;
		_acumLogica += (float)delta;
		if (_acumLogica < 0.45f) return;
		float paso = _acumLogica;
		_acumLogica = 0.0f;

		LimpiarListasMuertos();

		bool viendoAhora = !_reg.Destruido && EvaluarJugadorViendoODentro();
		if (viendoAhora)
		{
			_tiempoSinVer = 0.0f;
			SalonDebeEstarActivo = true;
		}
		else
		{
			_tiempoSinVer += paso;
			if (_tiempoSinVer >= 3.5f)
			{
				SalonDebeEstarActivo = false;
			}
		}

		// Si el jugador se para enfrente mirando o entra, hidratar de inmediato el interior de Minas Grill
		var interiorActivo = _mundo?.Interiores?.ObtenerInteriorActivo(_reg.Id);
		if (SalonDebeEstarActivo && (interiorActivo == null || !IsInstanceValid(interiorActivo)) && !_reg.Destruido)
		{
			_mundo?.Interiores?.HidratarInmediato(_reg.Id);
			interiorActivo = _mundo?.Interiores?.ObtenerInteriorActivo(_reg.Id);
		}

		bool hidratadoAhora = interiorActivo != null && IsInstanceValid(interiorActivo) && !_reg.Destruido;
		if (hidratadoAhora && !LocalHidratado)
		{
			_layout = EdificioInterior.CalcularLayoutMinasGrill(_reg, _plan, interiorActivo.Hueco, _esMovil);
		}
		LocalHidratado = hidratadoAhora;
		if (!LocalHidratado) _yaAjustoPuertasHidratadas = false;

		// Activar o apagar el mobiliario denso del salón al instante (0 FPS cuando nadie entra ni mira!)
		if (LocalHidratado)
		{
			interiorActivo.EstablecerSalonMinasGrillActivo(SalonDebeEstarActivo);
		}

		if (!SalonDebeEstarActivo)
		{
			if (_vigilantes.Count > 0 || _personal.Count > 0 || _clientes.Count > 0)
			{
				DespoblarTodos();
			}
			return;
		}

		float hora = _mundo?.Clima?.HoraDecimal ?? 13.0f;
		HorarioMinasGrill horario = CalcularHorarioActual(hora);

		if (horario != _ultimoHorario || (LocalHidratado && !_yaAjustoPuertasHidratadas))
		{
			ActualizarEstadoPuertasYCartel(horario, interiorActivo);
			_ultimoHorario = horario;
			if (LocalHidratado) _yaAjustoPuertasHidratadas = true;
		}

		if (_reg.Destruido)
		{
			ColapsarFachadaMinasGrill();
			EvacuarTodosEnPanico(new Vector3(_reg.CentroXZ.X, _layout.PisoY, _reg.CentroXZ.Y));
			return;
		}

		if (horario == HorarioMinasGrill.CerradoNocturno)
		{
			RetirarGrupo(_personal, "Fin de jornada");
			RetirarGrupo(_clientes, "Saliendo al cierre");
			MantenerDosVigilantesNocturnos();
		}
		else if (horario == HorarioMinasGrill.PreparacionPersonal)
		{
			RetirarGrupo(_vigilantes, "Fin de guardia nocturna");
			RetirarGrupo(_clientes, "Aún no abre (10:00 AM)");
			MantenerPersonalPorHora(hora);
		}
		else
		{
			RetirarGrupo(_vigilantes, "Turno terminado");
			MantenerPersonalPorHora(hora);
			MantenerClientesPublico(hora);
		}
	}

	private void ActualizarEstadoPuertasYCartel(HorarioMinasGrill horario, EdificioInterior interiorActivo)
	{
		if (_letreroEstado != null && IsInstanceValid(_letreroEstado))
		{
			_letreroEstado.Text = horario switch
			{
				HorarioMinasGrill.CerradoNocturno => "MINAS GRILL · CERRADO · ABRE 10:00 AM",
				HorarioMinasGrill.PreparacionPersonal => "MINAS GRILL · PREPARANDO BRASAS · 10:00 AM",
				_ => "MINAS GRILL · ABIERTO · POLLOS EN BRASA"
			};
		}

		if (interiorActivo == null || !IsInstanceValid(interiorActivo)) return;
		var audio = _mundo?.Gestor?.Audio;
		foreach (var p in interiorActivo.Puertas)
		{
			if (p == null || !IsInstanceValid(p) || p.Arrancada || p.IndicePuerta >= 500) continue;
			if (horario == HorarioMinasGrill.AbiertoPublico || horario == HorarioMinasGrill.PreparacionPersonal)
			{
				if (!p.Abierta) p.AbrirSiCerrada(new Vector3(_layout.AceraFrenteXZ.X, _layout.PisoY, _layout.AceraFrenteXZ.Y), audio);
			}
			else if (horario == HorarioMinasGrill.CerradoNocturno)
			{
				if (p.Abierta) p.Alternar(new Vector3(_layout.AceraFrenteXZ.X, _layout.PisoY, _layout.AceraFrenteXZ.Y), audio);
			}
		}
	}

	private void MantenerDosVigilantesNocturnos()
	{
		while (_vigilantes.Count < 2)
		{
			int idx = _vigilantes.Count;
			bool intOk = idx == 0 && LocalHidratado;
			Vector2 spawnXZ = intOk ? _layout.GuardiaInteriorA : (idx == 0 ? _layout.AceraFrenteXZ : _layout.GuardiaExteriorA);
			var npc = new MinasGrillNpc();
			AddChild(npc);
			npc.Inicializar(_mundo, this, RolMinasGrill.VigilanteNocturno, idx, PuntoEnPiso(spawnXZ, intOk), _esMovil);
			_vigilantes.Add(npc);
		}

		for (int i = 0; i < _vigilantes.Count; i++)
		{
			var v = _vigilantes[i];
			if (v == null || !IsInstanceValid(v) || v.Muerto || !v.EstaLibreParaNuevaRutina) continue;

			if (i == 0)
			{
				if (LocalHidratado)
				{
					v.EncolarTarea(PuntoEnPiso(_layout.GuardiaInteriorA, true), MinasGrillNpc.EstadoNpc.Trabajando, 4.5f, "Vigilando entrada", true);
					v.EncolarTarea(PuntoEnPiso(_layout.GuardiaInteriorB, true), MinasGrillNpc.EstadoNpc.Trabajando, 5.5f, "Vigilando salón y caja", true);
				}
				else
				{
					v.EncolarTarea(PuntoEnPiso(_layout.AceraFrenteXZ, false), MinasGrillNpc.EstadoNpc.Trabajando, 4.0f, "Vigilando acceso principal", false);
				}
			}
			else
			{
				v.EncolarTarea(PuntoEnPiso(_layout.GuardiaExteriorA, false), MinasGrillNpc.EstadoNpc.Trabajando, 4.5f, "Patrullando fachada izquierda", false);
				v.EncolarTarea(PuntoEnPiso(_layout.GuardiaExteriorB, false), MinasGrillNpc.EstadoNpc.Trabajando, 4.5f, "Patrullando fachada derecha", false);
			}
		}
	}

	private void MantenerPersonalPorHora(float hora)
	{
		if (!LocalHidratado) return;
		// Personal completo trabajando: 3 cocineros/parrilleros + 2 cajeros + 4 mesoneros en PC (4 total en móvil)
		int metaChefs = _esMovil ? 1 : 3;
		int metaCajeros = _esMovil ? 1 : 2;
		int metaMesoneros = _esMovil ? 2 : 4;
		int metaTotal = metaChefs + metaCajeros + metaMesoneros;
		float yawFrente = Mathf.Atan2(_layout.EntradaNormalExtXZ.X, _layout.EntradaNormalExtXZ.Y);

		while (_personal.Count < metaTotal)
		{
			int idx = _personal.Count;
			RolMinasGrill rol;
			bool esMesonero = false;
			Vector2 spawnXZ;
			int subIdx;
			string actIni;

			if (idx < metaChefs)
			{
				rol = RolMinasGrill.PersonalChef;
				subIdx = idx;
				spawnXZ = idx == 0
					? _layout.ParrillaChefXZ
					: (idx == 1 ? _layout.ParrillaChefXZ + _layout.DirLateralXZ * 2.6f : _layout.CocinaFondoXZ);
				actIni = idx < 2 ? "Asando pollos en brasa" : "Preparando cocina";
			}
			else if (idx < metaChefs + metaCajeros)
			{
				rol = RolMinasGrill.PersonalAtencion;
				subIdx = idx - metaChefs;
				spawnXZ = _layout.CajaPersonalXZ + _layout.DirLateralXZ * (subIdx == 0 ? 0.0f : -2.6f);
				actIni = "Atendiendo pedidos en caja";
			}
			else
			{
				rol = RolMinasGrill.PersonalAtencion;
				esMesonero = true;
				subIdx = idx - metaChefs - metaCajeros;
				spawnXZ = _layout.Mesas.Count > 0
					? _layout.Mesas[(subIdx * 3) % _layout.Mesas.Count].MesaXZ - _layout.DirLateralXZ * 1.25f
					: _layout.CajaEsperaClienteXZ;
				actIni = "Sirviendo pollo en brasa a las mesas";
			}

			var npc = new MinasGrillNpc();
			AddChild(npc);
			Vector3 pos3 = PuntoEnPiso(spawnXZ, true);
			npc.Inicializar(_mundo, this, rol, subIdx, pos3, _esMovil, esMesoneroSalon: esMesonero);
			npc.PosicionarDirectoEnEstado(pos3, MinasGrillNpc.EstadoNpc.Trabajando, (float)GD.RandRange(4.0, 9.0), actIni, yawFrente);
			_personal.Add(npc);
		}

		for (int i = 0; i < _personal.Count; i++)
		{
			var emp = _personal[i];
			if (emp == null || !IsInstanceValid(emp) || emp.Muerto || !emp.EstaLibreParaNuevaRutina) continue;

			if (emp.Rol == RolMinasGrill.PersonalChef)
			{
				Vector2 spotA = _layout.ParrillaChefXZ + _layout.DirLateralXZ * ((i % 2) * 2.6f);
				Vector2 spotB = _layout.CocinaFondoXZ + _layout.DirLateralXZ * ((i - 1) * 1.4f);
				emp.EncolarTarea(PuntoEnPiso(spotA, true), MinasGrillNpc.EstadoNpc.Trabajando, 11.0f, "Asando pollos en brasa", true, yawFrente + Mathf.Pi);
				emp.EncolarTarea(PuntoEnPiso(spotB, true), MinasGrillNpc.EstadoNpc.Trabajando, 7.0f, "Preparando guarniciones", true, yawFrente);
			}
			else if (i < metaChefs + metaCajeros)
			{
				Vector2 spotCaja = _layout.CajaPersonalXZ + _layout.DirLateralXZ * ((i == metaChefs) ? 0.0f : -2.6f);
				emp.EncolarTarea(PuntoEnPiso(spotCaja, true), MinasGrillNpc.EstadoNpc.Trabajando, 16.0f, "Atendiendo caja y despacho", true, yawFrente);
			}
			else
			{
				if (_layout.Mesas.Count > 0)
				{
					var mesa = _layout.Mesas[(int)(GD.Randi() % (uint)_layout.Mesas.Count)];
					Vector2 spotServ = mesa.MesaXZ - _layout.DirLateralXZ * 1.25f;
					emp.EncolarTarea(PuntoEnPiso(spotServ, true), MinasGrillNpc.EstadoNpc.Trabajando, 6.5f, "Sirviendo pollo a las mesas", true, yawFrente);
				}
				Vector2 spotRecoger = _layout.CajaEsperaClienteXZ + _layout.DirLateralXZ * (float)GD.RandRange(-2.5, 2.5);
				emp.EncolarTarea(PuntoEnPiso(spotRecoger, true), MinasGrillNpc.EstadoNpc.Trabajando, 4.5f, "Recogiendo bandejas en barra", true, yawFrente + Mathf.Pi);
			}
		}
	}

	private void MantenerClientesPublico(float hora)
	{
		if (!LocalHidratado) return;
		bool horaPico = (hora >= 11.5f && hora <= 15.5f) || (hora >= 18.5f && hora <= 22.5f);
		// Salón lleno de vida: hasta 22 clientes diversos en PC (8-10 en móvil)
		int maxClientes = _esMovil ? (horaPico ? 10 : 8) : (horaPico ? 22 : 16);

		int totalSillas = 0;
		foreach (var m in _layout.Mesas) totalSillas += m.Sillas.Count;
		maxClientes = Math.Min(maxClientes, Math.Max(1, totalSillas));

		// Al aparecer el salón (efecto cochera), poblar de golpe a la mayoría sentados comiendo + 2-3 en barra para que nunca se vea vacío!
		int spawnearEsteTick = _clientes.Count == 0 ? maxClientes : 1;
		float yawAtras = Mathf.Atan2(-_layout.EntradaNormalExtXZ.X, -_layout.EntradaNormalExtXZ.Y);

		for (int sp = 0; sp < spawnearEsteTick && _clientes.Count < maxClientes; sp++)
		{
			if (!IntentarReservarSilla(out int mesaIdx, out int sillaIdx, out Vector2 sillaXZ, out float yawSilla)) break;

			PerfilDemograficoNpc perfil = (PerfilDemograficoNpc)(_ultimoTurnoCliente % 8);
			_ultimoTurnoCliente++;

			var cli = new MinasGrillNpc();
			AddChild(cli);
			cli.MesaAsignadaIdx = mesaIdx;
			cli.SillaAsignadaIdx = sillaIdx;

			bool spawnearYaSentado = sp < maxClientes - 3 && _clientes.Count < maxClientes - 3;
			if (spawnearYaSentado)
			{
				Vector3 posSilla = PuntoEnPiso(sillaXZ, true);
				cli.Inicializar(_mundo, this, RolMinasGrill.Cliente, _ultimoTurnoCliente, posSilla, _esMovil, perfil);
				cli.PosicionarDirectoEnEstado(posSilla, MinasGrillNpc.EstadoNpc.SentadoComiendo, (float)GD.RandRange(28.0, 75.0), "Comiendo pollo en brasa", yawSilla);
			}
			else
			{
				// Clientes que van entrando por la bahía abierta -> piden en barra -> se sientan a comer
				Vector2 puertaElegida = (_ultimoTurnoCliente % 2 == 0) ? _layout.EntradaPuertaXZ : _layout.EntradaSecundariaXZ;
				Vector2 spawnExt = puertaElegida + _layout.EntradaNormalExtXZ * 2.6f;
				Vector3 posExt = PuntoEnPiso(spawnExt, false);
				cli.Inicializar(_mundo, this, RolMinasGrill.Cliente, _ultimoTurnoCliente, posExt, _esMovil, perfil);
				// Ruta limpia pasando por el centro de la bahía abierta (jamás choca con columnas ni bordes)
				cli.EncolarTarea(PuntoEnPiso(puertaElegida + _layout.DirDentroXZ * 1.8f, true), MinasGrillNpc.EstadoNpc.CaminandoADestino, 0.1f, "Entrando a Minas Grill", true);
				Vector2 spotBarra = _layout.CajaEsperaClienteXZ + _layout.DirLateralXZ * (float)GD.RandRange(-2.6, 2.6);
				cli.EncolarTarea(PuntoEnPiso(spotBarra, true), MinasGrillNpc.EstadoNpc.EsperandoEnCaja, (float)GD.RandRange(4.0, 8.0), "Pidiendo combo familiar", true, yawAtras);
				cli.EncolarTarea(PuntoEnPiso(sillaXZ, true), MinasGrillNpc.EstadoNpc.SentadoComiendo, (float)GD.RandRange(35.0, 65.0), "Comiendo pollo en Minas Grill", true, yawSilla);
			}
			_clientes.Add(cli);
		}

		foreach (var c in _clientes)
		{
			if (c != null && IsInstanceValid(c) && c.EstaLibreParaNuevaRutina)
			{
				LiberarSilla(c);
				Vector2 salidaPuerta = ((_ultimoTurnoCliente++) % 2 == 0) ? _layout.EntradaPuertaXZ : _layout.EntradaSecundariaXZ;
				c.EncolarTarea(PuntoEnPiso(salidaPuerta + _layout.DirDentroXZ * 1.2f, true), MinasGrillNpc.EstadoNpc.CaminandoADestino, 0.1f, "Saliendo del salón", true);
				c.EncolarTarea(PuntoEnPiso(salidaPuerta + _layout.EntradaNormalExtXZ * 4.0f, false), MinasGrillNpc.EstadoNpc.Retirandose, 1.0f, "Saliendo del restaurante", false);
			}
		}
	}

	private bool IntentarReservarSilla(out int mesaIdx, out int sillaIdx, out Vector2 posXZ, out float yaw)
	{
		mesaIdx = -1;
		sillaIdx = -1;
		posXZ = Vector2.Zero;
		yaw = 0.0f;
		if (_layout.Mesas.Count == 0) return false;

		int offset = (int)(GD.Randi() % (uint)_layout.Mesas.Count);
		for (int i = 0; i < _layout.Mesas.Count; i++)
		{
			int m = (i + offset) % _layout.Mesas.Count;
			var sillas = _layout.Mesas[m].Sillas;
			for (int s = 0; s < sillas.Count; s++)
			{
				if (_sillasOcupadas.Contains((m, s))) continue;
				_sillasOcupadas.Add((m, s));
				mesaIdx = m;
				sillaIdx = s;
				posXZ = sillas[s].PosXZ;
				yaw = sillas[s].YawMirarMesa;
				return true;
			}
		}
		return false;
	}

	private void LiberarSilla(MinasGrillNpc cli)
	{
		if (cli.MesaAsignadaIdx >= 0 && cli.SillaAsignadaIdx >= 0)
		{
			_sillasOcupadas.Remove((cli.MesaAsignadaIdx, cli.SillaAsignadaIdx));
			cli.MesaAsignadaIdx = -1;
			cli.SillaAsignadaIdx = -1;
		}
	}

	private void RetirarGrupo(List<MinasGrillNpc> lista, string motivo)
	{
		Vector3 salida = PuntoEnPiso(_layout.AceraFrenteXZ, false);
		foreach (var npc in lista)
		{
			if (npc == null || !IsInstanceValid(npc) || npc.Muerto || npc.Eliminado) continue;
			LiberarSilla(npc);
			npc.IniciarRetirada(salida, motivo);
		}
	}

	private void ColapsarFachadaMinasGrill()
	{
		if (_fachadaColapsada) return;
		_fachadaColapsada = true;
		var gestor = _mundo?.Gestor;
		foreach (var p in _piezasFachada)
		{
			if (p != null && IsInstanceValid(p) && !p.Destruida)
			{
				Vector3 empuje = new Vector3((float)GD.RandRange(-2.5, 2.5), (float)GD.RandRange(-1.0, 1.5), (float)GD.RandRange(-2.5, 2.5));
				p.DesprenderPorColapso(gestor, empuje);
			}
		}
		_piezasFachada.Clear();
		foreach (var d in _decoracionesFachada)
		{
			if (d != null && IsInstanceValid(d)) d.QueueFree();
		}
		_decoracionesFachada.Clear();
	}

	private void EvacuarTodosEnPanico(Vector3 epicentro)
	{
		foreach (var n in _vigilantes) if (n != null && IsInstanceValid(n)) n.EntrarEnPanico(epicentro);
		foreach (var n in _personal) if (n != null && IsInstanceValid(n)) n.EntrarEnPanico(epicentro);
		foreach (var n in _clientes) if (n != null && IsInstanceValid(n)) { LiberarSilla(n); n.EntrarEnPanico(epicentro); }
	}

	private void DespoblarTodos()
	{
		void Vaciar(List<MinasGrillNpc> lista)
		{
			foreach (var n in lista)
			{
				if (n != null && IsInstanceValid(n)) n.QueueFree();
			}
			lista.Clear();
		}
		Vaciar(_vigilantes);
		Vaciar(_personal);
		Vaciar(_clientes);
		_sillasOcupadas.Clear();
	}

	private void LimpiarListasMuertos()
	{
		void Limpiar(List<MinasGrillNpc> lista)
		{
			for (int i = lista.Count - 1; i >= 0; i--)
			{
				var n = lista[i];
				if (n == null || !IsInstanceValid(n) || n.Eliminado)
				{
					if (n != null) LiberarSilla(n);
					lista.RemoveAt(i);
				}
			}
		}
		Limpiar(_vigilantes);
		Limpiar(_personal);
		Limpiar(_clientes);
	}
}

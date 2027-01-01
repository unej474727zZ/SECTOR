using Godot;
using System;

public enum TipoPuertaInteractiva
{
	PuertaResidencial = 0,
	PuertaInteriorMadera = 1,
	PortonGarajeDoble = 2,
	SantaMariaComercial = 3,
	PuertaAzoteaMetal = 4
}

/// <summary>
/// Puerta, portón batiente de dos hojas o santamaría enrollable 100% interactiva.
/// - Opera con AnimatableBody3D (cero costo de física constante mientras está quieta).
/// - Se abre y cierra suave con [E] / botón táctil, o se abre sola al acercar la Moto Urbana a un portón.
/// - Reacciona a disparos, explosiones y embestidas de vehículos: abre de golpe o sale volando por los aires
///   convertida en un RigidBody3D dentro del pool Jolt compartido.
/// </summary>
public partial class PuertaInteractiva : Node3D
{
	public int EdificioId { get; private set; }
	public int IndicePuerta { get; private set; }
	public TipoPuertaInteractiva Tipo { get; private set; }
	public bool Abierta { get; private set; } = false;
	public bool Arrancada { get; private set; } = false;
	public bool CerradaConLlave { get; private set; } = false;
	public float Hp { get; private set; } = 55.0f;
	public float HpMax { get; private set; } = 55.0f;
	public float AnchoVano { get; private set; } = 1.05f;
	public float AltoVano { get; private set; } = 2.18f;
	public Vector3 CentroVanoWorld => GlobalPosition + Vector3.Up * (AltoVano * 0.5f);
	public event Action AlAbrirse;

	private InterioresManager _manager;
	private AnimatableBody3D _hojaIzq;
	private AnimatableBody3D _hojaDer;
	private Node3D _visualSanta;
	private CollisionShape3D _colSanta;
	private Vector3 _basePosIzq;
	private Vector3 _basePosDer;
	private float _progreso = 0.0f; // 0 = cerrada, 1 = abierta
	private float _objetivo = 0.0f;
	private float _sentidoApertura = 1.0f; // +1 hacia adentro, -1 hacia afuera

	public string ObtenerEtiquetaAccion()
	{
		if (Arrancada) return "";
		if (CerradaConLlave && !Abierta)
		{
			return Tipo switch
			{
				TipoPuertaInteractiva.PortonGarajeDoble => "🔒 FORZAR PORTÓN CON PALANCA",
				TipoPuertaInteractiva.PuertaAzoteaMetal => "🔒 FORZAR PUERTA AZOTEA CON PALANCA",
				_ => "🔒 FORZAR PUERTA CON PALANCA"
			};
		}
		string verbo = Abierta ? "CERRAR" : "ABRIR";
		return Tipo switch
		{
			TipoPuertaInteractiva.PortonGarajeDoble => $"{verbo} PORTÓN GARAJE",
			TipoPuertaInteractiva.SantaMariaComercial => Abierta ? "BAJAR SANTAMARÍA" : "SUBIR SANTAMARÍA",
			TipoPuertaInteractiva.PuertaAzoteaMetal => $"{verbo} PUERTA AZOTEA",
			TipoPuertaInteractiva.PuertaInteriorMadera => $"{verbo} PUERTA INTERIOR",
			_ => $"{verbo} PUERTA PRINCIPAL"
		};
	}

	public void Inicializar(
		int edificioId,
		int indicePuerta,
		TipoPuertaInteractiva tipo,
		Vector3 posBaseCentro,
		Basis orientacionPared, // Basis.X = largo de pared, Basis.Y = Up, Basis.Z = hacia adentro del edificio (-outNormal)
		float ancho,
		float alto,
		bool abiertaInicial,
		InterioresManager manager,
		bool cerradaConLlave = false)
	{
		BibliotecaInteriores.AsegurarInicializado();
		EdificioId = edificioId;
		IndicePuerta = indicePuerta;
		Tipo = tipo;
		AnchoVano = ancho;
		AltoVano = alto;
		_manager = manager;
		CerradaConLlave = cerradaConLlave && !abiertaInicial;

		HpMax = tipo switch
		{
			TipoPuertaInteractiva.PortonGarajeDoble => 95.0f,
			TipoPuertaInteractiva.SantaMariaComercial => 85.0f,
			TipoPuertaInteractiva.PuertaAzoteaMetal => 75.0f,
			TipoPuertaInteractiva.PuertaResidencial => 60.0f,
			_ => 34.0f
		};
		Hp = HpMax;

		Name = $"Puerta_{edificioId}_{indicePuerta}_{tipo}";
		Transform = new Transform3D(orientacionPared, posBaseCentro);

		if (tipo == TipoPuertaInteractiva.PortonGarajeDoble)
		{
			ConstruirPortonDoble(ancho, alto);
		}
		else if (tipo == TipoPuertaInteractiva.SantaMariaComercial)
		{
			ConstruirSantaMaria(ancho, alto);
		}
		else
		{
			ConstruirHojaSimple(ancho, alto, tipo);
		}

		Abierta = abiertaInicial;
		_progreso = abiertaInicial ? 1.0f : 0.0f;
		_objetivo = _progreso;
		AplicarTransformHojas();
		SetPhysicsProcess(false);
	}

	private void ConstruirHojaSimple(float ancho, float alto, TipoPuertaInteractiva tipo)
	{
		// Pivote exacto en la jamba izquierda (X = -ancho * 0.5)
		_basePosIzq = new Vector3(-ancho * 0.5f, 0.0f, 0.0f);
		_hojaIzq = CrearCuerpoHoja("HojaPuerta", _basePosIzq);

		string rutaGlb = tipo switch
		{
			TipoPuertaInteractiva.PuertaResidencial => "res://modelos/interiores/accesos/puerta_hierro_seguridad.glb",
			TipoPuertaInteractiva.PuertaAzoteaMetal => "res://modelos/interiores/accesos/puerta_hierro_seguridad.glb",
			_ => (IndicePuerta % 2 == 0)
				? "res://modelos/interiores/accesos/puerta_madera_tambor.glb"
				: "res://modelos/interiores/accesos/puerta_blanca.glb"
		};

		float grosor = 0.08f;
		Node3D vis = BibliotecaInteriores.InstanciarNormalizado(rutaGlb, new Vector3(ancho, alto, grosor), pivoteBisagraIzq: true);
		if (vis != null)
		{
			_hojaIzq.AddChild(vis);
		}
		else
		{
			_hojaIzq.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(ancho, alto, grosor) },
				Position = new Vector3(ancho * 0.5f, alto * 0.5f, 0.0f),
				MaterialOverride = tipo == TipoPuertaInteractiva.PuertaInteriorMadera
					? BibliotecaInteriores.MatMaderaPuertaFallback
					: BibliotecaInteriores.MatHierroPuertaFallback,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		// Colisionador único alineado con el pivote en bisagra
		_hojaIzq.AddChild(new CollisionShape3D
		{
			Position = new Vector3(ancho * 0.5f, alto * 0.5f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(ancho, alto, 0.11f) }
		});
		AddChild(_hojaIzq);
	}

	private void ConstruirPortonDoble(float anchoTotal, float alto)
	{
		float anchoHoja = anchoTotal * 0.5f - 0.02f;
		float grosor = 0.09f;

		// Hoja izquierda (bisagra en -anchoTotal/2)
		_basePosIzq = new Vector3(-anchoTotal * 0.5f, 0.0f, 0.0f);
		_hojaIzq = CrearCuerpoHoja("HojaPortonIzq", _basePosIzq);
		Node3D visIzq = BibliotecaInteriores.InstanciarNormalizado(
			"res://modelos/interiores/accesos/porton_garaje_metalico.glb",
			new Vector3(anchoHoja, alto, grosor),
			pivoteBisagraIzq: true);
		if (visIzq != null) _hojaIzq.AddChild(visIzq);
		else
		{
			_hojaIzq.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(anchoHoja, alto, grosor) },
				Position = new Vector3(anchoHoja * 0.5f, alto * 0.5f, 0.0f),
				MaterialOverride = BibliotecaInteriores.MatHierroPuertaFallback,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		_hojaIzq.AddChild(new CollisionShape3D
		{
			Position = new Vector3(anchoHoja * 0.5f, alto * 0.5f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(anchoHoja, alto, 0.12f) }
		});
		AddChild(_hojaIzq);

		// Hoja derecha (bisagra en +anchoTotal/2, espejo hacia -X)
		_basePosDer = new Vector3(anchoTotal * 0.5f, 0.0f, 0.0f);
		_hojaDer = CrearCuerpoHoja("HojaPortonDer", _basePosDer);
		Node3D visDer = BibliotecaInteriores.InstanciarNormalizado(
			"res://modelos/interiores/accesos/porton_garaje_metalico.glb",
			new Vector3(anchoHoja, alto, grosor),
			pivoteBisagraIzq: true);
		if (visDer != null)
		{
			visDer.Position = new Vector3(-anchoHoja, 0.0f, 0.0f);
			_hojaDer.AddChild(visDer);
		}
		else
		{
			_hojaDer.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(anchoHoja, alto, grosor) },
				Position = new Vector3(-anchoHoja * 0.5f, alto * 0.5f, 0.0f),
				MaterialOverride = BibliotecaInteriores.MatHierroPuertaFallback,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		_hojaDer.AddChild(new CollisionShape3D
		{
			Position = new Vector3(-anchoHoja * 0.5f, alto * 0.5f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(anchoHoja, alto, 0.12f) }
		});
		AddChild(_hojaDer);
	}

	private void ConstruirSantaMaria(float ancho, float alto)
	{
		// Santamaría comercial enrollable: la lámina se recoge hacia el cajón superior (escala visual + colisión desactivada)
		_basePosIzq = new Vector3(-ancho * 0.5f, 0.0f, 0.0f);
		_hojaIzq = CrearCuerpoHoja("HojaSantaMaria", _basePosIzq);

		_visualSanta = new Node3D { Name = "VisualSantaMaria" };
		_hojaIzq.AddChild(_visualSanta);

		Node3D vis = BibliotecaInteriores.InstanciarNormalizado(
			"res://modelos/interiores/accesos/porton_garaje_metalico.glb",
			new Vector3(ancho, alto, 0.08f),
			pivoteBisagraIzq: true);
		if (vis != null) _visualSanta.AddChild(vis);
		else
		{
			_visualSanta.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(ancho, alto, 0.08f) },
				Position = new Vector3(ancho * 0.5f, alto * 0.5f, 0.0f),
				MaterialOverride = BibliotecaInteriores.MatSantaMariaFallback,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}
		_colSanta = new CollisionShape3D
		{
			Position = new Vector3(ancho * 0.5f, alto * 0.5f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(ancho, alto, 0.12f) }
		};
		_hojaIzq.AddChild(_colSanta);
		AddChild(_hojaIzq);

		// Cajón metálico superior donde enrolla la santamaría
		AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(ancho + 0.14f, 0.28f, 0.24f) },
			Position = new Vector3(0.0f, alto + 0.06f, -0.04f),
			MaterialOverride = BibliotecaInteriores.MatBarandaMetal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
	}

	private AnimatableBody3D CrearCuerpoHoja(string nombre, Vector3 posLocal)
	{
		var body = new AnimatableBody3D
		{
			Name = nombre,
			Position = posLocal,
			SyncToPhysics = true
		};
		body.SetMeta("puerta_interactiva", this);
		return body;
	}

	public static PuertaInteractiva ResolverDesdeCollider(Node col)
	{
		if (col == null) return null;
		if (col.HasMeta("puerta_interactiva"))
		{
			var v = col.GetMeta("puerta_interactiva").Obj;
			if (v is PuertaInteractiva pi && IsInstanceValid(pi)) return pi;
		}
		if (col.GetParent() is PuertaInteractiva pParent && IsInstanceValid(pParent)) return pParent;
		return null;
	}

	public void Alternar(Vector3 posActor, AudioDestruccion audio = null)
	{
		if (Arrancada) return;
		Abierta = !Abierta;
		_objetivo = Abierta ? 1.0f : 0.0f;
		SetPhysicsProcess(true);

		if (Abierta && Tipo != TipoPuertaInteractiva.SantaMariaComercial)
		{
			// Abrir alejándose del jugador para que nunca lo empuje o bloquee
			Vector3 haciaActor = posActor - GlobalPosition;
			float lado = haciaActor.Dot(GlobalTransform.Basis.Z);
			_sentidoApertura = lado >= 0.0f ? -1.0f : 1.0f;
		}

		bool esMetal = Tipo != TipoPuertaInteractiva.PuertaInteriorMadera;
		audio?.ReproducirPuerta(Abierta, esMetal, GlobalPosition);
		_manager?.RegistrarEstadoPuerta(EdificioId, IndicePuerta, Abierta, arrancada: false);
		if (Abierta) AlAbrirse?.Invoke();
	}

	public void ForzarConPalanca(Vector3 posActor, AudioDestruccion audio = null)
	{
		if (Arrancada) return;
		CerradaConLlave = false;
		_manager?.RegistrarPuertaDesbloqueada(EdificioId, IndicePuerta);
		if (!Abierta)
		{
			Alternar(posActor, audio);
		}
	}

	public void AbrirSiCerrada(Vector3 posActor, AudioDestruccion audio = null)
	{
		if (Arrancada || Abierta) return;
		CerradaConLlave = false;
		Alternar(posActor, audio);
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, GestorDestruccion gestor)
	{
		if (Arrancada) return false;
		Hp -= dano;

		// Un disparo en la chapa o golpe fuerte la abre de par en par al instante (si tenía seguro, requiere golpe/tiro fuerte >= 18)
		if (!Abierta && dano >= (CerradaConLlave ? 18.0f : 14.0f))
		{
			CerradaConLlave = false;
			_manager?.RegistrarPuertaDesbloqueada(EdificioId, IndicePuerta);
			AbrirSiCerrada(puntoImpacto, gestor?.Audio);
		}

		if (Hp <= 0.0f)
		{
			ArrancarDeBisagras(impulso, gestor);
			return true;
		}
		return false;
	}

	public void ArrancarDeBisagras(Vector3 impulso, GestorDestruccion gestor)
	{
		if (Arrancada) return;
		Arrancada = true;
		Abierta = true;

		Vector3 centro = CentroVanoWorld;
		bool esMetal = Tipo != TipoPuertaInteractiva.PuertaInteriorMadera;
		Material matVolando = esMetal ? BibliotecaInteriores.MatHierroPuertaFallback : BibliotecaInteriores.MatMaderaPuertaFallback;
		Vector3 tamHoja = new Vector3(
			Mathf.Clamp(Tipo == TipoPuertaInteractiva.PortonGarajeDoble ? AnchoVano * 0.48f : AnchoVano, 0.75f, 2.2f),
			Mathf.Clamp(AltoVano, 1.8f, 2.6f),
			0.10f
		);

		gestor?.Audio?.ReproducirPuerta(true, esMetal, centro);
		gestor?.CrearPuffVfx(centro, Vector3.Up * 1.2f, 0.45f, 2.0f, 0.65f, new Color(0.68f, 0.60f, 0.50f, 0.72f), false);
		gestor?.SpawnHojaPuertaArrancada(centro, GlobalTransform.Basis, tamHoja, matVolando, impulso + Vector3.Up * 2.2f);

		_manager?.RegistrarEstadoPuerta(EdificioId, IndicePuerta, true, arrancada: true);
		AlAbrirse?.Invoke();
		QueueFree();
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Arrancada) { SetPhysicsProcess(false); return; }
		if (Mathf.Abs(_progreso - _objetivo) < 0.002f) { SetPhysicsProcess(false); return; }

		float vel = Tipo switch
		{
			TipoPuertaInteractiva.SantaMariaComercial => 1.35f,
			TipoPuertaInteractiva.PortonGarajeDoble => 1.85f,
			_ => 3.60f
		};
		_progreso = Mathf.MoveToward(_progreso, _objetivo, (float)delta * vel);
		AplicarTransformHojas();
		if (Mathf.Abs(_progreso - _objetivo) < 0.002f) SetPhysicsProcess(false);
	}

	private void AplicarTransformHojas()
	{
		// Smoothstep suave para sensación mecánica real
		float t = _progreso * _progreso * (3.0f - 2.0f * _progreso);

		if (Tipo == TipoPuertaInteractiva.SantaMariaComercial)
		{
			if (_visualSanta != null && IsInstanceValid(_visualSanta))
			{
				float sy = Mathf.Lerp(1.0f, 0.10f, t);
				_visualSanta.Scale = new Vector3(1.0f, sy, 1.0f);
				_visualSanta.Position = new Vector3(0.0f, AltoVano * (1.0f - sy), 0.0f); // El borde superior queda fijo bajo el cajón
			}
			if (_colSanta != null && IsInstanceValid(_colSanta))
			{
				_colSanta.SetDeferred(CollisionShape3D.PropertyName.Disabled, t > 0.35f);
			}
			return;
		}

		float angRad = Mathf.DegToRad(94.0f) * t;
		if (Tipo == TipoPuertaInteractiva.PortonGarajeDoble)
		{
			if (_hojaIzq != null && IsInstanceValid(_hojaIzq))
			{
				_hojaIzq.Rotation = new Vector3(0.0f, -angRad * _sentidoApertura, 0.0f);
			}
			if (_hojaDer != null && IsInstanceValid(_hojaDer))
			{
				_hojaDer.Rotation = new Vector3(0.0f, angRad * _sentidoApertura, 0.0f);
			}
			return;
		}

		if (_hojaIzq != null && IsInstanceValid(_hojaIzq))
		{
			_hojaIzq.Rotation = new Vector3(0.0f, -angRad * _sentidoApertura, 0.0f);
		}
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Hitos arquitectónicos fotorrealistas e interactivos de La Coromoto / Sector 5 (optimizados para 0 costo de FPS a distancia):
/// 1) Iglesia Nuestra Señora de Coromoto (#36): fachada real, frontón, cruz 3D, rampa con balaustrada y cerco blanco/negro.
/// 2) Panadería "La Nueva Mansión del Trigo IV, C.A." (#517):
///    - Marquesina de 3 caras unidas en chaflán (Oeste + Diagonal 45° + Sur) sin huecos ni solapamientos.
///    - Vitrinas de vidrio transparente + 2 puertas batientes de vidrio transparente operables con [E] (física Jolt en _PhysicsProcess).
///    - Interior sellado con pack de panadería, 2 panaderos/cajeros y 3 clientes ACTIVADOS BAJO DEMANDA solo al acercarse/abrir puertas.
/// 3) Tu Casa Real (#519, junto a la Panadería) + Local de Carpintería alquilado:
///    - Portón negro de 2 hojas que abren hacia ADENTRO + puerta peatonal incrustada en la hoja derecha que abre hacia ADENTRO con [E].
///    - Sala VIP completa de Tu Casa #70 detrás del portón: Smart TV 55" en vivo ('casa70' con Control Remoto, URL libre, PlayStation, 3D/Freak, Chat/WhatsApp),
///      rack LED + soundbar, sofá 3 puestos y sillón sentables, mesita con control remoto, lámpara, estudio y cocina.
///    - Santamaría azul enrollable en el local de Carpintería (horario real 8:00 AM – 2:00 AM), pack taller con madera real y muebles en acera sin bloquear entrada.
/// 4) Casa Muro Verde Menta (#521, al lado Este de Tu Casa #519):
///    - Portón blanco corredizo que desliza suavemente hacia la DERECHA visto de frente (acceso peatonal y vehicular 100% despejado).
///    - Puerta peatonal blanca abatible hacia ADENTRO + interior sellado bajo demanda.
/// 5) FETRARAGUA (#82, #34, cerco y valla real), Muro perimetral blanco "SE VENDE TERRENO" y Casa rosada esquina Iglesia (#908).
/// </summary>
/// <summary>
/// NPC sólido e interactivo dentro de los hitos locales (Panadería, Carpintería, etc.):
/// - Colisión real Jolt en capa 4 (bloquea al jugador para jamás atravesarlo).
/// - Recibe golpes Kung Fu, Katana, cuchillo, palanca, balas, explosiones y corotos lanzados con HP real, empuje y derribo.
/// </summary>
public partial class NpcHitoInteractivo : CharacterBody3D
{
	public bool Muerto { get; private set; } = false;
	public float Hp { get; private set; } = 55.0f;
	public float HpMax { get; private set; } = 55.0f;
	public bool EsTrabajador { get; private set; }
	public float Fase { get; private set; }
	public float VelAnim { get; private set; }

	private Mundo _mundo;
	private Node3D _cuerpo;
	private Node3D _brazoIzq;
	private Node3D _brazoDer;
	private Node3D _cabeza;
	private MeshInstance3D _barraHpBg;
	private MeshInstance3D _barraHp;
	private float _gravedad = 18.0f;
	private float _timerStagger = 0.0f;
	private Vector3 _rotCaidaObjetivo = Vector3.Zero;
	private bool _activoColision = false;

	public void Inicializar(
		Mundo mundo,
		Vector3 posLocal,
		float yawRad,
		Color colCamisa,
		Color colPant,
		Color colPiel,
		Color? colDelantal,
		bool gorroBlanco,
		bool esTrabajador,
		float fase)
	{
		_mundo = mundo;
		EsTrabajador = esTrabajador;
		Fase = fase;
		VelAnim = esTrabajador ? 3.4f : 1.7f;
		_gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
		if (_gravedad < 5.0f) _gravedad = 18.0f;

		Position = posLocal;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		CollisionLayer = 0; // Se activa junto al interior en EstablecerColisionInterior
		CollisionMask = 0;
		FloorMaxAngle = Mathf.DegToRad(50.0f);

		_cuerpo = new Node3D { Name = "VisualNpcHito" };
		AddChild(_cuerpo);

		var matCam = new StandardMaterial3D { AlbedoColor = colCamisa, Roughness = 0.85f };
		var matPan = new StandardMaterial3D { AlbedoColor = colPant, Roughness = 0.88f };
		var matPiel = new StandardMaterial3D { AlbedoColor = colPiel, Roughness = 0.78f };
		var matPelo = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.09f, 0.08f), Roughness = 0.90f };

		_cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.78f, 0.17f) }, Position = new Vector3(-0.11f, 0.39f, 0.0f), MaterialOverride = matPan, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.78f, 0.17f) }, Position = new Vector3(0.11f, 0.39f, 0.0f), MaterialOverride = matPan, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.56f, 0.24f) }, Position = new Vector3(0.0f, 1.06f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		if (colDelantal.HasValue)
		{
			_cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.38f, 0.62f, 0.05f) }, Position = new Vector3(0.0f, 0.86f, 0.13f), MaterialOverride = new StandardMaterial3D { AlbedoColor = colDelantal.Value, Roughness = 0.82f }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}

		_cabeza = new Node3D { Position = new Vector3(0.0f, 1.38f, 0.0f) };
		_cuerpo.AddChild(_cabeza);
		_cabeza.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.26f, 0.24f) }, Position = new Vector3(0.0f, 0.13f, 0.0f), MaterialOverride = matPiel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_cabeza.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.26f, 0.10f, 0.26f) }, Position = new Vector3(0.0f, 0.25f, 0.0f), MaterialOverride = gorroBlanco ? new StandardMaterial3D { AlbedoColor = new Color(0.97f, 0.97f, 0.96f), Roughness = 0.78f } : matPelo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_brazoIzq = new Node3D { Position = new Vector3(-0.27f, 1.28f, 0.0f) };
		_brazoIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.52f, 0.13f) }, Position = new Vector3(0.0f, -0.24f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_cuerpo.AddChild(_brazoIzq);

		_brazoDer = new Node3D { Position = new Vector3(0.27f, 1.28f, 0.0f) };
		_brazoDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.52f, 0.13f) }, Position = new Vector3(0.0f, -0.24f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_cuerpo.AddChild(_brazoDer);

		_barraHpBg = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.06f, 0.02f) },
			Position = new Vector3(0.0f, 1.86f, 0.0f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.10f, 0.82f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_cuerpo.AddChild(_barraHpBg);
		_barraHp = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.52f, 0.045f, 0.024f) },
			Position = new Vector3(0.0f, 1.86f, 0.01f),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.24f, 0.18f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		_cuerpo.AddChild(_barraHp);

		AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.86f, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.32f, Height = 1.72f }
		});
		SetPhysicsProcess(false);
	}

	public void EstablecerActivoColision(bool activo)
	{
		_activoColision = activo;
		CollisionLayer = (activo && !Muerto) ? 4u : 0u;
		CollisionMask = activo ? (1u | 4u) : 0u;
		if (!activo) SetPhysicsProcess(false);
		else if (Muerto || _timerStagger > 0.0f) SetPhysicsProcess(true);
	}

	public void AnimarIdle(float t)
	{
		if (Muerto || _timerStagger > 0.0f) return;
		float s = Mathf.Sin(t * VelAnim + Fase);
		if (EsTrabajador)
		{
			if (_brazoDer != null) _brazoDer.Rotation = new Vector3(-0.65f + s * 0.35f, 0.0f, 0.0f);
			if (_brazoIzq != null) _brazoIzq.Rotation = new Vector3(-0.45f - s * 0.20f, 0.0f, 0.0f);
		}
		else
		{
			if (_brazoDer != null) _brazoDer.Rotation = new Vector3(-0.18f + s * 0.14f, 0.0f, 0.0f);
		}
		if (_cabeza != null) _cabeza.Rotation = new Vector3(0.0f, Mathf.Sin(t * 0.9f + Fase) * 0.24f, 0.0f);
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false)
	{
		if (Muerto) return false;
		bool headshot = !esExplosion && (puntoImpacto.Y >= GlobalPosition.Y + 1.32f);
		float danoFinal = headshot ? dano * 2.2f : dano;
		Hp -= danoFinal;

		_mundo?.Gestor?.Audio?.ReproducirPanicoMultitud(0.88f, GlobalPosition);
		_mundo?.Gestor?.CrearPuffVfx(puntoImpacto, Vector3.Up * 1.1f + (impulso.LengthSquared() > 0.05f ? impulso.Normalized() * 1.4f : Vector3.Zero), 0.14f, 0.48f, 0.24f, new Color(0.88f, 0.12f, 0.10f, 0.90f), false);

		SetPhysicsProcess(true);
		if (Hp > 0.0f)
		{
			_timerStagger = 0.55f;
			if (_barraHpBg != null) _barraHpBg.Visible = true;
			if (_barraHp != null)
			{
				_barraHp.Visible = true;
				float frac = Mathf.Clamp(Hp / Mathf.Max(1.0f, HpMax), 0.06f, 1.0f);
				_barraHp.Scale = new Vector3(frac, 1.0f, 1.0f);
			}
			if (impulso.LengthSquared() > 0.05f)
			{
				Vector3 impClamped = impulso.LimitLength(8.5f);
				Velocity = new Vector3(impClamped.X, Mathf.Max(Velocity.Y, Mathf.Clamp(impClamped.Y * 0.45f, 0.5f, 3.2f)), impClamped.Z);
			}
			if (_brazoIzq != null) _brazoIzq.Rotation = new Vector3(-2.3f, 0.0f, 0.35f);
			if (_brazoDer != null) _brazoDer.Rotation = new Vector3(-2.3f, 0.0f, -0.35f);
			return false;
		}

		Muerto = true;
		CollisionLayer = 0;
		if (_barraHpBg != null) _barraHpBg.Visible = false;
		if (_barraHp != null) _barraHp.Visible = false;
		Vector3 impM = impulso.LengthSquared() > 0.05f ? impulso.LimitLength(esExplosion ? 13.0f : 7.5f) : (GlobalTransform.Basis.Z * 2.4f);
		Velocity = new Vector3(impM.X * 0.55f, esExplosion ? 3.8f : 1.6f, impM.Z * 0.55f);
		float signo = GD.Randf() > 0.5f ? 1.0f : -1.0f;
		_rotCaidaObjetivo = new Vector3(signo * Mathf.DegToRad(86.0f), 0.0f, (float)GD.RandRange(-0.22, 0.22));
		_mundo?.Gestor?.Audio?.ReproducirGolpeNpcSuelo(GlobalPosition, retrasoSeg: 0.18f);
		return true;
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!_activoColision) return;
		float dt = (float)delta;
		Vector3 v = Velocity;
		if (!IsOnFloor()) v.Y -= _gravedad * dt;
		else
		{
			v.Y = -0.25f;
			v.X = Mathf.MoveToward(v.X, 0.0f, 14.0f * dt);
			v.Z = Mathf.MoveToward(v.Z, 0.0f, 14.0f * dt);
		}
		Velocity = v;
		MoveAndSlide();

		if (!Muerto && IsOnFloor() && (v.X * v.X + v.Z * v.Z) > 0.16f)
		{
			_mundo?.Clima?.Nieve?.RegistrarPasoNieve(GetInstanceId(), GlobalPosition, new Vector3(v.X, 0.0f, v.Z), esProne: false);
		}

		if (Muerto)
		{
			if (_cuerpo != null)
			{
				_cuerpo.Rotation = _cuerpo.Rotation.Lerp(_rotCaidaObjetivo, Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f));
				_cuerpo.Position = _cuerpo.Position.Lerp(new Vector3(0.0f, 0.14f, 0.0f), Mathf.Clamp(dt * 11.0f, 0.0f, 1.0f));
			}
			if (IsOnFloor() && Velocity.LengthSquared() < 0.04f && _cuerpo != null && _cuerpo.Rotation.DistanceTo(_rotCaidaObjetivo) < 0.03f)
			{
				SetPhysicsProcess(false);
			}
			return;
		}

		if (_timerStagger > 0.0f)
		{
			_timerStagger = Mathf.Max(0.0f, _timerStagger - dt);
			if (_timerStagger <= 0.0f && IsOnFloor() && Velocity.LengthSquared() < 0.04f)
			{
				SetPhysicsProcess(false);
			}
		}
	}
}

public partial class HitosCoromotoManager : Node3D
{
	private Mundo _mundo;
	private Jugador _jugador;
	private ClimaMaracay _clima;
	private bool _esMovil;
	private float _visHito;
	private float _visDetalle;

	private readonly List<(Mundo.EdificioRegistro Reg, Node3D Nodo)> _vinculosEdificio = new();
	private readonly Dictionary<string, Texture2D> _cacheTex = new();
	private float _acumCheck = 0.0f;
	private float _tiempoNpc = 0.0f;

	// =========================================================================
	// ACCESOS INTERACTIVOS CON FÍSICA JOLT DIRECTA EN _PhysicsProcess
	// (Cada AnimatableBody3D es hijo directo de su raíz estática -> 0 colisionadores congelados!)
	// =========================================================================
	private enum TipoAccesoHito
	{
		PuertaVidrioPanaderia = 0,
		PortonNegroDobleAdentro = 1,
		PuertaPeatonalPortonAdentro = 2,
		SantaMariaCarpinteria = 3,
		PortonBlancoCorredizo521 = 4,
		PuertaBlancaAdentro521 = 5
	}

	private sealed class AccesoHito
	{
		public int Id;
		public TipoAccesoHito Tipo;
		public string EtiquetaAbrir;
		public string EtiquetaCerrar;
		public bool Abierta;
		public bool CerradaConLlave;
		public bool OverrideManualHorario;
		public float Progreso;
		public float Objetivo;

		// Cuerpos Jolt directos (SyncToPhysics = true, NUNCA bajo un Node3D rotado!)
		public AnimatableBody3D BodyA;
		public AnimatableBody3D BodyB;
		public Transform3D BaseTransformA;
		public Transform3D BaseTransformB;
		public float AngA;        // radianes al abrir en Y local
		public float AngB;        // radianes al abrir en Y local
		public float SlideDistX;  // desplazamiento en +X local (portón corredizo #521 hacia la derecha!)

		// Acoplamiento cinemático sin anidación de AnimatableBody3D (puerta incrustada en hoja derecha del portón negro)
		public AccesoHito AccesoPadre;
		public AccesoHito AccesoHijoDependiente;
		public Vector3 OffsetLocalEnPadre;

		// Santamaría enrollable
		public Node3D VisualSanta;
		public CollisionShape3D ColSanta;
		public float AltoSanta;

		public Action AlAbrir;
	}

	private readonly List<AccesoHito> _accesos = new();

	// Estado bajo demanda: Panadería (#517)
	private Mundo.EdificioRegistro _regPanaderia;
	private Vector2 _centroPanaderiaXZ;
	private Node3D _interiorPanaderia;
	private readonly List<NpcHitoInteractivo> _npcsPanaderia = new();
	private bool _panaderiaActiva = false;
	private bool _panaderiaPuertaAbierta = false;

	// Estado bajo demanda: Tu Casa Real (#519) + Carpintería (8:00 AM - 2:00 AM)
	private Mundo.EdificioRegistro _regCasa519;
	private Vector2 _centroCasa519XZ;
	private Node3D _interiorCasa519;
	private Node3D _exhibicionAceraCarpinteria;
	private Node3D _nodoCarpinteros;
	private readonly List<NpcHitoInteractivo> _npcsCarpinteria = new();
	private AccesoHito _santaCarpinteria;
	private bool _casa519Activa = false;
	private bool _casa519PuertaAbierta = false;
	private bool _carpinteriaHorarioAbierto = true;

	// Estado bajo demanda: Casa Muro Verde Menta (#521, portón blanco corredizo + puerta blanca)
	private Mundo.EdificioRegistro _regCasa521;
	private Vector2 _centroCasa521XZ;
	private Node3D _interiorCasa521;
	private bool _casa521Activa = false;
	private bool _casa521PuertaAbierta = false;

	public void Inicializar(Mundo mundo, Jugador jugador, ClimaMaracay clima, bool esMovil)
	{
		_mundo = mundo;
		_jugador = jugador;
		_clima = clima;
		_esMovil = esMovil;
		Name = "HitosCoromoto_Reales";
		_vinculosEdificio.Clear();
		_accesos.Clear();
		_npcsPanaderia.Clear();
		_npcsCarpinteria.Clear();

		bool esIntegrada = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		_visHito = _esMovil ? 210.0f : (esIntegrada ? 300.0f : 520.0f);
		_visDetalle = _esMovil ? 125.0f : (esIntegrada ? 190.0f : 340.0f);

		BibliotecaInteriores.AsegurarInicializado();

		ConstruirIglesiaCoromoto();
		ConstruirCasaRosadaEsquinaIglesia();
		ConstruirMuroCasaSeVende();
		ConstruirFetraragua();
		ConstruirCuadraCalleAragua();

		TelemetriaLive.Info("HITOS", $"Hitos reales + Panadería 3 caras + Tu Casa #519 (Smart TV 55\" VIP + Portón + Carpintería) + Casa #521 (Portón corredizo + Puerta blanca) listos ({_accesos.Count} accesos interactivos).");
	}

	// =========================================================================
	// INTERACCIÓN NATIVA CON [E] / BOTÓN TÁCTIL [USAR] DESDE Jugador.cs
	// =========================================================================
	private AccesoHito ResolverAcceso(Node col)
	{
		if (col == null) return null;
		Node cur = col;
		for (int i = 0; i < 3 && cur != null; i++)
		{
			if (cur.HasMeta("hito_acceso_id"))
			{
				int id = cur.GetMeta("hito_acceso_id").AsInt32();
				if (id >= 0 && id < _accesos.Count) return _accesos[id];
			}
			cur = cur.GetParent();
		}
		return null;
	}

	public bool AccesoRequierePalanca(Node col)
	{
		var acc = ResolverAcceso(col);
		return acc != null && acc.CerradaConLlave && !acc.Abierta;
	}

	public bool ForzarAccesoConPalanca(Node col, out string mensajeHud)
	{
		mensajeHud = "";
		var acc = ResolverAcceso(col);
		if (acc == null) return false;
		acc.CerradaConLlave = false;
		acc.Abierta = true;
		acc.Objetivo = 1.0f;
		acc.AlAbrir?.Invoke();
		mensajeHud = $"🔧 FORZADO CON PALANCA: {acc.EtiquetaAbrir}";
		return true;
	}

	public bool IntentarObtenerEtiquetaCollider(Node col, out string etiquetaLarga, out string botonCorto)
	{
		etiquetaLarga = "";
		botonCorto = "";
		var acc = ResolverAcceso(col);
		if (acc == null) return false;
		if (acc.CerradaConLlave && !acc.Abierta)
		{
			etiquetaLarga = $"🔒 FORZAR CON PALANCA · {acc.EtiquetaAbrir}";
			botonCorto = "FORZAR";
			return true;
		}
		etiquetaLarga = acc.Abierta ? acc.EtiquetaCerrar : acc.EtiquetaAbrir;
		botonCorto = acc.Abierta ? "CERRAR" : "ABRIR";
		return true;
	}

	public void NotificarExplosion(Vector3 centro, float radio)
	{
		void AplicarALista(List<NpcHitoInteractivo> lista, bool activa)
		{
			if (!activa) return;
			for (int i = 0; i < lista.Count; i++)
			{
				var npc = lista[i];
				if (npc == null || !IsInstanceValid(npc) || npc.Muerto) continue;
				Vector3 delta = npc.GlobalPosition - centro;
				float dist = delta.Length();
				if (dist <= Mathf.Max(4.5f, radio * 1.15f))
				{
					float falloff = Mathf.Clamp(1.0f - dist / Mathf.Max(5.0f, radio * 1.25f), 0.25f, 1.0f);
					Vector3 imp = (delta.LengthSquared() > 0.05f ? delta.Normalized() : Vector3.Up) * (12.0f * falloff) + Vector3.Up * 3.8f;
					npc.RecibirDano(120.0f * falloff, centro, imp, esExplosion: true);
				}
			}
		}
		AplicarALista(_npcsPanaderia, _panaderiaActiva);
		AplicarALista(_npcsCarpinteria, _casa519Activa && _carpinteriaHorarioAbierto);
	}

	public bool IntentarInteractuarCollider(Node col, out string mensajeHud)
	{
		mensajeHud = "";
		var acc = ResolverAcceso(col);
		if (acc == null) return false;

		acc.Abierta = !acc.Abierta;
		acc.Objetivo = acc.Abierta ? 1.0f : 0.0f;
		if (acc.Tipo == TipoAccesoHito.SantaMariaCarpinteria) acc.OverrideManualHorario = true;
		if (acc.Abierta) acc.AlAbrir?.Invoke();

		mensajeHud = acc.Abierta ? $"🔓 {acc.EtiquetaAbrir}" : $"🔒 {acc.EtiquetaCerrar}";
		return true;
	}

	// =========================================================================
	// FÍSICA DE PUERTAS Y PORTONES EN _PhysicsProcess (SYNC JOLT 100% GARANTIZADO)
	// =========================================================================
	public override void _PhysicsProcess(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
		for (int i = 0; i < _accesos.Count; i++)
		{
			var a = _accesos[i];
			if (Mathf.Abs(a.Progreso - a.Objetivo) <= 0.0008f) continue;

			float vel = a.Tipo switch
			{
				TipoAccesoHito.SantaMariaCarpinteria => 1.55f,
				TipoAccesoHito.PortonBlancoCorredizo521 => 1.35f,
				TipoAccesoHito.PortonNegroDobleAdentro => 2.15f,
				_ => 3.10f
			};
			a.Progreso = Mathf.MoveToward(a.Progreso, a.Objetivo, dt * vel);
			AplicarEstadoAcceso(a);
		}
	}

	// =========================================================================
	// LOOP VISUAL LIGERO: ANIMACIÓN NPCs + ACTIVACIÓN BAJO DEMANDA (AHORRO FPS)
	// =========================================================================
	public override void _Process(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);

		// 1. Animar NPCs ligeros ÚNICAMENTE cuando su local está activo bajo demanda!
		if (_panaderiaActiva || (_casa519Activa && _carpinteriaHorarioAbierto))
		{
			_tiempoNpc += dt;
			if (_panaderiaActiva) AnimarListaNpcs(_npcsPanaderia, _tiempoNpc);
			if (_casa519Activa && _carpinteriaHorarioAbierto) AnimarListaNpcs(_npcsCarpinteria, _tiempoNpc);
		}

		// 2. Evaluación periódica (cada 0.35s) de proximidad de avatar, horario Carpintería (8AM–2AM) y destrucción
		_acumCheck += dt;
		if (_acumCheck < 0.35f) return;
		_acumCheck = 0.0f;

		// Ocultar fachadas e interiores de edificios destruidos
		for (int i = _vinculosEdificio.Count - 1; i >= 0; i--)
		{
			var (reg, nodo) = _vinculosEdificio[i];
			if (nodo == null || !IsInstanceValid(nodo)) { _vinculosEdificio.RemoveAt(i); continue; }
			if (reg != null && reg.Destruido)
			{
				nodo.Visible = false;
				if (reg == _regPanaderia && _interiorPanaderia != null) { _interiorPanaderia.Visible = false; EstablecerColisionInterior(_interiorPanaderia, false); }
				if (reg == _regCasa519 && _interiorCasa519 != null) { _interiorCasa519.Visible = false; EstablecerColisionInterior(_interiorCasa519, false); }
				if (reg == _regCasa521 && _interiorCasa521 != null) { _interiorCasa521.Visible = false; EstablecerColisionInterior(_interiorCasa521, false); }
				_vinculosEdificio.RemoveAt(i);
			}
		}

		Vector2 jugXZ = (_jugador != null && IsInstanceValid(_jugador))
			? new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z)
			: new Vector2(-145.0f, -370.0f);

		// 2A. Activación bajo demanda: PANADERÍA (#517)
		if (_regPanaderia != null && !_regPanaderia.Destruido && _interiorPanaderia != null)
		{
			float distPan = jugXZ.DistanceTo(_centroPanaderiaXZ);
			bool quiereActiva = _panaderiaPuertaAbierta
				? distPan < 28.0f
				: (_panaderiaActiva ? distPan < 24.0f : distPan < 15.5f);

			if (quiereActiva != _panaderiaActiva)
			{
				_panaderiaActiva = quiereActiva;
				if (!quiereActiva) _panaderiaPuertaAbierta = false;
				_interiorPanaderia.Visible = _panaderiaActiva;
				EstablecerColisionInterior(_interiorPanaderia, _panaderiaActiva);
				_regPanaderia.InteriorActivo = _panaderiaActiva;
				_mundo?.ReconstruirChunk(_regPanaderia.Chunk);
			}
		}

		// 2B. Activación bajo demanda: TU CASA REAL #519 + CARPINTERÍA (horario 8:00 AM – 2:00 AM)
		if (_regCasa519 != null && !_regCasa519.Destruido && _interiorCasa519 != null)
		{
			float hora = _clima != null ? _clima.HoraDecimal : 12.0f;
			bool enHorario = (hora >= 8.0f || hora < 2.0f);
			if (enHorario != _carpinteriaHorarioAbierto)
			{
				_carpinteriaHorarioAbierto = enHorario;
				if (_santaCarpinteria != null && !_santaCarpinteria.OverrideManualHorario)
				{
					_santaCarpinteria.Abierta = enHorario;
					_santaCarpinteria.Objetivo = enHorario ? 1.0f : 0.0f;
				}
			}

			float distCasa = jugXZ.DistanceTo(_centroCasa519XZ);
			bool quiereCasa = _casa519PuertaAbierta
				? distCasa < 34.0f
				: (_casa519Activa ? distCasa < 30.0f : distCasa < 21.0f);

			if (quiereCasa != _casa519Activa)
			{
				_casa519Activa = quiereCasa;
				if (!quiereCasa) _casa519PuertaAbierta = false;
				_interiorCasa519.Visible = _casa519Activa;
				EstablecerColisionInterior(_interiorCasa519, _casa519Activa);
				_regCasa519.InteriorActivo = _casa519Activa;
				_mundo?.ReconstruirChunk(_regCasa519.Chunk);
				// Garantizar que los muebles de acera respeten el horario incluso justo al activar la casa
				bool verCarpSync = _casa519Activa && _carpinteriaHorarioAbierto;
				if (_exhibicionAceraCarpinteria != null)
				{
					_exhibicionAceraCarpinteria.Visible = verCarpSync;
					EstablecerColisionInterior(_exhibicionAceraCarpinteria, verCarpSync);
				}
				if (_nodoCarpinteros != null)
				{
					_nodoCarpinteros.Visible = verCarpSync;
					EstablecerColisionInterior(_nodoCarpinteros, verCarpSync);
				}
			}

			bool verCarpinteriaAbierta = _casa519Activa && _carpinteriaHorarioAbierto;
			if (_exhibicionAceraCarpinteria != null && _exhibicionAceraCarpinteria.Visible != verCarpinteriaAbierta)
			{
				_exhibicionAceraCarpinteria.Visible = verCarpinteriaAbierta;
				EstablecerColisionInterior(_exhibicionAceraCarpinteria, verCarpinteriaAbierta);
			}
			if (_nodoCarpinteros != null && _nodoCarpinteros.Visible != verCarpinteriaAbierta)
			{
				_nodoCarpinteros.Visible = verCarpinteriaAbierta;
				EstablecerColisionInterior(_nodoCarpinteros, verCarpinteriaAbierta);
			}
		}

		// 2C. Activación bajo demanda: CASA MURO VERDE MENTA (#521)
		if (_regCasa521 != null && !_regCasa521.Destruido && _interiorCasa521 != null)
		{
			float dist521 = jugXZ.DistanceTo(_centroCasa521XZ);
			bool quiere521 = _casa521PuertaAbierta
				? dist521 < 30.0f
				: (_casa521Activa ? dist521 < 26.0f : dist521 < 17.5f);

			if (quiere521 != _casa521Activa)
			{
				_casa521Activa = quiere521;
				if (!quiere521) _casa521PuertaAbierta = false;
				_interiorCasa521.Visible = _casa521Activa;
				EstablecerColisionInterior(_interiorCasa521, _casa521Activa);
				_regCasa521.InteriorActivo = _casa521Activa;
				_mundo?.ReconstruirChunk(_regCasa521.Chunk);
			}
		}
	}

	private static void EstablecerColisionInterior(Node raiz, bool activa)
	{
		if (raiz == null) return;
		uint mask = activa ? 1u : 0u;
		void Recorrer(Node n)
		{
			if (n is NpcHitoInteractivo npc)
			{
				npc.EstablecerActivoColision(activa);
				return;
			}
			if (n is CorotoReactivo cor)
			{
				if (cor.Destruido || cor.CargadoPorJugador) return;
				cor.CollisionLayer = mask;
				cor.CollisionMask = mask;
				return;
			}
			if (n is CollisionObject3D co)
			{
				co.CollisionLayer = mask;
				co.CollisionMask = mask;
			}
			foreach (Node ch in n.GetChildren()) Recorrer(ch);
		}
		Recorrer(raiz);
	}

	private static void AplicarEstadoAcceso(AccesoHito a)
	{
		float p = Mathf.SmoothStep(0.0f, 1.0f, a.Progreso);

		if (a.Tipo == TipoAccesoHito.SantaMariaCarpinteria)
		{
			if (a.VisualSanta != null)
			{
				// Al enrollarse por completo desaparece dentro del cajón superior (cero segunda barra azul colgando!)
				bool visibleLamina = p < 0.95f;
				a.VisualSanta.Visible = visibleLamina;
				if (visibleLamina)
				{
					float escY = Mathf.Lerp(1.0f, 0.03f, p);
					a.VisualSanta.Scale = new Vector3(1.0f, escY, 1.0f);
					a.VisualSanta.Position = new Vector3(0.0f, a.AltoSanta * (1.0f - escY), 0.0f);
				}
			}
			if (a.ColSanta != null) a.ColSanta.Disabled = p > 0.55f;
			return;
		}

		if (a.Tipo == TipoAccesoHito.PortonBlancoCorredizo521)
		{
			if (a.BodyA != null)
			{
				// Desliza horizontalmente hacia la DERECHA (+X local de BaseTransformA) visto de frente!
				a.BodyA.Transform = a.BaseTransformA * new Transform3D(Basis.Identity, new Vector3(a.SlideDistX * p, 0.0f, 0.0f));
			}
			return;
		}

		if (a.Tipo == TipoAccesoHito.PuertaPeatonalPortonAdentro && a.AccesoPadre != null)
		{
			AplicarEstadoPortonNegroConIncrustada(a.AccesoPadre, a);
			return;
		}

		if (a.Tipo == TipoAccesoHito.PortonNegroDobleAdentro && a.AccesoHijoDependiente != null)
		{
			AplicarEstadoPortonNegroConIncrustada(a, a.AccesoHijoDependiente);
			return;
		}

		if (a.BodyA != null)
			a.BodyA.Transform = a.BaseTransformA * new Transform3D(Basis.FromEuler(new Vector3(0.0f, a.AngA * p, 0.0f)), Vector3.Zero);
		if (a.BodyB != null)
			a.BodyB.Transform = a.BaseTransformB * new Transform3D(Basis.FromEuler(new Vector3(0.0f, a.AngB * p, 0.0f)), Vector3.Zero);
	}

	private static void AplicarEstadoPortonNegroConIncrustada(AccesoHito porton, AccesoHito puertaInc)
	{
		float pPorton = Mathf.SmoothStep(0.0f, 1.0f, porton.Progreso);
		float pInc = Mathf.SmoothStep(0.0f, 1.0f, puertaInc.Progreso);

		if (porton.BodyA != null)
		{
			porton.BodyA.Transform = porton.BaseTransformA * new Transform3D(Basis.FromEuler(new Vector3(0.0f, porton.AngA * pPorton, 0.0f)), Vector3.Zero);
		}
		Transform3D tDer = porton.BaseTransformB * new Transform3D(Basis.FromEuler(new Vector3(0.0f, porton.AngB * pPorton, 0.0f)), Vector3.Zero);
		if (porton.BodyB != null)
		{
			porton.BodyB.Transform = tDer;
		}
		if (puertaInc.BodyA != null)
		{
			// Acompaña exactamente a la hoja derecha Y además rota independientemente hacia ADENTRO (-Z local)!
			puertaInc.BodyA.Transform = tDer * new Transform3D(Basis.FromEuler(new Vector3(0.0f, puertaInc.AngA * pInc, 0.0f)), puertaInc.OffsetLocalEnPadre);
		}
	}

	private static void AnimarListaNpcs(List<NpcHitoInteractivo> lista, float t)
	{
		for (int i = 0; i < lista.Count; i++)
		{
			var n = lista[i];
			if (n == null || !IsInstanceValid(n)) continue;
			n.AnimarIdle(t);
		}
	}

	// =========================================================================
	// HELPERS DE BÚSQUEDA, TEXTURAS Y GEOMETRÍA SIN ESPEJADO
	// =========================================================================
	private Mundo.EdificioRegistro BuscarEdificioPorCentro(float cx, float cz, float maxRadio = 10.0f)
	{
		if (_mundo == null) return null;
		Mundo.EdificioRegistro mejor = null;
		float mejorD2 = maxRadio * maxRadio;
		foreach (var ed in _mundo.ObtenerTodosLosEdificios())
		{
			float dx = ed.CentroXZ.X - cx;
			float dz = ed.CentroXZ.Y - cz;
			float d2 = dx * dx + dz * dz;
			if (d2 < mejorD2) { mejorD2 = d2; mejor = ed; }
		}
		return mejor;
	}

	private Texture2D CargarTex(string archivo)
	{
		if (_cacheTex.TryGetValue(archivo, out var hit)) return hit;
		string resPath = $"res://texturas_hitos/{archivo}";
		Texture2D tex = null;
		if (ResourceLoader.Exists(resPath)) tex = ResourceLoader.Load<Texture2D>(resPath);
		if (tex == null)
		{
			string globalPath = ProjectSettings.GlobalizePath(resPath);
			if (FileAccess.FileExists(resPath) || System.IO.File.Exists(globalPath))
			{
				var img = new Image();
				if (img.Load(FileAccess.FileExists(resPath) ? resPath : globalPath) == Error.Ok)
				{
					img.GenerateMipmaps();
					tex = ImageTexture.CreateFromImage(img);
				}
			}
		}
		_cacheTex[archivo] = tex;
		return tex;
	}

	private StandardMaterial3D CrearMatTextura(
		string archivo,
		float roughness = 0.85f,
		bool alphaScissor = false,
		string normalArchivo = null,
		Vector3? uvScale = null,
		bool doubleSided = false)
	{
		var mat = new StandardMaterial3D
		{
			AlbedoTexture = CargarTex(archivo),
			Roughness = roughness,
			Metallic = 0.0f,
			CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
		};
		if (alphaScissor)
		{
			mat.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
			mat.AlphaScissorThreshold = 0.5f;
		}
		if (!string.IsNullOrEmpty(normalArchivo))
		{
			var nTex = CargarTex(normalArchivo);
			if (nTex != null) { mat.NormalEnabled = true; mat.NormalTexture = nTex; mat.NormalScale = 1.15f; }
		}
		if (uvScale.HasValue) mat.Uv1Scale = uvScale.Value;
		return mat;
	}

	private static StandardMaterial3D CrearMatColor(Color col, float roughness = 0.85f, float metallic = 0.0f, bool doubleSided = false, float emisionSuave = 0.0f)
	{
		var m = new StandardMaterial3D
		{
			AlbedoColor = col,
			Roughness = roughness,
			Metallic = metallic,
			CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
		};
		if (col.A < 0.99f) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		if (emisionSuave > 0.001f)
		{
			m.EmissionEnabled = true;
			m.Emission = new Color(col.R * 0.98f, col.G * 0.94f, col.B * 0.84f);
			m.EmissionEnergyMultiplier = emisionSuave;
		}
		return m;
	}

	private MeshInstance3D CrearPanelMuro(
		Node3D padre, string nombre, Vector3 centroBase, Vector3 outNormal,
		float ancho, float alto, Material mat, float visEnd, float tiltXRad = 0.0f, bool sombras = false)
	{
		Vector3 n = new Vector3(outNormal.X, 0.0f, outNormal.Z).Normalized();
		Vector3 right = Vector3.Up.Cross(n).Normalized();
		Basis basis = new Basis(right, Vector3.Up, n);
		if (Mathf.Abs(tiltXRad) > 0.0001f) basis = basis * Basis.FromEuler(new Vector3(tiltXRad, 0.0f, 0.0f));
		Vector3 posCentro = centroBase + basis.Y * (alto * 0.5f);
		var mi = new MeshInstance3D
		{
			Name = nombre,
			Mesh = new QuadMesh { Size = new Vector2(ancho, alto) },
			MaterialOverride = mat,
			Transform = new Transform3D(basis, posCentro),
			VisibilityRangeEnd = visEnd,
			CastShadow = sombras ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
		};
		padre.AddChild(mi);
		return mi;
	}

	private MeshInstance3D CrearCaja(
		Node3D padre, string nombre, Vector3 centro, Basis basis, Vector3 tam, Material mat,
		float visEnd, bool conColision = false, StaticBody3D cuerpoCol = null, bool sombras = false)
	{
		var mi = new MeshInstance3D
		{
			Name = nombre,
			Mesh = new BoxMesh { Size = tam },
			MaterialOverride = mat,
			Transform = new Transform3D(basis, centro),
			VisibilityRangeEnd = visEnd,
			CastShadow = sombras ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
		};
		padre.AddChild(mi);
		if (conColision && cuerpoCol != null)
		{
			cuerpoCol.AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = tam },
				Transform = new Transform3D(basis, centro),
			});
		}
		return mi;
	}

	private float Suelo(float x, float z) => _mundo != null ? _mundo.ObtenerAlturaSuelo(x, z) : 10.5f;

	private static bool BuscarAristaPorNormal(Mundo.EdificioRegistro ed, Vector2 normalDeseada, out Vector2 pIzq, out Vector2 pDer, out Vector2 outN, out float largo)
	{
		pIzq = Vector2.Zero; pDer = Vector2.Zero; outN = normalDeseada.Normalized(); largo = 0.0f;
		if (ed == null || ed.Footprint == null || ed.Footprint.Length < 3) return false;
		var fp = ed.Footprint;
		int n = fp.Length;
		float area2 = 0.0f;
		for (int i = 0; i < n; i++) area2 += fp[i].X * fp[(i + 1) % n].Y - fp[(i + 1) % n].X * fp[i].Y;
		float signCW = area2 >= 0.0f ? 1.0f : -1.0f;
		Vector2 nObj = normalDeseada.Normalized();
		float mejorScore = -1e9f;
		for (int i = 0; i < n; i++)
		{
			Vector2 a = fp[i]; Vector2 b = fp[(i + 1) % n];
			float len = a.DistanceTo(b);
			if (len < 3.0f) continue;
			Vector2 d = (b - a) / len;
			Vector2 nOut = new Vector2(d.Y * signCW, -d.X * signCW).Normalized();
			float dot = nOut.Dot(nObj);
			if (dot < 0.70f) continue;
			float score = dot * 10.0f + len;
			if (score > mejorScore)
			{
				mejorScore = score; outN = nOut; largo = len;
				Vector3 right3 = Vector3.Up.Cross(new Vector3(nOut.X, 0.0f, nOut.Y)).Normalized();
				Vector2 right2 = new Vector2(right3.X, right3.Z);
				if ((b - a).Dot(right2) >= 0.0f) { pIzq = a; pDer = b; } else { pIzq = b; pDer = a; }
			}
		}
		return largo > 0.0f;
	}

	private static void AddQuadToSurfaceTool(SurfaceTool st, Vector3 tl, Vector3 tr, Vector3 br, Vector3 bl, bool flipWinding = false)
	{
		Vector3 n = (bl - tl).Cross(tr - tl).Normalized();
		if (flipWinding) n = -n;
		void V(Vector3 p, Vector2 uv) { st.SetNormal(n); st.SetUV(uv); st.AddVertex(p); }
		if (!flipWinding)
		{
			V(tl, new Vector2(0, 0)); V(tr, new Vector2(1, 0)); V(br, new Vector2(1, 1));
			V(tl, new Vector2(0, 0)); V(br, new Vector2(1, 1)); V(bl, new Vector2(0, 1));
		}
		else
		{
			V(tl, new Vector2(0, 0)); V(br, new Vector2(1, 1)); V(tr, new Vector2(1, 0));
			V(tl, new Vector2(0, 0)); V(bl, new Vector2(0, 1)); V(br, new Vector2(1, 1));
		}
	}

	private NpcHitoInteractivo CrearNpcLigero(Node3D padre, Vector3 pos, float yawRad, Color colCamisa, Color colPant, Color colPiel, Color? colDelantal, bool gorroBlanco, bool esTrabajador, float fase)
	{
		var npc = new NpcHitoInteractivo { Name = $"NpcHito_{padre.Name}_{padre.GetChildCount()}" };
		padre.AddChild(npc);
		npc.Inicializar(_mundo, pos, yawRad, colCamisa, colPant, colPiel, colDelantal, gorroBlanco, esTrabajador, fase);
		return npc;
	}

	private CorotoReactivo ColocarCorotoMaderaHito(
		Node3D padre, string nombreDisplay, string rutaGlb, Vector3 posBaseLocal, float yawRad,
		Vector3 tamObjetivo, float masaKg, float hpMax, Material matOverride = null, int edificioId = 517)
	{
		var cor = new CorotoReactivo();
		padre.AddChild(cor);
		cor.Inicializar(edificioId, 0, TipoCoroto.MuebleMadera, nombreDisplay, rutaGlb ?? "", posBaseLocal, yawRad, tamObjetivo, masaKg, hpMax, _mundo?.Gestor, -1, matOverride);
		return cor;
	}

	private static void AplicarMaterialRecursivo(Node nodo, Material mat)
	{
		if (nodo == null || mat == null) return;
		if (nodo is MeshInstance3D mi) mi.MaterialOverride = mat;
		foreach (Node ch in nodo.GetChildren()) AplicarMaterialRecursivo(ch, mat);
	}

	private void ColocarModeloGlb(Node3D padre, string ruta, Vector3 pos, float yawRad, Vector3 tamObjetivo, Material matOverride = null, StaticBody3D cuerpoCol = null)
	{
		Node3D inst = BibliotecaInteriores.InstanciarNormalizado(ruta, tamObjetivo, pivoteBisagraIzq: false);
		if (inst == null) return;
		inst.Position = pos;
		inst.Rotation = new Vector3(0.0f, yawRad, 0.0f);
		if (matOverride != null) AplicarMaterialRecursivo(inst, matOverride);
		padre.AddChild(inst);

		if (cuerpoCol != null)
		{
			cuerpoCol.AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = tamObjetivo },
				Transform = new Transform3D(Basis.FromEuler(new Vector3(0.0f, yawRad, 0.0f)), pos + Vector3.Up * (tamObjetivo.Y * 0.5f))
			});
		}
	}

	// =========================================================================
	// 1. IGLESIA NUESTRA SEÑORA DE COROMOTO (#36 en c=(-94.24, -15.20))
	// =========================================================================
	private void ConstruirIglesiaCoromoto()
	{
		var reg = BuscarEdificioPorCentro(-94.24f, -15.20f, 12.0f);
		if (reg == null || !BuscarAristaPorNormal(reg, new Vector2(-1.0f, 0.0f), out var pIzq, out var pDer, out var outN2, out float ancho))
			return;

		var nodo = new Node3D { Name = "Hito_IglesiaCoromoto" };
		AddChild(nodo);
		_vinculosEdificio.Add((reg, nodo));
		var col = new StaticBody3D { Name = "Col_IglesiaAtrio", CollisionLayer = 1, CollisionMask = 1 };
		nodo.AddChild(col);

		Vector2 mid2 = (pIzq + pDer) * 0.5f;
		Vector3 outN = new Vector3(outN2.X, 0.0f, outN2.Y).Normalized();
		Vector3 right = Vector3.Up.Cross(outN).Normalized();
		Basis basisFrente = new Basis(right, Vector3.Up, outN);

		float ySuelo = Suelo(mid2.X, mid2.Y);
		float altoEdif = Mathf.Max(7.2f, reg.TopY - ySuelo);
		float altoFachada = Mathf.Max(altoEdif + 2.35f, ancho / 1.70f);

		var matIglesia = CrearMatTextura("iglesia_fachada_coromoto.png", roughness: 0.84f, alphaScissor: true, doubleSided: true);
		CrearPanelMuro(nodo, "FachadaReal_Iglesia", new Vector3(mid2.X, ySuelo - 0.05f, mid2.Y) + outN * 0.22f, outN, ancho + 0.30f, altoFachada, matIglesia, _visHito);

		var matGrisIglesia = CrearMatColor(new Color(0.56f, 0.60f, 0.64f), 0.88f);
		float hTri = altoFachada * 0.40f;
		float yBaseTri = ySuelo + altoFachada - hTri;
		for (int s = 0; s < 4; s++)
		{
			float frac = (s + 0.5f) / 4.0f;
			CrearCaja(nodo, $"FrontonRespaldo_{s}",
				new Vector3(mid2.X, yBaseTri + frac * hTri * 0.90f, mid2.Y) - outN * 0.28f,
				basisFrente, new Vector3(ancho * (1.0f - frac * 0.82f), hTri * 0.28f, 0.72f), matGrisIglesia, _visHito);
		}

		var matCruz = CrearMatColor(new Color(0.92f, 0.94f, 0.96f), 0.45f, 0.25f);
		Vector3 apexPos = new Vector3(mid2.X, ySuelo + altoFachada - 0.20f, mid2.Y) + outN * 0.16f;
		CrearCaja(nodo, "CruzV", apexPos + Vector3.Up * 0.75f, basisFrente, new Vector3(0.18f, 1.65f, 0.14f), matCruz, _visHito);
		CrearCaja(nodo, "CruzH", apexPos + Vector3.Up * 1.12f, basisFrente, new Vector3(0.95f, 0.18f, 0.14f), matCruz, _visHito);

		var matConcreto = CrearMatColor(new Color(0.72f, 0.72f, 0.70f), 0.90f);
		var matBalaustre = CrearMatColor(new Color(0.90f, 0.90f, 0.88f), 0.82f);
		var matHierro = CrearMatColor(new Color(0.10f, 0.11f, 0.13f), 0.55f, 0.45f);

		float largoRampa = 8.4f, anchoRampa = 5.4f;
		Vector3 rampaInicio = new Vector3(mid2.X, ySuelo, mid2.Y) + outN * 0.4f;
		Vector3 rampaFin = rampaInicio + outN * largoRampa;
		float yMedRampa = (ySuelo + Suelo(rampaFin.X, rampaFin.Z)) * 0.5f;

		CrearCaja(nodo, "RampaAcceso",
			(rampaInicio + rampaFin) * 0.5f + Vector3.Up * (yMedRampa - rampaInicio.Y + 0.08f),
			basisFrente, new Vector3(anchoRampa, 0.24f, largoRampa), matConcreto, _visDetalle, true, col);

		foreach (float lado in new[] { -1.0f, 1.0f })
		{
			Vector3 posBar = (rampaInicio + rampaFin) * 0.5f + right * (lado * (anchoRampa * 0.5f + 0.12f));
			posBar.Y = yMedRampa + 0.55f;
			CrearCaja(nodo, lado < 0 ? "BalaustradaIzq" : "BalaustradaDer", posBar, basisFrente, new Vector3(0.24f, 0.96f, largoRampa), matBalaustre, _visDetalle, true, col);
			CrearCaja(nodo, lado < 0 ? "PasamanoIzq" : "PasamanoDer", posBar + Vector3.Up * 0.50f, basisFrente, new Vector3(0.32f, 0.10f, largoRampa + 0.12f), matBalaustre, _visDetalle);

			Vector3 posFar = rampaInicio + outN * 1.4f + right * (lado * 3.25f);
			posFar.Y = ySuelo + 1.35f;
			CrearCaja(nodo, lado < 0 ? "FarolIzq" : "FarolDer", posFar, basisFrente, new Vector3(0.10f, 2.7f, 0.10f), matHierro, _visDetalle);
			CrearCaja(nodo, lado < 0 ? "LamparaIzq" : "LamparaDer", posFar + Vector3.Up * 1.42f, basisFrente, new Vector3(0.28f, 0.38f, 0.28f), CrearMatColor(new Color(1.0f, 0.92f, 0.72f), 0.3f), _visDetalle);
		}

		var nodoCerco = new Node3D { Name = "CercoPerimetral_Iglesia" };
		AddChild(nodoCerco);
		var colCerco = new StaticBody3D { Name = "Col_CercoIglesia", CollisionLayer = 1, CollisionMask = 1 };
		nodoCerco.AddChild(colCerco);

		var matMuroBlanco = CrearMatColor(new Color(0.91f, 0.91f, 0.89f), 0.88f);
		float xCercoBase = mid2.X - 16.0f;
		var tramos = new (float zA, float zB)[] { (-41.5f, -35.5f), (-29.5f, -17.3f), (-11.3f, 5.5f) };
		foreach (var (zA, zB) in tramos)
		{
			float len = zB - zA;
			float zMid = (zA + zB) * 0.5f;
			float xMid = xCercoBase - (zMid + 15.0f) * 0.045f;
			Vector3 posM = new Vector3(xMid, Suelo(xMid, zMid) + 0.58f, zMid);
			CrearCaja(nodoCerco, $"MuroIglesia_{zA:F0}", posM, basisFrente, new Vector3(len, 1.18f, 0.26f), matMuroBlanco, _visDetalle, true, colCerco);
			CrearCaja(nodoCerco, $"RejaSup_{zA:F0}", posM + Vector3.Up * 1.12f, basisFrente, new Vector3(len, 0.07f, 0.08f), matHierro, _visDetalle);
			CrearCaja(nodoCerco, $"RejaMed_{zA:F0}", posM + Vector3.Up * 0.72f, basisFrente, new Vector3(len, 0.05f, 0.06f), matHierro, _visDetalle);
			int nPil = Math.Max(2, Mathf.RoundToInt(len / 4.2f) + 1);
			for (int k = 0; k < nPil; k++)
			{
				float zp = Mathf.Lerp(zA, zB, k / (float)(nPil - 1));
				float xp = xCercoBase - (zp + 15.0f) * 0.045f;
				CrearCaja(nodoCerco, $"PilarIg_{zA:F0}_{k}", new Vector3(xp, Suelo(xp, zp) + 1.15f, zp), basisFrente, new Vector3(0.30f, 2.30f, 0.30f), matMuroBlanco, _visDetalle);
			}
			int nBar = Math.Max(3, Mathf.RoundToInt(len / (_esMovil ? 0.95f : 0.65f)));
			for (int b = 1; b < nBar; b++)
			{
				float zb = Mathf.Lerp(zA, zB, b / (float)nBar);
				float xb = xCercoBase - (zb + 15.0f) * 0.045f;
				CrearCaja(nodoCerco, $"Barrote_{zA:F0}_{b}", new Vector3(xb, Suelo(xb, zb) + 1.68f, zb), basisFrente, new Vector3(0.05f, 1.08f, 0.05f), matHierro, _visDetalle * 0.75f);
			}
		}
		float zPort = -32.5f, xPort = xCercoBase - (zPort + 15.0f) * 0.045f;
		CrearCaja(nodoCerco, "PortonNorteIglesia", new Vector3(xPort, Suelo(xPort, zPort) + 1.05f, zPort), basisFrente, new Vector3(5.8f, 2.10f, 0.14f), matHierro, _visDetalle, true, colCerco);
	}

	// =========================================================================
	// 2. CASA ROSADA ESQUINA IGLESIA (#908, Foto #07)
	// =========================================================================
	private void ConstruirCasaRosadaEsquinaIglesia()
	{
		var reg = BuscarEdificioPorCentro(-130.97f, -70.62f, 10.0f);
		if (reg == null || !BuscarAristaPorNormal(reg, new Vector2(-1.0f, 0.0f), out var pIzq, out var pDer, out var outN2, out float ancho))
			return;
		var nodo = new Node3D { Name = "Hito_CasaRosada_EsquinaIglesia" };
		AddChild(nodo);
		_vinculosEdificio.Add((reg, nodo));
		Vector2 mid2 = (pIzq + pDer) * 0.5f;
		Vector3 outN = new Vector3(outN2.X, 0.0f, outN2.Y).Normalized();
		float yS = Suelo(mid2.X, mid2.Y);
		CrearPanelMuro(nodo, "Fachada_CasaRosada", new Vector3(mid2.X, yS - 0.05f, mid2.Y) + outN * 0.18f, outN, Mathf.Min(ancho, 15.0f), Mathf.Clamp(reg.TopY - yS, 3.6f, 4.6f), CrearMatTextura("casa_rosada_porton_blanco.jpg", 0.85f), _visDetalle);
	}

	// =========================================================================
	// 3. MURO PERIMETRAL PARCELA "SE VENDE TERRENO" (Sur de Fetraragua, Fotos #08-#10)
	// =========================================================================
	private void ConstruirMuroCasaSeVende()
	{
		var nodo = new Node3D { Name = "Hito_MuroCasaSeVende" };
		AddChild(nodo);
		var col = new StaticBody3D { Name = "Col_MuroSeVende", CollisionLayer = 1, CollisionMask = 1 };
		nodo.AddChild(col);

		static float XAceraEsteColon(float z) => -162.9f + (z + 372.5f) * (11.4f / 149.7f) + 6.4f;
		Vector2 pNorte = new Vector2(XAceraEsteColon(-250.5f), -250.5f);
		Vector2 pSur = new Vector2(XAceraEsteColon(-220.5f), -220.5f);
		Vector2 dir2 = (pSur - pNorte).Normalized();
		Vector3 outN = new Vector3(-dir2.Y, 0.0f, dir2.X).Normalized();
		Basis basisMuro = new Basis(Vector3.Up.Cross(outN).Normalized(), Vector3.Up, outN);

		var matSeVende = CrearMatTextura("muro_se_vende_puerta.jpg", 0.90f, normalArchivo: "muro_blanco_ladrillo_normal.png");
		var matBlancoLad = CrearMatTextura("muro_blanco_ladrillo_albedo.jpg", 0.92f, normalArchivo: "muro_blanco_ladrillo_normal.png");
		var matBase = CrearMatColor(new Color(0.84f, 0.83f, 0.79f), 0.92f);

		for (int i = 0; i < 3; i++)
		{
			Vector2 a = pNorte.Lerp(pSur, i / 3.0f);
			Vector2 b = pNorte.Lerp(pSur, (i + 1) / 3.0f);
			Vector2 mid = (a + b) * 0.5f;
			float len = a.DistanceTo(b), yS = Suelo(mid.X, mid.Y), alto = 2.85f;
			CrearCaja(nodo, $"MuroSeVendeCuerpo_{i}", new Vector3(mid.X, yS + alto * 0.5f, mid.Y) - outN * 0.18f, basisMuro, new Vector3(len, alto, 0.34f), matBase, _visHito, true, col);
			CrearPanelMuro(nodo, $"MuroSeVendeCara_{i}", new Vector3(mid.X, yS - 0.02f, mid.Y) + outN * 0.02f, outN, len, alto, (i == 1) ? matSeVende : matBlancoLad, _visHito);
		}
	}

	// =========================================================================
	// 4. FETRARAGUA (#82 Edificio Azul/Crema + #34 Salón de Eventos + Valla #16 + Cerco)
	// =========================================================================
	private void ConstruirFetraragua()
	{
		var regSur = BuscarEdificioPorCentro(-116.92f, -261.47f, 12.0f);
		if (regSur != null && BuscarAristaPorNormal(regSur, new Vector2(-1.0f, 0.0f), out var sIzq, out var sDer, out var sOutN2, out float sAncho))
		{
			var nodoSur = new Node3D { Name = "Hito_Fetraragua_EdificioAzul" };
			AddChild(nodoSur);
			_vinculosEdificio.Add((regSur, nodoSur));

			Vector2 mid = (sIzq + sDer) * 0.5f;
			Vector3 outN = new Vector3(sOutN2.X, 0.0f, sOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y), altoTot = Mathf.Max(10.5f, regSur.TopY - yS), altoAzul = 4.15f;

			var matAzul = CrearMatColor(new Color(0.05f, 0.52f, 0.96f), 0.78f);
			var matCrema = CrearMatColor(new Color(0.92f, 0.87f, 0.73f), 0.86f);
			var matVent = CrearMatColor(new Color(0.18f, 0.24f, 0.30f), 0.25f, 0.35f);
			var matMarco = CrearMatColor(new Color(0.78f, 0.81f, 0.84f), 0.45f, 0.40f);

			CrearPanelMuro(nodoSur, "PB_Azul", new Vector3(mid.X, yS - 0.1f, mid.Y) + outN * 0.16f, outN, sAncho + 0.15f, altoAzul, matAzul, _visHito);
			CrearPanelMuro(nodoSur, "PB_VentIzq", new Vector3(mid.X, yS + 1.35f, mid.Y) + outN * 0.22f - right * (sAncho * 0.28f), outN, sAncho * 0.32f, 1.45f, matMarco, _visDetalle);
			CrearPanelMuro(nodoSur, "PB_VentDer", new Vector3(mid.X, yS + 1.35f, mid.Y) + outN * 0.22f + right * (sAncho * 0.28f), outN, sAncho * 0.34f, 1.45f, matMarco, _visDetalle);
			CrearPanelMuro(nodoSur, "PisosSup_Crema", new Vector3(mid.X, yS + altoAzul - 0.05f, mid.Y) + outN * 0.15f, outN, sAncho + 0.15f, Mathf.Max(4.0f, altoTot - altoAzul), matCrema, _visHito);
			for (int fl = 0; fl < 2; fl++)
			{
				float yV = yS + altoAzul + 1.15f + fl * 3.15f;
				if (yV + 1.6f > yS + altoTot) break;
				CrearPanelMuro(nodoSur, $"VentanaCorrida_{fl}", new Vector3(mid.X, yV, mid.Y) + outN * 0.22f, outN, sAncho * 0.86f, 1.55f, matVent, _visHito);
				CrearCaja(nodoSur, $"Alfeizar_{fl}", new Vector3(mid.X, yV - 0.06f, mid.Y) + outN * 0.26f, basis, new Vector3(sAncho * 0.88f, 0.12f, 0.14f), matMarco, _visDetalle);
			}
		}

		var regSalon = BuscarEdificioPorCentro(-118.80f, -297.36f, 14.0f);
		if (regSalon != null && BuscarAristaPorNormal(regSalon, new Vector2(-1.0f, 0.0f), out var fIzq, out var fDer, out var fOutN2, out float fAncho))
		{
			var nodoSalon = new Node3D { Name = "Hito_Fetraragua_SalonEventos" };
			AddChild(nodoSalon);
			_vinculosEdificio.Add((regSalon, nodoSalon));
			var colSalon = new StaticBody3D { Name = "Col_FetraraguaSalon", CollisionLayer = 1, CollisionMask = 1 };
			nodoSalon.AddChild(colSalon);

			Vector2 mid = (fIzq + fDer) * 0.5f;
			Vector3 outN = new Vector3(fOutN2.X, 0.0f, fOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y), alto = Mathf.Max(7.5f, regSalon.TopY - yS);

			var matBlanco = CrearMatColor(new Color(0.92f, 0.93f, 0.94f), 0.82f);
			var matAzulF = CrearMatColor(new Color(0.06f, 0.45f, 0.86f), 0.72f);
			var matCremaC = CrearMatColor(new Color(0.93f, 0.90f, 0.80f), 0.84f);
			var matCeleste = CrearMatColor(new Color(0.32f, 0.72f, 0.92f), 0.60f, 0.30f);

			CrearPanelMuro(nodoSalon, "Salon_BaseBlanca", new Vector3(mid.X, yS - 0.1f, mid.Y) + outN * 0.16f, outN, fAncho, 3.3f, matBlanco, _visHito);
			CrearPanelMuro(nodoSalon, "Salon_FranjaAzul", new Vector3(mid.X, yS + 3.2f, mid.Y) + outN * 0.17f, outN, fAncho, 2.2f, matAzulF, _visHito);
			CrearPanelMuro(nodoSalon, "Salon_ClaraboyaCrema", new Vector3(mid.X, yS + 5.4f, mid.Y) + outN * 0.16f, outN, fAncho, Mathf.Max(2.2f, alto - 5.4f), matCremaC, _visHito);
			for (int k = 0; k < 12; k++)
			{
				float u = -0.45f + (k / 11.0f) * 0.90f;
				CrearPanelMuro(nodoSalon, $"Salon_Rayas_{k}", new Vector3(mid.X, yS + 3.22f, mid.Y) + outN * 0.21f + right * (u * fAncho), outN, 1.15f, 2.16f, matBlanco, _visDetalle);
			}
			CrearCaja(nodoSalon, "ToldoBlancoEventos", new Vector3(mid.X, yS + 3.25f, mid.Y) + outN * 1.85f, basis, new Vector3(7.4f, 0.85f, 3.6f), matBlanco, _visDetalle, true, colSalon);
			CrearCaja(nodoSalon, "BarandaCelesteAcceso", new Vector3(mid.X, yS + 0.65f, mid.Y) + outN * 8.5f - right * 4.0f, basis, new Vector3(0.14f, 1.15f, 10.5f), matCeleste, _visDetalle, true, colSalon);
		}

		var nodoCercoF = new Node3D { Name = "Hito_Fetraragua_VallaYCerco" };
		AddChild(nodoCercoF);
		var colCercoF = new StaticBody3D { Name = "Col_FetraraguaCerco", CollisionLayer = 1, CollisionMask = 1 };
		nodoCercoF.AddChild(colCercoF);
		// Malla ciclón de alambre: detiene personas/motos/carros (capa 1) PERO deja pasar disparos limpiamente!
		var colMallaFetra = new StaticBody3D { Name = "Col_FetraraguaMalla", CollisionLayer = 1, CollisionMask = 1 };
		colMallaFetra.SetMeta("es_malla_permeable_balas", true);
		nodoCercoF.AddChild(colMallaFetra);

		static float XCercoFetra(float z) => -162.9f + (z + 372.5f) * (11.4f / 149.7f) + 6.8f;
		Vector2 pfN = new Vector2(XCercoFetra(-322.0f), -322.0f), pfS = new Vector2(XCercoFetra(-252.0f), -252.0f);
		Vector2 fDir = (pfS - pfN).Normalized();
		Vector3 fOut = new Vector3(-fDir.Y, 0.0f, fDir.X).Normalized();
		Vector3 fRight = Vector3.Up.Cross(fOut).Normalized();
		Basis basisCerco = new Basis(fRight, Vector3.Up, fOut);

		var matPoste = CrearMatColor(new Color(0.58f, 0.60f, 0.62f), 0.55f, 0.45f);
		var matMalla = CrearMatColor(new Color(0.52f, 0.54f, 0.56f, 0.35f), 0.65f, 0.35f, doubleSided: true);

		float zValla = -306.5f, xValla = XCercoFetra(zValla), yValla = Suelo(xValla, zValla);
		CrearCaja(nodoCercoF, "VallaFetra_Marco", new Vector3(xValla, yValla + 3.05f, zValla) - fOut * 0.06f, basisCerco, new Vector3(4.95f, 2.50f, 0.10f), CrearMatColor(new Color(0.75f, 0.77f, 0.79f), 0.75f, 0.25f), _visHito, true, colCercoF);
		CrearPanelMuro(nodoCercoF, "VallaFetra_ArteReal", new Vector3(xValla, yValla + 1.82f, zValla) + fOut * 0.01f, fOut, 4.88f, 2.44f, CrearMatTextura("fetraragua_valla.jpg", 0.42f), _visHito);
		foreach (float sx in new[] { -1.85f, 1.85f })
			CrearCaja(nodoCercoF, sx < 0 ? "VallaPosteIzq" : "VallaPosteDer", new Vector3(xValla, yValla + 1.80f, zValla) + fRight * sx - fOut * 0.08f, basisCerco, new Vector3(0.12f, 3.60f, 0.12f), matPoste, _visDetalle, true, colCercoF);

		foreach (var (zA, zB) in new (float, float)[] { (-322.0f, -301.0f), (-293.0f, -252.0f) })
		{
			float len = zB - zA, zM = (zA + zB) * 0.5f, xM = XCercoFetra(zM), yM = Suelo(xM, zM);
			CrearCaja(nodoCercoF, $"CercoFetraTubo_{zA:F0}", new Vector3(xM, yM + 2.15f, zM), basisCerco, new Vector3(len, 0.08f, 0.08f), matPoste, _visDetalle);
			CrearCaja(nodoCercoF, $"CercoFetraMalla_{zA:F0}", new Vector3(xM, yM + 1.08f, zM), basisCerco, new Vector3(len, 2.12f, 0.06f), matMalla, _visDetalle * 0.85f, true, colMallaFetra);
			int nP = Math.Max(2, Mathf.RoundToInt(len / 4.8f) + 1);
			for (int k = 0; k < nP; k++)
			{
				float zp = Mathf.Lerp(zA, zB, k / (float)(nP - 1)), xp = XCercoFetra(zp);
				CrearCaja(nodoCercoF, $"PosteFetra_{zA:F0}_{k}", new Vector3(xp, Suelo(xp, zp) + 1.10f, zp), basisCerco, new Vector3(0.09f, 2.20f, 0.09f), matPoste, _visDetalle, true, colCercoF);
			}
		}
	}

	// =========================================================================
	// 5. CUADRA CALLE ARAGUA: PANADERÍA #517 + TU CASA #519 (VIP TV + CARPINTERÍA) + CASA VERDE MENTA #521
	// =========================================================================
	private void ConstruirCuadraCalleAragua()
	{
		ConstruirPanaderiaMansionDelTrigo();
		ConstruirCasa519YCarpinteria();
		ConstruirCasaVerdeMenta521();
	}

	// =========================================================================
	// 5A. PANADERÍA LA NUEVA MANSIÓN DEL TRIGO IV (#517):
	//     Techo 3 caras unidas en chaflán 45° + Vidrios transparentes + 2 Puertas de vidrio + Interior sellado bajo demanda
	// =========================================================================
	private void ConstruirPanaderiaMansionDelTrigo()
	{
		var regPan = BuscarEdificioPorCentro(-149.74f, -393.37f, 8.0f);
		if (regPan == null || !BuscarAristaPorNormal(regPan, new Vector2(0.0f, 1.0f), out var pIzq, out var pDer, out var sOutN2, out float anchoPan))
			return;
		if (!BuscarAristaPorNormal(regPan, new Vector2(-1.0f, 0.0f), out var wIzq, out var wDer, out var wOutN2, out _))
			return;

		_regPanaderia = regPan;
		Vector2 midS = (pIzq + pDer) * 0.5f;
		_centroPanaderiaXZ = midS;

		var nodoPan = new Node3D { Name = "Hito_Panaderia_MansionDelTrigoIV" };
		AddChild(nodoPan);
		_vinculosEdificio.Add((regPan, nodoPan));
		var colPan = new StaticBody3D { Name = "Col_Panaderia", CollisionLayer = 1, CollisionMask = 1 };
		nodoPan.AddChild(colPan);

		Vector3 nS = new Vector3(sOutN2.X, 0.0f, sOutN2.Y).Normalized(); // Sur (+Z)
		Vector3 uS = Vector3.Up.Cross(nS).Normalized();                  // Este (+X)
		Basis basisSur = new Basis(uS, Vector3.Up, nS);

		Vector3 nW = new Vector3(wOutN2.X, 0.0f, wOutN2.Y).Normalized(); // Oeste (-X)
		Vector3 uWSouth = Vector3.Up.Cross(nW).Normalized();             // Sur (+Z)
		Vector3 uWNorth = -uWSouth;                                      // Norte (-Z)
		Basis basisOeste = new Basis(uWSouth, Vector3.Up, nW);

		float yS = Suelo(midS.X, midS.Y);
		Vector3 esqSW = new Vector3(pIzq.X, yS, pIzq.Y);

		// 1) TECHO / MARQUESINA ENVOLVENTE DE 3 CARAS UNIDAS EN CHAFLÁN 45° 100% POR FUERA DE LA ESQUINA DEL EDIFICIO
		// (Cero columnas/muros atravesando el letrero CHARCUTERIA / TRIGO IV c.a. / RIF J 31293164-7!)
		float yBotT = yS + 2.86f;
		float yTopT = yS + 4.54f;
		float salTop = 1.12f;
		float salBot = 1.96f;
		const float Sqrt2 = 1.41421356f;
		float kTop = 0.56f * Sqrt2; // 0.792m -> centro diagonal a +0.56m POR FUERA de la esquina 90°!
		float kBot = 1.32f * Sqrt2; // 1.867m -> pendiente uniforme de ~25° en las 3 caras sin huecos!

		Vector3 t0 = esqSW + uWNorth * 8.20f + nW * salTop; t0.Y = yTopT;
		Vector3 t1 = esqSW + uWNorth * (salTop - kTop) + nW * salTop; t1.Y = yTopT;
		Vector3 t2 = esqSW + uS * (salTop - kTop) + nS * salTop; t2.Y = yTopT;
		Vector3 t3 = esqSW + uS * (anchoPan + 0.15f) + nS * salTop; t3.Y = yTopT;

		Vector3 bot0 = esqSW + uWNorth * 8.20f + nW * salBot; bot0.Y = yBotT;
		Vector3 bot1 = esqSW + uWNorth * (salBot - kBot) + nW * salBot; bot1.Y = yBotT;
		Vector3 bot2 = esqSW + uS * (salBot - kBot) + nS * salBot; bot2.Y = yBotT;
		Vector3 bot3 = esqSW + uS * (anchoPan + 0.15f) + nS * salBot; bot3.Y = yBotT;

		// Respaldo pegado al muro para cerrar herméticamente techo superior y plafón inferior
		Vector3 wt0 = esqSW + uWNorth * 8.20f - nW * 0.12f; wt0.Y = yTopT;
		Vector3 wtC = esqSW - nW * 0.12f - nS * 0.12f; wtC.Y = yTopT;
		Vector3 wt3 = esqSW + uS * (anchoPan + 0.15f) - nS * 0.12f; wt3.Y = yTopT;

		Vector3 w0 = new Vector3(wt0.X, yBotT, wt0.Z);
		Vector3 wC = new Vector3(wtC.X, yBotT, wtC.Z);
		Vector3 w3 = new Vector3(wt3.X, yBotT, wt3.Z);

		MeshInstance3D CrearCaraMarquesina(string nm, Vector3 tl, Vector3 tr, Vector3 br, Vector3 bl, Material mat)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			AddQuadToSurfaceTool(st, tl, tr, br, bl);
			var mi = new MeshInstance3D { Name = nm, Mesh = st.Commit(), MaterialOverride = mat, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			nodoPan.AddChild(mi);
			return mi;
		}

		CrearCaraMarquesina("Marquesina_CaraOeste", t0, t1, bot1, bot0, CrearMatTextura("panaderia_toldo_oeste.jpg", 0.72f, doubleSided: true));
		CrearCaraMarquesina("Marquesina_CaraDiagonal", t1, t2, bot2, bot1, CrearMatTextura("panaderia_toldo_chaflan.jpg", 0.72f, doubleSided: true));
		CrearCaraMarquesina("Marquesina_CaraSur", t2, t3, bot3, bot2, CrearMatTextura("panaderia_toldo_frente.jpg", 0.72f, doubleSided: true));

		var matSoffit = CrearMatColor(new Color(0.24f, 0.14f, 0.11f), 0.85f, doubleSided: true);
		var matTejaRoja = CrearMatColor(new Color(0.56f, 0.19f, 0.12f), 0.82f, doubleSided: true);
		var stSof = new SurfaceTool();
		stSof.Begin(Mesh.PrimitiveType.Triangles);
		AddQuadToSurfaceTool(stSof, bot0, bot1, wC, w0);
		AddQuadToSurfaceTool(stSof, bot1, bot2, wC, wC);
		AddQuadToSurfaceTool(stSof, bot2, bot3, w3, wC);
		nodoPan.AddChild(new MeshInstance3D { Name = "Marquesina_PlafonInferior", Mesh = stSof.Commit(), MaterialOverride = matSoffit, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var stTechoTop = new SurfaceTool();
		stTechoTop.Begin(Mesh.PrimitiveType.Triangles);
		AddQuadToSurfaceTool(stTechoTop, wt0, wtC, t1, t0);
		AddQuadToSurfaceTool(stTechoTop, t1, t2, wtC, wtC);
		AddQuadToSurfaceTool(stTechoTop, wtC, wt3, t3, t2);
		nodoPan.AddChild(new MeshInstance3D { Name = "Marquesina_TechoSuperior", Mesh = stTechoTop.Commit(), MaterialOverride = matTejaRoja, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var stTapas = new SurfaceTool();
		stTapas.Begin(Mesh.PrimitiveType.Triangles);
		AddQuadToSurfaceTool(stTapas, t0, wt0, w0, bot0);
		AddQuadToSurfaceTool(stTapas, wt3, t3, bot3, w3);
		nodoPan.AddChild(new MeshInstance3D { Name = "Marquesina_Tapas", Mesh = stTapas.Commit(), MaterialOverride = matTejaRoja, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// 2) FACHADA FRONTAL CON VIDRIOS TRANSPARENTES + 2 PUERTAS DE VIDRIO TRANSPARENTES + PILARES PIEDRA LAJA
		var matPiedra = CrearMatTextura("piedra_laja_maracay_albedo.jpg", 0.88f, normalArchivo: "piedra_laja_maracay_normal.png", uvScale: new Vector3(2.2f, 1.2f, 1.0f));
		var matVerdeMarco = CrearMatColor(new Color(0.11f, 0.50f, 0.23f), 0.48f, 0.18f);
		var matVidrioTransp = CrearMatColor(new Color(0.68f, 0.88f, 0.92f, 0.24f), 0.12f, 0.15f, doubleSided: true);
		var matBannerJamon = CrearMatTextura("panaderia_banner_jamon.jpg", 0.52f, doubleSided: true);
		var matFrisoBlanco = CrearMatColor(new Color(0.92f, 0.91f, 0.88f), 0.88f);

		foreach (float u in new[] { -0.46f, -0.16f, 0.16f, 0.46f })
		{
			CrearCaja(nodoPan, $"PilarPiedra_{u:F2}",
				new Vector3(midS.X, yS + 1.42f, midS.Y) + nS * 0.14f + uS * (u * anchoPan),
				basisSur, new Vector3(0.58f, 2.84f, 0.32f), matPiedra, _visHito, true, colPan);
		}
		float anchoCentro = anchoPan * 0.27f;
		CrearCaja(nodoPan, "ZocaloCentroPiedra", new Vector3(midS.X, yS + 0.36f, midS.Y) + nS * 0.12f, basisSur, new Vector3(anchoCentro, 0.76f, 0.24f), matPiedra, _visDetalle, true, colPan);
		CrearPanelMuro(nodoPan, "VidrioCentroTransp", new Vector3(midS.X, yS + 0.72f, midS.Y) + nS * 0.12f, nS, anchoCentro, 2.02f, matVidrioTransp, _visHito);
		CrearPanelMuro(nodoPan, "BannerPanDeJamon", new Vector3(midS.X, yS + 0.82f, midS.Y) + nS * 0.18f, nS, Mathf.Min(2.05f, anchoCentro * 0.92f), 1.65f, matBannerJamon, _visDetalle);

		// Dintel verde + cierre superior sólido hasta TechoPan (alineado al ras sin sobresalir hacia la esquina del letrero!)
		CrearCaja(nodoPan, "DintelVerdePanaderia", new Vector3(midS.X, yS + 2.74f, midS.Y) + nS * 0.14f, basisSur, new Vector3(anchoPan, 0.16f, 0.28f), matVerdeMarco, _visDetalle, true, colPan);
		CrearCaja(nodoPan, "DintelSuperiorPanaderia", new Vector3(midS.X, yS + 3.28f, midS.Y) + nS * 0.10f, basisSur, new Vector3(anchoPan, 0.98f, 0.26f), matFrisoBlanco, _visHito, true, colPan);

		// 2 PUERTAS DE VIDRIO TRANSPARENTES OPERABLES CON [E] (AnimatableBody3D directo bajo nodoPan!)
		void CrearVanoVidrioConPuerta(string sufijo, float uCentro, float dirApertura)
		{
			float anchoVano = anchoPan * 0.25f;
			float anchoPuerta = 1.12f;
			float altoPuerta = 2.42f;
			Vector3 posVano = new Vector3(midS.X, yS, midS.Y) + nS * 0.12f + uS * (uCentro * anchoPan);

			float anchoFijo = Mathf.Max(0.45f, anchoVano - anchoPuerta);
			Vector3 posFijo = posVano + uS * (-dirApertura * (anchoPuerta * 0.5f));
			CrearCaja(nodoPan, $"ZocaloFijo_{sufijo}", posFijo + Vector3.Up * 0.34f, basisSur, new Vector3(anchoFijo + 0.06f, 0.72f, 0.22f), matPiedra, _visDetalle, true, colPan);
			CrearPanelMuro(nodoPan, $"VidrioFijo_{sufijo}", posFijo + Vector3.Up * 0.68f, nS, anchoFijo + 0.04f, 2.02f, matVidrioTransp, _visHito);
			// Cierre dintel sobre puerta (2.42 .. 2.74)
			Vector3 posPuertaCentro = posVano + uS * (dirApertura * (anchoFijo * 0.5f));
			CrearCaja(nodoPan, $"TransomPuerta_{sufijo}", posPuertaCentro + Vector3.Up * 2.58f, basisSur, new Vector3(anchoPuerta + 0.06f, 0.34f, 0.16f), matVerdeMarco, _visDetalle, true, colPan);

			Vector3 posBisagra = posPuertaCentro - uS * (anchoPuerta * 0.5f);
			Transform3D baseXf = new Transform3D(basisSur, posBisagra);

			var cuerpo = new AnimatableBody3D
			{
				Name = $"BodyPuertaVidrio_{sufijo}",
				Transform = baseXf,
				SyncToPhysics = true
			};
			int accId = _accesos.Count;
			cuerpo.SetMeta("hito_acceso_id", accId);
			nodoPan.AddChild(cuerpo);

			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, altoPuerta, 0.07f) }, Position = new Vector3(0.04f, altoPuerta * 0.5f, 0.0f), MaterialOverride = matVerdeMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, altoPuerta, 0.07f) }, Position = new Vector3(anchoPuerta - 0.04f, altoPuerta * 0.5f, 0.0f), MaterialOverride = matVerdeMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoPuerta, 0.10f, 0.07f) }, Position = new Vector3(anchoPuerta * 0.5f, altoPuerta - 0.05f, 0.0f), MaterialOverride = matVerdeMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoPuerta, 0.20f, 0.07f) }, Position = new Vector3(anchoPuerta * 0.5f, 0.10f, 0.0f), MaterialOverride = matVerdeMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoPuerta - 0.14f, altoPuerta - 0.28f, 0.025f) }, Position = new Vector3(anchoPuerta * 0.5f, altoPuerta * 0.5f + 0.04f, 0.0f), MaterialOverride = matVidrioTransp, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.36f, 0.14f) }, Position = new Vector3(anchoPuerta - 0.13f, 1.12f, 0.0f), MaterialOverride = CrearMatColor(new Color(0.85f, 0.87f, 0.90f), 0.30f, 0.75f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			cuerpo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(anchoPuerta, altoPuerta, 0.10f) }, Position = new Vector3(anchoPuerta * 0.5f, altoPuerta * 0.5f, 0.0f) });

			_accesos.Add(new AccesoHito
			{
				Id = accId,
				Tipo = TipoAccesoHito.PuertaVidrioPanaderia,
				EtiquetaAbrir = "ABRIR PUERTA PANADERÍA",
				EtiquetaCerrar = "CERRAR PUERTA PANADERÍA",
				BodyA = cuerpo,
				BaseTransformA = baseXf,
				AngA = Mathf.DegToRad(94.0f), // Abre hacia ADENTRO (-Z local)
				AlAbrir = () =>
				{
					_panaderiaPuertaAbierta = true;
					if (!_panaderiaActiva && _regPanaderia != null && !_regPanaderia.Destruido && _interiorPanaderia != null)
					{
						_panaderiaActiva = true;
						_interiorPanaderia.Visible = true;
						EstablecerColisionInterior(_interiorPanaderia, true);
						_regPanaderia.InteriorActivo = true;
						_mundo?.ReconstruirChunk(_regPanaderia.Chunk);
					}
				}
			});
		}

		CrearVanoVidrioConPuerta("Izq", -0.31f, 1.0f);
		CrearVanoVidrioConPuerta("Der", 0.31f, -1.0f);

		// Pared lateral Oeste de la Panadería (CON COLISIÓN SÓLIDA!) + Rigo Licorería (#25)
		Vector3 midParedW = esqSW + uWNorth * 4.9f;
		float yW = Suelo(midParedW.X, midParedW.Z);
		CrearCaja(nodoPan, "ParedOesteZocaloPiedra", new Vector3(midParedW.X, yW + 0.55f, midParedW.Z) + nW * 0.14f, basisOeste, new Vector3(6.6f, 1.10f, 0.22f), matPiedra, _visHito, true, colPan);
		CrearCaja(nodoPan, "ParedOesteFrisoBlanco", new Vector3(midParedW.X, yW + 1.95f, midParedW.Z) + nW * 0.13f, basisOeste, new Vector3(6.6f, 1.72f, 0.20f), matFrisoBlanco, _visHito, true, colPan);

		Vector3 posRigo = esqSW + uWNorth * 24.5f;
		float yR = Suelo(posRigo.X, posRigo.Z);
		CrearPanelMuro(nodoPan, "VallaRigoLicoreria", new Vector3(posRigo.X, yR + 2.95f, posRigo.Z) + nW * 0.26f, nW, 4.4f, 1.80f, CrearMatTextura("licoreria_rigo_valla.jpg", 0.50f), _visDetalle);
		CrearCaja(nodoPan, "ToldoRojoRigo", new Vector3(posRigo.X, yR + 2.70f, posRigo.Z) + nW * 0.72f, basisOeste, new Vector3(4.5f, 0.42f, 1.10f), CrearMatColor(new Color(0.84f, 0.16f, 0.12f), 0.65f), _visDetalle);

		CrearTachasPasoPeatonal(nodoPan, new Vector2(-156.2f, -372.8f), nS, uS);

		// 3) INTERIOR SELLADO DE LA PANADERÍA (0 OmniLight3D, 0 grietas, activado bajo demanda -> 0 FPS lejos!)
		_interiorPanaderia = new Node3D
		{
			Name = "InteriorPanaderia_OnDemand",
			Transform = new Transform3D(basisSur, new Vector3(midS.X, yS, midS.Y)),
			Visible = false
		};
		AddChild(_interiorPanaderia);

		var colIntPan = new StaticBody3D { Name = "Col_InteriorPanaderia", CollisionLayer = 0, CollisionMask = 0 };
		_interiorPanaderia.AddChild(colIntPan);

		float wInt = anchoPan + 0.10f;
		float dInt = 11.2f;
		float hInt = 3.55f;

		var matPisoPan = CrearMatColor(new Color(0.88f, 0.83f, 0.74f), 0.58f, emisionSuave: 0.08f);
		var matParedInt = CrearMatColor(new Color(0.92f, 0.89f, 0.82f), 0.88f, emisionSuave: 0.14f);
		var matTechoInt = CrearMatColor(new Color(0.90f, 0.90f, 0.88f), 0.88f, emisionSuave: 0.16f);
		var matMostrador = CrearMatColor(new Color(0.45f, 0.24f, 0.12f), 0.60f);
		var matVidrioVitrina = CrearMatColor(new Color(0.82f, 0.95f, 0.98f, 0.32f), 0.10f, 0.12f, doubleSided: true);
		var matPanDorado = CrearMatColor(new Color(0.82f, 0.56f, 0.24f), 0.78f);
		var matPanJamon = CrearMatColor(new Color(0.68f, 0.38f, 0.15f), 0.72f);
		var matTorta = CrearMatColor(new Color(0.96f, 0.82f, 0.86f), 0.65f);
		var matAcero = CrearMatColor(new Color(0.76f, 0.79f, 0.82f), 0.32f, 0.68f);
		var matMaderaPan = CrearMatColor(new Color(0.56f, 0.36f, 0.19f), 0.72f);

		// Cascarón interior hermético (todos los muros solapan hasta z=+0.26 y techo hasta y=3.70!)
		CrearCaja(_interiorPanaderia, "PisoPan", new Vector3(0, -0.05f, -dInt * 0.5f + 0.12f), Basis.Identity, new Vector3(wInt + 0.2f, 0.20f, dInt + 0.32f), matPisoPan, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "TechoPan", new Vector3(0, hInt + 0.08f, -dInt * 0.5f + 0.12f), Basis.Identity, new Vector3(wInt + 0.4f, 0.28f, dInt + 0.44f), matTechoInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedFondoPan", new Vector3(0, hInt * 0.5f, -dInt - 0.06f), Basis.Identity, new Vector3(wInt + 0.4f, hInt + 0.5f, 0.34f), matParedInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedIzqPan", new Vector3(-wInt * 0.5f, hInt * 0.5f, -dInt * 0.5f + 0.12f), Basis.Identity, new Vector3(0.34f, hInt + 0.5f, dInt + 0.44f), matParedInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedDerPan", new Vector3(wInt * 0.5f, hInt * 0.5f, -dInt * 0.5f + 0.12f), Basis.Identity, new Vector3(0.34f, hInt + 0.5f, dInt + 0.44f), matParedInt, _visDetalle, true, colIntPan);
		// Volumen trasero exterior para que el edificio #517 no pierda su cuerpo trasero al activar el interior
		CrearCaja(_interiorPanaderia, "VolumenRearPan", new Vector3(0, 2.20f, -dInt - 10.4f), Basis.Identity, new Vector3(anchoPan, 4.70f, 20.8f), matFrisoBlanco, _visHito, true, colIntPan);

		// Plafones LED cálidos en techo (0 OmniLight3D -> cero paredes quemadas y 0 costo GPU!)
		foreach (float lx in new[] { -2.1f, 0.0f, 2.1f })
			foreach (float lz in new[] { -2.6f, -6.8f })
				CrearCaja(_interiorPanaderia, $"PlafonPan_{lx:F0}_{lz:F0}", new Vector3(lx, hInt - 0.07f, lz), Basis.Identity, new Vector3(1.15f, 0.05f, 0.42f), BibliotecaInteriores.MatLuzTechoOn, _visDetalle);

		foreach (float xVit in new[] { -2.05f, 1.85f })
		{
			// Mostradores de madera cortables con espada/katana y destructibles por golpes/disparos!
			ColocarCorotoMaderaHito(_interiorPanaderia, "MOSTRADOR DE MADERA", "", new Vector3(xVit, 0.02f, -4.8f), 0.0f, new Vector3(3.15f, 0.96f, 0.95f), 45.0f, 65.0f, matMostrador, 517);
			CrearCaja(_interiorPanaderia, $"VitrinaVidrio_{xVit:F1}", new Vector3(xVit, 1.22f, -4.78f), Basis.Identity, new Vector3(3.10f, 0.52f, 0.86f), matVidrioVitrina, _visDetalle);
			for (int k = -2; k <= 2; k++)
			{
				float bx = xVit + k * 0.55f;
				CrearCaja(_interiorPanaderia, $"Bandeja_{xVit:F1}_{k}", new Vector3(bx, 1.01f, -4.78f), Basis.Identity, new Vector3(0.46f, 0.04f, 0.62f), matAcero, _visDetalle);
				if (xVit < 0)
				{
					CrearCaja(_interiorPanaderia, $"PanA_{k}", new Vector3(bx - 0.08f, 1.09f, -4.78f), Basis.Identity, new Vector3(0.14f, 0.11f, 0.48f), k % 2 == 0 ? matPanDorado : matPanJamon, _visDetalle);
					CrearCaja(_interiorPanaderia, $"PanB_{k}", new Vector3(bx + 0.10f, 1.09f, -4.78f), Basis.Identity, new Vector3(0.14f, 0.11f, 0.48f), matPanDorado, _visDetalle);
				}
				else
				{
					_interiorPanaderia.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 0.16f, RadialSegments = 10 }, Position = new Vector3(bx, 1.11f, -4.78f), MaterialOverride = k % 2 == 0 ? matTorta : matPanJamon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				}
			}
		}

		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/corotos/caja_registradora.glb", new Vector3(-0.05f, 1.00f, -4.75f), 0.0f, new Vector3(0.55f, 0.48f, 0.50f));
		ColocarCorotoMaderaHito(_interiorPanaderia, "MESÓN DE CAJA", "", new Vector3(-0.05f, 0.02f, -4.80f), 0.0f, new Vector3(0.95f, 0.96f, 0.95f), 32.0f, 52.0f, matMostrador, 517);
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/nevera_industrial.glb", new Vector3(-3.25f, 0.05f, -8.4f), 0.0f, new Vector3(1.25f, 2.15f, 0.90f), null, colIntPan);
		// Estante de pan, mesa y sillas de madera -> CorotoReactivo cortables en pedazos con la espada/katana!
		ColocarCorotoMaderaHito(_interiorPanaderia, "ESTANTE DE MADERA", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(-0.2f, 0.05f, -9.2f), 0.0f, new Vector3(2.8f, 2.25f, 0.65f), 26.0f, 45.0f, matMaderaPan, 517);
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/estufa_industrial.glb", new Vector3(2.75f, 0.05f, -9.0f), 0.0f, new Vector3(1.65f, 1.25f, 0.95f), null, colIntPan);
		ColocarCorotoMaderaHito(_interiorPanaderia, "MESA DE MADERA", "res://modelos/interiores/restaurante/mesa_restaurante.glb", new Vector3(-2.65f, 0.05f, -2.35f), 0.0f, new Vector3(0.95f, 0.78f, 0.95f), 16.0f, 34.0f, matMaderaPan, 517);
		ColocarCorotoMaderaHito(_interiorPanaderia, "SILLA DE MADERA", "res://modelos/interiores/restaurante/silla_restaurante.glb", new Vector3(-2.65f, 0.05f, -1.65f), Mathf.Pi, new Vector3(0.52f, 0.85f, 0.52f), 5.5f, 22.0f, matMaderaPan, 517);
		ColocarCorotoMaderaHito(_interiorPanaderia, "SILLA DE MADERA", "res://modelos/interiores/restaurante/silla_restaurante.glb", new Vector3(-2.65f, 0.05f, -3.05f), 0.0f, new Vector3(0.52f, 0.85f, 0.52f), 5.5f, 22.0f, matMaderaPan, 517);

		_interiorPanaderia.AddChild(new Label3D
		{
			Text = "LA NUEVA MANSIÓN DEL TRIGO IV\nPAN CANILLA · PAN DE JAMÓN · CAFÉ · CHARCUTERÍA",
			Position = new Vector3(0.0f, 2.75f, -dInt + 0.16f),
			FontSize = 22,
			PixelSize = 0.0056f,
			Modulate = new Color(1.0f, 0.88f, 0.38f),
			OutlineSize = 6
		});

		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(-1.45f, 0.05f, -6.15f), 0.0f, new Color(0.96f, 0.96f, 0.96f), new Color(0.18f, 0.22f, 0.28f), new Color(0.78f, 0.58f, 0.44f), new Color(0.94f, 0.94f, 0.92f), true, true, 0.0f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(1.15f, 0.05f, -6.15f), 0.0f, new Color(0.96f, 0.96f, 0.96f), new Color(0.20f, 0.20f, 0.24f), new Color(0.62f, 0.43f, 0.31f), new Color(0.14f, 0.52f, 0.26f), true, true, 1.9f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(-1.55f, 0.05f, -3.55f), Mathf.Pi, new Color(0.22f, 0.52f, 0.86f), new Color(0.16f, 0.22f, 0.34f), new Color(0.84f, 0.65f, 0.50f), null, false, false, 0.7f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(0.85f, 0.05f, -3.45f), Mathf.Pi - 0.18f, new Color(0.88f, 0.32f, 0.44f), new Color(0.20f, 0.20f, 0.26f), new Color(0.55f, 0.36f, 0.24f), null, false, false, 2.5f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(2.35f, 0.05f, -2.55f), Mathf.Pi + 0.30f, new Color(0.92f, 0.76f, 0.24f), new Color(0.22f, 0.26f, 0.32f), new Color(0.74f, 0.54f, 0.40f), null, false, false, 4.1f));

		EstablecerColisionInterior(_interiorPanaderia, false);
	}

	// =========================================================================
	// 5B. TU CASA REAL (#519, al lado Este de la Panadería):
	//     - Mitad Derecha: Portón Negro Doble (2 hojas + puerta incrustada, TODOS hacia ADENTRO en _PhysicsProcess!)
	//       + SALA VIP CASA #70 COMPLETA (Smart TV 55" en vivo con Control Remoto, sofá 3p + sillón sentables,
	//         rack LED + soundbar, mesita, alfombra, lámpara, escritorio y cocina)
	//     - Mitad Izquierda: Local Alquilado CARPINTERÍA (Santamaría azul 8AM-2AM, 3 carpinteros, muebles madera barnizada
	//       flanqueando la entrada sin bloquear paso, esquinas 100% selladas y 0 luces quemadas!)
	// =========================================================================
	private void ConstruirCasa519YCarpinteria()
	{
		var reg519 = BuscarEdificioPorCentro(-141.13f, -392.85f, 8.0f);
		if (reg519 == null || !BuscarAristaPorNormal(reg519, new Vector2(0.0f, 1.0f), out var bIzq, out var bDer, out var bOutN2, out float bAncho))
			return;

		_regCasa519 = reg519;
		Vector2 mid = (bIzq + bDer) * 0.5f;
		_centroCasa519XZ = mid;

		var nodo519 = new Node3D { Name = "Hito_MiCasa519_YCarpinteria" };
		AddChild(nodo519);
		_vinculosEdificio.Add((reg519, nodo519));
		var col519 = new StaticBody3D { Name = "Col_Casa519Frente", CollisionLayer = 1, CollisionMask = 1 };
		nodo519.AddChild(col519);

		Vector3 outN = new Vector3(bOutN2.X, 0.0f, bOutN2.Y).Normalized(); // Sur (+Z)
		Vector3 right = Vector3.Up.Cross(outN).Normalized();               // Este (+X)
		Basis basis = new Basis(right, Vector3.Up, outN);
		float yS = Suelo(mid.X, mid.Y);
		float hw = bAncho * 0.5f;

		var matCrema = CrearMatColor(new Color(0.86f, 0.83f, 0.77f), 0.88f);
		var matSantamariaAzul = CrearMatColor(new Color(0.11f, 0.35f, 0.50f), 0.50f, 0.35f);
		var matOscuro = CrearMatColor(new Color(0.09f, 0.10f, 0.12f), 0.90f);
		var matGalv = CrearMatColor(new Color(0.68f, 0.72f, 0.76f), 0.45f, 0.45f);
		var matNegroPorton = CrearMatColor(new Color(0.14f, 0.14f, 0.15f), 0.58f, 0.42f);
		var matBordePorton = CrearMatColor(new Color(0.08f, 0.08f, 0.09f), 0.48f, 0.55f);
		var matManilla = CrearMatColor(new Color(0.82f, 0.84f, 0.86f), 0.30f, 0.75f);

		// Pilares frontales + dintel sobredimensionado en Y hasta y=3.68 (solapa techo + 2da planta -> CERO grietas al cielo!)
		float xPilarIzq = -hw + 0.28f;
		float xPilarCen = -0.16f;
		float xPilarDer = hw - 0.28f;
		CrearCaja(nodo519, "PilarIzq519", new Vector3(mid.X, yS + 1.72f, mid.Y) + outN * 0.14f + right * xPilarIzq, basis, new Vector3(0.58f, 3.94f, 0.34f), matCrema, _visHito, true, col519);
		CrearCaja(nodo519, "PilarCentro519", new Vector3(mid.X, yS + 1.72f, mid.Y) + outN * 0.14f + right * xPilarCen, basis, new Vector3(0.68f, 3.94f, 0.34f), matCrema, _visHito, true, col519);
		CrearCaja(nodo519, "PilarDer519", new Vector3(mid.X, yS + 1.72f, mid.Y) + outN * 0.14f + right * xPilarDer, basis, new Vector3(0.58f, 3.94f, 0.34f), matCrema, _visHito, true, col519);
		// Dintel PB cubre y ∈ [2.62 .. 3.68] en TODO el ancho
		CrearCaja(nodo519, "DintelPB519", new Vector3(mid.X, yS + 3.15f, mid.Y) + outN * 0.14f, basis, new Vector3(bAncho + 0.18f, 1.06f, 0.34f), matCrema, _visHito, true, col519);

		// 2ª planta real (Foto #27): antepecho metálico + terraza techada en voladizo
		CrearCaja(nodo519, "AntepechoBalcon", new Vector3(mid.X, yS + 3.75f, mid.Y) + outN * 0.24f, basis, new Vector3(bAncho * 0.96f, 1.05f, 0.22f), matGalv, _visHito);
		CrearPanelMuro(nodo519, "SombraTerraza", new Vector3(mid.X, yS + 4.22f, mid.Y) + outN * 0.15f, outN, bAncho * 0.92f, 2.18f, matOscuro, _visHito);
		CrearCaja(nodo519, "TechoTerrazaVoladizo", new Vector3(mid.X, yS + 6.40f, mid.Y) + outN * 0.52f, basis, new Vector3(bAncho + 0.45f, 0.26f, 1.45f), matGalv, _visHito);

		// --- MITAD IZQUIERDA: SANTAMARÍA AZUL ENROLLABLE DE LA CARPINTERÍA (abierta 8AM–2AM) ---
		// Vano limpio entre PilarIzq (der = -hw+0.57 ≈ -3.86) y PilarCentro (izq = -0.50) -> centro = -2.18, ancho = 3.38m
		float xCentroSanta = (-hw + 0.57f + (xPilarCen - 0.34f)) * 0.5f;
		float anchoSanta = (xPilarCen - 0.34f) - (-hw + 0.57f) + 0.04f;
		float altoSanta = 2.62f;
		Vector3 posSanta = new Vector3(mid.X, yS, mid.Y) + outN * 0.08f + right * xCentroSanta;

		// Alero único azul + cajón superior compacto (interactuable con [E] incluso cuando la santamaría está arriba!)
		int idSanta = _accesos.Count;
		CrearCaja(nodo519, "AleroCarpinteria", posSanta + Vector3.Up * (altoSanta + 0.16f) + outN * 0.38f, basis, new Vector3(anchoSanta + 0.36f, 0.14f, 0.68f), matSantamariaAzul, _visDetalle);
		var bodyCajaRollo = new StaticBody3D { Name = "CajaRolloCarpinteria", Transform = new Transform3D(basis, posSanta + Vector3.Up * (altoSanta + 0.08f) + outN * 0.06f) };
		bodyCajaRollo.SetMeta("hito_acceso_id", idSanta);
		bodyCajaRollo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoSanta + 0.06f, 0.16f, 0.22f) }, MaterialOverride = matSantamariaAzul, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyCajaRollo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(anchoSanta + 0.06f, 0.22f, 0.28f) } });
		nodo519.AddChild(bodyCajaRollo);

		var bodySanta = new AnimatableBody3D
		{
			Name = "BodySantaCarpinteria",
			Transform = new Transform3D(basis, posSanta),
			SyncToPhysics = true
		};
		bodySanta.SetMeta("hito_acceso_id", idSanta);
		nodo519.AddChild(bodySanta);

		var visSanta = new Node3D { Name = "VisSantaCarpinteria" };
		visSanta.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoSanta, altoSanta, 0.07f) }, Position = new Vector3(0.0f, altoSanta * 0.5f, 0.0f), MaterialOverride = matSantamariaAzul, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodySanta.AddChild(visSanta);
		var colSanta = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(anchoSanta, altoSanta, 0.12f) }, Position = new Vector3(0.0f, altoSanta * 0.5f, 0.0f) };
		bodySanta.AddChild(colSanta);

		float horaIni = _clima != null ? _clima.HoraDecimal : 12.0f;
		_carpinteriaHorarioAbierto = (horaIni >= 8.0f || horaIni < 2.0f);
		_santaCarpinteria = new AccesoHito
		{
			Id = idSanta,
			Tipo = TipoAccesoHito.SantaMariaCarpinteria,
			EtiquetaAbrir = "SUBIR SANTAMARÍA CARPINTERÍA",
			EtiquetaCerrar = "BAJAR SANTAMARÍA CARPINTERÍA",
			Abierta = _carpinteriaHorarioAbierto,
			Progreso = _carpinteriaHorarioAbierto ? 1.0f : 0.0f,
			Objetivo = _carpinteriaHorarioAbierto ? 1.0f : 0.0f,
			VisualSanta = visSanta,
			ColSanta = colSanta,
			AltoSanta = altoSanta,
			AlAbrir = ActivarCasa519Inmediato
		};
		_accesos.Add(_santaCarpinteria);
		AplicarEstadoAcceso(_santaCarpinteria);

		// --- MITAD DERECHA: PORTÓN NEGRO DOBLE (2 HOJAS HACIA ADENTRO) + PUERTA PEATONAL INCRUSTADA (HACIA ADENTRO!) ---
		// Vano limpio entre PilarCentro (der = +0.18) y PilarDer (izq = hw - 0.57 ≈ +3.86) -> ancho ≈ 3.68m
		float xVanoPortonIzq = xPilarCen + 0.34f;
		float xVanoPortonDer = hw - 0.57f;
		float anchoPorton = xVanoPortonDer - xVanoPortonIzq;
		float altoPorton = 2.62f;
		float anchoHoja = anchoPorton * 0.5f - 0.015f;
		Vector3 posBisagraIzq = new Vector3(mid.X, yS, mid.Y) + outN * 0.08f + right * xVanoPortonIzq;
		Vector3 posBisagraDer = new Vector3(mid.X, yS, mid.Y) + outN * 0.08f + right * xVanoPortonDer;
		Transform3D baseIzq = new Transform3D(basis, posBisagraIzq);
		Transform3D baseDer = new Transform3D(basis, posBisagraDer);

		int idPortonDoble = _accesos.Count;

		// Hoja Izquierda: AnimatableBody3D DIRECTO bajo nodo519 (bisagra en extremo izquierdo, rota +92° hacia ADENTRO!)
		var bodyIzq = new AnimatableBody3D { Name = "BodyPortonNegro_Izq", Transform = baseIzq, SyncToPhysics = true };
		bodyIzq.SetMeta("hito_acceso_id", idPortonDoble);
		nodo519.AddChild(bodyIzq);
		bodyIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoHoja, altoPorton, 0.08f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoHoja - 0.14f, 0.06f, 0.10f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.52f, 0.0f), MaterialOverride = matBordePorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyIzq.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(anchoHoja, altoPorton, 0.11f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.5f, 0.0f) });

		// Hoja Derecha: AnimatableBody3D DIRECTO bajo nodo519 (bisagra en extremo derecho, rota -92° hacia ADENTRO!)
		var bodyDer = new AnimatableBody3D { Name = "BodyPortonNegro_Der", Transform = baseDer, SyncToPhysics = true };
		bodyDer.SetMeta("hito_acceso_id", idPortonDoble);
		nodo519.AddChild(bodyDer);

		float wPuertaInc = 0.88f;
		float hPuertaInc = 2.06f;
		float xPuertaDerLocal = -0.34f;
		float xPuertaIzqLocal = xPuertaDerLocal - wPuertaInc;
		float wFranjaDer = -xPuertaDerLocal;
		float wFranjaIzq = anchoHoja + xPuertaIzqLocal;
		float hDintelInc = altoPorton - hPuertaInc;

		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wFranjaDer, altoPorton, 0.08f) }, Position = new Vector3(-wFranjaDer * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wFranjaIzq, altoPorton, 0.08f) }, Position = new Vector3(-anchoHoja + wFranjaIzq * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc, hDintelInc, 0.08f) }, Position = new Vector3(xPuertaIzqLocal + wPuertaInc * 0.5f, hPuertaInc + hDintelInc * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyDer.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wFranjaDer, altoPorton, 0.11f) }, Position = new Vector3(-wFranjaDer * 0.5f, altoPorton * 0.5f, 0.0f) });
		bodyDer.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wFranjaIzq, altoPorton, 0.11f) }, Position = new Vector3(-anchoHoja + wFranjaIzq * 0.5f, altoPorton * 0.5f, 0.0f) });
		bodyDer.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wPuertaInc, hDintelInc, 0.11f) }, Position = new Vector3(xPuertaIzqLocal + wPuertaInc * 0.5f, hPuertaInc + hDintelInc * 0.5f, 0.0f) });

		var accPortonDoble = new AccesoHito
		{
			Id = idPortonDoble,
			Tipo = TipoAccesoHito.PortonNegroDobleAdentro,
			EtiquetaAbrir = "ABRIR PORTÓN NEGRO (2 HOJAS)",
			EtiquetaCerrar = "CERRAR PORTÓN NEGRO",
			BodyA = bodyIzq,
			BodyB = bodyDer,
			BaseTransformA = baseIzq,
			BaseTransformB = baseDer,
			AngA = Mathf.DegToRad(92.0f),
			AngB = Mathf.DegToRad(-92.0f),
			AlAbrir = ActivarCasa519Inmediato
		};
		_accesos.Add(accPortonDoble);

		// PUERTA PEATONAL INCRUSTADA: también AnimatableBody3D DIRECTO bajo nodo519 (acoplada matemáticamente a bodyDer en _PhysicsProcess!)
		int idPuertaInc = _accesos.Count;
		Vector3 offsetInc = new Vector3(xPuertaDerLocal, 0.0f, 0.0f);
		var bodyPuertaInc = new AnimatableBody3D
		{
			Name = "BodyPuertaPeatonalIncrustada",
			Transform = baseDer * new Transform3D(Basis.Identity, offsetInc),
			SyncToPhysics = true
		};
		bodyPuertaInc.SetMeta("hito_acceso_id", idPuertaInc);
		nodo519.AddChild(bodyPuertaInc);

		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc - 0.03f, hPuertaInc - 0.03f, 0.075f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc * 0.5f, 0.0f), MaterialOverride = CrearMatColor(new Color(0.17f, 0.17f, 0.19f), 0.52f, 0.48f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc, 0.05f, 0.095f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc - 0.025f, 0.0f), MaterialOverride = matBordePorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.24f, 0.14f) }, Position = new Vector3(-wPuertaInc + 0.12f, 1.04f, 0.0f), MaterialOverride = matManilla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuertaInc.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wPuertaInc - 0.02f, hPuertaInc, 0.10f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc * 0.5f, 0.0f) });

		var accPuertaInc = new AccesoHito
		{
			Id = idPuertaInc,
			Tipo = TipoAccesoHito.PuertaPeatonalPortonAdentro,
			EtiquetaAbrir = "ABRIR PUERTA DEL PORTÓN",
			EtiquetaCerrar = "CERRAR PUERTA DEL PORTÓN",
			BodyA = bodyPuertaInc,
			BaseTransformA = bodyPuertaInc.Transform,
			AngA = Mathf.DegToRad(-95.0f),
			AccesoPadre = accPortonDoble,
			OffsetLocalEnPadre = offsetInc,
			AlAbrir = ActivarCasa519Inmediato
		};
		accPortonDoble.AccesoHijoDependiente = accPuertaInc;
		_accesos.Add(accPuertaInc);

		// --- INTERIOR SELLADO BAJO DEMANDA DE TU CASA REAL #519 + CARPINTERÍA ---
		_interiorCasa519 = new Node3D
		{
			Name = "InteriorCasa519_Carpinteria_OnDemand",
			Transform = new Transform3D(basis, new Vector3(mid.X, yS, mid.Y)),
			Visible = false
		};
		AddChild(_interiorCasa519);

		var colInt519 = new StaticBody3D { Name = "Col_InteriorCasa519", CollisionLayer = 0, CollisionMask = 0 };
		_interiorCasa519.AddChild(colInt519);

		float w519 = bAncho + 0.10f;
		float d519 = 13.50f;
		float h519 = 3.45f;

		// Materiales cálidos con emisión horneada suave (0 OmniLight3D -> cero paredes blancas quemadas!)
		var matCemento = CrearMatColor(new Color(0.68f, 0.66f, 0.62f), 0.88f, emisionSuave: 0.06f);
		var matCeramicaSala = CrearMatColor(new Color(0.78f, 0.74f, 0.67f), 0.62f, emisionSuave: 0.08f);
		var matPared519 = CrearMatColor(new Color(0.88f, 0.85f, 0.79f), 0.90f, emisionSuave: 0.13f);
		var matTecho519 = CrearMatColor(new Color(0.90f, 0.89f, 0.86f), 0.90f, emisionSuave: 0.15f);
		var matMaderaPino = CrearMatColor(new Color(0.72f, 0.51f, 0.28f), 0.74f);
		var matMaderaCedro = CrearMatColor(new Color(0.50f, 0.27f, 0.13f), 0.68f);
		var matMaderaRoble = CrearMatColor(new Color(0.60f, 0.39f, 0.20f), 0.66f);
		var matMaderaNogal = CrearMatColor(new Color(0.32f, 0.19f, 0.11f), 0.62f);
		var matAserrin = CrearMatColor(new Color(0.84f, 0.69f, 0.44f), 0.95f);
		var matAceroSierra = CrearMatColor(new Color(0.72f, 0.75f, 0.78f), 0.32f, 0.72f);

		// Cascarón hermético 100% solapado con pilares frontales (z hasta +0.26) y techo (y hasta 3.66) -> CERO grietas al cielo!
		CrearCaja(_interiorCasa519, "Piso519Carpinteria", new Vector3(-w519 * 0.25f - 0.08f, -0.05f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(w519 * 0.5f + 0.16f, 0.20f, d519 + 0.36f), matCemento, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "Piso519Casa", new Vector3(w519 * 0.25f - 0.08f, -0.05f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(w519 * 0.5f + 0.24f, 0.20f, d519 + 0.36f), matCeramicaSala, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "Techo519", new Vector3(0.0f, h519 + 0.08f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(w519 + 0.36f, 0.28f, d519 + 0.44f), matTecho519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedFondo519", new Vector3(0.0f, h519 * 0.5f, -d519 - 0.06f), Basis.Identity, new Vector3(w519 + 0.36f, h519 + 0.52f, 0.34f), matPared519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedIzq519", new Vector3(-hw, h519 * 0.5f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(0.36f, h519 + 0.52f, d519 + 0.46f), matPared519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedDer519", new Vector3(hw, h519 * 0.5f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(0.36f, h519 + 0.52f, d519 + 0.46f), matPared519, _visDetalle, true, colInt519);
		// Tabique divisor empotrado 26cm DENTRO de PilarCentro519 y solapado con techo y piso -> CERO huecos de esquina!
		CrearCaja(_interiorCasa519, "TabiqueDivisorCarpinteria", new Vector3(xPilarCen, h519 * 0.5f, -d519 * 0.5f + 0.12f), Basis.Identity, new Vector3(0.28f, h519 + 0.52f, d519 + 0.44f), matPared519, _visDetalle, true, colInt519);

		// Cierres exteriores de 2ª planta y volumen trasero (cuando InteriorActivo=true reemplaza la caja estática del chunk sin dejar huecos!)
		CrearCaja(_interiorCasa519, "VolumenRear519", new Vector3(0.0f, 3.05f, -d519 - 9.4f), Basis.Identity, new Vector3(bAncho, 6.45f, 18.8f), matCrema, _visHito, true, colInt519);
		CrearCaja(_interiorCasa519, "VolumenPiso2Izq519", new Vector3(-hw + 0.14f, 4.95f, -d519 * 0.5f), Basis.Identity, new Vector3(0.28f, 2.85f, d519 + 0.30f), matCrema, _visHito);
		CrearCaja(_interiorCasa519, "VolumenPiso2Der519", new Vector3(hw - 0.14f, 4.95f, -d519 * 0.5f), Basis.Identity, new Vector3(0.28f, 2.85f, d519 + 0.30f), matCrema, _visHito);
		CrearCaja(_interiorCasa519, "VolumenPiso2Techo519", new Vector3(0.0f, 6.32f, -d519 * 0.5f), Basis.Identity, new Vector3(bAncho + 0.2f, 0.24f, d519 + 0.30f), matGalv, _visHito);

		// Plafones LED de techo (Carpintería izquierda + Tu Casa derecha — 0 OmniLights!)
		foreach (float lz in new[] { -2.8f, -6.8f, -10.8f })
		{
			CrearCaja(_interiorCasa519, $"PlafonCarp_{lz:F0}", new Vector3(-2.22f, h519 - 0.08f, lz), Basis.Identity, new Vector3(1.15f, 0.05f, 0.38f), BibliotecaInteriores.MatLuzTechoOn, _visDetalle);
			CrearCaja(_interiorCasa519, $"PlafonCasa_{lz:F0}", new Vector3(2.10f, h519 - 0.08f, lz), Basis.Identity, new Vector3(1.15f, 0.05f, 0.38f), BibliotecaInteriores.MatLuzTechoOn, _visDetalle);
		}

		// --- PACK DE CARPINTERÍA DENTRO DEL LOCAL (X en [-4.20 .. -0.34]) — TODA LA MADERA CORTABLE CON ESPADA/KATANA! ---
		ColocarCorotoMaderaHito(_interiorCasa519, "BANCO DE CARPINTERO", "", new Vector3(-2.55f, 0.05f, -5.8f), 0.0f, new Vector3(2.25f, 0.88f, 0.90f), 38.0f, 52.0f, matMaderaPino, 519);
		CrearCaja(_interiorCasa519, "PrensaMetal", new Vector3(-1.45f, 0.82f, -5.45f), Basis.Identity, new Vector3(0.26f, 0.16f, 0.22f), matAceroSierra, _visDetalle);

		// Sierra circular de mesa (con paso amplio alrededor!)
		CrearCaja(_interiorCasa519, "SierraMesaBase", new Vector3(-2.45f, 0.45f, -3.25f), Basis.Identity, new Vector3(0.92f, 0.84f, 0.92f), CrearMatColor(new Color(0.16f, 0.36f, 0.56f), 0.55f, 0.35f), _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "SierraMesaTop", new Vector3(-2.45f, 0.89f, -3.25f), Basis.Identity, new Vector3(1.14f, 0.06f, 1.02f), matAceroSierra, _visDetalle);
		_interiorCasa519.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.02f, RadialSegments = 14 }, Position = new Vector3(-2.45f, 0.96f, -3.25f), Rotation = new Vector3(0.0f, 0.0f, Mathf.Pi * 0.5f), MaterialOverride = matAceroSierra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		for (int t = 0; t < 5; t++)
		{
			ColocarCorotoMaderaHito(_interiorCasa519, "TABLÓN DE MADERA", "", new Vector3(-3.75f, 0.06f + t * 0.09f, -9.2f), 0.0f, new Vector3(0.58f, 0.08f, 3.20f), 8.5f, 20.0f, t % 2 == 0 ? matMaderaPino : matMaderaCedro, 519);
		}
		CrearCaja(_interiorCasa519, "AserrinPiso", new Vector3(-2.45f, 0.06f, -4.45f), Basis.Identity, new Vector3(1.65f, 0.02f, 1.45f), matAserrin, _visDetalle);
		foreach (float bx in new[] { -3.25f, -2.96f })
			_interiorCasa519.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.22f, RadialSegments = 10 }, Position = new Vector3(bx, 1.05f, -5.95f), MaterialOverride = CrearMatColor(new Color(0.85f, 0.62f, 0.14f), 0.35f, 0.45f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Muebles del taller pintados en madera real + CorotoReactivo cortables con espada/katana!
		ColocarCorotoMaderaHito(_interiorCasa519, "ESCRITORIO DE ROBLE", "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(-1.55f, 0.05f, -10.5f), 0.0f, new Vector3(1.45f, 0.85f, 0.78f), 22.0f, 38.0f, matMaderaRoble, 519);
		ColocarCorotoMaderaHito(_interiorCasa519, "ESTANTE DE NOGAL", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(-0.68f, 0.05f, -6.4f), -Mathf.Pi * 0.5f, new Vector3(2.10f, 2.05f, 0.48f), 24.0f, 42.0f, matMaderaNogal, 519);
		ColocarCorotoMaderaHito(_interiorCasa519, "SILLA DE CEDRO", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(-1.65f, 0.05f, -9.4f), 0.4f, new Vector3(0.52f, 0.88f, 0.52f), 5.5f, 22.0f, matMaderaCedro, 519);

		_interiorCasa519.AddChild(new Label3D
		{
			Text = "CARPINTERÍA · MUEBLES A MEDIDA\nHORARIO: 8:00 AM – 2:00 AM",
			Position = new Vector3(-2.22f, 2.68f, -13.15f),
			FontSize = 24,
			PixelSize = 0.0085f,
			Modulate = new Color(0.98f, 0.82f, 0.42f),
			OutlineSize = 6
		});

		// --- MUEBLES DE MADERA BARNIZADA EXHIBIDOS EN LA ACERA (FLANQUEANDO LOS PILARES -> 2.10m DE ENTRADA 100% LIBRE!) ---
		_exhibicionAceraCarpinteria = new Node3D { Name = "ExhibicionMuebles_Acera" };
		_interiorCasa519.AddChild(_exhibicionAceraCarpinteria);

		// Lado izquierdo contra PilarIzq519 (x ∈ [-4.22 .. -3.44])
		ColocarCorotoMaderaHito(_exhibicionAceraCarpinteria, "MESA DE ROBLE", "res://modelos/interiores/corotos/mesa_comedor.glb", new Vector3(-3.84f, 0.04f, 0.92f), Mathf.Pi * 0.5f, new Vector3(1.08f, 0.78f, 0.74f), 18.0f, 34.0f, matMaderaRoble, 519);
		ColocarCorotoMaderaHito(_exhibicionAceraCarpinteria, "SILLA DE CEDRO", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(-3.82f, 0.04f, 1.66f), 0.25f, new Vector3(0.48f, 0.86f, 0.48f), 5.0f, 22.0f, matMaderaCedro, 519);
		// Lado derecho contra PilarCentro519 (x ∈ [-1.25 .. -0.25]) -> deja centro [-3.40 .. -1.25] = 2.15m LIBRE!
		ColocarCorotoMaderaHito(_exhibicionAceraCarpinteria, "ESCAPARATE DE NOGAL", "res://modelos/interiores/corotos/escaparate_closet.glb", new Vector3(-0.62f, 0.04f, 0.62f), 0.0f, new Vector3(0.76f, 1.82f, 0.46f), 26.0f, 42.0f, matMaderaNogal, 519);
		ColocarCorotoMaderaHito(_exhibicionAceraCarpinteria, "TABURETE DE PINO", "res://modelos/interiores/restaurante/taburete_barra.glb", new Vector3(-1.14f, 0.04f, 0.98f), 0.0f, new Vector3(0.42f, 0.72f, 0.42f), 4.0f, 18.0f, matMaderaPino, 519);

		// --- EXACTAMENTE 3 CARPINTEROS ATENDIENDO (solo activos 8:00 AM – 2:00 AM y cerca!) ---
		_nodoCarpinteros = new Node3D { Name = "Carpinteros_3Personas" };
		_interiorCasa519.AddChild(_nodoCarpinteros);
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-2.45f, 0.05f, -4.15f), 0.0f, new Color(0.24f, 0.44f, 0.72f), new Color(0.18f, 0.22f, 0.30f), new Color(0.76f, 0.55f, 0.41f), new Color(0.52f, 0.34f, 0.18f), false, true, 0.2f));
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-2.55f, 0.05f, -6.75f), 0.15f, new Color(0.84f, 0.82f, 0.76f), new Color(0.22f, 0.25f, 0.30f), new Color(0.62f, 0.44f, 0.32f), new Color(0.46f, 0.28f, 0.14f), false, true, 2.1f));
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-1.45f, 0.05f, -1.85f), -0.35f, new Color(0.28f, 0.56f, 0.42f), new Color(0.18f, 0.20f, 0.26f), new Color(0.82f, 0.62f, 0.48f), new Color(0.50f, 0.32f, 0.18f), false, true, 3.8f));

		// --- LADO DERECHO DETRÁS DEL PORTÓN NEGRO: TU CASA #70 REAL (SALA VIP + SMART TV 55" FULL + COCINA + ESTUDIO) ---
		ConstruirSalaVipEnCasa519(_interiorCasa519, colInt519, matMaderaRoble, matMaderaCedro, matMaderaNogal);

		EstablecerColisionInterior(_interiorCasa519, false);
	}

	/// <summary>
	/// Sala VIP completa de Tu Casa #70 dentro de #519 (mitad derecha, X en [0.0 .. +4.20], Z en [0 .. -13.4]):
	/// - Primeros 4.8m despejados como porche/garaje (cabe hasta la Moto Urbana!).
	/// - Smart TV 55" en vivo ('casa70', Control Remoto [E], PlayStation, 3D/Freak, URL libre, Chat/WhatsApp, audio 3D).
	/// - Rack moderno con LED cyan y barra de sonido, alfombra, mesita de centro con control remoto, lámpara cálida.
	/// - Sofá de 3 puestos y sillón individual 100% SENTABLES (AsientoInteractivo vinculados al Smart TV).
	/// - Zona de estudio (escritorio + silla) y cocina equipada (nevera + cocina 4 hornillas + fregadero).
	/// </summary>
	private void ConstruirSalaVipEnCasa519(Node3D padre, StaticBody3D colInt, Material matRoble, Material matCedro, Material matNogal)
	{
		float cx = 2.10f; // Centro limpio de la mitad derecha de #519 (x ∈ [-0.02 .. +4.24])
		float yPiso = 0.05f;

		var salaRoot = new Node3D { Name = "SalaVipCasa70_519" };
		padre.AddChild(salaRoot);

		var matMaderaRack = CrearMatColor(new Color(0.24f, 0.15f, 0.10f), 0.62f, 0.05f);
		var matFrenteRack = CrearMatColor(new Color(0.11f, 0.12f, 0.14f), 0.40f, 0.25f);
		var matMarcoTv = CrearMatColor(new Color(0.05f, 0.055f, 0.065f), 0.28f, 0.35f);
		var matSoundbar = CrearMatColor(new Color(0.14f, 0.15f, 0.17f), 0.45f, 0.50f);
		var matLedRack = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.22f, 0.78f, 1.0f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.72f, 1.0f),
			EmissionEnergyMultiplier = 1.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		var matAlfombra = CrearMatColor(new Color(0.16f, 0.20f, 0.27f), 0.96f);
		var matBordeAlfombra = CrearMatColor(new Color(0.68f, 0.56f, 0.38f), 0.92f);
		var matLamparaBase = CrearMatColor(new Color(0.14f, 0.14f, 0.16f), 0.38f, 0.65f);
		var matLamparaPantalla = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.92f, 0.76f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.85f, 0.58f),
			EmissionEnergyMultiplier = 1.55f,
			Roughness = 0.85f
		};

		// 1. Mueble Rack moderno contra la pared Norte (z = -13.02), mirando al Sur (+Z) hacia el sofá y la entrada!
		var rackBody = new StaticBody3D { Name = "RackTvCasa70", Position = new Vector3(cx, yPiso, -13.02f) };
		rackBody.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.27f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(2.16f, 0.54f, 0.46f) } });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.16f, 0.50f, 0.46f) }, Position = new Vector3(0.0f, 0.27f, 0.0f), MaterialOverride = matMaderaRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.94f, 0.28f, 0.04f) }, Position = new Vector3(0.0f, 0.24f, 0.225f), MaterialOverride = matFrenteRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.88f, 0.025f, 0.025f) }, Position = new Vector3(0.0f, 0.04f, 0.235f), MaterialOverride = matLedRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.96f, 0.075f, 0.085f) }, Position = new Vector3(0.0f, 0.56f, 0.10f), MaterialOverride = matSoundbar, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(rackBody);

		// 2. SMART TV 55" EN VIVO CON TODAS SUS FUNCIONES (TvPantallaLive -> canal 'casa70' + Control Remoto [E]!)
		var tvMount = new Node3D { Name = "SmartTv55Casa70", Position = new Vector3(cx, yPiso + 1.26f, -13.18f) };
		tvMount.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.26f, 0.14f) }, Position = new Vector3(0.0f, 0.0f, -0.09f), MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		tvMount.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.32f, 0.76f, 0.052f) }, Position = Vector3.Zero, MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		var tvLiveCasa70 = new TvPantallaLive { Name = "TvCasa70Live", Position = new Vector3(0.0f, 0.0f, 0.030f) };
		tvLiveCasa70.Inicializar(
			canalId: "casa70",
			nombreDisplay: "SMART TV 55\" CASA #70",
			tamPantalla: new Vector2(1.26f, 0.71f),
			esCasa70: true,
			permiteControlRemoto: true,
			rangoActivacion: 18.0f,
			corotoPadre: null,
			meshExistente: null,
			crearColliderControl: true);
		tvMount.AddChild(tvLiveCasa70);
		salaRoot.AddChild(tvMount);

		// 3. Alfombra de sala moderna entre TV y sofá
		var alfNodo = new Node3D { Name = "AlfombraSalaCasa70", Position = new Vector3(cx, yPiso + 0.012f, -10.95f) };
		alfNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.15f, 0.014f, 2.25f) }, MaterialOverride = matBordeAlfombra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		alfNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.96f, 0.018f, 2.06f) }, MaterialOverride = matAlfombra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(alfNodo);

		// 4. Mesita de centro + control remoto 3D encima (etiquetada mueble_bajo_tv para no cortar señal del TV al sentarse!)
		var mesaNode = new StaticBody3D { Name = "MesitaCentroCasa70", Position = new Vector3(cx, yPiso + 0.015f, -11.08f) };
		mesaNode.SetMeta("mueble_bajo_tv", true);
		var visMesa = BibliotecaInteriores.InstanciarNormalizado("res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(1.02f, 0.44f, 0.60f));
		if (visMesa != null) { AplicarMaterialRecursivo(visMesa, matRoble); mesaNode.AddChild(visMesa); }
		mesaNode.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.22f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(1.02f, 0.44f, 0.60f) } });
		mesaNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.055f, 0.018f, 0.18f) }, Position = new Vector3(0.18f, 0.45f, 0.04f), RotationDegrees = new Vector3(0.0f, 18.0f, 0.0f), MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(mesaNode);

		// 5. Sofá de 3 puestos 100% SENTABLE mirando directo al Smart TV 55" (Rotation.Y = Pi -> +Z local apunta al Norte -Z!)
		var sofaAsiento = new AsientoInteractivo
		{
			Name = "SofaVipCasa70",
			Position = new Vector3(cx, yPiso + 0.015f, -9.68f),
			Rotation = new Vector3(0.0f, Mathf.Pi, 0.0f)
		};
		var visSofa = BibliotecaInteriores.InstanciarNormalizado("res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.08f, 0.90f, 0.88f));
		if (visSofa != null) sofaAsiento.AddChild(visSofa);
		sofaAsiento.Inicializar(
			"SOFÁ DE SALA (CASA #70)",
			new Vector3(2.08f, 0.88f, 0.88f),
			new Vector3(0.0f, 0.44f, 0.0f),
			new[]
			{
				new AsientoInteractivo.PlazaAsiento(new Vector3(-0.62f, 0.0f, 0.34f), new Vector3(-0.62f, 0.0f, 0.86f)),
				new AsientoInteractivo.PlazaAsiento(new Vector3(0.00f, 0.0f, 0.34f),  new Vector3(0.00f, 0.0f, 0.86f)),
				new AsientoInteractivo.PlazaAsiento(new Vector3(0.62f, 0.0f, 0.34f),  new Vector3(0.62f, 0.0f, 0.86f)),
			},
			tvLiveCasa70);
		salaRoot.AddChild(sofaAsiento);

		// 6. Sillón individual 100% SENTABLE a un costado mirando hacia el Smart TV 55"
		var sillonAsiento = new AsientoInteractivo
		{
			Name = "SillonVipCasa70",
			Position = new Vector3(3.54f, yPiso + 0.015f, -10.95f),
			Rotation = new Vector3(0.0f, -2.25f, 0.0f)
		};
		var visSillon = BibliotecaInteriores.InstanciarNormalizado("res://modelos/interiores/corotos/sillon_individual.glb", new Vector3(0.92f, 0.90f, 0.86f));
		if (visSillon != null) sillonAsiento.AddChild(visSillon);
		sillonAsiento.Inicializar(
			"SILLÓN DE SALA (CASA #70)",
			new Vector3(0.92f, 0.88f, 0.86f),
			new Vector3(0.0f, 0.44f, 0.0f),
			new[]
			{
				new AsientoInteractivo.PlazaAsiento(new Vector3(0.0f, 0.0f, 0.34f), new Vector3(0.0f, 0.0f, 0.85f))
			},
			tvLiveCasa70);
		salaRoot.AddChild(sillonAsiento);

		// 7. Lámpara de pie cálida junto al mueble del TV
		var lampNode = new Node3D { Name = "LamparaSalaCasa70", Position = new Vector3(0.62f, yPiso, -12.92f) };
		lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.18f, Height = 0.04f, RadialSegments = 10 }, Position = new Vector3(0.0f, 0.02f, 0.0f), MaterialOverride = matLamparaBase, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.026f, Height = 1.48f, RadialSegments = 8 }, Position = new Vector3(0.0f, 0.76f, 0.0f), MaterialOverride = matLamparaBase, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.24f, Height = 0.34f, RadialSegments = 12 }, Position = new Vector3(0.0f, 1.56f, 0.0f), MaterialOverride = matLamparaPantalla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(lampNode);

		// 8. Las demás cosas de Tu Casa #70 (estudio + cocina completa a los lados dejando pasillo central amplio de 1.9m!)
		ColocarCorotoMaderaHito(salaRoot, "ESCRITORIO DE ESTUDIO", "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(0.56f, yPiso, -6.30f), Mathf.Pi * 0.5f, new Vector3(1.38f, 0.82f, 0.74f), 20.0f, 36.0f, matNogal, 519);
		ColocarCorotoMaderaHito(salaRoot, "SILLA DE ESTUDIO", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(1.16f, yPiso, -6.30f), -Mathf.Pi * 0.5f, new Vector3(0.50f, 0.86f, 0.50f), 5.0f, 22.0f, matCedro, 519);
		ColocarModeloGlb(salaRoot, "res://modelos/interiores/corotos/nevera_cocina.glb", new Vector3(3.72f, yPiso, -5.50f), -Mathf.Pi * 0.5f, new Vector3(0.84f, 1.88f, 0.76f), null, colInt);
		ColocarModeloGlb(salaRoot, "res://modelos/interiores/corotos/cocina_4hornillas.glb", new Vector3(3.72f, yPiso, -6.55f), -Mathf.Pi * 0.5f, new Vector3(0.82f, 0.92f, 0.74f), null, colInt);
		ColocarModeloGlb(salaRoot, "res://modelos/interiores/corotos/fregadero_meson.glb", new Vector3(3.72f, yPiso, -7.65f), -Mathf.Pi * 0.5f, new Vector3(1.10f, 0.90f, 0.72f), null, colInt);

		TelemetriaLive.Info("CASA70", "Sala VIP completa de Tu Casa #70 (Smart TV 55\" en vivo + Control Remoto + Sofá/Sillón sentables + Cocina + Estudio) instalada dentro de #519.");
	}

	private void ActivarCasa519Inmediato()
	{
		_casa519PuertaAbierta = true;
		if (!_casa519Activa && _regCasa519 != null && !_regCasa519.Destruido && _interiorCasa519 != null)
		{
			_casa519Activa = true;
			_interiorCasa519.Visible = true;
			EstablecerColisionInterior(_interiorCasa519, true);
			_regCasa519.InteriorActivo = true;
			_mundo?.ReconstruirChunk(_regCasa519.Chunk);

			bool verCarp = _carpinteriaHorarioAbierto;
			if (_exhibicionAceraCarpinteria != null)
			{
				_exhibicionAceraCarpinteria.Visible = verCarp;
				EstablecerColisionInterior(_exhibicionAceraCarpinteria, verCarp);
			}
			if (_nodoCarpinteros != null)
			{
				_nodoCarpinteros.Visible = verCarp;
				EstablecerColisionInterior(_nodoCarpinteros, verCarp);
			}
		}
	}

	// =========================================================================
	// 5C. CASA MURO VERDE MENTA (#521, al lado Este de Tu Casa #519):
	//     - Portón blanco CORREDIZO que desliza hacia la DERECHA visto de frente (acceso 100% libre!)
	//     - Puerta peatonal blanca que abre hacia ADENTRO con [E]
	//     - Interior sellado y navegable ACTIVADO BAJO DEMANDA (0 FPS cuando nadie está cerca!)
	// =========================================================================
	private void ConstruirCasaVerdeMenta521()
	{
		var reg521 = BuscarEdificioPorCentro(-132.32f, -391.99f, 8.0f);
		if (reg521 == null || !BuscarAristaPorNormal(reg521, new Vector2(0.0f, 1.0f), out var vIzq, out var vDer, out var vOutN2, out float vAncho))
			return;

		_regCasa521 = reg521;
		Vector2 mid = (vIzq + vDer) * 0.5f;
		_centroCasa521XZ = mid;

		var nodo521 = new Node3D { Name = "Hito_CasaVerdeMenta_521" };
		AddChild(nodo521);
		_vinculosEdificio.Add((reg521, nodo521));
		var col521 = new StaticBody3D { Name = "Col_Casa521Frente", CollisionLayer = 1, CollisionMask = 1 };
		nodo521.AddChild(col521);

		Vector3 outN = new Vector3(vOutN2.X, 0.0f, vOutN2.Y).Normalized(); // Sur (+Z)
		Vector3 right = Vector3.Up.Cross(outN).Normalized();               // Este (+X = DERECHA visto de frente!)
		Basis basis = new Basis(right, Vector3.Up, outN);
		float yS = Suelo(mid.X, mid.Y);
		float hw = vAncho * 0.5f; // ≈ 4.427m

		var matVerdeMenta = CrearMatColor(new Color(0.28f, 0.80f, 0.56f), 0.86f);
		var matTejaRoja = CrearMatColor(new Color(0.76f, 0.31f, 0.16f), 0.82f);
		var matBlancoMetal = CrearMatColor(new Color(0.92f, 0.93f, 0.95f), 0.42f, 0.25f);
		var matRanuraBlanca = CrearMatColor(new Color(0.74f, 0.77f, 0.81f), 0.50f, 0.30f);
		var matAcero = CrearMatColor(new Color(0.32f, 0.35f, 0.38f), 0.45f, 0.65f);
		var matMedidor = CrearMatColor(new Color(0.68f, 0.71f, 0.73f), 0.55f, 0.35f);

		// Distribución exacta de Foto #26 / IMG 5 (vAncho ≈ 8.85m, x ∈ [-4.43 .. +4.43]):
		//   Pilar Izq           : [-4.48 .. -4.16] (0.32m)
		//   Vano Portón Blanco  : [-4.16 .. -1.36] (2.80m ancho x 2.46m alto) -> desliza +2.76m a la DERECHA detrás del Muro Centro!
		//   Muro Centro Menta   : [-1.36 .. +1.45] (2.81m ancho — aloja medidor eléctrico y oculta el portón corredizo abierto!)
		//   Vano Puerta Blanca  : [+1.45 .. +2.45] (1.00m ancho x 2.18m alto) -> abre hacia ADENTRO (+95°)!
		//   Muro Derecho Menta  : [+2.45 .. +4.48] (2.03m ancho)
		float xPortonIzq = -4.16f;
		float xPortonDer = -1.36f;
		float wPorton = xPortonDer - xPortonIzq; // 2.80m
		float hPorton = 2.46f;

		float xPuertaIzq = 1.45f;
		float xPuertaDer = 2.45f;
		float wPuerta = xPuertaDer - xPuertaIzq; // 1.00m
		float hPuerta = 2.18f;

		float altoMuro = 3.22f;

		// Muros frontales verde menta con colisión real + dintel superior + cornisa de teja roja
		CrearCaja(nodo521, "PilarIzq521", new Vector3(mid.X, yS + altoMuro * 0.5f, mid.Y) + outN * 0.14f + right * (-4.32f), basis, new Vector3(0.36f, altoMuro + 0.45f, 0.30f), matVerdeMenta, _visHito, true, col521);
		CrearCaja(nodo521, "MuroCentro521", new Vector3(mid.X, yS + altoMuro * 0.5f, mid.Y) + outN * 0.14f + right * ((xPortonDer + xPuertaIzq) * 0.5f), basis, new Vector3(xPuertaIzq - xPortonDer, altoMuro + 0.45f, 0.30f), matVerdeMenta, _visHito, true, col521);
		CrearCaja(nodo521, "MuroDer521", new Vector3(mid.X, yS + altoMuro * 0.5f, mid.Y) + outN * 0.14f + right * ((xPuertaDer + hw + 0.06f) * 0.5f), basis, new Vector3((hw + 0.06f) - xPuertaDer, altoMuro + 0.45f, 0.30f), matVerdeMenta, _visHito, true, col521);
		// Dintel general sobre portón y puerta (y ∈ [2.46 .. 3.36]) + dintel extra sobre puerta peatonal (y ∈ [2.18 .. 2.48])
		CrearCaja(nodo521, "DintelGeneral521", new Vector3(mid.X, yS + 2.91f, mid.Y) + outN * 0.14f, basis, new Vector3(vAncho + 0.22f, 0.90f, 0.30f), matVerdeMenta, _visHito, true, col521);
		CrearCaja(nodo521, "DintelPuerta521", new Vector3(mid.X, yS + 2.33f, mid.Y) + outN * 0.14f + right * ((xPuertaIzq + xPuertaDer) * 0.5f), basis, new Vector3(wPuerta + 0.04f, 0.32f, 0.30f), matVerdeMenta, _visHito, true, col521);
		// Cornisa de teja terracota real de IMG 5
		CrearCaja(nodo521, "CornisaTejaVerde521", new Vector3(mid.X, yS + 3.26f, mid.Y) + outN * 0.26f, basis, new Vector3(vAncho + 0.28f, 0.22f, 0.38f), matTejaRoja, _visHito);

		// Detalles fotorrealistas de IMG 5: caja de medidor eléctrico + tubería + pequeño alero sobre la puerta blanca
		CrearCaja(nodo521, "CajaMedidor521", new Vector3(mid.X, yS + 1.82f, mid.Y) + outN * 0.34f + right * (-0.96f), basis, new Vector3(0.32f, 0.46f, 0.16f), matMedidor, _visDetalle);
		CrearCaja(nodo521, "TuboMedidor521", new Vector3(mid.X, yS + 2.58f, mid.Y) + outN * 0.31f + right * (-0.96f), basis, new Vector3(0.05f, 1.15f, 0.05f), matAcero, _visDetalle);
		CrearCaja(nodo521, "AleroPuertaBlanca521", new Vector3(mid.X, yS + 2.40f, mid.Y) + outN * 0.42f + right * ((xPuertaIzq + xPuertaDer) * 0.5f), basis, new Vector3(1.22f, 0.10f, 0.44f), matMedidor, _visDetalle);

		// Riel superior y guía de piso del portón blanco corredizo (detrás del muro frontal, en z = -0.09)
		CrearCaja(nodo521, "RielSuperior521", new Vector3(mid.X, yS + hPorton + 0.04f, mid.Y) - outN * 0.08f + right * (-1.38f), basis, new Vector3(5.65f, 0.08f, 0.10f), matAcero, _visDetalle);
		CrearCaja(nodo521, "RielPiso521", new Vector3(mid.X, yS + 0.02f, mid.Y) - outN * 0.08f + right * (-1.38f), basis, new Vector3(5.65f, 0.03f, 0.08f), matAcero, _visDetalle);

		// 1) PORTÓN BLANCO CORREDIZO (desliza +2.76m hacia la DERECHA visto de frente en _PhysicsProcess!)
		int idPorton521 = _accesos.Count;
		Vector3 posPorton521 = new Vector3(mid.X, yS, mid.Y) - outN * 0.08f + right * ((xPortonIzq + xPortonDer) * 0.5f);
		Transform3D basePorton521 = new Transform3D(basis, posPorton521);

		var bodyPorton521 = new AnimatableBody3D { Name = "BodyPortonCorredizo521", Transform = basePorton521, SyncToPhysics = true };
		bodyPorton521.SetMeta("hito_acceso_id", idPorton521);
		nodo521.AddChild(bodyPorton521);

		// Hoja metálica blanca acanalada con travesaño medio y barra superior (igual a IMG 5)
		bodyPorton521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPorton + 0.04f, hPorton, 0.07f) }, Position = new Vector3(0.0f, hPorton * 0.5f, 0.0f), MaterialOverride = matBlancoMetal, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPorton521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPorton + 0.06f, 0.06f, 0.09f) }, Position = new Vector3(0.0f, 1.18f, 0.0f), MaterialOverride = matRanuraBlanca, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		for (int sl = -5; sl <= 5; sl++)
		{
			bodyPorton521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.035f, hPorton - 0.14f, 0.085f) }, Position = new Vector3(sl * 0.24f, hPorton * 0.5f, 0.0f), MaterialOverride = matRanuraBlanca, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}
		bodyPorton521.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wPorton + 0.04f, hPorton, 0.10f) }, Position = new Vector3(0.0f, hPorton * 0.5f, 0.0f) });

		_accesos.Add(new AccesoHito
		{
			Id = idPorton521,
			Tipo = TipoAccesoHito.PortonBlancoCorredizo521,
			EtiquetaAbrir = "ABRIR PORTÓN BLANCO CORREDIZO",
			EtiquetaCerrar = "CERRAR PORTÓN BLANCO CORREDIZO",
			CerradaConLlave = !SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras,
			BodyA = bodyPorton521,
			BaseTransformA = basePorton521,
			SlideDistX = 2.76f, // +X local = DERECHA mirándolo de frente -> se oculta limpio detrás de MuroCentro521!
			AlAbrir = ActivarCasa521Inmediato
		});

		// 2) PUERTA PEATONAL BLANCA (bisagra izquierda, abre +95° hacia ADENTRO en _PhysicsProcess!)
		int idPuerta521 = _accesos.Count;
		Vector3 posBisPuerta521 = new Vector3(mid.X, yS, mid.Y) + outN * 0.04f + right * xPuertaIzq;
		Transform3D basePuerta521 = new Transform3D(basis, posBisPuerta521);

		var bodyPuerta521 = new AnimatableBody3D { Name = "BodyPuertaBlanca521", Transform = basePuerta521, SyncToPhysics = true };
		bodyPuerta521.SetMeta("hito_acceso_id", idPuerta521);
		nodo521.AddChild(bodyPuerta521);

		bodyPuerta521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuerta - 0.02f, hPuerta, 0.07f) }, Position = new Vector3(wPuerta * 0.5f, hPuerta * 0.5f, 0.0f), MaterialOverride = matBlancoMetal, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		for (int sl = 1; sl <= 4; sl++)
		{
			bodyPuerta521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, hPuerta - 0.14f, 0.085f) }, Position = new Vector3(sl * 0.20f, hPuerta * 0.5f, 0.0f), MaterialOverride = matRanuraBlanca, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}
		bodyPuerta521.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.045f, 0.22f, 0.13f) }, Position = new Vector3(wPuerta - 0.12f, 1.04f, 0.0f), MaterialOverride = matAcero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuerta521.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wPuerta - 0.02f, hPuerta, 0.10f) }, Position = new Vector3(wPuerta * 0.5f, hPuerta * 0.5f, 0.0f) });

		_accesos.Add(new AccesoHito
		{
			Id = idPuerta521,
			Tipo = TipoAccesoHito.PuertaBlancaAdentro521,
			EtiquetaAbrir = "ABRIR PUERTA BLANCA",
			EtiquetaCerrar = "CERRAR PUERTA BLANCA",
			CerradaConLlave = !SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras,
			BodyA = bodyPuerta521,
			BaseTransformA = basePuerta521,
			AngA = Mathf.DegToRad(95.0f), // Bisagra izquierda, hoja +X -> +95° abre hacia ADENTRO (-Z)!
			AlAbrir = ActivarCasa521Inmediato
		});

		// 3) INTERIOR SELLADO Y NAVEGABLE DE #521 (activado bajo demanda -> 0 FPS lejos!)
		_interiorCasa521 = new Node3D
		{
			Name = "InteriorCasa521_OnDemand",
			Transform = new Transform3D(basis, new Vector3(mid.X, yS, mid.Y)),
			Visible = false
		};
		AddChild(_interiorCasa521);

		var colInt521 = new StaticBody3D { Name = "Col_InteriorCasa521", CollisionLayer = 0, CollisionMask = 0 };
		_interiorCasa521.AddChild(colInt521);

		float w521 = vAncho + 0.10f;
		float d521 = 11.50f;
		float h521 = 3.22f;

		var matPiso521 = CrearMatColor(new Color(0.75f, 0.72f, 0.66f), 0.78f, emisionSuave: 0.07f);
		var matPared521 = CrearMatColor(new Color(0.89f, 0.91f, 0.87f), 0.90f, emisionSuave: 0.13f);
		var matTecho521 = CrearMatColor(new Color(0.90f, 0.90f, 0.88f), 0.90f, emisionSuave: 0.14f);
		var matMadera521 = CrearMatColor(new Color(0.54f, 0.34f, 0.18f), 0.72f);

		// Cascarón hermético solapado con fachada frontal (z hasta +0.26) y techo (y hasta 3.45)
		CrearCaja(_interiorCasa521, "Piso521", new Vector3(0.0f, -0.05f, -d521 * 0.5f + 0.12f), Basis.Identity, new Vector3(w521 + 0.24f, 0.20f, d521 + 0.36f), matPiso521, _visDetalle, true, colInt521);
		CrearCaja(_interiorCasa521, "Techo521", new Vector3(0.0f, h521 + 0.08f, -d521 * 0.5f + 0.12f), Basis.Identity, new Vector3(w521 + 0.36f, 0.28f, d521 + 0.44f), matTecho521, _visDetalle, true, colInt521);
		CrearCaja(_interiorCasa521, "ParedFondo521", new Vector3(0.0f, h521 * 0.5f, -d521 - 0.06f), Basis.Identity, new Vector3(w521 + 0.36f, h521 + 0.48f, 0.34f), matPared521, _visDetalle, true, colInt521);
		CrearCaja(_interiorCasa521, "ParedIzq521", new Vector3(-hw, h521 * 0.5f, -d521 * 0.5f + 0.12f), Basis.Identity, new Vector3(0.36f, h521 + 0.48f, d521 + 0.46f), matPared521, _visDetalle, true, colInt521);
		CrearCaja(_interiorCasa521, "ParedDer521", new Vector3(hw, h521 * 0.5f, -d521 * 0.5f + 0.12f), Basis.Identity, new Vector3(0.36f, h521 + 0.48f, d521 + 0.46f), matPared521, _visDetalle, true, colInt521);
		// Volumen trasero exterior para que el fondo de #521 no se vacíe al activar interior
		CrearCaja(_interiorCasa521, "VolumenRear521", new Vector3(0.0f, 2.25f, -d521 - 10.2f), Basis.Identity, new Vector3(vAncho, 4.70f, 20.4f), matVerdeMenta, _visHito, true, colInt521);

		// Plafones LED de techo (0 OmniLights!)
		foreach (float lx in new[] { -2.2f, 2.0f })
			foreach (float lz in new[] { -3.2f, -8.2f })
				CrearCaja(_interiorCasa521, $"Plafon521_{lx:F0}_{lz:F0}", new Vector3(lx, h521 - 0.07f, lz), Basis.Identity, new Vector3(1.10f, 0.05f, 0.36f), BibliotecaInteriores.MatLuzTechoOn, _visDetalle);

		// Garaje abierto a la izquierda (detrás del portón blanco corredizo, completamente despejado para entrar!) + Sala/Comedor a la derecha
		ColocarCorotoMaderaHito(_interiorCasa521, "ESTANTE DE MADERA", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(-2.65f, 0.05f, -10.8f), 0.0f, new Vector3(2.15f, 2.00f, 0.52f), 24.0f, 40.0f, matMadera521, 521);
		ColocarModeloGlb(_interiorCasa521, "res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.20f, 0.05f, -5.2f), 0.0f, new Vector3(2.00f, 0.88f, 0.86f), null, colInt521);
		ColocarCorotoMaderaHito(_interiorCasa521, "MESA DE COMEDOR", "res://modelos/interiores/corotos/mesa_comedor.glb", new Vector3(2.20f, 0.05f, -8.5f), 0.0f, new Vector3(1.50f, 0.80f, 0.90f), 20.0f, 36.0f, matMadera521, 521);
		ColocarCorotoMaderaHito(_interiorCasa521, "SILLA DE MADERA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(2.20f, 0.05f, -7.7f), Mathf.Pi, new Vector3(0.50f, 0.86f, 0.50f), 5.0f, 22.0f, matMadera521, 521);
		ColocarCorotoMaderaHito(_interiorCasa521, "SILLA DE MADERA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(2.20f, 0.05f, -9.3f), 0.0f, new Vector3(0.50f, 0.86f, 0.50f), 5.0f, 22.0f, matMadera521, 521);
		ColocarModeloGlb(_interiorCasa521, "res://modelos/interiores/corotos/nevera_cocina.glb", new Vector3(3.68f, 0.05f, -10.6f), 0.0f, new Vector3(0.84f, 1.88f, 0.76f), null, colInt521);

		EstablecerColisionInterior(_interiorCasa521, false);
	}

	private void ActivarCasa521Inmediato()
	{
		_casa521PuertaAbierta = true;
		if (!_casa521Activa && _regCasa521 != null && !_regCasa521.Destruido && _interiorCasa521 != null)
		{
			_casa521Activa = true;
			_interiorCasa521.Visible = true;
			EstablecerColisionInterior(_interiorCasa521, true);
			_regCasa521.InteriorActivo = true;
			_mundo?.ReconstruirChunk(_regCasa521.Chunk);
		}
	}

	private void CrearTachasPasoPeatonal(Node3D padre, Vector2 centroXZ, Vector3 outN, Vector3 right)
	{
		int filas = 3, porFila = 14;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			InstanceCount = filas * porFila,
			Mesh = new CylinderMesh { TopRadius = 0.085f, BottomRadius = 0.105f, Height = 0.042f, RadialSegments = 6, Rings = 1 }
		};
		Color colAmarillo = new Color(0.98f, 0.84f, 0.16f), colBlanco = new Color(0.94f, 0.95f, 0.96f);
		int idx = 0;
		for (int f = 0; f < filas; f++)
		{
			for (int k = 0; k < porFila; k++)
			{
				Vector3 p = new Vector3(centroXZ.X, 0.0f, centroXZ.Y) + right * ((f - 1) * 0.36f) + outN * ((k - (porFila - 1) * 0.5f) * 0.52f);
				p.Y = Suelo(p.X, p.Z) + 0.03f;
				mm.SetInstanceTransform(idx, new Transform3D(Basis.Identity, p));
				mm.SetInstanceColor(idx, (f == 1 || (k % 2 == 0)) ? colAmarillo : colBlanco);
				idx++;
			}
		}
		padre.AddChild(new MultiMeshInstance3D
		{
			Name = "TachasReductoras_Panaderia",
			Multimesh = mm,
			MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.38f, Metallic = 0.12f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _visDetalle * 0.75f,
		});
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Rival NPC corredor y peleador de Parkour 100% en techos para "Parkour en Maracay".
/// - CharacterBody3D sólido (CollisionLayer = 1, CollisionMask = 1) con cápsula física real:
///   interactúa con puños, patadas, agarres, lanzamientos y empujones del jugador.
/// - IA AGRESIVA EN CARRERA: busca activamente interceptar y atacar cuerpo a cuerpo al jugador
///   (jabs, ganchos, patadas y empujones para sacarlo de ritmo o tirarlo de la azotea) para provocar
///   combate real durante el recorrido por los techos.
/// - Supera vallas (salto/flip), barras bajas (deslizamiento/roll), muros de escalada (climb_1m),
///   saltos obligatorios y lanzadores aéreos parabólicos.
/// </summary>
public partial class ParkourRivalNpc : CharacterBody3D
{
	public enum TipoSegmento
	{
		Correr = 0,
		RampaOPuente = 1,
		SaltoBrecha = 2,
		TrampolinAereo = 3,
		Valla = 4,
		Deslizar = 5,
		Escalar = 6,
	}

	public struct WaypointParkour
	{
		public Vector3 Pos;
		public TipoSegmento Tipo;
		public int CheckpointIdx;
	}

	public string NombreRival { get; private set; } = "RIVAL";
	public int CheckpointActual { get; private set; } = 0;
	public bool Finalizo { get; private set; } = false;
	public float TiempoFinal { get; private set; } = 0.0f;
	public bool CarreraIniciada { get; set; } = false;
	public float ProgresoRuta => _wpIdx + _segT;

	private List<WaypointParkour> _waypoints = new();
	private IReadOnlyList<ParkourRivalNpc> _companeros;
	private Jugador _jugadorRef;
	private Action<string, int> _alRecibirGolpeFlow;
	private Color _colorBaseEtiqueta = Colors.White;

	private int _wpIdx = 0;
	private float _segT = 0.0f;
	private float _segDur = 1.0f;
	private Vector3 _segIni;
	private Vector3 _segFin;
	private bool _enArcoAereo = false;
	private float _alturaArcoActual = 1.8f;
	private float _carrilLateral = 0.0f;
	private Vector3 _posMetaFinal;

	private float _velocidadBase = 7.4f;
	private int _dificultadIdx = 1;
	private float _staggerTimer = 0.0f;
	private float _grabbedTimer = 0.0f;
	private float _cooldownEmpuje = 0.0f;
	private float _cooldownAtaque = 1.2f;
	private float _ataqueWindupTimer = 0.0f;
	private float _ataqueAnimTimer = 0.0f;
	private float _persecucionTimer = 0.0f;
	private float _cooldownPersecucion = 0.0f;
	private string _clipAtaquePendiente = "kf_jab";
	private float _fuerzaAtaquePendiente = 6.2f;
	private float _rollTimer = 0.0f;
	private float _slideTimer = 0.0f;
	private float _climbTimer = 0.0f;
	private float _tiempoCarrera = 0.0f;
	private float _tiempoAtasco = 0.0f;
	private float _alturaSegura = 0.0f;
	private float _timerCaidaRescate = 0.0f;
	private Vector3 _staggerVel = Vector3.Zero;
	private int _puestoCache = 1;

	private Node3D _pivoteModelo;
	private Skeleton3D _skeleton;
	private AnimationPlayer _animPlayer;
	private AnimationLibrary _animLib;
	private Label3D _etiqueta;
	private CollisionShape3D _colShape;
	private string _animActual = "";

	public void Inicializar(
		string nombre,
		string rutaGlb,
		Color colorAcento,
		List<WaypointParkour> waypoints,
		Vector3 posSpawnExacta,
		float yawInicial,
		float velocidadBase,
		float carrilLateral,
		IReadOnlyList<ParkourRivalNpc> companeros,
		Jugador jugadorRef,
		Action<string, int> alRecibirGolpeFlow = null,
		int dificultadIdx = 1)
	{
		NombreRival = nombre;
		_colorBaseEtiqueta = colorAcento;
		_waypoints = waypoints ?? new List<WaypointParkour>();
		_velocidadBase = velocidadBase;
		_carrilLateral = carrilLateral;
		_companeros = companeros;
		_jugadorRef = jugadorRef;
		_alRecibirGolpeFlow = alRecibirGolpeFlow;
		_dificultadIdx = Mathf.Clamp(dificultadIdx, 0, 2);
		_cooldownAtaque = (float)GD.RandRange(0.9, 2.0);
		Name = $"ParkourRival_{nombre.Replace(" ", "_")}";

		CollisionLayer = 1;
		CollisionMask = 1;
		FloorMaxAngle = Mathf.DegToRad(54.0f);
		FloorSnapLength = 0.35f;

		_colShape = new CollisionShape3D
		{
			Name = "ColRivalParkour",
			Shape = new CapsuleShape3D { Radius = 0.34f, Height = 1.72f },
			Position = new Vector3(0.0f, 0.86f, 0.0f),
		};
		AddChild(_colShape);

		ConstruirModelo(rutaGlb, colorAcento);

		GlobalPosition = posSpawnExacta;
		_alturaSegura = posSpawnExacta.Y;
		Rotation = new Vector3(0.0f, yawInicial, 0.0f);
		_wpIdx = 0;
		_segT = 0.0f;
		CheckpointActual = 0;

		if (_waypoints.Count > 0)
		{
			Vector3 lastPos = _waypoints[_waypoints.Count - 1].Pos;
			Vector3 prevPos = _waypoints.Count >= 2 ? _waypoints[_waypoints.Count - 2].Pos : lastPos + Vector3.Forward;
			Vector3 dMeta = new Vector3(lastPos.X - prevPos.X, 0.0f, lastPos.Z - prevPos.Z);
			Vector3 rightMeta = dMeta.LengthSquared() > 0.001f
				? new Vector3(-dMeta.Z, 0.0f, dMeta.X).Normalized()
				: Vector3.Right;
			_posMetaFinal = lastPos + rightMeta * Mathf.Clamp(_carrilLateral * 1.15f, -1.6f, 1.6f);
		}
		else
		{
			_posMetaFinal = posSpawnExacta;
		}

		PrepararSiguienteSegmento();

		_etiqueta = new Label3D
		{
			Text = nombre,
			Position = new Vector3(0.0f, 2.06f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false,
			FixedSize = true,
			PixelSize = 0.0019f,
			FontSize = 23,
			OutlineSize = 5,
			Modulate = colorAcento,
			OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.92f),
		};
		AddChild(_etiqueta);
		ReproducirAnim("loco_idle", 0.08f, 1.0f);
	}

	public float CalcularProgresoCarrera(IReadOnlyList<Vector3> checkpoints)
	{
		if (Finalizo) return 1000000.0f - TiempoFinal;
		if (checkpoints == null || checkpoints.Count == 0) return ProgresoRuta;
		int sigCp = Mathf.Clamp(CheckpointActual + 1, 0, checkpoints.Count - 1);
		float dist = GlobalPosition.DistanceTo(checkpoints[sigCp]);
		return sigCp * 1000.0f - dist;
	}

	private void ConstruirModelo(string rutaGlb, Color colorFallback)
	{
		_pivoteModelo = new Node3D { Name = "ModeloRival" };
		AddChild(_pivoteModelo);

		var scene = ResourceLoader.Load<PackedScene>(rutaGlb);
		if (scene == null)
		{
			_pivoteModelo.AddChild(new MeshInstance3D
			{
				Mesh = new CapsuleMesh { Radius = 0.28f, Height = 1.65f },
				Position = new Vector3(0.0f, 0.85f, 0.0f),
				MaterialOverride = new StandardMaterial3D { AlbedoColor = colorFallback },
			});
			return;
		}

		var raiz = scene.Instantiate<Node3D>();
		raiz.Name = "RigInst";
		_pivoteModelo.AddChild(raiz);

		_skeleton = BuscarEsqueleto(raiz);
		if (_skeleton != null)
		{
			_skeleton.Name = "Skeleton3D";
			var padreSkel = _skeleton.GetParent();
			foreach (Node c in padreSkel.GetChildren())
			{
				if (c is AnimationPlayer oldAp) oldAp.QueueFree();
			}
			_animPlayer = new AnimationPlayer
			{
				Name = "AnimPlayerRival",
				RootNode = new NodePath(".."),
			};
			padreSkel.AddChild(_animPlayer);
			_animLib = AvatarCatalog.ObtenerAnimLibraryCompartida();
			if (_animLib != null) _animPlayer.AddAnimationLibrary("", _animLib);
		}

		float minY = CalcularMinYPiesLocal(raiz, _skeleton);
		if (Mathf.IsFinite(minY) && Mathf.Abs(minY) > 0.01f && Mathf.Abs(minY) < 1.5f)
		{
			raiz.Position = new Vector3(0.0f, -minY, 0.0f);
		}
	}

	private static Skeleton3D BuscarEsqueleto(Node n)
	{
		if (n is Skeleton3D s) return s;
		foreach (Node c in n.GetChildren())
		{
			var r = BuscarEsqueleto(c);
			if (r != null) return r;
		}
		return null;
	}

	private static float CalcularMinYPiesLocal(Node3D raiz, Skeleton3D skel)
	{
		if (skel != null)
		{
			int lF = skel.FindBone("LeftFoot");
			int rF = skel.FindBone("RightFoot");
			if (lF >= 0 || rF >= 0)
			{
				float yFoot = float.MaxValue;
				if (lF >= 0) yFoot = Mathf.Min(yFoot, (skel.Transform * skel.GetBoneGlobalRest(lF)).Origin.Y);
				if (rF >= 0) yFoot = Mathf.Min(yFoot, (skel.Transform * skel.GetBoneGlobalRest(rF)).Origin.Y);
				if (yFoot < 900.0f) return yFoot - 0.07f;
			}
		}
		float minY = float.MaxValue;
		var q = new Queue<Node>();
		q.Enqueue(raiz);
		while (q.Count > 0)
		{
			var cur = q.Dequeue();
			if (cur is MeshInstance3D mi && mi.Mesh != null)
			{
				minY = Mathf.Min(minY, mi.GetAabb().Position.Y);
			}
			foreach (Node c in cur.GetChildren()) q.Enqueue(c);
		}
		return minY < 900.0f ? minY : 0.0f;
	}

	private void ReproducirAnim(string clip, float blend = 0.10f, float speed = 1.0f, bool reiniciarSiIgual = false)
	{
		if (_animPlayer == null || _animLib == null) return;
		if (!_animLib.HasAnimation(clip))
		{
			if (_animLib.HasAnimation("loco_idle")) clip = "loco_idle";
			else return;
		}
		if (!reiniciarSiIgual && _animActual == clip && _animPlayer.IsPlaying())
		{
			_animPlayer.SpeedScale = speed;
			return;
		}
		_animActual = clip;
		_animPlayer.SpeedScale = speed;
		if (reiniciarSiIgual) _animPlayer.Stop();
		_animPlayer.Play(clip, blend);
	}

	public void ActualizarEtiquetaRango(int puesto)
	{
		_puestoCache = puesto;
		if (_etiqueta != null)
		{
			_etiqueta.Text = $"#{puesto} {NombreRival}";
			_etiqueta.Modulate = _colorBaseEtiqueta;
		}
	}

	public bool AplicarEmpujon(Vector3 dirHorizontal, float fuerza = 6.2f)
	{
		if (_cooldownEmpuje > 0.0f) return false;
		Vector3 d = new Vector3(dirHorizontal.X, 0.0f, dirHorizontal.Z);
		if (d.LengthSquared() < 0.001f) d = -GlobalTransform.Basis.Z;
		d = d.Normalized();
		_staggerVel = d * fuerza;
		_staggerTimer = 0.72f;
		_cooldownEmpuje = 0.50f;
		_ataqueWindupTimer = 0.0f;
		_ataqueAnimTimer = 0.0f;
		_enArcoAereo = false;
		RotarHacia(-d, 1.0f);
		ReproducirAnim("kf_knockback", 0.05f, 1.25f, reiniciarSiIgual: true);
		return true;
	}

	public void RecibirGolpeKungFu(Vector3 dirHorizontal, float fuerza, bool esPesado, bool esCabeza)
	{
		Vector3 d = new Vector3(dirHorizontal.X, 0.0f, dirHorizontal.Z);
		if (d.LengthSquared() < 0.001f) d = -GlobalTransform.Basis.Z;
		d = d.Normalized();
		_staggerVel = d * Mathf.Clamp(fuerza, 3.6f, 12.2f);
		_staggerTimer = esPesado ? 1.15f : 0.56f;
		_ataqueWindupTimer = 0.0f;
		_ataqueAnimTimer = 0.0f;
		_cooldownAtaque = Mathf.Min(_cooldownAtaque, 0.35f); // ¡Se enfurece y busca responder apenas se recupera!
		_enArcoAereo = false;
		RotarHacia(-d, 1.0f);

		string clip = esPesado
			? "ma_knock_a"
			: (esCabeza ? "ma_hit_a" : "kf_hit_chest");
		ReproducirAnim(clip, 0.04f, esPesado ? 1.22f : 1.18f, reiniciarSiIgual: true);
		_alRecibirGolpeFlow?.Invoke(esPesado ? $"¡NOQUEASTE A {NombreRival}!" : $"GOLPE A {NombreRival}", esPesado ? 160 : 75);
	}

	public bool IniciarAgarreRecibido(Vector3 posObjetivo, float yawMirar, float duracion)
	{
		_grabbedTimer = Mathf.Max(0.4f, duracion);
		_staggerTimer = 0.0f;
		_ataqueWindupTimer = 0.0f;
		_ataqueAnimTimer = 0.0f;
		_staggerVel = Vector3.Zero;
		_enArcoAereo = false;
		GlobalPosition = posObjetivo;
		Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		ReproducirAnim("ma_grab_idle_b", 0.05f, 1.0f, reiniciarSiIgual: true);
		return true;
	}

	public void MantenerAgarreRecibido(Vector3 posObjetivo, float yawMirar)
	{
		_grabbedTimer = Mathf.Max(_grabbedTimer, 0.35f);
		GlobalPosition = GlobalPosition.Lerp(posObjetivo, 0.55f);
		Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		Velocity = Vector3.Zero;
	}

	public void RecibirGolpeEnAgarre()
	{
		_grabbedTimer = Mathf.Max(_grabbedTimer, 1.4f);
		ReproducirAnim("ma_grab_hit_b", 0.04f, 1.22f, reiniciarSiIgual: true);
		_alRecibirGolpeFlow?.Invoke($"RODILLAZO EN AGARRE A {NombreRival}", 110);
	}

	public void RomperAgarreRecibido(Vector3 dirHorizontal, float fuerza, bool derribo)
	{
		_grabbedTimer = 0.0f;
		if (fuerza <= 0.01f)
		{
			_staggerTimer = 0.20f;
			_staggerVel = Vector3.Zero;
			return;
		}
		Vector3 d = new Vector3(dirHorizontal.X, 0.0f, dirHorizontal.Z);
		if (d.LengthSquared() < 0.001f) d = -GlobalTransform.Basis.Z;
		d = d.Normalized();
		_staggerVel = d * Mathf.Clamp(fuerza, 3.4f, 12.8f);
		_staggerTimer = derribo ? 1.32f : 0.78f;
		_cooldownAtaque = 0.35f;
		_enArcoAereo = false;
		RotarHacia(-d, 1.0f);
		ReproducirAnim(derribo ? "ma_knock_a" : "ma_grab_break_b", 0.04f, 1.20f, reiniciarSiIgual: true);
		_alRecibirGolpeFlow?.Invoke($"¡LANZASTE A {NombreRival}!", derribo ? 185 : 95);
	}

	private Vector3 CalcularDestinoConCarril(int idxDest)
	{
		if (idxDest < 0 || idxDest >= _waypoints.Count) return GlobalPosition;
		if (idxDest == _waypoints.Count - 1) return _posMetaFinal;

		var wp = _waypoints[idxDest];
		Vector3 posPrev = idxDest > 0 ? _waypoints[idxDest - 1].Pos : GlobalPosition;
		Vector3 d = new Vector3(wp.Pos.X - posPrev.X, 0.0f, wp.Pos.Z - posPrev.Z);
		if (d.LengthSquared() < 0.01f && idxDest + 1 < _waypoints.Count)
		{
			Vector3 posSig = _waypoints[idxDest + 1].Pos;
			d = new Vector3(posSig.X - wp.Pos.X, 0.0f, posSig.Z - wp.Pos.Z);
		}
		Vector3 right = d.LengthSquared() > 0.001f
			? new Vector3(-d.Z, 0.0f, d.X).Normalized()
			: Vector3.Right;

		float maxCarril = (wp.Tipo == TipoSegmento.RampaOPuente || wp.Tipo == TipoSegmento.SaltoBrecha || wp.Tipo == TipoSegmento.TrampolinAereo || wp.Tipo == TipoSegmento.Valla || wp.Tipo == TipoSegmento.Deslizar || wp.Tipo == TipoSegmento.Escalar)
			? 0.58f
			: 0.95f;
		float lat = Mathf.Clamp(_carrilLateral, -maxCarril, maxCarril);
		return wp.Pos + right * lat;
	}

	private void PrepararSiguienteSegmento()
	{
		if (_waypoints.Count < 2 || _wpIdx >= _waypoints.Count - 1)
		{
			Finalizo = true;
			TiempoFinal = _tiempoCarrera;
			ReproducirAnim("loco_idle", 0.12f, 1.0f);
			return;
		}
		_segIni = GlobalPosition;
		_segFin = CalcularDestinoConCarril(_wpIdx + 1);
		_segT = 0.0f;
		_tiempoAtasco = 0.0f;

		var tipoDest = _waypoints[_wpIdx + 1].Tipo;
		_enArcoAereo = (tipoDest == TipoSegmento.SaltoBrecha || tipoDest == TipoSegmento.TrampolinAereo || tipoDest == TipoSegmento.Valla || tipoDest == TipoSegmento.Escalar);
		float dist = Mathf.Max(0.4f, _segIni.DistanceTo(_segFin));

		if (tipoDest == TipoSegmento.TrampolinAereo)
		{
			_alturaArcoActual = Mathf.Clamp(dist * 0.28f + Mathf.Max(0.0f, _segFin.Y - _segIni.Y) * 0.45f, 2.6f, 6.2f);
			_segDur = Mathf.Clamp(dist / (_velocidadBase * 1.42f), 0.45f, 2.4f);
		}
		else if (tipoDest == TipoSegmento.SaltoBrecha)
		{
			_alturaArcoActual = Mathf.Clamp(dist * 0.24f, 1.25f, 3.2f);
			_segDur = Mathf.Clamp(dist / (_velocidadBase * 1.18f), 0.35f, 1.8f);
		}
		else if (tipoDest == TipoSegmento.Valla)
		{
			_alturaArcoActual = 1.22f;
			_segDur = Mathf.Clamp(dist / (_velocidadBase * 1.05f), 0.30f, 1.2f);
		}
		else if (tipoDest == TipoSegmento.Escalar)
		{
			_alturaArcoActual = 0.55f;
			_segDur = Mathf.Clamp(dist / (_velocidadBase * 0.78f), 0.45f, 1.2f);
			_climbTimer = _segDur;
		}
		else
		{
			if (tipoDest == TipoSegmento.Deslizar)
			{
				_slideTimer = 0.78f;
			}
			_segDur = Mathf.Clamp(dist / _velocidadBase, 0.25f, 4.5f);
		}

		_alturaSegura = Mathf.Min(_segIni.Y, _segFin.Y);
		CheckpointActual = _waypoints[_wpIdx].CheckpointIdx;
	}

	private void RotarHacia(Vector3 dirHorizontal, float factorLerp)
	{
		Vector3 d = new Vector3(dirHorizontal.X, 0.0f, dirHorizontal.Z);
		if (d.LengthSquared() < 0.001f) return;
		float yawObj = Mathf.Atan2(-d.X, -d.Z);
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawObj, Mathf.Clamp(factorLerp, 0.0f, 1.0f)), 0.0f);
	}

	private Vector3 CalcularEmpujeSeparacion()
	{
		Vector3 empuje = Vector3.Zero;
		Vector3 miPos = GlobalPosition;

		if (_companeros != null)
		{
			foreach (var otro in _companeros)
			{
				if (otro == null || otro == this || !IsInstanceValid(otro)) continue;
				Vector3 diff = miPos - otro.GlobalPosition;
				if (Mathf.Abs(diff.Y) > 1.75f) continue;
				diff.Y = 0.0f;
				float d = diff.Length();
				const float minSepNpc = 0.88f;
				if (d < minSepNpc)
				{
					Vector3 dir = d > 0.001f
						? diff / d
						: new Vector3(Mathf.Cos(GetInstanceId() * 1.37f), 0.0f, Mathf.Sin(GetInstanceId() * 1.37f));
					empuje += dir * ((minSepNpc - d) * 6.5f);
				}
			}
		}

		if (_jugadorRef != null && IsInstanceValid(_jugadorRef))
		{
			Vector3 diffJ = miPos - _jugadorRef.GlobalPosition;
			if (Mathf.Abs(diffJ.Y) <= 1.75f)
			{
				diffJ.Y = 0.0f;
				float dJ = diffJ.Length();
				const float minSepJug = 0.72f;
				if (dJ < minSepJug)
				{
					Vector3 dirJ = dJ > 0.001f ? diffJ / dJ : GlobalTransform.Basis.X;
					empuje += dirJ * ((minSepJug - dJ) * 6.8f);
				}
			}
		}

		return empuje;
	}

	private void ActualizarAlturaCapsula(bool agachado, float dt)
	{
		if (_colShape?.Shape is not CapsuleShape3D cap) return;
		float hObj = agachado ? 0.78f : 1.72f;
		float yObj = agachado ? 0.39f : 0.86f;
		if (Mathf.Abs(cap.Height - hObj) > 0.01f)
		{
			cap.Height = Mathf.Lerp(cap.Height, hObj, Mathf.Clamp(dt * 18.0f, 0.0f, 1.0f));
			_colShape.Position = new Vector3(0.0f, Mathf.Lerp(_colShape.Position.Y, yObj, Mathf.Clamp(dt * 18.0f, 0.0f, 1.0f)), 0.0f);
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
		if (_cooldownEmpuje > 0.0f) _cooldownEmpuje = Mathf.Max(0.0f, _cooldownEmpuje - dt);
		if (_cooldownAtaque > 0.0f) _cooldownAtaque = Mathf.Max(0.0f, _cooldownAtaque - dt);
		if (_cooldownPersecucion > 0.0f) _cooldownPersecucion = Mathf.Max(0.0f, _cooldownPersecucion - dt);
		if (_slideTimer > 0.0f) _slideTimer = Mathf.Max(0.0f, _slideTimer - dt);
		if (_climbTimer > 0.0f) _climbTimer = Mathf.Max(0.0f, _climbTimer - dt);

		ActualizarAlturaCapsula(_slideTimer > 0.0f, dt);

		Vector3 sep = CalcularEmpujeSeparacion();

		if (_grabbedTimer > 0.0f)
		{
			_grabbedTimer = Mathf.Max(0.0f, _grabbedTimer - dt);
			Velocity = Vector3.Zero;
			return;
		}

		// 1. Reacción física a golpes Kung Fu o empujón del jugador
		if (_staggerTimer > 0.0f)
		{
			_staggerTimer -= dt;
			Vector3 vStag = new Vector3(_staggerVel.X + sep.X, IsOnFloor() ? -1.5f : Mathf.Max(Velocity.Y - 22.0f * dt, -18.0f), _staggerVel.Z + sep.Z);
			Velocity = vStag;
			MoveAndSlide();
			_staggerVel = _staggerVel.Lerp(Vector3.Zero, Mathf.Clamp(dt * 4.2f, 0.0f, 1.0f));

			// Si el jugador lo tiró de la azotea de un golpe o lanzamiento -> ¡bonus K.O. de azotea!
			if (GlobalPosition.Y < _alturaSegura - 6.5f)
			{
				_timerCaidaRescate += dt;
				if (_timerCaidaRescate >= 0.85f)
				{
					_timerCaidaRescate = 0.0f;
					_staggerTimer = 0.0f;
					_staggerVel = Vector3.Zero;
					_alRecibirGolpeFlow?.Invoke($"¡TIRASTE A {NombreRival} DEL TECHO!", 220);
					GlobalPosition = CalcularDestinoConCarril(Mathf.Clamp(_wpIdx, 0, Math.Max(0, _waypoints.Count - 1))) + Vector3.Up * 0.12f;
					Velocity = Vector3.Zero;
				}
			}
			else
			{
				_timerCaidaRescate = 0.0f;
			}

			if (_staggerTimer <= 0.0f && !Finalizo && CarreraIniciada)
			{
				_segIni = GlobalPosition;
				_segT = 0.0f;
				float dist = Mathf.Max(0.4f, _segIni.DistanceTo(_segFin));
				_segDur = Mathf.Clamp(dist / _velocidadBase, 0.25f, 4.5f);
			}
			return;
		}

		if (!CarreraIniciada || Finalizo)
		{
			if (sep.LengthSquared() > 0.04f)
			{
				Velocity = new Vector3(sep.X, IsOnFloor() ? -1.5f : -6.0f, sep.Z);
				MoveAndSlide();
			}
			ReproducirAnim("loco_idle", 0.12f, 1.0f);
			return;
		}

		_tiempoCarrera += dt;
		if (_rollTimer > 0.0f) _rollTimer -= dt;

		// 1B. Ejecución de golpe cuerpo a cuerpo sorpresivo contra el jugador (sin avisos ni carteles previos)
		if (_ataqueWindupTimer > 0.0f)
		{
			_ataqueWindupTimer -= dt;
			if (_jugadorRef != null && IsInstanceValid(_jugadorRef))
			{
				Vector3 aJug = _jugadorRef.GlobalPosition - GlobalPosition;
				RotarHacia(aJug, dt * 22.0f);
				Vector3 dirA = new Vector3(aJug.X, 0.0f, aJug.Z);
				dirA = dirA.LengthSquared() > 0.001f ? dirA.Normalized() : -GlobalTransform.Basis.Z;
				Velocity = new Vector3(dirA.X * 4.4f, IsOnFloor() ? -1.5f : Mathf.Max(Velocity.Y - 22.0f * dt, -18.0f), dirA.Z * 4.4f);
				MoveAndSlide();

				if (_ataqueWindupTimer <= 0.0f)
				{
					float dJ = new Vector2(aJug.X, aJug.Z).Length();
					if (dJ <= 2.40f && Mathf.Abs(aJug.Y) <= 1.6f)
					{
						_jugadorRef.RecibirEmpujonParkour(dirA, _fuerzaAtaquePendiente);
					}
					_ataqueAnimTimer = 0.24f;
					_cooldownAtaque = _dificultadIdx switch { 0 => 2.8f, 2 => 1.25f, _ => 1.90f };
					_cooldownPersecucion = _dificultadIdx switch { 0 => 2.4f, 2 => 1.0f, _ => 1.65f };
					_persecucionTimer = 0.0f;
				}
			}
			else
			{
				_ataqueWindupTimer = 0.0f;
			}
			return;
		}
		if (_ataqueAnimTimer > 0.0f)
		{
			_ataqueAnimTimer -= dt;
			Velocity = new Vector3(0.0f, IsOnFloor() ? -1.5f : Mathf.Max(Velocity.Y - 22.0f * dt, -18.0f), 0.0f);
			MoveAndSlide();
			return;
		}

		// 2. Saltos parabólicos sobre brechas, trampolines aéreos, vallas y muros de escalada
		if (_enArcoAereo)
		{
			_segT += dt / Mathf.Max(0.15f, _segDur);
			Vector3 dFlat = new Vector3(_segFin.X - _segIni.X, 0.0f, _segFin.Z - _segIni.Z);
			RotarHacia(dFlat, dt * 10.0f);

			if (_segT >= 1.0f)
			{
				GlobalPosition = _segFin;
				Velocity = Vector3.Zero;
				var tipoPrev = _waypoints[Mathf.Clamp(_wpIdx + 1, 0, _waypoints.Count - 1)].Tipo;
				_wpIdx++;
				PrepararSiguienteSegmento();
				if (!Finalizo && (tipoPrev == TipoSegmento.SaltoBrecha || tipoPrev == TipoSegmento.TrampolinAereo))
				{
					_rollTimer = 0.44f;
					string clipRoll = (GD.Randi() % 2 == 0) ? "pk_roll_acro" : "pk_dive_roll";
					ReproducirAnim(clipRoll, 0.06f, clipRoll == "pk_roll_acro" ? 1.55f : 2.10f);
				}
				return;
			}

			Vector3 pos = _segIni.Lerp(_segFin, _segT);
			pos.Y += 4.0f * _segT * (1.0f - _segT) * _alturaArcoActual;
			pos += sep * (dt * 0.25f);
			GlobalPosition = pos;

			var tipoCur = _waypoints[Mathf.Clamp(_wpIdx + 1, 0, _waypoints.Count - 1)].Tipo;
			if (tipoCur == TipoSegmento.Escalar)
			{
				ReproducirAnim("climb_1m", 0.06f, 1.35f);
			}
			else
			{
				float dist = _segIni.DistanceTo(_segFin);
				string flip = (tipoCur == TipoSegmento.TrampolinAereo || dist >= 4.2f) ? "pk_front_flip_run" : "loco_jump";
				float spd = flip == "pk_front_flip_run" ? Mathf.Clamp(1.20f / Mathf.Max(0.55f, _segDur), 0.95f, 1.65f) : 1.05f;
				ReproducirAnim(flip, 0.08f, spd);
			}
			return;
		}

		// 3. IA AGRESIVA EN AZOTEAS: si el jugador está en el mismo techo y cerca, interceptarlo y golpearlo!
		Vector3 hacia = _segFin - GlobalPosition;
		Vector3 haciaXZ = new Vector3(hacia.X, 0.0f, hacia.Z);
		float distXZ = haciaXZ.Length();
		float distTotalSeg = Mathf.Max(0.4f, new Vector2(_segFin.X - _segIni.X, _segFin.Z - _segIni.Z).Length());
		_segT = Mathf.Clamp(1.0f - (distXZ / distTotalSeg), 0.0f, 0.99f);

		if (distXZ <= 0.85f && Mathf.Abs(hacia.Y) <= 1.95f)
		{
			_wpIdx++;
			PrepararSiguienteSegmento();
			return;
		}

		Vector3 dirHoriz = distXZ > 0.001f ? (haciaXZ / distXZ) : -GlobalTransform.Basis.Z;
		float velCarrera = _velocidadBase;

		if (_jugadorRef != null && IsInstanceValid(_jugadorRef) && !_jugadorRef.EstaMuerto && _cooldownAtaque <= 0.0f && _slideTimer <= 0.0f)
		{
			Vector3 aJug = _jugadorRef.GlobalPosition - GlobalPosition;
			float dyJug = Mathf.Abs(aJug.Y);
			float dJugXZ = new Vector2(aJug.X, aJug.Z).Length();
			float radioIntercepcion = _dificultadIdx switch { 0 => 5.4f, 2 => 8.5f, _ => 7.0f };

			if (dyJug <= 1.65f && dJugXZ <= 1.95f)
			{
				// ¡A alcance de golpe! Lanzar ataque sorpresivo directo sin avisos ni carteles
				int rollAtk = (int)(GD.Randi() % 4);
				_clipAtaquePendiente = rollAtk switch
				{
					0 => "kf_jab",
					1 => "kf_cross",
					2 => "kf_hook",
					_ => "kf_kick",
				};
				_fuerzaAtaquePendiente = rollAtk == 3 ? 7.8f : (rollAtk == 2 ? 6.8f : 5.6f);
				_ataqueWindupTimer = 0.06f;
				RotarHacia(aJug, 1.0f);
				ReproducirAnim(_clipAtaquePendiente, 0.04f, 1.42f, reiniciarSiIgual: true);
				return;
			}
			else if (dyJug <= 1.65f && dJugXZ <= radioIntercepcion && _cooldownPersecucion <= 0.0f)
			{
				// Desviarse agresivamente hacia el jugador en la azotea para acorralarlo y golpearlo (sin abandonar la carrera > 2.2s)
				_persecucionTimer += dt;
				if (_persecucionTimer <= 2.2f)
				{
					Vector3 dirJug = new Vector3(aJug.X, 0.0f, aJug.Z).Normalized();
					// Mezclar 72% hacia jugador + 28% hacia meta para interceptarlo en carrera
					dirHoriz = (dirJug * 0.72f + dirHoriz * 0.28f).Normalized();
					velCarrera = _velocidadBase * 1.12f;
				}
				else
				{
					_persecucionTimer = 0.0f;
					_cooldownPersecucion = 2.0f;
				}
			}
		}

		RotarHacia(dirHoriz, dt * 11.0f);

		Vector3 posAntes = GlobalPosition;
		float vy = IsOnFloor() ? -1.5f : Mathf.Max(Velocity.Y - 22.0f * dt, -18.0f);
		if (hacia.Y > 0.25f && IsOnWall())
		{
			vy = 6.6f;
		}
		Velocity = new Vector3(dirHoriz.X * velCarrera + sep.X, vy, dirHoriz.Z * velCarrera + sep.Z);
		MoveAndSlide();

		// Detección anti-atasco (si un obstáculo de azotea frena > 0.38s, salta limpiamente)
		float avance = new Vector2(GlobalPosition.X - posAntes.X, GlobalPosition.Z - posAntes.Z).Length();
		if (avance < velCarrera * dt * 0.22f)
		{
			_tiempoAtasco += dt;
			if (_tiempoAtasco >= 0.38f)
			{
				_tiempoAtasco = 0.0f;
				Velocity = new Vector3(dirHoriz.X * (velCarrera * 0.92f), 7.8f, dirHoriz.Z * (velCarrera * 0.92f));
				MoveAndSlide();
				ReproducirAnim("loco_jump", 0.06f, 1.15f);
				return;
			}
		}
		else
		{
			_tiempoAtasco = 0.0f;
		}

		// Rescate si cayó accidentalmente de una azotea
		if (GlobalPosition.Y < _alturaSegura - 6.5f)
		{
			GlobalPosition = CalcularDestinoConCarril(Mathf.Clamp(_wpIdx, 0, Math.Max(0, _waypoints.Count - 1))) + Vector3.Up * 0.12f;
			Velocity = Vector3.Zero;
		}

		if (_slideTimer > 0.0f)
		{
			ReproducirAnim("kf_slide", 0.06f, 1.35f);
		}
		else if (_rollTimer <= 0.0f)
		{
			ReproducirAnim(IsOnFloor() ? "loco_run_fast" : "loco_jump", 0.12f, Mathf.Clamp(velCarrera / 6.8f, 0.95f, 1.50f));
		}
	}
}

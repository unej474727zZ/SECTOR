using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Vida nocturna y urbana en monopatín eléctrico para La Coromoto:
/// - Grupos de NPCs en monopatines eléctricos (más activos al caer la tarde y de noche, pocos de día)
///   haciendo carreras por avenidas, paseando en manada o reunidos en esquinas con luces automáticas LED.
/// - Reacción natural de susto/espanto: si el jugador les pasa encima a toda velocidad en moto, tanque,
///   monopatín o corriendo, volantean brusco hacia la acera, levantan los brazos y, en un roce extremo,
///   abandonan el monopatín rodando en la calle (dejándolo utilizable para el jugador) mientras huyen a pie.
/// </summary>
public partial class GestorMonopatinesNpc : Node3D
{
	private enum EstadoGrupo
	{
		Paseo,
		Carrera,
		Esquina
	}

	private sealed class RiderNpc
	{
		public Node3D Raiz;
		public AnimatableBody3D ColBody;
		public Node3D CuerpoMoto;
		public Node3D CuerpoHumano;
		public Node3D BrazoIzq;
		public Node3D BrazoDer;
		public MeshInstance3D FaroMesh;
		public MeshInstance3D NeonMesh;
		public StandardMaterial3D MatFaroOn, MatFaroOff;
		public StandardMaterial3D MatNeonOn, MatNeonOff;
		public Vector3 Pos;
		public float Yaw;
		public float VelActual;
		public float OffsetCarril;
		public float OffsetProgreso;
		public float FactorVelPersonal;
		public Color ColorNeon;
		public int GrupoIdx;

		// Estado de susto / huida
		public float TimerEspanto;
		public Vector3 DirHuida;
		public bool AbandonoMonopatin;
		public float TimerReagrupar;
		public bool VisibleActivo;
	}

	private sealed class GrupoScooter
	{
		public int Indice;
		public bool SoloNocturno;
		public EstadoGrupo Estado;
		public float TimerEstado;
		public int IndiceCalle;
		public int PuntoIdx;
		public int Sentido = 1;
		public Vector3 PosLider;
		public float VelObjetivo = 6.5f;
	}

	private Mundo _mundo;
	private Jugador _jugador;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private bool _esMovil;
	private readonly List<GrupoScooter> _grupos = new();
	private readonly List<RiderNpc> _riders = new();
	private readonly List<Vector3[]> _rutasCalles = new();
	private float _acumTiempo = 0.0f;
	private float _cooldownAlertaSusto = 0.0f;
	private bool _ultEstadoLuces = false;

	private static readonly Color[] ColoresRopa =
	{
		new Color(0.14f, 0.42f, 0.86f),
		new Color(0.84f, 0.22f, 0.26f),
		new Color(0.18f, 0.68f, 0.40f),
		new Color(0.92f, 0.72f, 0.16f),
		new Color(0.58f, 0.28f, 0.82f),
		new Color(0.18f, 0.20f, 0.24f),
	};

	private static readonly Color[] ColoresNeon =
	{
		new Color(0.16f, 0.94f, 1.00f),
		new Color(1.00f, 0.52f, 0.12f),
		new Color(0.28f, 1.00f, 0.52f),
		new Color(1.00f, 0.20f, 0.52f),
		new Color(0.76f, 0.42f, 1.00f),
	};

	private static readonly string[] GritosSusto =
	{
		"😱 ¡EPALE LOCO, CUIDADO!",
		"😱 ¡CASI NOS ATROPELLAS!",
		"😱 ¡FRENA, FRENA!",
		"😱 ¡AY MI MADRE, SE NOS VIENE ENCIMA!",
	};

	public void Inicializar(Mundo mundo, Jugador jugador, GestorDestruccion gestor, GestorCombate combate)
	{
		_mundo = mundo;
		_jugador = jugador;
		_gestor = gestor;
		_combate = combate;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "GestorMonopatinesNpc";

		RecopilarRutasCalles();
		if (_rutasCalles.Count == 0) return;

		int totalGrupos = _esMovil ? 2 : 4;
		int ridersPorGrupo = _esMovil ? 2 : 3;
		var rng = new Random(77412);

		var box = new BoxMesh { Size = Vector3.One };
		var cyl = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1.0f, RadialSegments = 8, Rings = 1 };
		var sph = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 8, Rings = 5 };

		for (int g = 0; g < totalGrupos; g++)
		{
			int rutaIdx = rng.Next(_rutasCalles.Count);
			var ruta = _rutasCalles[rutaIdx];
			int ptIdx = rng.Next(ruta.Length);
			// Grupo 0 sale siempre (día y noche); los demás grupos salen principalmente al atardecer/noche
			bool soloNoche = g >= 1;
			EstadoGrupo estIni = (g % 2 == 0) ? EstadoGrupo.Carrera : EstadoGrupo.Paseo;

			var grp = new GrupoScooter
			{
				Indice = g,
				SoloNocturno = soloNoche,
				Estado = estIni,
				TimerEstado = 14.0f + (float)rng.NextDouble() * 18.0f,
				IndiceCalle = rutaIdx,
				PuntoIdx = ptIdx,
				Sentido = rng.NextDouble() > 0.5 ? 1 : -1,
				PosLider = ruta[ptIdx],
				VelObjetivo = estIni == EstadoGrupo.Carrera ? 12.6f : 6.4f
			};
			_grupos.Add(grp);

			for (int k = 0; k < ridersPorGrupo; k++)
			{
				var rider = CrearRiderVisual(g, k, grp.PosLider, box, cyl, sph, rng);
				_riders.Add(rider);
			}
		}

		TelemetriaLive.Info("SCOOTER_NPC", $"Grupos NPC en monopatín listos: {_grupos.Count} grupos ({_riders.Count} riders) sobre {_rutasCalles.Count} rutas.");
	}

	private void RecopilarRutasCalles()
	{
		_rutasCalles.Clear();
		var tramos = _mundo?.ObtenerTramosCalles();
		if (tramos == null) return;
		foreach (var tr in tramos)
		{
			if (tr?.Puntos3D == null || tr.Puntos3D.Length < 4) continue;
			float lenTotal = 0.0f;
			for (int i = 1; i < tr.Puntos3D.Length; i++) lenTotal += tr.Puntos3D[i].DistanceTo(tr.Puntos3D[i - 1]);
			if (lenTotal < 45.0f) continue;
			_rutasCalles.Add(tr.Puntos3D);
		}
	}

	private RiderNpc CrearRiderVisual(int grupoIdx, int slot, Vector3 posIni, BoxMesh box, CylinderMesh cyl, SphereMesh sph, Random rng)
	{
		Color colNeon = ColoresNeon[(grupoIdx + slot) % ColoresNeon.Length];
		Color colCamisa = ColoresRopa[rng.Next(ColoresRopa.Length)];
		Color colPiel = new Color(0.76f, 0.58f, 0.44f);
		Color colPant = new Color(0.14f, 0.16f, 0.22f);

		var matChasis = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.12f, 0.14f), Roughness = 0.42f, Metallic = 0.55f };
		var matFaroOn = new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = new Color(1.0f, 0.96f, 0.84f), EmissionEnergyMultiplier = 4.2f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		var matFaroOff = new StandardMaterial3D { AlbedoColor = new Color(0.58f, 0.62f, 0.68f), Roughness = 0.3f };
		var matNeonOn = new StandardMaterial3D { AlbedoColor = colNeon, EmissionEnabled = true, Emission = colNeon, EmissionEnergyMultiplier = 3.0f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		var matNeonOff = new StandardMaterial3D { AlbedoColor = colNeon * 0.45f, Roughness = 0.5f };

		float visNpc = _esMovil ? 85.0f : 220.0f;
		var raiz = new Node3D { Name = $"ScooterNpc_{grupoIdx}_{slot}", Position = posIni };
		AddChild(raiz);
		// Colisionador físico sólido en capa 4 para no atravesar a los jóvenes en monopatín!
		var colRider = new AnimatableBody3D { Name = "ColRiderScooter", CollisionLayer = 4, CollisionMask = 0, SyncToPhysics = false };
		colRider.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.90f, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.34f, Height = 1.72f }
		});
		raiz.AddChild(colRider);

		// Monopatín compacto
		var moto = new Node3D { Name = "ScooterVisual" };
		raiz.AddChild(moto);
		moto.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(0, 0.14f, 0.04f), Scale = new Vector3(0.22f, 0.055f, 0.84f), MaterialOverride = matChasis, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		moto.AddChild(new MeshInstance3D { Mesh = cyl, Position = new Vector3(0, 0.60f, -0.355f), RotationDegrees = new Vector3(8, 0, 0), Scale = new Vector3(0.05f, 0.94f, 0.05f), MaterialOverride = matChasis, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		moto.AddChild(new MeshInstance3D { Mesh = cyl, Position = new Vector3(0, 1.08f, -0.29f), RotationDegrees = new Vector3(0, 0, 90), Scale = new Vector3(0.036f, 0.52f, 0.036f), MaterialOverride = matChasis, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });

		var faro = new MeshInstance3D { Mesh = box, Position = new Vector3(0, 1.03f, -0.35f), Scale = new Vector3(0.085f, 0.05f, 0.04f), MaterialOverride = matFaroOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc };
		moto.AddChild(faro);
		var neon = new MeshInstance3D { Mesh = box, Position = new Vector3(0, 0.11f, 0.04f), Scale = new Vector3(0.24f, 0.018f, 0.68f), MaterialOverride = matNeonOff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc };
		moto.AddChild(neon);

		// Humano urbano de pie sobre el deck
		var hum = new Node3D { Name = "RiderHumano", Position = new Vector3(0, 0.17f, 0.06f) };
		raiz.AddChild(hum);
		var matCamisa = new StandardMaterial3D { AlbedoColor = colCamisa, Roughness = 0.78f };
		var matPant = new StandardMaterial3D { AlbedoColor = colPant, Roughness = 0.85f };
		var matPiel = new StandardMaterial3D { AlbedoColor = colPiel, Roughness = 0.72f };

		// Piernas escalonadas sobre la tabla
		hum.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(-0.07f, 0.42f, -0.07f), Scale = new Vector3(0.14f, 0.82f, 0.15f), MaterialOverride = matPant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		hum.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3( 0.07f, 0.42f,  0.10f), Scale = new Vector3(0.14f, 0.82f, 0.15f), MaterialOverride = matPant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		// Torso y cabeza
		hum.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(0, 1.05f, 0.0f), RotationDegrees = new Vector3(10, 0, 0), Scale = new Vector3(0.36f, 0.52f, 0.22f), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		hum.AddChild(new MeshInstance3D { Mesh = sph, Position = new Vector3(0, 1.46f, -0.04f), Scale = new Vector3(0.24f, 0.26f, 0.24f), MaterialOverride = matPiel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });

		// Brazos articulados (agarrando el manubrio normalmente, ¡y arriba cuando se espantan!)
		var brazoI = new Node3D { Position = new Vector3(-0.22f, 1.24f, -0.02f), RotationDegrees = new Vector3(48, 0, 0) };
		brazoI.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(0, -0.24f, 0), Scale = new Vector3(0.10f, 0.48f, 0.10f), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		hum.AddChild(brazoI);

		var brazoD = new Node3D { Position = new Vector3( 0.22f, 1.24f, -0.02f), RotationDegrees = new Vector3(48, 0, 0) };
		brazoD.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(0, -0.24f, 0), Scale = new Vector3(0.10f, 0.48f, 0.10f), MaterialOverride = matCamisa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visNpc });
		hum.AddChild(brazoD);

		return new RiderNpc
		{
			Raiz = raiz,
			ColBody = colRider,
			CuerpoMoto = moto,
			CuerpoHumano = hum,
			BrazoIzq = brazoI,
			BrazoDer = brazoD,
			FaroMesh = faro,
			NeonMesh = neon,
			MatFaroOn = matFaroOn,
			MatFaroOff = matFaroOff,
			MatNeonOn = matNeonOn,
			MatNeonOff = matNeonOff,
			Pos = posIni,
			OffsetCarril = (slot - 1) * 1.45f,
			OffsetProgreso = slot * 2.2f,
			FactorVelPersonal = 0.90f + (float)rng.NextDouble() * 0.22f,
			ColorNeon = colNeon,
			GrupoIdx = grupoIdx,
			VisibleActivo = true
		};
	}

	private int _tickMovilLod = 0;

	public override void _PhysicsProcess(double delta)
	{
		if (_mundo == null || _grupos.Count == 0 || _rutasCalles.Count == 0) return;
		float dt = (float)delta;
		if (_esMovil)
		{
			_tickMovilLod++;
			if ((_tickMovilLod & 1) == 1) return;
			dt *= 2.0f;
		}
		_acumTiempo += dt;
		if (_cooldownAlertaSusto > 0.0f) _cooldownAlertaSusto -= dt;

		float oscuridad = _mundo.Clima?.FactorOscuridad ?? 0.0f;
		bool esTardeONoche = oscuridad >= 0.28f;
		bool lucesOn = _mundo.Clima?.LucesAutomaticasActivas ?? false;

		// Actualizar estado de cada grupo (carreras nocturnas, paseos o pausas en esquina)
		foreach (var grp in _grupos)
		{
			grp.TimerEstado -= dt;
			if (grp.TimerEstado <= 0.0f)
			{
				float roll = GD.Randf();
				if (esTardeONoche)
				{
					// De noche les encanta hacer carreras en grupo (55%) o pasear (30%) o reunirse (15%)
					grp.Estado = roll < 0.55f ? EstadoGrupo.Carrera : (roll < 0.85f ? EstadoGrupo.Paseo : EstadoGrupo.Esquina);
				}
				else
				{
					grp.Estado = roll < 0.20f ? EstadoGrupo.Carrera : (roll < 0.78f ? EstadoGrupo.Paseo : EstadoGrupo.Esquina);
				}
				grp.TimerEstado = grp.Estado == EstadoGrupo.Esquina ? (float)GD.RandRange(7.0, 14.0) : (float)GD.RandRange(16.0, 32.0);
				grp.VelObjetivo = grp.Estado switch
				{
					EstadoGrupo.Carrera => (float)GD.RandRange(11.5, 14.8),
					EstadoGrupo.Esquina => 0.0f,
					_ => (float)GD.RandRange(5.8, 7.8)
				};
			}

			var ruta = _rutasCalles[grp.IndiceCalle];
			Vector3 target = ruta[grp.PuntoIdx];
			Vector3 diff = target - grp.PosLider;
			diff.Y = 0.0f;
			float dist = diff.Length();
			if (dist < 4.0f)
			{
				grp.PuntoIdx += grp.Sentido;
				if (grp.PuntoIdx >= ruta.Length || grp.PuntoIdx < 0)
				{
					// Cambiar de calle o dar la vuelta suavemente
					if (GD.Randf() < 0.35f)
					{
						grp.IndiceCalle = (int)(GD.Randi() % (uint)_rutasCalles.Count);
						ruta = _rutasCalles[grp.IndiceCalle];
						grp.PuntoIdx = 0;
						grp.Sentido = 1;
						grp.PosLider = ruta[0];
					}
					else
					{
						grp.Sentido = -grp.Sentido;
						grp.PuntoIdx = Mathf.Clamp(grp.PuntoIdx + grp.Sentido * 2, 0, ruta.Length - 1);
					}
				}
			}
			else if (grp.VelObjetivo > 0.1f)
			{
				grp.PosLider += (diff / dist) * grp.VelObjetivo * dt;
			}
			grp.PosLider.Y = _mundo.ObtenerAlturaSuelo(grp.PosLider.X, grp.PosLider.Z);
		}

		// Datos de amenaza del jugador (moto, tanque, monopatín o corriendo rápido)
		bool evaluarAmenaza = _jugador != null && GodotObject.IsInstanceValid(_jugador) && !_jugador.EstaMuerto && !_jugador.EnModoDron;
		Vector3 posAmenaza = Vector3.Zero;
		Vector3 velAmenaza = Vector3.Zero;
		float speedAmenaza = 0.0f;
		if (evaluarAmenaza)
		{
			if (_jugador.EnTanque && _jugador.TanqueActual != null)
			{
				posAmenaza = _jugador.TanqueActual.GlobalPosition;
				velAmenaza = _jugador.TanqueActual.Velocity;
			}
			else if (_jugador.EnMoto && _jugador.MotoActual != null)
			{
				posAmenaza = _jugador.MotoActual.GlobalPosition;
				velAmenaza = _jugador.MotoActual.Velocity;
			}
			else
			{
				posAmenaza = _jugador.GlobalPosition;
				velAmenaza = _jugador.Velocity;
			}
			velAmenaza.Y = 0.0f;
			speedAmenaza = velAmenaza.Length();
		}

		Vector3 posRefJugador = evaluarAmenaza ? posAmenaza : Vector3.Zero;
		bool cambioLuces = lucesOn != _ultEstadoLuces;
		_ultEstadoLuces = lucesOn;

		foreach (var r in _riders)
		{
			var grp = _grupos[r.GrupoIdx];
			bool activoPorHora = !grp.SoloNocturno || esTardeONoche;
			if (!activoPorHora)
			{
				if (r.VisibleActivo)
				{
					r.VisibleActivo = false;
					r.Raiz.Visible = false;
					if (r.ColBody != null) r.ColBody.CollisionLayer = 0;
				}
				continue;
			}

			// Ocultar riders muy lejanos (> 175m en móvil, > 260m en PC) manteniendo su grupo en movimiento ligero
			float distJ = evaluarAmenaza ? r.Pos.DistanceTo(posRefJugador) : 0.0f;
			bool visDist = !evaluarAmenaza || distJ < (_esMovil ? 175.0f : 265.0f);
			bool cambioVis = r.VisibleActivo != visDist;
			if (cambioVis)
			{
				r.VisibleActivo = visDist;
				r.Raiz.Visible = visDist;
				if (r.ColBody != null) r.ColBody.CollisionLayer = visDist ? 4u : 0u;
			}

			if (r.VisibleActivo && (cambioLuces || cambioVis))
			{
				if (r.FaroMesh != null) r.FaroMesh.MaterialOverride = lucesOn ? r.MatFaroOn : r.MatFaroOff;
				if (r.NeonMesh != null) r.NeonMesh.MaterialOverride = lucesOn ? r.MatNeonOn : r.MatNeonOff;
			}

			// 1. Detectar amenaza de jugador pasando a toda velocidad encima de ellos -> ¡SUSTO NATURAL!
			if (evaluarAmenaza && r.VisibleActivo && speedAmenaza >= 7.8f && distJ < 21.0f && r.TimerEspanto <= 0.25f)
			{
				Vector3 haciaRider = r.Pos - posAmenaza;
				haciaRider.Y = 0.0f;
				float d = Mathf.Max(0.1f, haciaRider.Length());
				Vector3 dirAm = velAmenaza / speedAmenaza;
				float dotAcercando = (haciaRider / d).Dot(dirAm);

				if (dotAcercando > 0.42f || d < 5.2f)
				{
					// Escapar perpendicularmente hacia la acera más cercana alejándose de la trayectoria del vehículo
					Vector3 lat = new Vector3(-dirAm.Z, 0.0f, dirAm.X);
					float lado = (haciaRider.Dot(lat) >= 0.0f) ? 1.0f : -1.0f;
					r.DirHuida = (lat * lado * 0.85f + dirAm * 0.35f).Normalized();
					r.TimerEspanto = (float)GD.RandRange(3.2, 5.2);

					// El monopatín es exclusivo de NPCs: si el vehículo les pasa raspando, esquivan y aceleran asustados hacia la acera
					if (d < 5.8f && speedAmenaza >= 13.5f)
					{
						r.TimerEspanto = Mathf.Max(r.TimerEspanto, 5.2f);
					}

					if (_cooldownAlertaSusto <= 0.0f && d < 16.0f)
					{
						_cooldownAlertaSusto = 4.2f;
						string grito = GritosSusto[(int)(GD.Randi() % (uint)GritosSusto.Length)];
						_combate?.MostrarAlerta(grito, 2.0f);
					}
				}
			}

			// 2. Movimiento del rider (huyendo espantado vs en grupo)
			if (r.TimerEspanto > 0.0f)
			{
				r.TimerEspanto -= dt;
				float velHuida = r.AbandonoMonopatin ? 7.6f : 11.2f;
				r.Pos += r.DirHuida * velHuida * dt;
				r.Yaw = Mathf.LerpAngle(r.Yaw, Mathf.Atan2(-r.DirHuida.X, -r.DirHuida.Z), dt * 11.0f);

				// Brazos arriba agitándose de pánico / esquive brusco
				float agite = Mathf.Sin(_acumTiempo * 18.0f + r.GrupoIdx) * 22.0f;
				if (r.BrazoIzq != null) r.BrazoIzq.RotationDegrees = new Vector3(-145.0f + agite, 0, -24.0f);
				if (r.BrazoDer != null) r.BrazoDer.RotationDegrees = new Vector3(-145.0f - agite, 0,  24.0f);
				if (r.CuerpoMoto != null && !r.AbandonoMonopatin)
				{
					r.CuerpoMoto.RotationDegrees = new Vector3(0, 0, Mathf.Sin(_acumTiempo * 14.0f) * 16.0f);
				}
			}
			else
			{
				if (r.AbandonoMonopatin)
				{
					r.TimerReagrupar -= dt;
					if (r.TimerReagrupar <= 0.0f)
					{
						r.AbandonoMonopatin = false;
						if (r.CuerpoMoto != null) r.CuerpoMoto.Visible = true;
					}
				}

				var ruta = _rutasCalles[grp.IndiceCalle];
				Vector3 pNext = ruta[grp.PuntoIdx];
				Vector3 dirRuta = pNext - grp.PosLider;
				dirRuta.Y = 0.0f;
				if (dirRuta.LengthSquared() < 0.01f) dirRuta = Vector3.Forward;
				else dirRuta = dirRuta.Normalized();
				Vector3 derRuta = new Vector3(-dirRuta.Z, 0.0f, dirRuta.X);

				float oscAdelanto = grp.Estado == EstadoGrupo.Carrera
					? Mathf.Sin(_acumTiempo * 1.4f + r.OffsetProgreso) * 3.5f
					: 0.0f;
				Vector3 objPos = grp.PosLider - dirRuta * (r.OffsetProgreso + oscAdelanto) + derRuta * r.OffsetCarril;
				Vector3 toObj = objPos - r.Pos;
				toObj.Y = 0.0f;
				float dObj = toObj.Length();

				if (dObj > 35.0f)
				{
					// Reagruparse si se quedó muy atrás tras huir
					r.Pos = objPos;
				}
				else if (dObj > 0.35f)
				{
					float vDes = Mathf.Max(grp.VelObjetivo * r.FactorVelPersonal, dObj > 4.0f ? 10.5f : 2.5f);
					r.VelActual = Mathf.MoveToward(r.VelActual, vDes, 12.0f * dt);
					Vector3 dMove = toObj / dObj;
					r.Pos += dMove * Mathf.Min(dObj, r.VelActual * dt);
					r.Yaw = Mathf.LerpAngle(r.Yaw, Mathf.Atan2(-dMove.X, -dMove.Z), dt * 8.0f);
				}
				else
				{
					r.VelActual = Mathf.MoveToward(r.VelActual, 0.0f, 10.0f * dt);
				}

				// Postura normal manos en el manubrio + balanceo suave al acelerar
				if (r.BrazoIzq != null) r.BrazoIzq.RotationDegrees = new Vector3(48.0f, 0, 0);
				if (r.BrazoDer != null) r.BrazoDer.RotationDegrees = new Vector3(48.0f, 0, 0);
				if (r.CuerpoMoto != null)
				{
					float lean = Mathf.Sin(_acumTiempo * 3.5f + r.OffsetProgreso) * (grp.Estado == EstadoGrupo.Carrera ? 7.0f : 3.0f);
					r.CuerpoMoto.RotationDegrees = new Vector3(0, 0, lean);
				}
			}

			// Esquivar grietas/cráteres abiertos para no flotar sobre el vacío!
			if (_mundo.EstaDentroDeAberturaSuelo(r.Pos.X, r.Pos.Z, 1.5f))
			{
				r.Pos += new Vector3(Mathf.Cos(r.Yaw + 1.57f), 0.0f, -Mathf.Sin(r.Yaw + 1.57f)) * (10.5f * dt);
				r.TimerEspanto = Mathf.Max(r.TimerEspanto, 1.8f);
			}
			r.Pos.Y = _mundo.ObtenerAlturaSuelo(r.Pos.X, r.Pos.Z) + 0.02f;
			if (r.VisibleActivo)
			{
				r.Raiz.Position = r.Pos;
				r.Raiz.Rotation = new Vector3(0.0f, r.Yaw, 0.0f);
			}
		}
	}
}

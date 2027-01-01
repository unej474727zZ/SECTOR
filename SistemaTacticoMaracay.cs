using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema Táctico de La Coromoto:
/// 1) Pulso de Sonar Táctico con "Rayos X" a través de muros ([X] PC / SONAR Android):
///    onda expansiva radial 3D + detección progresiva + siluetas a través de paredes + pings 3D espaciales.
/// 2) POIs reales del barrio con jugabilidad real:
///    - Estaciones Médicas / Enfermerías (Policlínica Coromoto, Enfermería FETRARAGUA, Enfermería Sur UPTA)
///    - Taller de Rines y Cauchos (Clínica del Rin — reparación de motos, cauchos, rines y enfriamiento)
///    - Puntos de Suministro / Loot (Panadería, Licorería 88, Ali Fung, Bomba de Gasolina, Casa #70)
///    - Antenas Súper Radar capturables (Iglesia Ntra. Sra. de Coromoto, FETRARAGUA)
/// 3) Cajas de suministro lanzadas en paracaídas desde el Modo General.
/// </summary>
public partial class SistemaTacticoMaracay : Node3D
{
	public enum TipoPoi
	{
		Medico,
		Suministro,
		AntenaSuperRadar,
		TallerMecanico,
		CompraAutos,
		ConcursoCorte
	}

	public sealed class PoiEstado
	{
		public string Nombre;
		public string NombreCorto;
		public TipoPoi Tipo;
		public Vector3 Posicion;
		public float Radio;
		public float Cooldown;
		public float CooldownMax;
		public float ProgresoCaptura; // 0..1 para Antena Súper Radar
		public MeshInstance3D AnilloMesh;
		public Node3D BalizaVisual;
	}

	private sealed class CajaParacaidas
	{
		public Node3D Nodo;
		public MeshInstance3D Paracaidas;
		public Vector3 DestinoSuelo;
		public bool Aterrizada;
		public float Edad;
	}

	private Mundo _mundo;
	private Jugador _jugador;
	private GestorCombate _combate;
	private GestorDestruccion _gestor;

	// Pulso de Sonar 3D
	public float CooldownSonar { get; private set; } = 0.0f;
	public bool SonarListo => CooldownSonar <= 0.01f;
	public bool PulsoActivo { get; private set; } = false;
	public bool EsSuperRadarActivo { get; private set; } = false;
	public Vector3 OrigenOndaActual { get; private set; }
	public float RadioOndaActual { get; private set; } = 0.0f;
	public float RadioOndaMax { get; private set; } = 135.0f;
	public float TiempoEcoTanqueHostil { get; private set; } = 0.0f;

	private MeshInstance3D _nodoOnda;
	private ShaderMaterial _matOnda;
	private float _progresoOnda = 0.0f;
	private float _duracionOnda = 2.4f;
	private float _duracionEcoObjetivo = 8.5f;
	private readonly HashSet<ulong> _idsMarcadosEnPulso = new();
	private int _pings3dEmitidosEnPulso = 0;
	private int _detectadosEnPulso = 0;
	private int _snipersEnPulso = 0;

	// POIs reales interactivos + Cajas aéreas
	private readonly List<PoiEstado> _pois = new();
	private readonly List<CajaParacaidas> _cajasAereas = new();
	private float _acumAnim = 0.0f;
	private float _cooldownAlertaCaptura = 0.0f;

	// Concurso en Mundo Abierto: MAESTRO DEL CORTE AÉREO ($)
	public bool ConcursoCorteActivo { get; private set; } = false;
	public float TiempoConcursoRestante { get; private set; } = 0.0f;
	public int CortesConcurso { get; private set; } = 0;
	public int RachaConcurso { get; private set; } = 0;
	public int RachaMaxConcurso { get; private set; } = 0;
	private Vector3 _posArenaConcurso = Vector3.Zero;
	private float _timerNuevaPilaConcurso = 0.0f;
	private int _pilasGeneradasConcurso = 0;

	public IReadOnlyList<PoiEstado> ObtenerPois() => _pois;

	public void Inicializar(Mundo mundo, Jugador jugador, GestorCombate combate, GestorDestruccion gestor)
	{
		_mundo = mundo;
		_jugador = jugador;
		_combate = combate;
		_gestor = gestor;
		Name = "SistemaTactico_Maracay";

		ConstruirOndaSonar();
		ConstruirPoisDeBarrio();
	}

	private void ConstruirOndaSonar()
	{
		var shader = ResourceLoader.Load<Shader>("res://shaders/sonar_pulso.gdshader");
		if (shader == null)
		{
			TelemetriaLive.Warn("SONAR", "No se encontró res://shaders/sonar_pulso.gdshader");
			return;
		}
		_matOnda = new ShaderMaterial { Shader = shader };
		_matOnda.SetShaderParameter("progreso", 0.0f);
		_matOnda.SetShaderParameter("radio_max", 135.0f);

		_nodoOnda = new MeshInstance3D
		{
			Name = "OndaSonar_1DrawCall",
			Mesh = new PlaneMesh { Size = new Vector2(280.0f, 280.0f), SubdivideWidth = 1, SubdivideDepth = 1 },
			MaterialOverride = _matOnda,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_nodoOnda);
	}

	/// <summary>
	/// Dispara el Pulso de Sonar Táctico centrado en <paramref name="origen"/>.
	/// </summary>
	public bool ActivarPulsoSonar(Vector3 origen, bool esSuperRadar = false)
	{
		if (!esSuperRadar && CooldownSonar > 0.01f)
		{
			_combate?.MostrarAlerta($"SONAR RECARGANDO ({CooldownSonar:F1} s)", 1.2f);
			return false;
		}

		EsSuperRadarActivo = esSuperRadar;
		PulsoActivo = true;
		_progresoOnda = 0.0f;
		RadioOndaMax = esSuperRadar ? 420.0f : 135.0f;
		_duracionOnda = esSuperRadar ? 3.4f : 2.35f;
		_duracionEcoObjetivo = esSuperRadar ? 30.0f : 8.5f;
		RadioOndaActual = 1.0f;
		_idsMarcadosEnPulso.Clear();
		_pings3dEmitidosEnPulso = 0;
		_detectadosEnPulso = 0;
		_snipersEnPulso = 0;

		float sueloY = _mundo != null ? _mundo.ObtenerAlturaSuelo(origen.X, origen.Z) : origen.Y;
		OrigenOndaActual = new Vector3(origen.X, sueloY + 0.42f, origen.Z);

		if (!esSuperRadar)
		{
			CooldownSonar = (_jugador != null && _jugador.ModoSandbox) ? 2.5f : 7.5f;
		}

		if (_nodoOnda != null && _matOnda != null)
		{
			float diam = RadioOndaMax * 2.08f;
			if (_nodoOnda.Mesh is PlaneMesh pm) pm.Size = new Vector2(diam, diam);
			_nodoOnda.GlobalPosition = OrigenOndaActual;
			_matOnda.SetShaderParameter("radio_max", RadioOndaMax);
			_matOnda.SetShaderParameter("progreso", 0.0f);
			_matOnda.SetShaderParameter("color_onda", esSuperRadar
				? new Color(0.58f, 0.36f, 1.0f, 1.0f)
				: new Color(0.18f, 0.88f, 1.0f, 1.0f));
			_nodoOnda.Visible = true;
		}

		_gestor?.Audio?.ReproducirSonarPulso(esSuperRadar);
		if (!esSuperRadar)
		{
			_combate?.MostrarAlerta("PULSO DE SONAR ACTIVADO — Escaneando amenazas a través de muros...", 2.2f);
		}
		return true;
	}

	public void ResetearCooldownSonar()
	{
		CooldownSonar = 0.0f;
	}

	private void ConstruirPoisDeBarrio()
	{
		_pois.Clear();
		var landmarks = _mundo?.ObtenerLandmarks();
		if (landmarks == null) return;

		var matMed = CrearMatPoi(new Color(0.16f, 0.96f, 0.46f, 0.82f));
		var matSum = CrearMatPoi(new Color(1.0f, 0.80f, 0.18f, 0.84f));
		var matRad = CrearMatPoi(new Color(0.56f, 0.36f, 1.0f, 0.86f));
		var matTaller = CrearMatPoi(new Color(0.18f, 0.82f, 1.0f, 0.86f));
		var meshAnillo = new TorusMesh { InnerRadius = 2.65f, OuterRadius = 3.05f, Rings = 20, RingSegments = 6 };
		var meshAnilloGrande = new TorusMesh { InnerRadius = 4.2f, OuterRadius = 4.65f, Rings = 24, RingSegments = 6 };
		var meshCaja = new BoxMesh { Size = Vector3.One };

		foreach (var lm in landmarks)
		{
			string n = (lm.Nombre ?? "").ToLowerInvariant();
			TipoPoi? tipo = null;
			string corto = lm.Nombre;
			float radio = 4.2f;
			float cd = 35.0f;

			if (n.Contains("rin"))
			{
				// Clínica del Rin en Maracay es taller de rines, cauchos y mecánica ligera de vehículos (NO hospital)
				tipo = TipoPoi.TallerMecanico;
				corto = "Clínica del Rin (Rines/Cauchos)";
				radio = 6.2f;
				cd = 12.0f;
			}
			else if (n.Contains("policl") || n.Contains("clínica") || n.Contains("clinica"))
			{
				tipo = TipoPoi.Medico;
				corto = "Policlínica (Enfermería)";
				radio = 5.0f;
				cd = 10.0f;
			}
			else if (n.Contains("iglesia") || n.Contains("fetraragua"))
			{
				tipo = TipoPoi.AntenaSuperRadar;
				corto = n.Contains("iglesia") ? "Antena Iglesia Coromoto" : "Antena FETRARAGUA";
				radio = 5.8f;
				cd = 55.0f;
			}
			else if (n.Contains("panadería (al lado)") || n.Contains("licorería 88") || n.Contains("ali fung") || n.Contains("bomba de gasolina") || n.Contains("casa #70"))
			{
				tipo = TipoPoi.Suministro;
				if (n.Contains("casa #70")) corto = "Base Casa #70 (Suministros)";
				else if (n.Contains("panader")) corto = "Panadería (Loot)";
				else if (n.Contains("licorer")) corto = "Licorería 88 (Loot)";
				else if (n.Contains("ali fung")) corto = "Ali Fung (Loot)";
				else corto = "Bomba Gasolina (Loot)";
				radio = 4.2f;
				cd = 38.0f;
			}

			if (!tipo.HasValue) continue;

			// Colocar el punto interactivo en la acera/calle libre justo frente al landmark (nunca enterrado en edificios)
			Vector3 posLibre = _mundo.BuscarPuntoCalleDespejado(lm.Posicion, 2.0f, 24.0f, 1.5f)
				?? new Vector3(lm.Posicion.X, _mundo.ObtenerAlturaSuelo(lm.Posicion.X, lm.Posicion.Z) + 0.15f, lm.Posicion.Z);
			float ySuelo = _mundo.ObtenerAlturaSuelo(posLibre.X, posLibre.Z);
			posLibre = new Vector3(posLibre.X, ySuelo + 0.16f, posLibre.Z);

			Material mat = tipo.Value switch
			{
				TipoPoi.Medico => matMed,
				TipoPoi.AntenaSuperRadar => matRad,
				TipoPoi.TallerMecanico => matTaller,
				_ => matSum
			};

			bool esMovilPoi = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
			float visPoi = esMovilPoi ? 145.0f : 0.0f;
			var anillo = new MeshInstance3D
			{
				Name = $"POI_Anillo_{_pois.Count}",
				Mesh = (tipo.Value == TipoPoi.AntenaSuperRadar || tipo.Value == TipoPoi.TallerMecanico) ? meshAnilloGrande : meshAnillo,
				Position = posLibre + Vector3.Up * 0.12f,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visPoi
			};
			AddChild(anillo);

			var baliza = new Node3D { Name = $"POI_Baliza_{_pois.Count}", Position = posLibre + Vector3.Up * 1.35f };
			if (tipo.Value == TipoPoi.Medico)
			{
				// Cruz médica 3D giratoria
				baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.95f, 0.28f, 0.24f), MaterialOverride = matMed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
				baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.28f, 0.95f, 0.24f), MaterialOverride = matMed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
			}
			else if (tipo.Value == TipoPoi.TallerMecanico)
			{
				// Rin / rueda 3D giratoria (Clínica del Rin: cambio de cauchos, enderezado de rines y mecánica menor)
				var rinTorus = new TorusMesh { InnerRadius = 0.34f, OuterRadius = 0.56f, Rings = 14, RingSegments = 8 };
				baliza.AddChild(new MeshInstance3D { Mesh = rinTorus, RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f), MaterialOverride = matTaller, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
				baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.76f, 0.12f, 0.12f), MaterialOverride = matTaller, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
				baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.12f, 0.76f, 0.12f), MaterialOverride = matTaller, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
			}
			else if (tipo.Value == TipoPoi.AntenaSuperRadar)
			{
				// Antena holográfica de Súper Radar (mástil + anillo superior)
				baliza.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.22f, Height = 5.4f, RadialSegments = 8 }, Position = new Vector3(0, 1.5f, 0), MaterialOverride = matRad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
				baliza.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.42f, Height = 0.84f, RadialSegments = 8, Rings = 5 }, Position = new Vector3(0, 4.35f, 0), MaterialOverride = matRad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
			}
			else
			{
				// Caja táctica de suministros de barrio
				baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.85f, 0.55f, 0.65f), MaterialOverride = matSum, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
			}
			AddChild(baliza);

			_pois.Add(new PoiEstado
			{
				Nombre = lm.Nombre,
				NombreCorto = corto,
				Tipo = tipo.Value,
				Posicion = posLibre,
				Radio = radio,
				Cooldown = 0.0f,
				CooldownMax = cd,
				AnilloMesh = anillo,
				BalizaVisual = baliza
			});
		}

		// Añadir 2 puestos de Enfermería de barrio adicionales (Norte/FETRARAGUA y Sur/UPTA) para cobertura médica real
		AgregarEnfermeriaBarrio("Enfermería FETRARAGUA · C. Aragua", "Enfermería FETRARAGUA", BuscarPosLandmarkO("fetraragua", new Vector3(-22.0f, 0.0f, -18.0f)), matMed, meshAnillo, meshCaja);
		AgregarEnfermeriaBarrio("Enfermería Sur · UPTA Av. 102", "Enfermería Sur UPTA", BuscarPosLandmarkO("upta", new Vector3(45.0f, 0.0f, 145.0f)), matMed, meshAnillo, meshCaja);

		// Taller Clandestino / Compra de Autos Robados ($): 1 POR CADA SECTOR URBANO (Residencias Coromoto, La Coromoto, El Tiuna, Estadios/Mercado Libre)
		AgregarTallerCompraAutos("Taller Clandestino · Residencias Coromoto ($)", "Taller Res. Coromoto ($)", BuscarPosLandmarkO("ali fung", new Vector3(-48.0f, 0.0f, 64.0f)), meshAnilloGrande, meshCaja);
		AgregarTallerCompraAutos("Taller Clandestino · La Coromoto ($)", "Taller La Coromoto ($)", new Vector3(-410.0f, 0.0f, 62.0f), meshAnilloGrande, meshCaja);
		AgregarTallerCompraAutos("Taller Clandestino · Sector El Tiuna ($)", "Taller El Tiuna ($)", BuscarPosLandmarkO("tiuna", new Vector3(395.0f, 0.0f, 352.0f)), meshAnilloGrande, meshCaja);
		AgregarTallerCompraAutos("Taller Clandestino · Estadios / Mercado Libre ($)", "Taller Estadios ($)", BuscarPosLandmarkO("campo el", new Vector3(880.0f, 0.0f, 18.0f)), meshAnilloGrande, meshCaja);

		// Arena permanente en Residencias Coromoto: CONCURSO MAESTRO DEL CORTE AÉREO ($)
		AgregarArenaConcursoCorte("Arena · Concurso Corte Aéreo ($)", "✂ Concurso Corte ($)", BuscarPosLandmarkO("iglesia", new Vector3(-68.0f, 0.0f, 32.0f)), meshAnilloGrande, meshCaja);

		TelemetriaLive.Info("POIS", $"POIs tácticos interactivos de barrio activos: {_pois.Count}");
	}

	private void AgregarArenaConcursoCorte(string nombre, string corto, Vector3 posRef, TorusMesh meshAnilloGrande, BoxMesh meshCaja)
	{
		if (_mundo == null) return;
		Vector3 posLibre = _mundo.BuscarPuntoCalleDespejado(posRef + new Vector3(18.0f, 0.0f, 22.0f), 4.0f, 44.0f, 2.2f)
			?? new Vector3(posRef.X, _mundo.ObtenerAlturaSuelo(posRef.X, posRef.Z) + 0.15f, posRef.Z);
		float ySuelo = _mundo.ObtenerAlturaSuelo(posLibre.X, posLibre.Z);
		posLibre = new Vector3(posLibre.X, ySuelo + 0.16f, posLibre.Z);
		_posArenaConcurso = posLibre;

		var matCian = CrearMatPoi(new Color(0.20f, 0.96f, 1.0f, 0.92f));
		var matOro = CrearMatPoi(new Color(1.0f, 0.86f, 0.18f, 0.94f));
		bool esMovilPoi = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		float visPoi = esMovilPoi ? 175.0f : 0.0f;

		var anillo = new MeshInstance3D
		{
			Name = $"POI_Anillo_ConcursoCorte_{_pois.Count}",
			Mesh = meshAnilloGrande,
			Position = posLibre + Vector3.Up * 0.12f,
			MaterialOverride = matCian,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visPoi
		};
		AddChild(anillo);

		// Dos espadas cruzadas luminosas 3D sobre la arena
		var baliza = new Node3D { Name = $"POI_Baliza_ConcursoCorte_{_pois.Count}", Position = posLibre + Vector3.Up * 1.55f };
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.12f, 1.35f, 0.10f), RotationDegrees = new Vector3(0, 0, 38.0f), MaterialOverride = matCian, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.12f, 1.35f, 0.10f), RotationDegrees = new Vector3(0, 0, -38.0f), MaterialOverride = matOro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		AddChild(baliza);

		_pois.Add(new PoiEstado
		{
			Nombre = nombre,
			NombreCorto = corto,
			Tipo = TipoPoi.ConcursoCorte,
			Posicion = posLibre,
			Radio = 6.2f,
			Cooldown = 0.0f,
			CooldownMax = 3.0f,
			AnilloMesh = anillo,
			BalizaVisual = baliza
		});
	}

	public Vector3 PosicionArenaConcurso => _posArenaConcurso;

	public void IniciarConcursoCorteAereo(Vector3? centroOverride = null)
	{
		if (_jugador == null || _gestor == null) return;
		Vector3 centro = centroOverride ?? _posArenaConcurso;
		if (centro.LengthSquared() < 0.01f) centro = _jugador.GlobalPosition + (-_jugador.GlobalTransform.Basis.Z * 3.0f);
		float yS = _mundo != null ? _mundo.ObtenerAlturaSuelo(centro.X, centro.Z) : centro.Y;
		_posArenaConcurso = new Vector3(centro.X, yS, centro.Z);

		ConcursoCorteActivo = true;
		TiempoConcursoRestante = 45.0f;
		CortesConcurso = 0;
		RachaConcurso = 0;
		RachaMaxConcurso = 0;
		_pilasGeneradasConcurso = 1;
		_timerNuevaPilaConcurso = 5.0f;

		// Spawnear pila inicial de troncos/tablas apiladas listas para lanzar al aire con Patada Baja [H] o primer golpe!
		Vector3 dirFront = -_jugador.GlobalTransform.Basis.Z;
		dirFront.Y = 0.0f;
		dirFront = dirFront.LengthSquared() > 0.01f ? dirFront.Normalized() : Vector3.Forward;
		Vector3 posPila = _jugador.GlobalPosition + dirFront * 2.5f;
		if (_mundo != null) posPila.Y = _mundo.ObtenerAlturaSuelo(posPila.X, posPila.Z);
		_gestor.SpawnPilaMaderaConcurso(posPila, 6);
		_gestor.Audio?.ReproducirOleada();
		_combate?.MostrarAlerta("✂ ¡CONCURSO CORTE AÉREO (45s)! Patada Baja [H] lanza la madera al aire · Corta con Katana [,] · [U] Combo Slow-Mo al 100%", 4.6f);
	}

	public void NotificarCorteAereoEnConcurso(bool fueParticion)
	{
		if (!ConcursoCorteActivo) return;
		CortesConcurso++;
		RachaConcurso++;
		if (RachaConcurso > RachaMaxConcurso) RachaMaxConcurso = RachaConcurso;
		// Acelerar la siguiente pila cuando ya diste varios cortes
		if (CortesConcurso % 5 == 0 && _timerNuevaPilaConcurso > 1.4f)
		{
			_timerNuevaPilaConcurso = 1.4f;
		}
	}

	private void ActualizarConcursoCorte(float dt)
	{
		if (!ConcursoCorteActivo) return;
		if (_jugador == null || _jugador.EstaMuerto || SistemaMisiones.EnModoMision)
		{
			ConcursoCorteActivo = false;
			return;
		}

		TiempoConcursoRestante -= dt;
		_timerNuevaPilaConcurso -= dt;

		if (_timerNuevaPilaConcurso <= 0.0f && TiempoConcursoRestante > 2.0f)
		{
			_timerNuevaPilaConcurso = 5.2f;
			_pilasGeneradasConcurso++;
			float ang = (float)GD.RandRange(-0.55, 0.55);
			Vector3 fwd = -_jugador.GlobalTransform.Basis.Z;
			fwd.Y = 0.0f;
			fwd = fwd.LengthSquared() > 0.01f ? fwd.Normalized().Rotated(Vector3.Up, ang) : Vector3.Forward;
			Vector3 posPila = _jugador.GlobalPosition + fwd * 2.75f;
			if (posPila.DistanceTo(_posArenaConcurso) > 16.0f)
			{
				posPila = _posArenaConcurso + new Vector3((float)GD.RandRange(-2.5, 2.5), 0.0f, (float)GD.RandRange(-2.5, 2.5));
			}
			if (_mundo != null) posPila.Y = _mundo.ObtenerAlturaSuelo(posPila.X, posPila.Z);
			_gestor?.SpawnPilaMaderaConcurso(posPila, 6);
			_combate?.MostrarAlerta($"🪵 PILA #{_pilasGeneradasConcurso} LISTA · ¡Patada Baja [H] para lanzar al aire y cortar! ({TiempoConcursoRestante:F0}s)", 2.0f);
		}

		if (TiempoConcursoRestante <= 0.0f)
		{
			ConcursoCorteActivo = false;
			string rango = CortesConcurso >= 18 ? "S" : (CortesConcurso >= 12 ? "A" : (CortesConcurso >= 6 ? "B" : "C"));
			int premioUsd = rango switch { "S" => 1100, "A" => 750, "B" => 450, _ => 200 } + CortesConcurso * 10;
			Sector5SaveManager.GanarDolares(premioUsd, guardar: true);
			_gestor?.Audio?.ReproducirPickup();
			_combate?.MostrarAlerta($"🏆 FIN CONCURSO CORTE AÉREO · RANGO {rango} · {CortesConcurso} cortes (Racha ×{RachaMaxConcurso}) · PREMIO +${premioUsd:N0}!", 5.2f);
		}
	}

	private void AgregarTallerCompraAutos(string nombre, string corto, Vector3 posRef, TorusMesh meshAnilloGrande, BoxMesh meshCaja)
	{
		if (_mundo == null) return;
		Vector3 posLibre = _mundo.BuscarPuntoCalleDespejado(posRef, 3.0f, 38.0f, 1.8f)
			?? new Vector3(posRef.X, _mundo.ObtenerAlturaSuelo(posRef.X, posRef.Z) + 0.15f, posRef.Z);
		float ySuelo = _mundo.ObtenerAlturaSuelo(posLibre.X, posLibre.Z);
		posLibre = new Vector3(posLibre.X, ySuelo + 0.16f, posLibre.Z);

		var matOroVerde = CrearMatPoi(new Color(0.24f, 1.0f, 0.42f, 0.90f));
		var matOro = CrearMatPoi(new Color(1.0f, 0.86f, 0.16f, 0.94f));
		bool esMovilPoi = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		float visPoi = esMovilPoi ? 175.0f : 0.0f;

		var anillo = new MeshInstance3D
		{
			Name = $"POI_Anillo_ChopShop_{_pois.Count}",
			Mesh = meshAnilloGrande,
			Position = posLibre + Vector3.Up * 0.12f,
			MaterialOverride = matOroVerde,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visPoi
		};
		AddChild(anillo);

		var baliza = new Node3D { Name = $"POI_Baliza_ChopShop_{_pois.Count}", Position = posLibre + Vector3.Up * 1.45f };
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.18f, 1.28f, 0.18f), MaterialOverride = matOro, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.86f, 0.20f, 0.18f), Position = new Vector3(0, 0.36f, 0), MaterialOverride = matOroVerde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.86f, 0.20f, 0.18f), Position = new Vector3(0, 0.0f, 0), MaterialOverride = matOroVerde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.86f, 0.20f, 0.18f), Position = new Vector3(0, -0.36f, 0), MaterialOverride = matOroVerde, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		AddChild(baliza);

		_pois.Add(new PoiEstado
		{
			Nombre = nombre,
			NombreCorto = corto,
			Tipo = TipoPoi.CompraAutos,
			Posicion = posLibre,
			Radio = 6.8f,
			Cooldown = 0.0f,
			CooldownMax = 4.0f,
			AnilloMesh = anillo,
			BalizaVisual = baliza
		});
	}

	private static int CalcularPagoAutoRobado(VehiculoUrbano veh)
	{
		if (veh == null) return 0;
		int baseUsd = veh.Tipo switch
		{
			VehiculoUrbano.TipoVehiculoUrbano.Compact => 520,
			VehiculoUrbano.TipoVehiculoUrbano.Hatchback => 580,
			VehiculoUrbano.TipoVehiculoUrbano.Minivan => 720,
			VehiculoUrbano.TipoVehiculoUrbano.Pickup => 880,
			VehiculoUrbano.TipoVehiculoUrbano.SUV => 980,
			VehiculoUrbano.TipoVehiculoUrbano.Offroad => 1150,
			VehiculoUrbano.TipoVehiculoUrbano.Sport => 1450,
			VehiculoUrbano.TipoVehiculoUrbano.SuperFerrariSF90 => 2400,
			VehiculoUrbano.TipoVehiculoUrbano.SuperMcLaren650S => 2300,
			_ => 650,
		};
		float factorHp = Mathf.Clamp(0.45f + 0.55f * veh.SaludPorcentaje, 0.45f, 1.0f);
		return Mathf.RoundToInt(baseUsd * factorHp);
	}

	private bool IntentarVenderVehiculoRobado(PoiEstado p)
	{
		if (_jugador == null || !_jugador.EnMundoAbiertoEconomia) return false;
		if (_jugador.EnVehiculoUrbano && _jugador.VehiculoActual != null)
		{
			var veh = _jugador.VehiculoActual;
			if (veh.EsAutobus)
			{
				p.Cooldown = 3.0f;
				_combate?.MostrarAlerta("💵 TALLER CLANDESTINO: ¡El Autobús Sector Zero llama demasiado la atención! Trae un carro particular", 3.4f);
				return true;
			}
			int pago = CalcularPagoAutoRobado(veh);
			string nomVeh = veh.NombreDisplay;
			_jugador.SalirDeVehiculoUrbano();
			if (IsInstanceValid(veh)) veh.QueueFree();
			Sector5SaveManager.Datos.AutosVendidos++;
			Sector5SaveManager.GanarDolares(pago, guardar: true);
			_gestor?.Audio?.ReproducirPickup();
			_combate?.MostrarAlerta($"💵 AUTO ROBADO VENDIDO ({nomVeh}): +${pago:N0} · Saldo: ${Sector5SaveManager.Dolares:N0}", 4.2f);
			return true;
		}
		if (_jugador.EnMoto && _jugador.MotoActual != null)
		{
			if (_jugador.MotoActual.HasMeta("moto_propia_jugador"))
			{
				p.Cooldown = 3.0f;
				_combate?.MostrarAlerta("💵 TALLER CLANDESTINO: No compramos tu moto personal — roba un carro de la calle para venderlo ($)", 3.2f);
				return true;
			}
			var moto = _jugador.MotoActual;
			int pagoMoto = Mathf.RoundToInt(680.0f * Mathf.Clamp(0.45f + 0.55f * moto.SaludPorcentaje, 0.45f, 1.0f));
			_jugador.SalirDeMoto();
			if (IsInstanceValid(moto)) moto.QueueFree();
			Sector5SaveManager.Datos.AutosVendidos++;
			Sector5SaveManager.GanarDolares(pagoMoto, guardar: true);
			_gestor?.Audio?.ReproducirPickup();
			_combate?.MostrarAlerta($"💵 MOTO ROBADA VENDIDA: +${pagoMoto:N0} · Saldo: ${Sector5SaveManager.Dolares:N0}", 3.8f);
			return true;
		}
		return false;
	}

	private Vector3 BuscarPosLandmarkO(string clave, Vector3 fallback)
	{
		var lms = _mundo?.ObtenerLandmarks();
		if (lms != null)
		{
			foreach (var lm in lms)
			{
				if ((lm.Nombre ?? "").ToLowerInvariant().Contains(clave))
				{
					return lm.Posicion + new Vector3(16.0f, 0.0f, 10.0f);
				}
			}
		}
		return fallback;
	}

	private void AgregarEnfermeriaBarrio(string nombre, string corto, Vector3 posRef, Material matMed, TorusMesh meshAnillo, BoxMesh meshCaja)
	{
		if (_mundo == null) return;
		Vector3 posLibre = _mundo.BuscarPuntoCalleDespejado(posRef, 2.0f, 34.0f, 1.5f)
			?? new Vector3(posRef.X, _mundo.ObtenerAlturaSuelo(posRef.X, posRef.Z) + 0.15f, posRef.Z);
		float ySuelo = _mundo.ObtenerAlturaSuelo(posLibre.X, posLibre.Z);
		posLibre = new Vector3(posLibre.X, ySuelo + 0.16f, posLibre.Z);

		// Evitar duplicar si ya hay una estación médica a menos de 45m
		foreach (var ex in _pois)
		{
			if (ex.Tipo == TipoPoi.Medico && ex.Posicion.DistanceTo(posLibre) < 45.0f) return;
		}

		bool esMovilPoi = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		float visPoi = esMovilPoi ? 165.0f : 0.0f;
		var anillo = new MeshInstance3D
		{
			Name = $"POI_Anillo_Med_{_pois.Count}",
			Mesh = meshAnillo,
			Position = posLibre + Vector3.Up * 0.12f,
			MaterialOverride = matMed,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visPoi
		};
		AddChild(anillo);

		var baliza = new Node3D { Name = $"POI_Baliza_Med_{_pois.Count}", Position = posLibre + Vector3.Up * 1.35f };
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.95f, 0.28f, 0.24f), MaterialOverride = matMed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		baliza.AddChild(new MeshInstance3D { Mesh = meshCaja, Scale = new Vector3(0.28f, 0.95f, 0.24f), MaterialOverride = matMed, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = visPoi });
		AddChild(baliza);

		_pois.Add(new PoiEstado
		{
			Nombre = nombre,
			NombreCorto = corto,
			Tipo = TipoPoi.Medico,
			Posicion = posLibre,
			Radio = 5.2f,
			Cooldown = 0.0f,
			CooldownMax = 10.0f,
			AnilloMesh = anillo,
			BalizaVisual = baliza
		});
	}

	public PoiEstado ObtenerEnfermeriaMasCercana(Vector3 pos)
	{
		PoiEstado mejor = null;
		float mejorSq = float.MaxValue;
		foreach (var p in _pois)
		{
			if (p.Tipo != TipoPoi.Medico) continue;
			float dSq = pos.DistanceSquaredTo(p.Posicion);
			if (dSq < mejorSq)
			{
				mejorSq = dSq;
				mejor = p;
			}
		}
		return mejor;
	}

	private static StandardMaterial3D CrearMatPoi(Color col)
	{
		return new StandardMaterial3D
		{
			AlbedoColor = col,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
	}

	/// <summary>
	/// Lanza una caja de suministros con paracaídas desde el Modo General hacia una calle real.
	/// </summary>
	public void LanzarCajaSuministroAerea(Vector3 destinoSuelo)
	{
		float ySuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(destinoSuelo.X, destinoSuelo.Z) : destinoSuelo.Y;
		Vector3 posFinal = new Vector3(destinoSuelo.X, ySuelo + 0.45f, destinoSuelo.Z);

		var nodo = new Node3D
		{
			Name = "CajaSuministroAerea",
			Position = posFinal + Vector3.Up * 78.0f
		};
		var matCaja = CrearMatPoi(new Color(0.22f, 0.96f, 0.52f, 0.96f));
		var matPara = CrearMatPoi(new Color(0.95f, 0.97f, 1.0f, 0.85f));
		nodo.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(1.1f, 0.78f, 0.95f) },
			MaterialOverride = matCaja
		});
		var paracaidas = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 2.4f, Height = 2.0f, RadialSegments = 10, Rings = 5 },
			Position = new Vector3(0, 3.2f, 0),
			MaterialOverride = matPara
		};
		nodo.AddChild(paracaidas);
		AddChild(nodo);

		_cajasAereas.Add(new CajaParacaidas
		{
			Nodo = nodo,
			Paracaidas = paracaidas,
			DestinoSuelo = posFinal,
			Aterrizada = false,
			Edad = 0.0f
		});

		string calle = _mundo?.ObtenerCalleCercana(posFinal, 45.0f) ?? "La Coromoto";
		_combate?.MostrarAlerta($"✦ SUMINISTRO AÉREO EN CAMINO hacia {calle}", 3.2f);
	}

	public string ObtenerEtiquetaPoiCercano(Vector3 posJugador)
	{
		bool urgenciaMed = _jugador != null && _jugador.RequiereEnfermeria;
		foreach (var p in _pois)
		{
			if (p.Cooldown > 0.01f && !(urgenciaMed && p.Tipo == TipoPoi.Medico)) continue;
			if (posJugador.DistanceTo(p.Posicion) <= p.Radio + 1.5f)
			{
				return p.Tipo switch
				{
					TipoPoi.Medico => urgenciaMed ? "ENFERM!" : "HOSPITAL",
					TipoPoi.TallerMecanico => (_jugador != null && _jugador.EnVehiculoUrbano) ? "VENDER $" : "TALLER",
					TipoPoi.CompraAutos => "VENDER $",
					TipoPoi.ConcursoCorte => ConcursoCorteActivo ? "PILA +" : "TORNEO ✂",
					TipoPoi.AntenaSuperRadar => "RADAR",
					_ => "LOOT"
				};
			}
		}
		return "";
	}

	public bool IntentarInteractuarPoiCercano(Vector3 posJugador)
	{
		bool urgenciaMed = _jugador != null && _jugador.RequiereEnfermeria;
		foreach (var p in _pois)
		{
			if (p.Cooldown > 0.01f && !(urgenciaMed && p.Tipo == TipoPoi.Medico)) continue;
			if (posJugador.DistanceTo(p.Posicion) <= p.Radio + 2.2f)
			{
				if (p.Tipo == TipoPoi.AntenaSuperRadar)
				{
					p.ProgresoCaptura = Mathf.Min(1.0f, p.ProgresoCaptura + 0.35f);
					if (p.ProgresoCaptura >= 1.0f) ActivarPoi(p);
					else _combate?.MostrarAlerta($"ACTIVANDO ANTENA SÚPER RADAR ({p.ProgresoCaptura * 100.0f:F0}%)...", 1.5f);
				}
				else
				{
					ActivarPoi(p);
				}
				return true;
			}
		}
		return false;
	}

	private void ActivarPoi(PoiEstado p)
	{
		p.Cooldown = p.CooldownMax;
		p.ProgresoCaptura = 0.0f;

		if (p.Tipo == TipoPoi.Medico)
		{
			bool eraUrgencia = _jugador != null && _jugador.RequiereEnfermeria;
			if (_jugador != null && _jugador.EnMundoAbiertoEconomia)
			{
				int costoMed = eraUrgencia ? 220 : 120;
				Sector5SaveManager.CobrarConsultaHospital(costoMed, out int pagadoMed, out int deudaMed);
				if (eraUrgencia) _jugador.TratarEnEnfermeria(p.NombreCorto);
				else _jugador.Curar(_jugador.SaludMax);
				_gestor?.Audio?.ReproducirPickup();
				string cobroTxt = deudaMed > 0
					? $"Pagaste ${pagadoMed:N0} · +${deudaMed:N0} a tu factura 24h"
					: $"-${pagadoMed:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})";
				_combate?.MostrarAlerta($"✚ HOSPITAL ({p.NombreCorto}): Salud 100% · {cobroTxt}", 3.6f);
			}
			else
			{
				if (eraUrgencia) _jugador.TratarEnEnfermeria(p.NombreCorto);
				else _jugador?.Curar(100.0f);
				_gestor?.Audio?.ReproducirPickup();
				if (!eraUrgencia)
				{
					_combate?.MostrarAlerta($"✚ ENFERMERÍA ({p.Nombre}): Salud 100% restaurada", 3.0f);
				}
			}
		}
		else if (p.Tipo == TipoPoi.CompraAutos)
		{
			if (!IntentarVenderVehiculoRobado(p))
			{
				p.Cooldown = 2.8f;
				_combate?.MostrarAlerta($"💵 {p.Nombre} — Roba un carro de la calle y tráelo aquí para venderlo ($520–$2,600)", 3.6f);
			}
		}
		else if (p.Tipo == TipoPoi.ConcursoCorte)
		{
			if (!ConcursoCorteActivo)
			{
				IniciarConcursoCorteAereo(p.Posicion);
			}
			else
			{
				// Si ya está activo y pulsa [E], lanza una pila fresca inmediatamente!
				Vector3 posP = p.Posicion + new Vector3((float)GD.RandRange(-1.5, 1.5), 0.0f, (float)GD.RandRange(-1.5, 1.5));
				if (_mundo != null) posP.Y = _mundo.ObtenerAlturaSuelo(posP.X, posP.Z);
				_gestor?.SpawnPilaMaderaConcurso(posP, 6);
				_combate?.MostrarAlerta("🪵 ¡NUEVA PILA DE MADERA LISTA!", 1.5f);
			}
		}
		else if (p.Tipo == TipoPoi.TallerMecanico)
		{
			if (_jugador != null && _jugador.EnVehiculoUrbano && _jugador.EnMundoAbiertoEconomia)
			{
				IntentarVenderVehiculoRobado(p);
				return;
			}
			MotoUrbana motoObj = _jugador != null && _jugador.EnMoto
				? _jugador.MotoActual
				: _mundo?.ObtenerMotoCercana(p.Posicion, 14.0f);

			if (motoObj != null && !motoObj.Destruida)
			{
				motoObj.RepararEnTaller();
				_gestor?.Audio?.ReproducirPickup();
				_combate?.MostrarAlerta("🔧 CLÍNICA DEL RIN: Cauchos nuevos, rines alineados, motor al 100% y chasis enfriado", 3.4f);
			}
			else if (_jugador != null && _jugador.EnTanque && _jugador.TanqueActual != null)
			{
				_jugador.TanqueActual.RepararYReplegar(_jugador.TanqueActual.GlobalPosition, _jugador.TanqueActual.Rotation.Y);
				_gestor?.Audio?.ReproducirPickup();
				_combate?.MostrarAlerta("🔧 CLÍNICA DEL RIN: Servicio rápido de rodamiento y chasis completado", 3.0f);
			}
			else
			{
				p.Cooldown = 2.5f;
				_combate?.MostrarAlerta("🔧 CLÍNICA DEL RIN — Trae tu moto para reparar o un carro robado para venderlo ($)", 3.2f);
			}
		}
		else if (p.Tipo == TipoPoi.Suministro)
		{
			_jugador?.Curar(35.0f);
			_jugador?.AgregarMunicionPesada(6, 8);
			ResetearCooldownSonar();
			_combate?.AgregarPuntos(150);
			_gestor?.Audio?.ReproducirPickup();
			_combate?.MostrarAlerta($"✦ SUMINISTROS RECOGIDOS ({p.Nombre}): +$150 · +35 HP · +RPG/C4 · Sonar Listo", 3.2f);
		}
		else if (p.Tipo == TipoPoi.AntenaSuperRadar)
		{
			_combate?.AgregarPuntos(400);
			ActivarPulsoSonar(p.Posicion, esSuperRadar: true);
			_combate?.MostrarAlerta($"★ SÚPER RADAR ACTIVADO ({p.Nombre}) — Todo La Coromoto escaneado 30 s (+$400)", 4.2f);
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_acumAnim += dt;
		if (CooldownSonar > 0.0f) CooldownSonar = Mathf.Max(0.0f, CooldownSonar - dt);
		if (TiempoEcoTanqueHostil > 0.0f) TiempoEcoTanqueHostil = Mathf.Max(0.0f, TiempoEcoTanqueHostil - dt);
		if (_cooldownAlertaCaptura > 0.0f) _cooldownAlertaCaptura = Mathf.Max(0.0f, _cooldownAlertaCaptura - dt);

		ActualizarOndaSonar(dt);
		ActualizarPois(dt);
		ActualizarCajasAereas(dt);
		ActualizarConcursoCorte(dt);
	}

	private void ActualizarOndaSonar(float dt)
	{
		if (!PulsoActivo) return;

		_progresoOnda += dt / Mathf.Max(0.2f, _duracionOnda);
		float pClamped = Mathf.Clamp(_progresoOnda, 0.0f, 1.0f);
		RadioOndaActual = pClamped * RadioOndaMax;

		if (_matOnda != null)
		{
			_matOnda.SetShaderParameter("progreso", pClamped);
		}

		// Marcar progresivamente hostiles y blindados conforme el frente de onda los toca
		if (_combate != null)
		{
			var enemigos = _combate.ObtenerEnemigosVivos();
			foreach (var e in enemigos)
			{
				if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
				ulong id = e.GetInstanceId();
				if (_idsMarcadosEnPulso.Contains(id)) continue;

				float dXZ = new Vector2(e.GlobalPosition.X - OrigenOndaActual.X, e.GlobalPosition.Z - OrigenOndaActual.Z).Length();
				if (dXZ <= RadioOndaActual)
				{
					_idsMarcadosEnPulso.Add(id);
					e.ActivarEcoSonar(_duracionEcoObjetivo);
					_detectadosEnPulso++;
					if (e.EsSniper) _snipersEnPulso++;

					if (_pings3dEmitidosEnPulso < 5)
					{
						_pings3dEmitidosEnPulso++;
						_gestor?.Audio?.ReproducirSonarPing3D(e.GlobalPosition + Vector3.Up * 1.4f, e.EsSniper);
					}
				}
			}
		}

		var tanques = _mundo?.ObtenerTanques();
		if (tanques != null)
		{
			foreach (var t in tanques)
			{
				if (t == null || !IsInstanceValid(t) || !t.EsHostil || t.Destruido) continue;
				ulong id = t.GetInstanceId();
				if (_idsMarcadosEnPulso.Contains(id)) continue;
				float dXZ = new Vector2(t.GlobalPosition.X - OrigenOndaActual.X, t.GlobalPosition.Z - OrigenOndaActual.Z).Length();
				if (dXZ <= RadioOndaActual)
				{
					_idsMarcadosEnPulso.Add(id);
					TiempoEcoTanqueHostil = Mathf.Max(TiempoEcoTanqueHostil, _duracionEcoObjetivo);
					_detectadosEnPulso++;
					_gestor?.Audio?.ReproducirSonarPing3D(t.GlobalPosition + Vector3.Up * 2.0f, esSniper: true);
				}
			}
		}

		if (_progresoOnda >= 1.0f)
		{
			PulsoActivo = false;
			if (_nodoOnda != null) _nodoOnda.Visible = false;
			if (!EsSuperRadarActivo)
			{
				string resumen = _detectadosEnPulso > 0
					? (_snipersEnPulso > 0
						? $"SONAR: {_detectadosEnPulso} amenazas detectadas ({_snipersEnPulso} SNIPER en azotea)"
						: $"SONAR: {_detectadosEnPulso} amenazas reveladas a través de muros")
					: $"SONAR: Sin hostiles detectados en {RadioOndaMax:F0} m";
				_combate?.MostrarAlerta(resumen, 2.8f);
			}
		}
	}

	private void ActualizarPois(float dt)
	{
		if (_pois.Count == 0) return;
		Vector3 posJ = _jugador != null ? _jugador.GlobalPosition : Vector3.Zero;
		bool puedeUsar = _jugador != null && !_jugador.EstaMuerto && !_jugador.EnModoDron;

		foreach (var p in _pois)
		{
			if (p.Cooldown > 0.0f) p.Cooldown = Mathf.Max(0.0f, p.Cooldown - dt);
			bool urgenciaMed = _jugador != null && _jugador.RequiereEnfermeria && p.Tipo == TipoPoi.Medico;
			bool listo = p.Cooldown <= 0.01f || urgenciaMed;

			if (p.BalizaVisual != null && IsInstanceValid(p.BalizaVisual))
			{
				p.BalizaVisual.Visible = listo;
				if (listo)
				{
					p.BalizaVisual.RotateY(dt * (p.Tipo == TipoPoi.AntenaSuperRadar ? 0.9f : (urgenciaMed ? 3.8f : 1.8f)));
					float bob = Mathf.Sin(_acumAnim * (urgenciaMed ? 5.2f : 2.6f) + p.Posicion.X * 0.1f) * 0.18f;
					p.BalizaVisual.Position = p.Posicion + Vector3.Up * (1.35f + bob);
				}
			}
			if (p.AnilloMesh != null && IsInstanceValid(p.AnilloMesh))
			{
				p.AnilloMesh.Visible = listo;
				if (listo)
				{
					float sc = 1.0f + (urgenciaMed ? 0.16f : 0.06f) * Mathf.Sin(_acumAnim * (urgenciaMed ? 6.5f : 3.4f));
					p.AnilloMesh.Scale = new Vector3(sc, 1.0f, sc);
				}
			}

			if (!puedeUsar || !listo)
			{
				p.ProgresoCaptura = Mathf.MoveToward(p.ProgresoCaptura, 0.0f, dt * 0.4f);
				continue;
			}

			float dXZ = new Vector2(posJ.X - p.Posicion.X, posJ.Z - p.Posicion.Z).Length();
			float radioUso = ((p.Tipo == TipoPoi.Medico || p.Tipo == TipoPoi.TallerMecanico || p.Tipo == TipoPoi.CompraAutos) && _jugador.EnVehiculo) ? (p.Radio + 2.2f) : p.Radio;
			if (dXZ <= radioUso && Mathf.Abs(posJ.Y - p.Posicion.Y) <= 4.5f)
			{
				if (p.Tipo == TipoPoi.AntenaSuperRadar)
				{
					p.ProgresoCaptura += dt / 3.2f;
					if (_cooldownAlertaCaptura <= 0.0f && p.ProgresoCaptura < 1.0f)
					{
						_cooldownAlertaCaptura = 0.45f;
						_combate?.MostrarAlerta($"ANTENA SÚPER RADAR ({p.NombreCorto}): {Mathf.Clamp(p.ProgresoCaptura * 100.0f, 0, 100):F0}% — Mantente en el anillo", 0.7f);
					}
					if (p.ProgresoCaptura >= 1.0f) ActivarPoi(p);
				}
				else if (p.Tipo == TipoPoi.Medico)
				{
					if (_jugador.Salud < _jugador.SaludMax - 0.5f || _jugador.RequiereEnfermeria) ActivarPoi(p);
				}
				else if (p.Tipo == TipoPoi.CompraAutos)
				{
					if (_jugador.EnVehiculoUrbano || (_jugador.EnMoto && _jugador.MotoActual != null && !_jugador.MotoActual.HasMeta("moto_propia_jugador")))
					{
						ActivarPoi(p);
					}
				}
				else if (p.Tipo == TipoPoi.ConcursoCorte)
				{
					// El torneo arranca al presionar [E] / botón TORNEO ✂ (o al pasar a pie sin vehículo por primera vez)
					if (!_jugador.EnVehiculo && !ConcursoCorteActivo && p.Cooldown <= 0.01f)
					{
						p.Cooldown = 4.0f;
						_combate?.MostrarAlerta("✂ ARENA CONCURSO CORTE AÉREO ($) — Pulsa [E] / TORNEO ✂ para iniciar reto de 45s y ganar dinero!", 3.2f);
					}
				}
				else if (p.Tipo == TipoPoi.TallerMecanico)
				{
					if (_jugador.EnVehiculoUrbano && _jugador.EnMundoAbiertoEconomia)
					{
						ActivarPoi(p);
					}
					else
					{
						var motoC = _jugador.EnMoto ? _jugador.MotoActual : _mundo?.ObtenerMotoCercana(p.Posicion, 12.0f);
						if (motoC != null && !motoC.Destruida && (motoC.Salud < MotoUrbana.SaludMaxima - 1.0f || motoC.EnFuego || motoC.EstaSobrecalentada))
						{
							ActivarPoi(p);
						}
					}
				}
				else
				{
					ActivarPoi(p);
				}
			}
			else if (p.ProgresoCaptura > 0.0f)
			{
				p.ProgresoCaptura = Mathf.MoveToward(p.ProgresoCaptura, 0.0f, dt * 0.35f);
			}
		}
	}

	private void ActualizarCajasAereas(float dt)
	{
		if (_cajasAereas.Count == 0) return;
		Vector3 posJ = _jugador != null ? _jugador.GlobalPosition : Vector3.Zero;

		for (int i = _cajasAereas.Count - 1; i >= 0; i--)
		{
			var c = _cajasAereas[i];
			c.Edad += dt;
			if (c.Nodo == null || !IsInstanceValid(c.Nodo) || c.Edad > 90.0f)
			{
				if (c.Nodo != null && IsInstanceValid(c.Nodo)) c.Nodo.QueueFree();
				_cajasAereas.RemoveAt(i);
				continue;
			}

			if (!c.Aterrizada)
			{
				Vector3 p = c.Nodo.Position;
				p.Y = Mathf.MoveToward(p.Y, c.DestinoSuelo.Y, dt * 16.5f);
				c.Nodo.Position = p;
				c.Nodo.RotateY(dt * 0.9f);
				if (p.Y <= c.DestinoSuelo.Y + 0.05f)
				{
					c.Aterrizada = true;
					if (c.Paracaidas != null && IsInstanceValid(c.Paracaidas)) c.Paracaidas.Visible = false;
					_gestor?.CrearPuffVfx(c.DestinoSuelo + Vector3.Up * 0.5f, Vector3.Up * 2.2f, 0.5f, 2.4f, 0.85f, new Color(0.25f, 0.96f, 0.52f, 0.75f), false);
				}
			}
			else
			{
				c.Nodo.RotateY(dt * 1.4f);
				if (_jugador != null && !_jugador.EstaMuerto && c.Nodo.GlobalPosition.DistanceTo(posJ) < 3.6f)
				{
					if (_jugador.RequiereEnfermeria) _jugador.TratarEnEnfermeria("Suministro Médico Aéreo");
					else _jugador.Curar(100.0f);
					_jugador.AgregarMunicionPesada(8, 10);
					ResetearCooldownSonar();
					_combate?.AgregarPuntos(200);
					_gestor?.Audio?.ReproducirPickup();
					_combate?.MostrarAlerta("✦ CAJA DE SUMINISTRO AÉREO RECOGIDA: Salud 100% + $200 + RPG/C4 + Sonar Listo", 3.2f);
					c.Nodo.QueueFree();
					_cajasAereas.RemoveAt(i);
				}
			}
		}
	}
}

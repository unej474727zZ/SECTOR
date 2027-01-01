using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Fase 2 (Expansión Este hasta Av. Ayacucho): Complejo Deportivo Real de Maracay:
/// 1) Estadio de Béisbol José Pérez Colmenares (Casa de los Tigres de Aragua):
///    diamante de arcilla, montículo, bases, grama rayada, pista de seguridad, pared del outfield con
///    banda amarilla y marcas de distancia, pizarra electrónica, postes de foul, dugouts, gradas
///    escalonadas caminables en herradura con colisión real, techo curvo en voladizo y 6 torres de iluminación.
/// 2) Estadio Olímpico Hermanos Ghersi Páez (Casa del Aragua FC):
///    cancha FIFA 105x68m con demarcación completa, arcos 3D con malla, banderines, bancas técnicas,
///    pista olímpica de atletismo de 8 carriles en rojo terracota, Tribuna Principal Oeste techada con
///    palco de prensa, Tribuna Popular Este escalonada caminable y 4 torres de iluminación olímpicas.
/// Optimizado con ArrayMesh combinado + MultiMeshInstance3D + VisibilityRangeEnd adaptativo (0 caída de FPS en Moto G15 / Intel HD).
/// </summary>
public partial class EstadiosMaracay : Node3D
{
	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil;

	private Node3D _nodoBase;
	private StandardMaterial3D _matReflectores;
	private StandardMaterial3D _matPizarraLed;
	private bool _lucesEncendidas = false;
	private float _acumLuces = 0.0f;

	// Centros reales verificados contra Overture Maps / Satélite (origen -67.618725, 10.259600)
	// Estadio José Pérez Colmenares: home plate al sur, outfield hacia el norte (Av. David Concepción),
	// encajado estrictamente dentro del muro perimetral (jamás sobresale hacia Av. Campo Elías ni Av. David Concepción)
	private static readonly Vector2 ColmenaresHomeXZ = new Vector2(782.0f, -58.5f);
	private static readonly Vector2 ColmenaresFwd = new Vector2(-0.0284f, -0.9996f).Normalized(); // hacia Center Field (N)
	private static readonly Vector2 ColmenaresRight = new Vector2(0.9996f, -0.0284f).Normalized(); // hacia 1B / RF (E)

	// Estadio Olímpico Hermanos Ghersi Páez: cancha FIFA exacta 105x68m rotada -13.96°
	private static readonly Vector2 GhersiCentroXZ = new Vector2(712.2f, 82.0f);
	private static readonly Vector2 GhersiAxisL = new Vector2(-0.2412f, 0.9705f).Normalized(); // eje largo N->S (touchlines)
	private static readonly Vector2 GhersiAxisW = new Vector2(0.9705f, 0.2412f).Normalized();  // eje ancho O->E (goal lines)

	private float _visCampo;
	private float _visEstructura;
	private float _visDetalle;

	private sealed class ModuloEstadioDestructible
	{
		public int Indice;
		public string Nombre;
		public Vector3 Centro;
		public float RadioAprox;
		public float Vida;
		public float VidaMax;
		public bool Destruido;
		public bool EsTorreLuz;
		public int IndiceMmTorre = -1;
		public float AlturaTorre;
		public Vector3 PosBaseTorre;
		public Color ColorEscombroA;
		public Color ColorEscombroB;
		public Vector3 TamEscombroBase = new Vector3(2.8f, 1.4f, 1.8f);
		public bool DejarMontonEscombro = true;
		public bool EsDanadoVisual;
		public StaticBody3D Body;
		public MeshInstance3D MeshInst;
	}

	private readonly List<ModuloEstadioDestructible> _modulosDest = new();
	private StandardMaterial3D _matEstadioBase;
	private StandardMaterial3D _matEstadioDanado;
	private StandardMaterial3D _matEscombroConcreto;
	private MultiMesh _mmTorresMastil;
	private MultiMesh _mmTorresMarco;
	private MultiMesh _mmTorresReflectores;
	private int _totalModulosIntactos = 0;

	public int TotalModulosDestructibles => _modulosDest.Count;
	public int ModulosIntactos => _totalModulosIntactos;

	public void Inicializar(Mundo mundo, Jugador jugador, bool esMovil)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "ComplejoEstadios_Maracay";
		_modulosDest.Clear();
		_totalModulosIntactos = 0;

		bool esIntegrada = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		_visCampo = _esMovil ? 280.0f : (esIntegrada ? 360.0f : 720.0f);
		_visEstructura = _esMovil ? 360.0f : (esIntegrada ? 480.0f : 920.0f);
		_visDetalle = _esMovil ? 190.0f : (esIntegrada ? 260.0f : 520.0f);

		_matEstadioBase = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.90f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_matEstadioDanado = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.62f, 0.56f, 0.52f),
			VertexColorUseAsAlbedo = true,
			Roughness = 0.96f,
			Metallic = 0.0f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_matEscombroConcreto = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.70f, 0.68f, 0.64f),
			Roughness = 0.92f
		};

		_nodoBase = new Node3D { Name = "EstadiosEstructura" };
		AddChild(_nodoBase);

		_matReflectores = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.94f, 0.95f, 0.98f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.97f, 0.88f),
			EmissionEnergyMultiplier = 0.25f,
			Roughness = 0.20f
		};
		_matPizarraLed = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.06f, 0.10f, 0.16f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.56f, 0.98f),
			EmissionEnergyMultiplier = 0.55f,
			Roughness = 0.25f
		};

		var torresLuz = new List<(Vector2 posXZ, Vector2 lookDir, float altura)>();
		var columnasTecho = new List<(Vector3 basePos, float altura, float radio)>();

		ConstruirEstadioJosePerezColmenares(torresLuz, columnasTecho);
		ConstruirEstadioOlimpicoGhersiPaez(torresLuz, columnasTecho);
		ConstruirTorresIluminacionYColumnasMultiMesh(torresLuz, columnasTecho);

		ActualizarLucesEstadios(forzar: true);

		TelemetriaLive.Info("ESTADIOS",
			$"Estadio José Pérez Colmenares + Estadio Olímpico Hermanos Ghersi Páez listos | " +
			$"{_modulosDest.Count} módulos DESTRUCTIBLES | {torresLuz.Count} torres de iluminación | {columnasTecho.Count} pilares estructurales.");
	}

	public override void _Process(double delta)
	{
		_acumLuces += (float)delta;
		if (_acumLuces >= 1.2f)
		{
			_acumLuces = 0.0f;
			ActualizarLucesEstadios(forzar: false);
		}
	}

	private void ActualizarLucesEstadios(bool forzar)
	{
		bool activar = _mundo?.Clima != null && _mundo.Clima.LucesAutomaticasActivas;
		if (!forzar && activar == _lucesEncendidas) return;
		_lucesEncendidas = activar;
		if (_matReflectores != null)
		{
			_matReflectores.EmissionEnergyMultiplier = activar ? 4.4f : 0.22f;
		}
		if (_matPizarraLed != null)
		{
			_matPizarraLed.EmissionEnergyMultiplier = activar ? 2.1f : 0.55f;
		}
	}

	/// <summary>
	/// Devuelve true si el punto XZ cae dentro de cualquiera de los 2 complejos de estadios
	/// (usado para evitar que árboles aleatorios invadan el diamante, outfield, cancha o pista olímpica).
	/// </summary>
	public static bool EstaDentroDeEstadios(float x, float z)
	{
		// 1) Estadio José Pérez Colmenares (círculo/caja exacta del complejo)
		if (x >= 680.0f && x <= 878.0f && z >= -184.0f && z <= -18.0f) return true;

		// 2) Estadio Olímpico Hermanos Ghersi Páez (en coordenadas locales rotadas)
		float dx = x - GhersiCentroXZ.X;
		float dz = z - GhersiCentroXZ.Y;
		float uW = dx * GhersiAxisW.X + dz * GhersiAxisW.Y;
		float uL = dx * GhersiAxisL.X + dz * GhersiAxisL.Y;
		if (uW >= -74.0f && uW <= 80.0f && uL >= -98.0f && uL <= 98.0f) return true;

		return false;
	}

	// =========================================================================
	// 1. ESTADIO DE BÉISBOL JOSÉ PÉREZ COLMENARES (TIGRES DE ARAGUA)
	// =========================================================================
	private float RadioOutfieldColmenares(float anguloRad)
	{
		// anguloRad = 0 en Center Field (N), -PI/4 en Left Field (3B), +PI/4 en Right Field (1B)
		float t = Mathf.Clamp(Mathf.Abs(anguloRad) / (Mathf.Pi * 0.25f), 0.0f, 1.0f);
		// 118m al centro, 110m a power alleys, 96m a las rayas LF/RF (100% dentro del complejo perimetral)
		return Mathf.Lerp(118.0f, 96.0f, t * t);
	}

	private Vector2 PuntoColmenares(float forwardDist, float rightDist)
		=> ColmenaresHomeXZ + ColmenaresFwd * forwardDist + ColmenaresRight * rightDist;

	private void ConstruirEstadioJosePerezColmenares(
		List<(Vector2 posXZ, Vector2 lookDir, float altura)> torresLuz,
		List<(Vector3 basePos, float altura, float radio)> columnasTecho)
	{
		float yBase = _mundo.ObtenerAlturaSuelo(ColmenaresHomeXZ.X, ColmenaresHomeXZ.Y);

		var stCampo = new SurfaceTool();
		stCampo.Begin(Mesh.PrimitiveType.Triangles);

		var stEst = new SurfaceTool();
		stEst.Begin(Mesh.PrimitiveType.Triangles);
		var carasCol = new List<Vector3>(14000);

		Color colGramaA = new Color(0.18f, 0.50f, 0.17f);
		Color colGramaB = new Color(0.22f, 0.56f, 0.20f);
		Color colArcilla = new Color(0.68f, 0.45f, 0.28f);
		Color colWarning = new Color(0.58f, 0.37f, 0.23f);
		Color colBlanco = new Color(0.96f, 0.96f, 0.95f);
		Color colParedVerde = new Color(0.09f, 0.30f, 0.15f);
		Color colAmarilloHr = new Color(0.96f, 0.80f, 0.12f);
		Color colConcreto = new Color(0.76f, 0.75f, 0.72f);
		Color colConcretoOsc = new Color(0.56f, 0.55f, 0.53f);
		Color colAsientoAzul = new Color(0.12f, 0.30f, 0.64f);
		Color colAsientoOro = new Color(0.88f, 0.68f, 0.14f);
		Color colTechoBlanco = new Color(0.88f, 0.89f, 0.91f);
		Color colAcero = new Color(0.30f, 0.34f, 0.40f);
		Color colFachada = new Color(0.84f, 0.82f, 0.77f);

		// 1A. Abanico completo del campo (warning track + grama con franjas de corte radiales)
		const int segsCampo = 28;
		float angMin = -Mathf.Pi * 0.28f;
		float angMax = Mathf.Pi * 0.28f;
		Vector2 origenFoul = PuntoColmenares(-12.5f, 0.0f);

		// Zona de foul detrás de home plate (media luna de grama/arcilla hasta el muro del backstop)
		for (int i = 0; i < 16; i++)
		{
			float a0 = Mathf.Pi * 0.25f + (i / 16.0f) * (Mathf.Pi * 1.5f);
			float a1 = Mathf.Pi * 0.25f + ((i + 1) / 16.0f) * (Mathf.Pi * 1.5f);
			Vector2 d0 = ColmenaresFwd * Mathf.Cos(a0) + ColmenaresRight * Mathf.Sin(a0);
			Vector2 d1 = ColmenaresFwd * Mathf.Cos(a1) + ColmenaresRight * Mathf.Sin(a1);
			Vector2 p0 = ColmenaresHomeXZ + d0 * 14.5f;
			Vector2 p1 = ColmenaresHomeXZ + d1 * 14.5f;
			EmitTriPlano(stCampo, ColmenaresHomeXZ, p1, p0, 0.15f, colGramaA);
		}

		// Abanico de outfield (bandas concéntricas alternadas + warning track en borde exterior)
		const int anillosOutfield = 7;
		for (int i = 0; i < segsCampo; i++)
		{
			float a0 = Mathf.Lerp(angMin, angMax, (float)i / segsCampo);
			float a1 = Mathf.Lerp(angMin, angMax, (float)(i + 1) / segsCampo);
			Vector2 d0 = ColmenaresFwd * Mathf.Cos(a0) + ColmenaresRight * Mathf.Sin(a0);
			Vector2 d1 = ColmenaresFwd * Mathf.Cos(a1) + ColmenaresRight * Mathf.Sin(a1);
			float rMax0 = RadioOutfieldColmenares(Mathf.Clamp(a0, -Mathf.Pi * 0.25f, Mathf.Pi * 0.25f));
			float rMax1 = RadioOutfieldColmenares(Mathf.Clamp(a1, -Mathf.Pi * 0.25f, Mathf.Pi * 0.25f));

			for (int k = 0; k < anillosOutfield; k++)
			{
				float f0 = k / (float)anillosOutfield;
				float f1 = (k + 1) / (float)anillosOutfield;
				bool esWarning = (k == anillosOutfield - 1);
				float rk0a = esWarning ? (rMax0 - 4.8f) : (f0 * (rMax0 - 4.8f));
				float rk1a = esWarning ? rMax0 : ((k == anillosOutfield - 2) ? (rMax0 - 4.8f) : (f1 * (rMax0 - 4.8f)));
				float rk0b = esWarning ? (rMax1 - 4.8f) : (f0 * (rMax1 - 4.8f));
				float rk1b = esWarning ? rMax1 : ((k == anillosOutfield - 2) ? (rMax1 - 4.8f) : (f1 * (rMax1 - 4.8f)));

				if (k == 0)
				{
					EmitTriPlano(stCampo, ColmenaresHomeXZ, ColmenaresHomeXZ + d1 * rk1b, ColmenaresHomeXZ + d0 * rk1a, 0.16f, colGramaA);
				}
				else
				{
					Color c = esWarning ? colWarning : (((k + (i / 2)) % 2 == 0) ? colGramaA : colGramaB);
					EmitQuadPlano(stCampo,
						ColmenaresHomeXZ + d0 * rk0a,
						ColmenaresHomeXZ + d1 * rk0b,
						ColmenaresHomeXZ + d1 * rk1b,
						ColmenaresHomeXZ + d0 * rk1a,
						0.16f, c);
				}
			}
		}

		// 1B. Infield de arcilla reglamentario (arco a 29m desde la loma de pitcheo) + cuadro verde interior
		Vector2 lomaXZ = PuntoColmenares(18.44f, 0.0f);
		const int segsInfield = 20;
		for (int i = 0; i < segsInfield; i++)
		{
			float a0 = Mathf.Lerp(-Mathf.Pi * 0.34f, Mathf.Pi * 0.34f, (float)i / segsInfield);
			float a1 = Mathf.Lerp(-Mathf.Pi * 0.34f, Mathf.Pi * 0.34f, (float)(i + 1) / segsInfield);
			Vector2 d0 = ColmenaresFwd * Mathf.Cos(a0) + ColmenaresRight * Mathf.Sin(a0);
			Vector2 d1 = ColmenaresFwd * Mathf.Cos(a1) + ColmenaresRight * Mathf.Sin(a1);
			EmitTriPlano(stCampo, lomaXZ, lomaXZ + d1 * 29.0f, lomaXZ + d0 * 29.0f, 0.18f, colArcilla);
		}
		// Círculo de home plate
		AgregarDiscoPlano(stCampo, ColmenaresHomeXZ, 4.2f, 14, 0.19f, colArcilla);

		// Cuadro verde interior del diamante (rotado 45° respecto a fwd)
		Vector2 centroDiamante = PuntoColmenares(19.4f, 0.0f);
		float yawColm = Mathf.Atan2(ColmenaresFwd.X, ColmenaresFwd.Y);
		AgregarQuadRotadoPlano(stCampo, centroDiamante, 24.0f, 24.0f, yawColm + Mathf.Pi * 0.25f, 0.20f, colGramaB);

		// Montículo elevado del lanzador (con relieve 3D real + goma blanca)
		AgregarConoPlano(stCampo, lomaXZ, 2.75f, 0.20f, 0.48f, 14, colArcilla);
		AgregarQuadRotadoPlano(stCampo, lomaXZ, 0.72f, 0.22f, yawColm, 0.50f, colBlanco);

		// Líneas de foul (LF y RF, 95.5m cada una) + bases (1B, 2B, 3B, Home)
		Vector2 dirLF = (ColmenaresFwd - ColmenaresRight).Normalized();
		Vector2 dirRF = (ColmenaresFwd + ColmenaresRight).Normalized();
		AgregarLineaPlano(stCampo, ColmenaresHomeXZ, ColmenaresHomeXZ + dirLF * 95.5f, 0.24f, 0.22f, colBlanco);
		AgregarLineaPlano(stCampo, ColmenaresHomeXZ, ColmenaresHomeXZ + dirRF * 95.5f, 0.24f, 0.22f, colBlanco);

		Vector2 base1 = ColmenaresHomeXZ + dirRF * 27.43f;
		Vector2 base2 = PuntoColmenares(38.79f, 0.0f);
		Vector2 base3 = ColmenaresHomeXZ + dirLF * 27.43f;
		AgregarQuadRotadoPlano(stCampo, ColmenaresHomeXZ, 0.65f, 0.65f, yawColm, 0.24f, colBlanco);
		AgregarQuadRotadoPlano(stCampo, base1, 0.62f, 0.62f, yawColm + Mathf.Pi * 0.25f, 0.24f, colBlanco);
		AgregarQuadRotadoPlano(stCampo, base2, 0.62f, 0.62f, yawColm + Mathf.Pi * 0.25f, 0.24f, colBlanco);
		AgregarQuadRotadoPlano(stCampo, base3, 0.62f, 0.62f, yawColm + Mathf.Pi * 0.25f, 0.24f, colBlanco);

		// 1C. Pared del Outfield (3.2m de alto verde profundo + barra amarilla de jonrón — cada segmento destructible!)
		for (int i = 0; i < segsCampo; i++)
		{
			float a0 = Mathf.Lerp(-Mathf.Pi * 0.255f, Mathf.Pi * 0.255f, (float)i / segsCampo);
			float a1 = Mathf.Lerp(-Mathf.Pi * 0.255f, Mathf.Pi * 0.255f, (float)(i + 1) / segsCampo);
			Vector2 d0 = ColmenaresFwd * Mathf.Cos(a0) + ColmenaresRight * Mathf.Sin(a0);
			Vector2 d1 = ColmenaresFwd * Mathf.Cos(a1) + ColmenaresRight * Mathf.Sin(a1);
			float r0 = RadioOutfieldColmenares(Mathf.Clamp(a0, -Mathf.Pi * 0.25f, Mathf.Pi * 0.25f));
			float r1 = RadioOutfieldColmenares(Mathf.Clamp(a1, -Mathf.Pi * 0.25f, Mathf.Pi * 0.25f));
			Vector2 p0 = ColmenaresHomeXZ + d0 * r0;
			Vector2 p1 = ColmenaresHomeXZ + d1 * r1;
			// Dejar 2 portones de acceso vehicular/peatonal en el muro exterior (LF y RF)
			if (i == 2 || i == segsCampo - 3) continue;
			var stSeg = new SurfaceTool();
			stSeg.Begin(Mesh.PrimitiveType.Triangles);
			var colSeg = new List<Vector3>(36);
			AgregarMuroSegmento(stSeg, colSeg, p0, p1, grosor: 0.70f, altura: 3.15f, colParedVerde);
			AgregarMuroSegmentoElevado(stSeg, null, p0, p1, grosor: 0.78f, yRelBot: 3.15f, yRelTop: 3.42f, colAmarilloHr);
			RegistrarModuloDestructible($"Estadio Colmenares · Pared Outfield #{i + 1}", stSeg, colSeg, _visEstructura, 160.0f, colParedVerde, colAmarilloHr, new Vector3(1.8f, 0.9f, 0.8f));
		}

		// 2 Postes de Foul amarillos (16m de alto en esquinas LF y RF — destructibles!)
		Vector2 posFoulLF = ColmenaresHomeXZ + dirLF * 95.8f;
		Vector2 posFoulRF = ColmenaresHomeXZ + dirRF * 95.8f;
		{
			var stLF = new SurfaceTool(); stLF.Begin(Mesh.PrimitiveType.Triangles); var colLF = new List<Vector3>(36);
			AgregarCajaEstructural(stLF, colLF, posFoulLF, 0.36f, 16.5f, 0.36f, yawColm, 0.0f, colAmarilloHr);
			RegistrarModuloDestructible("Estadio Colmenares · Poste Foul LF", stLF, colLF, _visEstructura, 120.0f, colAmarilloHr, colAcero, new Vector3(0.4f, 4.0f, 0.4f), dejarEscombro: false);

			var stRF = new SurfaceTool(); stRF.Begin(Mesh.PrimitiveType.Triangles); var colRF = new List<Vector3>(36);
			AgregarCajaEstructural(stRF, colRF, posFoulRF, 0.36f, 16.5f, 0.36f, yawColm, 0.0f, colAmarilloHr);
			RegistrarModuloDestructible("Estadio Colmenares · Poste Foul RF", stRF, colRF, _visEstructura, 120.0f, colAmarilloHr, colAcero, new Vector3(0.4f, 4.0f, 0.4f), dejarEscombro: false);
		}

		// 1D. Gradas Escalonadas en Herradura (caminables con colisión real!) + Techo Curvo en Voladizo
		// Envuelve desde la línea de 3B (LF) -> detrás de Home Plate -> línea de 1B (RF)
		const int segsGrada = 24;
		const int numEscalones = 10;
		const float anchoEscalon = 1.90f;
		const float altoEscalon = 0.94f;
		const float alturaMuroFrontal = 1.25f;

		Vector2[] curvaInner = new Vector2[segsGrada + 1];
		Vector2[] curvaOutDir = new Vector2[segsGrada + 1];

		for (int i = 0; i <= segsGrada; i++)
		{
			float u = (float)i / segsGrada; // 0 = extremo 3B/LF, 0.5 = detrás de home, 1.0 = extremo 1B/RF
			float ang = Mathf.Lerp(-Mathf.DegToRad(122.0f), Mathf.DegToRad(122.0f), u); // 0 = -ColmenaresFwd (sur detrás de home)
			Vector2 backDir = -ColmenaresFwd;
			Vector2 radial = backDir * Mathf.Cos(ang) + ColmenaresRight * Mathf.Sin(ang);

			// Perfil realista de herradura: cerca de home (r=15.0m), abriéndose a lo largo de 3B y 1B hasta 85m (estrictamente dentro del muro!)
			float absDeg = Mathf.Abs(Mathf.RadToDeg(ang));
			float radio;
			if (absDeg <= 45.0f)
			{
				radio = Mathf.Lerp(15.0f, 21.5f, (absDeg / 45.0f) * (absDeg / 45.0f));
			}
			else
			{
				float tAla = (absDeg - 45.0f) / 77.0f;
				radio = Mathf.Lerp(21.5f, 85.0f, Mathf.Pow(tAla, 1.18f));
			}

			curvaInner[i] = ColmenaresHomeXZ + radial * radio;
			// Dirección exterior perpendicular al borde de las gradas
			Vector2 outDir = radial;
			if (absDeg > 52.0f)
			{
				Vector2 wingOut = (ang < 0.0f) ? (-ColmenaresRight - ColmenaresFwd * 0.85f).Normalized()
											   : (ColmenaresRight - ColmenaresFwd * 0.85f).Normalized();
				float blend = Mathf.Clamp((absDeg - 52.0f) / 28.0f, 0.0f, 1.0f);
				outDir = radial.Lerp(wingOut, blend).Normalized();
			}
			curvaOutDir[i] = outDir;
		}

		for (int i = 0; i < segsGrada; i++)
		{
			var stBay = new SurfaceTool();
			stBay.Begin(Mesh.PrimitiveType.Triangles);
			var colBay = new List<Vector3>(320);

			Vector2 aIn = curvaInner[i];
			Vector2 bIn = curvaInner[i + 1];
			Vector2 dA = curvaOutDir[i];
			Vector2 dB = curvaOutDir[i + 1];

			float yA = _mundo.ObtenerAlturaSuelo(aIn.X, aIn.Y);
			float yB = _mundo.ObtenerAlturaSuelo(bIn.X, bIn.Y);

			// Muro frontal bajo que separa terreno de la primera fila (con 4 escaleras de acceso al campo)
			bool esVomitorio = (i == 4 || i == 9 || i == 14 || i == 19);
			if (!esVomitorio)
			{
				EmitQuadCol(stBay, colBay,
					new Vector3(aIn.X, yA - 0.5f, aIn.Y),
					new Vector3(bIn.X, yB - 0.5f, bIn.Y),
					new Vector3(bIn.X, yB + alturaMuroFrontal, bIn.Y),
					new Vector3(aIn.X, yA + alturaMuroFrontal, aIn.Y),
					colConcretoOsc);
			}

			// 10 niveles escalonados caminables (gradas reales con colisión!)
			for (int e = 0; e < numEscalones; e++)
			{
				float r0 = e * anchoEscalon;
				float r1 = (e + 1) * anchoEscalon;
				float yStepA = yA + alturaMuroFrontal + e * altoEscalon;
				float yStepB = yB + alturaMuroFrontal + e * altoEscalon;
				float yNextA = yStepA + altoEscalon;
				float yNextB = yStepB + altoEscalon;

				Vector2 p00 = aIn + dA * r0;
				Vector2 p10 = bIn + dB * r0;
				Vector2 p01 = aIn + dA * r1;
				Vector2 p11 = bIn + dB * r1;

				Color colTread = (e % 3 == 0) ? colAsientoAzul : ((e == numEscalones - 1) ? colConcreto : ((e % 3 == 1) ? colAsientoOro : colConcreto));
				// Huella horizontal (donde caminas / te sientas)
				EmitQuadCol(stBay, colBay,
					new Vector3(p00.X, yStepA, p00.Y),
					new Vector3(p10.X, yStepB, p10.Y),
					new Vector3(p11.X, yStepB, p11.Y),
					new Vector3(p01.X, yStepA, p01.Y),
					colTread);

				// Contrahuella vertical al siguiente escalón
				if (e < numEscalones - 1)
				{
					EmitQuadCol(stBay, colBay,
						new Vector3(p01.X, yStepA, p01.Y),
						new Vector3(p11.X, yStepB, p11.Y),
						new Vector3(p11.X, yNextB, p11.Y),
						new Vector3(p01.X, yNextA, p01.Y),
						colConcretoOsc);
				}
			}

			// Fachada posterior exterior del estadio (dejando amplios portales abiertos en planta baja para entrar!)
			float rOuter = numEscalones * anchoEscalon;
			float hBack = alturaMuroFrontal + numEscalones * altoEscalon + 1.4f;
			Vector2 oA = aIn + dA * rOuter;
			Vector2 oB = bIn + dB * rOuter;
			bool portalAbierto = (i == 3 || i == 8 || i == 11 || i == 12 || i == 15 || i == 20);
			float yBotFach = portalAbierto ? 4.4f : -0.8f;

			EmitQuadCol(stBay, colBay,
				new Vector3(oB.X, yB + yBotFach, oB.Y),
				new Vector3(oA.X, yA + yBotFach, oA.Y),
				new Vector3(oA.X, yA + hBack, oA.Y),
				new Vector3(oB.X, yB + hBack, oB.Y),
				colFachada);

			// Franja azul Tigres de Aragua en la fachada exterior superior
			EmitQuad(stBay,
				new Vector3(oB.X + dB.X * 0.14f, yB + hBack - 2.1f, oB.Y + dB.Y * 0.14f),
				new Vector3(oA.X + dA.X * 0.14f, yA + hBack - 2.1f, oA.Y + dA.Y * 0.14f),
				new Vector3(oA.X + dA.X * 0.14f, yA + hBack - 0.55f, oA.Y + dA.Y * 0.14f),
				new Vector3(oB.X + dB.X * 0.14f, yB + hBack - 0.55f, oB.Y + dB.Y * 0.14f),
				colAsientoAzul);

			// Techo curvo en voladizo sobre la tribuna central (tramos 4..19)
			if (i >= 4 && i <= 19)
			{
				float hRoofIn = hBack + 3.4f;
				float hRoofOut = hBack + 1.8f;
				Vector2 rInA = aIn + dA * (anchoEscalon * 2.2f);
				Vector2 rInB = bIn + dB * (anchoEscalon * 2.2f);
				Vector2 rOutA = aIn + dA * (rOuter + 1.6f);
				Vector2 rOutB = bIn + dB * (rOuter + 1.6f);

				// Losa superior del techo (se puede aterrizar en helicóptero / paracaídas / dron o subir!)
				EmitQuadCol(stBay, colBay,
					new Vector3(rInA.X, yA + hRoofIn, rInA.Y),
					new Vector3(rInB.X, yB + hRoofIn, rInB.Y),
					new Vector3(rOutB.X, yB + hRoofOut, rOutB.Y),
					new Vector3(rOutA.X, yA + hRoofOut, rOutA.Y),
					colTechoBlanco);
				// Cara inferior visible desde las gradas
				EmitQuad(stBay,
					new Vector3(rOutA.X, yA + hRoofOut - 0.35f, rOutA.Y),
					new Vector3(rOutB.X, yB + hRoofOut - 0.35f, rOutB.Y),
					new Vector3(rInB.X, yB + hRoofIn - 0.35f, rInB.Y),
					new Vector3(rInA.X, yA + hRoofIn - 0.35f, rInA.Y),
					colAcero);
				// Cenefa frontal del techo
				EmitQuad(stBay,
					new Vector3(rInA.X, yA + hRoofIn - 0.85f, rInA.Y),
					new Vector3(rInB.X, yB + hRoofIn - 0.85f, rInB.Y),
					new Vector3(rInB.X, yB + hRoofIn, rInB.Y),
					new Vector3(rInA.X, yA + hRoofIn, rInA.Y),
					colAsientoAzul);

				if (i % 2 == 0)
				{
					Vector2 colPos = aIn + dA * (rOuter - 1.2f);
					AgregarCajaEstructural(stBay, null, colPos, 0.62f, (hRoofOut - hBack) + 1.6f, 0.62f, yawColm, hBack - 1.2f, colAcero);
				}
			}

			RegistrarModuloDestructible($"Estadio José Pérez Colmenares · Grada #{i + 1}", stBay, colBay, _visEstructura, 420.0f, colFachada, colAsientoAzul, new Vector3(2.8f, 1.5f, 1.9f));
		}

		// 1E. Dugouts (Home 1B y Visitante 3B) — destructibles!
		Vector2 dugout1B = ColmenaresHomeXZ + dirRF * 24.0f + (ColmenaresRight - ColmenaresFwd).Normalized() * 11.5f;
		Vector2 dugout3B = ColmenaresHomeXZ + dirLF * 24.0f + (-ColmenaresRight - ColmenaresFwd).Normalized() * 11.5f;
		{
			var stD1 = new SurfaceTool(); stD1.Begin(Mesh.PrimitiveType.Triangles); var colD1 = new List<Vector3>(36);
			AgregarCajaEstructural(stD1, colD1, dugout1B, 14.0f, 2.3f, 3.4f, yawColm - Mathf.Pi * 0.25f, 0.0f, colConcretoOsc);
			RegistrarModuloDestructible("Estadio Colmenares · Dugout 1B", stD1, colD1, _visEstructura, 220.0f, colConcretoOsc, colAsientoAzul, new Vector3(2.0f, 1.0f, 1.2f));

			var stD3 = new SurfaceTool(); stD3.Begin(Mesh.PrimitiveType.Triangles); var colD3 = new List<Vector3>(36);
			AgregarCajaEstructural(stD3, colD3, dugout3B, 14.0f, 2.3f, 3.4f, yawColm + Mathf.Pi * 0.25f, 0.0f, colConcretoOsc);
			RegistrarModuloDestructible("Estadio Colmenares · Dugout 3B", stD3, colD3, _visEstructura, 220.0f, colConcretoOsc, colAsientoOro, new Vector3(2.0f, 1.0f, 1.2f));
		}

		// 1F. Gran Pizarra Electrónica en Center-Right Field ("ESTADIO JOSÉ PÉREZ COLMENARES · TIGRES DE ARAGUA")
		Vector2 pizarraXZ = PuntoColmenares(119.5f, 22.0f);
		float yPiz = _mundo.ObtenerAlturaSuelo(pizarraXZ.X, pizarraXZ.Y);
		float yawPiz = Mathf.Atan2(-ColmenaresFwd.X, -ColmenaresFwd.Y) - 0.16f;
		var pizNode = new StaticBody3D
		{
			Name = "Pizarra_JosePerezColmenares",
			Position = new Vector3(pizarraXZ.X, yPiz, pizarraXZ.Y),
			Rotation = new Vector3(0.0f, yawPiz, 0.0f)
		};
		_nodoBase.AddChild(pizNode);
		var matAceroPiz = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.19f, 0.24f), Metallic = 0.55f, Roughness = 0.50f };
		pizNode.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(22.5f, 9.8f, 1.4f) },
			MaterialOverride = matAceroPiz,
			Position = new Vector3(0.0f, 11.2f, 0.0f),
			VisibilityRangeEnd = _visEstructura
		});
		pizNode.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(20.6f, 7.6f, 0.22f) },
			MaterialOverride = _matPizarraLed,
			Position = new Vector3(0.0f, 11.2f, 0.72f),
			VisibilityRangeEnd = _visEstructura
		});
		// 3 columnas soporte de la pizarra
		foreach (float sx in new[] { -8.5f, 0.0f, 8.5f })
		{
			pizNode.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.85f, 11.0f, 0.85f) },
				MaterialOverride = matAceroPiz,
				Position = new Vector3(sx, 5.5f, 0.0f),
				VisibilityRangeEnd = _visEstructura
			});
		}
		pizNode.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(22.5f, 16.0f, 1.8f) },
			Position = new Vector3(0.0f, 8.0f, 0.0f)
		});
		pizNode.AddChild(new Label3D
		{
			Text = "ESTADIO JOSÉ PÉREZ COLMENARES\nTIGRES DE ARAGUA · MARACAY",
			FontSize = 68,
			OutlineSize = 14,
			Modulate = new Color(1.0f, 0.88f, 0.24f),
			Position = new Vector3(0.0f, 11.4f, 0.92f),
			VisibilityRangeEnd = _visEstructura
		});
		RegistrarModuloStaticBodyExistente("Estadio Colmenares · Pizarra Electrónica", pizNode, new Vector3(pizarraXZ.X, yPiz + 9.0f, pizarraXZ.Y), 11.5f, 280.0f, new Color(0.18f, 0.22f, 0.28f), new Color(0.18f, 0.56f, 0.98f), new Vector3(2.8f, 1.8f, 0.8f));

		// Letrero exterior en fachada sur / Av. Campo Elías
		Vector2 fachadaSurXZ = PuntoColmenares(-38.0f, 6.0f);
		_nodoBase.AddChild(new Label3D
		{
			Text = "ESTADIO DE BÉISBOL JOSÉ PÉREZ COLMENARES",
			FontSize = 54,
			OutlineSize = 12,
			Modulate = new Color(0.98f, 0.96f, 0.88f),
			Position = new Vector3(fachadaSurXZ.X, yBase + 13.8f, fachadaSurXZ.Y),
			Rotation = new Vector3(0.0f, Mathf.Atan2(-ColmenaresFwd.X, -ColmenaresFwd.Y), 0.0f),
			VisibilityRangeEnd = _visEstructura
		});

		// 1G. 6 Torres de Iluminación reales del Estadio de Béisbol (36m, estrictamente dentro del muro perimetral)
		Vector2[] posTorresColm =
		{
			PuntoColmenares(-25.0f, -42.0f), // 3B sur-oeste
			PuntoColmenares(34.0f, -79.0f),  // LF oeste
			PuntoColmenares(102.0f, -50.0f), // LF-CF norte-oeste
			PuntoColmenares(102.0f, 50.0f),  // RF-CF norte-este
			PuntoColmenares(34.0f, 79.0f),   // RF este
			PuntoColmenares(-25.0f, 42.0f),  // 1B sur-este
		};
		Vector2 centroJuego = PuntoColmenares(48.0f, 0.0f);
		foreach (var pt in posTorresColm)
		{
			torresLuz.Add((pt, (centroJuego - pt).Normalized(), 35.0f));
		}

		// Compilar malla de campo con colisión física al ras real del terreno (cero pies hundidos en estadios!)
		FinalizarMallaEstadio("EstadioColmenares_Campo", stCampo, null, _visCampo, dobleCara: true, generarNormales: false, generarColisionDesdeMalla: true);
		if (carasCol.Count >= 3) FinalizarMallaEstadio("EstadioColmenares_Estructura", stEst, carasCol, _visEstructura, dobleCara: true, generarNormales: true);
	}

	// =========================================================================
	// 2. ESTADIO OLÍMPICO HERMANOS GHERSI PÁEZ (ARAGUA FC + PISTA OLÍMPICA)
	// =========================================================================
	private Vector2 PuntoGhersi(float uW, float uL)
		=> GhersiCentroXZ + GhersiAxisW * uW + GhersiAxisL * uL;

	private void ConstruirEstadioOlimpicoGhersiPaez(
		List<(Vector2 posXZ, Vector2 lookDir, float altura)> torresLuz,
		List<(Vector3 basePos, float altura, float radio)> columnasTecho)
	{
		float yCentro = _mundo.ObtenerAlturaSuelo(GhersiCentroXZ.X, GhersiCentroXZ.Y);
		float yawGhersi = Mathf.Atan2(GhersiAxisL.X, GhersiAxisL.Y);

		var stCampo = new SurfaceTool();
		stCampo.Begin(Mesh.PrimitiveType.Triangles);

		var stEst = new SurfaceTool();
		stEst.Begin(Mesh.PrimitiveType.Triangles);
		var carasCol = new List<Vector3>(14000);

		Color colGramaA = new Color(0.17f, 0.50f, 0.16f);
		Color colGramaB = new Color(0.22f, 0.57f, 0.20f);
		Color colPistaRoja = new Color(0.68f, 0.25f, 0.17f);
		Color colPistaBorde = new Color(0.58f, 0.20f, 0.14f);
		Color colBlanco = new Color(0.96f, 0.96f, 0.95f);
		Color colConcreto = new Color(0.75f, 0.74f, 0.71f);
		Color colConcretoOsc = new Color(0.54f, 0.53f, 0.51f);
		Color colFachada = new Color(0.84f, 0.82f, 0.78f);
		Color colAsientoAmarillo = new Color(0.92f, 0.74f, 0.12f);
		Color colAsientoRojo = new Color(0.78f, 0.16f, 0.16f);
		Color colTecho = new Color(0.86f, 0.87f, 0.89f);
		Color colAcero = new Color(0.28f, 0.32f, 0.38f);

		// 2A. Pista Olímpica de Atletismo (óvalo de 8 carriles en rojo terracota + líneas blancas)
		// Rectas paralelas a GhersiAxisL (uL en [-42, +42]), curvas semicirculares rIn=36.5m, rOut=46.3m
		const float halfStraight = 42.0f;
		const float rIn = 36.5f;
		const float rOut = 46.3f;

		// Rectas oeste y este de la pista
		for (int lado = -1; lado <= 1; lado += 2)
		{
			float w0 = lado * rIn;
			float w1 = lado * rOut;
			float wa = Mathf.Min(w0, w1);
			float wb = Mathf.Max(w0, w1);
			// 8 carriles visuales (alternar micro-tono + líneas divisorias)
			EmitQuadPlano(stCampo,
				PuntoGhersi(wa, -halfStraight),
				PuntoGhersi(wb, -halfStraight),
				PuntoGhersi(wb, halfStraight),
				PuntoGhersi(wa, halfStraight),
				0.15f, colPistaRoja);

			// Extensión recta de 100m planos en el lado oeste (frente a tribuna principal)
			if (lado == -1)
			{
				EmitQuadPlano(stCampo,
					PuntoGhersi(wa, -halfStraight - 18.0f),
					PuntoGhersi(wb, -halfStraight - 18.0f),
					PuntoGhersi(wb, -halfStraight),
					PuntoGhersi(wa, -halfStraight),
					0.15f, colPistaBorde);
			}

			for (int lane = 0; lane <= 8; lane += 2)
			{
				float wl = lado * Mathf.Lerp(rIn, rOut, lane / 8.0f);
				AgregarLineaPlano(stCampo, PuntoGhersi(wl, -halfStraight), PuntoGhersi(wl, halfStraight), 0.12f, 0.175f, colBlanco);
			}
		}

		// Semicírculos norte (uL = -halfStraight) y sur (uL = +halfStraight)
		const int segsCurva = 18;
		for (int endSign = -1; endSign <= 1; endSign += 2)
		{
			float cL = endSign * halfStraight;
			for (int i = 0; i < segsCurva; i++)
			{
				float t0 = (float)i / segsCurva;
				float t1 = (float)(i + 1) / segsCurva;
				float a0 = Mathf.Lerp(-Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, t0);
				float a1 = Mathf.Lerp(-Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, t1);

				float wIn0 = Mathf.Sin(a0) * rIn;
				float lIn0 = cL + endSign * Mathf.Cos(a0) * rIn;
				float wIn1 = Mathf.Sin(a1) * rIn;
				float lIn1 = cL + endSign * Mathf.Cos(a1) * rIn;

				float wOut0 = Mathf.Sin(a0) * rOut;
				float lOut0 = cL + endSign * Mathf.Cos(a0) * rOut;
				float wOut1 = Mathf.Sin(a1) * rOut;
				float lOut1 = cL + endSign * Mathf.Cos(a1) * rOut;

				// Grama D interior del óvalo
				EmitTriPlano(stCampo, PuntoGhersi(0.0f, cL), PuntoGhersi(wIn1, lIn1), PuntoGhersi(wIn0, lIn0), 0.15f, colGramaA);

				// Anillo rojo de pista olímpica
				EmitQuadPlano(stCampo,
					PuntoGhersi(wIn0, lIn0),
					PuntoGhersi(wIn1, lIn1),
					PuntoGhersi(wOut1, lOut1),
					PuntoGhersi(wOut0, lOut0),
					0.155f, colPistaRoja);

				// Bordillo blanco interior y exterior
				AgregarLineaPlano(stCampo, PuntoGhersi(wIn0, lIn0), PuntoGhersi(wIn1, lIn1), 0.15f, 0.175f, colBlanco);
				AgregarLineaPlano(stCampo, PuntoGhersi(wOut0, lOut0), PuntoGhersi(wOut1, lOut1), 0.15f, 0.175f, colBlanco);
			}
		}

		// 2B. Cancha FIFA de Fútbol (105m x 68m) con 14 franjas de césped cortado + demarcación oficial completa
		const float halfW = 34.0f;
		const float halfL = 52.5f;
		const int bandasCesped = 14;
		for (int b = 0; b < bandasCesped; b++)
		{
			float l0 = Mathf.Lerp(-halfL, halfL, (float)b / bandasCesped);
			float l1 = Mathf.Lerp(-halfL, halfL, (float)(b + 1) / bandasCesped);
			Color colB = (b % 2 == 0) ? colGramaA : colGramaB;
			EmitQuadPlano(stCampo,
				PuntoGhersi(-halfW, l0),
				PuntoGhersi(halfW, l0),
				PuntoGhersi(halfW, l1),
				PuntoGhersi(-halfW, l1),
				0.18f, colB);
		}

		// Líneas de banda, líneas de gol y línea central
		AgregarLineaPlano(stCampo, PuntoGhersi(-halfW, -halfL), PuntoGhersi(halfW, -halfL), 0.22f, 0.21f, colBlanco);
		AgregarLineaPlano(stCampo, PuntoGhersi(-halfW, halfL), PuntoGhersi(halfW, halfL), 0.22f, 0.21f, colBlanco);
		AgregarLineaPlano(stCampo, PuntoGhersi(-halfW, -halfL), PuntoGhersi(-halfW, halfL), 0.22f, 0.21f, colBlanco);
		AgregarLineaPlano(stCampo, PuntoGhersi(halfW, -halfL), PuntoGhersi(halfW, halfL), 0.22f, 0.21f, colBlanco);
		AgregarLineaPlano(stCampo, PuntoGhersi(-halfW, 0.0f), PuntoGhersi(halfW, 0.0f), 0.22f, 0.21f, colBlanco);

		// Círculo central (R = 9.15m) + punto central
		AgregarAnilloPlano(stCampo, GhersiCentroXZ, 9.15f, 0.22f, 28, 0.21f, colBlanco);
		AgregarDiscoPlano(stCampo, GhersiCentroXZ, 0.45f, 10, 0.22f, colBlanco);

		// Áreas grandes (40.32m x 16.5m), áreas chicas (18.32m x 5.5m) y puntos de penalti (11m)
		for (int s = -1; s <= 1; s += 2)
		{
			float lGol = s * halfL;
			float lPen = s * (halfL - 16.5f);
			float lChica = s * (halfL - 5.5f);

			// Área grande
			AgregarLineaPlano(stCampo, PuntoGhersi(-20.16f, lGol), PuntoGhersi(-20.16f, lPen), 0.20f, 0.21f, colBlanco);
			AgregarLineaPlano(stCampo, PuntoGhersi(20.16f, lGol), PuntoGhersi(20.16f, lPen), 0.20f, 0.21f, colBlanco);
			AgregarLineaPlano(stCampo, PuntoGhersi(-20.16f, lPen), PuntoGhersi(20.16f, lPen), 0.20f, 0.21f, colBlanco);

			// Área chica
			AgregarLineaPlano(stCampo, PuntoGhersi(-9.16f, lGol), PuntoGhersi(-9.16f, lChica), 0.18f, 0.21f, colBlanco);
			AgregarLineaPlano(stCampo, PuntoGhersi(9.16f, lGol), PuntoGhersi(9.16f, lChica), 0.18f, 0.21f, colBlanco);
			AgregarLineaPlano(stCampo, PuntoGhersi(-9.16f, lChica), PuntoGhersi(9.16f, lChica), 0.18f, 0.21f, colBlanco);

			// Punto de penalti
			AgregarDiscoPlano(stCampo, PuntoGhersi(0.0f, s * (halfL - 11.0f)), 0.36f, 8, 0.22f, colBlanco);

			// Arco 3D de fútbol oficial (7.32m x 2.44m x 2.2m) con postes, travesaño y soportes
			ConstruirArcoFutbol3D(stEst, carasCol, s, halfL, colBlanco);
		}

		// 2C. Tribuna Principal Oeste (exacta Overture: uW en [-49..-71], uL en [-64..+46], techada + palco de prensa — destructible por módulos!)
		ConstruirTribunaRectaGhersi(
			"Estadio Olímpico Ghersi Páez · Tribuna Oeste",
			columnasTecho,
			uWFront: -49.0f, dirOutW: -1.0f,
			uLStart: -64.0f, uLEnd: 48.0f,
			numEscalones: 12, anchoEscalon: 1.85f, altoEscalon: 0.88f,
			conTecho: true,
			colAsientoA: colAsientoAmarillo, colAsientoB: colAsientoRojo,
			colConcreto: colConcreto, colConcretoOsc: colConcretoOsc,
			colFachada: colFachada, colTecho: colTecho, colAcero: colAcero);

		// Palco de Prensa / Cabina VIP encima de la Tribuna Principal Oeste + Letrero Oficial (destructible!)
		Vector2 palcoXZ = PuntoGhersi(-67.5f, -8.0f);
		float yPalco = _mundo.ObtenerAlturaSuelo(palcoXZ.X, palcoXZ.Y);
		{
			var stPalco = new SurfaceTool(); stPalco.Begin(Mesh.PrimitiveType.Triangles); var colPalco = new List<Vector3>(36);
			AgregarCajaEstructural(stPalco, colPalco, palcoXZ, 4.6f, 3.2f, 26.0f, yawGhersi, 12.2f, new Color(0.20f, 0.26f, 0.36f));
			RegistrarModuloDestructible("Estadio Olímpico Ghersi Páez · Palco de Prensa", stPalco, colPalco, _visEstructura, 240.0f, new Color(0.20f, 0.26f, 0.36f), colAsientoAmarillo, new Vector3(2.2f, 1.2f, 2.0f), dejarEscombro: false);
		}
		_nodoBase.AddChild(new Label3D
		{
			Text = "ESTADIO OLÍMPICO HERMANOS GHERSI PÁEZ\nARAGUA F.C. · MARACAY",
			FontSize = 60,
			OutlineSize = 12,
			Modulate = new Color(1.0f, 0.86f, 0.18f),
			Position = new Vector3(palcoXZ.X + GhersiAxisW.X * 18.0f, yPalco + 16.5f, palcoXZ.Y + GhersiAxisW.Y * 18.0f),
			Rotation = new Vector3(0.0f, Mathf.Atan2(GhersiAxisW.X, GhersiAxisW.Y), 0.0f),
			VisibilityRangeEnd = _visEstructura
		});

		// 2D. Tribuna Popular Este (exacta Overture: uW en [+49.5..+70.5], uL en [-46..+60], abierta al sol — destructible por módulos!)
		ConstruirTribunaRectaGhersi(
			"Estadio Olímpico Ghersi Páez · Tribuna Este",
			columnasTecho,
			uWFront: 49.5f, dirOutW: 1.0f,
			uLStart: -46.0f, uLEnd: 60.0f,
			numEscalones: 11, anchoEscalon: 1.90f, altoEscalon: 0.86f,
			conTecho: false,
			colAsientoA: colAsientoAmarillo, colAsientoB: colConcreto,
			colConcreto: colConcreto, colConcretoOsc: colConcretoOsc,
			colFachada: colFachada, colTecho: colTecho, colAcero: colAcero);

		// 2E. Bancas Técnicas (Local y Visitante) en la banda Oeste — destructibles!
		{
			var stB1 = new SurfaceTool(); stB1.Begin(Mesh.PrimitiveType.Triangles); var colB1 = new List<Vector3>(36);
			AgregarCajaEstructural(stB1, colB1, PuntoGhersi(-36.2f, -12.0f), 1.8f, 2.1f, 8.5f, yawGhersi, 0.0f, new Color(0.16f, 0.24f, 0.38f));
			RegistrarModuloDestructible("Estadio Ghersi · Banca Local", stB1, colB1, _visEstructura, 140.0f, new Color(0.16f, 0.24f, 0.38f), colConcreto, new Vector3(1.2f, 0.9f, 1.4f));

			var stB2 = new SurfaceTool(); stB2.Begin(Mesh.PrimitiveType.Triangles); var colB2 = new List<Vector3>(36);
			AgregarCajaEstructural(stB2, colB2, PuntoGhersi(-36.2f, 12.0f), 1.8f, 2.1f, 8.5f, yawGhersi, 0.0f, new Color(0.16f, 0.24f, 0.38f));
			RegistrarModuloDestructible("Estadio Ghersi · Banca Visitante", stB2, colB2, _visEstructura, 140.0f, new Color(0.16f, 0.24f, 0.38f), colConcreto, new Vector3(1.2f, 0.9f, 1.4f));
		}

		// 2F. Muro perimetral bajo en cabeceras Norte y Sur (destructibles por tramos!)
		for (int endSign = -1; endSign <= 1; endSign += 2)
		{
			float uLMuro = endSign * 92.5f;
			string cab = endSign < 0 ? "Norte" : "Sur";
			var stM1 = new SurfaceTool(); stM1.Begin(Mesh.PrimitiveType.Triangles); var colM1 = new List<Vector3>(36);
			AgregarMuroSegmento(stM1, colM1, PuntoGhersi(-46.0f, uLMuro), PuntoGhersi(-12.0f, uLMuro), 0.60f, 2.6f, colFachada);
			RegistrarModuloDestructible($"Estadio Ghersi · Muro Cabecera {cab} O", stM1, colM1, _visEstructura, 160.0f, colFachada, colConcretoOsc, new Vector3(2.0f, 1.0f, 0.8f));

			var stM2 = new SurfaceTool(); stM2.Begin(Mesh.PrimitiveType.Triangles); var colM2 = new List<Vector3>(36);
			AgregarMuroSegmento(stM2, colM2, PuntoGhersi(12.0f, uLMuro), PuntoGhersi(46.0f, uLMuro), 0.60f, 2.6f, colFachada);
			RegistrarModuloDestructible($"Estadio Ghersi · Muro Cabecera {cab} E", stM2, colM2, _visEstructura, 160.0f, colFachada, colConcretoOsc, new Vector3(2.0f, 1.0f, 0.8f));
		}

		// 2G. 4 Torres de Iluminación Olímpicas (36m de alto en las 4 esquinas del óvalo)
		Vector2[] posTorresGhersi =
		{
			PuntoGhersi(-54.0f, -76.0f), // NW
			PuntoGhersi(54.0f, -72.0f),  // NE
			PuntoGhersi(-54.0f, 72.0f),  // SW
			PuntoGhersi(54.0f, 76.0f),   // SE
		};
		foreach (var pt in posTorresGhersi)
		{
			torresLuz.Add((pt, (GhersiCentroXZ - pt).Normalized(), 36.0f));
		}

		// Compilar malla de campo/pista con colisión física al ras real del terreno (cero pies hundidos!) y estructura 3D
		FinalizarMallaEstadio("EstadioGhersi_CampoPista", stCampo, null, _visCampo, dobleCara: true, generarNormales: false, generarColisionDesdeMalla: true);
		FinalizarMallaEstadio("EstadioGhersi_Estructura", stEst, carasCol, _visEstructura, dobleCara: true, generarNormales: true);
	}

	private void ConstruirArcoFutbol3D(SurfaceTool st, List<Vector3> carasCol, int endSign, float halfL, Color colPoste)
	{
		float lGol = endSign * halfL;
		float lFondo = endSign * (halfL + 2.2f);
		float yawG = Mathf.Atan2(GhersiAxisL.X, GhersiAxisL.Y);

		Vector2 pIzq = PuntoGhersi(-3.66f, lGol);
		Vector2 pDer = PuntoGhersi(3.66f, lGol);
		Vector2 bIzq = PuntoGhersi(-3.66f, lFondo);
		Vector2 bDer = PuntoGhersi(3.66f, lFondo);

		// Postes verticales y travesaño
		AgregarCajaEstructural(st, carasCol, pIzq, 0.16f, 2.44f, 0.16f, yawG, 0.16f, colPoste);
		AgregarCajaEstructural(st, carasCol, pDer, 0.16f, 2.44f, 0.16f, yawG, 0.16f, colPoste);
		AgregarCajaEstructural(st, carasCol, PuntoGhersi(0.0f, lGol), 7.48f, 0.16f, 0.16f, yawG, 2.52f, colPoste);

		// Soportes traseros de la red
		AgregarCajaEstructural(st, null, bIzq, 0.12f, 2.15f, 0.12f, yawG, 0.16f, colPoste);
		AgregarCajaEstructural(st, null, bDer, 0.12f, 2.15f, 0.12f, yawG, 0.16f, colPoste);
		AgregarCajaEstructural(st, null, PuntoGhersi(0.0f, lFondo), 7.40f, 0.12f, 0.12f, yawG, 2.24f, colPoste);

		// Paneles sutiles de malla blanca (sin colisión para que los balones/jugadores entren al arco!)
		Color colRed = new Color(0.88f, 0.90f, 0.92f);
		float yPI = _mundo.ObtenerAlturaSuelo(pIzq.X, pIzq.Y) + 0.18f;
		float yPD = _mundo.ObtenerAlturaSuelo(pDer.X, pDer.Y) + 0.18f;
		float yBI = _mundo.ObtenerAlturaSuelo(bIzq.X, bIzq.Y) + 0.18f;
		float yBD = _mundo.ObtenerAlturaSuelo(bDer.X, bDer.Y) + 0.18f;
		// Fondo y techo de la red
		EmitQuad(st, new Vector3(bIzq.X, yBI, bIzq.Y), new Vector3(bDer.X, yBD, bDer.Y), new Vector3(bDer.X, yBD + 2.18f, bDer.Y), new Vector3(bIzq.X, yBI + 2.18f, bIzq.Y), colRed);
		EmitQuad(st, new Vector3(pIzq.X, yPI + 2.44f, pIzq.Y), new Vector3(pDer.X, yPD + 2.44f, pDer.Y), new Vector3(bDer.X, yBD + 2.18f, bDer.Y), new Vector3(bIzq.X, yBI + 2.18f, bIzq.Y), colRed);
	}

	private void ConstruirTribunaRectaGhersi(
		string nombreBase,
		List<(Vector3 basePos, float altura, float radio)> columnasTecho,
		float uWFront,
		float dirOutW,
		float uLStart,
		float uLEnd,
		int numEscalones,
		float anchoEscalon,
		float altoEscalon,
		bool conTecho,
		Color colAsientoA,
		Color colAsientoB,
		Color colConcreto,
		Color colConcretoOsc,
		Color colFachada,
		Color colTecho,
		Color colAcero)
	{
		const int tramos = 12;
		const float hFront = 1.45f;
		float depthTotal = numEscalones * anchoEscalon;
		float hBack = hFront + numEscalones * altoEscalon + 1.3f;
		float yawG = Mathf.Atan2(GhersiAxisL.X, GhersiAxisL.Y);

		for (int i = 0; i < tramos; i++)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			var carasCol = new List<Vector3>(260);

			float l0 = Mathf.Lerp(uLStart, uLEnd, (float)i / tramos);
			float l1 = Mathf.Lerp(uLStart, uLEnd, (float)(i + 1) / tramos);

			Vector2 aIn = PuntoGhersi(uWFront, l0);
			Vector2 bIn = PuntoGhersi(uWFront, l1);
			float yA = _mundo.ObtenerAlturaSuelo(aIn.X, aIn.Y);
			float yB = _mundo.ObtenerAlturaSuelo(bIn.X, bIn.Y);

			// Muro frontal bajo (con pasillos de bajada en tramos 2, 6, 9)
			bool pasillo = (i == 2 || i == 6 || i == 9);
			if (!pasillo)
			{
				EmitQuadCol(st, carasCol,
					new Vector3(aIn.X, yA - 0.5f, aIn.Y),
					new Vector3(bIn.X, yB - 0.5f, bIn.Y),
					new Vector3(bIn.X, yB + hFront, bIn.Y),
					new Vector3(aIn.X, yA + hFront, aIn.Y),
					colConcretoOsc);
			}

			// Gradas escalonadas caminables con colisión real
			for (int e = 0; e < numEscalones; e++)
			{
				float w0 = uWFront + dirOutW * (e * anchoEscalon);
				float w1 = uWFront + dirOutW * ((e + 1) * anchoEscalon);
				float yStepA = yA + hFront + e * altoEscalon;
				float yStepB = yB + hFront + e * altoEscalon;
				float yNextA = yStepA + altoEscalon;
				float yNextB = yStepB + altoEscalon;

				Vector2 p00 = PuntoGhersi(w0, l0);
				Vector2 p10 = PuntoGhersi(w0, l1);
				Vector2 p01 = PuntoGhersi(w1, l0);
				Vector2 p11 = PuntoGhersi(w1, l1);

				Color colTread = (e % 3 == 0) ? colAsientoA : ((e % 3 == 1) ? colAsientoB : colConcreto);
				EmitQuadCol(st, carasCol,
					new Vector3(p00.X, yStepA, p00.Y),
					new Vector3(p10.X, yStepB, p10.Y),
					new Vector3(p11.X, yStepB, p11.Y),
					new Vector3(p01.X, yStepA, p01.Y),
					colTread);

				if (e < numEscalones - 1)
				{
					EmitQuadCol(st, carasCol,
						new Vector3(p01.X, yStepA, p01.Y),
						new Vector3(p11.X, yStepB, p11.Y),
						new Vector3(p11.X, yNextB, p11.Y),
						new Vector3(p01.X, yNextA, p01.Y),
						colConcretoOsc);
				}
			}

			// Fachada trasera (portales de entrada abiertos abajo en tramos pares)
			float wBack = uWFront + dirOutW * depthTotal;
			Vector2 oA = PuntoGhersi(wBack, l0);
			Vector2 oB = PuntoGhersi(wBack, l1);
			bool portal = (i == 2 || i == 5 || i == 6 || i == 9);
			float yBotFach = portal ? 4.2f : -0.8f;

			EmitQuadCol(st, carasCol,
				new Vector3(oB.X, yB + yBotFach, oB.Y),
				new Vector3(oA.X, yA + yBotFach, oA.Y),
				new Vector3(oA.X, yA + hBack, oA.Y),
				new Vector3(oB.X, yB + hBack, oB.Y),
				colFachada);

			// Techo en voladizo (Tribuna Principal Oeste)
			if (conTecho)
			{
				float hRoofIn = hBack + 3.6f;
				float hRoofOut = hBack + 2.0f;
				Vector2 rInA = PuntoGhersi(uWFront + dirOutW * 2.0f, l0);
				Vector2 rInB = PuntoGhersi(uWFront + dirOutW * 2.0f, l1);
				Vector2 rOutA = PuntoGhersi(wBack + dirOutW * 1.4f, l0);
				Vector2 rOutB = PuntoGhersi(wBack + dirOutW * 1.4f, l1);

				EmitQuadCol(st, carasCol,
					new Vector3(rInA.X, yA + hRoofIn, rInA.Y),
					new Vector3(rInB.X, yB + hRoofIn, rInB.Y),
					new Vector3(rOutB.X, yB + hRoofOut, rOutB.Y),
					new Vector3(rOutA.X, yA + hRoofOut, rOutA.Y),
					colTecho);
				EmitQuad(st,
					new Vector3(rOutA.X, yA + hRoofOut - 0.35f, rOutA.Y),
					new Vector3(rOutB.X, yB + hRoofOut - 0.35f, rOutB.Y),
					new Vector3(rInB.X, yB + hRoofIn - 0.35f, rInB.Y),
					new Vector3(rInA.X, yA + hRoofIn - 0.35f, rInA.Y),
					colAcero);
				// Cenefa amarilla-roja Aragua FC
				EmitQuad(st,
					new Vector3(rInA.X, yA + hRoofIn - 0.85f, rInA.Y),
					new Vector3(rInB.X, yB + hRoofIn - 0.85f, rInB.Y),
					new Vector3(rInB.X, yB + hRoofIn, rInB.Y),
					new Vector3(rInA.X, yA + hRoofIn, rInA.Y),
					colAsientoA);

				if (i % 2 == 0)
				{
					Vector2 colPos = PuntoGhersi(wBack - dirOutW * 1.0f, l0);
					AgregarCajaEstructural(st, null, colPos, 0.62f, (hRoofOut - hBack) + 1.6f, 0.62f, yawG, hBack - 1.2f, colAcero);
				}
			}

			// Tapas laterales (Norte y Sur) unidas a los módulos extremos
			if (i == 0 || i == tramos - 1)
			{
				float lCap = i == 0 ? uLStart : uLEnd;
				Vector2 cIn = PuntoGhersi(uWFront, lCap);
				Vector2 cOut = PuntoGhersi(uWFront + dirOutW * depthTotal, lCap);
				float yC = _mundo.ObtenerAlturaSuelo(cIn.X, cIn.Y);
				EmitTriCol(st, carasCol,
					new Vector3(cIn.X, yC - 0.5f, cIn.Y),
					new Vector3(cOut.X, yC - 0.5f, cOut.Y),
					new Vector3(cOut.X, yC + hBack, cOut.Y),
					colFachada);
				EmitTriCol(st, carasCol,
					new Vector3(cIn.X, yC - 0.5f, cIn.Y),
					new Vector3(cOut.X, yC + hBack, cOut.Y),
					new Vector3(cIn.X, yC + hFront, cIn.Y),
					colFachada);
			}

			RegistrarModuloDestructible($"{nombreBase} #{i + 1}", st, carasCol, _visEstructura, 440.0f, colFachada, colAsientoA, new Vector3(2.9f, 1.5f, 2.0f));
		}
	}

	// =========================================================================
	// 3. TORRES DE ILUMINACIÓN + PILARES EN MULTIMESH (3 DRAW CALLS TOTALES!)
	// =========================================================================
	private void ConstruirTorresIluminacionYColumnasMultiMesh(
		List<(Vector2 posXZ, Vector2 lookDir, float altura)> torresLuz,
		List<(Vector3 basePos, float altura, float radio)> columnasTecho)
	{
		var matMastil = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.54f, 0.57f, 0.62f),
			Metallic = 0.62f,
			Roughness = 0.44f
		};
		var matMarcoLuz = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.22f, 0.25f, 0.30f),
			Metallic = 0.55f,
			Roughness = 0.48f
		};

		var tfMastiles = new List<Transform3D>(torresLuz.Count);
		var tfMarcos = new List<Transform3D>(torresLuz.Count);
		var tfPaneles = new List<Transform3D>(torresLuz.Count);

		for (int i = 0; i < torresLuz.Count; i++)
		{
			var (pt, lookDir, alt) = torresLuz[i];
			float y = _mundo.ObtenerAlturaSuelo(pt.X, pt.Y);
			float yaw = Mathf.Atan2(lookDir.X, lookDir.Y);

			// Mástil cónico de acero
			tfMastiles.Add(new Transform3D(
				Basis.FromScale(new Vector3(1.0f, alt, 1.0f)),
				new Vector3(pt.X, y + alt * 0.5f, pt.Y)));

			// Cabezal de reflectores inclinado hacia el campo
			Basis bHead = Basis.FromEuler(new Vector3(Mathf.DegToRad(24.0f), yaw, 0.0f));
			Vector3 posHead = new Vector3(pt.X, y + alt + 1.2f, pt.Y);
			tfMarcos.Add(new Transform3D(bHead, posHead));
			tfPaneles.Add(new Transform3D(bHead, posHead + bHead.Z * 0.34f));

			// Cada torre de luz tiene su propio StaticBody3D destructible!
			string nomTorre = i < 6 ? $"Estadio Colmenares · Torre Luz #{i + 1}" : $"Estadio Ghersi · Torre Luz #{i - 5}";
			var torreBody = new StaticBody3D
			{
				Name = $"TorreLuzEstadio_{i}",
				Position = new Vector3(pt.X, y + alt * 0.5f, pt.Y)
			};
			torreBody.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.95f, Height = alt } });
			_nodoBase.AddChild(torreBody);

			int idxMod = _modulosDest.Count;
			torreBody.SetMeta("is_estadio_destructible", true);
			torreBody.SetMeta("estadio_mod_idx", idxMod);
			torreBody.SetMeta("estadio_nombre", nomTorre);
			_modulosDest.Add(new ModuloEstadioDestructible
			{
				Indice = idxMod,
				Nombre = nomTorre,
				Centro = new Vector3(pt.X, y + 6.0f, pt.Y),
				RadioAprox = 2.8f,
				Vida = 200.0f,
				VidaMax = 200.0f,
				EsTorreLuz = true,
				IndiceMmTorre = i,
				AlturaTorre = alt,
				PosBaseTorre = new Vector3(pt.X, y, pt.Y),
				ColorEscombroA = new Color(0.54f, 0.57f, 0.62f),
				ColorEscombroB = new Color(1.0f, 0.94f, 0.72f),
				TamEscombroBase = new Vector3(0.9f, 5.5f, 0.9f),
				DejarMontonEscombro = false,
				Body = torreBody
			});
			_totalModulosIntactos++;
		}

		_mmTorresMastil = AgregarMultiMesh("Estadios_TorresMastil_MM",
			new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.92f, Height = 1.0f, RadialSegments = 8 },
			matMastil, tfMastiles, _visEstructura);

		_mmTorresMarco = AgregarMultiMesh("Estadios_TorresMarco_MM",
			new BoxMesh { Size = new Vector3(9.4f, 4.6f, 0.55f) },
			matMarcoLuz, tfMarcos, _visEstructura);

		_mmTorresReflectores = AgregarMultiMesh("Estadios_TorresReflectores_MM",
			new BoxMesh { Size = new Vector3(8.6f, 3.8f, 0.24f) },
			_matReflectores, tfPaneles, _visEstructura);

		if (columnasTecho.Count > 0)
		{
			var tfCols = new List<Transform3D>(columnasTecho.Count);
			foreach (var (basePos, altura, radio) in columnasTecho)
			{
				tfCols.Add(new Transform3D(
					Basis.FromScale(new Vector3(radio * 2.0f, altura, radio * 2.0f)),
					basePos + new Vector3(0.0f, altura * 0.5f, 0.0f)));
			}
			AgregarMultiMesh("Estadios_ColumnasTecho_MM",
				new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1.0f, RadialSegments = 8 },
				matMastil, tfCols, _visDetalle);
		}
	}

	// =========================================================================
	// SISTEMA DE DESTRUCCIÓN REAL DE AMBOS ESTADIOS (BALAS, C-4, RPG, TANQUE T-72)
	// =========================================================================
	public bool DanarModuloPorCollider(Node collider, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (collider == null || !collider.HasMeta("estadio_mod_idx")) return false;
		int idx = (int)collider.GetMeta("estadio_mod_idx");
		return DanarModulo(idx, dano, dirImpulso, gestor);
	}

	public bool DanarModulo(int idx, float dano, Vector3 dirImpulso, GestorDestruccion gestor = null)
	{
		if (idx < 0 || idx >= _modulosDest.Count) return false;
		var m = _modulosDest[idx];
		if (m.Destruido) return false;

		m.Vida -= dano;
		var g = gestor ?? _mundo?.Gestor;
		g?.CrearPuffVfx(
			m.Centro,
			Vector3.Up * 1.8f + (dirImpulso.LengthSquared() > 0.01f ? dirImpulso.Normalized() : Vector3.Up) * 2.2f,
			0.45f, 1.85f, 0.45f, new Color(0.78f, 0.74f, 0.68f, 0.80f), false);

		if (!m.EsDanadoVisual && m.Vida > 0.0f && m.Vida <= m.VidaMax * 0.68f && m.MeshInst != null && IsInstanceValid(m.MeshInst))
		{
			m.EsDanadoVisual = true;
			m.MeshInst.MaterialOverride = _matEstadioDanado;
		}

		if (m.Vida <= 0.0f)
		{
			DestruirModulo(m, dirImpulso, g);
			return true;
		}
		return false;
	}

	public int AplicarExplosion(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor = null)
	{
		if (_modulosDest.Count == 0) return 0;
		int derribados = 0;

		for (int i = 0; i < _modulosDest.Count; i++)
		{
			var m = _modulosDest[i];
			if (m.Destruido) continue;
			float rEfectivo = radio + m.RadioAprox;
			float dSq = m.Centro.DistanceSquaredTo(centro);
			if (dSq > rEfectivo * rEfectivo) continue;

			float d = Mathf.Sqrt(dSq);
			float dAdj = Mathf.Max(0.0f, d - m.RadioAprox * 0.72f);
			if (dAdj > radio + 1.8f) continue;

			float factor = Mathf.Clamp(1.0f - (dAdj / Mathf.Max(1.0f, radio + 1.8f)) * 0.68f, 0.25f, 1.0f);
			Vector3 dir = m.Centro - centro;
			dir.Y = 0.42f;
			dir = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Up;
			if (DanarModulo(i, danoMax * factor, dir * Mathf.Clamp(fuerzaImpulso * 0.52f, 8.0f, 22.0f), gestor))
			{
				derribados++;
			}
		}
		return derribados;
	}

	private void DestruirModulo(ModuloEstadioDestructible m, Vector3 impulso, GestorDestruccion gestor)
	{
		m.Destruido = true;
		_totalModulosIntactos = Math.Max(0, _totalModulosIntactos - 1);

		if (m.EsTorreLuz && m.IndiceMmTorre >= 0)
		{
			// Mantener Origin en su sitio al escalar a 0 para no deformar AABB del MultiMesh
			if (_mmTorresMastil != null) _mmTorresMastil.SetInstanceTransform(m.IndiceMmTorre, new Transform3D(Basis.FromScale(Vector3.Zero), m.PosBaseTorre));
			if (_mmTorresMarco != null) _mmTorresMarco.SetInstanceTransform(m.IndiceMmTorre, new Transform3D(Basis.FromScale(Vector3.Zero), m.PosBaseTorre));
			if (_mmTorresReflectores != null) _mmTorresReflectores.SetInstanceTransform(m.IndiceMmTorre, new Transform3D(Basis.FromScale(Vector3.Zero), m.PosBaseTorre));
		}

		if (m.Body != null && IsInstanceValid(m.Body))
		{
			m.Body.QueueFree();
			m.Body = null;
			m.MeshInst = null;
		}

		gestor?.Audio?.ReproducirImpacto();
		Vector3 dirBase = impulso.LengthSquared() > 0.2f ? impulso.Normalized() : Vector3.Up;

		// Gran nube de polvo y fuego de demolición
		for (int k = 0; k < 4; k++)
		{
			Vector3 jitter = new Vector3((float)GD.RandRange(-2.5, 2.5), (float)GD.RandRange(0.5, 4.0), (float)GD.RandRange(-2.5, 2.5));
			gestor?.CrearPuffVfx(m.Centro + jitter, (dirBase * 3.5f) + Vector3.Up * (float)GD.RandRange(2.0, 5.5), 1.4f, 4.6f, 1.45f,
				k == 0 ? new Color(1.0f, 0.72f, 0.24f, 0.88f) : new Color(0.68f, 0.64f, 0.58f, 0.82f), k == 0);
		}

		// Montón bajo de escombro no-bloqueante (permite que el T-72 entre directo al campo!)
		if (m.DejarMontonEscombro)
		{
			float ySuelo = _mundo.ObtenerAlturaSuelo(m.Centro.X, m.Centro.Z);
			var monton = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(Mathf.Clamp(m.RadioAprox * 0.95f, 3.0f, 8.5f), 0.36f, Mathf.Clamp(m.RadioAprox * 0.70f, 2.2f, 6.0f)) },
				MaterialOverride = _matEscombroConcreto,
				Position = new Vector3(m.Centro.X, ySuelo + 0.14f, m.Centro.Z),
				Rotation = new Vector3(0.0f, (float)GD.RandRange(-0.4, 0.4), 0.0f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = _visDetalle
			};
			_nodoBase.AddChild(monton);
		}

		// Escombros físicos voladores (RigidBody3D con gravedad y rotación real, auto-limpieza en 9.0s)
		int numChunks = m.EsTorreLuz ? 4 : (_esMovil ? 4 : 6);
		var matA = new StandardMaterial3D { AlbedoColor = m.ColorEscombroA, Roughness = 0.88f };
		var matB = new StandardMaterial3D { AlbedoColor = m.ColorEscombroB, Roughness = 0.72f };
		for (int c = 0; c < numChunks; c++)
		{
			float esc = (float)GD.RandRange(0.62, 1.18);
			Vector3 sz = m.TamEscombroBase * esc;
			var rb = new RigidBody3D
			{
				Mass = m.EsTorreLuz ? 120.0f : 95.0f,
				Position = m.Centro + new Vector3((float)GD.RandRange(-2.6, 2.6), (float)GD.RandRange(-1.0, 3.2), (float)GD.RandRange(-2.6, 2.6)),
				Rotation = new Vector3((float)GD.RandRange(-0.5, 0.5), (float)GD.RandRange(0, Mathf.Tau), (float)GD.RandRange(-0.5, 0.5)),
				CollisionLayer = 0,
				CollisionMask = 1
			};
			rb.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = sz },
				MaterialOverride = (c % 2 == 0) ? matA : matB
			});
			rb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz * 0.9f } });
			AddChild(rb);

			Vector3 spread = new Vector3((float)GD.RandRange(-0.7, 0.7), (float)GD.RandRange(0.35, 0.95), (float)GD.RandRange(-0.7, 0.7));
			rb.ApplyCentralImpulse((dirBase + spread).Normalized() * (float)GD.RandRange(7.5, 16.5) * rb.Mass * 0.55f);
			rb.ApplyTorqueImpulse(new Vector3((float)GD.RandRange(-90, 90), (float)GD.RandRange(-90, 90), (float)GD.RandRange(-90, 90)));

			GetTree().CreateTimer(9.0).Timeout += () =>
			{
				if (IsInstanceValid(rb)) rb.QueueFree();
			};
		}
	}

	private void RegistrarModuloDestructible(string nombre, SurfaceTool st, List<Vector3> carasCol, float visRange, float vidaMax, Color colA, Color colB, Vector3 tamEsc, bool dejarEscombro = true)
	{
		if (carasCol == null || carasCol.Count < 3) return;
		st.GenerateNormals();
		ArrayMesh mesh = st.Commit();

		Vector3 sum = Vector3.Zero;
		Vector3 minV = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
		Vector3 maxV = new Vector3(float.MinValue, float.MinValue, float.MinValue);
		for (int i = 0; i < carasCol.Count; i++)
		{
			Vector3 v = carasCol[i];
			sum += v;
			minV = minV.Min(v);
			maxV = maxV.Max(v);
		}
		Vector3 centro = sum / carasCol.Count;
		float radio = Mathf.Max(2.2f, (maxV - minV).Length() * 0.5f);

		int idx = _modulosDest.Count;
		var body = new StaticBody3D { Name = $"EstadioMod_{idx}" };
		body.SetMeta("is_estadio_destructible", true);
		body.SetMeta("estadio_mod_idx", idx);
		body.SetMeta("estadio_nombre", nombre);
		_nodoBase.AddChild(body);

		var mi = new MeshInstance3D
		{
			Name = $"EstadioMod_{idx}_Mesh",
			Mesh = mesh,
			MaterialOverride = _matEstadioBase,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visRange
		};
		body.AddChild(mi);

		var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
		shape.SetFaces(carasCol.ToArray());
		body.AddChild(new CollisionShape3D { Name = $"EstadioMod_{idx}_Col", Shape = shape });

		_modulosDest.Add(new ModuloEstadioDestructible
		{
			Indice = idx,
			Nombre = nombre,
			Centro = centro,
			RadioAprox = radio,
			Vida = vidaMax,
			VidaMax = vidaMax,
			ColorEscombroA = colA,
			ColorEscombroB = colB,
			TamEscombroBase = tamEsc,
			DejarMontonEscombro = dejarEscombro,
			Body = body,
			MeshInst = mi
		});
		_totalModulosIntactos++;
	}

	private void RegistrarModuloStaticBodyExistente(string nombre, StaticBody3D body, Vector3 centro, float radio, float vidaMax, Color colA, Color colB, Vector3 tamEsc)
	{
		if (body == null) return;
		int idx = _modulosDest.Count;
		body.SetMeta("is_estadio_destructible", true);
		body.SetMeta("estadio_mod_idx", idx);
		body.SetMeta("estadio_nombre", nombre);
		_modulosDest.Add(new ModuloEstadioDestructible
		{
			Indice = idx,
			Nombre = nombre,
			Centro = centro,
			RadioAprox = radio,
			Vida = vidaMax,
			VidaMax = vidaMax,
			ColorEscombroA = colA,
			ColorEscombroB = colB,
			TamEscombroBase = tamEsc,
			DejarMontonEscombro = true,
			Body = body
		});
		_totalModulosIntactos++;
	}

	// =========================================================================
	// HELPERS GEOMÉTRICOS (SurfaceTool + MultiMesh optimizados)
	// =========================================================================
	private void FinalizarMallaEstadio(string nombre, SurfaceTool st, List<Vector3> carasCol, float visRange, bool dobleCara, bool generarNormales = true, bool generarColisionDesdeMalla = false)
	{
		if (generarNormales) st.GenerateNormals();
		ArrayMesh mesh = st.Commit();
		var mat = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.90f,
			Metallic = 0.0f,
			CullMode = dobleCara ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back
		};

		var body = new StaticBody3D { Name = nombre };
		if (generarColisionDesdeMalla) body.SetMeta("is_road_surface", true);
		_nodoBase.AddChild(body);
		body.AddChild(new MeshInstance3D
		{
			Name = nombre + "_Mesh",
			Mesh = mesh,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visRange
		});

		if (carasCol != null && carasCol.Count >= 3)
		{
			var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
			shape.SetFaces(carasCol.ToArray());
			body.AddChild(new CollisionShape3D { Name = nombre + "_Col", Shape = shape });
		}
		else if (generarColisionDesdeMalla)
		{
			var faces = mesh.GetFaces();
			if (faces != null && faces.Length >= 3)
			{
				var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
				shape.SetFaces(faces);
				body.AddChild(new CollisionShape3D { Name = nombre + "_Col", Shape = shape });
				_mundo?.CuerposSuperficieSuelo.Add(body);
			}
		}
	}

	private MultiMesh AgregarMultiMesh(string nombre, Mesh mesh, Material mat, List<Transform3D> transforms, float visRange)
	{
		if (transforms == null || transforms.Count == 0) return null;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = mesh,
			InstanceCount = transforms.Count
		};
		for (int i = 0; i < transforms.Count; i++)
		{
			mm.SetInstanceTransform(i, transforms[i]);
		}
		_nodoBase.AddChild(new MultiMeshInstance3D
		{
			Name = nombre,
			Multimesh = mm,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visRange
		});
		return mm;
	}

	private Vector3 P3(Vector2 xz, float yOff)
	{
		// Rebajar elevaciones visuales viejas (0.15..0.24m) a ras del terreno (0.025..0.045m) para cero pies hundidos
		float yAdj = yOff <= 0.25f ? Mathf.Lerp(0.024f, 0.044f, Mathf.Clamp((yOff - 0.14f) / 0.10f, 0.0f, 1.0f)) : (yOff - 0.15f);
		return new Vector3(xz.X, _mundo.ObtenerAlturaSuelo(xz.X, xz.Y) + yAdj, xz.Y);
	}

	private void EmitTriPlano(SurfaceTool st, Vector2 a, Vector2 b, Vector2 c, float yOff, Color col)
	{
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(P3(a, yOff));
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(P3(b, yOff));
		st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(P3(c, yOff));
	}

	private void EmitQuadPlano(SurfaceTool st, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float yOff, Color col)
	{
		float lenU = Mathf.Max(a.DistanceTo(b), d.DistanceTo(c));
		float lenV = Mathf.Max(a.DistanceTo(d), b.DistanceTo(c));
		int nu = Mathf.Clamp(Mathf.CeilToInt(lenU / 5.0f), 1, 18);
		int nv = Mathf.Clamp(Mathf.CeilToInt(lenV / 5.0f), 1, 18);
		if (nu == 1 && nv == 1)
		{
			EmitQuad(st, P3(a, yOff), P3(b, yOff), P3(c, yOff), P3(d, yOff), col);
			return;
		}
		var grid = new Vector3[(nu + 1) * (nv + 1)];
		for (int iv = 0; iv <= nv; iv++)
		{
			float fv = iv / (float)nv;
			Vector2 pL = a.Lerp(d, fv);
			Vector2 pR = b.Lerp(c, fv);
			for (int iu = 0; iu <= nu; iu++)
			{
				float fu = iu / (float)nu;
				grid[iv * (nu + 1) + iu] = P3(pL.Lerp(pR, fu), yOff);
			}
		}
		for (int iv = 0; iv < nv; iv++)
		{
			for (int iu = 0; iu < nu; iu++)
			{
				EmitQuad(st,
					grid[iv * (nu + 1) + iu],
					grid[iv * (nu + 1) + iu + 1],
					grid[(iv + 1) * (nu + 1) + iu + 1],
					grid[(iv + 1) * (nu + 1) + iu],
					col);
			}
		}
	}

	private void AgregarLineaPlano(SurfaceTool st, Vector2 a, Vector2 b, float ancho, float yOff, Color col)
	{
		Vector2 diff = b - a;
		float len = diff.Length();
		if (len < 0.1f) return;
		Vector2 right = new Vector2(-diff.Y, diff.X) / len * (ancho * 0.5f);
		EmitQuadPlano(st, a - right, a + right, b + right, b - right, yOff, col);
	}

	private void AgregarQuadRotadoPlano(SurfaceTool st, Vector2 c, float w, float l, float yaw, float yOff, Color col)
	{
		float sin = Mathf.Sin(yaw), cos = Mathf.Cos(yaw);
		Vector2 rx = new Vector2(cos, -sin) * (w * 0.5f);
		Vector2 rz = new Vector2(sin, cos) * (l * 0.5f);
		EmitQuadPlano(st, c - rx - rz, c + rx - rz, c + rx + rz, c - rx + rz, yOff, col);
	}

	private void AgregarDiscoPlano(SurfaceTool st, Vector2 c, float r, int segs, float yOff, Color col)
	{
		for (int i = 0; i < segs; i++)
		{
			float a0 = (float)i / segs * Mathf.Tau;
			float a1 = (float)(i + 1) / segs * Mathf.Tau;
			Vector2 p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
			Vector2 p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
			EmitTriPlano(st, c, p1, p0, yOff, col);
		}
	}

	private void AgregarAnilloPlano(SurfaceTool st, Vector2 c, float r, float grosor, int segs, float yOff, Color col)
	{
		float r0 = Mathf.Max(0.1f, r - grosor * 0.5f);
		float r1 = r + grosor * 0.5f;
		for (int i = 0; i < segs; i++)
		{
			float a0 = (float)i / segs * Mathf.Tau;
			float a1 = (float)(i + 1) / segs * Mathf.Tau;
			Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
			Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
			EmitQuadPlano(st, c + d0 * r0, c + d1 * r0, c + d1 * r1, c + d0 * r1, yOff, col);
		}
	}

	private void AgregarConoPlano(SurfaceTool st, Vector2 c, float r, float yBaseOff, float yTopOff, int segs, Color col)
	{
		Vector3 top = P3(c, yTopOff);
		for (int i = 0; i < segs; i++)
		{
			float a0 = (float)i / segs * Mathf.Tau;
			float a1 = (float)(i + 1) / segs * Mathf.Tau;
			Vector3 p0 = P3(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, yBaseOff);
			Vector3 p1 = P3(c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r, yBaseOff);
			Vector3 n = (p1 - top).Cross(p0 - top).Normalized();
			if (n.LengthSquared() < 1e-6f) n = Vector3.Up;
			st.SetColor(col); st.SetNormal(n); st.AddVertex(top);
			st.SetColor(col); st.SetNormal(n); st.AddVertex(p1);
			st.SetColor(col); st.SetNormal(n); st.AddVertex(p0);
		}
	}

	private void AgregarMuroSegmento(SurfaceTool st, List<Vector3> col, Vector2 a, Vector2 b, float grosor, float altura, Color c)
		=> AgregarMuroSegmentoElevado(st, col, a, b, grosor, -0.45f, altura, c);

	private void AgregarMuroSegmentoElevado(SurfaceTool st, List<Vector3> col, Vector2 a, Vector2 b, float grosor, float yRelBot, float yRelTop, Color c)
	{
		Vector2 diff = b - a;
		float len = diff.Length();
		if (len < 0.2f) return;
		Vector2 right = new Vector2(-diff.Y, diff.X) / len * (grosor * 0.5f);
		float yA = _mundo.ObtenerAlturaSuelo(a.X, a.Y);
		float yB = _mundo.ObtenerAlturaSuelo(b.X, b.Y);

		Vector3 aL0 = new Vector3(a.X - right.X, yA + yRelBot, a.Y - right.Y);
		Vector3 aR0 = new Vector3(a.X + right.X, yA + yRelBot, a.Y + right.Y);
		Vector3 bL0 = new Vector3(b.X - right.X, yB + yRelBot, b.Y - right.Y);
		Vector3 bR0 = new Vector3(b.X + right.X, yB + yRelBot, b.Y + right.Y);

		Vector3 aL1 = new Vector3(a.X - right.X, yA + yRelTop, a.Y - right.Y);
		Vector3 aR1 = new Vector3(a.X + right.X, yA + yRelTop, a.Y + right.Y);
		Vector3 bL1 = new Vector3(b.X - right.X, yB + yRelTop, b.Y - right.Y);
		Vector3 bR1 = new Vector3(b.X + right.X, yB + yRelTop, b.Y + right.Y);

		EmitQuadCol(st, col, aL0, bL0, bL1, aL1, c);
		EmitQuadCol(st, col, bR0, aR0, aR1, bR1, c);
		EmitQuadCol(st, col, aL1, bL1, bR1, aR1, c);
	}

	private void AgregarCajaEstructural(SurfaceTool st, List<Vector3> col, Vector2 centro, float w, float h, float l, float yaw, float yRelBase, Color c)
	{
		float sin = Mathf.Sin(yaw), cos = Mathf.Cos(yaw);
		Vector2 rx = new Vector2(cos, -sin) * (w * 0.5f);
		Vector2 rz = new Vector2(sin, cos) * (l * 0.5f);
		float y0 = _mundo.ObtenerAlturaSuelo(centro.X, centro.Y) + yRelBase;
		float y1 = y0 + h;

		Vector2 p0 = centro - rx - rz;
		Vector2 p1 = centro + rx - rz;
		Vector2 p2 = centro + rx + rz;
		Vector2 p3 = centro - rx + rz;

		Vector3 b0 = new Vector3(p0.X, y0, p0.Y), b1 = new Vector3(p1.X, y0, p1.Y), b2 = new Vector3(p2.X, y0, p2.Y), b3 = new Vector3(p3.X, y0, p3.Y);
		Vector3 t0 = new Vector3(p0.X, y1, p0.Y), t1 = new Vector3(p1.X, y1, p1.Y), t2 = new Vector3(p2.X, y1, p2.Y), t3 = new Vector3(p3.X, y1, p3.Y);

		EmitQuadCol(st, col, b0, b1, t1, t0, c);
		EmitQuadCol(st, col, b1, b2, t2, t1, c);
		EmitQuadCol(st, col, b2, b3, t3, t2, c);
		EmitQuadCol(st, col, b3, b0, t0, t3, c);
		EmitQuadCol(st, col, t0, t1, t2, t3, c);
	}

	private static void EmitQuad(SurfaceTool st, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color col)
	{
		Vector3 n = (v1 - v0).Cross(v2 - v0).Normalized();
		if (n.LengthSquared() < 1e-6f) n = Vector3.Up;
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v0);
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v1);
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v2);
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v0);
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v2);
		st.SetColor(col); st.SetNormal(n); st.AddVertex(v3);
	}

	private static void EmitQuadCol(SurfaceTool st, List<Vector3> col, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color c)
	{
		EmitQuad(st, v0, v1, v2, v3, c);
		if (col != null)
		{
			col.Add(v0); col.Add(v1); col.Add(v2);
			col.Add(v0); col.Add(v2); col.Add(v3);
		}
	}

	private static void EmitTriCol(SurfaceTool st, List<Vector3> col, Vector3 v0, Vector3 v1, Vector3 v2, Color c)
	{
		Vector3 n = (v1 - v0).Cross(v2 - v0).Normalized();
		if (n.LengthSquared() < 1e-6f) n = Vector3.Up;
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v0);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v1);
		st.SetColor(c); st.SetNormal(n); st.AddVertex(v2);
		if (col != null)
		{
			col.Add(v0); col.Add(v1); col.Add(v2);
		}
	}
}

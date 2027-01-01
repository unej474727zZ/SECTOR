using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Motor de Desastres Catastróficos para Clima Extremo de Maracay Destructible (Sector 5):
/// - Terremoto M 8.6 + Falla Sísmica Abierta (abre el asfalto y terreno 22m hacia abajo y se traga
///   edificios enteros/a medias/desarmados, carros, motos, parque, árboles, postes y civiles visibles dentro del abismo).
/// - Incendios Urbanos al Azar (focos múltiples 3D con llamas, humo, brasas, luz dinámica e ignición de árboles/carros).
/// - Meteorito Catastrófico (alarma civil + sirenas ElevenLabs + voz TTS + pantalla holográfica 3D flotante delante del avatar
///   con procedencia, cuenta regresiva, calle y coordenadas GPS exactas + caída en el cielo + impacto masivo + cráter real,
///   garantizando 100% inmunidad letal para el jugador).
/// - Eclipse Solar Total (Luna cubriendo el Sol en vivo + Anillo de Diamante + Corona Solar + horizonte crepuscular 360° +
///   estrellas de día + caída térmica -7.5°C + alumbrado público automático + grillos nocturnos).
/// - Caos Frenético de Multitud (civiles corriendo desesperados y gritando por toda la ciudad).
/// </summary>
public partial class DesastresCatastroficosMaracay : Node3D
{
	private Mundo _mundo;
	private ClimaMaracay _clima;
	private ClimaExtremoMaracay _extremo;
	private bool _esMovil;
	private float _tiempo = 0.0f;

	// Pantalla holográfica 3D flotante delante del avatar
	private PantallaAlertaDesastre3D _pantallaAlerta;

	// ===== 1. TERREMOTO & FALLA ABISMAL =====
	public bool TerremotoActivo { get; private set; } = false;
	public bool GrietaAbierta => _grietaActiva && _grietaAnchoActual > 0.25f;
	public float IntensidadSismo { get; private set; } = 0.0f;

	private bool _grietaActiva = false;
	private Vector2 _grietaA = Vector2.Zero;
	private Vector2 _grietaB = Vector2.Zero;
	private float _grietaAnchoActual = 0.0f;
	private float _grietaAnchoObj = 7.2f; // mitad del ancho (~14.4m total abierta!)
	private float _grietaSueloY = 0.0f;
	private Node3D _fallaRaiz;
	private MeshInstance3D _fallaParedesMesh;
	private MeshInstance3D _fallaFondoMesh;
	private Node3D _fallaEscombrosContenedor;
	private float _timerReplica = 0.0f;
	private float _timerTragarEntidades = 0.0f;
	private float _timerPolvoGrieta = 0.0f;
	private readonly HashSet<int> _edificiosProcesadosSismo = new();

	private sealed class EdificioTragado
	{
		public EdificioDestructible Nodo;
		public Vector3 PosInicial;
		public Vector3 EjeInclinacion;
		public float ProfundidadObj;
		public float AnguloObjRad;
		public float Progreso;
		public float Velocidad;
		public bool Parcial;
	}
	private readonly List<EdificioTragado> _edificiosTragados = new();

	private sealed class VehiculoTragado
	{
		public RigidBody3D Nodo;
	}
	private readonly List<VehiculoTragado> _vehiculosTragados = new();
	private readonly HashSet<ulong> _idsVehiculosTragados = new();

	// ===== 2. INCENDIOS URBANOS AL AZAR =====
	public bool IncendiosActivos { get; private set; } = false;
	public int FocosIncendioActivos => _focosIncendio.Count;

	private sealed class FocoIncendio3D
	{
		public Vector3 Pos;
		public float Radio;
		public float Edad;
		public float Duracion;
		public float AcumHumo;
		public float Semilla;
	}
	private readonly List<FocoIncendio3D> _focosIncendio = new();
	private MultiMeshInstance3D _llamasNodo;
	private MultiMesh _mmLlamas;
	private const int MaxLlamasInst = 96;
	private readonly OmniLight3D[] _lucesIncendio = new OmniLight3D[2];
	private float _timerNuevoIncendio = 0.0f;

	// ===== 3. METEORITO CATASTRÓFICO =====
	public bool MeteoritoActivo { get; private set; } = false;
	public bool MeteoritoEnCuentaRegresiva => MeteoritoActivo && !_metImpactado;
	public bool MeteoritoImpactado => _metImpactado;
	public float MeteoritoTiempoRestante => _metTiempoRestante;
	public Vector3 MeteoritoPuntoImpacto => _metImpactoPos;
	public Vector3 CraterCentro => _craterCentro;
	public float CraterRadio => _craterRadio;
	public bool CraterActivo => _craterActivo;
	public PantallaAlertaDesastre3D PantallaAlerta => _pantallaAlerta;
	public bool PausarRespawnMeteoritoPorMision { get; set; } = false;
	public bool ModoMisionAbismoLimpio { get; set; } = false;
	public bool SilenciarRadioGenericaPorMision { get; set; } = false;
	private bool _grietaSinZigZag = false;

	private bool _metImpactado = false;
	private float _metTiempoRestante = 0.0f;
	private float _metDuracionTotal = 18.0f;
	private float _metTimerPostImpacto = 0.0f;
	private bool _metVoz10sEmitida = false;
	private bool _metAudioCaidaEmitido = false;
	private Vector3 _metOrigenPos = Vector3.Zero;
	private Vector3 _metImpactoPos = Vector3.Zero;
	private float _metAzimutOrigenRad = 0.0f;
	private string _metNombreOrigen = "NORESTE (045°)";
	private string _metNombreCalle = "La Coromoto";
	private string _metGpsTexto = "10.25960° N · 67.61872° W";

	private Node3D _metObjetoRaiz;
	private MeshInstance3D _metRocaMesh;
	private MeshInstance3D _metPlasmaMesh;
	private MeshInstance3D _metColaMesh;
	private MeshInstance3D _metBalizaImpacto;
	private OmniLight3D _metLuzCielo;
	private float _acumEstelaMet = 0.0f;

	// Cráter 3D abierto por el meteorito
	private bool _craterActivo = false;
	private Vector3 _craterCentro = Vector3.Zero;
	private float _craterRadio = 0.0f;
	private float _craterCalor = 0.0f;
	private Node3D _craterRaiz;
	private MeshInstance3D _craterRocaCentro;
	private float _acumHumoCrater = 0.0f;

	// ===== 4. ECLIPSE SOLAR TOTAL =====
	public bool EclipseActivo { get; private set; } = false;
	public float IntensidadEclipse { get; private set; } = 0.0f; // 0..1 (1 = Totalidad!)
	public float FlashAnilloDiamante { get; private set; } = 0.0f;
	public Vector3 DirSolEclipse { get; private set; } = new Vector3(0.45f, 0.56f, -0.69f).Normalized();

	private float _eclipseTiempo = 0.0f;
	private Node3D _eclipseCieloRaiz;
	private MeshInstance3D _eclipseSolQuad;
	private MeshInstance3D _eclipseLunaQuad;
	private MeshInstance3D _eclipseCoronaQuad;
	private MeshInstance3D _eclipseDiamanteQuad;
	private StandardMaterial3D _matEclipseCorona;
	private StandardMaterial3D _matEclipseDiamante;
	private bool _eclipseAnilloEmitido = false;

	// ===== 5. CAOS FRENÉTICO DE MULTITUD + RADIO DE EMERGENCIA CONTINUA =====
	private float _timerSpawnCaos = 0.0f;
	private float _timerAudioCaos = 0.0f;
	private int _metNumeroOleada = 0;
	private float _timerRadioEmergencia = 0.0f;
	private readonly Queue<AudioDestruccion.TipoVozDesastre> _bolsaRadio = new();
	private AudioDestruccion.TipoVozDesastre _ultimoClipRadio = (AudioDestruccion.TipoVozDesastre)(-1);
	private int _estimadoMuertos = 0;
	private int _estimadoHeridos = 0;
	private ClimaExtremoMaracay.TipoClimaExtremo _tipoClimaActual = ClimaExtremoMaracay.TipoClimaExtremo.Ninguno;

	// ===== ESTADO DEL SHADER Y COLISIÓN DE TERRENO / ASFALTO =====
	private float _acumShaderTerreno = 0.0f;
	private float _timerBeepCuenta = 0.0f;
	private bool _colGrietaPrev = false;
	private bool _colCraterPrev = false;
	private float _colAnchoGrietaPrev = -1.0f;
	private Vector2 _colCraterCentroPrev = Vector2.Zero;
	private float _colCraterRadioPrev = -1.0f;

	public void Inicializar(Mundo mundo, ClimaMaracay clima, ClimaExtremoMaracay extremo, bool esMovil)
	{
		_mundo = mundo;
		_clima = clima;
		_extremo = extremo;
		_esMovil = esMovil;
		Name = "DesastresCatastroficosMaracay";

		_pantallaAlerta = new PantallaAlertaDesastre3D();
		AddChild(_pantallaAlerta);

		ConstruirLlamasIncendio();
		ConstruirMeteoritoVisual();
		ConstruirEclipseVisual();
	}

	public void AplicarModo(ClimaExtremoMaracay.TipoClimaExtremo tipo, bool esSorpresivo)
	{
		_tipoClimaActual = tipo;
		bool qTerremoto = tipo == ClimaExtremoMaracay.TipoClimaExtremo.Terremoto || tipo == ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal;
		bool qIncendios = tipo == ClimaExtremoMaracay.TipoClimaExtremo.IncendiosUrbanos || tipo == ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal;
		bool qMeteorito = tipo == ClimaExtremoMaracay.TipoClimaExtremo.Meteorito || tipo == ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal;
		bool qEclipse = tipo == ClimaExtremoMaracay.TipoClimaExtremo.EclipseTotal;

		if (tipo == ClimaExtremoMaracay.TipoClimaExtremo.Ninguno)
		{
			_metNumeroOleada = 0;
			_estimadoMuertos = 0;
			_estimadoHeridos = 0;
			_timerRadioEmergencia = 0.0f;
			_mundo?.Gestor?.Audio?.DetenerVozDesastre();
		}
		else if (_estimadoHeridos == 0)
		{
			_estimadoMuertos = GD.RandRange(7, 19);
			_estimadoHeridos = GD.RandRange(38, 84);
			_timerRadioEmergencia = 2.4f;
		}

		// Terremoto
		if (qTerremoto && !TerremotoActivo) IniciarTerremoto(tipo == ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal);
		else if (!qTerremoto && TerremotoActivo) DetenerTerremoto();

		// Incendios
		if (qIncendios && !IncendiosActivos) IniciarIncendios(tipo == ClimaExtremoMaracay.TipoClimaExtremo.IncendiosUrbanos);
		else if (!qIncendios && IncendiosActivos) DetenerIncendios();

		// Meteorito
		if (qMeteorito && !MeteoritoActivo) IniciarMeteorito();
		else if (!qMeteorito && MeteoritoActivo) DetenerMeteorito();

		// Eclipse
		if (qEclipse && !EclipseActivo) IniciarEclipse();
		else if (!qEclipse && EclipseActivo) DetenerEclipse();

		// Boletín radial inmediato también para Tornado EF-4 / Huracán / Tormenta Eléctrica
		if (tipo == ClimaExtremoMaracay.TipoClimaExtremo.TornadoEf4)
		{
			_mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.RadioTornado);
			_mundo?.Combate?.MostrarAlerta("🌪 RADIO DEFENSA CIVIL: ¡TORNADO EF-4 DESTRUYENDO VIVIENDAS EN LA COROMOTO — BUSQUE REFUGIO!", 5.2f);
			_timerRadioEmergencia = 2.6f;
		}
		else if (tipo == ClimaExtremoMaracay.TipoClimaExtremo.HuracanInundacion)
		{
			_mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.RadioHuracan);
			_mundo?.Combate?.MostrarAlerta("🌀 RADIO DEFENSA CIVIL: ¡HURACÁN E INUNDACIONES EN MARACAY — EVITE CALLES INUNDADAS!", 5.0f);
			_timerRadioEmergencia = 2.8f;
		}
		else if (tipo == ClimaExtremoMaracay.TipoClimaExtremo.TormentaElectrica)
		{
			_mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.RadioSituacion1);
			_mundo?.Combate?.MostrarAlerta("⚡ RADIO DEFENSA CIVIL: ¡APAGÓN Y CAÍDA DE LÍNEAS ELÉCTRICAS EN MARACAY!", 4.8f);
			_timerRadioEmergencia = 2.8f;
		}

		// Si se vuelve a modo normal / otro clima sin catástrofes, cerrar pantalla holográfica y limpiar grieta/cráter
		if (!qTerremoto && !qIncendios && !qMeteorito && !qEclipse)
		{
			_pantallaAlerta?.Ocultar();
			LimpiarFallaYCrater();
			_mundo?.Gestor?.Audio?.ActualizarAudioDesastres(0.0f, 0.0f, 0.0f, 0.0f);
		}
	}

	// =========================================================================
	// 1. TERREMOTO M 8.6 + GRIETA ABISMAL QUE TRAGA TODO EL MAPA
	// =========================================================================
	private void IniciarTerremoto(bool enApocalipsis)
	{
		TerremotoActivo = true;
		IntensidadSismo = 0.85f;
		_timerReplica = 3.5f;
		_timerTragarEntidades = 0.2f;
		_edificiosProcesadosSismo.Clear();
		_idsVehiculosTragados.Clear();

		AbrirFallaFrenteAlJugador();

		if (!enApocalipsis)
		{
			float durVoz = _mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.Terremoto) ?? 11.0f;
			_pantallaAlerta?.Mostrar(PantallaAlertaDesastre3D.ModoAlerta.Terremoto, durVoz > 1.0f ? durVoz : 11.0f);
			ActualizarDatosPantallaTerremoto();
		}
		_mundo?.Gestor?.Audio?.ReproducirGrietaTierra();
		_mundo?.Combate?.MostrarAlerta("🌋 ¡TERREMOTO MAGNITUD 8.6 — LA TIERRA SE ABRE EN MARACAY!", 5.2f);
		DesatarPanicoMasivoEnZona(ObtenerPosJugador(), 110.0f, cantidadNueva: _esMovil ? 10 : 18);
	}

	private void DetenerTerremoto()
	{
		TerremotoActivo = false;
		IntensidadSismo = 0.0f;
	}

	private void AbrirFallaFrenteAlJugador()
	{
		LimpiarFallaSolo();
		if (_mundo == null) return;

		Vector3 posJ = ObtenerPosJugador();
		Vector3 fwd = ObtenerForwardCamaraXZ();
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);

		// La falla se abre a ~26m delante del jugador y cruza ~108m cortando manzanas, calles y/o parque
		Vector3 centroFalla = posJ + fwd * 28.0f;
		// Buscar si el Parque Santos Michelena está cerca (<160m) y orientar ligeramente la falla hacia allá o edificios densos
		Vector3 dirFalla = (right * 0.82f + fwd * 0.57f).Normalized();
		const float semiLargo = 54.0f;
		_grietaA = new Vector2(centroFalla.X - dirFalla.X * semiLargo, centroFalla.Z - dirFalla.Z * semiLargo);
		_grietaB = new Vector2(centroFalla.X + dirFalla.X * semiLargo, centroFalla.Z + dirFalla.Z * semiLargo);
		_grietaSueloY = _mundo.ObtenerAlturaSuelo(centroFalla.X, centroFalla.Z);
		_grietaAnchoActual = 0.6f;
		_grietaAnchoObj = 7.4f; // ~14.8m de ancho en el centro!
		_grietaActiva = true;
		_grietaSinZigZag = false;

		ConstruirGeometriaFallaAbismal(22.5f, sellarExtremos: false, sinZigZag: false);
		SincronizarShadersTerreno();

		// Encender 3 focos de incendio por ruptura de tuberías de gas en los bordes de la grieta
		for (int i = 0; i < 3; i++)
		{
			float t = 0.25f + i * 0.25f;
			Vector2 p2 = _grietaA.Lerp(_grietaB, t) + new Vector2(-dirFalla.Z, dirFalla.X) * (i % 2 == 0 ? 8.5f : -8.5f);
			float y = _mundo.ObtenerAlturaSuelo(p2.X, p2.Y);
			AgregarFocoIncendio(new Vector3(p2.X, y, p2.Y), 4.2f, 65.0f, "fuga de gas por terremoto");
		}
	}

	/// <summary>
	/// Abre o realinea la falla sísmica herméticamente sellada sobre un segmento dado para campañas (Misión 03 Apocalipsis).
	/// Sella extremos y bordes superiores bajo el asfalto (0 cielo filtrado, 0 huecos, 0 casas enterrando válvulas).
	/// </summary>
	public void AbrirFallaEnSegmentoMision(Vector2 segA, Vector2 segB, float anchoObj = 8.4f, float profMision = 11.2f, float? ySuperficieBase = null)
	{
		LimpiarFallaSolo();
		if (_mundo == null) return;
		_grietaA = segA;
		_grietaB = segB;
		Vector2 mid = segA.Lerp(segB, 0.5f);
		_grietaSueloY = ySuperficieBase ?? _mundo.ObtenerAlturaSuelo(mid.X, mid.Y);
		_grietaAnchoActual = anchoObj;
		_grietaAnchoObj = anchoObj;
		_grietaActiva = true;
		_grietaSinZigZag = true;
		ConstruirGeometriaFallaAbismal(profMision, sellarExtremos: true, sinZigZag: true);
		SincronizarShadersTerreno();
		// Despejar de inmediato cualquier casa cuyo footprint invada el corredor transitable del abismo
		if (ModoMisionAbismoLimpio)
		{
			DespejarEdificiosEnCorredorMision();
		}
	}

	private void DespejarEdificiosEnCorredorMision()
	{
		if (_mundo == null) return;
		Vector2 mid = (_grietaA + _grietaB) * 0.5f;
		float radioBusq = _grietaA.DistanceTo(_grietaB) * 0.62f + 16.0f;
		Vector3 mid3 = new Vector3(mid.X, _grietaSueloY, mid.Y);
		foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(mid3, radioBusq))
		{
			if (ed == null || ed.Destruido) continue;
			float d = DistanciaAGrieta(ed.CentroXZ, out _, out float anchoLoc);
			float radioEd = Mathf.Max(ed.MaxX - ed.MinX, ed.MaxZ - ed.MinZ) * 0.5f;
			if (d <= anchoLoc + Mathf.Min(radioEd * 0.72f, 6.5f))
			{
				_edificiosProcesadosSismo.Add(ed.Id);
				var edDest = _mundo.ConvertirADestructiblePorId(ed.Id);
				if (edDest != null && IsInstanceValid(edDest))
				{
					edDest.Visible = false;
					edDest.GlobalPosition = new Vector3(ed.CentroXZ.X, -65.0f, ed.CentroXZ.Y);
					edDest.SincronizarColisionPiezasJolt();
					_mundo.RegistrarEdificioDerrumbado(ed);
				}
			}
		}
	}

	private void ConstruirGeometriaFallaAbismal(float prof = 22.5f, bool sellarExtremos = false, bool sinZigZag = false)
	{
		_fallaRaiz = new Node3D { Name = "FallaAbismal3D" };
		AddChild(_fallaRaiz);

		_fallaEscombrosContenedor = new Node3D { Name = "TragadosEnAbismo" };
		_fallaRaiz.AddChild(_fallaEscombrosContenedor);

		// Malla 3D de paredes rocosas escarpadas + faldón bajo el borde superior (0 cielo filtrado!) + suelo abismal sólido
		var stPared = new SurfaceTool();
		stPared.Begin(Mesh.PrimitiveType.Triangles);

		var stFondo = new SurfaceTool();
		stFondo.Begin(Mesh.PrimitiveType.Triangles);

		Vector2 ab = _grietaB - _grietaA;
		float lenAb = Mathf.Max(ab.Length(), 1.0f);
		Vector2 dir = ab / lenAb;
		Vector2 perp = new Vector2(-dir.Y, dir.X);

		const int segs = 34;
		float ancho = _grietaAnchoObj;

		Vector3[] lipIzq = new Vector3[segs + 1];
		Vector3[] topIzq = new Vector3[segs + 1];
		Vector3[] midIzq = new Vector3[segs + 1];
		Vector3[] botIzq = new Vector3[segs + 1];
		Vector3[] lipDer = new Vector3[segs + 1];
		Vector3[] topDer = new Vector3[segs + 1];
		Vector3[] midDer = new Vector3[segs + 1];
		Vector3[] botDer = new Vector3[segs + 1];

		for (int i = 0; i <= segs; i++)
		{
			float t = i / (float)segs;
			float along = t * lenAb;
			float zig = sinZigZag ? 0.0f : (Mathf.Sin(along * 0.19f) * 2.35f + Mathf.Sin(along * 0.53f + 1.4f) * 0.95f);
			float halfW = sinZigZag
				? ancho * (0.86f + 0.14f * Mathf.Sin(t * Mathf.Pi))
				: ancho * (0.28f + 0.72f * Mathf.Sin(t * Mathf.Pi));

			Vector2 c = _grietaA + dir * along + perp * zig;
			float yTop = _mundo != null ? _mundo.ObtenerAlturaSuelo(c.X, c.Y) + 0.14f : _grietaSueloY;
			Vector2 pLipL = c - perp * (halfW + 3.2f);
			Vector2 pLipR = c + perp * (halfW + 3.2f);
			Vector2 pL = c - perp * (halfW * 0.98f);
			Vector2 pR = c + perp * (halfW * 0.98f);
			Vector2 pLm = c - perp * (halfW * (sinZigZag ? 0.90f : 0.78f));
			Vector2 pRm = c + perp * (halfW * (sinZigZag ? 0.90f : 0.78f));
			Vector2 pLb = c - perp * (halfW * (sinZigZag ? 0.82f : 0.56f));
			Vector2 pRb = c + perp * (halfW * (sinZigZag ? 0.82f : 0.56f));

			// En mundo abierto: rampa natural caminable en ambos extremos (t<0.22 y t>0.78) hasta ~13.5m de profundidad
			// para poder bajar a pie o en moto a explorar el fondo del abismo y volver a subir!
			float rampExtremos = Mathf.SmoothStep(0.0f, 0.22f, t) * Mathf.SmoothStep(1.0f, 0.78f, t);
			float profLocal = sinZigZag ? prof : Mathf.Lerp(0.35f, Mathf.Min(prof, 13.5f), rampExtremos);
			float yBot = sinZigZag ? (_grietaSueloY - profLocal) : (yTop - profLocal);
			float yMid = Mathf.Lerp(yTop, yBot, 0.44f);

			lipIzq[i] = new Vector3(pLipL.X, yTop - 0.18f, pLipL.Y);
			topIzq[i] = new Vector3(pL.X, yTop, pL.Y);
			midIzq[i] = new Vector3(pLm.X, yMid, pLm.Y);
			botIzq[i] = new Vector3(pLb.X, yBot, pLb.Y);
			lipDer[i] = new Vector3(pLipR.X, yTop - 0.18f, pLipR.Y);
			topDer[i] = new Vector3(pR.X, yTop, pR.Y);
			midDer[i] = new Vector3(pRm.X, yMid, pRm.Y);
			botDer[i] = new Vector3(pRb.X, yBot, pRb.Y);
		}

		static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colA, Color colB)
		{
			Vector3 n = (b - a).Cross(c - a).Normalized();
			st.SetNormal(n); st.SetColor(colA); st.AddVertex(a);
			st.SetNormal(n); st.SetColor(colA); st.AddVertex(b);
			st.SetNormal(n); st.SetColor(colB); st.AddVertex(c);
			st.SetNormal(n); st.SetColor(colA); st.AddVertex(a);
			st.SetNormal(n); st.SetColor(colB); st.AddVertex(c);
			st.SetNormal(n); st.SetColor(colB); st.AddVertex(d);
		}

		Color colEstratoSup = new Color(0.28f, 0.24f, 0.20f);
		Color colEstratoMed = new Color(0.18f, 0.14f, 0.12f);
		Color colEstratoInf = new Color(0.11f, 0.09f, 0.08f);
		Color colAbismo = sinZigZag ? new Color(0.14f, 0.13f, 0.12f) : new Color(0.04f, 0.02f, 0.02f);

		for (int i = 0; i < segs; i++)
		{
			// Faldón sellador bajo el borde de la calle/grama (impide al 100% ver cielo azul por las rendijas!)
			Quad(stPared, lipIzq[i], lipIzq[i + 1], topIzq[i + 1], topIzq[i], colEstratoSup, colEstratoSup);
			Quad(stPared, topDer[i], topDer[i + 1], lipDer[i + 1], lipDer[i], colEstratoSup, colEstratoSup);
			// Pared izquierda (bajada superior -> media -> fondo)
			Quad(stPared, topIzq[i], topIzq[i + 1], midIzq[i + 1], midIzq[i], colEstratoSup, colEstratoMed);
			Quad(stPared, midIzq[i], midIzq[i + 1], botIzq[i + 1], botIzq[i], colEstratoMed, colEstratoInf);
			// Pared derecha
			Quad(stPared, topDer[i + 1], topDer[i], midDer[i], midDer[i + 1], colEstratoSup, colEstratoMed);
			Quad(stPared, midDer[i + 1], midDer[i], botDer[i], botDer[i + 1], colEstratoMed, colEstratoInf);
			// Fondo del abismo
			Quad(stFondo, botIzq[i], botIzq[i + 1], botDer[i + 1], botDer[i], colAbismo, colAbismo);
		}

		// Sellar siempre ambos extremos herméticamente (cero filtración de cielo y apoyo firme al bajar/subir!)
		Quad(stPared, topDer[0], topIzq[0], midIzq[0], midDer[0], colEstratoSup, colEstratoMed);
		Quad(stPared, midDer[0], midIzq[0], botIzq[0], botDer[0], colEstratoMed, colEstratoInf);
		Quad(stPared, topIzq[segs], topDer[segs], midDer[segs], midIzq[segs], colEstratoSup, colEstratoMed);
		Quad(stPared, midIzq[segs], midDer[segs], botDer[segs], botIzq[segs], colEstratoMed, colEstratoInf);

		var matPared = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Roughness = 0.96f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_fallaParedesMesh = new MeshInstance3D
		{
			Name = "Falla_ParedesRoca",
			Mesh = stPared.Commit(),
			MaterialOverride = matPared,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_fallaRaiz.AddChild(_fallaParedesMesh);
		_fallaParedesMesh.CreateTrimeshCollision();
		ActivarBackfaceTrimesh(_fallaParedesMesh);

		var matFondo = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.07f, 0.03f, 0.02f),
			EmissionEnabled = true,
			Emission = new Color(0.55f, 0.14f, 0.03f),
			EmissionEnergyMultiplier = 0.55f,
			Roughness = 0.98f,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_fallaFondoMesh = new MeshInstance3D
		{
			Name = "Falla_FondoAbismo",
			Mesh = stFondo.Commit(),
			MaterialOverride = matFondo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_fallaRaiz.AddChild(_fallaFondoMesh);
		_fallaFondoMesh.CreateTrimeshCollision();
		ActivarBackfaceTrimesh(_fallaFondoMesh);

		// Losas primitivas sólidas debajo del fondo del abismo (impide al 100% atravesar el suelo del hueco hacia el vacío!)
		var pisoAbismoSolido = new StaticBody3D { Name = "Falla_PisoSolido", CollisionLayer = 1, CollisionMask = 1 };
		float yawSeg = Mathf.Atan2(-dir.X, -dir.Y);
		Basis basisSeg = Basis.FromEuler(new Vector3(0.0f, yawSeg, 0.0f));
		for (int i = 0; i < segs; i += 2)
		{
			int iFin = Math.Min(segs, i + 2);
			Vector3 cA = (botIzq[i] + botDer[i]) * 0.5f;
			Vector3 cB = (botIzq[iFin] + botDer[iFin]) * 0.5f;
			Vector3 midS = (cA + cB) * 0.5f;
			Vector3 diffS = cB - cA;
			float largoS = Mathf.Max(diffS.Length() + 1.2f, 2.5f);
			float anchoS = Mathf.Max(botIzq[i].DistanceTo(botDer[i]), botIzq[iFin].DistanceTo(botDer[iFin])) + 4.5f;
			Vector3 fwdS = diffS.LengthSquared() > 0.01f ? diffS.Normalized() : new Vector3(dir.X, 0.0f, dir.Y).Normalized();
			Vector3 rightS = fwdS.Cross(Vector3.Up);
			if (rightS.LengthSquared() < 0.001f) rightS = basisSeg.X;
			rightS = rightS.Normalized();
			Vector3 upS = rightS.Cross(fwdS).Normalized();
			Basis bLosa = new Basis(rightS, upS, -fwdS);
			pisoAbismoSolido.AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(anchoS, 1.8f, largoS) },
				Transform = new Transform3D(bLosa, midS - upS * 0.92f)
			});
		}
		_fallaRaiz.AddChild(pisoAbismoSolido);

		// Poblar restos visibles solo en mundo abierto (en Misión 03 el corredor central queda despejado y transitable!)
		if (!ModoMisionAbismoLimpio)
		{
			PoblarRestosVisiblesEnAbismo(dir, perp, lenAb);
		}
	}

	private void PoblarRestosVisiblesEnAbismo(Vector2 dir, Vector2 perp, float lenAb)
	{
		if (_fallaEscombrosContenedor == null) return;
		var rng = new Random((int)(Time.GetTicksMsec() & 0xFFFF));
		var box = new BoxMesh { Size = Vector3.One };
		var cyl = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.30f, Height = 5.5f, RadialSegments = 7 };

		var matAsf = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.18f), Roughness = 0.92f };
		var matConc = new StandardMaterial3D { AlbedoColor = new Color(0.54f, 0.50f, 0.45f), Roughness = 0.90f };
		var matLad = new StandardMaterial3D { AlbedoColor = new Color(0.64f, 0.31f, 0.22f), Roughness = 0.90f };
		var matTronc = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.14f), Roughness = 0.94f };
		var matCopa = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.40f, 0.14f), Roughness = 0.92f };

		int nPiezas = _esMovil ? 22 : 42;
		for (int i = 0; i < nPiezas; i++)
		{
			float t = 0.08f + (float)rng.NextDouble() * 0.84f;
			float along = t * lenAb;
			float zig = Mathf.Sin(along * 0.19f) * 2.35f + Mathf.Sin(along * 0.53f + 1.4f) * 0.95f;
			float halfW = _grietaAnchoObj * (0.28f + 0.72f * Mathf.Sin(t * Mathf.Pi));
			float side = ((float)rng.NextDouble() * 2.0f - 1.0f) * halfW * 0.78f;

			Vector2 p = _grietaA + dir * along + perp * (zig + side);
			float ySup = _mundo != null ? _mundo.ObtenerAlturaSuelo(p.X, p.Y) : _grietaSueloY;
			float rampExt = Mathf.SmoothStep(0.0f, 0.22f, t) * Mathf.SmoothStep(1.0f, 0.78f, t);
			float profFondo = Mathf.Lerp(0.35f, 13.5f, rampExt);
			float profY = (i % 4 == 0)
				? Mathf.Min(profFondo - 0.6f, 1.2f + (float)rng.NextDouble() * 3.5f)
				: Mathf.Clamp(profFondo - 0.55f - (float)rng.NextDouble() * 1.6f, 0.5f, profFondo - 0.35f);

			if (i % 7 == 0)
			{
				// Árbol/poste de parque tragado inclinado dentro de la grieta CON COLISIÓN SÓLIDA REAL!
				var arbol = new StaticBody3D
				{
					Position = new Vector3(p.X, ySup - profY, p.Y),
					Rotation = new Vector3((float)rng.NextDouble() * 1.4f - 0.7f, (float)rng.NextDouble() * 6.28f, (float)rng.NextDouble() * 1.4f - 0.7f),
					CollisionLayer = 1,
					CollisionMask = 1
				};
				arbol.AddChild(new MeshInstance3D { Mesh = cyl, MaterialOverride = matTronc, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				arbol.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.28f, Height = 5.5f } });
				arbol.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.6f, Height = 2.4f, RadialSegments = 7, Rings = 5 }, MaterialOverride = matCopa, Position = new Vector3(0, 3.0f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				_fallaEscombrosContenedor.AddChild(arbol);
			}
			else
			{
				// Losa de asfalto fracturada o pared de edificio caída al abismo CON COLISIÓN SÓLIDA REAL (0 atravesar escombros!)
				Vector3 esc = new Vector3(2.2f + (float)rng.NextDouble() * 3.8f, 0.55f + (float)rng.NextDouble() * 2.1f, 1.8f + (float)rng.NextDouble() * 3.2f);
				var bodyEsc = new StaticBody3D
				{
					Position = new Vector3(p.X, ySup - profY, p.Y),
					Rotation = new Vector3((float)rng.NextDouble() * 1.6f - 0.8f, (float)rng.NextDouble() * 6.28f, (float)rng.NextDouble() * 1.6f - 0.8f),
					CollisionLayer = 1,
					CollisionMask = 1
				};
				bodyEsc.AddChild(new MeshInstance3D
				{
					Mesh = box,
					MaterialOverride = (i % 3 == 0) ? matAsf : ((i % 3 == 1) ? matConc : matLad),
					Scale = esc,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
				bodyEsc.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = esc } });
				_fallaEscombrosContenedor.AddChild(bodyEsc);
			}
		}
	}

	private float DistanciaAGrieta(Vector2 wp, out Vector2 cercano, out float anchoLocal)
	{
		Vector2 ab = _grietaB - _grietaA;
		float lenAb = Mathf.Max(ab.Length(), 0.01f);
		Vector2 dir = ab / lenAb;
		Vector2 rel = wp - _grietaA;
		float along = rel.Dot(dir);
		float tSeg = Mathf.Clamp(along / lenAb, 0.0f, 1.0f);
		Vector2 perp = new Vector2(-dir.Y, dir.X);
		float zig = _grietaSinZigZag ? 0.0f : (Mathf.Sin(along * 0.19f) * 2.35f + Mathf.Sin(along * 0.53f + 1.4f) * 0.95f);
		cercano = _grietaA + dir * (tSeg * lenAb) + perp * zig;
		anchoLocal = _grietaSinZigZag
			? _grietaAnchoActual * (0.86f + 0.14f * Mathf.Sin(tSeg * Mathf.Pi))
			: _grietaAnchoActual * (0.28f + 0.72f * Mathf.Sin(tSeg * Mathf.Pi));
		return wp.DistanceTo(cercano);
	}

	private void ActualizarTerremoto(float dt)
	{
		if (TerremotoActivo)
		{
			// Abrir la falla progresivamente con vibración tectónica
			if (_grietaActiva && _grietaAnchoActual < _grietaAnchoObj)
			{
				_grietaAnchoActual = Mathf.MoveToward(_grietaAnchoActual, _grietaAnchoObj, dt * 1.55f);
			}

			// Sacudida sísmica continua con pulsos de réplica
			_timerReplica -= dt;
			bool enReplica = _timerReplica < 0.0f && _timerReplica > -2.4f;
			if (_timerReplica <= -2.4f)
			{
				_timerReplica = (float)GD.RandRange(4.0, 8.5);
				_mundo?.Gestor?.Audio?.ReproducirGrietaTierra();
				_mundo?.Gestor?.Audio?.ReproducirDerrumbe(0.95f);
			}

			IntensidadSismo = enReplica ? 1.0f : (0.58f + 0.24f * Mathf.Abs(Mathf.Sin(_tiempo * 3.7f)));
			if (_mundo?.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual))
			{
				float shake = (enReplica ? 0.58f : 0.24f) * (0.75f + 0.25f * Mathf.Sin(_tiempo * 17.0f));
				_mundo.JugadorActual.AplicarSacudida(shake * dt * 7.5f);
			}

			// Tragar edificios, carros, motos, parque, árboles, postes y civiles a lo largo de la grieta!
			_timerTragarEntidades -= dt;
			if (_timerTragarEntidades <= 0.0f && _grietaActiva && _grietaAnchoActual > 1.2f)
			{
				_timerTragarEntidades = _esMovil ? 0.65f : 0.35f;
				TragarTodoEnLaFalla();
			}

			// Columnas continuas de polvo saliendo de la tierra abierta
			_timerPolvoGrieta -= dt;
			if (_timerPolvoGrieta <= 0.0f && _grietaActiva)
			{
				_timerPolvoGrieta = _esMovil ? 0.42f : 0.22f;
				float tRand = (float)GD.RandRange(0.10, 0.90);
				Vector2 p2 = _grietaA.Lerp(_grietaB, tRand);
				float y = _mundo != null ? _mundo.ObtenerAlturaSuelo(p2.X, p2.Y) : _grietaSueloY;
				_mundo?.Gestor?.CrearPuffVfx(
					new Vector3(p2.X + (float)GD.RandRange(-4.0, 4.0), y - 1.5f, p2.Y + (float)GD.RandRange(-4.0, 4.0)),
					Vector3.Up * (float)GD.RandRange(3.5, 7.5),
					2.2f, 8.8f, 1.9f,
					new Color(0.46f, 0.40f, 0.34f, 0.58f),
					esFuego: false
				);
			}

			ActualizarDatosPantallaTerremoto();
		}

		// Animar edificios hundiéndose e inclinándose dentro de la grieta abierta MANTENIENDO colisión sólida sincronizada en Jolt!
		for (int i = _edificiosTragados.Count - 1; i >= 0; i--)
		{
			var et = _edificiosTragados[i];
			if (et.Nodo == null || !IsInstanceValid(et.Nodo))
			{
				_edificiosTragados.RemoveAt(i);
				continue;
			}
			if (et.Progreso < 1.0f)
			{
				et.Progreso = Mathf.Min(1.0f, et.Progreso + et.Velocidad * dt);
				float ease = et.Progreso * et.Progreso * (3.0f - 2.0f * et.Progreso);
				Vector3 centroEd = new Vector3(et.Nodo.Registro.CentroXZ.X, et.Nodo.Registro.BaseY, et.Nodo.Registro.CentroXZ.Y);
				Basis rot = new Basis(et.EjeInclinacion, et.AnguloObjRad * ease);
				Vector3 offsetHundido = Vector3.Down * (et.ProfundidadObj * ease);
				Vector3 nuevaPos = centroEd + offsetHundido - rot * centroEd;
				et.Nodo.GlobalTransform = new Transform3D(rot, nuevaPos);
				et.Nodo.SincronizarColisionPiezasJolt();

				// Evitar que el movimiento brusco de un edificio tragado lance al jugador por los aires (anti-catapulta Jolt)
				var jugRef = _mundo?.JugadorActual;
				if (jugRef != null && IsInstanceValid(jugRef) && !jugRef.EnVehiculo)
				{
					Vector3 pj = jugRef.GlobalPosition;
					var regE = et.Nodo.Registro;
					if (pj.X >= regE.MinX - 2.5f && pj.X <= regE.MaxX + 2.5f && pj.Z >= regE.MinZ - 2.5f && pj.Z <= regE.MaxZ + 2.5f &&
						pj.Y >= regE.BaseY - et.ProfundidadObj - 2.0f && pj.Y <= regE.TopY + 3.0f)
					{
						if (jugRef.Velocity.LengthSquared() > 22.0f * 22.0f)
							jugRef.Velocity = jugRef.Velocity.LimitLength(12.0f);
					}
				}
			}
		}
	}

	private void TragarTodoEnLaFalla()
	{
		if (_mundo == null) return;
		Vector2 mid = (_grietaA + _grietaB) * 0.5f;
		float radioBusq = _grietaA.DistanceTo(_grietaB) * 0.56f + 18.0f;
		Vector3 mid3 = new Vector3(mid.X, _grietaSueloY, mid.Y);

		// 1. EDIFICIOS: tragarse parcialmente (mitad adentro), enteros (hasta el fondo) o desarmarlos en pedazos!
		int maxTragados = _esMovil ? 5 : 12;
		int agregadosEsteTick = 0;
		foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(mid3, radioBusq))
		{
			if (agregadosEsteTick >= 2 || _edificiosTragados.Count >= maxTragados) break;
			if (ed == null || ed.Destruido || _edificiosProcesadosSismo.Contains(ed.Id)) continue;

			float d = DistanciaAGrieta(ed.CentroXZ, out Vector2 cercano, out float anchoLoc);
			float radioEd = Mathf.Max(ed.MaxX - ed.MinX, ed.MaxZ - ed.MinZ) * 0.5f;
			float alcance = anchoLoc + Mathf.Min(radioEd * 0.85f, 12.0f);
			if (d > alcance) continue;

			_edificiosProcesadosSismo.Add(ed.Id);
			var edDest = _mundo.ConvertirADestructiblePorId(ed.Id);
			if (edDest == null || !IsInstanceValid(edDest)) continue;

			// En Misión 03 jamás dejar un techo de casa enterrando válvulas o sobrevivientes dentro del corredor!
			if (ModoMisionAbismoLimpio && d <= anchoLoc + Mathf.Min(radioEd * 0.72f, 6.5f))
			{
				edDest.Visible = false;
				edDest.GlobalPosition = new Vector3(ed.CentroXZ.X, -65.0f, ed.CentroXZ.Y);
				edDest.SincronizarColisionPiezasJolt();
				_mundo.RegistrarEdificioDerrumbado(ed);
				continue;
			}

			agregadosEsteTick++;
			float roll = GD.Randf();
			Vector3 posEd = new Vector3(ed.CentroXZ.X, ed.BaseY + 2.0f, ed.CentroXZ.Y);

			if (roll < 0.28f)
			{
				// DESARMAR COMPLETAMENTE EN PEDAZOS (derrumbe estructural hacia la grieta!)
				edDest.ForzarDerrumbePorTerremoto(_mundo.Gestor);
				_mundo.Gestor?.CrearPuffVfx(posEd, Vector3.Up * 5.0f, 3.5f, 12.0f, 2.2f, new Color(0.55f, 0.48f, 0.42f, 0.72f), false);
			}
			else
			{
				// TRAGADO PARCIAL (mitad afuera inclinado) O TRAGADO ENTERO (hasta el fondo del abismo!)
				bool parcial = roll < 0.66f;
				edDest.PrepararParaTragarPorTerremoto();
				Vector2 haciaGrieta = cercano - ed.CentroXZ;
				if (haciaGrieta.LengthSquared() < 0.05f) haciaGrieta = new Vector2((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0));
				haciaGrieta = haciaGrieta.Normalized();
				Vector3 ejeInc = new Vector3(-haciaGrieta.Y, 0.0f, haciaGrieta.X).Normalized();

				float prof = parcial
					? Mathf.Clamp(ed.Alto * (float)GD.RandRange(0.42, 0.68), 3.6f, 10.5f)
					: Mathf.Clamp(ed.Alto + (float)GD.RandRange(4.5, 9.0), 13.0f, 20.0f);

				_edificiosTragados.Add(new EdificioTragado
				{
					Nodo = edDest,
					PosInicial = edDest.GlobalPosition,
					EjeInclinacion = ejeInc,
					ProfundidadObj = prof,
					AnguloObjRad = Mathf.DegToRad(parcial ? (float)GD.RandRange(22.0, 44.0) : (float)GD.RandRange(30.0, 62.0)),
					Progreso = 0.0f,
					Velocidad = parcial ? (float)GD.RandRange(0.24, 0.42) : (float)GD.RandRange(0.18, 0.34),
					Parcial = parcial
				});

				_mundo.RegistrarEdificioDerrumbado(ed);
				_mundo.Gestor?.Audio?.ReproducirDerrumbe(0.92f);
				_mundo.Gestor?.CrearPuffVfx(posEd, Vector3.Up * 6.0f, 3.0f, 13.0f, 2.4f, new Color(0.48f, 0.42f, 0.36f, 0.72f), false);
			}
		}

		// 2. CARROS, AUTOBÚS Y MOTOS: despertar física Jolt real para que caigan por gravedad DENTRO del hueco abierto!
		var vehs = _mundo.Vehiculos?.ObtenerVehiculosActivos();
		if (vehs != null)
		{
			for (int i = 0; i < vehs.Count; i++)
			{
				var v = vehs[i];
				if (v == null || !IsInstanceValid(v) || v.Desintegrado) continue;
				if (_mundo.JugadorActual != null && _mundo.JugadorActual.EnVehiculo && _mundo.JugadorActual.VehiculoActual == v) continue;

				Vector2 p2 = new Vector2(v.GlobalPosition.X, v.GlobalPosition.Z);
				float d = DistanciaAGrieta(p2, out Vector2 cercano, out float anchoLoc);
				if (d < anchoLoc + 2.8f)
				{
					ulong id = v.GetInstanceId();
					v.DespertarFisica();
					if (_idsVehiculosTragados.Add(id))
					{
						_vehiculosTragados.Add(new VehiculoTragado { Nodo = v });
						if (v.TieneConductorNpc) v.ExpulsarConductorPorPanico();
						Vector2 hacia = (cercano - p2);
						if (hacia.LengthSquared() > 0.01f) hacia = hacia.Normalized();
						v.ApplyCentralImpulse(new Vector3(hacia.X * 2.5f, -3.5f, hacia.Y * 2.5f) * v.Mass);
						v.ApplyTorqueImpulse(new Vector3((float)GD.RandRange(-1.8, 1.8), (float)GD.RandRange(-0.9, 0.9), (float)GD.RandRange(-2.2, 2.2)) * v.Mass);
					}
				}
				else if (d < anchoLoc + 18.0f)
				{
					// Sacudir y deslizar vehículos cercanos hacia la grieta abierta
					v.DespertarFisica();
					Vector2 hacia = (cercano - p2).Normalized();
					v.ApplyCentralImpulse(new Vector3(hacia.X, 0.15f, hacia.Y) * (v.Mass * 3.8f));
				}
			}
		}

		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			for (int i = 0; i < motos.Count; i++)
			{
				var m = motos[i];
				if (m == null || !IsInstanceValid(m) || m.Desintegrada) continue;
				if (_mundo.JugadorActual != null && _mundo.JugadorActual.EnMoto && _mundo.JugadorActual.MotoActual == m) continue;
				Vector2 p2 = new Vector2(m.GlobalPosition.X, m.GlobalPosition.Z);
				float d = DistanciaAGrieta(p2, out Vector2 cercano, out float anchoLoc);
				if (d < anchoLoc + 3.2f)
				{
					Vector2 hacia = (cercano - p2);
					if (hacia.LengthSquared() > 0.01f) hacia = hacia.Normalized();
					m.DespertarGravedad(new Vector3(hacia.X * 2.2f, -1.5f, hacia.Y * 2.2f));
				}
			}
		}

		// 3. PARQUE SANTOS MICHELENA, ÁRBOLES, POSTES Y CIVILES A LO LARGO DE LA FALLA
		for (int s = 0; s < 5; s++)
		{
			float ts = 0.12f + s * 0.19f;
			Vector2 ps = _grietaA.Lerp(_grietaB, ts);
			Vector3 p3 = new Vector3(ps.X, _mundo.ObtenerAlturaSuelo(ps.X, ps.Y), ps.Y);
			_mundo.Ambientacion?.AplicarExplosionAArbolesYPostes(p3, _grietaAnchoActual + 4.5f, 360.0f, _mundo.Gestor);
			_mundo.ParqueSantos?.AplicarExplosionAReja(p3, _grietaAnchoActual + 5.0f, 380.0f, 16.0f, _mundo.Gestor);
			_mundo.ParqueSantos?.AplicarExplosionAMobiliario(p3, _grietaAnchoActual + 5.0f, 380.0f, 16.0f, _mundo.Gestor);
		}
	}

	private void ActualizarDatosPantallaTerremoto()
	{
		if (_pantallaAlerta == null || !_pantallaAlerta.Activa || _pantallaAlerta.Datos.Modo != PantallaAlertaDesastre3D.ModoAlerta.Terremoto)
			return;
		Vector2 mid = (_grietaA + _grietaB) * 0.5f;
		Vector3 mid3 = new Vector3(mid.X, _grietaSueloY, mid.Y);
		var (lat, lon) = _mundo != null ? _mundo.LocalXZAGps(mid.X, mid.Y) : (10.2596, -67.6187);
		string calle = _mundo?.ObtenerCalleCercana(mid3, 60.0f) ?? "La Coromoto";
		float dist = ObtenerPosJugador().DistanceTo(mid3);

		var d = _pantallaAlerta.Datos;
		d.Titulo = "⚠ ALERTA SÍSMICA · TERREMOTO M 8.6";
		d.Subtitulo = "FALLA TECTÓNICA ABIERTA EN MARACAY · DERRUMBES ACTIVOS";
		d.Procedencia = $"FALLA ACTIVA · ANCHO {_grietaAnchoActual * 2.0f:F1}m · PROF 22m";
		d.LugarExacto = calle;
		d.DistanciaMetros = dist;
		d.CoordenadasGps = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";
		d.LineaEstado = $"EDIFICIOS TRAGADOS: {_edificiosTragados.Count} · VEHÍCULOS: {_idsVehiculosTragados.Count} · 🛡 INMUNE";
		d.Intensidad01 = IntensidadSismo;
	}

	// =========================================================================
	// 2. INCENDIOS URBANOS AL AZAR
	// =========================================================================
	private void ConstruirLlamasIncendio()
	{
		_mmLlamas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.85f, Height = 3.6f, RadialSegments = 6, Rings = 1 },
			InstanceCount = MaxLlamasInst
		};
		var matLlama = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_llamasNodo = new MultiMeshInstance3D
		{
			Name = "IncendiosUrbanos_Llamas_1DrawCall",
			Multimesh = _mmLlamas,
			MaterialOverride = matLlama,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_llamasNodo);

		for (int i = 0; i < _lucesIncendio.Length; i++)
		{
			_lucesIncendio[i] = new OmniLight3D
			{
				Name = $"LuzIncendioUrbano_{i}",
				LightColor = new Color(1.0f, 0.44f, 0.10f),
				LightEnergy = 4.2f,
				OmniRange = 28.0f,
				ShadowEnabled = false,
				Visible = false
			};
			AddChild(_lucesIncendio[i]);
		}
	}

	private void IniciarIncendios(bool mostrarPantallaPropia)
	{
		IncendiosActivos = true;
		_timerNuevoIncendio = 0.4f;

		int iniciales = _esMovil ? 6 : 11;
		for (int i = 0; i < iniciales; i++)
		{
			SpawnearIncendioAleatorio();
		}

		if (mostrarPantallaPropia)
		{
			float durVoz = _mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.Incendios) ?? 10.0f;
			_pantallaAlerta?.Mostrar(PantallaAlertaDesastre3D.ModoAlerta.Incendios, durVoz > 1.0f ? durVoz : 10.0f);
		}
		_mundo?.Combate?.MostrarAlerta("🔥 ¡INCENDIOS URBANOS MÚLTIPLES EN MARACAY — EVACUAR!", 4.5f);
		DesatarPanicoMasivoEnZona(ObtenerPosJugador(), 95.0f, cantidadNueva: _esMovil ? 8 : 14);
	}

	private void DetenerIncendios()
	{
		IncendiosActivos = false;
	}

	public void AgregarFocoIncendio(Vector3 pos, float radio, float duracion, string fuente)
	{
		int maxFocos = _esMovil ? 10 : 18;
		if (_focosIncendio.Count >= maxFocos)
		{
			_focosIncendio.RemoveAt(0);
		}
		_focosIncendio.Add(new FocoIncendio3D
		{
			Pos = pos,
			Radio = radio,
			Edad = 0.0f,
			Duracion = duracion,
			AcumHumo = 0.0f,
			Semilla = (float)GD.RandRange(0.0, 100.0)
		});
		_mundo?.Gestor?.RegistrarZonaFuego(pos, radio, duracion, 1.35f, fuente);
		_mundo?.Ambientacion?.IncendiarArbolEnPunto(pos, 180.0f, _mundo.Gestor, radio + 5.0f);
	}

	private void SpawnearIncendioAleatorio()
	{
		if (_mundo == null) return;
		Vector3 posJ = ObtenerPosJugador();
		float ang = (float)GD.RandRange(0.0, Mathf.Tau);
		float dist = (float)GD.RandRange(16.0, 78.0);
		Vector3 cand = new Vector3(posJ.X + Mathf.Cos(ang) * dist, posJ.Y, posJ.Z + Mathf.Sin(ang) * dist);
		cand.Y = _mundo.ObtenerAlturaSuelo(cand.X, cand.Z);

		// 45% probabilidad de encender justo la base/azotea de un edificio real cercano
		if (GD.Randf() < 0.45f)
		{
			foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(cand, 22.0f))
			{
				if (ed.Destruido) continue;
				Vector3 pEd = new Vector3(ed.CentroXZ.X, GD.Randf() < 0.5f ? ed.TopY : ed.BaseY + 0.3f, ed.CentroXZ.Y);
				if (pEd.DistanceTo(posJ) >= 14.0f)
				{
					cand = pEd;
					break;
				}
			}
		}
		AgregarFocoIncendio(cand, (float)GD.RandRange(3.2, 5.8), (float)GD.RandRange(32.0, 62.0), "incendio urbano aleatorio");
	}

	private void ActualizarIncendios(float dt)
	{
		if (IncendiosActivos)
		{
			_timerNuevoIncendio -= dt;
			if (_timerNuevoIncendio <= 0.0f)
			{
				_timerNuevoIncendio = _esMovil ? 5.5f : 3.2f;
				SpawnearIncendioAleatorio();
			}
		}

		for (int i = _focosIncendio.Count - 1; i >= 0; i--)
		{
			var f = _focosIncendio[i];
			f.Edad += dt;
			if (f.Edad >= f.Duracion)
			{
				_focosIncendio.RemoveAt(i);
				continue;
			}
			f.AcumHumo += dt;
			float intHumo = _esMovil ? 0.85f : 0.42f;
			if (f.AcumHumo >= intHumo)
			{
				f.AcumHumo = 0.0f;
				_mundo?.Gestor?.CrearPuffVfx(
					f.Pos + new Vector3((float)GD.RandRange(-1.4, 1.4), 2.4f, (float)GD.RandRange(-1.4, 1.4)),
					Vector3.Up * (float)GD.RandRange(3.2, 6.2) + (_extremo?.VectorViento ?? Vector3.Zero) * 0.25f,
					1.4f, 6.8f, 2.2f,
					new Color(0.14f, 0.12f, 0.11f, 0.64f),
					esFuego: false
				);
			}
		}

		bool hayFocos = _focosIncendio.Count > 0;
		if (_llamasNodo != null) _llamasNodo.Visible = hayFocos;
		if (!hayFocos)
		{
			foreach (var l in _lucesIncendio) if (l != null) l.Visible = false;
			return;
		}

		// Renderizar todas las lenguas de fuego en 1 solo MultiMesh (súper rápido en PC y Moto G15!)
		int inst = 0;
		for (int i = 0; i < _focosIncendio.Count && inst < MaxLlamasInst; i++)
		{
			var f = _focosIncendio[i];
			float vidaMul = Mathf.Clamp((f.Duracion - f.Edad) / 4.0f, 0.0f, 1.0f);
			int lenguas = _esMovil ? 4 : 6;
			for (int k = 0; k < lenguas && inst < MaxLlamasInst; k++)
			{
				float ang = k * (Mathf.Tau / lenguas) + f.Semilla;
				float rad = k == 0 ? 0.0f : f.Radio * 0.42f;
				float parp = 0.72f + 0.36f * Mathf.Sin(_tiempo * (11.0f + k * 2.3f) + f.Semilla + k);
				float hEsc = (0.85f + (k == 0 ? 0.75f : 0.35f) * parp) * (f.Radio * 0.34f) * vidaMul;
				float wEsc = (0.75f + 0.35f * parp) * (f.Radio * 0.28f) * vidaMul;
				Vector3 p = f.Pos + new Vector3(Mathf.Cos(ang) * rad, hEsc * 1.45f, Mathf.Sin(ang) * rad);
				Basis b = Basis.FromEuler(new Vector3(Mathf.Sin(_tiempo * 7.0f + k) * 0.16f, ang + _tiempo * 1.6f, Mathf.Cos(_tiempo * 6.5f + k) * 0.16f))
					.Scaled(new Vector3(wEsc, hEsc, wEsc));
				_mmLlamas.SetInstanceTransform(inst, new Transform3D(b, p));
				Color colL = k == 0
					? new Color(1.0f, 0.90f, 0.32f, 0.92f)
					: new Color(1.0f, Mathf.Lerp(0.24f, 0.62f, parp), 0.06f, 0.84f);
				_mmLlamas.SetInstanceColor(inst, colL);
				inst++;
			}
		}
		for (int j = inst; j < MaxLlamasInst; j++)
		{
			_mmLlamas.SetInstanceTransform(j, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero));
		}

		// Ubicar las 2 luces dinámicas en los 2 focos más cercanos al jugador
		Vector3 posJ = ObtenerPosJugador();
		int best0 = -1, best1 = -1;
		float d0 = float.MaxValue, d1 = float.MaxValue;
		for (int i = 0; i < _focosIncendio.Count; i++)
		{
			float dSq = _focosIncendio[i].Pos.DistanceSquaredTo(posJ);
			if (dSq < d0) { d1 = d0; best1 = best0; d0 = dSq; best0 = i; }
			else if (dSq < d1) { d1 = dSq; best1 = i; }
		}
		int[] bests = { best0, best1 };
		for (int li = 0; li < _lucesIncendio.Length; li++)
		{
			var luz = _lucesIncendio[li];
			if (luz == null) continue;
			if (bests[li] >= 0 && bests[li] < _focosIncendio.Count)
			{
				luz.Visible = true;
				luz.GlobalPosition = _focosIncendio[bests[li]].Pos + Vector3.Up * 3.8f;
				luz.LightEnergy = 3.2f + 1.4f * Mathf.Sin(_tiempo * (13.0f + li * 4.0f));
			}
			else luz.Visible = false;
		}

		if (_pantallaAlerta != null && _pantallaAlerta.Activa && _pantallaAlerta.Datos.Modo == PantallaAlertaDesastre3D.ModoAlerta.Incendios)
		{
			Vector3 refF = best0 >= 0 ? _focosIncendio[best0].Pos : posJ;
			var (lat, lon) = _mundo != null ? _mundo.LocalXZAGps(refF.X, refF.Z) : (10.2596, -67.6187);
			var d = _pantallaAlerta.Datos;
			d.Titulo = "🔥 ALERTA DE INCENDIOS URBANOS";
			d.Subtitulo = "MÚLTIPLES FOCOS FUERA DE CONTROL EN MARACAY";
			d.Procedencia = "PROPAGACIÓN POR VIENTO · RIESGO EXPLOSIÓN";
			d.LugarExacto = _mundo?.ObtenerCalleCercana(refF, 55.0f) ?? "La Coromoto";
			d.DistanciaMetros = posJ.DistanceTo(refF);
			d.CoordenadasGps = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";
			d.LineaEstado = $"FOCOS ACTIVOS: {_focosIncendio.Count} · 🛡 PROTECCIÓN ACTIVA";
			d.ConteoFocos = _focosIncendio.Count;
			d.Intensidad01 = Mathf.Clamp(_focosIncendio.Count / 12.0f, 0.25f, 1.0f);
		}
	}

	// =========================================================================
	// 3. METEORITO CATASTRÓFICO (ALARMA + SIRENA + HOLOGRAMA 3D + CAÍDA + CRÁTER)
	// =========================================================================
	private void ConstruirMeteoritoVisual()
	{
		_metObjetoRaiz = new Node3D { Name = "MeteoritoCatastrofico_3D", Visible = false };
		AddChild(_metObjetoRaiz);

		// Roca meteórica gigante ardiente
		var matRoca = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.24f, 0.14f, 0.10f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.42f, 0.08f),
			EmissionEnergyMultiplier = 2.8f,
			Roughness = 0.88f
		};
		_metRocaMesh = new MeshInstance3D
		{
			Name = "Meteorito_Roca",
			Mesh = new SphereMesh { Radius = 7.5f, Height = 13.5f, RadialSegments = 10, Rings = 6 },
			MaterialOverride = matRoca,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_metObjetoRaiz.AddChild(_metRocaMesh);

		// Halo incandescente de plasma atmosférico
		var matPlasma = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.82f, 0.30f, 0.72f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.62f, 0.16f),
			EmissionEnergyMultiplier = 4.5f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add
		};
		_metPlasmaMesh = new MeshInstance3D
		{
			Name = "Meteorito_Plasma",
			Mesh = new SphereMesh { Radius = 11.2f, Height = 21.0f, RadialSegments = 10, Rings = 6 },
			MaterialOverride = matPlasma,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_metObjetoRaiz.AddChild(_metPlasmaMesh);

		// Cola gigante de fuego y plasma (120m!)
		var matCola = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.46f, 0.08f, 0.62f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.36f, 0.05f),
			EmissionEnergyMultiplier = 3.5f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_metColaMesh = new MeshInstance3D
		{
			Name = "Meteorito_Cola",
			Mesh = new CylinderMesh { TopRadius = 1.2f, BottomRadius = 11.5f, Height = 125.0f, RadialSegments = 10, Rings = 1 },
			MaterialOverride = matCola,
			Position = new Vector3(0.0f, 64.0f, 0.0f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_metObjetoRaiz.AddChild(_metColaMesh);

		_metLuzCielo = new OmniLight3D
		{
			Name = "Meteorito_LuzCielo",
			LightColor = new Color(1.0f, 0.56f, 0.18f),
			LightEnergy = 18.0f,
			OmniRange = 280.0f,
			ShadowEnabled = false
		};
		_metObjetoRaiz.AddChild(_metLuzCielo);

		// Baliza roja vertical en el lugar exacto de impacto (visible durante toda la cuenta regresiva)
		var matBaliza = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.16f, 0.10f, 0.42f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.18f, 0.08f),
			EmissionEnergyMultiplier = 3.2f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_metBalizaImpacto = new MeshInstance3D
		{
			Name = "Meteorito_BalizaObjetivo",
			Mesh = new CylinderMesh { TopRadius = 0.8f, BottomRadius = 14.0f, Height = 180.0f, RadialSegments = 14, Rings = 1, CapTop = false, CapBottom = false },
			MaterialOverride = matBaliza,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_metBalizaImpacto);
	}

	private void IniciarMeteorito()
	{
		LanzarMeteoritoMision(18.0f, null);
	}

	public void AcelerarMeteoritoA(float maxSegundosRestantes)
	{
		if (MeteoritoActivo && !_metImpactado && _metTiempoRestante > maxSegundosRestantes)
		{
			_metTiempoRestante = Mathf.Max(0.8f, maxSegundosRestantes);
		}
	}

	public void LanzarMeteoritoMision(float duracionSeg, Vector3? objetivoForzado = null)
	{
		MeteoritoActivo = true;
		_metImpactado = false;
		_metNumeroOleada++;
		_metDuracionTotal = Mathf.Clamp(duracionSeg, 10.0f, 60.0f);
		_metTiempoRestante = _metDuracionTotal;
		_metTimerPostImpacto = 0.0f;
		_metVoz10sEmitida = false;
		_metAudioCaidaEmitido = false;
		_timerBeepCuenta = 0.5f;

		// Elegir zona de impacto visible delante del jugador (~68-96m) o forzada por misión
		Vector3 posJ = ObtenerPosJugador();
		Vector3 fwd = ObtenerForwardCamaraXZ();
		Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);
		Vector3 target = objetivoForzado ?? (posJ + fwd * (float)GD.RandRange(68.0, 96.0) + right * (float)GD.RandRange(-18.0, 18.0));
		target.Y = _mundo != null ? _mundo.ObtenerAlturaSuelo(target.X, target.Z) : posJ.Y;
		_metImpactoPos = target;

		Vector3 dirEntrada = (fwd * 0.72f + right * (GD.Randf() < 0.5f ? 0.55f : -0.55f)).Normalized();
		_metOrigenPos = _metImpactoPos + dirEntrada * 720.0f + Vector3.Up * 840.0f;

		float azDeg = Mathf.RadToDeg(Mathf.Atan2(dirEntrada.X, -dirEntrada.Z));
		if (azDeg < 0.0f) azDeg += 360.0f;
		_metAzimutOrigenRad = Mathf.DegToRad(azDeg);
		_metNombreOrigen = $"{NombreCardinal(azDeg)} ({azDeg:000}°) · ELEV 49°";

		_metNombreCalle = _mundo?.ObtenerCalleCercana(_metImpactoPos, 70.0f) ?? "Sector 5 · La Coromoto";
		var (lat, lon) = _mundo != null ? _mundo.LocalXZAGps(_metImpactoPos.X, _metImpactoPos.Z) : (10.2596, -67.6187);
		_metGpsTexto = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";

		if (_metBalizaImpacto != null)
		{
			_metBalizaImpacto.GlobalPosition = _metImpactoPos + Vector3.Up * 90.0f;
			_metBalizaImpacto.Visible = true;
		}
		if (_metObjetoRaiz != null)
		{
			_metObjetoRaiz.GlobalPosition = _metOrigenPos;
			_metObjetoRaiz.Visible = true;
		}

		// Reproducir voz de alerta + desplegar Pantalla Holográfica 3D ANCLADA FIJA (desaparece al moverse o al terminar el relato!)
		var tipoVoz = _metNumeroOleada <= 1
			? AudioDestruccion.TipoVozDesastre.Meteorito
			: AudioDestruccion.TipoVozDesastre.RadioMeteoritoOleada;
		float durVoz = _mundo?.Gestor?.Audio?.ReproducirVozDesastre(tipoVoz) ?? 12.0f;
		_pantallaAlerta?.Mostrar(PantallaAlertaDesastre3D.ModoAlerta.Meteorito, durVoz > 1.0f ? durVoz : 12.0f);
		ActualizarDatosPantallaMeteorito();

		string tagOl = _metNumeroOleada > 1 ? $" #{_metNumeroOleada}" : "";
		_mundo?.Combate?.MostrarAlerta($"☄ ¡ALERTA ROJA! METEORITO{tagOl} DESDE {_metNombreOrigen} — IMPACTO EN {_metNombreCalle} ({_metTiempoRestante:F0}s)", 6.0f);
		DesatarPanicoMasivoEnZona(posJ, 120.0f, cantidadNueva: _esMovil ? 12 : 20);
	}

	private void DetenerMeteorito()
	{
		MeteoritoActivo = false;
		_metImpactado = false;
		if (_metObjetoRaiz != null) _metObjetoRaiz.Visible = false;
		if (_metBalizaImpacto != null) _metBalizaImpacto.Visible = false;
	}

	private void ActualizarMeteorito(float dt)
	{
		if (!MeteoritoActivo) return;

		if (!_metImpactado)
		{
			_metTiempoRestante = Mathf.Max(0.0f, _metTiempoRestante - dt);

			// Voz de 10 segundos y rugido supersónico de entrada atmosférica a los 5.5s
			if (!_metVoz10sEmitida && _metTiempoRestante <= 10.2f)
			{
				_metVoz10sEmitida = true;
				_mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.ImpactoInminente);
			}
			if (!_metAudioCaidaEmitido && _metTiempoRestante <= 5.5f)
			{
				_metAudioCaidaEmitido = true;
				_mundo?.Gestor?.Audio?.ReproducirMeteoritoCaida();
			}

			// Beep de alerta acelerándose en los últimos 6 segundos
			if (_metTiempoRestante <= 6.0f && _metTiempoRestante > 0.05f)
			{
				_timerBeepCuenta -= dt;
				if (_timerBeepCuenta <= 0.0f)
				{
					_timerBeepCuenta = _metTiempoRestante < 2.5f ? 0.22f : 0.45f;
					_mundo?.Gestor?.Audio?.ReproducirC4Beep();
				}
			}

			// Mover meteorito en el cielo acelerando dramáticamente hacia el punto de impacto
			float frac = Mathf.Clamp(1.0f - _metTiempoRestante / _metDuracionTotal, 0.0f, 1.0f);
			float fracCurva = Mathf.Pow(frac, 1.38f);
			Vector3 posActual = _metOrigenPos.Lerp(_metImpactoPos, fracCurva);
			if (_metObjetoRaiz != null)
			{
				_metObjetoRaiz.GlobalPosition = posActual;
				Vector3 dirVuelo = (_metImpactoPos - _metOrigenPos).Normalized();
				// Orientar la cola exactamente detrás de la dirección de vuelo
				Vector3 upCola = -dirVuelo;
				Vector3 rightCola = upCola.Cross(Vector3.Up);
				if (rightCola.LengthSquared() < 0.01f) rightCola = Vector3.Right;
				rightCola = rightCola.Normalized();
				Vector3 fwdCola = rightCola.Cross(upCola).Normalized();
				_metObjetoRaiz.GlobalBasis = new Basis(rightCola, upCola, fwdCola);
				_metRocaMesh?.RotateY(dt * 4.5f);
				_metRocaMesh?.RotateX(dt * 2.8f);
			}

			// Estela ardiente de humo en el cielo
			_acumEstelaMet += dt;
			if (_acumEstelaMet >= (_esMovil ? 0.16f : 0.09f) && frac > 0.18f)
			{
				_acumEstelaMet = 0.0f;
				_mundo?.Gestor?.CrearPuffVfx(
					posActual,
					Vector3.Up * 3.0f,
					5.5f, 18.0f, 1.9f,
					new Color(0.95f, 0.42f, 0.12f, 0.72f),
					esFuego: true
				);
			}

			// Pulso en la baliza de objetivo
			if (_metBalizaImpacto != null)
			{
				float sc = 0.85f + 0.30f * Mathf.Abs(Mathf.Sin(_tiempo * 8.0f));
				_metBalizaImpacto.Scale = new Vector3(sc, 1.0f, sc);
			}

			// Temblor atmosférico creciente en los últimos 3 segundos
			if (_metTiempoRestante < 3.5f && _mundo?.JugadorActual != null)
			{
				float s = (1.0f - _metTiempoRestante / 3.5f) * 0.25f;
				_mundo.JugadorActual.AplicarSacudida(s * dt * 6.0f);
			}

			ActualizarDatosPantallaMeteorito();

			if (_metTiempoRestante <= 0.0f)
			{
				EjecutarImpactoMeteorito();
			}
		}
		else
		{
			// Post-impacto: cráter humeante + posible nuevo meteorito tras 32s si el modo sigue activo
			_metTimerPostImpacto += dt;
			_craterCalor = Mathf.Max(0.18f, _craterCalor - dt * 0.015f);
			ActualizarDatosPantallaMeteorito();

			if (!PausarRespawnMeteoritoPorMision && _metTimerPostImpacto >= 26.0f)
			{
				IniciarMeteorito();
			}
		}
	}

	private void EjecutarImpactoMeteorito()
	{
		_metImpactado = true;
		_metTimerPostImpacto = 0.0f;
		if (_metObjetoRaiz != null) _metObjetoRaiz.Visible = false;
		if (_metBalizaImpacto != null) _metBalizaImpacto.Visible = false;

		Vector3 c = _metImpactoPos;

		// 1. Audio cataclísmico ElevenLabs + destello cegador + sacudida brutal (SIN MATAR AL JUGADOR!)
		_mundo?.Gestor?.Audio?.ReproducirMeteoritoImpacto();
		if (_extremo != null) _extremo.InyectarFlashExterno(1.55f);
		_mundo?.JugadorActual?.AplicarSacudida(1.25f);
		_mundo?.Gestor?.ActivarHitstop(0.06f);
		_mundo?.Gestor?.CrearFlashLuzTemporal(c + Vector3.Up * 14.0f, 180.0f, 32.0f, 1.25f);
		_mundo?.Gestor?.CrearOndaChoqueHorizontal(c + Vector3.Up * 1.2f, 125.0f, 1.05f);
		_mundo?.Gestor?.CrearOndaChoqueHorizontal(c + Vector3.Up * 3.5f, 88.0f, 0.72f);

		// Hongo colosal de fuego + nube de escombros
		_mundo?.Gestor?.CrearPuffVfx(c + Vector3.Up * 4.0f, Vector3.Up * 16.0f, 8.0f, 46.0f, 2.2f, new Color(1.0f, 0.72f, 0.22f, 0.96f), true);
		_mundo?.Gestor?.CrearPuffVfx(c + Vector3.Up * 10.0f, Vector3.Up * 24.0f, 10.0f, 58.0f, 3.4f, new Color(1.0f, 0.36f, 0.08f, 0.90f), true);
		for (int i = 0; i < (_esMovil ? 8 : 16); i++)
		{
			float ang = i * (Mathf.Tau / (_esMovil ? 8 : 16));
			Vector3 dir = new Vector3(Mathf.Cos(ang), (float)GD.RandRange(0.25, 0.95), Mathf.Sin(ang)).Normalized();
			_mundo?.Gestor?.CrearPuffVfx(
				c + dir * 8.0f,
				dir * (float)GD.RandRange(14.0, 28.0) + Vector3.Up * 12.0f,
				4.5f, 26.0f, 3.2f,
				new Color(0.26f, 0.22f, 0.20f, 0.80f),
				esFuego: false
			);
		}

		// 2. DEVASTACIÓN MASIVA DE LA CIUDAD (OrigenExplosion.MeteoritoCatastrofico = 100% INMUNE PARA EL JUGADOR!)
		float radioDest = _esMovil ? 36.0f : 56.0f;
		_mundo?.Gestor?.DetonarExplosion(
			c + Vector3.Up * 2.0f,
			radio: radioDest,
			danoMax: 1850.0f,
			fuerzaImpulso: 54.0f,
			origen: GestorDestruccion.OrigenExplosion.MeteoritoCatastrofico,
			c4InicialEnCadena: 0,
			silenciarAudio: true,
			danoEstructuralMax: 2400.0f
		);
		// Destrucción extra del parque, árboles, postes, carros y estaciones en radio extendido
		_mundo?.Ambientacion?.AplicarExplosionAArbolesYPostes(c, radioDest + 18.0f, 520.0f, _mundo.Gestor);
		_mundo?.Ambientacion?.AplicarExplosionACarros(c, radioDest + 14.0f, 450.0f, _mundo.Gestor);
		_mundo?.Ambientacion?.AplicarExplosionATechos(c + Vector3.Up * 6.0f, radioDest + 14.0f, 420.0f, 36.0f, _mundo.Gestor);
		_mundo?.Ambientacion?.AplicarExplosionAEstaciones(c, radioDest + 12.0f, 600.0f, _mundo.Gestor);
		_mundo?.ParqueSantos?.AplicarExplosionAReja(c, radioDest + 16.0f, 500.0f, 34.0f, _mundo.Gestor);
		_mundo?.ParqueSantos?.AplicarExplosionAMobiliario(c, radioDest + 16.0f, 500.0f, 34.0f, _mundo.Gestor);

		// 3. ABRIR CRÁTER GIGANTE REAL DE METEORITO + ROCA INCANDESCENTE EN EL CENTRO
		ConstruirCraterMeteorito3D(c, radio: 13.5f);

		// 4. ENCENDER MÚLTIPLES INCENDIOS ALREDEDOR DEL CRÁTER
		int nFuegos = _esMovil ? 5 : 8;
		for (int i = 0; i < nFuegos; i++)
		{
			float ang = i * (Mathf.Tau / nFuegos) + (float)GD.RandRange(-0.2, 0.2);
			float rF = (float)GD.RandRange(14.0, 34.0);
			Vector3 pf = new Vector3(c.X + Mathf.Cos(ang) * rF, c.Y, c.Z + Mathf.Sin(ang) * rF);
			pf.Y = _mundo != null ? _mundo.ObtenerAlturaSuelo(pf.X, pf.Z) : c.Y;
			AgregarFocoIncendio(pf, (float)GD.RandRange(4.0, 6.2), 75.0f, "incendio por impacto de meteorito");
		}

		_estimadoMuertos += GD.RandRange(14, 32);
		_estimadoHeridos += GD.RandRange(45, 95);

		// AL CAER EL METEORITO: re-desplegar la pantalla 3D FIJA enseñando lugar exacto del cráter + cómo llegar (se cierra al moverse!)
		float durVozImp = _mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.RadioMeteoritoImpacto) ?? 13.0f;
		_pantallaAlerta?.Mostrar(PantallaAlertaDesastre3D.ModoAlerta.Meteorito, durVozImp > 1.0f ? durVozImp : 13.0f);
		ActualizarDatosPantallaMeteorito();
		_timerRadioEmergencia = 2.2f;

		string rutaCort = ConstruirRutaHaciaCrater(ObtenerPosJugador(), c);
		_mundo?.Combate?.MostrarAlerta($"💥 ¡IMPACTO DE METEORITO EN {_metNombreCalle}! {rutaCort}", 6.2f);
		DesatarPanicoMasivoEnZona(c, 150.0f, cantidadNueva: _esMovil ? 8 : 16);
	}

	private static void ActivarBackfaceTrimesh(Node nodo)
	{
		foreach (Node ch in nodo.GetChildren())
		{
			if (ch is CollisionShape3D cs && cs.Shape is ConcavePolygonShape3D cps)
				cps.BackfaceCollision = true;
			ActivarBackfaceTrimesh(ch);
		}
	}

	private void ConstruirCraterMeteorito3D(Vector3 centro, float radio)
	{
		if (_craterRaiz != null && IsInstanceValid(_craterRaiz)) _craterRaiz.QueueFree();
		_craterCentro = centro;
		_craterRadio = radio;
		_craterCalor = 1.0f;
		_craterActivo = true;

		_craterRaiz = new Node3D { Name = "CraterMeteorito3D", GlobalPosition = centro };
		AddChild(_craterRaiz);

		// Cuenco transitable y 100% SÓLIDO (4.2m prof, pendiente caminable para bajar y salir a pie + faldón exterior sellado + piso sólido!)
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		const int segs = 28;
		const float prof = 4.2f;
		Color colBorde = new Color(0.18f, 0.14f, 0.11f);
		Color colMedio = new Color(0.11f, 0.08f, 0.06f);
		Color colCentro = new Color(0.36f, 0.11f, 0.03f);

		Vector3[] rLip = new Vector3[segs];
		Vector3[] rOut = new Vector3[segs];
		Vector3[] rMid = new Vector3[segs];
		Vector3[] rIn = new Vector3[segs];
		Vector3 pBot = new Vector3(0.0f, -prof, 0.0f);
		for (int i = 0; i < segs; i++)
		{
			float ang = i * (Mathf.Tau / segs);
			float jag = Mathf.Sin(ang * 6.0f) * 0.75f + Mathf.Cos(ang * 11.0f + 0.9f) * 0.40f;
			float r1 = radio + jag + 0.4f;
			float r2 = r1 * 0.68f;
			float r3 = r1 * 0.42f;
			rLip[i] = new Vector3(Mathf.Cos(ang) * (r1 + 3.2f), -0.18f, Mathf.Sin(ang) * (r1 + 3.2f));
			rOut[i] = new Vector3(Mathf.Cos(ang) * r1, 0.06f, Mathf.Sin(ang) * r1);
			rMid[i] = new Vector3(Mathf.Cos(ang) * r2, -prof * 0.56f, Mathf.Sin(ang) * r2);
			rIn[i] = new Vector3(Mathf.Cos(ang) * r3, -prof, Mathf.Sin(ang) * r3);
		}
		for (int i = 0; i < segs; i++)
		{
			int nx = (i + 1) % segs;
			// Faldón exterior bajo el asfalto (cero huecos al vacío!)
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rLip[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rLip[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rLip[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[nx]);

			// Talud superior caminable (winding hacia arriba + BackfaceCollision=true!)
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colBorde); st.AddVertex(rOut[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[nx]);

			// Talud inferior caminable hacia piso plano
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(rIn[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[nx]);
			st.SetNormal(Vector3.Up); st.SetColor(colMedio); st.AddVertex(rMid[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(rIn[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(rIn[nx]);

			// Fondo plano transitable
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(rIn[i]);
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(pBot);
			st.SetNormal(Vector3.Up); st.SetColor(colCentro); st.AddVertex(rIn[nx]);
		}

		var cuencoMesh = new MeshInstance3D
		{
			Name = "Crater_Cuenco",
			Mesh = st.Commit(),
			MaterialOverride = new StandardMaterial3D
			{
				VertexColorUseAsAlbedo = true,
				Roughness = 0.94f,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_craterRaiz.AddChild(cuencoMesh);
		cuencoMesh.CreateTrimeshCollision();
		ActivarBackfaceTrimesh(cuencoMesh);

		// Losa cilíndrica PRIMITIVA 100% sólida bajo todo el cráter (IMPIDE al 100% caer al vacío aunque Jolt haga túnel!)
		var pisoCraterSolido = new StaticBody3D
		{
			Name = "Crater_PisoSolido",
			Position = new Vector3(0.0f, -prof - 0.75f, 0.0f),
			CollisionLayer = 1,
			CollisionMask = 1
		};
		pisoCraterSolido.AddChild(new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = radio + 4.0f, Height = 1.5f }
		});
		_craterRaiz.AddChild(pisoCraterSolido);

		// Roca meteorito al rojo vivo a un costado del fondo plano (deja el centro libre y transitable para el Núcleo interactivo!)
		var bodyRocaMet = new StaticBody3D
		{
			Name = "Col_MeteoritoNucleo",
			Position = new Vector3(2.8f, -prof + 1.45f, 1.2f),
			CollisionLayer = 1,
			CollisionMask = 1
		};
		_craterRocaCentro = new MeshInstance3D
		{
			Name = "Meteorito_NucleoClavado",
			Mesh = new SphereMesh { Radius = 2.1f, Height = 3.5f, RadialSegments = 10, Rings = 6 },
			Scale = new Vector3(1.12f, 0.88f, 1.05f),
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.18f, 0.10f, 0.08f),
				EmissionEnabled = true,
				Emission = new Color(1.0f, 0.32f, 0.04f),
				EmissionEnergyMultiplier = 2.4f,
				Roughness = 0.86f
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		bodyRocaMet.AddChild(_craterRocaCentro);
		bodyRocaMet.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 2.0f } });
		_craterRaiz.AddChild(bodyRocaMet);
		SincronizarShadersTerreno(forzarColision: true);
		DespertarEntidadesSobreAbertura(new Vector2(centro.X, centro.Z), radio + 6.0f);
	}

	private void DespertarEntidadesSobreAbertura(Vector2 centroXZ, float radio)
	{
		if (_mundo == null) return;
		float rSq = radio * radio;
		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			for (int i = 0; i < motos.Count; i++)
			{
				var m = motos[i];
				if (m == null || !IsInstanceValid(m) || m.Desintegrada) continue;
				Vector2 mp = new Vector2(m.GlobalPosition.X, m.GlobalPosition.Z);
				if (mp.DistanceSquaredTo(centroXZ) <= rSq || _mundo.EstaDentroDeAberturaSuelo(mp.X, mp.Y, 1.2f))
				{
					m.DespertarGravedad(new Vector3(0.0f, -1.8f, 0.0f));
				}
			}
		}
		var vehs = _mundo.Vehiculos?.ObtenerVehiculosActivos();
		if (vehs != null)
		{
			for (int i = 0; i < vehs.Count; i++)
			{
				var v = vehs[i];
				if (v == null || !IsInstanceValid(v) || v.Desintegrado) continue;
				Vector2 vp = new Vector2(v.GlobalPosition.X, v.GlobalPosition.Z);
				if (vp.DistanceSquaredTo(centroXZ) <= rSq || _mundo.EstaDentroDeAberturaSuelo(vp.X, vp.Y, 1.5f))
				{
					v.DespertarFisica();
				}
			}
		}
	}

	private string ConstruirRutaHaciaCrater(Vector3 desdePos, Vector3 haciaPos)
	{
		Vector3 delta = haciaPos - desdePos;
		delta.Y = 0.0f;
		float dist = delta.Length();
		float azDeg = delta.LengthSquared() > 0.01f ? Mathf.RadToDeg(Mathf.Atan2(delta.X, -delta.Z)) : 0.0f;
		if (azDeg < 0.0f) azDeg += 360.0f;
		string card = NombreCardinal(azDeg);
		string calleAqui = _mundo?.ObtenerCalleCercana(desdePos, 55.0f) ?? "tu ubicación";
		if (string.Equals(calleAqui, _metNombreCalle, StringComparison.OrdinalIgnoreCase))
		{
			return $"Avanza {dist:F0} m al {card} ({azDeg:000}°) por {_metNombreCalle}";
		}
		return $"Ve {dist:F0} m al {card} ({azDeg:000}°) · {calleAqui} → {_metNombreCalle}";
	}

	private void ActualizarDatosPantallaMeteorito()
	{
		if (_pantallaAlerta == null || !_pantallaAlerta.Activa) return;
		Vector3 posJ = ObtenerPosJugador();
		Vector3 camFwd = ObtenerForwardCamaraXZ();
		Vector3 toImp = _metImpactoPos - posJ;
		toImp.Y = 0.0f;
		float dist = toImp.Length();
		float angCam = Mathf.Atan2(camFwd.X, -camFwd.Z);
		float angImp = toImp.LengthSquared() > 0.01f ? Mathf.Atan2(toImp.X, -toImp.Z) : angCam;

		var d = _pantallaAlerta.Datos;
		d.Titulo = _metImpactado ? "💥 ¡METEORITO IMPACTÓ! · LUGAR EXACTO Y RUTA" : $"☄ ALERTA ROJA · METEORITO #{Math.Max(1, _metNumeroOleada)} EN TRAYECTORIA";
		d.Subtitulo = _metImpactado
			? "DEFENSA CIVIL MARACAY · UBICACIÓN DEL CRÁTER Y CÓMO LLEGAR"
			: "DEFENSA CIVIL MARACAY · SISTEMA DE ALERTA TEMPRANA";
		d.Procedencia = _metNombreOrigen;
		d.LugarExacto = _metNombreCalle;
		d.RutaComoLlegar = ConstruirRutaHaciaCrater(posJ, _metImpactoPos);
		d.DistanciaMetros = dist;
		d.CoordenadasGps = _metGpsTexto;
		d.TiempoRestanteSeg = _metTiempoRestante;
		d.DuracionTotalSeg = _metDuracionTotal;
		d.AzimutOrigenRad = _metAzimutOrigenRad - angCam;
		d.RumboImpactoRelRad = angImp - angCam;
		d.ImpactoOcurrido = _metImpactado;
		d.LineaEstado = _metImpactado
			? $"BAJAS EST: ~{_estimadoMuertos} FALLECIDOS · ~{_estimadoHeridos} HERIDOS · CRÁTER ACTIVO"
			: "🔊 RADIO EMERGENCIA ACTIVA · 🛡 ESCUDO PERSONAL: NO LETAL";
	}

	// =========================================================================
	// 4. ECLIPSE SOLAR TOTAL CON TODOS SUS EFECTOS REALES
	// =========================================================================
	private void ConstruirEclipseVisual()
	{
		_eclipseCieloRaiz = new Node3D { Name = "EclipseSolarTotal_3D", Visible = false };
		AddChild(_eclipseCieloRaiz);

		// Texturas procedurales limpias para Sol, Luna negra, Corona solar radial y Anillo de Diamante
		static ImageTexture CrearTexDisco(int sz, Color colCentro, Color colBorde, float expBorde, bool rayosCorona = false)
		{
			byte[] data = new byte[sz * sz * 4];
			float half = sz * 0.5f;
			for (int y = 0; y < sz; y++)
			{
				for (int x = 0; x < sz; x++)
				{
					float dx = (x + 0.5f - half) / half;
					float dy = (y + 0.5f - half) / half;
					float r = Mathf.Sqrt(dx * dx + dy * dy);
					float a = 0.0f;
					Color c = colCentro;
					if (rayosCorona)
					{
						float ang = Mathf.Atan2(dy, dx);
						float ray = 0.65f + 0.35f * Mathf.Sin(ang * 12.0f) * Mathf.Cos(ang * 5.0f + 0.7f);
						float ring = Mathf.Exp(-Mathf.Pow(Mathf.Max(0.0f, r - 0.34f) * 3.1f, 1.55f)) * ray;
						a = r < 0.30f ? 0.0f : Mathf.Clamp(ring, 0.0f, 1.0f);
						c = colCentro.Lerp(colBorde, Mathf.Clamp((r - 0.32f) / 0.65f, 0.0f, 1.0f));
					}
					else
					{
						if (r <= 1.0f)
						{
							a = Mathf.Clamp(Mathf.Pow(1.0f - r, expBorde) * 1.4f, 0.0f, 1.0f);
							if (expBorde < 0.15f) a = r < 0.92f ? 1.0f : Mathf.Clamp((1.0f - r) / 0.08f, 0.0f, 1.0f);
							c = colCentro.Lerp(colBorde, r);
						}
					}
					int idx = (y * sz + x) * 4;
					data[idx] = (byte)(c.R * 255);
					data[idx + 1] = (byte)(c.G * 255);
					data[idx + 2] = (byte)(c.B * 255);
					data[idx + 3] = (byte)(a * 255);
				}
			}
			return ImageTexture.CreateFromImage(Image.CreateFromData(sz, sz, false, Image.Format.Rgba8, data));
		}

		var texSol = CrearTexDisco(96, new Color(1.0f, 0.99f, 0.88f), new Color(1.0f, 0.78f, 0.38f), 0.10f);
		var texLuna = CrearTexDisco(96, new Color(0.01f, 0.015f, 0.03f), new Color(0.03f, 0.04f, 0.07f), 0.08f);
		var texCorona = CrearTexDisco(128, new Color(0.96f, 0.98f, 1.0f), new Color(0.55f, 0.78f, 1.0f), 1.0f, rayosCorona: true);
		var texDiam = CrearTexDisco(64, Colors.White, new Color(0.70f, 0.92f, 1.0f), 2.4f);

		static StandardMaterial3D MatBillboard(ImageTexture tex, bool add, int prio) => new StandardMaterial3D
		{
			AlbedoTexture = tex,
			AlbedoColor = Colors.White,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = add ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			BillboardKeepScale = true,
			DisableFog = true,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			RenderPriority = prio
		};

		_matEclipseCorona = MatBillboard(texCorona, add: true, prio: 3);
		_matEclipseDiamante = MatBillboard(texDiam, add: true, prio: 6);

		_eclipseCoronaQuad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(96.0f, 96.0f) }, MaterialOverride = _matEclipseCorona, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		_eclipseSolQuad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(36.0f, 36.0f) }, MaterialOverride = MatBillboard(texSol, add: false, prio: 4), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		_eclipseLunaQuad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(35.8f, 35.8f) }, MaterialOverride = MatBillboard(texLuna, add: false, prio: 5), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		_eclipseDiamanteQuad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(28.0f, 28.0f) }, MaterialOverride = _matEclipseDiamante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };

		_eclipseCieloRaiz.AddChild(_eclipseCoronaQuad);
		_eclipseCieloRaiz.AddChild(_eclipseSolQuad);
		_eclipseCieloRaiz.AddChild(_eclipseLunaQuad);
		_eclipseCieloRaiz.AddChild(_eclipseDiamanteQuad);
	}

	private void IniciarEclipse()
	{
		EclipseActivo = true;
		_eclipseTiempo = 0.0f;
		IntensidadEclipse = 0.08f;
		FlashAnilloDiamante = 0.0f;
		_eclipseAnilloEmitido = false;

		// Posicionar el Sol eclipsado en el cielo frontal alto para que el jugador lo admire de inmediato!
		Vector3 fwd = ObtenerForwardCamaraXZ();
		DirSolEclipse = (fwd * 0.78f + Vector3.Up * 0.62f).Normalized();

		if (_eclipseCieloRaiz != null) _eclipseCieloRaiz.Visible = true;
		float durVozEc = _mundo?.Gestor?.Audio?.ReproducirVozDesastre(AudioDestruccion.TipoVozDesastre.Eclipse) ?? 11.0f;
		_pantallaAlerta?.Mostrar(PantallaAlertaDesastre3D.ModoAlerta.Eclipse, durVozEc > 1.0f ? durVozEc : 11.0f);
		_mundo?.Combate?.MostrarAlerta("🌑 ¡ECLIPSE SOLAR TOTAL SOBRE MARACAY! MIRA AL CIELO — OSCURECIMIENTO 360° Y CAÍDA TÉRMICA", 5.8f);
		DesatarPanicoMasivoEnZona(ObtenerPosJugador(), 90.0f, cantidadNueva: _esMovil ? 6 : 12);
	}

	private void DetenerEclipse()
	{
		EclipseActivo = false;
		IntensidadEclipse = 0.0f;
		FlashAnilloDiamante = 0.0f;
		if (_eclipseCieloRaiz != null) _eclipseCieloRaiz.Visible = false;
	}

	private void ActualizarEclipse(float dt)
	{
		if (!EclipseActivo) return;
		_eclipseTiempo += dt;
		// Evolución fluida: 0 -> 100% totalidad en 13.5 segundos y permanece en totalidad dramática
		IntensidadEclipse = Mathf.Clamp(_eclipseTiempo / 13.5f, 0.0f, 1.0f);

		// Destello real de Anillo de Diamante (Perlas de Baily) justo al entrar en 84%..98%
		bool enAnillo = IntensidadEclipse >= 0.82f && IntensidadEclipse <= 0.97f;
		if (enAnillo)
		{
			float peak = 1.0f - Mathf.Abs(IntensidadEclipse - 0.90f) / 0.08f;
			FlashAnilloDiamante = Mathf.Clamp(peak, 0.0f, 1.0f);
			if (!_eclipseAnilloEmitido)
			{
				_eclipseAnilloEmitido = true;
				_mundo?.Combate?.MostrarAlerta("💍 ¡ANILLO DE DIAMANTE — ENTRANDO EN TOTALIDAD DEL ECLIPSE SOLAR!", 4.0f);
			}
		}
		else
		{
			FlashAnilloDiamante = Mathf.MoveToward(FlashAnilloDiamante, 0.0f, dt * 3.0f);
		}

		// Ubicar el disco solar + lunar + corona a 420m siguiendo a la cámara (infinito celeste)
		var cam = GetViewport()?.GetCamera3D();
		Vector3 camPos = cam != null ? cam.GlobalPosition : ObtenerPosJugador();
		Vector3 centroSol = camPos + DirSolEclipse * 420.0f;
		Vector3 rightC = DirSolEclipse.Cross(Vector3.Up);
		if (rightC.LengthSquared() < 0.01f) rightC = Vector3.Right;
		rightC = rightC.Normalized();
		Vector3 upC = rightC.Cross(DirSolEclipse).Normalized();

		if (_eclipseCieloRaiz != null) _eclipseCieloRaiz.GlobalPosition = centroSol;
		// La Luna se desliza suavemente sobre el Sol hasta cubrirlo al 100%
		float offLuna = Mathf.Lerp(40.0f, 0.0f, IntensidadEclipse);
		if (_eclipseLunaQuad != null)
		{
			_eclipseLunaQuad.Position = rightC * offLuna + upC * (offLuna * 0.22f) - DirSolEclipse * 1.2f;
		}
		if (_matEclipseCorona != null)
		{
			float aCoro = Mathf.Clamp((IntensidadEclipse - 0.55f) / 0.45f, 0.0f, 1.0f);
			_matEclipseCorona.AlbedoColor = new Color(0.90f, 0.96f, 1.0f, aCoro * (0.85f + 0.15f * Mathf.Sin(_tiempo * 3.5f)));
		}
		if (_eclipseDiamanteQuad != null && _matEclipseDiamante != null)
		{
			_eclipseDiamanteQuad.Visible = FlashAnilloDiamante > 0.04f;
			_eclipseDiamanteQuad.Position = (-rightC * 16.5f - upC * 4.2f) - DirSolEclipse * 1.6f;
			_matEclipseDiamante.AlbedoColor = new Color(1.0f, 0.98f, 0.92f, FlashAnilloDiamante);
		}

		// Actualizar pantalla holográfica flotante con telemetría astronómica en vivo
		if (_pantallaAlerta != null && _pantallaAlerta.Activa && _pantallaAlerta.Datos.Modo == PantallaAlertaDesastre3D.ModoAlerta.Eclipse)
		{
			Vector3 posJ = ObtenerPosJugador();
			var (lat, lon) = _mundo != null ? _mundo.LocalXZAGps(posJ.X, posJ.Z) : (10.2596, -67.6187);
			float tempNow = (_clima?.TemperaturaC ?? 29.0f) - IntensidadEclipse * 7.5f;
			var d = _pantallaAlerta.Datos;
			d.Titulo = IntensidadEclipse >= 0.96f ? "🌑 ECLIPSE SOLAR TOTAL · TOTALIDAD" : "🌒 ECLIPSE SOLAR EN PROGRESO";
			d.Subtitulo = "OBSERVATORIO ASTRONÓMICO MARACAY · UMBRA LUNAR";
			d.Procedencia = enAnillo ? "💍 ANILLO DE DIAMANTE VISIBLE" : "CORONA SOLAR · ESTRELLAS DE DÍA";
			d.LugarExacto = "Bóveda Celeste · Maracay";
			d.DistanciaMetros = 0.0f;
			d.CoordenadasGps = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";
			d.TemperaturaC = tempNow;
			d.Intensidad01 = IntensidadEclipse;
			d.LineaEstado = $"TEMP {tempNow:F1}°C (-{IntensidadEclipse * 7.5f:F1}°C) · LUCES AUTO ON";
		}
	}

	// =========================================================================
	// 5. CAOS FRENÉTICO DE MULTITUD + LOOP GENERAL
	// =========================================================================
	private void DesatarPanicoMasivoEnZona(Vector3 centro, float radio, int cantidadNueva)
	{
		if (_mundo?.Ambientacion == null) return;
		_mundo.Ambientacion.NotificarExplosionACiviles(centro, radio);
		int vivosActuales = _mundo.Ambientacion.ObtenerCivilesPanico()?.Count ?? 0;
		int tope = _esMovil ? 14 : 26;
		int porCrear = Math.Max(0, Math.Min(cantidadNueva, tope - vivosActuales));
		for (int i = 0; i < porCrear; i++)
		{
			float ang = (float)GD.RandRange(0.0, Mathf.Tau);
			float dist = (float)GD.RandRange(9.0, 52.0);
			Vector3 p = new Vector3(centro.X + Mathf.Cos(ang) * dist, centro.Y, centro.Z + Mathf.Sin(ang) * dist);
			p.Y = _mundo.ObtenerAlturaSuelo(p.X, p.Z);
			var modoC = (i % 2 == 0) ? CivilPanico.ModoComportamientoCivil.PanicoBrazosArriba : CivilPanico.ModoComportamientoCivil.GritandoHuyendo;
			_mundo.Ambientacion.SpawnearCivilPanicoEn(p, centro, modoC);
		}
	}

	private void ActualizarCaosMultitud(float dt)
	{
		bool caosActivo = TerremotoActivo || IncendiosActivos || MeteoritoActivo || EclipseActivo
			|| (_extremo != null && _extremo.EstaActivo);
		if (!caosActivo || _mundo == null) return;

		Vector3 posJ = ObtenerPosJugador();
		_timerSpawnCaos -= dt;
		if (_timerSpawnCaos <= 0.0f)
		{
			_timerSpawnCaos = _esMovil ? 4.5f : 2.8f;
			DesatarPanicoMasivoEnZona(posJ, 95.0f, cantidadNueva: _esMovil ? 3 : 6);
		}

		// Si hay grieta abierta, empujar suavemente hacia adentro a los civiles en el borde para que caigan por gravedad real (sin atravesar el piso del abismo!)
		var civiles = _mundo.Ambientacion?.ObtenerCivilesPanico();
		if (civiles != null && _grietaActiva && _grietaAnchoActual > 1.5f)
		{
			for (int i = 0; i < civiles.Count; i++)
			{
				var cv = civiles[i];
				if (cv == null || !IsInstanceValid(cv) || cv.Muerto) continue;
				Vector2 p2 = new Vector2(cv.GlobalPosition.X, cv.GlobalPosition.Z);
				float d = DistanciaAGrieta(p2, out Vector2 cercano, out float anchoLoc);
				if (d < anchoLoc + 0.6f && cv.GlobalPosition.Y > _grietaSueloY - 2.0f)
				{
					cv.Velocity = new Vector3((cercano.X - p2.X) * 1.4f, Mathf.Min(cv.Velocity.Y, -2.5f), (cercano.Y - p2.Y) * 1.4f);
				}
			}
		}

		// Audio ElevenLabs de multitud frenética gritando en pánico por toda la ciudad
		_timerAudioCaos -= dt;
		if (_timerAudioCaos <= 0.0f)
		{
			_timerAudioCaos = (float)GD.RandRange(4.8, 8.8);
			Vector3 posGrito = posJ + new Vector3((float)GD.RandRange(-24.0, 24.0), 1.5f, (float)GD.RandRange(-24.0, 24.0));
			_mundo.Gestor?.Audio?.ReproducirCaosMultitudDesastre(posGrito);
		}
	}

	public void Actualizar(float dt)
	{
		_tiempo += dt;

		if (TerremotoActivo || _edificiosTragados.Count > 0)
			ActualizarTerremoto(dt);

		if (IncendiosActivos || _focosIncendio.Count > 0)
			ActualizarIncendios(dt);

		if (MeteoritoActivo)
			ActualizarMeteorito(dt);

		if (EclipseActivo)
			ActualizarEclipse(dt);

		// Humo continuo saliendo del cráter del meteorito
		if (_craterActivo)
		{
			_acumHumoCrater += dt;
			if (_acumHumoCrater >= (_esMovil ? 0.65f : 0.35f))
			{
				_acumHumoCrater = 0.0f;
				_mundo?.Gestor?.CrearPuffVfx(
					_craterCentro + new Vector3((float)GD.RandRange(-5.0, 5.0), -1.0f, (float)GD.RandRange(-5.0, 5.0)),
					Vector3.Up * (float)GD.RandRange(4.5, 9.0),
					3.0f, 14.0f, 3.0f,
					new Color(0.22f, 0.16f, 0.14f, 0.62f),
					esFuego: false
				);
			}
		}

		ActualizarCaosMultitud(dt);
		ActualizarRadioEmergenciaContinua(dt);

		// Actualizar pose FIJA y cierre automático (al moverse o al terminar el relato!) de la pantalla holográfica 3D
		bool relatoEnCurso = _mundo?.Gestor?.Audio?.EstaHablandoVozDesastre ?? false;
		_pantallaAlerta?.ActualizarPoseYAnimacion(dt, _mundo?.JugadorActual, GetViewport()?.GetCamera3D(), relatoEnCurso);

		// Sincronizar shaders de terreno/asfalto (grieta + cráter) y audio loops de desastres
		_acumShaderTerreno += dt;
		if (_acumShaderTerreno >= 0.12f)
		{
			_acumShaderTerreno = 0.0f;
			if (_grietaActiva || _craterActivo) SincronizarShadersTerreno();

			float sirena01 = (MeteoritoActivo && !_metImpactado) ? 1.0f : (TerremotoActivo ? 0.42f : 0.0f);
			float sismo01 = TerremotoActivo ? IntensidadSismo : 0.0f;
			float fuego01 = _focosIncendio.Count > 0 ? Mathf.Clamp(_focosIncendio.Count / 8.0f, 0.35f, 1.0f) : 0.0f;
			float eclipse01 = EclipseActivo ? Mathf.Clamp(0.25f + IntensidadEclipse * 0.75f, 0.0f, 1.0f) : 0.0f;
			_mundo?.Gestor?.Audio?.ActualizarAudioDesastres(sirena01, sismo01, fuego01, eclipse01);
		}
	}

	private void ActualizarRadioEmergenciaContinua(float dt)
	{
		if (SilenciarRadioGenericaPorMision || _extremo == null || !_extremo.EstaActivo || _mundo?.Gestor?.Audio == null) return;
		var audio = _mundo.Gestor.Audio;

		// Si ya hay una transmisión hablando, dejarla terminar con naturalidad
		if (audio.EstaHablandoVozDesastre) return;

		// Dejar libre la frecuencia durante los últimos 11s de impacto de meteorito
		if (MeteoritoActivo && !_metImpactado && _metTiempoRestante < 11.5f) return;

		_timerRadioEmergencia -= dt;
		if (_timerRadioEmergencia > 0.0f) return;

		int edDan = _mundo.EdificiosDanados;
		_estimadoMuertos = Math.Max(_estimadoMuertos + GD.RandRange(1, 3), 8 + edDan * 2);
		_estimadoHeridos = Math.Max(_estimadoHeridos + GD.RandRange(2, 8), 35 + edDan * 6);

		// Bolsa barajada (shuffle bag) de 16 transmisiones humanas distintas: JAMÁS repite la misma hasta agotar todas!
		if (_bolsaRadio.Count == 0)
		{
			var pool = new List<AudioDestruccion.TipoVozDesastre>
			{
				AudioDestruccion.TipoVozDesastre.RadioHumano1,
				AudioDestruccion.TipoVozDesastre.RadioHumano2,
				AudioDestruccion.TipoVozDesastre.RadioHumano3,
				AudioDestruccion.TipoVozDesastre.RadioHumano4,
				AudioDestruccion.TipoVozDesastre.RadioBajas1,
				AudioDestruccion.TipoVozDesastre.RadioBajas2,
				AudioDestruccion.TipoVozDesastre.RadioRutas1,
				AudioDestruccion.TipoVozDesastre.RadioRutas2,
				AudioDestruccion.TipoVozDesastre.RadioSituacion1,
				AudioDestruccion.TipoVozDesastre.RadioSituacion2,
			};
			switch (_tipoClimaActual)
			{
				case ClimaExtremoMaracay.TipoClimaExtremo.Meteorito:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioMeteoritoOleada);
					break;
				case ClimaExtremoMaracay.TipoClimaExtremo.TornadoEf4:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioTornado);
					break;
				case ClimaExtremoMaracay.TipoClimaExtremo.Terremoto:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioTerremotoReplicas);
					break;
				case ClimaExtremoMaracay.TipoClimaExtremo.IncendiosUrbanos:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioIncendiosHumo);
					break;
				case ClimaExtremoMaracay.TipoClimaExtremo.HuracanInundacion:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioHuracan);
					break;
				case ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal:
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioMeteoritoOleada);
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioTornado);
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioTerremotoReplicas);
					pool.Add(AudioDestruccion.TipoVozDesastre.RadioIncendiosHumo);
					break;
			}
			// Fisher-Yates shuffle
			for (int i = pool.Count - 1; i > 0; i--)
			{
				int j = GD.RandRange(0, i);
				(pool[i], pool[j]) = (pool[j], pool[i]);
			}
			// Evitar que el primero de la nueva bolsa sea igual al último reproducido
			if (pool.Count > 1 && pool[0] == _ultimoClipRadio)
			{
				(pool[0], pool[pool.Count - 1]) = (pool[pool.Count - 1], pool[0]);
			}
			foreach (var item in pool) _bolsaRadio.Enqueue(item);
		}

		var clip = _bolsaRadio.Dequeue();
		_ultimoClipRadio = clip;
		audio.ReproducirVozDesastre(clip);

		// Cadencia humana natural (14..23 segundos de respiro entre reportes reales, jamás spam continuo)
		_timerRadioEmergencia = (float)GD.RandRange(14.0, 23.0);
	}

	private void SincronizarShadersTerreno(bool forzarColision = false)
	{
		if (_clima != null)
		{
			_clima.AplicarParametrosGrietaYCrater(
				_grietaActiva ? 1.0f : 0.0f,
				new Vector4(_grietaA.X, _grietaA.Y, _grietaB.X, _grietaB.Y),
				_grietaAnchoActual,
				_craterActivo ? new Vector4(_craterCentro.X, _craterCentro.Z, _craterRadio, _craterCalor) : Vector4.Zero,
				_grietaSinZigZag ? 1.0f : 0.0f
			);
		}
		if (_mundo == null) return;
		Vector2 cCrater = new Vector2(_craterCentro.X, _craterCentro.Z);
		bool cambioEstado = forzarColision
			|| _grietaActiva != _colGrietaPrev
			|| _craterActivo != _colCraterPrev
			|| (_grietaActiva && (Mathf.Abs(_grietaAnchoActual - _colAnchoGrietaPrev) >= 0.85f || (_grietaAnchoActual >= _grietaAnchoObj - 0.05f && _colAnchoGrietaPrev < _grietaAnchoObj - 0.05f)))
			|| (_craterActivo && (Mathf.Abs(_craterRadio - _colCraterRadioPrev) >= 0.4f || cCrater.DistanceSquaredTo(_colCraterCentroPrev) > 0.25f));
		if (cambioEstado)
		{
			_colGrietaPrev = _grietaActiva;
			_colCraterPrev = _craterActivo;
			_colAnchoGrietaPrev = _grietaAnchoActual;
			_colCraterCentroPrev = cCrater;
			_colCraterRadioPrev = _craterRadio;
			_mundo.ActualizarColisionGrietaYCrater(
				_grietaActiva, _grietaA, _grietaB, _grietaAnchoActual, _grietaSinZigZag,
				_craterActivo, cCrater, _craterRadio
			);
			if (_grietaActiva)
			{
				DespertarEntidadesSobreAbertura((_grietaA + _grietaB) * 0.5f, _grietaA.DistanceTo(_grietaB) * 0.55f + _grietaAnchoActual + 4.0f);
			}
		}
	}

	private void LimpiarFallaSolo()
	{
		_grietaActiva = false;
		_grietaAnchoActual = 0.0f;
		if (_fallaRaiz != null && IsInstanceValid(_fallaRaiz))
		{
			_fallaRaiz.QueueFree();
			_fallaRaiz = null;
		}
		// Ocultar vehículos que quedaron enterrados bajo la calzada al cerrarse la falla (cero chatarra incrustada en el asfalto!)
		foreach (var vt in _vehiculosTragados)
		{
			if (vt.Nodo == null || !IsInstanceValid(vt.Nodo)) continue;
			float yCalle = _mundo != null ? _mundo.ObtenerAlturaSuelo(vt.Nodo.GlobalPosition.X, vt.Nodo.GlobalPosition.Z) : _grietaSueloY;
			if (vt.Nodo.GlobalPosition.Y < yCalle - 1.15f)
			{
				vt.Nodo.Freeze = true;
				vt.Nodo.CollisionLayer = 0;
				vt.Nodo.CollisionMask = 0;
				vt.Nodo.GlobalPosition = new Vector3(vt.Nodo.GlobalPosition.X, -85.0f, vt.Nodo.GlobalPosition.Z);
				vt.Nodo.Visible = false;
			}
		}
		_edificiosTragados.Clear();
		_vehiculosTragados.Clear();
		_idsVehiculosTragados.Clear();
	}

	private void LimpiarFallaYCrater()
	{
		LimpiarFallaSolo();
		_craterActivo = false;
		_craterRadio = 0.0f;
		if (_craterRaiz != null && IsInstanceValid(_craterRaiz))
		{
			_craterRaiz.QueueFree();
			_craterRaiz = null;
		}
		_focosIncendio.Clear();
		if (_llamasNodo != null) _llamasNodo.Visible = false;
		foreach (var l in _lucesIncendio) if (l != null) l.Visible = false;
		SincronizarShadersTerreno(forzarColision: true);

		// Si el jugador estaba explorando dentro de la grieta o el cráter cuando se cerró el desastre, subirlo suavemente a la calzada
		var jug = _mundo?.JugadorActual;
		if (jug != null && IsInstanceValid(jug) && !jug.EnVehiculo)
		{
			float ySup = _mundo.ObtenerAlturaSuelo(jug.GlobalPosition.X, jug.GlobalPosition.Z);
			if (jug.GlobalPosition.Y < ySup - 1.0f)
			{
				jug.GlobalPosition = new Vector3(jug.GlobalPosition.X, ySup + 0.35f, jug.GlobalPosition.Z);
				jug.Velocity = Vector3.Zero;
			}
		}
	}

	private Vector3 ObtenerPosJugador()
	{
		if (_mundo?.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual))
			return _mundo.JugadorActual.GlobalPosition;
		var cam = GetViewport()?.GetCamera3D();
		return cam != null ? cam.GlobalPosition : Vector3.Zero;
	}

	private Vector3 ObtenerForwardCamaraXZ()
	{
		var cam = GetViewport()?.GetCamera3D();
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : Vector3.Forward;
		fwd.Y = 0.0f;
		return fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
	}

	private static string NombreCardinal(float azDeg)
	{
		if (azDeg >= 337.5f || azDeg < 22.5f) return "NORTE";
		if (azDeg < 67.5f) return "NORESTE";
		if (azDeg < 112.5f) return "ESTE";
		if (azDeg < 157.5f) return "SURESTE";
		if (azDeg < 202.5f) return "SUR";
		if (azDeg < 247.5f) return "SUROESTE";
		if (azDeg < 292.5f) return "OESTE";
		return "NOROESTE";
	}
}

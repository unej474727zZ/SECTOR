using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Interior navegable completo de un edificio real de Maracay (Nivel 1 de la Burbuja Activa).
/// Genera en ~2–3 draw calls de cascarón:
/// - Paredes exteriores con vanos reales (puertas, portones, santamarías y ventanas transparentes rompibles).
/// - Pisos y losa de azotea recortados con precisión matemática (Sutherland-Hodgman) para escaleras o foso de ascensor.
/// - Escaleras con rampa de colisión lisa (60 FPS sin vibraciones) o Ascensor funcional multi-piso hasta la Azotea.
/// - Caseta de azotea con puerta metálica real + parapeto perimetral para combate desde los techos.
/// - Tabiques interiores con puertas de madera + "Corotos" reactivos CC0 con física Jolt dormida bajo demanda.
/// </summary>
public partial class EdificioInterior : Node3D
{
	public Mundo.EdificioRegistro Registro { get; private set; }
	public bool PromovidoADestructible { get; private set; } = false;
	public float PisoBaseY { get; private set; }
	public float AltoPiso { get; private set; }
	public int Pisos { get; private set; }

	public IReadOnlyList<PuertaInteractiva> Puertas => _puertas;
	public IReadOnlyList<VidrioRompible> Vidrios => _vidrios;
	public IReadOnlyList<CorotoReactivo> Corotos => _corotos;
	public AscensorInteractivo Ascensor => _ascensor;
	public HuecoVertical Hueco => _hueco;

	private HuecoVertical _hueco;
	private Mundo _mundo;
	private GestorDestruccion _gestor;
	private InterioresManager _manager;
	private bool _esMovil;

	private Node3D _cascaronEstatico;
	private Node3D _contenedorPuertas;
	private Node3D _contenedorVidrios;
	private Node3D _contenedorCorotos;
	private Node3D _contenedorVertical;

	private readonly List<PuertaInteractiva> _puertas = new();
	private readonly List<VidrioRompible> _vidrios = new();
	private readonly List<CorotoReactivo> _corotos = new();
	private readonly List<PiezaEstructural> _piezasVerticales = new();
	private readonly Dictionary<int, (Vector2 A, Vector2 B)> _tabiquesPorPiso = new();
	private AscensorInteractivo _ascensor;
	private bool _evaluandoVertical = false;

	private struct AberturaVano
	{
		public float UStart;
		public float UEnd;
		public float YBotRel; // relativo a yFloorBot
		public float YTopRel;
		public bool EsPuerta;
		public TipoPuertaInteractiva TipoPuerta;
		public int IndicePersistente;
	}

	public struct HuecoVertical
	{
		public bool Existe;
		public bool EsAscensor;
		public Vector2 Centro;
		public float MinX, MaxX, MinZ, MaxZ;
		public float YawRad; // 0 = entrada hacia +Z, PI/2 = entrada hacia +X
		public Vector2 DirSubidaXZ; // Sentido longitudinal de subida hacia azotea/siguiente piso
	}

	/// <summary>
	/// Cotas canónicas compartidas entre EdificioInterior y EdificioDestructible para que
	/// pisos, escaleras, barandas, ascensores y casetas coincidan al milímetro tras impactos.
	/// </summary>
	public static void CalcularCotasPisos(Mundo.EdificioRegistro reg, out float pisoBaseY, out float altoPiso, out int pisos)
	{
		pisos = Math.Max(1, reg.Pisos);
		if (EsEdificioMinasGrill(reg))
		{
			// Minas Grill en Av. Bolívar: alinear planta baja casi al ras de la acera frontal (Y~7.6..8.4) eliminando la rampa empinada
			pisoBaseY = Mathf.Clamp(8.38f, reg.BaseY + 0.45f, reg.TopY - 3.20f);
			float altoTotalMg = Mathf.Max(3.40f, reg.TopY - pisoBaseY);
			altoPiso = altoTotalMg / pisos;
			return;
		}
		// Elevar losa de planta baja +18cm sobre el terreno más alto REAL de toda la huella (reg.MaxGroundY)
		// para que la grama/tierra/calle JAMÁS traspase la sala ni deje escaleras o puertas a mitad del piso!
		float pisoPorAlto = (reg.TopY - reg.Alto) + 0.18f;
		float pisoPorTerreno = reg.MaxGroundY > -5000.0f ? (reg.MaxGroundY + 0.18f) : pisoPorAlto;
		pisoBaseY = Mathf.Clamp(Mathf.Max(pisoPorAlto, pisoPorTerreno), reg.BaseY + 0.45f, reg.TopY - 2.60f);
		float altoTotal = Mathf.Max(2.85f, reg.TopY - pisoBaseY);
		altoPiso = altoTotal / pisos;
	}

	public void Inicializar(
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio planAccesos,
		InterioresManager.EstadoEdificioPersistente estado,
		Mundo mundo,
		GestorDestruccion gestor,
		InterioresManager manager,
		bool esMovil)
	{
		BibliotecaInteriores.AsegurarInicializado();
		Registro = reg;
		_mundo = mundo;
		_gestor = gestor;
		_manager = manager;
		_esMovil = esMovil;

		Name = $"Interior_Ed{reg.Id:D4}";

		_cascaronEstatico = new Node3D { Name = "CascaronEstatico" };
		_contenedorPuertas = new Node3D { Name = "Puertas" };
		_contenedorVidrios = new Node3D { Name = "Vidrios" };
		_contenedorCorotos = new Node3D { Name = "Corotos" };
		_contenedorVertical = new Node3D { Name = "CirculacionVertical" };
		AddChild(_cascaronEstatico);
		AddChild(_contenedorPuertas);
		AddChild(_contenedorVidrios);
		AddChild(_contenedorCorotos);
		AddChild(_contenedorVertical);

		// Asegurar orientación horaria (CW en XZ) para normales exteriores consistentes
		Vector2[] fp = AsegurarPoligonoCW(reg.Footprint);
		int[] roofTris = reg.RoofTris;
		if (fp != reg.Footprint)
		{
			// Si invertimos fp, invertir también índices de triángulos
			roofTris = new int[reg.RoofTris.Length];
			int n = fp.Length;
			for (int i = 0; i + 2 < roofTris.Length; i += 3)
			{
				roofTris[i] = n - 1 - reg.RoofTris[i];
				roofTris[i + 1] = n - 1 - reg.RoofTris[i + 2];
				roofTris[i + 2] = n - 1 - reg.RoofTris[i + 1];
			}
		}

		CalcularCotasPisos(reg, out float pBaseY, out float aPiso, out int numPisos);
		Pisos = numPisos;
		PisoBaseY = pBaseY;
		AltoPiso = aPiso;

		float styleSeed = ((reg.Id * 73 + reg.ColorIdx * 19) % 100) / 100.0f;
		bool esComercio = planAccesos.EsComercio;

		// 1. Determinar núcleo vertical (Escalera o Ascensor con acceso real a la Azotea)
		HuecoVertical hueco = CalcularNucleoVertical(fp, reg, planAccesos);
		_hueco = hueco;

		// 2. Planificar vanos de puertas, portones y ventanas por cada arista y piso
		var vanosPorAristaPiso = PlanificarVanos(fp, reg, planAccesos, styleSeed);

		// 3. Construir el cascarón unificado (fachada exterior con huecos + forro interior + losas con recorte + azotea)
		ConstruirCascaronYMallas(fp, roofTris, reg, vanosPorAristaPiso, hueco, styleSeed, estado);

		// 4. Construir escalera con rampa lisa o ascensor funcional + caseta de azotea con puerta metálica
		if (hueco.Existe)
		{
			if (hueco.EsAscensor)
			{
				ConstruirAscensorYCaseta(hueco, estado);
				_mundo?.Ambientacion?.DespejarTechoParaInterior(reg, hueco.MinX - 0.35f, hueco.MaxX + 0.35f, hueco.MinZ - 0.35f, hueco.MaxZ + 0.35f, true);
			}
			else
			{
				ConstruirEscaleraYCaseta(fp, hueco, estado);
			}
		}
		else
		{
			// Sin caseta propia, pero sí tiene parapeto perimetral: despejar tanques que rocen el borde
			_mundo?.Ambientacion?.DespejarTechoParaInterior(reg, 0, 0, 0, 0, false);
		}

		// 5. Construir tabiques interiores con puertas de madera + amoblar con corotos reactivos CC0
		ConstruirTabiquesYCorotos(fp, reg, planAccesos, hueco, esComercio, estado);
	}

	private static Vector2[] AsegurarPoligonoCW(Vector2[] fp)
	{
		float area2 = 0.0f;
		int n = fp.Length;
		for (int i = 0; i < n; i++)
		{
			Vector2 a = fp[i];
			Vector2 b = fp[(i + 1) % n];
			area2 += (a.X * b.Y - b.X * a.Y);
		}
		if (area2 >= 0.0f) return fp;
		var rev = new Vector2[n];
		for (int i = 0; i < n; i++) rev[i] = fp[n - 1 - i];
		return rev;
	}

	private HuecoVertical CalcularNucleoVertical(Vector2[] fp, Mundo.EdificioRegistro reg, InterioresManager.PlanAccesosEdificio plan)
	{
		// Todos los edificios de 2+ pisos llevan escalera (2..4) o ascensor (5..16).
		// También damos escalera a la azotea a Casa #70 (id=1) y casas de 1 piso amplias (>= 65 m²) con platabanda!
		bool mereceAccesoAzotea = (Pisos >= 2) || (reg.Id == 1) || (reg.Area >= 68.0f && reg.RoofStyle == 0);
		if (!mereceAccesoAzotea) return default;

		bool quiereAscensor = Pisos >= 5;
		float reqHalfW = quiereAscensor ? 1.15f : 0.92f;
		float reqHalfL = quiereAscensor ? 1.15f : 1.90f;

		// Búsqueda rápida en rejilla del polo interior con mayor holgura lejos de bordes y puertas
		float minX = reg.MinX + 1.0f;
		float maxX = reg.MaxX - 1.0f;
		float minZ = reg.MinZ + 1.0f;
		float maxZ = reg.MaxZ - 1.0f;
		if (maxX <= minX || maxZ <= minZ) return default;

		bool largoEnX = (reg.MaxX - reg.MinX) >= (reg.MaxZ - reg.MinZ);
		float hx = largoEnX ? reqHalfL : reqHalfW;
		float hz = largoEnX ? reqHalfW : reqHalfL;

		Vector2 mejorPos = reg.CentroXZ;
		float mejorHx = hx;
		float mejorHz = hz;
		Vector2 mejorDirSubida = largoEnX ? new Vector2(1.0f, 0.0f) : new Vector2(0.0f, 1.0f);
		float mejorScore = -1.0f;
		const int steps = 8;

		float MedirDespejePlano(Vector2 centro, float candHx, float candHz, Vector2 dir2)
		{
			bool axisX = Mathf.Abs(dir2.X) > 0.5f;
			Vector2 lat = new Vector2(-dir2.Y, dir2.X);
			Vector2 baseBorde = centro + dir2 * (axisX ? candHx : candHz);
			float libre = 0.0f;
			for (float d = 0.25f; d <= 3.60f; d += 0.25f)
			{
				Vector2 pC = baseBorde + dir2 * d;
				Vector2 pL = pC - lat * 0.38f;
				Vector2 pR = pC + lat * 0.38f;
				if (!PuntoEnPoligono(pC, fp) || !PuntoEnPoligono(pL, fp) || !PuntoEnPoligono(pR, fp)) break;
				if (DistanciaMinimaAPerimetro(pC, fp) < 0.45f ||
				    DistanciaMinimaAPerimetro(pL, fp) < 0.38f ||
				    DistanciaMinimaAPerimetro(pR, fp) < 0.38f) break;
				libre = d;
			}
			return libre;
		}

		void BuscarHuecoEnRejilla(float candHx, float candHz, float pad, float minDespejeExtremos)
		{
			bool axisX = candHx >= candHz;
			Vector2 dirAxis = axisX ? new Vector2(1.0f, 0.0f) : new Vector2(0.0f, 1.0f);

			for (int ix = 0; ix <= steps; ix++)
			{
				float x = Mathf.Lerp(minX, maxX, ix / (float)steps);
				for (int iz = 0; iz <= steps; iz++)
				{
					float z = Mathf.Lerp(minZ, maxZ, iz / (float)steps);
					Vector2 cand = new Vector2(x, z);
					if (!RectanguloDentroDePoligono(cand, candHx + pad, candHz + pad, fp)) continue;

					float minDistBorde = DistanciaMinimaAPerimetro(cand, fp);
					float despPos = MedirDespejePlano(cand, candHx, candHz, dirAxis);
					float despNeg = MedirDespejePlano(cand, candHx, candHz, -dirAxis);
					float minDesp = Mathf.Min(despPos, despNeg);
					if (!quiereAscensor && minDesp < minDespejeExtremos) continue;

					// Evitar tapar puertas exteriores o caer justo detrás de ellas
					float penPuerta = 0.0f;
					foreach (var acc in plan.Accesos)
					{
						float dP = cand.DistanceTo(acc.PosicionXZ);
						if (dP < 1.85f) penPuerta += (1.85f - dP) * 5.0f + 2.5f;
						else if (dP < 2.65f) penPuerta += (2.65f - dP) * 1.9f;
					}

					// Para escaleras: adosarlas ordenadamente junto a una pared lateral interior (0.35..1.25m de holgura lateral)
					// en vez de dejarlas plantadas en el medio del salón ("a mitad del piso"), conservando desembarcos despejados!
					float score;
					if (quiereAscensor)
					{
						score = minDistBorde + minDesp * 1.40f + Mathf.Max(despPos, despNeg) * 0.45f - penPuerta;
					}
					else
					{
						float holguraParedLat = Mathf.Max(0.0f, minDistBorde - Mathf.Min(candHx, candHz));
						float bonoPared = -Mathf.Abs(holguraParedLat - 0.55f) * 2.20f;
						float penCentro = Mathf.Max(0.0f, holguraParedLat - 1.45f) * 1.65f;
						score = bonoPared - penCentro + Mathf.Min(minDesp, 2.2f) * 1.55f + Mathf.Min(Mathf.Max(despPos, despNeg), 3.0f) * 0.30f - penPuerta;
					}
					if (score > mejorScore)
					{
						mejorScore = score;
						mejorPos = cand;
						mejorHx = candHx;
						mejorHz = candHz;
						mejorDirSubida = despPos >= despNeg ? dirAxis : -dirAxis;
					}
				}
			}
		}

		// Probar ambas orientaciones con buen despeje en ambos extremos (entrada inferior y desembarco superior)
		BuscarHuecoEnRejilla(hx, hz, 0.35f, 1.45f);
		if (!quiereAscensor)
			BuscarHuecoEnRejilla(hz, hx, 0.35f, 1.45f);

		// Escalera estándar (3.1m) en ambas orientaciones
		if (mejorScore < 0.0f && !quiereAscensor)
		{
			float sHx = largoEnX ? 1.55f : reqHalfW;
			float sHz = largoEnX ? reqHalfW : 1.55f;
			BuscarHuecoEnRejilla(sHx, sHz, 0.28f, 1.20f);
			BuscarHuecoEnRejilla(sHz, sHx, 0.28f, 1.20f);
		}

		if (mejorScore < 0.0f)
		{
			// Último recurso compacto para casas 2+ pisos estrechas (1.7m x 2.5m o 1.56m x 2.3m)
			float cHx = largoEnX ? 1.25f : 0.85f;
			float cHz = largoEnX ? 0.85f : 1.25f;
			BuscarHuecoEnRejilla(cHx, cHz, 0.20f, 0.95f);
			if (!quiereAscensor) BuscarHuecoEnRejilla(cHz, cHx, 0.20f, 0.95f);
			if (mejorScore < 0.0f)
			{
				cHx = largoEnX ? 1.15f : 0.78f;
				cHz = largoEnX ? 0.78f : 1.15f;
				BuscarHuecoEnRejilla(cHx, cHz, 0.16f, 0.65f);
				if (!quiereAscensor) BuscarHuecoEnRejilla(cHz, cHx, 0.16f, 0.65f);
			}
			if (mejorScore < 0.0f)
			{
				cHx = hx;
				cHz = hz;
				if (!RectanguloDentroDePoligono(reg.CentroXZ, cHx + 0.15f, cHz + 0.15f, fp))
					return default;
				mejorPos = reg.CentroXZ;
				mejorHx = cHx;
				mejorHz = cHz;
				mejorDirSubida = largoEnX ? new Vector2(1.0f, 0.0f) : new Vector2(0.0f, 1.0f);
			}
			quiereAscensor = false;
		}

		return new HuecoVertical
		{
			Existe = true,
			EsAscensor = quiereAscensor,
			Centro = mejorPos,
			MinX = mejorPos.X - mejorHx,
			MaxX = mejorPos.X + mejorHx,
			MinZ = mejorPos.Y - mejorHz,
			MaxZ = mejorPos.Y + mejorHz,
			YawRad = (mejorHx > mejorHz) ? Mathf.Pi * 0.5f : 0.0f,
			DirSubidaXZ = mejorDirSubida
		};
	}

	private Dictionary<(int edge, int piso), List<AberturaVano>> PlanificarVanos(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		float styleSeed)
	{
		var dict = new Dictionary<(int, int), List<AberturaVano>>();
		int n = fp.Length;
		int idxPuertaCounter = 0;
		int idxVidrioCounter = 0;

		float altoPuertaStd = Mathf.Clamp(AltoPiso - 0.36f, 2.05f, 2.26f);
		float altoPorton = Mathf.Clamp(AltoPiso - 0.28f, 2.38f, 2.82f);

		// 1. Insertar puertas y portones asignados en Planta Baja (piso 0)
		foreach (var acc in plan.Accesos)
		{
			int edge = acc.IndiceArista;
			if (edge < 0 || edge >= n) continue;
			float wallLen = fp[edge].DistanceTo(fp[(edge + 1) % n]);
			float w = Mathf.Clamp(acc.Ancho, 0.95f, Mathf.Max(0.95f, wallLen - 0.50f));
			float h = (acc.Tipo == TipoPuertaInteractiva.PortonGarajeDoble || acc.Tipo == TipoPuertaInteractiva.SantaMariaComercial)
				? altoPorton
				: altoPuertaStd;

			float uCenter = Mathf.Clamp(acc.UEnArista, w * 0.5f + 0.28f, wallLen - w * 0.5f - 0.28f);
			var key = (edge, 0);
			if (!dict.TryGetValue(key, out var list)) { list = new List<AberturaVano>(); dict[key] = list; }

			// Verificar no solapar con otro acceso en la misma arista
			float uA = uCenter - w * 0.5f;
			float uB = uCenter + w * 0.5f;
			bool choca = false;
			foreach (var ex in list)
			{
				if (uA < ex.UEnd + 0.32f && uB > ex.UStart - 0.32f) { choca = true; break; }
			}
			if (choca) continue;

			list.Add(new AberturaVano
			{
				UStart = uA,
				UEnd = uB,
				YBotRel = 0.0f,
				YTopRel = h,
				EsPuerta = true,
				TipoPuerta = acc.Tipo,
				IndicePersistente = idxPuertaCounter++
			});
		}

		// 2. Insertar ventanas reales transparentes en todas las fachadas despejadas (PB y pisos superiores)
		float winYBot = Mathf.Clamp(AltoPiso * 0.31f, 0.85f, 1.05f);
		float winYTop = Mathf.Clamp(AltoPiso * 0.76f, winYBot + 0.90f, AltoPiso - 0.34f);

		// Limitar ventanas físicas reales en torres muy altas a máx. 6 pisos con vidrio interactivo y el resto huecos limpios o ventana abierta
		for (int edge = 0; edge < n; edge++)
		{
			bool aristaDespejada = edge < plan.AristasDespejadas.Length && plan.AristasDespejadas[edge];
			if (!aristaDespejada) continue;

			Vector2 p0 = fp[edge];
			Vector2 p1 = fp[(edge + 1) % n];
			float wallLen = p0.DistanceTo(p1);
			if (wallLen < 2.25f) continue;

			Vector2 dirEdge = (p1 - p0) / wallLen;
			Vector2 outEdge = new Vector2(dirEdge.Y, -dirEdge.X);

			float bayW = 3.05f;
			int maxVentanasEdge = Mathf.Clamp((int)((wallLen - 0.8f) / bayW), 1, _esMovil ? 3 : 5);
			float step = (wallLen - 0.90f) / maxVentanasEdge;
			float winW = Mathf.Clamp(step * 0.54f, 1.05f, 1.75f);

			// En muros largos parcialmente adosados, verificar qué bahías de ventana tienen aire libre real al frente
			bool[] bahiaDespejada = new bool[maxVentanasEdge];
			for (int k = 0; k < maxVentanasEdge; k++)
			{
				float uCenter = 0.45f + (k + 0.5f) * step;
				Vector2 posWin = p0 + dirEdge * uCenter;
				bahiaDespejada[k] = _mundo == null ||
					(_mundo.EstaLibreDeOtrosEdificios(posWin.X + outEdge.X * 0.80f, posWin.Y + outEdge.Y * 0.80f, reg.Id, 0.42f) &&
					 _mundo.EstaLibreDeOtrosEdificios(posWin.X + outEdge.X * 1.45f, posWin.Y + outEdge.Y * 1.45f, reg.Id, 0.48f));
			}

			for (int piso = 0; piso < Pisos; piso++)
			{
				var key = (edge, piso);
				if (!dict.TryGetValue(key, out var list)) { list = new List<AberturaVano>(); dict[key] = list; }

				for (int k = 0; k < maxVentanasEdge; k++)
				{
					if (!bahiaDespejada[k]) continue;
					float uCenter = 0.45f + (k + 0.5f) * step;
					float uA = uCenter - winW * 0.5f;
					float uB = uCenter + winW * 0.5f;
					if (uA < 0.35f || uB > wallLen - 0.35f) continue;

					bool solapa = false;
					foreach (var ex in list)
					{
						if (uA < ex.UEnd + 0.36f && uB > ex.UStart - 0.36f) { solapa = true; break; }
					}
					if (solapa) continue;

					list.Add(new AberturaVano
					{
						UStart = uA,
						UEnd = uB,
						YBotRel = winYBot,
						YTopRel = winYTop,
						EsPuerta = false,
						IndicePersistente = idxVidrioCounter++
					});
				}

				list.Sort((a, b) => a.UStart.CompareTo(b.UStart));
			}
		}

		return dict;
	}

	private void ConstruirCascaronYMallas(
		Vector2[] fp,
		int[] roofTris,
		Mundo.EdificioRegistro reg,
		Dictionary<(int edge, int piso), List<AberturaVano>> vanos,
		HuecoVertical hueco,
		float styleSeed,
		InterioresManager.EstadoEdificioPersistente estado)
	{
		var stExt = new SurfaceTool();
		stExt.Begin(Mesh.PrimitiveType.Triangles);

		var stInt = new SurfaceTool();
		stInt.Begin(Mesh.PrimitiveType.Triangles);

		var stPisos = new SurfaceTool();
		stPisos.Begin(Mesh.PrimitiveType.Triangles);

		var stMarcos = new SurfaceTool();
		stMarcos.Begin(Mesh.PrimitiveType.Triangles);

		var carasCol = new List<Vector3>(512);

		float grosorPared = 0.24f;
		Color colWallBase = _gestor != null ? _gestor.ObtenerColorFachada(reg.ColorIdx) : new Color(0.84f, 0.80f, 0.72f);
		Color colIntTop = new Color(0.88f, 0.85f, 0.79f);
		Color colIntBot = new Color(0.70f, 0.67f, 0.62f);
		Color colJamba = new Color(0.84f, 0.83f, 0.80f);
		Color colTecho = Mundo.ObtenerColorTecho(reg.RoofStyle);
		Color colPisoInt = new Color(0.76f, 0.72f, 0.65f);
		Color colCieloInt = new Color(0.86f, 0.85f, 0.82f);

		int n = fp.Length;
		Mundo.TechoInclinadoInfo techoInfo = Mundo.CalcularTechoInclinado(reg);
		bool esTechoInclinado = techoInfo.EsInclinado;
		Color colCenefa = new Color(
			Mathf.Min(1.0f, colWallBase.R * 0.94f + 0.10f),
			Mathf.Min(1.0f, colWallBase.G * 0.94f + 0.10f),
			Mathf.Min(1.0f, colWallBase.B * 0.94f + 0.09f),
			1.0f
		);

		// 1. Paredes exteriores con vanos reales + faldón de cimiento + sellado de esquinas cóncavas + parapeto o hastiales/aleros
		for (int i = 0; i < n; i++)
		{
			Vector2 p0 = fp[i];
			Vector2 p1 = fp[(i + 1) % n];
			float wallLen = p0.DistanceTo(p1);
			if (wallLen < 0.004f) continue;

			Vector2 dir2 = (p1 - p0) / wallLen;
			Vector3 dir3 = new Vector3(dir2.X, 0.0f, dir2.Y);
			Vector3 outNormal = new Vector3(dir2.Y, 0.0f, -dir2.X);
			Vector3 inOff = -outNormal * grosorPared;

			// Sellar esquinas interiores cóncavas (reflex > 180°) para que NINGÚN edificio en L/U muestre grietas verticales hacia el cielo
			int nextIdx = (i + 1) % n;
			for (int step = 0; step < n - 1; step++)
			{
				Vector2 np0 = fp[nextIdx];
				Vector2 np1 = fp[(nextIdx + 1) % n];
				float nLen = np0.DistanceTo(np1);
				if (nLen >= 0.004f)
				{
					Vector2 nDir2 = (np1 - np0) / nLen;
					float crossCorner = dir2.X * nDir2.Y - dir2.Y * nDir2.X;
					if (crossCorner < -0.05f)
					{
						Vector3 nOut = new Vector3(nDir2.Y, 0.0f, -nDir2.X);
						Vector2 cA = p1 + new Vector2(-outNormal.X, -outNormal.Z) * grosorPared;
						Vector2 cB = p1 + new Vector2(-nOut.X, -nOut.Z) * grosorPared;
						if (cA.DistanceSquaredTo(cB) > 0.0004f)
						{
							Vector3 cNorm = (-outNormal - nOut);
							cNorm = cNorm.LengthSquared() > 1e-4f ? cNorm.Normalized() : -outNormal;
							EmitirCaraInterior(stInt, carasCol, cA, cB, PisoBaseY, PisoBaseY + Pisos * AltoPiso, cNorm, colIntTop, colIntBot);
						}
					}
					break;
				}
				nextIdx = (nextIdx + 1) % n;
			}
			Basis wallBasis = new Basis(dir3, Vector3.Up, -outNormal);
			// UV2.y negativo indica a fachada_maracay.gdshader que este muro ya tiene vanos reales recortados (0 ventanas pintadas falsas)
			Vector2 uv2Wall = new Vector2(styleSeed, -wallLen);

			// 1A. Faldón de cimiento bajo PisoBaseY hasta reg.BaseY (cero edificios flotando en calles inclinadas)
			if (PisoBaseY > reg.BaseY + 0.05f)
			{
				EmitirBloqueParedExterior(stExt, carasCol, p0, dir2, outNormal, 0.0f, wallLen, reg.BaseY, PisoBaseY,
					0.0f, 0.0f, uv2Wall, colWallBase * 0.88f, colWallBase * 0.80f, conColision: true);
			}

			// 1B. Cada piso con sus vanos reales
			for (int piso = 0; piso < Pisos; piso++)
			{
				float y0 = PisoBaseY + piso * AltoPiso;
				float y1 = y0 + AltoPiso;
				vanos.TryGetValue((i, piso), out var listaVanos);

				if (listaVanos == null || listaVanos.Count == 0)
				{
					EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
						0.0f, wallLen, y0, y1, piso, piso + 1.0f, uv2Wall, colWallBase, colIntTop, colIntBot);
					continue;
				}

				float uCur = 0.0f;
				foreach (var v in listaVanos)
				{
					// Franja izquierda antes del vano
					if (v.UStart > uCur + 0.002f)
					{
						EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
							uCur, v.UStart, y0, y1, piso, piso + 1.0f, uv2Wall, colWallBase, colIntTop, colIntBot);
					}

					float vy0 = y0 + v.YBotRel;
					float vy1 = y0 + v.YTopRel;
					float flBot = piso + (v.YBotRel / AltoPiso);
					float flTop = piso + (v.YTopRel / AltoPiso);

					// Antepecho inferior (debajo de la ventana)
					if (v.YBotRel > 0.04f)
					{
						EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
							v.UStart, v.UEnd, y0, vy0, piso, flBot, uv2Wall, colWallBase, colIntTop, colIntBot);
					}

					// Dintel superior (encima de puerta o ventana)
					if (vy1 < y1 - 0.04f)
					{
						EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
							v.UStart, v.UEnd, vy1, y1, flTop, piso + 1.0f, uv2Wall, colWallBase, colIntTop, colIntBot);
					}

					// Mochetas / jambas 3D que conectan cara exterior con cara interior (grosor real de pared!)
					EmitirJambasVano(stInt, carasCol, p0, dir2, outNormal, inOff, v.UStart, v.UEnd, vy0, vy1, v.YBotRel > 0.04f, colJamba);

					// Instanciar PuertaInteractiva o VidrioRompible en el centro exacto del vano!
					float uMid = (v.UStart + v.UEnd) * 0.5f;
					float anchoV = v.UEnd - v.UStart;
					float altoV = vy1 - vy0;
					Vector2 mid2 = p0 + dir2 * uMid;
					Vector3 posCentroVano = new Vector3(mid2.X, vy0, mid2.Y) + inOff * 0.5f;

					if (v.EsPuerta)
					{
						bool arrancada = estado != null && estado.PuertasArrancadas.Contains(v.IndicePersistente);
						bool abiertaIni = estado != null && estado.PuertasAbiertas.Contains(v.IndicePersistente);

						// Umbral / rampa suave exterior para salvar desnivel entre calle y PisoBaseY
						CrearUmbralEntrada(mid2, outNormal, wallBasis, anchoV, PisoBaseY);

						if (!arrancada)
						{
							bool esPrivadoCerrado = !SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras
								&& !(_manager?.ObtenerPlanAccesos(reg.Id)?.EsPublicoOComercial ?? false)
								&& reg.Id != 1 && reg.Id != 517 && reg.Id != 519
								&& v.TipoPuerta != TipoPuertaInteractiva.SantaMariaComercial
								&& v.TipoPuerta != TipoPuertaInteractiva.PuertaInteriorMadera;
							bool yaDesbloqueada = estado != null && (estado.PuertasAbiertas.Contains(v.IndicePersistente) || estado.PuertasDesbloqueadas.Contains(v.IndicePersistente));
							bool cerradaLlave = esPrivadoCerrado && !abiertaIni && !yaDesbloqueada;

							var puerta = new PuertaInteractiva();
							_contenedorPuertas.AddChild(puerta);
							puerta.Inicializar(reg.Id, v.IndicePersistente, v.TipoPuerta, posCentroVano, wallBasis, anchoV, altoV, abiertaIni, _manager, cerradaLlave);
							_puertas.Add(puerta);
						}
					}
					else
					{
						// Marco de aluminio ligero batcheado en 1 solo MeshInstance3D por edificio (0 draw calls extra por ventana!)
						EmitirMarcoVentana(stMarcos, posCentroVano + Vector3.Up * (altoV * 0.5f), wallBasis, anchoV, altoV);

						bool roto = estado != null && estado.VidriosRotos.Contains(v.IndicePersistente);
						// En móvil: vidrio físico en PB y piso 1 (ahorra draw calls transparentes); en PC hasta piso 4 en torres
						bool conVidrioFisico = _esMovil ? (piso <= 1) : !(Pisos > 6 && piso > 3);
						if (!roto && conVidrioFisico)
						{
							var vidrio = new VidrioRompible();
							_contenedorVidrios.AddChild(vidrio);
							vidrio.Inicializar(reg.Id, v.IndicePersistente, posCentroVano + Vector3.Up * (altoV * 0.5f), wallBasis, anchoV - 0.06f, altoV - 0.06f, _manager);
							_vidrios.Add(vidrio);
						}
					}

					uCur = v.UEnd;
				}

				if (uCur < wallLen - 0.002f)
				{
					EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
						uCur, wallLen, y0, y1, piso, piso + 1.0f, uv2Wall, colWallBase, colIntTop, colIntBot);
				}
			}

			// 1C. Parapeto perimetral real en azotea plana, o hastiales triangulares + alero volado en techos inclinados
			if (esTechoInclinado)
			{
				bool esMedianera = reg.BlindEdges != null && reg.BlindEdges.Contains(i);
				Vector2 midXZ = (p0 + p1) * 0.5f;
				Vector2 outXZ = new Vector2(outNormal.X, outNormal.Z);
				bool conAlero = !esMedianera && (_mundo == null || !_mundo.HayVecinoCercaDeBorde(reg, midXZ, outXZ, 0.72f));
				Mundo.EmitirHastialYAleroBorde(stExt, carasCol, techoInfo, p0, p1, outNormal, colWallBase, colCenefa, colTecho, Pisos, AltoPiso, conAlero);
			}
			else
			{
				float parapetH = 0.92f;
				float yRoof = reg.TopY;
				EmitirSegmentoParedConGrosor(stExt, stInt, carasCol, p0, dir2, outNormal, inOff,
					0.0f, wallLen, yRoof, yRoof + parapetH, 1.95f, 1.95f, new Vector2(0.0f, 1.0f), colWallBase * 0.96f, colWallBase * 0.80f, colWallBase * 0.74f);
				// Remate superior del parapeto
				EmitirQuadPlano(stInt, carasCol,
					new Vector3(p0.X, yRoof + parapetH, p0.Y),
					new Vector3(p1.X, yRoof + parapetH, p1.Y),
					new Vector3(p1.X, yRoof + parapetH, p1.Y) + inOff,
					new Vector3(p0.X, yRoof + parapetH, p0.Y) + inOff,
					Vector3.Up, colJamba, colJamba, true);
			}
		}

		// 1D. Cierre hermético de TODAS las esquinas cóncavas/reflex (>180° interior, ej. edificios en L, U o patios internos)
		// Sin esto, el desplazamiento interior perpendicular 'inOff' de dos muros adyacentes dejaba una rendija vertical de ~34 cm!
		for (int i = 0; i < n; i++)
		{
			Vector2 pPrev = fp[(i - 1 + n) % n];
			Vector2 pCurr = fp[i];
			Vector2 pNext = fp[(i + 1) % n];
			Vector2 ePrev = pCurr - pPrev;
			Vector2 eNext = pNext - pCurr;
			float lPrev = ePrev.Length();
			float lNext = eNext.Length();
			if (lPrev < 0.08f || lNext < 0.08f) continue;

			Vector2 dPrev = ePrev / lPrev;
			Vector2 dNext = eNext / lNext;
			float cross = dPrev.X * dNext.Y - dPrev.Y * dNext.X;
			if (cross >= -0.015f) continue; // Solo esquinas cóncavas/reflex abren hueco en la cara interior

			Vector2 inPrev2 = new Vector2(-dPrev.Y, dPrev.X) * grosorPared;
			Vector2 inNext2 = new Vector2(-dNext.Y, dNext.X) * grosorPared;
			Vector2 ptA = pCurr + inPrev2;
			Vector2 ptB = pCurr + inNext2;

			Vector3 inNormPrev = new Vector3(-dPrev.Y, 0.0f, dPrev.X);
			Vector3 inNormNext = new Vector3(-dNext.Y, 0.0f, dNext.X);

			// Intersección exacta de los dos planos de pared interior: ptA + t * dPrev = ptB - t * dNext
			Vector2 diffBA = ptB - ptA;
			float tMiter = (diffBA.X * dNext.Y - diffBA.Y * dNext.X) / cross;
			float maxMiter = grosorPared * 2.4f;
			bool usarBevel = tMiter <= 0.001f || tMiter > maxMiter;

			void EmitirCierreEsquina(float yBot, float yTop, Color cTop, Color cBot)
			{
				if (!usarBevel)
				{
					Vector2 ptM = ptA + dPrev * tMiter;
					EmitirCaraInterior(stInt, carasCol, ptA, ptM, yBot, yTop, inNormPrev, cTop, cBot);
					EmitirCaraInterior(stInt, carasCol, ptM, ptB, yBot, yTop, inNormNext, cTop, cBot);
				}
				else
				{
					float tCl = Mathf.Clamp(tMiter > 0.0f ? tMiter : grosorPared, 0.02f, maxMiter);
					Vector2 m1 = ptA + dPrev * tCl;
					Vector2 m2 = ptB - dNext * tCl;
					Vector2 dirBev = m2 - m1;
					float lBev = dirBev.Length();
					EmitirCaraInterior(stInt, carasCol, ptA, m1, yBot, yTop, inNormPrev, cTop, cBot);
					if (lBev > 0.005f)
					{
						Vector2 db = dirBev / lBev;
						Vector3 nBev = new Vector3(-db.Y, 0.0f, db.X);
						EmitirCaraInterior(stInt, carasCol, m1, m2, yBot, yTop, nBev, cTop, cBot);
					}
					EmitirCaraInterior(stInt, carasCol, m2, ptB, yBot, yTop, inNormNext, cTop, cBot);
				}
			}

			for (int piso = 0; piso < Pisos; piso++)
			{
				float y0 = PisoBaseY + piso * AltoPiso;
				float y1 = y0 + AltoPiso;
				EmitirCierreEsquina(y0, y1, colIntTop, colIntBot);
			}

			if (!esTechoInclinado)
			{
				float yRoof = reg.TopY;
				float yParTop = yRoof + 0.92f;
				EmitirCierreEsquina(yRoof, yParTop, colWallBase * 0.80f, colWallBase * 0.74f);

				// Cerrar también el remate horizontal superior del parapeto en la esquina reflex
				Vector3 vC = new Vector3(pCurr.X, yParTop, pCurr.Y);
				Vector3 vA = new Vector3(ptA.X, yParTop, ptA.Y);
				Vector3 vB = new Vector3(ptB.X, yParTop, ptB.Y);
				if (!usarBevel)
				{
					Vector2 ptM = ptA + dPrev * tMiter;
					Vector3 vM = new Vector3(ptM.X, yParTop, ptM.Y);
					EmitirQuadPlano(stInt, carasCol, vC, vB, vM, vA, Vector3.Up, colJamba, colJamba, true);
				}
				else
				{
					float tCl = Mathf.Clamp(tMiter > 0.0f ? tMiter : grosorPared, 0.02f, maxMiter);
					Vector2 m1 = ptA + dPrev * tCl;
					Vector2 m2 = ptB - dNext * tCl;
					Vector3 vM1 = new Vector3(m1.X, yParTop, m1.Y);
					Vector3 vM2 = new Vector3(m2.X, yParTop, m2.Y);
					EmitirQuadPlano(stInt, carasCol, vC, vB, vM2, vM1, Vector3.Up, colJamba, colJamba, true);
					EmitirQuadPlano(stInt, carasCol, vC, vM1, vA, vA, Vector3.Up, colJamba, colJamba, false);
				}
			}
		}

		// 2. Placa de Planta Baja (sin hueco) + Losas de entrepisos (1..Pisos-1) + Losa de Azotea / Techo Inclinado
		float roofAng = techoInfo.RoofAng;
		float roofSeed = techoInfo.StyleSeed;
		float cosR = Mathf.Cos(roofAng);
		float sinR = Mathf.Sin(roofAng);
		Vector2 roofUv2 = new Vector2(roofSeed, roofAng + 1.0f);

		for (int nivel = 0; nivel <= Pisos; nivel++)
		{
			float ySlab = (nivel == Pisos) ? reg.TopY : (PisoBaseY + nivel * AltoPiso);
			bool esAzotea = (nivel == Pisos);
			bool aplicarRecorte = hueco.Existe && nivel >= 1 && !(esAzotea && esTechoInclinado);

			if (esAzotea && esTechoInclinado)
			{
				// Cielo raso interior plano debajo del techo inclinado (cierra limpiamente la habitación superior)
				float yCielo = reg.TopY - 0.14f;
				for (int t = 0; t + 2 < roofTris.Length; t += 3)
				{
					Vector2 a = fp[roofTris[t]];
					Vector2 b = fp[roofTris[t + 1]];
					Vector2 c = fp[roofTris[t + 2]];
					Vector3 ba = new Vector3(a.X, yCielo, a.Y);
					Vector3 bb = new Vector3(b.X, yCielo, b.Y);
					Vector3 bc = new Vector3(c.X, yCielo, c.Y);
					stInt.SetNormal(Vector3.Down); stInt.SetColor(colCieloInt); stInt.AddVertex(ba);
					stInt.SetNormal(Vector3.Down); stInt.SetColor(colCieloInt); stInt.AddVertex(bc);
					stInt.SetNormal(Vector3.Down); stInt.SetColor(colCieloInt); stInt.AddVertex(bb);
					carasCol.Add(ba); carasCol.Add(bc); carasCol.Add(bb);
				}
				// Techo inclinado exterior a 1/2 aguas con cumbrera 3D idéntico al del chunk estático
				Mundo.EmitirTechoInclinado(stExt, carasCol, reg, techoInfo, colTecho, null);
				continue;
			}

			for (int t = 0; t + 2 < roofTris.Length; t += 3)
			{
				Vector2 a = fp[roofTris[t]];
				Vector2 b = fp[roofTris[t + 1]];
				Vector2 c = fp[roofTris[t + 2]];

				if (!aplicarRecorte)
				{
					EmitirTrianguloLosa(esAzotea ? stExt : stPisos, stInt, carasCol, a, b, c, ySlab, nivel > 0,
						esAzotea ? colTecho : colPisoInt, colCieloInt,
						esAzotea, reg.CentroXZ, cosR, sinR, roofUv2);
				}
				else
				{
					// Recorte matemático exacto de los 4 semiplanos exteriores al rectángulo del hueco!
					EmitirTrianguloRecortado(esAzotea ? stExt : stPisos, stInt, carasCol, a, b, c, ySlab,
						hueco.MinX, hueco.MaxX, hueco.MinZ, hueco.MaxZ,
						esAzotea ? colTecho : colPisoInt, colCieloInt,
						esAzotea, reg.CentroXZ, cosR, sinR, roofUv2);
				}
			}

			// Sellar el canto/espesor vertical de 14cm en las 4 caras interiores del recorte de losa
			// (elimina por completo bordes flotantes o barandas desconectadas del techo!)
			if (aplicarRecorte)
			{
				EmitirCantoHuecoLosa(stInt, carasCol, hueco.MinX, hueco.MaxX, hueco.MinZ, hueco.MaxZ, ySlab - 0.14f, ySlab, colJamba * 0.72f);
			}
		}

		// Empaquetar el cascarón entero en 1 solo StaticBody3D con 2–3 MeshInstance3D compartidos
		var body = new StaticBody3D { Name = "CascaronCuerpo" };
		body.SetMeta("interior_building_id", reg.Id);

		// Mismo material que los chunks lejanos (colores de vértice + ventanas nocturnas sincronizadas con ClimaMaracay)
		Material matFachada = _mundo?.MaterialEdificiosChunk
			?? (_gestor != null ? _gestor.ObtenerMaterialFachada(reg.ColorIdx) : BibliotecaInteriores.MatParedInterior);

		ArrayMesh meshExt = stExt.Commit();
		if (meshExt.GetSurfaceCount() > 0)
		{
			body.AddChild(new MeshInstance3D
			{
				Name = "MallaFachadaYTecho",
				Mesh = meshExt,
				MaterialOverride = matFachada,
				CastShadow = _esMovil ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
			});
		}

		ArrayMesh meshInt = stInt.Commit();
		if (meshInt.GetSurfaceCount() > 0)
		{
			body.AddChild(new MeshInstance3D
			{
				Name = "MallaParedesInteriores",
				Mesh = meshInt,
				MaterialOverride = BibliotecaInteriores.MatParedInterior,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		ArrayMesh meshPisos = stPisos.Commit();
		if (meshPisos.GetSurfaceCount() > 0)
		{
			body.AddChild(new MeshInstance3D
			{
				Name = "MallaPisosInteriores",
				Mesh = meshPisos,
				MaterialOverride = BibliotecaInteriores.MatPisoCeramica,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		ArrayMesh meshMarcos = stMarcos.Commit();
		if (meshMarcos.GetSurfaceCount() > 0)
		{
			body.AddChild(new MeshInstance3D
			{
				Name = "MallaMarcosVentana",
				Mesh = meshMarcos,
				MaterialOverride = BibliotecaInteriores.MatMarcoAluminio,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		if (carasCol.Count >= 3)
		{
			var colShape = new ConcavePolygonShape3D { BackfaceCollision = true };
			colShape.SetFaces(carasCol.ToArray());
			body.AddChild(new CollisionShape3D { Name = "ColisionCascaron", Shape = colShape });
		}

		_cascaronEstatico.AddChild(body);
		if (!PhysicsServer3D.BodyGetSpace(body.GetRid()).IsValid)
		{
			TelemetriaLive.Warn("INTERIORES", $"Ed#{reg.Id} CascaronCuerpo sin espacio Jolt activo (revisar max_bodies).");
		}
	}

	private void CrearUmbralEntrada(Vector2 posExteriorXZ, Vector3 outNormal, Basis wallBasis, float ancho, float yPiso)
	{
		if (_mundo == null) return;
		// En Minas Grill la entrada es una terraza amplia al ras de la acera (sin rampa estorbosa que trabe NPCs)
		if (EsEdificioMinasGrill(Registro)) return;
		Vector2 puntoAfuera = posExteriorXZ + new Vector2(outNormal.X, outNormal.Z) * 0.95f;
		float yCalle = _mundo.ObtenerAlturaSuelo(puntoAfuera.X, puntoAfuera.Y);
		float diff = yPiso - yCalle;
		if (diff < 0.06f || diff > 2.85f) return;

		// Rampa de entrada maciza de concreto anclada hasta el terreno (sin hueco inferior donde se traben NPCs)
		float largoRampa = Mathf.Clamp(diff * 2.45f, 0.85f, 3.60f);
		float angPitch = Mathf.Atan2(diff, largoRampa);
		float grosorMacizo = Mathf.Max(0.42f, diff + 0.35f);
		Vector3 centroSuperficie = new Vector3(posExteriorXZ.X, yPiso - diff * 0.5f, posExteriorXZ.Y) + outNormal * (largoRampa * 0.5f);
		Basis rotRampa = wallBasis * Basis.FromEuler(new Vector3(-angPitch, 0.0f, 0.0f));
		Vector3 centroBloque = centroSuperficie - rotRampa.Y * (grosorMacizo * 0.5f);

		var rampa = new StaticBody3D
		{
			Name = "UmbralEntrada",
			Transform = new Transform3D(rotRampa, centroBloque)
		};
		rampa.SetMeta("is_road_surface", true);

		Vector3 tam = new Vector3(ancho + 0.22f, grosorMacizo, largoRampa + 0.14f);
		rampa.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tam },
			MaterialOverride = BibliotecaInteriores.MatUmbralConcreto,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovil ? 36.0f : 90.0f
		});
		rampa.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tam } });
		_cascaronEstatico.AddChild(rampa);
	}

	private static void EmitirMarcoVentana(SurfaceTool st, Vector3 posCentro, Basis wallBasis, float ancho, float alto)
	{
		// Marco perimetral de aluminio + divisor central en 1 solo SurfaceTool compartido (0 draw calls extra por ventana!)
		float f = 0.055f;
		float d = 0.10f;
		Transform3D baseXf = new Transform3D(wallBasis, posCentro);

		EmitirCajaBatched(st, baseXf * new Vector3(0, alto * 0.5f - f * 0.5f, 0), wallBasis, new Vector3(ancho, f, d));
		EmitirCajaBatched(st, baseXf * new Vector3(0, -alto * 0.5f + f * 0.5f, 0), wallBasis, new Vector3(ancho, f, d));
		EmitirCajaBatched(st, baseXf * new Vector3(-ancho * 0.5f + f * 0.5f, 0, 0), wallBasis, new Vector3(f, alto, d));
		EmitirCajaBatched(st, baseXf * new Vector3(ancho * 0.5f - f * 0.5f, 0, 0), wallBasis, new Vector3(f, alto, d));
		EmitirCajaBatched(st, posCentro, wallBasis, new Vector3(0.032f, alto - f * 2.0f, 0.06f));
	}

	private static void EmitirCajaBatched(SurfaceTool st, Vector3 centro, Basis rot, Vector3 tam)
	{
		Vector3 hx = rot.X * (tam.X * 0.5f);
		Vector3 hy = rot.Y * (tam.Y * 0.5f);
		Vector3 hz = rot.Z * (tam.Z * 0.5f);

		Vector3 c000 = centro - hx - hy - hz;
		Vector3 c100 = centro + hx - hy - hz;
		Vector3 c110 = centro + hx + hy - hz;
		Vector3 c010 = centro - hx + hy - hz;
		Vector3 c001 = centro - hx - hy + hz;
		Vector3 c101 = centro + hx - hy + hz;
		Vector3 c111 = centro + hx + hy + hz;
		Vector3 c011 = centro - hx + hy + hz;

		Color w = Colors.White;
		// +Z, -Z, +X, -X, +Y, -Y (winding CW visto desde fuera)
		EmitirQuadPlano(st, null, c011, c111, c101, c001, rot.Z, w, w, false);
		EmitirQuadPlano(st, null, c110, c010, c000, c100, -rot.Z, w, w, false);
		EmitirQuadPlano(st, null, c111, c110, c100, c101, rot.X, w, w, false);
		EmitirQuadPlano(st, null, c010, c011, c001, c000, -rot.X, w, w, false);
		EmitirQuadPlano(st, null, c010, c110, c111, c011, rot.Y, w, w, false);
		EmitirQuadPlano(st, null, c001, c101, c100, c000, -rot.Y, w, w, false);
	}

	private static void EmitirCajaBatchedColor(SurfaceTool st, Vector3 centro, Basis rot, Vector3 tam, Color colTop, Color colLado)
	{
		Vector3 hx = rot.X * (tam.X * 0.5f);
		Vector3 hy = rot.Y * (tam.Y * 0.5f);
		Vector3 hz = rot.Z * (tam.Z * 0.5f);

		Vector3 c000 = centro - hx - hy - hz;
		Vector3 c100 = centro + hx - hy - hz;
		Vector3 c110 = centro + hx + hy - hz;
		Vector3 c010 = centro - hx + hy - hz;
		Vector3 c001 = centro - hx - hy + hz;
		Vector3 c101 = centro + hx - hy + hz;
		Vector3 c111 = centro + hx + hy + hz;
		Vector3 c011 = centro - hx + hy + hz;

		Color cBot = colLado * 0.72f;
		EmitirQuadPlano(st, null, c011, c111, c101, c001, rot.Z, colLado, colLado * 0.90f, false);
		EmitirQuadPlano(st, null, c110, c010, c000, c100, -rot.Z, colLado, colLado * 0.90f, false);
		EmitirQuadPlano(st, null, c111, c110, c100, c101, rot.X, colLado, colLado * 0.90f, false);
		EmitirQuadPlano(st, null, c010, c011, c001, c000, -rot.X, colLado, colLado * 0.90f, false);
		EmitirQuadPlano(st, null, c010, c110, c111, c011, rot.Y, colTop, colTop, false);
		EmitirQuadPlano(st, null, c001, c101, c100, c000, -rot.Y, cBot, cBot, false);
	}

	private void ConstruirEscaleraYCaseta(Vector2[] fp, HuecoVertical hueco, InterioresManager.EstadoEdificioPersistente estado)
	{
		float wX = hueco.MaxX - hueco.MinX;
		float wZ = hueco.MaxZ - hueco.MinZ;
		bool ejeEnX = wX >= wZ;
		float largoHueco = ejeEnX ? wX : wZ;
		float anchoHueco = ejeEnX ? wZ : wX;

		// Elegir sentido de subida que garantice despeje en ambos extremos y en la azotea
		Vector3 dirPos = ejeEnX ? Vector3.Right : Vector3.Back;
		Vector3 dirNeg = -dirPos;
		float despejePos = MedirDespejeAzoteaEnDireccion(fp, hueco, dirPos);
		float despejeNeg = MedirDespejeAzoteaEnDireccion(fp, hueco, dirNeg);
		Vector3 dirSubidaBase = hueco.DirSubidaXZ.LengthSquared() > 0.25f
			? new Vector3(hueco.DirSubidaXZ.X, 0.0f, hueco.DirSubidaXZ.Y).Normalized()
			: (despejePos >= despejeNeg ? dirPos : dirNeg);
		Basis bEsc = Basis.LookingAt(dirSubidaBase, Vector3.Up);

		// En casas de 2 pisos con techo inclinado (teja/zinc), la escalera comunica PB -> Piso 1 sin perforar el techo inclinado ni poner caseta en tejas
		bool techoInclinado = Mundo.TieneTechoInclinado(Registro);
		int numTramos = techoInclinado ? Math.Max(0, Pisos - 1) : Pisos;

		Color colHuella = new Color(0.24f, 0.27f, 0.32f);
		Color colContrahuella = new Color(0.11f, 0.13f, 0.16f);
		Color colBordeAmbar = new Color(0.98f, 0.78f, 0.18f);
		Color colPasamanos = new Color(0.18f, 0.20f, 0.24f);

		// Cada tramo de escalera por piso es una PiezaEstructural destructible con rampa lisa Jolt
		for (int p = 0; p < numTramos; p++)
		{
			float yBot = PisoBaseY + p * AltoPiso;
			float yTop = (!techoInclinado && p == Pisos - 1) ? Registro.TopY : (yBot + AltoPiso);
			float alturaTramo = yTop - yBot;

			Vector3 dirS = dirSubidaBase;
			float anchoRampa = Mathf.Clamp(anchoHueco - 0.08f, 1.04f, 1.74f);
			float largoProy = Mathf.Max(1.85f, largoHueco - 0.06f);

			Vector3 posIni = new Vector3(hueco.Centro.X, yBot, hueco.Centro.Y) - dirS * (largoProy * 0.5f);
			Vector3 posFin = new Vector3(hueco.Centro.X, yTop, hueco.Centro.Y) + dirS * (largoProy * 0.5f);
			Vector3 posMid = (posIni + posFin) * 0.5f;

			// 1. Visual: 12 peldaños con huella pizarra, contrahuella oscura y nariz amarilla antideslizante + zancas + pasamanos inclinados
			var stEsc = new SurfaceTool();
			stEsc.Begin(Mesh.PrimitiveType.Triangles);
			int peldanos = 12;
			float dy = alturaTramo / peldanos;
			float dl = largoProy / peldanos;
			Vector3 tamStep = new Vector3(anchoRampa, dy, dl + 0.04f);
			Vector3 tamNariz = new Vector3(anchoRampa, 0.024f, 0.065f);

			for (int s = 0; s < peldanos; s++)
			{
				float frac = (s + 0.5f) / peldanos;
				Vector3 pStep = posIni.Lerp(posFin, frac);
				pStep.Y = yBot + (s + 0.5f) * dy;
				Vector3 localStep = pStep - posMid;
				EmitirCajaBatchedColor(stEsc, localStep, bEsc, tamStep, colHuella, colContrahuella);

				// Franja amarilla de seguridad en el borde superior delantero de cada peldaño (visible tanto subiendo como bajando)
				Vector3 pNariz = localStep
					+ Vector3.Up * (dy * 0.5f - 0.004f)
					- dirS * (tamStep.Z * 0.5f - 0.032f);
				EmitirCajaBatchedColor(stEsc, pNariz, bEsc, tamNariz, colBordeAmbar, colBordeAmbar * 0.85f);
			}

			// Zancas laterales y pasamanos inclinados dentro del mismo batch (0 draw calls extra)
			float hipotenusa = Mathf.Sqrt(largoProy * largoProy + alturaTramo * alturaTramo);
			float pitch = Mathf.Atan2(alturaTramo, largoProy);
			Basis bRampa = bEsc * Basis.FromEuler(new Vector3(pitch, 0.0f, 0.0f));
			Vector3 latDir = bEsc.X;
			float xBarOff = anchoRampa * 0.5f - 0.025f;
			for (int lado = -1; lado <= 1; lado += 2)
			{
				Vector3 offLat = latDir * (lado * xBarOff);
				EmitirCajaBatchedColor(stEsc, offLat + new Vector3(0.0f, -0.05f, 0.0f), bRampa, new Vector3(0.05f, 0.12f, hipotenusa), colPasamanos, colPasamanos);
				EmitirCajaBatchedColor(stEsc, offLat + new Vector3(0.0f, 0.86f, 0.0f), bRampa, new Vector3(0.05f, 0.05f, hipotenusa), colBordeAmbar * 0.85f, colPasamanos);
				for (int pp = 0; pp < 3; pp++)
				{
					float tPoste = pp == 0 ? 0.08f : (pp == 1 ? 0.50f : 0.92f);
					Vector3 basePoste = posIni.Lerp(posFin, tPoste) - posMid + offLat;
					EmitirCajaBatchedColor(stEsc, basePoste + new Vector3(0.0f, 0.43f, 0.0f), bEsc, new Vector3(0.045f, 0.86f, 0.045f), colPasamanos, colPasamanos);
				}
			}

			// 2. PiezaEstructural destructible con colisión LISA inclinada sobre los peldaños (60 FPS sin vibración en Jolt!)

			var piezaEsc = new PiezaEstructural
			{
				Name = $"Escalera_P{p}",
				Tipo = TipoPiezaEstructural.Escalera,
				Piso = p,
				Hp = 58.0f,
				HpMax = 58.0f,
				TamanoAprox = new Vector3(anchoRampa, alturaTramo, largoProy),
				ColorBase = new Color(0.24f, 0.27f, 0.32f),
				MaterialDanado = _gestor?.MaterialConcretoDanado,
				Position = posMid,
				AlDestruirse = OnPiezaVerticalDestruida
			};
			piezaEsc.SetMeta("is_road_surface", true);
			piezaEsc.SetMeta("interior_building_id", Registro.Id);

			ArrayMesh meshEsc = stEsc.Commit();
			if (meshEsc.GetSurfaceCount() > 0)
			{
				var mi = new MeshInstance3D
				{
					Name = $"MallaEscalera_P{p}",
					Mesh = meshEsc,
					MaterialOverride = BibliotecaInteriores.MatEscaleraContraste,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = _esMovil ? 36.0f : 90.0f
				};
				piezaEsc.Malla = mi;
				piezaEsc.AddChild(mi);
			}

			piezaEsc.AddChild(new CollisionShape3D
			{
				Transform = new Transform3D(bRampa, new Vector3(0.0f, -0.06f, 0.0f)),
				Shape = new BoxShape3D { Size = new Vector3(anchoRampa, 0.14f, hipotenusa + 0.22f) }
			});
			// Barandas laterales sólidas sobre ambos costados del tramo de escalera (evita atravesar los pasamanos)
			var shapeBarEsc = new BoxShape3D { Size = new Vector3(0.06f, 1.05f, hipotenusa + 0.24f) };
			for (int lado = -1; lado <= 1; lado += 2)
			{
				Vector3 posBarEsc = latDir * (lado * (xBarOff + 0.01f)) + new Vector3(0.0f, 0.54f, 0.0f);
				piezaEsc.AddChild(new CollisionShape3D
				{
					Transform = new Transform3D(bRampa, posBarEsc),
					Shape = shapeBarEsc
				});
			}
			_contenedorVertical.AddChild(piezaEsc);
			_piezasVerticales.Add(piezaEsc);

			// Barandas protectoras laterales destructibles alrededor del hueco en pisos superiores
			if (p >= 1)
			{
				AgregarBarandaHueco(_contenedorVertical, hueco, yBot, dirS, p);
			}
		}

		if (techoInclinado)
		{
			if (numTramos >= 1)
			{
				AgregarBarandaHueco(_contenedorVertical, hueco, PisoBaseY + AltoPiso, dirSubidaBase, 1);
			}
		}
		else
		{
			// 3. Caseta de Azotea (habitación al final de las escaleras en platabandas) 100% destructible pieza por pieza + Puerta Metálica!
			ConstruirCasetaAzotea(fp, hueco, Registro.TopY, dirSubidaBase, estado, indicePuertaAzotea: 900);
		}
	}

	private static float MedirDespejeAzoteaEnDireccion(Vector2[] fp, HuecoVertical hueco, Vector3 dir)
	{
		bool enX = Mathf.Abs(dir.X) > 0.5f;
		float sgn = enX ? Mathf.Sign(dir.X) : Mathf.Sign(dir.Z);
		Vector2 inicio = enX
			? new Vector2(sgn > 0 ? hueco.MaxX : hueco.MinX, hueco.Centro.Y)
			: new Vector2(hueco.Centro.X, sgn > 0 ? hueco.MaxZ : hueco.MinZ);
		Vector2 d2 = new Vector2(dir.X, dir.Z).Normalized();
		float libre = 0.0f;
		for (float step = 0.25f; step <= 4.5f; step += 0.25f)
		{
			Vector2 pt = inicio + d2 * step;
			if (!PuntoEnPoligono(pt, fp) || DistanciaMinimaAPerimetro(pt, fp) < 0.42f) break;
			libre = step;
		}
		return libre;
	}

	private void ConstruirAscensorYCaseta(HuecoVertical hueco, InterioresManager.EstadoEdificioPersistente estado)
	{
		float wX = hueco.MaxX - hueco.MinX;
		float wZ = hueco.MaxZ - hueco.MinZ;
		float t = 0.16f;
		float yTopFoso = Registro.TopY + 2.75f;

		// Foso del ascensor dividido en módulos destructibles por piso (PB..Azotea) para que colapse y se rompa sin flotar!
		for (int p = 0; p <= Pisos; p++)
		{
			float yBotP = (p == Pisos) ? Registro.TopY : (PisoBaseY + p * AltoPiso);
			float yTopP = (p == Pisos) ? yTopFoso : (p == Pisos - 1 ? Registro.TopY : yBotP + AltoPiso);
			float hP = Mathf.Max(0.4f, yTopP - yBotP);
			float yMidP = (yBotP + yTopP) * 0.5f;

			// 3 caras cerradas del foso (trasera -Z, izquierda -X, derecha +X)
			AgregarPiezaVertical($"FosoAsc_Tras_P{p}", TipoPiezaEstructural.FosoAscensor, p,
				new Vector3(hueco.Centro.X, yMidP, hueco.MinZ - t * 0.5f), new Vector3(wX + t * 2.0f, hP, t), 68.0f, BibliotecaInteriores.MatConcretoEscalera);
			AgregarPiezaVertical($"FosoAsc_Izq_P{p}", TipoPiezaEstructural.FosoAscensor, p,
				new Vector3(hueco.MinX - t * 0.5f, yMidP, hueco.Centro.Y), new Vector3(t, hP, wZ), 68.0f, BibliotecaInteriores.MatConcretoEscalera);
			AgregarPiezaVertical($"FosoAsc_Der_P{p}", TipoPiezaEstructural.FosoAscensor, p,
				new Vector3(hueco.MaxX + t * 0.5f, yMidP, hueco.Centro.Y), new Vector3(t, hP, wZ), 68.0f, BibliotecaInteriores.MatConcretoEscalera);

			// Dintel sobre puerta del foso en cada nivel
			float yDintelBot = yBotP + Mathf.Min(2.38f, AltoPiso - 0.34f);
			float hD = yTopP - yDintelBot;
			if (hD > 0.08f)
			{
				var dintel = AgregarPiezaVertical($"FosoAsc_Dintel_P{p}", TipoPiezaEstructural.FosoAscensor, p,
					new Vector3(hueco.Centro.X, yDintelBot + hD * 0.5f, hueco.MaxZ + t * 0.5f), new Vector3(wX + t * 2.0f, hD, t), 45.0f, BibliotecaInteriores.MatConcretoEscalera);

				if (p == 0)
				{
					dintel.AddChild(new Label3D
					{
						Text = $"ASCENSOR (PB → P{Pisos} / AZOTEA)",
						FontSize = 28,
						PixelSize = 0.008f,
						Modulate = new Color(0.42f, 0.96f, 0.65f),
						Shaded = false,
						Position = new Vector3(0.0f, 0.0f, t * 0.5f + 0.08f)
					});
				}
			}
		}

		// Techo destructible de la caseta de máquinas del ascensor sobre la Azotea
		AgregarPiezaVertical("CasetaAzotea_Techo", TipoPiezaEstructural.CasetaAzotea, Pisos,
			new Vector3(hueco.Centro.X, yTopFoso + 0.10f, hueco.Centro.Y), new Vector3(wX + t * 2.0f, 0.22f, wZ + t * 2.0f), 62.0f, BibliotecaInteriores.MatConcretoEscalera);

		// Instanciar la cabina funcional animada
		_ascensor = new AscensorInteractivo();
		_contenedorVertical.AddChild(_ascensor);
		_ascensor.Inicializar(
			Registro.Id,
			new Vector3(hueco.Centro.X, PisoBaseY, hueco.Centro.Y),
			0.0f,
			Pisos,
			AltoPiso,
			wX,
			wZ,
			_gestor?.Audio
		);
	}

	private void ConstruirCasetaAzotea(Vector2[] fp, HuecoVertical hueco, float yRoof, Vector3 dirSalida, InterioresManager.EstadoEdificioPersistente estado, int indicePuertaAzotea)
	{
		bool salidaX = Mathf.Abs(dirSalida.X) > 0.5f;
		float sDir = salidaX ? Mathf.Sign(dirSalida.X) : Mathf.Sign(dirSalida.Z);

		// Si hay margen en la azotea, extender la caseta 0.80m hacia la puerta para crear un descanso plano real
		// justo al entrar por la puerta roja antes del hueco de las escaleras (dejando >= 0.90m libres fuera de la puerta)
		float despeje = MedirDespejeAzoteaEnDireccion(fp, hueco, dirSalida);
		float extDescanso = despeje >= 1.85f ? 0.80f : (despeje >= 1.35f ? 0.48f : 0.0f);

		float cMinX = hueco.MinX - (salidaX && sDir < 0 ? extDescanso : 0.0f);
		float cMaxX = hueco.MaxX + (salidaX && sDir > 0 ? extDescanso : 0.0f);
		float cMinZ = hueco.MinZ - (!salidaX && sDir < 0 ? extDescanso : 0.0f);
		float cMaxZ = hueco.MaxZ + (!salidaX && sDir > 0 ? extDescanso : 0.0f);
		Vector2 cCentro = new Vector2((cMinX + cMaxX) * 0.5f, (cMinZ + cMaxZ) * 0.5f);

		float wX = cMaxX - cMinX;
		float wZ = cMaxZ - cMinZ;
		float hCas = 2.48f;
		float t = 0.18f;
		float yMid = yRoof + hCas * 0.5f;

		// Despejar tanques de agua / casetas estáticas que pudieran incrustarse en esta Caseta de Azotea o parapeto
		_mundo?.Ambientacion?.DespejarTechoParaInterior(Registro, cMinX - t, cMaxX + t, cMinZ - t, cMaxZ + t, tieneCaseta: true);

		// Techo de caseta (destructible)
		AgregarPiezaVertical("CasetaAzotea_Techo", TipoPiezaEstructural.CasetaAzotea, Pisos,
			new Vector3(cCentro.X, yRoof + hCas + 0.10f, cCentro.Y), new Vector3(wX + 0.50f, 0.20f, wZ + 0.50f), 54.0f, BibliotecaInteriores.MatConcretoEscalera);

		// Las 3 paredes cerradas de la habitación de azotea (cada pared destructible por balas, RPG, C4 o derrumbe!)
		if (!salidaX || sDir > 0)
			AgregarPiezaVertical("CasetaAzotea_ParedO", TipoPiezaEstructural.CasetaAzotea, Pisos,
				new Vector3(cMinX - t * 0.5f, yMid, cCentro.Y), new Vector3(t, hCas, wZ + t * 2), 42.0f, BibliotecaInteriores.MatConcretoEscalera);
		if (!salidaX || sDir < 0)
			AgregarPiezaVertical("CasetaAzotea_ParedE", TipoPiezaEstructural.CasetaAzotea, Pisos,
				new Vector3(cMaxX + t * 0.5f, yMid, cCentro.Y), new Vector3(t, hCas, wZ + t * 2), 42.0f, BibliotecaInteriores.MatConcretoEscalera);
		if (salidaX || sDir > 0)
			AgregarPiezaVertical("CasetaAzotea_ParedN", TipoPiezaEstructural.CasetaAzotea, Pisos,
				new Vector3(cCentro.X, yMid, cMinZ - t * 0.5f), new Vector3(wX + t * 2, hCas, t), 42.0f, BibliotecaInteriores.MatConcretoEscalera);
		if (salidaX || sDir < 0)
			AgregarPiezaVertical("CasetaAzotea_ParedS", TipoPiezaEstructural.CasetaAzotea, Pisos,
				new Vector3(cCentro.X, yMid, cMaxZ + t * 0.5f), new Vector3(wX + t * 2, hCas, t), 42.0f, BibliotecaInteriores.MatConcretoEscalera);

		// Puerta metálica real hacia la azotea
		Vector3 posPuerta = salidaX
			? new Vector3(sDir > 0 ? cMaxX : cMinX, yRoof, cCentro.Y)
			: new Vector3(cCentro.X, yRoof, sDir > 0 ? cMaxZ : cMinZ);
		float anchoPuerta = Mathf.Clamp((salidaX ? wZ : wX) * 0.72f, 0.96f, 1.25f);
		Vector3 outDir = dirSalida.Normalized();
		Vector3 wallDir = outDir.Cross(Vector3.Up).Normalized();
		Basis bPuerta = new Basis(wallDir, Vector3.Up, -outDir);

		// Dintel encima de la puerta de azotea + jambas laterales (destructibles!)
		AgregarPiezaVertical("CasetaAzotea_Dintel", TipoPiezaEstructural.CasetaAzotea, Pisos,
			posPuerta + Vector3.Up * (hCas - 0.16f),
			salidaX ? new Vector3(t, 0.32f, wZ) : new Vector3(wX, 0.32f, t), 32.0f, BibliotecaInteriores.MatConcretoEscalera);
		float caraW = salidaX ? wZ : wX;
		float jambaW = (caraW - anchoPuerta) * 0.5f;
		if (jambaW > 0.03f)
		{
			float offJamba = anchoPuerta * 0.5f + jambaW * 0.5f;
			Vector3 lat = salidaX ? Vector3.Back : Vector3.Right;
			Vector3 tamJamba = salidaX ? new Vector3(t, hCas, jambaW) : new Vector3(jambaW, hCas, t);
			AgregarPiezaVertical("CasetaAzotea_JambaA", TipoPiezaEstructural.CasetaAzotea, Pisos,
				posPuerta + lat * offJamba + Vector3.Up * (hCas * 0.5f), tamJamba, 32.0f, BibliotecaInteriores.MatConcretoEscalera);
			AgregarPiezaVertical("CasetaAzotea_JambaB", TipoPiezaEstructural.CasetaAzotea, Pisos,
				posPuerta - lat * offJamba + Vector3.Up * (hCas * 0.5f), tamJamba, 32.0f, BibliotecaInteriores.MatConcretoEscalera);
		}

		bool arrancada = estado != null && estado.PuertasArrancadas.Contains(indicePuertaAzotea);
		bool abiertaIni = estado != null && estado.PuertasAbiertas.Contains(indicePuertaAzotea);
		if (!arrancada)
		{
			var puertaAzotea = new PuertaInteractiva();
			_contenedorPuertas.AddChild(puertaAzotea);
			puertaAzotea.Inicializar(Registro.Id, indicePuertaAzotea, TipoPuertaInteractiva.PuertaAzoteaMetal, posPuerta, bPuerta, anchoPuerta, 2.16f, abiertaIni, _manager);
			_puertas.Add(puertaAzotea);
		}
	}

	private void AgregarBarandaHueco(Node3D padre, HuecoVertical hueco, float yPiso, Vector3 dirSubida, int piso)
	{
		float wX = hueco.MaxX - hueco.MinX;
		float wZ = hueco.MaxZ - hueco.MinZ;
		float hBar = 0.96f;
		Color colMetal = new Color(0.16f, 0.19f, 0.23f);
		Color colBrocal = new Color(0.14f, 0.16f, 0.20f);
		Color colAmbar = new Color(0.96f, 0.76f, 0.18f);

		void CrearBarandaAbierta(string nombre, Vector3 pos, float largo, bool ejeZ)
		{
			Basis rot = ejeZ ? Basis.FromEuler(new Vector3(0.0f, Mathf.Pi * 0.5f, 0.0f)) : Basis.Identity;
			Vector3 tamCol = ejeZ ? new Vector3(0.08f, hBar, largo) : new Vector3(largo, hBar, 0.08f);
			var stBar = new SurfaceTool();
			stBar.Begin(Mesh.PrimitiveType.Triangles);
			// Brocal inferior con banda ámbar visible desde el piso superior al acercarse al hueco
			EmitirCajaBatchedColor(stBar, new Vector3(0.0f, -hBar * 0.5f + 0.035f, 0.0f), rot, new Vector3(largo, 0.07f, 0.07f), colAmbar, colBrocal);
			// Pasamanos superior + barra intermedia abierta (sin muro ciego que tape visibilidad ni cause Z-fighting)
			EmitirCajaBatchedColor(stBar, new Vector3(0.0f, hBar * 0.5f - 0.025f, 0.0f), rot, new Vector3(largo, 0.05f, 0.055f), colAmbar * 0.82f, colMetal);
			EmitirCajaBatchedColor(stBar, new Vector3(0.0f, 0.02f, 0.0f), rot, new Vector3(largo, 0.036f, 0.036f), colMetal, colMetal);
			int numPostes = Math.Max(3, Mathf.RoundToInt(largo / 1.15f) + 1);
			for (int k = 0; k < numPostes; k++)
			{
				float xPost = Mathf.Lerp(-largo * 0.5f + 0.03f, largo * 0.5f - 0.03f, k / (float)(numPostes - 1));
				Vector3 pLoc = rot * new Vector3(xPost, 0.0f, 0.0f);
				EmitirCajaBatchedColor(stBar, pLoc, rot, new Vector3(0.045f, hBar, 0.045f), colMetal, colMetal);
			}

			var pz = new PiezaEstructural
			{
				Name = nombre,
				Tipo = TipoPiezaEstructural.Baranda,
				Piso = piso,
				Hp = 26.0f,
				HpMax = 26.0f,
				TamanoAprox = tamCol,
				ColorBase = colMetal,
				MaterialDanado = _gestor?.MaterialConcretoDanado,
				Position = pos,
				AlDestruirse = OnPiezaVerticalDestruida
			};
			pz.SetMeta("interior_building_id", Registro.Id);
			ArrayMesh mBar = stBar.Commit();
			if (mBar.GetSurfaceCount() > 0)
			{
				var mi = new MeshInstance3D
				{
					Mesh = mBar,
					MaterialOverride = BibliotecaInteriores.MatEscaleraContraste,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = _esMovil ? 42.0f : 110.0f
				};
				pz.Malla = mi;
				pz.AddChild(mi);
			}
			pz.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamCol } });
			_contenedorVertical.AddChild(pz);
			_piezasVerticales.Add(pz);
		}

		bool ejeX = Mathf.Abs(dirSubida.X) > 0.5f;
		if (ejeX)
		{
			CrearBarandaAbierta($"Baranda_P{piso}_A", new Vector3(hueco.Centro.X, yPiso + hBar * 0.5f, hueco.MinZ - 0.02f), wX + 0.08f, false);
			CrearBarandaAbierta($"Baranda_P{piso}_B", new Vector3(hueco.Centro.X, yPiso + hBar * 0.5f, hueco.MaxZ + 0.02f), wX + 0.08f, false);
			// Marco/brocal trasero de seguridad al borde de la losa (sin tapar entrada ni salida de escalera)
			float sgnS = Mathf.Sign(dirSubida.X);
			float xBack = sgnS > 0 ? hueco.MinX - 0.02f : hueco.MaxX + 0.02f;
			AgregarPiezaVertical($"Brocal_P{piso}", TipoPiezaEstructural.Baranda, piso,
				new Vector3(xBack, yPiso + 0.045f, hueco.Centro.Y), new Vector3(0.08f, 0.09f, wZ + 0.08f), 26.0f, BibliotecaInteriores.MatMarcoHuecoEscalera);
		}
		else
		{
			CrearBarandaAbierta($"Baranda_P{piso}_A", new Vector3(hueco.MinX - 0.02f, yPiso + hBar * 0.5f, hueco.Centro.Y), wZ + 0.08f, true);
			CrearBarandaAbierta($"Baranda_P{piso}_B", new Vector3(hueco.MaxX + 0.02f, yPiso + hBar * 0.5f, hueco.Centro.Y), wZ + 0.08f, true);
			float sgnS = Mathf.Sign(dirSubida.Z);
			float zBack = sgnS > 0 ? hueco.MinZ - 0.02f : hueco.MaxZ + 0.02f;
			AgregarPiezaVertical($"Brocal_P{piso}", TipoPiezaEstructural.Baranda, piso,
				new Vector3(hueco.Centro.X, yPiso + 0.045f, zBack), new Vector3(wX + 0.08f, 0.09f, 0.08f), 26.0f, BibliotecaInteriores.MatMarcoHuecoEscalera);
		}
	}

	private PiezaEstructural AgregarPiezaVertical(string nombre, TipoPiezaEstructural tipo, int piso, Vector3 pos, Vector3 tam, float hpMax, Material mat)
	{
		var pz = new PiezaEstructural
		{
			Name = nombre,
			Tipo = tipo,
			Piso = piso,
			Hp = hpMax,
			HpMax = hpMax,
			TamanoAprox = tam,
			ColorBase = new Color(0.56f, 0.55f, 0.52f),
			MaterialDanado = _gestor?.MaterialConcretoDanado,
			Position = pos,
			AlDestruirse = OnPiezaVerticalDestruida
		};
		pz.SetMeta("interior_building_id", Registro.Id);

		var mi = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tam },
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovil ? 42.0f : 110.0f
		};
		pz.Malla = mi;
		pz.AddChild(mi);
		pz.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tam } });
		_contenedorVertical.AddChild(pz);
		_piezasVerticales.Add(pz);
		return pz;
	}

	private void OnPiezaVerticalDestruida(PiezaEstructural pieza, GestorDestruccion gestor)
	{
		EvaluarEstabilidadVertical(gestor ?? _gestor);
	}

	/// <summary>
	/// Garantiza que nunca quede un techo de caseta, dintel, baranda, puerta de azotea o escalera flotando sin soporte.
	/// </summary>
	private void EvaluarEstabilidadVertical(GestorDestruccion gestor)
	{
		if (_evaluandoVertical) return;
		_evaluandoVertical = true;
		try
		{
			// 1. Revisar si la Caseta de Azotea perdió sus paredes de apoyo (o foso de ascensor superior)
			int paredesCasetaVivas = 0;
			int jambasCasetaVivas = 0;
			bool tieneTechoCaseta = false;
			PiezaEstructural dintelCaseta = null;
			foreach (var pz in _piezasVerticales)
			{
				if (pz == null || !IsInstanceValid(pz) || pz.Destruida) continue;
				string nm = pz.Name.ToString();
				if (pz.Tipo == TipoPiezaEstructural.CasetaAzotea)
				{
					if (nm == "CasetaAzotea_Techo") tieneTechoCaseta = true;
					else if (nm.StartsWith("CasetaAzotea_Pared")) paredesCasetaVivas++;
					else if (nm.StartsWith("CasetaAzotea_Jamba")) jambasCasetaVivas++;
					else if (nm == "CasetaAzotea_Dintel") dintelCaseta = pz;
				}
				else if (pz.Tipo == TipoPiezaEstructural.FosoAscensor && pz.Piso == Pisos && !nm.Contains("Dintel"))
				{
					paredesCasetaVivas++;
				}
			}

			if (tieneTechoCaseta && paredesCasetaVivas <= 1)
			{
				for (int i = _piezasVerticales.Count - 1; i >= 0; i--)
				{
					var pz = _piezasVerticales[i];
					if (pz == null || !IsInstanceValid(pz) || pz.Destruida) { _piezasVerticales.RemoveAt(i); continue; }
					if (pz.Tipo == TipoPiezaEstructural.CasetaAzotea)
					{
						Vector3 emp = new Vector3((float)GD.RandRange(-2.5, 2.5), -2.2f, (float)GD.RandRange(-2.5, 2.5));
						pz.DesprenderPorColapso(gestor, emp);
						_piezasVerticales.RemoveAt(i);
					}
				}
				ArrancarPuertasAzotea(gestor);
			}
			else if (dintelCaseta != null && jambasCasetaVivas == 0 && paredesCasetaVivas <= 2)
			{
				dintelCaseta.DesprenderPorColapso(gestor, new Vector3(0.0f, -2.0f, 0.0f));
				_piezasVerticales.Remove(dintelCaseta);
			}
		}
		finally
		{
			_evaluandoVertical = false;
		}
	}

	public void DespertarCorotosEnArea(Vector3 centro, float radio, GestorDestruccion gestor)
	{
		var g = gestor ?? _gestor;
		float rSq = radio * radio;
		foreach (var c in _corotos)
		{
			if (c == null || !IsInstanceValid(c) || c.Destruido) continue;
			Vector3 p = c.GlobalPosition;
			if (p.Y < centro.Y - 2.0f || p.Y > centro.Y + 12.0f) continue;
			float dx = p.X - centro.X;
			float dz = p.Z - centro.Z;
			if (dx * dx + dz * dz > rSq) continue;
			c.DespertarYEmpujar(Vector3.Down * (c.Mass * 0.45f), Vector3.Zero, g);
		}
	}

	/// <summary>
	/// Llamado cuando una losa o muro de EdificioDestructible se rompe: despierta corotos y derrumba
	/// casetas de azotea, barandas o escaleras que quedaron suspendidas sobre el área destruida.
	/// </summary>
	public void VerificarSoporteTrasDestruccion(int pisoDestruido, Vector3 posDestruida, float radio, GestorDestruccion gestor)
	{
		var g = gestor ?? _gestor;
		DespertarCorotosEnArea(posDestruida, radio + 2.2f, g);

		var space = GetWorld3D()?.DirectSpaceState;
		float rSq = (radio + 2.6f) * (radio + 2.6f);
		bool soltoAlgo = false;

		for (int i = _piezasVerticales.Count - 1; i >= 0; i--)
		{
			var pz = _piezasVerticales[i];
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida)
			{
				_piezasVerticales.RemoveAt(i);
				continue;
			}
			if (pz.Piso < pisoDestruido) continue;

			Vector3 p = pz.GlobalPosition;
			float dx = p.X - posDestruida.X;
			float dz = p.Z - posDestruida.Z;
			if (dx * dx + dz * dz > rSq) continue;

			// Para piezas que apoyan en la losa (caseta de azotea / barandas), verificar si sigue existiendo suelo debajo
			if (space != null && (pz.Tipo == TipoPiezaEstructural.CasetaAzotea || pz.Tipo == TipoPiezaEstructural.Baranda))
			{
				string nm = pz.Name.ToString();
				if (nm == "CasetaAzotea_Techo" || nm == "CasetaAzotea_Dintel") continue; // Evaluados por EvaluarEstabilidadVertical
				float yBase = p.Y - pz.TamanoAprox.Y * 0.5f;
				var q = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, yBase + 0.15f, p.Z), new Vector3(p.X, yBase - 0.55f, p.Z));
				q.Exclude = new Godot.Collections.Array<Rid> { pz.GetRid() };
				if (space.IntersectRay(q).Count == 0)
				{
					pz.DesprenderPorColapso(g, new Vector3((float)GD.RandRange(-1.8, 1.8), -2.4f, (float)GD.RandRange(-1.8, 1.8)));
					_piezasVerticales.RemoveAt(i);
					soltoAlgo = true;
				}
			}
		}

		if (soltoAlgo)
		{
			EvaluarEstabilidadVertical(g);
		}
	}

	private void ArrancarPuertasAzotea(GestorDestruccion gestor)
	{
		for (int i = _puertas.Count - 1; i >= 0; i--)
		{
			var p = _puertas[i];
			if (p == null || !IsInstanceValid(p)) { _puertas.RemoveAt(i); continue; }
			if (p.IndicePuerta >= 900 && !p.Arrancada)
			{
				p.ArrancarDeBisagras(new Vector3((float)GD.RandRange(-4.0, 4.0), -1.5f, (float)GD.RandRange(-4.0, 4.0)), gestor);
				_puertas.RemoveAt(i);
			}
		}
	}

	private static readonly bool _esMovilEstatico = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

	private static void AgregarCajaEstatica(StaticBody3D body, Vector3 pos, Vector3 tam, Material mat)
	{
		body.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tam },
			Position = pos,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovilEstatico ? 34.0f : 85.0f
		});
		body.AddChild(new CollisionShape3D
		{
			Position = pos,
			Shape = new BoxShape3D { Size = tam }
		});
	}

	public sealed class LayoutMinasGrill
	{
		public bool Valido;
		public int EdificioId;
		public float PisoY;
		public float AltoPiso;
		public Vector2 EntradaPuertaXZ;
		public Vector2 EntradaSecundariaXZ;
		public Vector2 EntradaNormalExtXZ;
		public Vector2 DirDentroXZ;
		public Vector2 DirLateralXZ;
		public Vector2 AceraFrenteXZ;
		public Vector2 CajaPedidoXZ;
		public Vector2 CajaEsperaClienteXZ;
		public Vector2 CajaPersonalXZ;
		public Vector2 ParrillaPolloXZ;
		public Vector2 ParrillaChefXZ;
		public Vector2 CocinaFondoXZ;
		public Vector2 GuardiaInteriorA;
		public Vector2 GuardiaInteriorB;
		public Vector2 GuardiaExteriorA;
		public Vector2 GuardiaExteriorB;
		public readonly List<(Vector2 MesaXZ, float YawRad, List<(Vector2 PosXZ, float YawMirarMesa)> Sillas)> Mesas = new();
	}

	private Vector2[] _mgFp;
	private Mundo.EdificioRegistro _mgReg;
	private InterioresManager.PlanAccesosEdificio _mgPlan;
	private HuecoVertical _mgHueco;
	private float _mgYPiso;
	private InterioresManager.EstadoEdificioPersistente _mgEstado;
	private Node3D _contenedorSalonMinasGrill;
	private bool _salonMinasGrillConstruido = false;
	private bool _salonMinasGrillActivo = false;

	/// <summary>
	/// Sistema dinámico tipo "cochera": el mobiliario denso de Minas Grill (20+ mesas, sillas, platos, barra, cocina,
	/// plantas, columnas y luces) NO se instancia ni consume FPS mientras nadie entre ni se pare frente al local.
	/// </summary>
	public void EstablecerSalonMinasGrillActivo(bool activo)
	{
		if (!EsEdificioMinasGrill(Registro) || _mgFp == null) return;
		if (activo && !_salonMinasGrillConstruido)
		{
			_salonMinasGrillConstruido = true;
			_contenedorSalonMinasGrill = new Node3D { Name = "SalonDinamicoMinasGrill" };
			AddChild(_contenedorSalonMinasGrill);
			ConstruirInteriorRestauranteMinasGrill(_mgFp, _mgReg, _mgPlan, _mgHueco, _mgYPiso, _mgEstado, _contenedorSalonMinasGrill);
		}
		_salonMinasGrillActivo = activo;
		if (_contenedorSalonMinasGrill != null && GodotObject.IsInstanceValid(_contenedorSalonMinasGrill))
		{
			_contenedorSalonMinasGrill.Visible = activo;
		}
	}

	public static bool EsEdificioMinasGrill(Mundo.EdificioRegistro reg)
	{
		if (reg == null) return false;
		if (!string.IsNullOrEmpty(reg.Nombre) && reg.Nombre.Contains("Minas Grill", StringComparison.OrdinalIgnoreCase))
			return true;
		return reg.Id == 4 && reg.CentroXZ.X > 300.0f && reg.CentroXZ.Y > 400.0f;
	}

	public static LayoutMinasGrill CalcularLayoutMinasGrill(
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		HuecoVertical hueco = default,
		bool esMovil = false)
	{
		var layout = new LayoutMinasGrill { Valido = false };
		if (reg == null || reg.Footprint == null || reg.Footprint.Length < 3 || plan == null || plan.Accesos.Count == 0)
			return layout;

		Vector2[] fp = AsegurarPoligonoCW(reg.Footprint);
		CalcularCotasPisos(reg, out float pisoBaseY, out float altoPiso, out _);

		// Elegir acceso principal a la calle (preferir Santamaría comercial más ancha) + acceso secundario si existe
		InterioresManager.AccesoPlan accMain = plan.Accesos[0];
		InterioresManager.AccesoPlan accSec = null;
		foreach (var acc in plan.Accesos)
		{
			if (acc.Tipo == TipoPuertaInteractiva.SantaMariaComercial &&
			    (accMain.Tipo != TipoPuertaInteractiva.SantaMariaComercial || acc.Ancho > accMain.Ancho))
			{
				accMain = acc;
			}
		}
		foreach (var acc in plan.Accesos)
		{
			if (acc != accMain && acc.IndiceArista == accMain.IndiceArista)
			{
				accSec = acc;
				break;
			}
		}

		Vector2 outN = accMain.NormalExterior.LengthSquared() > 0.01f
			? accMain.NormalExterior.Normalized()
			: new Vector2(0.0f, 1.0f);
		Vector2 dirIn = -outN;
		Vector2 dirLat = new Vector2(-dirIn.Y, dirIn.X);

		layout.Valido = true;
		layout.EdificioId = reg.Id;
		layout.PisoY = pisoBaseY;
		layout.AltoPiso = altoPiso;
		layout.EntradaPuertaXZ = accMain.PosicionXZ;
		layout.EntradaSecundariaXZ = accSec != null ? accSec.PosicionXZ : accMain.PosicionXZ;
		layout.EntradaNormalExtXZ = outN;
		layout.DirDentroXZ = dirIn;
		layout.DirLateralXZ = dirLat;
		layout.AceraFrenteXZ = accMain.PosicionXZ + outN * 3.4f;

		bool PuntoLibreInterior(Vector2 p, float minPared, float minHueco, float minPuerta = 2.0f)
		{
			if (!PuntoEnPoligono(p, fp)) return false;
			if (DistanciaMinimaAPerimetro(p, fp) < minPared) return false;
			if (hueco.Existe)
			{
				if (p.X > hueco.MinX - minHueco && p.X < hueco.MaxX + minHueco &&
				    p.Y > hueco.MinZ - minHueco && p.Y < hueco.MaxZ + minHueco)
					return false;
			}
			foreach (var a in plan.Accesos)
			{
				if (p.DistanceTo(a.PosicionXZ) < minPuerta) return false;
			}
			return true;
		}

		Vector2 BuscarPuntoCercanoLibre(Vector2 ideal, float minPared, float minHueco, float minPuerta = 2.0f)
		{
			if (PuntoLibreInterior(ideal, minPared, minHueco, minPuerta)) return ideal;
			for (float r = 0.8f; r <= 12.0f; r += 0.8f)
			{
				for (int k = 0; k < 12; k++)
				{
					float ang = k * Mathf.Tau / 12.0f;
					Vector2 cand = ideal + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
					if (PuntoLibreInterior(cand, minPared, minHueco, minPuerta)) return cand;
				}
			}
			return PuntoEnPoligono(reg.CentroXZ, fp) ? reg.CentroXZ : accMain.PosicionXZ + dirIn * 2.5f;
		}

		// Centrar el salón completo a lo ancho del local (2120 m²) para aprovechar todo el espacio!
		Vector2 centroFrente = accSec != null ? (accMain.PosicionXZ + accSec.PosicionXZ) * 0.5f : reg.CentroXZ;
		float latCentro = (centroFrente - accMain.PosicionXZ).Dot(dirLat);
		float latBase = Mathf.Clamp(latCentro, -14.0f, 14.0f);
		float yawFrente = Mathf.Atan2(outN.X, outN.Y);

		// 1. Gran Salón Comedor: rejilla amplia y ordenada de hasta 24 mesas (PC) / 10 mesas (móvil) llenando todo el restaurante
		int maxMesas = esMovil ? 10 : 24;
		float[] filasIn = { 4.2f, 7.6f, 11.0f, 14.4f, 17.8f };
		float[] colsLat = { -15.5f, -11.6f, -7.7f, -3.8f, 0.2f, 4.2f, 8.2f, 12.2f, 16.0f };

		foreach (float dIn in filasIn)
		{
			if (layout.Mesas.Count >= maxMesas) break;
			foreach (float dLat in colsLat)
			{
				if (layout.Mesas.Count >= maxMesas) break;
				// Dejar pasillo central despejado hacia la barra de pedidos
				if (Mathf.Abs(dLat) < 1.2f && dIn > 12.0f) continue;

				Vector2 mPos = accMain.PosicionXZ + dirIn * dIn + dirLat * (latBase + dLat);
				if (!PuntoLibreInterior(mPos, minPared: 1.65f, minHueco: 2.35f, minPuerta: 2.85f)) continue;

				var sillas = new List<(Vector2 PosXZ, float YawMirarMesa)>(4);
				Vector2[] offsetsSilla = esMovil
					? new[] { -dirLat * 0.88f, dirLat * 0.88f, -dirIn * 0.72f }
					: new[] { -dirLat * 0.88f, dirLat * 0.88f, -dirIn * 0.72f, dirIn * 0.72f };

				foreach (var offS in offsetsSilla)
				{
					Vector2 sPos = mPos + offS;
					if (PuntoLibreInterior(sPos, minPared: 0.55f, minHueco: 1.65f, minPuerta: 1.95f))
					{
						Vector2 haciaMesa = (mPos - sPos).Normalized();
						float yawS = Mathf.Atan2(-haciaMesa.X, -haciaMesa.Y);
						sillas.Add((sPos, yawS));
					}
				}
				if (sillas.Count >= 2)
				{
					layout.Mesas.Add((mPos, yawFrente, sillas));
				}
			}
		}

		// 2. Barra larga de pedidos / Caja al fondo del salón mirando al comedor
		float profCaja = 22.0f;
		layout.CajaPedidoXZ = BuscarPuntoCercanoLibre(accMain.PosicionXZ + dirIn * profCaja + dirLat * latBase, 2.2f, 2.35f, 3.0f);
		layout.CajaEsperaClienteXZ = BuscarPuntoCercanoLibre(layout.CajaPedidoXZ + outN * 1.55f, 0.90f, 1.6f, 1.6f);
		layout.CajaPersonalXZ = BuscarPuntoCercanoLibre(layout.CajaPedidoXZ + dirIn * 1.05f, 0.90f, 1.5f, 1.6f);

		// 3. Cocina comercial amplia y doble asador de pollos detrás de la barra
		layout.ParrillaPolloXZ = BuscarPuntoCercanoLibre(layout.CajaPedidoXZ + dirIn * 3.8f - dirLat * 2.0f, 1.6f, 2.1f, 2.5f);
		layout.ParrillaChefXZ = BuscarPuntoCercanoLibre(layout.ParrillaPolloXZ + outN * 1.15f, 0.80f, 1.4f, 1.6f);
		layout.CocinaFondoXZ = BuscarPuntoCercanoLibre(layout.CajaPedidoXZ + dirIn * 4.8f + dirLat * 3.2f, 1.4f, 2.0f, 2.5f);

		// 4. Puntos de patrulla de los 2 vigilantes nocturnos
		layout.GuardiaInteriorA = BuscarPuntoCercanoLibre(accMain.PosicionXZ + dirIn * 2.5f + dirLat * 1.6f, 0.85f, 1.5f, 1.2f);
		layout.GuardiaInteriorB = BuscarPuntoCercanoLibre(layout.CajaPedidoXZ + outN * 2.4f - dirLat * 2.5f, 0.85f, 1.5f, 1.4f);
		layout.GuardiaExteriorA = layout.AceraFrenteXZ - dirLat * 6.0f;
		layout.GuardiaExteriorB = layout.AceraFrenteXZ + dirLat * 6.0f;

		return layout;
	}

	private void ConstruirInteriorRestauranteMinasGrill(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		HuecoVertical hueco,
		float yPiso,
		InterioresManager.EstadoEdificioPersistente estado,
		Node3D contenedorDinamico)
	{
		var layout = CalcularLayoutMinasGrill(reg, plan, hueco, _esMovil);
		if (!layout.Valido) return;

		Vector2 outN = layout.EntradaNormalExtXZ;
		Vector2 dirIn = layout.DirDentroXZ;
		Vector2 dirLat = layout.DirLateralXZ;
		float yawFrente = Mathf.Atan2(outN.X, outN.Y);
		float yawAtras = Mathf.Atan2(-outN.X, -outN.Y);

		const string rBase = "res://modelos/interiores/restaurante/";
		string glbMesa = rBase + "mesa_restaurante.glb";
		string glbSilla = rBase + "silla_restaurante.glb";
		string glbTaburete = rBase + "taburete_barra.glb";
		string glbBarra = rBase + "barra_cocina.glb";
		string glbEstufa = rBase + "estufa_industrial.glb";
		string glbCampana = rBase + "campana_extractora.glb";
		string glbFregadero = rBase + "fregadero_cocina.glb";
		string glbNevera = rBase + "nevera_industrial.glb";
		string glbPapelera = rBase + "papelera.glb";
		string glbPollo = rBase + "pollo_entero.glb";
		string glbPresa = rBase + "presa_pollo.glb";
		string glbPlato = rBase + "plato.glb";
		string glbPapas = rBase + "papas_fritas.glb";
		string glbEnsalada = rBase + "ensalada.glb";
		string glbBebida = rBase + "bebida.glb";
		string glbSarten = rBase + "sarten.glb";
		string glbOlla = rBase + "olla.glb";
		string glbTabla = rBase + "tabla_picar.glb";

		CorotoReactivo ColocarCorotoRest(TipoCoroto tipo, string nombre, string ruta, Vector2 posXZ, float yBase, float yaw, Vector3 tam, float masa, float hp)
		{
			var cor = new CorotoReactivo();
			contenedorDinamico.AddChild(cor);
			cor.Inicializar(reg.Id, 0, tipo, nombre, ruta, new Vector3(posXZ.X, yBase, posXZ.Y), yaw, tam, masa, hp, _gestor);
			_corotos.Add(cor);
			return cor;
		}

		void AdjuntarDecoracion(Node3D padre, string rutaGlb, Vector3 localPos, Vector3 tamObj, float yawLocalDeg = 0.0f)
		{
			var vis = BibliotecaInteriores.InstanciarNormalizado(rutaGlb, tamObj, pivoteBisagraIzq: false, preservarProporcion: true, rotacionInternaYDeg: yawLocalDeg);
			if (vis == null) return;
			vis.Position = localPos;
			padre.AddChild(vis);
		}

		// Materiales de identidad visual Minas Grill (verde lima + marrón espresso + acero + brasas)
		var matAceroBrasa = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.72f, 0.76f), Roughness = 0.34f, Metallic = 0.68f };
		var matMarronCol = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.20f, 0.16f), Roughness = 0.72f };
		var matLimaAcento = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.84f, 0.12f), Roughness = 0.50f };
		var matMaceta = new StandardMaterial3D { AlbedoColor = new Color(0.58f, 0.32f, 0.20f), Roughness = 0.82f };
		var matPlanta = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.48f, 0.18f), Roughness = 0.78f };
		var matTvMarco = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.09f, 0.10f), Roughness = 0.35f };
		var matBrasaCaliente = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.38f, 0.06f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.32f, 0.04f),
			EmissionEnergyMultiplier = 2.6f,
			Roughness = 0.85f
		};

		// 1. Iluminación uniforme del gran salón y cocina (rejilla de paneles LED en todo el techo)
		float[] luzIn = { 5.0f, 11.5f, 18.0f, 24.0f };
		float[] luzLat = _esMovil ? new[] { -8.0f, 0.0f, 8.0f } : new[] { -13.0f, -4.5f, 4.5f, 13.0f };
		Vector2 refCentro = (layout.EntradaPuertaXZ + layout.EntradaSecundariaXZ) * 0.5f;
		foreach (float li in luzIn)
		{
			foreach (float ll in luzLat)
			{
				Vector2 pL = refCentro + dirIn * li + dirLat * ll;
				if (!PuntoEnPoligono(pL, fp)) continue;
				contenedorDinamico.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(1.35f, 0.06f, 1.35f) },
					Position = new Vector3(pL.X, yPiso + AltoPiso - 0.14f, pL.Y),
					MaterialOverride = BibliotecaInteriores.MatLuzTechoOn,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = _esMovil ? 38.0f : 85.0f
				});
			}
		}

		// 2. Columnas decorativas Minas Grill (marrón + franja verde lima) + macetas con plantas tropicales + pantallas TV
		// Ahora con PiezaEstructural + BoxShape3D real para colisión y destrucción!
		float[] colIn = { 7.5f, 15.5f };
		float[] colLat = { -9.5f, 9.5f };
		Material matColDanadaMg = _mundo?.Gestor?.MaterialConcretoDanado ?? matMarronCol;
		foreach (float ci in colIn)
		{
			foreach (float cl in colLat)
			{
				Vector2 pC = refCentro + dirIn * ci + dirLat * cl;
				if (!PuntoEnPoligono(pC, fp) || DistanciaMinimaAPerimetro(pC, fp) < 2.2f) continue;
				var tamCol = new Vector3(0.52f, AltoPiso, 0.52f);
				var colNodo = new PiezaEstructural
				{
					Name = $"ColumnaMinasGrill_{(int)ci}_{(int)cl}",
					Tipo = TipoPiezaEstructural.Columna,
					Piso = 0,
					Hp = 90.0f,
					HpMax = 90.0f,
					TamanoAprox = tamCol,
					ColorBase = matMarronCol.AlbedoColor,
					MaterialDanado = matColDanadaMg,
					Position = new Vector3(pC.X, yPiso + AltoPiso * 0.5f, pC.Y),
					Rotation = new Vector3(0.0f, yawFrente, 0.0f)
				};
				contenedorDinamico.AddChild(colNodo);
				var mallaCol = new MeshInstance3D { Mesh = new BoxMesh { Size = tamCol }, MaterialOverride = matMarronCol, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
				colNodo.Malla = mallaCol;
				colNodo.AddChild(mallaCol);
				colNodo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamCol } });
				colNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.24f, 0.56f) }, Position = new Vector3(0.0f, AltoPiso * 0.5f - 0.55f, 0.0f), MaterialOverride = matLimaAcento, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				// TV colgada en las columnas frontales: conectada al VPS (Canal 1 PlayStation) solo al entrar y mirarla!
				if (ci < 10.0f)
				{
					colNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.25f, 0.72f, 0.07f) }, Position = new Vector3(0.0f, 2.55f - AltoPiso * 0.5f, 0.30f), MaterialOverride = matTvMarco, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
					var tvQuadMg = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1.16f, 0.62f) }, MaterialOverride = BibliotecaInteriores.MatPantallaTvRuidoCosmico, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
					var tvLiveMg = new TvPantallaLive { Name = "TvMinasGrillLive", Position = new Vector3(0.0f, 2.55f - AltoPiso * 0.5f, 0.338f) };
					tvLiveMg.AddChild(tvQuadMg);
					tvLiveMg.Inicializar("playstation", "TV MINAS GRILL · PLAYSTATION", new Vector2(1.16f, 0.62f), esCasa70: false, permiteControlRemoto: false, rangoActivacion: 26.0f, corotoPadre: null, meshExistente: tvQuadMg, crearColliderControl: false);
					colNodo.AddChild(tvLiveMg);
				}
				// Maceta decorativa junto a cada columna
				Vector3 posMac = new Vector3(0.55f, -AltoPiso * 0.5f, 0.0f);
				colNodo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.26f, BottomRadius = 0.20f, Height = 0.46f, RadialSegments = 8 }, Position = posMac + Vector3.Up * 0.23f, MaterialOverride = matMaceta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				colNodo.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.44f, Height = 0.78f, RadialSegments = 8, Rings = 6 }, Position = posMac + Vector3.Up * 0.78f, MaterialOverride = matPlanta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
		}

		// 3. Mesas del gran comedor + sillas + platos de pollo en brasa, papas fritas, ensalada y refrescos
		Vector3 tamMesa = new Vector3(1.42f, 0.78f, 0.92f);
		Vector3 tamSilla = new Vector3(0.48f, 0.88f, 0.48f);
		for (int m = 0; m < layout.Mesas.Count; m++)
		{
			var mesaInfo = layout.Mesas[m];
			var mesaCor = ColocarCorotoRest(TipoCoroto.MuebleMadera, "MESA DE RESTAURANTE", glbMesa, mesaInfo.MesaXZ, yPiso + 0.01f, mesaInfo.YawRad, tamMesa, 20.0f, 36.0f);

			float yTopMesa = tamMesa.Y * 0.5f + 0.005f;
			AdjuntarDecoracion(mesaCor, (m % 2 == 0) ? glbPollo : glbPlato, new Vector3(0.0f, yTopMesa, 0.0f), new Vector3(0.44f, 0.24f, 0.36f), m * 35.0f);
			AdjuntarDecoracion(mesaCor, glbBebida, new Vector3(0.42f, yTopMesa, 0.18f), new Vector3(0.11f, 0.18f, 0.11f));
			if (!_esMovil)
			{
				AdjuntarDecoracion(mesaCor, (m % 3 == 0) ? glbPapas : (m % 3 == 1 ? glbEnsalada : glbPresa), new Vector3(-0.38f, yTopMesa, -0.14f), new Vector3(0.24f, 0.14f, 0.24f));
				AdjuntarDecoracion(mesaCor, glbBebida, new Vector3(-0.42f, yTopMesa, 0.20f), new Vector3(0.11f, 0.18f, 0.11f));
				if (m % 2 == 0)
					AdjuntarDecoracion(mesaCor, glbPlato, new Vector3(0.36f, yTopMesa, -0.22f), new Vector3(0.26f, 0.08f, 0.26f));
			}

			foreach (var silla in mesaInfo.Sillas)
			{
				ColocarCorotoRest(TipoCoroto.MuebleMadera, "SILLA DE RESTAURANTE", glbSilla, silla.PosXZ, yPiso + 0.01f, silla.YawMirarMesa + Mathf.Pi, tamSilla, 5.5f, 18.0f);
			}
		}

		// 4. Gran Barra de despacho (7 módulos en PC / 5 en móvil) + 2 cajas registradoras + taburetes + neveras de bebidas
		Vector3 tamBarra = new Vector3(1.45f, 0.96f, 0.72f);
		int rangoBarra = _esMovil ? 2 : 3;
		for (int b = -rangoBarra; b <= rangoBarra; b++)
		{
			Vector2 posB = layout.CajaPedidoXZ + dirLat * (b * 1.48f);
			if (!PuntoEnPoligono(posB, fp)) continue;
			var barraCor = ColocarCorotoRest(TipoCoroto.MuebleMadera, "MOSTRADOR MINAS GRILL", glbBarra, posB, yPiso + 0.01f, yawFrente, tamBarra, 34.0f, 52.0f);
			if (b == 0 || b == -2)
			{
				AdjuntarDecoracion(barraCor, "res://modelos/interiores/corotos/caja_registradora.glb", new Vector3(0.0f, tamBarra.Y * 0.5f, 0.0f), new Vector3(0.46f, 0.36f, 0.42f));
			}
			else if (b == -1 || b == 2)
			{
				AdjuntarDecoracion(barraCor, glbPollo, new Vector3(0.0f, tamBarra.Y * 0.5f, 0.0f), new Vector3(0.46f, 0.26f, 0.38f));
			}
			else
			{
				AdjuntarDecoracion(barraCor, glbPresa, new Vector3(-0.25f, tamBarra.Y * 0.5f, 0.0f), new Vector3(0.28f, 0.16f, 0.28f));
				AdjuntarDecoracion(barraCor, glbPapas, new Vector3(0.26f, tamBarra.Y * 0.5f, 0.0f), new Vector3(0.22f, 0.16f, 0.22f));
				AdjuntarDecoracion(barraCor, glbBebida, new Vector3(0.0f, tamBarra.Y * 0.5f, 0.18f), new Vector3(0.11f, 0.18f, 0.11f));
			}

			if (!_esMovil || b % 2 != 0)
			{
				Vector2 posTab = posB + outN * 0.88f;
				if (PuntoEnPoligono(posTab, fp))
				{
					ColocarCorotoRest(TipoCoroto.MuebleMadera, "TABURETE DE BARRA", glbTaburete, posTab, yPiso + 0.01f, yawAtras, new Vector3(0.42f, 0.72f, 0.42f), 5.0f, 18.0f);
				}
			}
		}

		// Neveras exhibidoras de refrescos a ambos lados de la barra
		foreach (float ladoNev in new[] { -1.0f, 1.0f })
		{
			Vector2 posNev = layout.CajaPedidoXZ + dirLat * (ladoNev * (rangoBarra + 1.15f) * 1.48f);
			if (PuntoEnPoligono(posNev, fp))
			{
				ColocarCorotoRest(TipoCoroto.Electrodomestico, "NEVERA EXHIBIDORA DE REFRESCOS", glbNevera, posNev, yPiso + 0.01f, yawFrente, new Vector3(1.05f, 2.04f, 0.86f), 55.0f, 70.0f);
			}
			Vector2 posPap = posNev + outN * 1.1f;
			if (PuntoEnPoligono(posPap, fp))
			{
				ColocarCorotoRest(TipoCoroto.CajaComercial, "PAPELERA DEL SALÓN", glbPapelera, posPap, yPiso + 0.01f, yawFrente, new Vector3(0.44f, 0.65f, 0.44f), 6.0f, 18.0f);
			}
		}

		// Doble Tablero de Menú iluminado sobre la barra (ahora destructible con colisión real)
		var tamMenuMg = new Vector3(5.8f, 1.02f, 0.12f);
		var menuPanel = new PiezaEstructural
		{
			Name = "MenuMinasGrill",
			Tipo = TipoPiezaEstructural.Baranda,
			Piso = 0,
			Hp = 45.0f,
			HpMax = 45.0f,
			TamanoAprox = tamMenuMg,
			ColorBase = new Color(0.11f, 0.09f, 0.08f),
			MaterialDanado = matColDanadaMg,
			Position = new Vector3(layout.CajaPedidoXZ.X, yPiso + Mathf.Min(2.58f, AltoPiso - 0.52f), layout.CajaPedidoXZ.Y),
			Rotation = new Vector3(0.0f, yawFrente, 0.0f)
		};
		contenedorDinamico.AddChild(menuPanel);
		var mallaMenu = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(5.8f, 1.02f, 0.09f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.09f, 0.08f), Roughness = 0.62f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovil ? 32.0f : 72.0f
		};
		menuPanel.Malla = mallaMenu;
		menuPanel.AddChild(mallaMenu);
		menuPanel.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamMenuMg } });
		menuPanel.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(5.9f, 0.09f, 0.11f) },
			Position = new Vector3(0.0f, 0.54f, 0.0f),
			MaterialOverride = matLimaAcento,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		menuPanel.AddChild(new Label3D
		{
			Text = "MINAS GRILL · MENÚ EN BRASA\nPOLLO ENTERO · 1/2 POLLO · PARRILLA MIXTA · COMBO FAMILIAR\nYUCA FRITA · PAPAS · BOLLITOS · ENSALADA · REFRESCOS",
			Position = new Vector3(0.0f, 0.0f, 0.06f),
			PixelSize = 0.0052f,
			FontSize = 32,
			Modulate = new Color(1.0f, 0.92f, 0.44f),
			OutlineSize = 5,
			OutlineModulate = Colors.Black,
			VisibilityRangeEnd = _esMovil ? 30.0f : 65.0f
		});

		// 5. Doble Asador / Brasero de Pollos en Brasa (parrilla acero + brasas encendidas + 8 pollos en espetón + doble campana)
		for (int idxAs = 0; idxAs < (_esMovil ? 1 : 2); idxAs++)
		{
			Vector2 posAs = layout.ParrillaPolloXZ + dirLat * (idxAs * 2.85f);
			if (!PuntoEnPoligono(posAs, fp)) continue;
			var asadorNodo = new Node3D
			{
				Name = $"AsadorPollosMinasGrill_{idxAs}",
				Position = new Vector3(posAs.X, yPiso, posAs.Y),
				Rotation = new Vector3(0.0f, yawFrente, 0.0f)
			};
			contenedorDinamico.AddChild(asadorNodo);
			var asadorBody = new StaticBody3D { Name = $"CuerpoAsador_{idxAs}" };
			asadorBody.SetMeta("interior_building_id", reg.Id);
			asadorNodo.AddChild(asadorBody);
			asadorBody.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.45f, 0.96f, 0.90f) },
				Position = new Vector3(0.0f, 0.48f, 0.0f),
				MaterialOverride = matAceroBrasa,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = _esMovil ? 32.0f : 72.0f
			});
			asadorBody.AddChild(new CollisionShape3D
			{
				Position = new Vector3(0.0f, 0.48f, 0.0f),
				Shape = new BoxShape3D { Size = new Vector3(2.45f, 0.96f, 0.90f) }
			});
			asadorNodo.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(2.15f, 0.12f, 0.64f) },
				Position = new Vector3(0.0f, 0.99f, 0.0f),
				MaterialOverride = matBrasaCaliente,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			asadorNodo.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 2.35f, RadialSegments = 6 },
				Position = new Vector3(0.0f, 1.32f, 0.0f),
				RotationDegrees = new Vector3(0.0f, 0.0f, 90.0f),
				MaterialOverride = matAceroBrasa,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			int numPollosBrasa = _esMovil ? 3 : 4;
			for (int pIdx = 0; pIdx < numPollosBrasa; pIdx++)
			{
				float xPollo = Mathf.Lerp(-0.82f, 0.82f, numPollosBrasa > 1 ? pIdx / (float)(numPollosBrasa - 1) : 0.5f);
				AdjuntarDecoracion(asadorNodo, glbPollo, new Vector3(xPollo, 1.18f, 0.0f), new Vector3(0.42f, 0.28f, 0.36f), 15.0f * pIdx);
			}
			AdjuntarDecoracion(asadorNodo, glbCampana, new Vector3(0.0f, 2.08f, 0.0f), new Vector3(2.40f, 0.80f, 0.96f));
			if (!_esMovil && idxAs == 0)
			{
				asadorNodo.AddChild(new OmniLight3D
				{
					Position = new Vector3(1.2f, 1.65f, 0.45f),
					LightColor = new Color(1.0f, 0.62f, 0.24f),
					LightEnergy = 1.85f,
					OmniRange = 13.0f,
					ShadowEnabled = false
				});
			}
		}

		// 6. Cocina Comercial completa (2 estufas, fregadero, 2 mesones de preparación, neveras/congeladores y 2 bombonas de gas)
		Vector2[] spotsCocina =
		{
			layout.CocinaFondoXZ - dirLat * 2.2f,
			layout.CocinaFondoXZ - dirLat * 0.7f,
			layout.CocinaFondoXZ + dirLat * 0.9f,
			layout.CocinaFondoXZ + dirLat * 2.5f,
			layout.CocinaFondoXZ + dirLat * 4.1f,
			layout.ParrillaPolloXZ - dirLat * 2.6f,
			layout.ParrillaPolloXZ + dirIn * 1.6f
		};
		if (PuntoEnPoligono(spotsCocina[0], fp))
		{
			var est1 = ColocarCorotoRest(TipoCoroto.Cocina, "ESTUFA INDUSTRIAL", glbEstufa, spotsCocina[0], yPiso + 0.01f, yawFrente, new Vector3(0.98f, 0.94f, 0.82f), 42.0f, 44.0f);
			AdjuntarDecoracion(est1, glbOlla, new Vector3(-0.18f, 0.48f, -0.05f), new Vector3(0.32f, 0.24f, 0.32f));
			AdjuntarDecoracion(est1, glbSarten, new Vector3(0.22f, 0.48f, 0.08f), new Vector3(0.34f, 0.12f, 0.34f));
		}
		if (!_esMovil && PuntoEnPoligono(spotsCocina[1], fp))
		{
			var est2 = ColocarCorotoRest(TipoCoroto.Cocina, "FREIDORA / ESTUFA DE PAPAS", glbEstufa, spotsCocina[1], yPiso + 0.01f, yawFrente, new Vector3(0.98f, 0.94f, 0.82f), 42.0f, 44.0f);
			AdjuntarDecoracion(est2, glbSarten, new Vector3(-0.18f, 0.48f, 0.02f), new Vector3(0.34f, 0.12f, 0.34f));
			AdjuntarDecoracion(est2, glbOlla, new Vector3(0.20f, 0.48f, -0.04f), new Vector3(0.32f, 0.24f, 0.32f));
		}
		if (PuntoEnPoligono(spotsCocina[2], fp))
		{
			ColocarCorotoRest(TipoCoroto.MuebleMadera, "FREGADERO INDUSTRIAL", glbFregadero, spotsCocina[2], yPiso + 0.01f, yawFrente, new Vector3(1.18f, 0.94f, 0.78f), 32.0f, 48.0f);
		}
		if (PuntoEnPoligono(spotsCocina[3], fp))
		{
			var prepCor = ColocarCorotoRest(TipoCoroto.MuebleMadera, "MESÓN DE PREPARACIÓN", glbBarra, spotsCocina[3], yPiso + 0.01f, yawFrente, new Vector3(1.42f, 0.94f, 0.76f), 28.0f, 42.0f);
			AdjuntarDecoracion(prepCor, glbTabla, new Vector3(-0.24f, 0.48f, 0.0f), new Vector3(0.42f, 0.08f, 0.32f));
			AdjuntarDecoracion(prepCor, glbPollo, new Vector3(0.24f, 0.48f, 0.0f), new Vector3(0.40f, 0.24f, 0.34f));
		}
		if (PuntoEnPoligono(spotsCocina[4], fp))
		{
			ColocarCorotoRest(TipoCoroto.Electrodomestico, "NEVERA INDUSTRIAL", glbNevera, spotsCocina[4], yPiso + 0.01f, yawFrente, new Vector3(1.05f, 2.02f, 0.86f), 55.0f, 70.0f);
		}
		if (!_esMovil && PuntoEnPoligono(spotsCocina[5], fp))
		{
			ColocarCorotoRest(TipoCoroto.Electrodomestico, "CONGELADOR DE POLLOS", glbNevera, spotsCocina[5], yPiso + 0.01f, yawFrente, new Vector3(1.00f, 1.98f, 0.84f), 55.0f, 70.0f);
			Vector2 posBasura = spotsCocina[5] + outN * 1.15f;
			if (PuntoEnPoligono(posBasura, fp))
				ColocarCorotoRest(TipoCoroto.CajaComercial, "PAPELERA DE COCINA", glbPapelera, posBasura, yPiso + 0.01f, yawFrente, new Vector3(0.42f, 0.62f, 0.42f), 6.0f, 18.0f);
		}
		for (int bg = 0; bg < 2; bg++)
		{
			Vector2 posGas = spotsCocina[6] + dirLat * (bg * 0.58f - 0.29f);
			if (PuntoEnPoligono(posGas, fp))
			{
				ColocarCorotoRest(TipoCoroto.BombonaGas, "BOMBONA DE GAS INDUSTRIAL (¡EXPLOSIVA!)", "", posGas, yPiso + 0.01f, 0.0f, new Vector3(0.40f, 0.68f, 0.40f), 22.0f, 20.0f);
			}
		}
	}

	private void ConstruirTabiquesYCorotos(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		HuecoVertical hueco,
		bool esComercio,
		InterioresManager.EstadoEdificioPersistente estado)
	{
		// En torres muy altas (6..16 pisos) amoblamos PB, Piso 1, Piso 2 y el último piso (Penthouse)
		// para mantener el árbol ligero en Moto G15 y HD 4600 mientras los demás pisos conservan habitaciones/ventanas limpias.
		int maxCorotosEdificio = _esMovil ? 4 : 18;
		int corotosColocados = 0;
		var rng = new Random(reg.Id * 48271 + 1337);
		int idxPuertaInt = 500;

		var ocupadosPorPiso = new List<(Vector2 pos, float radio)>();

		for (int piso = 0; piso < Pisos; piso++)
		{
			bool amoblarEstePiso = (piso <= 2) || (piso == Pisos - 1);
			if (!amoblarEstePiso) continue;

			float yPiso = PisoBaseY + piso * AltoPiso;
			ocupadosPorPiso.Clear();

			// Minas Grill (PB): guardar parámetros para instanciación perezosa bajo demanda (estilo cochera -> 0 FPS cuando nadie entra ni mira!)
			if (piso == 0 && EsEdificioMinasGrill(reg))
			{
				_mgFp = fp;
				_mgReg = reg;
				_mgPlan = plan;
				_mgHueco = hueco;
				_mgYPiso = yPiso;
				_mgEstado = estado;
				if (_mundo?.MinasGrill != null && _mundo.MinasGrill.SalonDebeEstarActivo)
				{
					EstablecerSalonMinasGrillActivo(true);
				}
				continue;
			}

			// Reservar zonas despejadas alrededor de puertas exteriores y núcleo vertical
			(Vector2 posPuerta, Vector2 dirIn, float fondo)? zonaCochera = null;
			if (piso == 0)
			{
				foreach (var acc in plan.Accesos)
				{
					ocupadosPorPiso.Add((acc.PosicionXZ, acc.Ancho * 0.65f + 1.35f));
				}

				// Planificar cochera dentro de la casa/comercio detrás de Santamaría o Portón de Garaje:
				// El vehículo NO se instancia ni se dibuja mientras el portón esté cerrado (ahorro total de FPS);
				// aparece garantizado justo en el instante en que el jugador abre el portón/santamaría!
				if (_mundo?.Vehiculos != null)
				{
					foreach (var acc in plan.Accesos)
					{
						if ((acc.Tipo != TipoPuertaInteractiva.PortonGarajeDoble && acc.Tipo != TipoPuertaInteractiva.SantaMariaComercial) || acc.Ancho < 2.95f)
							continue;

						Vector2 dirIn = -acc.NormalExterior.Normalized();
						Vector2 dirLat = new Vector2(-dirIn.Y, dirIn.X);
						float fondoLibre = 0.0f;
						for (float d = 0.65f; d <= 7.8f; d += 0.35f)
						{
							Vector2 cTest = acc.PosicionXZ + dirIn * d;
							Vector2 lTest = cTest - dirLat * 1.15f;
							Vector2 rTest = cTest + dirLat * 1.15f;
							if (!PuntoEnPoligono(cTest, fp) || !PuntoEnPoligono(lTest, fp) || !PuntoEnPoligono(rTest, fp)) break;
							if (DistanciaMinimaAPerimetro(cTest, fp) < 0.28f || DistanciaMinimaAPerimetro(lTest, fp) < 0.28f || DistanciaMinimaAPerimetro(rTest, fp) < 0.28f) break;
							if (hueco.Existe &&
								((cTest.X > hueco.MinX - 0.65f && cTest.X < hueco.MaxX + 0.65f && cTest.Y > hueco.MinZ - 0.65f && cTest.Y < hueco.MaxZ + 0.65f) ||
								 (lTest.X > hueco.MinX - 0.55f && lTest.X < hueco.MaxX + 0.55f && lTest.Y > hueco.MinZ - 0.55f && lTest.Y < hueco.MaxZ + 0.55f) ||
								 (rTest.X > hueco.MinX - 0.55f && rTest.X < hueco.MaxX + 0.55f && rTest.Y > hueco.MinZ - 0.55f && rTest.Y < hueco.MaxZ + 0.55f)))
								break;
							fondoLibre = d;
						}

						if (fondoLibre >= 4.9f)
						{
							zonaCochera = (acc.PosicionXZ, dirIn, fondoLibre);
							float yawSalida = Mathf.Atan2(-acc.NormalExterior.X, -acc.NormalExterior.Y);
							Vector2 centroCochera = acc.PosicionXZ + dirIn * Mathf.Clamp(fondoLibre * 0.52f, 2.75f, 3.45f);
							Vector3 posCochera3D = new Vector3(centroCochera.X, yPiso + 0.05f, centroCochera.Y);
							int edIdLocal = reg.Id;
							float fondoLocal = fondoLibre;

							// Localizar la puerta/portón física correspondiente a este acceso
							PuertaInteractiva puertaCochera = null;
							float bestDistSq = 2.4f * 2.4f;
							for (int pIdx = 0; pIdx < _puertas.Count; pIdx++)
							{
								var pu = _puertas[pIdx];
								if (pu == null || !IsInstanceValid(pu)) continue;
								if (pu.Tipo != TipoPuertaInteractiva.PortonGarajeDoble && pu.Tipo != TipoPuertaInteractiva.SantaMariaComercial) continue;
								float dxP = pu.GlobalPosition.X - acc.PosicionXZ.X;
								float dzP = pu.GlobalPosition.Z - acc.PosicionXZ.Y;
								float dSqP = dxP * dxP + dzP * dzP;
								if (dSqP < bestDistSq)
								{
									bestDistSq = dSqP;
									puertaCochera = pu;
								}
							}

							if (puertaCochera == null || puertaCochera.Abierta)
							{
								// Si el portón ya estaba abierto o arrancado en esta partida, mostrar su vehículo de inmediato
								_mundo.Vehiculos.SpawnearVehiculoEnCochera(edIdLocal, posCochera3D, yawSalida, fondoLocal);
							}
							else
							{
								// Portón cerrado -> 0 vehículos dibujados hasta que el jugador abra la cochera!
								bool yaSpawneado = false;
								puertaCochera.AlAbrirse += () =>
								{
									if (yaSpawneado) return;
									yaSpawneado = true;
									_mundo?.Vehiculos?.SpawnearVehiculoEnCochera(edIdLocal, posCochera3D, yawSalida, fondoLocal);
								};
							}

							// Reservar todo el carril de la cochera para que los corotos se reubiquen en el resto de la casa
							for (float r = 1.4f; r <= fondoLibre - 0.4f; r += 1.5f)
							{
								ocupadosPorPiso.Add((acc.PosicionXZ + dirIn * r, 1.75f));
							}
							break;
						}
					}
				}
			}
			if (hueco.Existe)
			{
				float rH = Mathf.Max(hueco.MaxX - hueco.MinX, hueco.MaxZ - hueco.MinZ) * 0.65f + 0.95f;
				ocupadosPorPiso.Add((hueco.Centro, rH));
				// Reservar también ambos desembarcos (entrada inferior y salida superior) frente a escaleras
				bool runX = Mathf.Abs(hueco.DirSubidaXZ.X) >= Mathf.Abs(hueco.DirSubidaXZ.Y);
				Vector2 ejeRun = runX ? new Vector2(1.0f, 0.0f) : new Vector2(0.0f, 1.0f);
				float halfLen = (runX ? (hueco.MaxX - hueco.MinX) : (hueco.MaxZ - hueco.MinZ)) * 0.5f;
				ocupadosPorPiso.Add((hueco.Centro + ejeRun * (halfLen + 1.05f), 1.35f));
				ocupadosPorPiso.Add((hueco.Centro - ejeRun * (halfLen + 1.05f), 1.35f));
			}

			// La Sala VIP con Smart TV 55" en vivo ('casa70') vive ahora en Tu Casa Real (#519, HitosCoromotoManager)
			// para garantizar una única instancia oficial sin duplicados en el edificio vecino (#1).
			bool esSalaVipCasa70 = false;
			if (esSalaVipCasa70)
			{
				ConstruirSalaVipCasa70(fp, reg, plan, hueco, zonaCochera, yPiso, ocupadosPorPiso);
			}

			// Lobby y oficinas ricas para Torre Central de Misión 01 (id=25, 16 pisos, 49.9m)
			bool esTorreMisionLobby = (piso == 0 && EsTorreMisionInicial(reg));
			if (esTorreMisionLobby)
			{
				ConstruirLobbyTorreMision(fp, reg, plan, hueco, yPiso, ocupadosPorPiso);
			}

			// 1. Tabique divisor de cuarto con puerta interior de madera real (si el piso tiene holgura y no choca con hueco, cochera ni Sala VIP)
			(Vector2 a, Vector2 b)? segTabique = null;
			bool chocaCochera = zonaCochera.HasValue &&
				DistanciaPuntoASegmento(reg.CentroXZ, zonaCochera.Value.posPuerta, zonaCochera.Value.posPuerta + zonaCochera.Value.dirIn * zonaCochera.Value.fondo) < 2.35f;
			if (!esSalaVipCasa70 && !esTorreMisionLobby && !chocaCochera && reg.Area >= 46.0f && (!hueco.Existe || reg.CentroXZ.DistanceTo(hueco.Centro) > 2.4f))
			{
				segTabique = IntentarCrearTabiqueConPuerta(fp, reg, piso, yPiso, hueco, plan, estado, ref idxPuertaInt, out Vector2? puertaIntPos);
				if (segTabique.HasValue)
				{
					_tabiquesPorPiso[piso] = segTabique.Value;
				}
				if (puertaIntPos.HasValue)
				{
					ocupadosPorPiso.Add((puertaIntPos.Value, 1.35f));
				}
			}

			// 2. Plafón de luz interior en techo (en móvil solo planta baja para ahorrar draw calls)
			if ((!_esMovil || piso == 0) && PuntoEnPoligono(reg.CentroXZ, fp) && (!hueco.Existe || reg.CentroXZ.DistanceTo(hueco.Centro) > 1.8f))
			{
				_cascaronEstatico.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(0.70f, 0.05f, 0.70f) },
					Position = new Vector3(reg.CentroXZ.X, yPiso + AltoPiso - 0.16f, reg.CentroXZ.Y),
					MaterialOverride = BibliotecaInteriores.MatLuzTechoOn,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					VisibilityRangeEnd = _esMovil ? 28.0f : 65.0f
				});
			}

			// 3. Catálogo de corotos según uso del piso (Comercial PB vs Residencial Sala/Cocina vs Cuartos)
			var catalogo = (piso == 0 && esComercio)
				? ObtenerCatalogoComercial()
				: (piso == 0 ? ObtenerCatalogoPlantaBajaResidencial() : ObtenerCatalogoPisoSuperior());

			int cuotaPiso = Math.Min(catalogo.Length, _esMovil ? 4 : 9);
			for (int k = 0; k < cuotaPiso && corotosColocados < maxCorotosEdificio; k++)
			{
				var spec = catalogo[k];
				float radioReq = Mathf.Sqrt(spec.Tam.X * spec.Tam.X + spec.Tam.Z * spec.Tam.Z) * 0.5f + 0.18f;

				if (BuscarSpotInteriorLibre(fp, reg, spec.Tam.X, spec.Tam.Z, radioReq, hueco, segTabique, ocupadosPorPiso, rng, out Vector2 spot, out float yaw))
				{
					ocupadosPorPiso.Add((spot, radioReq + 0.24f));
					var coroto = new CorotoReactivo();
					_contenedorCorotos.AddChild(coroto);
					coroto.Inicializar(
						reg.Id, piso, spec.Tipo, spec.Nombre, spec.RutaGlb,
						new Vector3(spot.X, yPiso + 0.01f, spot.Y),
						yaw, spec.Tam, spec.Masa, spec.Hp, _gestor, spec.SubTipoLiviano
					);
					// Solo algunos TVs modernos se conectan al VPS (PlayStation / 3D-Freak); los CRT y el resto conservan ruido cósmico!
					if (spec.Tipo == TipoCoroto.Televisor &&
						spec.RutaGlb.Contains("televisor_pantalla_plana", StringComparison.OrdinalIgnoreCase) &&
						((reg.Id + piso) % 2 == 0))
					{
						string chTv = ((reg.Id + piso) % 4 == 0) ? "freak3d" : "playstation";
						string nomTv = chTv == "freak3d" ? "SMART TV · 3D / FREAK" : "SMART TV · PLAYSTATION";
						Vector2 szPant = new Vector2(spec.Tam.X * 0.968f, spec.Tam.Y * 0.805f);
						var tvLive = new TvPantallaLive
						{
							Name = "TvPantallaPlanaLive",
							Position = new Vector3(0.0f, spec.Tam.Y * 0.076f, spec.Tam.Z * 0.168f + 0.006f)
						};
						tvLive.Inicializar(chTv, nomTv, szPant, esCasa70: false, permiteControlRemoto: false, rangoActivacion: 17.5f, corotoPadre: coroto);
						coroto.AddChild(tvLive);
					}
					_corotos.Add(coroto);
					corotosColocados++;
				}
			}
		}
	}

	/// <summary>
	/// Sala VIP dedicada para Casa #70 (id=1, Calle Aragua):
	/// - Smart TV de 55" (1.26m x 0.71m) en vivo (canal personalizable 'casa70' por URL + PlayStation + 3D/Freak + Ruido Cósmico)
	/// - Mueble rack + barra de sonido + lámpara cálida + alfombra + mesita de centro con control remoto
	/// - Sofá de 3 puestos (3 plazas sentables) + sillón individual (1 plaza sentable) mirando de frente al TV
	/// </summary>
	private void ConstruirSalaVipCasa70(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		HuecoVertical hueco,
		(Vector2 posPuerta, Vector2 dirIn, float fondo)? zonaCochera,
		float yPiso,
		List<(Vector2 pos, float radio)> ocupadosPorPiso)
	{
		if (fp == null || fp.Length < 3) return;

		// Elegir el mejor tramo de pared interior larga libre de puertas, cochera y escalera
		Vector2 mejorWallPt = Vector2.Zero;
		Vector2 mejorDirWall = Vector2.Right;
		Vector2 mejorDirIn = Vector2.Down;
		float mejorScore = -1e9f;

		int nPts = fp.Length;
		for (int i = 0; i < nPts; i++)
		{
			Vector2 a = fp[i];
			Vector2 b = fp[(i + 1) % nPts];
			float len = a.DistanceTo(b);
			if (len < 4.8f) continue;

			Vector2 dw = (b - a) / len;
			Vector2 n1 = new Vector2(-dw.Y, dw.X);
			Vector2 mid = (a + b) * 0.5f;
			Vector2 din = PuntoEnPoligono(mid + n1 * 0.65f, fp) ? n1 : -n1;

			bool tienePuertaEnArista = false;
			foreach (var acc in plan.Accesos)
			{
				if (acc.IndiceArista == i) { tienePuertaEnArista = true; break; }
			}

			float[] uCands = { 0.50f, 0.38f, 0.62f, 0.30f, 0.70f };
			foreach (float u in uCands)
			{
				Vector2 wp = a.Lerp(b, u);
				// Comprobar rectángulo de sala: ±1.75m a lo largo de la pared, 0.45m..3.55m hacia adentro
				bool cabe = true;
				float[] sLat = { -1.65f, 0.0f, 1.65f };
				float[] sDep = { 0.55f, 2.05f, 3.45f };
				foreach (float sl in sLat)
				{
					foreach (float sd in sDep)
					{
						Vector2 pTest = wp + dw * sl + din * sd;
						if (!PuntoEnPoligono(pTest, fp) || DistanciaMinimaAPerimetro(pTest, fp) < 0.36f)
						{
							cabe = false;
							break;
						}
					}
					if (!cabe) break;
				}
				if (!cabe) continue;

				Vector2 centroSala = wp + din * 1.95f;
				float minDistHueco = hueco.Existe ? centroSala.DistanceTo(hueco.Centro) : 8.0f;
				if (hueco.Existe && minDistHueco < 2.25f) continue;

				float minDistPuerta = 8.0f;
				foreach (var acc in plan.Accesos)
				{
					float dP = centroSala.DistanceTo(acc.PosicionXZ);
					if (dP < minDistPuerta) minDistPuerta = dP;
					if ((wp + din * 0.65f).DistanceTo(acc.PosicionXZ) < 1.85f) { cabe = false; break; }
					if ((wp + din * 3.05f).DistanceTo(acc.PosicionXZ) < 1.55f) { cabe = false; break; }
				}
				if (!cabe) continue;

				if (zonaCochera.HasValue)
				{
					float dC = DistanciaPuntoASegmento(centroSala, zonaCochera.Value.posPuerta, zonaCochera.Value.posPuerta + zonaCochera.Value.dirIn * zonaCochera.Value.fondo);
					if (dC < 2.4f) continue;
				}

				float score = len * 1.4f + minDistHueco * 2.2f + minDistPuerta * 1.6f + (tienePuertaEnArista ? -6.0f : 4.5f) - Mathf.Abs(u - 0.5f) * 3.0f;
				if (score > mejorScore)
				{
					mejorScore = score;
					mejorWallPt = wp;
					mejorDirWall = dw;
					mejorDirIn = din;
				}
			}
		}

		if (mejorScore < -1e8f) return;

		float yawHaciaSala = Mathf.Atan2(mejorDirIn.X, mejorDirIn.Y);
		float yawHaciaTv = Mathf.Atan2(-mejorDirIn.X, -mejorDirIn.Y);

		var salaRoot = new Node3D { Name = "SalaVipCasa70" };
		// Vive fuera de _cascaronEstatico para que el Smart TV 55", sofá y muebles NO desaparezcan si Casa #70 recibe daño estructural.
		AddChild(salaRoot);

		// Materiales limpios y cálidos para la sala de Casa #70 (cero sombras ni luces costosas)
		var matMaderaRack = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.15f, 0.10f), Roughness = 0.62f, Metallic = 0.05f };
		var matFrenteRack = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.12f, 0.14f), Roughness = 0.40f, Metallic = 0.25f };
		var matMarcoTv = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.055f, 0.065f), Roughness = 0.28f, Metallic = 0.35f };
		var matSoundbar = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.17f), Roughness = 0.45f, Metallic = 0.50f };
		var matLedRack = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.22f, 0.78f, 1.0f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.72f, 1.0f),
			EmissionEnergyMultiplier = 1.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		var matAlfombra = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.20f, 0.27f), Roughness = 0.96f };
		var matBordeAlfombra = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.56f, 0.38f), Roughness = 0.92f };
		var matLamparaBase = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.14f, 0.16f), Roughness = 0.38f, Metallic = 0.65f };
		var matLamparaPantalla = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.92f, 0.76f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.85f, 0.58f),
			EmissionEnergyMultiplier = 1.55f,
			Roughness = 0.85f
		};

		// 1. Mueble Rack moderno contra la pared + tira LED cálida/cyan + colisión física
		Vector2 rackXZ = mejorWallPt + mejorDirIn * 0.56f;
		var rackBody = new StaticBody3D
		{
			Name = "RackTvCasa70",
			Position = new Vector3(rackXZ.X, yPiso, rackXZ.Y),
			Rotation = new Vector3(0.0f, yawHaciaSala, 0.0f)
		};
		rackBody.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.27f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(2.16f, 0.54f, 0.46f) }
		});
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.16f, 0.50f, 0.46f) }, Position = new Vector3(0.0f, 0.27f, 0.0f), MaterialOverride = matMaderaRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.94f, 0.28f, 0.04f) }, Position = new Vector3(0.0f, 0.24f, 0.225f), MaterialOverride = matFrenteRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.88f, 0.025f, 0.025f) }, Position = new Vector3(0.0f, 0.04f, 0.235f), MaterialOverride = matLedRack, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Barra de sonido sobre el rack
		rackBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.96f, 0.075f, 0.085f) }, Position = new Vector3(0.0f, 0.56f, 0.10f), MaterialOverride = matSoundbar, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(rackBody);

		// 2. Smart TV de 55" (1.26m x 0.71m = ~57" reales) montado a altura de ojos sobre el rack
		Vector2 tvXZ = mejorWallPt + mejorDirIn * 0.42f;
		var tvMount = new Node3D
		{
			Name = "SmartTv55Casa70",
			Position = new Vector3(tvXZ.X, yPiso + 1.24f, tvXZ.Y),
			Rotation = new Vector3(0.0f, yawHaciaSala, 0.0f)
		};
		// Chasis fino 55" + soporte pared
		tvMount.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.26f, 0.14f) }, Position = new Vector3(0.0f, 0.0f, -0.09f), MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		tvMount.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.32f, 0.76f, 0.052f) }, Position = Vector3.Zero, MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		var tvLiveCasa70 = new TvPantallaLive
		{
			Name = "TvCasa70Live",
			Position = new Vector3(0.0f, 0.0f, 0.030f)
		};
		tvLiveCasa70.Inicializar(
			canalId: "casa70",
			nombreDisplay: "SMART TV 55\" CASA #70",
			tamPantalla: new Vector2(1.26f, 0.71f),
			esCasa70: true,
			permiteControlRemoto: true,
			rangoActivacion: 16.5f,
			corotoPadre: null,
			meshExistente: null,
			crearColliderControl: true);
		tvMount.AddChild(tvLiveCasa70);
		salaRoot.AddChild(tvMount);

		// 3. Alfombra de sala moderna centrada entre el TV y el sofá
		Vector2 alfXZ = mejorWallPt + mejorDirIn * 2.02f;
		var alfNodo = new Node3D
		{
			Name = "AlfombraSalaCasa70",
			Position = new Vector3(alfXZ.X, yPiso + 0.012f, alfXZ.Y),
			Rotation = new Vector3(0.0f, yawHaciaSala, 0.0f)
		};
		alfNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.15f, 0.014f, 2.25f) }, MaterialOverride = matBordeAlfombra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		alfNodo.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.96f, 0.018f, 2.06f) }, MaterialOverride = matAlfombra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(alfNodo);

		// 4. Mesita de centro + control remoto decorativo encima
		Vector2 mesaXZ = mejorWallPt + mejorDirIn * 1.92f;
		var mesaNode = new StaticBody3D
		{
			Name = "MesitaCentroCasa70",
			Position = new Vector3(mesaXZ.X, yPiso + 0.015f, mesaXZ.Y),
			Rotation = new Vector3(0.0f, yawHaciaSala, 0.0f)
		};
		var visMesa = BibliotecaInteriores.InstanciarNormalizado("res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(1.02f, 0.44f, 0.60f));
		if (visMesa != null) mesaNode.AddChild(visMesa);
		mesaNode.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.22f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(1.02f, 0.44f, 0.60f) } });
		// Mini control remoto sobre la mesa
		mesaNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.055f, 0.018f, 0.18f) }, Position = new Vector3(0.18f, 0.45f, 0.04f), RotationDegrees = new Vector3(0.0f, 18.0f, 0.0f), MaterialOverride = matMarcoTv, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		salaRoot.AddChild(mesaNode);

		// 5. Sofá de 3 puestos mirando directo al Smart TV 55" (+Z del GLB es el frente del asiento!) con 3 plazas sentables
		Vector2 sofaXZ = mejorWallPt + mejorDirIn * 3.02f;
		var sofaAsiento = new AsientoInteractivo
		{
			Position = new Vector3(sofaXZ.X, yPiso + 0.015f, sofaXZ.Y),
			Rotation = new Vector3(0.0f, yawHaciaTv, 0.0f)
		};
		var visSofa = BibliotecaInteriores.InstanciarNormalizado("res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.08f, 0.90f, 0.88f));
		if (visSofa != null) sofaAsiento.AddChild(visSofa);
		// En sit_idle la cadera queda ~0.32m atrás del origen del avatar; poniendo el ancla en Z=+0.32m local del sofá (+Z = frente),
		// la cadera cae justo al centro del cojín y los pies apoyan limpiamente sobre la alfombra.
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

		// 6. Sillón individual a un costado del sofá (si cabe limpio dentro de la pared)
		Vector2 sillonXZ = mejorWallPt + mejorDirIn * 2.28f + mejorDirWall * 1.56f;
		if (!PuntoEnPoligono(sillonXZ, fp) || DistanciaMinimaAPerimetro(sillonXZ, fp) < 0.72f)
		{
			sillonXZ = mejorWallPt + mejorDirIn * 2.28f - mejorDirWall * 1.56f;
		}
		if (PuntoEnPoligono(sillonXZ, fp) && DistanciaMinimaAPerimetro(sillonXZ, fp) >= 0.68f &&
			(!hueco.Existe || sillonXZ.DistanceTo(hueco.Centro) > 1.75f))
		{
			Vector2 dirSillonATv = (tvXZ - sillonXZ).Normalized();
			float yawSillon = Mathf.Atan2(dirSillonATv.X, dirSillonATv.Y);
			var sillonAsiento = new AsientoInteractivo
			{
				Position = new Vector3(sillonXZ.X, yPiso + 0.015f, sillonXZ.Y),
				Rotation = new Vector3(0.0f, yawSillon, 0.0f)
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
			ocupadosPorPiso.Add((sillonXZ, 0.95f));
		}

		// 7. Lámpara de pie cálida junto al mueble del TV (0 OmniLights -> 0 costo GPU)
		Vector2 lampXZ = mejorWallPt + mejorDirIn * 0.64f - mejorDirWall * 1.42f;
		if (PuntoEnPoligono(lampXZ, fp) && DistanciaMinimaAPerimetro(lampXZ, fp) >= 0.42f)
		{
			var lampNode = new Node3D { Name = "LamparaSalaCasa70", Position = new Vector3(lampXZ.X, yPiso, lampXZ.Y) };
			lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.18f, Height = 0.04f, RadialSegments = 10 }, Position = new Vector3(0.0f, 0.02f, 0.0f), MaterialOverride = matLamparaBase, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.026f, Height = 1.48f, RadialSegments = 8 }, Position = new Vector3(0.0f, 0.76f, 0.0f), MaterialOverride = matLamparaBase, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			lampNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.24f, Height = 0.34f, RadialSegments = 12 }, Position = new Vector3(0.0f, 1.56f, 0.0f), MaterialOverride = matLamparaPantalla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			salaRoot.AddChild(lampNode);
		}

		// Reservar todo el rectángulo de la sala VIP para que los corotos aleatorios no se encimen
		ocupadosPorPiso.Add((rackXZ, 1.45f));
		ocupadosPorPiso.Add((mesaXZ, 1.15f));
		ocupadosPorPiso.Add((sofaXZ, 1.55f));
		ocupadosPorPiso.Add((mejorWallPt + mejorDirIn * 1.95f + mejorDirWall * 1.0f, 1.15f));
		ocupadosPorPiso.Add((mejorWallPt + mejorDirIn * 1.95f - mejorDirWall * 1.0f, 1.15f));

		TelemetriaLive.Info("CASA70", $"Sala VIP Casa #70 construida con Smart TV 55\" en ({tvXZ.X:F1}, {tvXZ.Y:F1}) y sofá 3p en ({sofaXZ.X:F1}, {sofaXZ.Y:F1}).");
	}

	public static bool EsTorreMisionInicial(Mundo.EdificioRegistro reg)
	{
		return reg != null && reg.Id == 25 && reg.Alto >= 35.0f;
	}

	/// <summary>
	/// Decora ricamente la Planta Baja de la Torre Central (id=25, 16 pisos, 49.9m) para que no se vea desértica:
	/// columnas estructurales, mostrador de recepción con pantallas táctiles, alfombras, macetas, 6 luminarias
	/// y mobiliario interactivo (CorotoReactivo dormidos -> 0 overhead hasta recibir impacto).
	/// </summary>
	private void ConstruirLobbyTorreMision(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		InterioresManager.PlanAccesosEdificio plan,
		HuecoVertical hueco,
		float yPiso,
		List<(Vector2 pos, float radio)> ocupadosPorPiso)
	{
		if (fp == null || fp.Length < 3) return;
		var lobbyRoot = new Node3D { Name = "LobbyTorreCentral_Mision01" };
		AddChild(lobbyRoot);

		var matColumna = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.70f, 0.73f), Roughness = 0.72f };
		var matMostrador = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.19f, 0.26f), Roughness = 0.42f, Metallic = 0.25f };
		var matTope = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.86f, 0.88f), Roughness = 0.28f, Metallic = 0.12f };
		var matPantalla = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.16f, 0.76f, 0.96f),
			EmissionEnabled = true,
			Emission = new Color(0.14f, 0.70f, 0.98f),
			EmissionEnergyMultiplier = 1.6f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		var matAlfombra = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.20f, 0.28f), Roughness = 0.95f };
		var matMaceta = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.34f, 0.26f), Roughness = 0.85f };
		var matPlanta = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.48f, 0.22f), Roughness = 0.80f };

		bool PuntoSeguroLobby(Vector2 p, float margenPerim = 0.85f)
		{
			if (!PuntoEnPoligono(p, fp) || DistanciaMinimaAPerimetro(p, fp) < margenPerim) return false;
			if (hueco.Existe && p.DistanceTo(hueco.Centro) < 2.2f) return false;
			foreach (var acc in plan.Accesos)
			{
				if (p.DistanceTo(acc.PosicionXZ) < 2.4f) return false;
			}
			return true;
		}

		Vector2 c = reg.CentroXZ;
		float spanX = reg.MaxX - reg.MinX;
		float spanZ = reg.MaxZ - reg.MinZ;

		// 1. Luminarias fluorescentes en techo (sin OmniLight extra -> 0 costo GPU)
		for (int ix = -1; ix <= 1; ix++)
		{
			for (int iz = -1; iz <= 1; iz += 2)
			{
				Vector2 lp = c + new Vector2(ix * spanX * 0.22f, iz * spanZ * 0.20f);
				if (!PuntoEnPoligono(lp, fp)) continue;
				lobbyRoot.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(1.8f, 0.06f, 0.42f) },
					Position = new Vector3(lp.X, yPiso + AltoPiso - 0.14f, lp.Y),
					MaterialOverride = BibliotecaInteriores.MatLuzTechoOn,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
				});
			}
		}

		// 2. Alfombra central + Mostrador de Recepción + Letrero "TORRE CENTRAL · OPERACIONES"
		if (PuntoSeguroLobby(c, 1.4f))
		{
			lobbyRoot.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(Mathf.Clamp(spanX * 0.40f, 4.5f, 9.5f), 0.025f, Mathf.Clamp(spanZ * 0.40f, 4.5f, 9.5f)) },
				Position = new Vector3(c.X, yPiso + 0.015f, c.Y),
				MaterialOverride = matAlfombra,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});

			Vector2 posRec = c + new Vector2(0.0f, -1.8f);
			if (!PuntoSeguroLobby(posRec, 1.1f)) posRec = c;
			var recBody = new StaticBody3D { Name = "RecepcionTorre", Position = new Vector3(posRec.X, yPiso, posRec.Y) };
			recBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.2f, 1.05f, 0.92f) }, Position = new Vector3(0, 0.525f, 0), MaterialOverride = matMostrador, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			recBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.36f, 0.08f, 1.08f) }, Position = new Vector3(0, 1.09f, 0), MaterialOverride = matTope, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			recBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.58f, 0.36f, 0.04f) }, Position = new Vector3(-0.9f, 1.32f, 0.12f), MaterialOverride = matPantalla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			recBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.58f, 0.36f, 0.04f) }, Position = new Vector3(0.9f, 1.32f, 0.12f), MaterialOverride = matPantalla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			recBody.AddChild(new CollisionShape3D { Position = new Vector3(0, 0.55f, 0), Shape = new BoxShape3D { Size = new Vector3(4.25f, 1.10f, 0.96f) } });
			lobbyRoot.AddChild(recBody);
			lobbyRoot.AddChild(new Label3D
			{
				Text = "TORRE CENTRAL · OPERACIONES",
				FontSize = 30,
				OutlineSize = 6,
				Modulate = new Color(0.42f, 0.92f, 1.0f),
				Position = new Vector3(posRec.X, yPiso + 2.35f, posRec.Y),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled
			});
			ocupadosPorPiso.Add((posRec, 2.6f));
		}

		// 3. Columnas estructurales + macetas decorativas (mallas estáticas ligeras)
		Vector2[] colOffsets =
		{
			new Vector2(-spanX * 0.25f, -spanZ * 0.22f),
			new Vector2( spanX * 0.25f, -spanZ * 0.22f),
			new Vector2(-spanX * 0.25f,  spanZ * 0.22f),
			new Vector2( spanX * 0.25f,  spanZ * 0.22f),
		};
		for (int i = 0; i < colOffsets.Length; i++)
		{
			Vector2 cp = c + colOffsets[i];
			if (!PuntoSeguroLobby(cp, 1.0f)) continue;
			var colBody = new StaticBody3D { Position = new Vector3(cp.X, yPiso, cp.Y) };
			colBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.58f, AltoPiso, 0.58f) }, Position = new Vector3(0, AltoPiso * 0.5f, 0), MaterialOverride = matColumna, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			colBody.AddChild(new CollisionShape3D { Position = new Vector3(0, AltoPiso * 0.5f, 0), Shape = new BoxShape3D { Size = new Vector3(0.58f, AltoPiso, 0.58f) } });
			lobbyRoot.AddChild(colBody);
			ocupadosPorPiso.Add((cp, 1.0f));

			Vector2 mp = cp + new Vector2(cp.X < c.X ? 0.95f : -0.95f, 0.0f);
			if (PuntoSeguroLobby(mp, 0.7f))
			{
				lobbyRoot.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.20f, Height = 0.48f, RadialSegments = 8 }, Position = new Vector3(mp.X, yPiso + 0.24f, mp.Y), MaterialOverride = matMaceta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				lobbyRoot.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.42f, Height = 0.85f, RadialSegments = 8, Rings = 5 }, Position = new Vector3(mp.X, yPiso + 0.85f, mp.Y), MaterialOverride = matPlanta, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}
		}

		// 4. Mobiliario interactivo (CorotoReactivo dormidos hasta impacto) — presupuesto acotado
		var itemsLobby = new (TipoCoroto tipo, string nombre, string ruta, Vector3 tam, float masa, float hp, Vector2 off, float yaw)[]
		{
			(TipoCoroto.MuebleMadera, "SOFÁ DE ESPERA", "res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.05f, 0.88f, 0.86f), 28f, 45f, new Vector2(-4.8f, 2.2f), 1.57f),
			(TipoCoroto.MuebleMadera, "SOFÁ DE ESPERA", "res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.05f, 0.88f, 0.86f), 28f, 45f, new Vector2(4.8f, 2.2f), -1.57f),
			(TipoCoroto.MuebleMadera, "MESITA DE CENTRO", "res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(1.05f, 0.46f, 0.62f), 14f, 30f, new Vector2(-3.1f, 2.2f), 0.0f),
			(TipoCoroto.MuebleMadera, "MESITA DE CENTRO", "res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(1.05f, 0.46f, 0.62f), 14f, 30f, new Vector2(3.1f, 2.2f), 0.0f),
			(TipoCoroto.MuebleMadera, "ESCRITORIO DE OFICINA", "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(1.42f, 0.78f, 0.72f), 26f, 42f, new Vector2(-6.2f, -2.8f), 0.0f),
			(TipoCoroto.MuebleMadera, "SILLA DE OFICINA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(0.50f, 0.88f, 0.50f), 8f, 22f, new Vector2(-6.2f, -1.7f), 3.14f),
			(TipoCoroto.MuebleMadera, "ESCRITORIO DE OFICINA", "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(1.42f, 0.78f, 0.72f), 26f, 42f, new Vector2(6.2f, -2.8f), 0.0f),
			(TipoCoroto.MuebleMadera, "SILLA DE OFICINA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(0.50f, 0.88f, 0.50f), 8f, 22f, new Vector2(6.2f, -1.7f), 3.14f),
			(TipoCoroto.CajaComercial, "ESTANTE DE ARCHIVO", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(1.30f, 1.88f, 0.54f), 32f, 52f, new Vector2(-8.0f, -0.2f), 1.57f),
			(TipoCoroto.CajaComercial, "ESTANTE DE ARCHIVO", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(1.30f, 1.88f, 0.54f), 32f, 52f, new Vector2(8.0f, -0.2f), -1.57f),
			(TipoCoroto.CajaComercial, "CAJA TÁCTICA", "res://modelos/interiores/corotos/caja_reactiva_grande.glb", new Vector3(0.95f, 0.80f, 0.95f), 24f, 48f, new Vector2(-4.4f, -4.2f), 0.35f),
			(TipoCoroto.CajaComercial, "CAJA TÁCTICA", "res://modelos/interiores/corotos/caja_reactiva_grande.glb", new Vector3(0.95f, 0.80f, 0.95f), 24f, 48f, new Vector2(4.4f, -4.2f), -0.28f),
			(TipoCoroto.MuebleMadera, "SILLÓN EJECUTIVO", "res://modelos/interiores/corotos/sillon_individual.glb", new Vector3(0.90f, 0.88f, 0.86f), 16f, 32f, new Vector2(-2.6f, -4.0f), 0.45f),
			(TipoCoroto.MuebleMadera, "SILLÓN EJECUTIVO", "res://modelos/interiores/corotos/sillon_individual.glb", new Vector3(0.90f, 0.88f, 0.86f), 16f, 32f, new Vector2(2.6f, -4.0f), -0.45f),
			(TipoCoroto.Televisor, "MONITOR TÁCTICO", "res://modelos/interiores/corotos/televisor_pantalla_plana.glb", new Vector3(1.18f, 0.72f, 0.20f), 10f, 24f, new Vector2(-6.2f, -2.85f), 0.0f),
			(TipoCoroto.Televisor, "MONITOR TÁCTICO", "res://modelos/interiores/corotos/televisor_pantalla_plana.glb", new Vector3(1.18f, 0.72f, 0.20f), 10f, 24f, new Vector2(6.2f, -2.85f), 0.0f),
		};

		int maxItems = _esMovil ? 10 : itemsLobby.Length;
		int puestos = 0;
		for (int i = 0; i < itemsLobby.Length && puestos < maxItems; i++)
		{
			var it = itemsLobby[i];
			Vector2 p = c + it.off;
			if (!PuntoSeguroLobby(p, 0.82f)) continue;
			float yBase = it.tipo == TipoCoroto.Televisor ? yPiso + 0.82f : yPiso + 0.02f;
			var cor = new CorotoReactivo();
			_contenedorCorotos.AddChild(cor);
			cor.Inicializar(reg.Id, 0, it.tipo, it.nombre, it.ruta, new Vector3(p.X, yBase, p.Y), it.yaw, it.tam, it.masa, it.hp, _gestor, 4);
			_corotos.Add(cor);
			ocupadosPorPiso.Add((p, 1.05f));
			puestos++;
		}
		TelemetriaLive.Info("TORRE25", $"Lobby Torre Central enriquecido ({puestos} muebles interactivos + recepción + columnas).");
	}

	private (Vector2 a, Vector2 b)? IntentarCrearTabiqueConPuerta(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		int piso,
		float yPiso,
		HuecoVertical hueco,
		InterioresManager.PlanAccesosEdificio plan,
		InterioresManager.EstadoEdificioPersistente estado,
		ref int idxPuertaInt,
		out Vector2? posPuertaInt)
	{
		posPuertaInt = null;
		float wX = reg.MaxX - reg.MinX;
		float wZ = reg.MaxZ - reg.MinZ;
		bool dividirEnX = wX >= wZ;
		float span = (dividirEnX ? wZ : wX) * 0.58f;
		if (span < 4.2f) return null;

		float mitad = span * 0.5f;
		float anchoPuerta = 1.02f;
		float altoPuerta = Mathf.Min(2.14f, AltoPiso - 0.36f);
		float largoAla = mitad - anchoPuerta * 0.5f;
		if (largoAla < 0.75f) return null;

		Vector2 c = reg.CentroXZ;
		if (!PuntoEnPoligono(c, fp) || DistanciaMinimaAPerimetro(c, fp) < 1.1f) return null;

		bool huecoEjeX = hueco.Existe && ((hueco.MaxX - hueco.MinX) >= (hueco.MaxZ - hueco.MinZ));
		float huecoPadX = huecoEjeX ? 2.15f : 0.95f;
		float huecoPadZ = huecoEjeX ? 0.95f : 2.15f;
		bool TocaHuecoOAcceso(Vector2 p)
		{
			if (hueco.Existe &&
				p.X > hueco.MinX - huecoPadX && p.X < hueco.MaxX + huecoPadX &&
				p.Y > hueco.MinZ - huecoPadZ && p.Y < hueco.MaxZ + huecoPadZ)
			{
				return true;
			}
			foreach (var acc in plan.Accesos)
			{
				if (p.DistanceTo(acc.PosicionXZ) < 1.75f) return true;
			}
			return false;
		}
		if (TocaHuecoOAcceso(c)) return null;

		Vector2 dirEje = dividirEnX ? new Vector2(0.0f, 1.0f) : new Vector2(1.0f, 0.0f);
		var bodyTab = new StaticBody3D { Name = $"Tabique_P{piso}" };
		bodyTab.SetMeta("interior_building_id", reg.Id);
		bool pusoAlgunaAla = false;
		float minOffSeg = -anchoPuerta * 0.5f;
		float maxOffSeg = anchoPuerta * 0.5f;

		for (int lado = -1; lado <= 1; lado += 2)
		{
			// Avanzar con paso fino (0.05m) hasta empotrar limpiamente contra la cara interior (0.22m desde borde exterior -> 0 huecos!)
			float uStart = anchoPuerta * 0.5f;
			float uEnd = uStart + largoAla;
			float uMaxValido = uStart;
			for (float u = uStart + 0.05f; u <= uEnd + 0.01f; u += 0.05f)
			{
				float uTest = Mathf.Min(u, uEnd);
				Vector2 pTest = c + dirEje * (lado * uTest);
				if (!PuntoEnPoligono(pTest, fp) || DistanciaMinimaAPerimetro(pTest, fp) < 0.22f) break;
				if (TocaHuecoOAcceso(pTest)) break;
				uMaxValido = uTest;
			}
			float largoReal = uMaxValido - uStart;
			if (largoReal < 0.65f) continue;

			Vector2 segA = c + dirEje * (lado * uStart);
			Vector2 segB = c + dirEje * (lado * uMaxValido);
			// Doble verificación continua segmento-vs-AABB contra el hueco de escalera/ascensor y aristas del perímetro
			if (hueco.Existe && SegmentoIntersectaAabb2D(segA, segB,
				hueco.MinX - huecoPadX, hueco.MaxX + huecoPadX,
				hueco.MinZ - huecoPadZ, hueco.MaxZ + huecoPadZ))
			{
				continue;
			}
			if (SegmentoIntersectaPoligono(segA, segB, fp)) continue;

			float off = lado * (uStart + largoReal * 0.5f);
			Vector2 pt = c + dirEje * off;
			float hTab = Mathf.Max(2.2f, AltoPiso - 0.14f);
			Vector3 tam = dividirEnX
				? new Vector3(0.16f, hTab, largoReal)
				: new Vector3(largoReal, hTab, 0.16f);
			AgregarCajaEstatica(bodyTab, new Vector3(pt.X, yPiso + hTab * 0.5f, pt.Y), tam, BibliotecaInteriores.MatTechoInterior);
			pusoAlgunaAla = true;
			if (lado < 0) minOffSeg = -uMaxValido;
			else maxOffSeg = uMaxValido;
		}

		if (!pusoAlgunaAla) { bodyTab.QueueFree(); return null; }

		// Dintel encima de la puerta interior (sellado al ras del cielo raso!)
		float hDintel = (AltoPiso - 0.14f) - altoPuerta;
		if (hDintel > 0.06f)
		{
			Vector3 tamD = dividirEnX
				? new Vector3(0.16f, hDintel, anchoPuerta)
				: new Vector3(anchoPuerta, hDintel, 0.16f);
			AgregarCajaEstatica(bodyTab, new Vector3(c.X, yPiso + altoPuerta + hDintel * 0.5f, c.Y), tamD, BibliotecaInteriores.MatTechoInterior);
		}
		_cascaronEstatico.AddChild(bodyTab);

		// Puerta interior de madera abatible
		int idxP = idxPuertaInt++;
		bool arrancada = estado != null && estado.PuertasArrancadas.Contains(idxP);
		bool abiertaIni = estado != null && estado.PuertasAbiertas.Contains(idxP);
		if (!arrancada)
		{
			Basis bP = dividirEnX ? Basis.FromEuler(new Vector3(0.0f, Mathf.Pi * 0.5f, 0.0f)) : Basis.Identity;
			var puerta = new PuertaInteractiva();
			_contenedorPuertas.AddChild(puerta);
			puerta.Inicializar(reg.Id, idxP, TipoPuertaInteractiva.PuertaInteriorMadera, new Vector3(c.X, yPiso, c.Y), bP, anchoPuerta, altoPuerta, abiertaIni, _manager);
			_puertas.Add(puerta);
		}

		posPuertaInt = c;
		return (c + dirEje * minOffSeg, c + dirEje * maxOffSeg);
	}

	private readonly struct CorotoSpec
	{
		public readonly TipoCoroto Tipo;
		public readonly string Nombre;
		public readonly string RutaGlb;
		public readonly Vector3 Tam;
		public readonly float Masa;
		public readonly float Hp;
		public readonly int SubTipoLiviano;

		public CorotoSpec(TipoCoroto tipo, string nombre, string ruta, Vector3 tam, float masa, float hp, int subTipoLiviano = -1)
		{
			Tipo = tipo; Nombre = nombre; RutaGlb = ruta; Tam = tam; Masa = masa; Hp = hp; SubTipoLiviano = subTipoLiviano;
		}
	}

	private static CorotoSpec[] ObtenerCatalogoPlantaBajaResidencial() => new[]
	{
		new CorotoSpec(TipoCoroto.BombonaGas, "BOMBONA DE GAS (¡EXPLOSIVA!)", "", new Vector3(0.36f, 0.64f, 0.36f), 18.0f, 18.0f),
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "BOTELLA DE VIDRIO", "", new Vector3(0.10f, 0.28f, 0.10f), 0.7f, 6.0f, 1),
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "LADRILLO DE OBRA", "", new Vector3(0.24f, 0.10f, 0.12f), 1.8f, 16.0f, 0),
		new CorotoSpec(TipoCoroto.SofaYCama, "SOFÁ DE SALA", "res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(1.88f, 0.88f, 0.84f), 28.0f, 45.0f),
		new CorotoSpec(TipoCoroto.Televisor, "TELEVISOR CRT", "res://modelos/interiores/corotos/televisor_viejo_crt.glb", new Vector3(0.72f, 0.54f, 0.52f), 14.0f, 18.0f),
		new CorotoSpec(TipoCoroto.Electrodomestico, "NEVERA", "res://modelos/interiores/corotos/nevera_cocina.glb", new Vector3(0.76f, 1.76f, 0.68f), 48.0f, 65.0f),
		new CorotoSpec(TipoCoroto.Cocina, "COCINA A GAS", "res://modelos/interiores/corotos/cocina_4hornillas.glb", new Vector3(0.76f, 0.88f, 0.72f), 32.0f, 32.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "SILLA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(0.46f, 0.90f, 0.46f), 5.0f, 20.0f),
		new CorotoSpec(TipoCoroto.Botiquin, "BOTIQUÍN 1ROS AUXILIOS", "", new Vector3(0.28f, 0.15f, 0.22f), 1.1f, 12.0f, 4),
		new CorotoSpec(TipoCoroto.MuebleMadera, "MESA DE COMEDOR", "res://modelos/interiores/corotos/mesa_comedor.glb", new Vector3(1.45f, 0.76f, 0.86f), 18.0f, 35.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "MESITA DE CENTRO", "res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(0.95f, 0.44f, 0.58f), 10.0f, 25.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "FREGADERO", "res://modelos/interiores/corotos/fregadero_meson.glb", new Vector3(0.84f, 0.90f, 0.66f), 26.0f, 45.0f),
	};

	private static CorotoSpec[] ObtenerCatalogoComercial() => new[]
	{
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "BOTELLA DE VIDRIO", "", new Vector3(0.10f, 0.28f, 0.10f), 0.7f, 6.0f, 1),
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "LATA METÁLICA", "", new Vector3(0.10f, 0.16f, 0.10f), 0.4f, 6.0f, 2),
		new CorotoSpec(TipoCoroto.Electrodomestico, "CAJA REGISTRADORA", "res://modelos/interiores/corotos/caja_registradora.glb", new Vector3(0.58f, 0.46f, 0.56f), 9.0f, 22.0f),
		new CorotoSpec(TipoCoroto.CajaComercial, "CAJA DE MERCANCÍA", "res://modelos/interiores/corotos/caja_reactiva_grande.glb", new Vector3(0.85f, 0.56f, 0.80f), 8.0f, 16.0f),
		new CorotoSpec(TipoCoroto.BombonaGas, "BOMBONA DE GAS (¡EXPLOSIVA!)", "", new Vector3(0.38f, 0.66f, 0.38f), 18.0f, 18.0f),
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "LLAVE INGLESA", "", new Vector3(0.12f, 0.05f, 0.32f), 1.4f, 18.0f, 3),
		new CorotoSpec(TipoCoroto.MuebleMadera, "ESTANTE DE MERCANCÍA", "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(1.35f, 1.68f, 0.72f), 30.0f, 42.0f),
		new CorotoSpec(TipoCoroto.Electrodomestico, "NEVERA COMERCIAL", "res://modelos/interiores/corotos/nevera_cocina.glb", new Vector3(0.80f, 1.82f, 0.72f), 52.0f, 65.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "SILLA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(0.46f, 0.90f, 0.46f), 5.0f, 18.0f),
		new CorotoSpec(TipoCoroto.Botiquin, "BOTIQUÍN 1ROS AUXILIOS", "", new Vector3(0.28f, 0.15f, 0.22f), 1.1f, 12.0f, 4),
		new CorotoSpec(TipoCoroto.Televisor, "TV PANTALLA PLANA", "res://modelos/interiores/corotos/televisor_pantalla_plana.glb", new Vector3(1.05f, 0.65f, 0.18f), 11.0f, 15.0f),
	};

	private static CorotoSpec[] ObtenerCatalogoPisoSuperior() => new[]
	{
		new CorotoSpec(TipoCoroto.Botiquin, "BOTIQUÍN 1ROS AUXILIOS", "", new Vector3(0.28f, 0.15f, 0.22f), 1.1f, 12.0f, 4),
		new CorotoSpec(TipoCoroto.ObjetoLiviano, "LADRILLO DE OBRA", "", new Vector3(0.24f, 0.10f, 0.12f), 1.8f, 16.0f, 0),
		new CorotoSpec(TipoCoroto.SofaYCama, "CAMA MATRIMONIAL", "res://modelos/interiores/corotos/cama_matrimonial.glb", new Vector3(1.68f, 0.62f, 1.98f), 34.0f, 50.0f),
		new CorotoSpec(TipoCoroto.Televisor, "TV PANTALLA PLANA", "res://modelos/interiores/corotos/televisor_pantalla_plana.glb", new Vector3(1.02f, 0.64f, 0.18f), 10.0f, 15.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "SILLA", "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(0.46f, 0.90f, 0.46f), 5.0f, 18.0f),
		new CorotoSpec(TipoCoroto.BombonaGas, "BOMBONA DE GAS (¡EXPLOSIVA!)", "", new Vector3(0.36f, 0.64f, 0.36f), 18.0f, 18.0f),
		new CorotoSpec(TipoCoroto.Electrodomestico, "MICROONDAS", "res://modelos/interiores/corotos/microondas.glb", new Vector3(0.54f, 0.34f, 0.42f), 9.0f, 18.0f),
		new CorotoSpec(TipoCoroto.MuebleMadera, "ESCRITORIO", "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(1.26f, 0.76f, 0.72f), 16.0f, 32.0f),
	};

	private static bool BuscarSpotInteriorLibre(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		float tamX,
		float tamZ,
		float radio,
		HuecoVertical hueco,
		(Vector2 a, Vector2 b)? segTabique,
		List<(Vector2 pos, float r)> ocupados,
		Random rng,
		out Vector2 spot,
		out float yaw)
	{
		// Margen real: pared exterior entra 0.24m hacia adentro + holgura de seguridad 0.18m = 0.42m libre en las 4 esquinas
		float margenPared = 0.42f;
		float margenCentro = radio + margenPared;
		float minX = reg.MinX + margenCentro;
		float maxX = reg.MaxX - margenCentro;
		float minZ = reg.MinZ + margenCentro;
		float maxZ = reg.MaxZ - margenCentro;

		if (maxX > minX && maxZ > minZ)
		{
			for (int intento = 0; intento < 26; intento++)
			{
				float x = minX + (float)rng.NextDouble() * (maxX - minX);
				float z = minZ + (float)rng.NextDouble() * (maxZ - minZ);
				Vector2 p = new Vector2(x, z);
				int rot90 = rng.Next(0, 4);
				float candYaw = rot90 * (Mathf.Pi * 0.5f);
				float hx = ((rot90 % 2 == 0) ? tamX : tamZ) * 0.5f;
				float hz = ((rot90 % 2 == 0) ? tamZ : tamX) * 0.5f;

				// 1. Verificar centro y las 4 esquinas del mueble estrictamente dentro de las paredes interiores (0 incrustaciones!)
				if (!RectanguloDentroDePoligono(p, hx + margenPared, hz + margenPared, fp)) continue;
				if (DistanciaMinimaAPerimetro(p, fp) < Mathf.Max(hx, hz) + margenPared) continue;
				bool esquinasLimpias = true;
				for (int sx = -1; sx <= 1; sx += 2)
				{
					for (int sz = -1; sz <= 1; sz += 2)
					{
						Vector2 esq = new Vector2(p.X + sx * hx, p.Y + sz * hz);
						if (DistanciaMinimaAPerimetro(esq, fp) < margenPared) { esquinasLimpias = false; break; }
					}
					if (!esquinasLimpias) break;
				}
				if (!esquinasLimpias) continue;

				// 2. Excluir caja completa del hueco de escalera / ascensor (+1.75m en eje de acceso/salida y +0.75m lateral)
				if (hueco.Existe)
				{
					bool huecoEjeX = (hueco.MaxX - hueco.MinX) >= (hueco.MaxZ - hueco.MinZ);
					float padX = huecoEjeX ? 1.75f : 0.75f;
					float padZ = huecoEjeX ? 0.75f : 1.75f;
					if (p.X + hx > hueco.MinX - padX && p.X - hx < hueco.MaxX + padX &&
						p.Y + hz > hueco.MinZ - padZ && p.Y - hz < hueco.MaxZ + padZ)
						continue;
				}

				// 3. Excluir el segmento del tabique interior para que ningún mueble se incruste en la pared divisoria
				if (segTabique.HasValue)
				{
					float dTab = DistanciaPuntoASegmento(p, segTabique.Value.a, segTabique.Value.b);
					if (dTab < radio + 0.28f) continue;
				}

				// 4. Excluir puertas y otros corotos ya colocados
				bool libre = true;
				foreach (var oc in ocupados)
				{
					float minD = oc.r + radio;
					if (p.DistanceSquaredTo(oc.pos) < minD * minD) { libre = false; break; }
				}
				if (!libre) continue;

				spot = p;
				yaw = candYaw;
				return true;
			}
		}

		spot = Vector2.Zero;
		yaw = 0.0f;
		return false;
	}

	private static float DistanciaPuntoASegmento(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 ab = b - a;
		float lenSq = ab.LengthSquared();
		if (lenSq < 1e-6f) return p.DistanceTo(a);
		float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
		return p.DistanceTo(a + ab * t);
	}

	/// <summary>
	/// Al recibir un impacto/explosión sobre las paredes estructurales del interior, desmontamos solo el cascarón
	/// estático y los vidrios restantes para que EdificioDestructible tome el relevo manteniendo TODOS los corotos,
	/// puertas y escaleras reaccionando a los escombros y colapsos!
	/// </summary>
	public void PromoverADestructible(Vector3 puntoImpacto, GestorDestruccion gestor, bool esExplosion = false)
	{
		if (PromovidoADestructible) return;
		PromovidoADestructible = true;

		if (_cascaronEstatico != null && IsInstanceValid(_cascaronEstatico))
		{
			_cascaronEstatico.QueueFree();
			_cascaronEstatico = null;
		}

		// Romper todos los vidrios restantes cerca del impacto o liberarlos
		for (int i = _vidrios.Count - 1; i >= 0; i--)
		{
			var v = _vidrios[i];
			if (v != null && IsInstanceValid(v) && !v.Roto)
			{
				if (v.GlobalPosition.DistanceSquaredTo(puntoImpacto) < 8.5f * 8.5f)
					v.Romper(puntoImpacto, (v.GlobalPosition - puntoImpacto).Normalized(), gestor);
				else
					v.QueueFree();
			}
		}
		_vidrios.Clear();

		// Conservar puertas exteriores intactas en los vanos que EdificioDestructible recorta;
		// arrancar de bisagras cualquier puerta (incluidas las de azotea) si una explosión impacta cerca del vano.
		for (int i = _puertas.Count - 1; i >= 0; i--)
		{
			var p = _puertas[i];
			if (p == null || !IsInstanceValid(p)) { _puertas.RemoveAt(i); continue; }
			if (!p.Arrancada && esExplosion && p.CentroVanoWorld.DistanceSquaredTo(puntoImpacto) <= 6.2f * 6.2f)
			{
				Vector3 dP = p.CentroVanoWorld - puntoImpacto;
				Vector3 dirP = dP.LengthSquared() > 0.01f ? dP.Normalized() : Vector3.Up;
				p.ArrancarDeBisagras((dirP + Vector3.Up * 0.35f).Normalized() * 9.0f, gestor);
				_puertas.RemoveAt(i);
			}
		}
	}

	public void DespertarPorColapsoPiso(int pisoBase, GestorDestruccion gestor)
	{
		var g = gestor ?? _gestor;

		// 1. Derrumbar con gravedad TODAS las escaleras, barandas, foso de ascensor y caseta de azotea afectadas (>= pisoBase)
		for (int i = _piezasVerticales.Count - 1; i >= 0; i--)
		{
			var pz = _piezasVerticales[i];
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida)
			{
				_piezasVerticales.RemoveAt(i);
				continue;
			}
			if (pz.Piso < pisoBase) continue;

			Vector3 empuje = new Vector3((float)GD.RandRange(-3.2, 3.2), -2.4f, (float)GD.RandRange(-3.2, 3.2));
			pz.DesprenderPorColapso(g, empuje);
			_piezasVerticales.RemoveAt(i);
		}

		// 2. Ascensor: si colapsa desde PB o desde el piso donde está la cabina, derrumbar la cabina por completo
		if (_ascensor != null && IsInstanceValid(_ascensor))
		{
			if (pisoBase == 0 || pisoBase <= _ascensor.PisoActual)
			{
				_ascensor.ColapsarCabina(g);
				_ascensor = null;
			}
			else
			{
				_ascensor.AveriarPorColapso();
			}
		}

		// 3. Despertar TODOS los corotos (muebles, neveras, TV, bombonas) afectados para que caigan con gravedad
		foreach (var c in _corotos)
		{
			if (c == null || !IsInstanceValid(c) || c.Destruido) continue;
			if (c.Piso < pisoBase) continue;
			Vector3 imp = new Vector3((float)GD.RandRange(-4.0, 4.0), -2.5f, (float)GD.RandRange(-4.0, 4.0));
			c.DespertarYEmpujar(imp * c.Mass * 0.35f, Vector3.Zero, g);
		}

		// 4. Arrancar puertas restantes (incluyendo la puerta metálica de la caseta de azotea al caer la planta/edificio!)
		for (int i = _puertas.Count - 1; i >= 0; i--)
		{
			var p = _puertas[i];
			if (p == null || !IsInstanceValid(p) || p.Arrancada)
			{
				_puertas.RemoveAt(i);
				continue;
			}
			if (pisoBase == 0 || p.IndicePuerta >= 900)
			{
				p.ArrancarDeBisagras(new Vector3((float)GD.RandRange(-5.0, 5.0), 1.5f, (float)GD.RandRange(-5.0, 5.0)), g);
				_puertas.RemoveAt(i);
			}
		}

		// 5. Si colapsó Planta Baja, dañar/despertar cualquier vehículo estacionado en su cochera
		if (pisoBase <= 1)
		{
			_mundo?.Vehiculos?.NotificarEventoEnEdificio(
				Registro.Id,
				new Vector3(Registro.CentroXZ.X, PisoBaseY + 1.2f, Registro.CentroXZ.Y),
				Mathf.Max(6.0f, Mathf.Sqrt(Registro.Area)),
				110.0f
			);
		}
	}

	public void AplicarExplosionEnInterior(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor)
	{
		float rSq = radio * radio;

		for (int i = _vidrios.Count - 1; i >= 0; i--)
		{
			if (i >= _vidrios.Count) continue;
			var v = _vidrios[i];
			if (v == null || !IsInstanceValid(v) || v.Roto) continue;
			if (v.GlobalPosition.DistanceSquaredTo(centro) <= (radio + 2.5f) * (radio + 2.5f))
			{
				v.Romper(centro, (v.GlobalPosition - centro).Normalized(), gestor);
			}
		}

		float rPuerta = radio + 1.6f;
		float rPuertaSq = rPuerta * rPuerta;
		for (int i = _puertas.Count - 1; i >= 0; i--)
		{
			if (i >= _puertas.Count) continue;
			var p = _puertas[i];
			if (p == null || !IsInstanceValid(p) || p.Arrancada)
			{
				_puertas.RemoveAt(i);
				continue;
			}
			Vector3 d = p.CentroVanoWorld - centro;
			float dSq = d.LengthSquared();
			if (dSq > rPuertaSq) continue;
			float dist = Mathf.Max(0.35f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - (dist / rPuerta), 0.15f, 1.0f);
			if (p.RecibirDano(danoMax * (0.45f + 0.55f * falloff), centro, (d / dist) * fuerzaImpulso * (0.45f + 0.55f * falloff), gestor))
			{
				_puertas.RemoveAt(i);
			}
		}

		// Escaleras, barandas, foso de ascensor y caseta de azotea reciben daño explosivo real!
		float rVert = radio + 1.8f;
		float rVertSq = rVert * rVert;
		bool rompioVertical = false;
		for (int i = _piezasVerticales.Count - 1; i >= 0; i--)
		{
			if (i >= _piezasVerticales.Count) continue;
			var pz = _piezasVerticales[i];
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida)
			{
				_piezasVerticales.Remove(pz);
				continue;
			}
			Vector3 d = pz.GlobalPosition - centro;
			float dSq = d.LengthSquared();
			if (dSq > rVertSq) continue;

			float dist = Mathf.Max(0.4f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - (dist / rVert), 0.15f, 1.0f);
			float dano = danoMax * (0.28f + 0.72f * falloff);
			Vector3 imp = ((d / dist) + Vector3.Up * 0.4f).Normalized() * (fuerzaImpulso * (0.4f + 0.6f * falloff));
			if (pz.RecibirDano(dano, centro, imp, gestor, evaluarColapso: false))
			{
				_piezasVerticales.Remove(pz);
				rompioVertical = true;
			}
		}
		if (rompioVertical)
		{
			EvaluarEstabilidadVertical(gestor);
		}

		for (int i = _corotos.Count - 1; i >= 0; i--)
		{
			if (i >= _corotos.Count) continue;
			var c = _corotos[i];
			if (c == null || !IsInstanceValid(c) || c.Destruido) continue;
			Vector3 d = c.GlobalPosition - centro;
			float dSq = d.LengthSquared();
			if (dSq > rSq * 1.25f) continue;
			float dist = Mathf.Max(0.4f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - (dist / (radio * 1.12f)), 0.1f, 1.0f);
			c.RecibirImpacto(danoMax * 0.55f * falloff, centro, d / dist, gestor, esExplosion: true);
		}

		_mundo?.Vehiculos?.NotificarEventoEnEdificio(Registro.Id, centro, radio, danoMax * 0.85f);
	}

	// =========================================================================
	// Helpers geométricos de triangulación sin CSG y recorte Sutherland-Hodgman
	// =========================================================================

	private static void EmitirBloqueParedExterior(
		SurfaceTool stExt, List<Vector3> col,
		Vector2 p0, Vector2 dir2, Vector3 outNormal,
		float u0, float u1, float y0, float y1,
		float fl0, float fl1, Vector2 uv2,
		Color cTop, Color cBot, bool conColision)
	{
		Vector2 a = p0 + dir2 * u0;
		Vector2 b = p0 + dir2 * u1;
		Vector3 b0 = new Vector3(a.X, y0, a.Y);
		Vector3 b1 = new Vector3(b.X, y0, b.Y);
		Vector3 t0 = new Vector3(a.X, y1, a.Y);
		Vector3 t1 = new Vector3(b.X, y1, b.Y);

		Vector2 uvT0 = new Vector2(u0, fl1);
		Vector2 uvT1 = new Vector2(u1, fl1);
		Vector2 uvB0 = new Vector2(u0, fl0);
		Vector2 uvB1 = new Vector2(u1, fl0);

		stExt.SetNormal(outNormal); stExt.SetColor(cTop); stExt.SetUV(uvT1); stExt.SetUV2(uv2); stExt.AddVertex(t1);
		stExt.SetNormal(outNormal); stExt.SetColor(cTop); stExt.SetUV(uvT0); stExt.SetUV2(uv2); stExt.AddVertex(t0);
		stExt.SetNormal(outNormal); stExt.SetColor(cBot); stExt.SetUV(uvB0); stExt.SetUV2(uv2); stExt.AddVertex(b0);

		stExt.SetNormal(outNormal); stExt.SetColor(cTop); stExt.SetUV(uvT1); stExt.SetUV2(uv2); stExt.AddVertex(t1);
		stExt.SetNormal(outNormal); stExt.SetColor(cBot); stExt.SetUV(uvB0); stExt.SetUV2(uv2); stExt.AddVertex(b0);
		stExt.SetNormal(outNormal); stExt.SetColor(cBot); stExt.SetUV(uvB1); stExt.SetUV2(uv2); stExt.AddVertex(b1);

		if (conColision)
		{
			col.Add(t1); col.Add(t0); col.Add(b0);
			col.Add(t1); col.Add(b0); col.Add(b1);
		}
	}

	private static void EmitirSegmentoParedConGrosor(
		SurfaceTool stExt, SurfaceTool stInt, List<Vector3> col,
		Vector2 p0, Vector2 dir2, Vector3 outNormal, Vector3 inOff,
		float u0, float u1, float y0, float y1,
		float fl0, float fl1, Vector2 uv2,
		Color cExt, Color cIntTop, Color cIntBot)
	{
		// Cara exterior (con UV de fachada)
		EmitirBloqueParedExterior(stExt, col, p0, dir2, outNormal, u0, u1, y0, y1, fl0, fl1, uv2, cExt, cExt * 0.84f, conColision: true);

		// Cara interior (enyesado cálido con gradiente AO gratuito)
		Vector2 a = p0 + dir2 * u0;
		Vector2 b = p0 + dir2 * u1;
		Vector3 b0 = new Vector3(a.X, y0, a.Y) + inOff;
		Vector3 b1 = new Vector3(b.X, y0, b.Y) + inOff;
		Vector3 t0 = new Vector3(a.X, y1, a.Y) + inOff;
		Vector3 t1 = new Vector3(b.X, y1, b.Y) + inOff;

		Vector3 inNormal = -outNormal;
		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t0);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t1);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b1);

		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t0);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b1);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b0);

		col.Add(t0); col.Add(t1); col.Add(b1);
		col.Add(t0); col.Add(b1); col.Add(b0);
	}

	private static void EmitirCaraInterior(
		SurfaceTool stInt, List<Vector3> col,
		Vector2 a, Vector2 b, float y0, float y1,
		Vector3 inNormal, Color cIntTop, Color cIntBot)
	{
		if (a.DistanceSquaredTo(b) < 1e-6f) return;
		Vector3 b0 = new Vector3(a.X, y0, a.Y);
		Vector3 b1 = new Vector3(b.X, y0, b.Y);
		Vector3 t0 = new Vector3(a.X, y1, a.Y);
		Vector3 t1 = new Vector3(b.X, y1, b.Y);

		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t0);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t1);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b1);

		stInt.SetNormal(inNormal); stInt.SetColor(cIntTop); stInt.AddVertex(t0);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b1);
		stInt.SetNormal(inNormal); stInt.SetColor(cIntBot); stInt.AddVertex(b0);

		col.Add(t0); col.Add(t1); col.Add(b1);
		col.Add(t0); col.Add(b1); col.Add(b0);
	}

	private static void EmitirJambasVano(
		SurfaceTool stInt, List<Vector3> col,
		Vector2 p0, Vector2 dir2, Vector3 outNormal, Vector3 inOff,
		float uA, float uB, float yBot, float yTop, bool conAntepecho, Color cJamba)
	{
		Vector3 dir3 = new Vector3(dir2.X, 0.0f, dir2.Y);
		Vector2 a = p0 + dir2 * uA;
		Vector2 b = p0 + dir2 * uB;

		Vector3 aBOut = new Vector3(a.X, yBot, a.Y);
		Vector3 aTOut = new Vector3(a.X, yTop, a.Y);
		Vector3 aBIn = aBOut + inOff;
		Vector3 aTIn = aTOut + inOff;

		Vector3 bBOut = new Vector3(b.X, yBot, b.Y);
		Vector3 bTOut = new Vector3(b.X, yTop, b.Y);
		Vector3 bBIn = bBOut + inOff;
		Vector3 bTIn = bTOut + inOff;

		// Jamba izquierda (mira +dir3)
		EmitirQuadPlano(stInt, col, aTIn, aTOut, aBOut, aBIn, dir3, cJamba, cJamba * 0.88f, true);
		// Jamba derecha (mira -dir3)
		EmitirQuadPlano(stInt, col, bTOut, bTIn, bBIn, bBOut, -dir3, cJamba, cJamba * 0.88f, true);
		// Dintel inferior (mira -Y)
		EmitirQuadPlano(stInt, col, aTIn, bTIn, bTOut, aTOut, Vector3.Down, cJamba * 0.82f, cJamba * 0.82f, true);
		// Alféizar (mira +Y, solo en ventanas)
		if (conAntepecho)
		{
			EmitirQuadPlano(stInt, col, aBOut, bBOut, bBIn, aBIn, Vector3.Up, cJamba, cJamba, true);
		}
	}

	private static void EmitirCantoHuecoLosa(
		SurfaceTool stInt, List<Vector3> col,
		float x0, float x1, float z0, float z1, float yBot, float yTop, Color colCanto)
	{
		Vector3 p00B = new Vector3(x0, yBot, z0); Vector3 p00T = new Vector3(x0, yTop, z0);
		Vector3 p10B = new Vector3(x1, yBot, z0); Vector3 p10T = new Vector3(x1, yTop, z0);
		Vector3 p11B = new Vector3(x1, yBot, z1); Vector3 p11T = new Vector3(x1, yTop, z1);
		Vector3 p01B = new Vector3(x0, yBot, z1); Vector3 p01T = new Vector3(x0, yTop, z1);
		Color cBot = colCanto * 0.84f;
		// 4 caras mirando HACIA ADENTRO del hueco para dar espesor real a la losa
		EmitirQuadPlano(stInt, col, p00T, p10T, p10B, p00B, Vector3.Back, colCanto, cBot, true);
		EmitirQuadPlano(stInt, col, p11T, p01T, p01B, p11B, Vector3.Forward, colCanto, cBot, true);
		EmitirQuadPlano(stInt, col, p01T, p00T, p00B, p01B, Vector3.Right, colCanto, cBot, true);
		EmitirQuadPlano(stInt, col, p10T, p11T, p11B, p10B, Vector3.Left, colCanto, cBot, true);
	}

	private static void EmitirQuadPlano(SurfaceTool st, List<Vector3> col, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 n, Color cA, Color cB, bool conCol)
	{
		st.SetNormal(n); st.SetColor(cA); st.AddVertex(v0);
		st.SetNormal(n); st.SetColor(cA); st.AddVertex(v1);
		st.SetNormal(n); st.SetColor(cB); st.AddVertex(v2);

		st.SetNormal(n); st.SetColor(cA); st.AddVertex(v0);
		st.SetNormal(n); st.SetColor(cB); st.AddVertex(v2);
		st.SetNormal(n); st.SetColor(cB); st.AddVertex(v3);

		if (conCol)
		{
			col.Add(v0); col.Add(v1); col.Add(v2);
			col.Add(v0); col.Add(v2); col.Add(v3);
		}
	}

	private static void EmitirTrianguloLosa(
		SurfaceTool stTop, SurfaceTool stBot, List<Vector3> col,
		Vector2 a, Vector2 b, Vector2 c, float yTop, bool conCieloInferior, Color colTop, Color colBot,
		bool usarUvTecho = false, Vector2 centroTecho = default, float cosR = 1.0f, float sinR = 0.0f, Vector2 roofUv2 = default)
	{
		Vector3 va = new Vector3(a.X, yTop, a.Y);
		Vector3 vb = new Vector3(b.X, yTop, b.Y);
		Vector3 vc = new Vector3(c.X, yTop, c.Y);

		Vector2 uva = usarUvTecho ? new Vector2((a.X - centroTecho.X) * cosR + (a.Y - centroTecho.Y) * sinR, -(a.X - centroTecho.X) * sinR + (a.Y - centroTecho.Y) * cosR) : Vector2.Zero;
		Vector2 uvb = usarUvTecho ? new Vector2((b.X - centroTecho.X) * cosR + (b.Y - centroTecho.Y) * sinR, -(b.X - centroTecho.X) * sinR + (b.Y - centroTecho.Y) * cosR) : Vector2.Zero;
		Vector2 uvc = usarUvTecho ? new Vector2((c.X - centroTecho.X) * cosR + (c.Y - centroTecho.Y) * sinR, -(c.X - centroTecho.X) * sinR + (c.Y - centroTecho.Y) * cosR) : Vector2.Zero;
		Vector2 uv2 = usarUvTecho ? roofUv2 : Vector2.Zero;
		Color cTop = new Color(colTop.R, colTop.G, colTop.B, 1.0f);

		stTop.SetNormal(Vector3.Up); stTop.SetColor(cTop); stTop.SetUV(uva); stTop.SetUV2(uv2); stTop.AddVertex(va);
		stTop.SetNormal(Vector3.Up); stTop.SetColor(cTop); stTop.SetUV(uvb); stTop.SetUV2(uv2); stTop.AddVertex(vb);
		stTop.SetNormal(Vector3.Up); stTop.SetColor(cTop); stTop.SetUV(uvc); stTop.SetUV2(uv2); stTop.AddVertex(vc);
		col.Add(va); col.Add(vb); col.Add(vc);

		if (conCieloInferior)
		{
			float yBot = yTop - 0.14f;
			Vector3 ba = new Vector3(a.X, yBot, a.Y);
			Vector3 bb = new Vector3(b.X, yBot, b.Y);
			Vector3 bc = new Vector3(c.X, yBot, c.Y);
			stBot.SetNormal(Vector3.Down); stBot.SetColor(colBot); stBot.AddVertex(ba);
			stBot.SetNormal(Vector3.Down); stBot.SetColor(colBot); stBot.AddVertex(bc);
			stBot.SetNormal(Vector3.Down); stBot.SetColor(colBot); stBot.AddVertex(bb);
			col.Add(ba); col.Add(bc); col.Add(bb);
		}
	}

	/// <summary>
	/// Recorte exacto Sutherland-Hodgman reutilizable (EdificioInterior y EdificioDestructible)
	/// que sustrae el rectángulo [hx0,hx1]x[hz0,hz1] de un triángulo de losa o techo.
	/// </summary>
	public static List<(Vector2 a, Vector2 b, Vector2 c)> RecortarTrianguloContraHueco(
		Vector2 a, Vector2 b, Vector2 c,
		float hx0, float hx1, float hz0, float hz1)
	{
		var salida = new List<(Vector2, Vector2, Vector2)>(8);
		float tMinX = Mathf.Min(a.X, Mathf.Min(b.X, c.X));
		float tMaxX = Mathf.Max(a.X, Mathf.Max(b.X, c.X));
		float tMinZ = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y));
		float tMaxZ = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
		if (tMaxX <= hx0 || tMinX >= hx1 || tMaxZ <= hz0 || tMinZ >= hz1)
		{
			salida.Add((a, b, c));
			return salida;
		}

		void AgregarPoly(List<Vector2> poly)
		{
			if (poly.Count < 3) return;
			for (int i = 1; i + 1 < poly.Count; i++)
			{
				salida.Add((poly[0], poly[i], poly[i + 1]));
			}
		}

		var tri = new List<Vector2>(3) { a, b, c };
		AgregarPoly(ClipHalfPlane(tri, p => p.X <= hx0, (p1, p2) => IntersectX(p1, p2, hx0)));
		AgregarPoly(ClipHalfPlane(tri, p => p.X >= hx1, (p1, p2) => IntersectX(p1, p2, hx1)));
		var midX = ClipHalfPlane(ClipHalfPlane(tri, p => p.X >= hx0, (p1, p2) => IntersectX(p1, p2, hx0)), p => p.X <= hx1, (p1, p2) => IntersectX(p1, p2, hx1));
		if (midX.Count >= 3)
		{
			AgregarPoly(ClipHalfPlane(midX, p => p.Y <= hz0, (p1, p2) => IntersectZ(p1, p2, hz0)));
			AgregarPoly(ClipHalfPlane(midX, p => p.Y >= hz1, (p1, p2) => IntersectZ(p1, p2, hz1)));
		}
		return salida;
	}

	private static void EmitirTrianguloRecortado(
		SurfaceTool stTop, SurfaceTool stBot, List<Vector3> col,
		Vector2 a, Vector2 b, Vector2 c, float yTop,
		float hx0, float hx1, float hz0, float hz1, Color colTop, Color colBot,
		bool usarUvTecho = false, Vector2 centroTecho = default, float cosR = 1.0f, float sinR = 0.0f, Vector2 roofUv2 = default)
	{
		// Comprobación rápida AABB: si el triángulo no toca el hueco, emitir entero
		float tMinX = Mathf.Min(a.X, Mathf.Min(b.X, c.X));
		float tMaxX = Mathf.Max(a.X, Mathf.Max(b.X, c.X));
		float tMinZ = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y));
		float tMaxZ = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
		if (tMaxX <= hx0 || tMinX >= hx1 || tMaxZ <= hz0 || tMinZ >= hz1)
		{
			EmitirTrianguloLosa(stTop, stBot, col, a, b, c, yTop, true, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
			return;
		}

		var tri = new List<Vector2>(3) { a, b, c };

		// Franja 1: X <= hx0
		EmitirPoligonoClippeado(stTop, stBot, col, ClipHalfPlane(tri, p => p.X <= hx0, (p1, p2) => IntersectX(p1, p2, hx0)), yTop, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
		// Franja 2: X >= hx1
		EmitirPoligonoClippeado(stTop, stBot, col, ClipHalfPlane(tri, p => p.X >= hx1, (p1, p2) => IntersectX(p1, p2, hx1)), yTop, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
		// Franja media X in [hx0, hx1]
		var midX = ClipHalfPlane(ClipHalfPlane(tri, p => p.X >= hx0, (p1, p2) => IntersectX(p1, p2, hx0)), p => p.X <= hx1, (p1, p2) => IntersectX(p1, p2, hx1));
		if (midX.Count >= 3)
		{
			// Franja 3: Z <= hz0
			EmitirPoligonoClippeado(stTop, stBot, col, ClipHalfPlane(midX, p => p.Y <= hz0, (p1, p2) => IntersectZ(p1, p2, hz0)), yTop, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
			// Franja 4: Z >= hz1
			EmitirPoligonoClippeado(stTop, stBot, col, ClipHalfPlane(midX, p => p.Y >= hz1, (p1, p2) => IntersectZ(p1, p2, hz1)), yTop, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
		}
	}

	private static void EmitirPoligonoClippeado(
		SurfaceTool stTop, SurfaceTool stBot, List<Vector3> col, List<Vector2> poly, float yTop, Color colTop, Color colBot,
		bool usarUvTecho = false, Vector2 centroTecho = default, float cosR = 1.0f, float sinR = 0.0f, Vector2 roofUv2 = default)
	{
		if (poly.Count < 3) return;
		for (int i = 1; i + 1 < poly.Count; i++)
		{
			EmitirTrianguloLosa(stTop, stBot, col, poly[0], poly[i], poly[i + 1], yTop, true, colTop, colBot, usarUvTecho, centroTecho, cosR, sinR, roofUv2);
		}
	}

	private static List<Vector2> ClipHalfPlane(List<Vector2> input, Func<Vector2, bool> inside, Func<Vector2, Vector2, Vector2> intersect)
	{
		var output = new List<Vector2>(input.Count + 1);
		if (input.Count == 0) return output;
		Vector2 s = input[input.Count - 1];
		bool sIn = inside(s);
		for (int i = 0; i < input.Count; i++)
		{
			Vector2 e = input[i];
			bool eIn = inside(e);
			if (eIn)
			{
				if (!sIn) output.Add(intersect(s, e));
				output.Add(e);
			}
			else if (sIn)
			{
				output.Add(intersect(s, e));
			}
			s = e;
			sIn = eIn;
		}
		return output;
	}

	private static Vector2 IntersectX(Vector2 a, Vector2 b, float xVal)
	{
		float dx = b.X - a.X;
		if (Mathf.Abs(dx) < 1e-6f) return new Vector2(xVal, a.Y);
		float t = Mathf.Clamp((xVal - a.X) / dx, 0.0f, 1.0f);
		return new Vector2(xVal, a.Y + (b.Y - a.Y) * t);
	}

	private static Vector2 IntersectZ(Vector2 a, Vector2 b, float zVal)
	{
		float dz = b.Y - a.Y;
		if (Mathf.Abs(dz) < 1e-6f) return new Vector2(a.X, zVal);
		float t = Mathf.Clamp((zVal - a.Y) / dz, 0.0f, 1.0f);
		return new Vector2(a.X + (b.X - a.X) * t, zVal);
	}

	public static bool SegmentoIntersectaAabb2D(Vector2 a, Vector2 b, float x0, float x1, float z0, float z1)
	{
		float dx = b.X - a.X;
		float dz = b.Y - a.Y;
		float t0 = 0.0f;
		float t1 = 1.0f;

		if (Mathf.Abs(dx) < 1e-7f)
		{
			if (a.X < x0 || a.X > x1) return false;
		}
		else
		{
			float inv = 1.0f / dx;
			float tx0 = (x0 - a.X) * inv;
			float tx1 = (x1 - a.X) * inv;
			if (tx0 > tx1) (tx0, tx1) = (tx1, tx0);
			t0 = Mathf.Max(t0, tx0);
			t1 = Mathf.Min(t1, tx1);
			if (t0 > t1) return false;
		}

		if (Mathf.Abs(dz) < 1e-7f)
		{
			if (a.Y < z0 || a.Y > z1) return false;
		}
		else
		{
			float inv = 1.0f / dz;
			float tz0 = (z0 - a.Y) * inv;
			float tz1 = (z1 - a.Y) * inv;
			if (tz0 > tz1) (tz0, tz1) = (tz1, tz0);
			t0 = Mathf.Max(t0, tz0);
			t1 = Mathf.Min(t1, tz1);
			if (t0 > t1) return false;
		}
		return t0 <= t1;
	}

	private static bool SegmentosIntersectan2D(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
	{
		float Cross(Vector2 p1, Vector2 p2, Vector2 p3)
			=> (p2.X - p1.X) * (p3.Y - p1.Y) - (p2.Y - p1.Y) * (p3.X - p1.X);
		float d1 = Cross(a, b, c);
		float d2 = Cross(a, b, d);
		float d3 = Cross(c, d, a);
		float d4 = Cross(c, d, b);
		return ((d1 > 0.0f && d2 < 0.0f) || (d1 < 0.0f && d2 > 0.0f)) &&
		       ((d3 > 0.0f && d4 < 0.0f) || (d3 < 0.0f && d4 > 0.0f));
	}

	private static bool SegmentoIntersectaPoligono(Vector2 a, Vector2 b, Vector2[] fp)
	{
		int n = fp.Length;
		for (int i = 0; i < n; i++)
		{
			if (SegmentosIntersectan2D(a, b, fp[i], fp[(i + 1) % n])) return true;
		}
		return false;
	}

	private static bool RectanguloDentroDePoligono(Vector2 c, float hx, float hz, Vector2[] fp)
	{
		if (!PuntoEnPoligono(c, fp) ||
		    !PuntoEnPoligono(new Vector2(c.X - hx, c.Y - hz), fp) ||
		    !PuntoEnPoligono(new Vector2(c.X + hx, c.Y - hz), fp) ||
		    !PuntoEnPoligono(new Vector2(c.X + hx, c.Y + hz), fp) ||
		    !PuntoEnPoligono(new Vector2(c.X - hx, c.Y + hz), fp))
		{
			return false;
		}

		// En edificios cóncavos (en L / U), comprobar además que ninguna arista del perímetro corte el rectángulo
		float x0 = c.X - hx;
		float x1 = c.X + hx;
		float z0 = c.Y - hz;
		float z1 = c.Y + hz;
		int n = fp.Length;
		for (int i = 0; i < n; i++)
		{
			if (SegmentoIntersectaAabb2D(fp[i], fp[(i + 1) % n], x0, x1, z0, z1))
			{
				return false;
			}
		}
		return true;
	}

	public static float DistanciaMinimaAPerimetro(Vector2 p, Vector2[] fp)
	{
		float minSq = float.MaxValue;
		int n = fp.Length;
		for (int i = 0; i < n; i++)
		{
			Vector2 a = fp[i];
			Vector2 b = fp[(i + 1) % n];
			Vector2 ab = b - a;
			float lenSq = ab.LengthSquared();
			float dSq = lenSq < 1e-6f ? p.DistanceSquaredTo(a) : p.DistanceSquaredTo(a + ab * Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f));
			if (dSq < minSq) minSq = dSq;
		}
		return Mathf.Sqrt(minSq);
	}

	/// <summary>
	/// Devuelve una posición 3D segura dentro de la habitación de un piso concreto (0 .. Pisos-1),
	/// lejos de paredes exteriores, hueco de escalera/ascensor, tabiques interiores y muebles.
	/// </summary>
	public Vector3 ObtenerPuntoSpawnSeguroEnPiso(int pisoIdx, Random rng = null)
	{
		int piso = Mathf.Clamp(pisoIdx, 0, Math.Max(0, Pisos - 1));
		float ySpawn = PisoBaseY + piso * AltoPiso + 0.02f;
		var reg = Registro;
		if (reg == null || reg.Footprint == null || reg.Footprint.Length < 3)
		{
			return new Vector3(0.0f, ySpawn, 0.0f);
		}

		Vector2[] fp = reg.Footprint;
		float minX = reg.MinX + 0.75f;
		float maxX = reg.MaxX - 0.75f;
		float minZ = reg.MinZ + 0.75f;
		float maxZ = reg.MaxZ - 0.75f;

		bool tieneTabique = _tabiquesPorPiso.TryGetValue(piso, out var tabique);
		var candidatos = new List<(Vector2 Pos, float Score)>(24);
		Vector2 mejorFallback = reg.CentroXZ;
		float mejorScoreFallback = -999.0f;

		if (maxX > minX && maxZ > minZ)
		{
			const int steps = 8;
			for (int ix = 0; ix <= steps; ix++)
			{
				float x = Mathf.Lerp(minX, maxX, ix / (float)steps);
				for (int iz = 0; iz <= steps; iz++)
				{
					float z = Mathf.Lerp(minZ, maxZ, iz / (float)steps);
					Vector2 cand = new Vector2(x, z);
					if (!RectanguloDentroDePoligono(cand, 0.56f, 0.56f, fp)) continue;

					// Evitar caer en el hueco de escalera o foso de ascensor
					if (_hueco.Existe
						&& cand.X >= _hueco.MinX - 0.55f && cand.X <= _hueco.MaxX + 0.55f
						&& cand.Y >= _hueco.MinZ - 0.55f && cand.Y <= _hueco.MaxZ + 0.55f)
					{
						continue;
					}

					float distBorde = DistanciaMinimaAPerimetro(cand, fp);
					float score = distBorde;

					// Evitar tabique interior del piso
					if (tieneTabique)
					{
						float dTab = DistanciaPuntoASegmento(cand, tabique.A, tabique.B);
						if (dTab < 0.85f) continue;
						score += Mathf.Min(dTab, 2.0f) * 0.35f;
					}

					// Evitar muebles/corotos cercanos en este piso
					bool chocaCoroto = false;
					for (int c = 0; c < _corotos.Count; c++)
					{
						var cor = _corotos[c];
						if (cor == null || !IsInstanceValid(cor)) continue;
						if (Mathf.Abs(cor.GlobalPosition.Y - (PisoBaseY + piso * AltoPiso)) > 1.8f) continue;
						float dc = new Vector2(cor.GlobalPosition.X - cand.X, cor.GlobalPosition.Z - cand.Y).Length();
						if (dc < 0.82f) { chocaCoroto = true; break; }
					}
					if (chocaCoroto) continue;

					if (score > mejorScoreFallback)
					{
						mejorScoreFallback = score;
						mejorFallback = cand;
					}
					if (distBorde >= 0.85f)
					{
						candidatos.Add((cand, score));
					}
				}
			}
		}

		if (candidatos.Count > 0)
		{
			candidatos.Sort((a, b) => b.Score.CompareTo(a.Score));
			int topN = Math.Min(candidatos.Count, 5);
			int pick = rng != null ? rng.Next(topN) : 0;
			Vector2 eleg = candidatos[pick].Pos;
			return new Vector3(eleg.X, ySpawn, eleg.Y);
		}
		return new Vector3(mejorFallback.X, ySpawn, mejorFallback.Y);
	}

	public static bool PuntoEnPoligono(Vector2 p, Vector2[] poly)
	{
		bool inside = false;
		int n = poly.Length;
		for (int i = 0, j = n - 1; i < n; j = i++)
		{
			if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
				(p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / ((poly[j].Y - poly[i].Y) + 1e-9f) + poly[i].X))
			{
				inside = !inside;
			}
		}
		return inside;
	}
}

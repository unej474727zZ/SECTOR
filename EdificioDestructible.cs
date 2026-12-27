using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Versión estructural y destructible de un edificio real de Maracay.
/// Se instancia automáticamente al primer impacto/explosión sobre un edificio del chunk estático.
/// Incluye columnas de concreto, paneles de bloque de arcilla y losas/platabandas con colapso por gravedad.
/// </summary>
public partial class EdificioDestructible : Node3D
{
	public Mundo.EdificioRegistro Registro { get; private set; }
	public bool Colapsado { get; private set; } = false;
	public bool TieneColapsosPendientes => _colaColapso.Count > 0;

	private readonly List<PiezaEstructural> _piezas = new();
	private readonly List<PuertaInteractiva> _puertasPropias = new();
	public IReadOnlyList<PuertaInteractiva> PuertasPropias => _puertasPropias;
	private float[] _capacidadInicialPorPiso;
	private bool[] _pisoColapsado;

	private struct ColapsoPendiente
	{
		public PiezaEstructural Pieza;
		public float TiempoRestante;
		public Vector3 Empuje;
	}

	private readonly List<ColapsoPendiente> _colaColapso = new();
	private readonly Dictionary<PiezaEstructural, int> _aristaPorPiezaP0 = new();
	private readonly Dictionary<PiezaEstructural, (Vector2 a, Vector2 b, Vector2 c, float area)> _triLosa = new();
	private readonly HashSet<PiezaEstructural> _esDintel = new();
	private readonly HashSet<PiezaEstructural> _enColapso = new();
	private readonly List<Node3D> _cimientosEstaticos = new();
	private int _totalAristasP0 = 0;
	private bool _esMovil = false;
	private bool _esGpuIntegrada = false;
	private GestorDestruccion _gestor;
	private Mundo _mundo;

	public void Inicializar(
		Mundo.EdificioRegistro registro,
		Mundo mundo,
		GestorDestruccion gestor,
		EdificioInterior.HuecoVertical huecoInterior = default,
		InterioresManager.PlanAccesosEdificio planAccesos = null,
		bool crearPuertasFaltantes = false)
	{
		Registro = registro;
		_mundo = mundo;
		_gestor = gestor;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		_aristaPorPiezaP0.Clear();
		_triLosa.Clear();
		_esDintel.Clear();
		_enColapso.Clear();
		_cimientosEstaticos.Clear();
		_puertasPropias.Clear();
		_totalAristasP0 = 0;
		Name = $"EdificioDestructible_{registro.Id:D4}";

		// Cotas idénticas a EdificioInterior para que pisos, escaleras, ascensores y casetas coincidan al milímetro
		EdificioInterior.CalcularCotasPisos(registro, out float pisoBaseY, out _, out int pisosVisuales);
		// En torres altas (6..16 pisos) agrupamos niveles físicos en máx. 6 módulos pesados para mantener 60 FPS al demoler
		int pisos = Math.Min(pisosVisuales, 6);
		float pisosPorModulo = (float)pisosVisuales / pisos;
		_capacidadInicialPorPiso = new float[pisos];
		_pisoColapsado = new bool[pisos];

		float alturaTotal = Mathf.Max(2.85f, registro.TopY - pisoBaseY);
		float altoPiso = alturaTotal / pisos;

		Material matFachada = gestor.ObtenerMaterialFachada(registro.ColorIdx);
		Material matDanado = gestor.MaterialBloqueDanado;
		Material matColumna = gestor.MaterialColumnaConcreto;
		Material matColumnaDanada = gestor.MaterialConcretoDanado;
		Material matTecho = gestor.ObtenerMaterialTecho(registro.RoofStyle);
		Material matLosa = gestor.MaterialLosaInterior;

		Color colFachada = gestor.ObtenerColorFachada(registro.ColorIdx);
		Color colConcreto = new Color(0.62f, 0.62f, 0.60f);

		var fp = registro.Footprint;
		int n = fp.Length;

		float area2 = 0.0f;
		for (int i = 0; i < n; i++) area2 += fp[i].X * fp[(i + 1) % n].Y - fp[(i + 1) % n].X * fp[i].Y;
		float signCW = area2 >= 0.0f ? 1.0f : -1.0f;

		// 0. Placa base interior con faldón cimentado hasta BaseY (jamás flota en pendiente ni permite meterse debajo; se retira al colapsar PB)
		CrearPisoBaseInterior(fp, registro.RoofTris, pisoBaseY - 0.10f, registro.BaseY - 0.65f, signCW, gestor.MaterialPisoInterior);

		var aristasConParedP0 = new HashSet<int>();

		// 1. Generar pisos de abajo hacia arriba
		for (int piso = 0; piso < pisos; piso++)
		{
			float yBotPiso = pisoBaseY + piso * altoPiso;
			float yTopPiso = yBotPiso + altoPiso;
			// En planta baja (piso 0) extender paredes y columnas hasta el cimiento real (registro.BaseY) -> CERO muros flotantes!
			float yBotReal = (piso == 0) ? Mathf.Min(yBotPiso, registro.BaseY) : yBotPiso;
			float yCentro = (yBotReal + yTopPiso) * 0.5f;
			float altoPanel = Mathf.Max(0.45f, (yTopPiso - yBotReal) - 0.004f);
			float altoTabique = Mathf.Max(0.45f, altoPiso - 0.008f);
			float yCentroTabique = yBotPiso + altoPiso * 0.5f;
			float flBotMuro = (yBotReal - pisoBaseY) / altoPiso * pisosPorModulo;
			float flTopMuro = (piso + 1.0f) * pisosPorModulo;
			float pesoPiso = 0.0f;

			// 1A. Columnas de concreto armado en esquinas del perímetro (cimentadas en piso 0 hasta registro.BaseY)
			for (int i = 0; i < n; i++)
			{
				Vector2 pPrev = fp[(i - 1 + n) % n];
				Vector2 pCurr = fp[i];
				Vector2 pNext = fp[(i + 1) % n];

				Vector2 e1 = (pCurr - pPrev);
				Vector2 e2 = (pNext - pCurr);
				if (e1.LengthSquared() < 0.16f || e2.LengthSquared() < 0.16f) continue;

				// Normal interior en cada arista
				Vector2 d1 = e1.Normalized();
				Vector2 d2 = e2.Normalized();
				Vector2 in1 = new Vector2(-d1.Y * signCW, d1.X * signCW);
				Vector2 in2 = new Vector2(-d2.Y * signCW, d2.X * signCW);
				Vector2 bisect = (in1 + in2);
				if (bisect.LengthSquared() > 0.001f) bisect = bisect.Normalized();

				// Solo ponemos columna en esquinas pronunciadas o si la arista siguiente es larga
				float cosAng = d1.Dot(d2);
				if (cosAng > 0.94f && e2.Length() < 6.0f) continue;

				Vector2 posXZ = pCurr + bisect * 0.24f;
				float anchoCol = 0.44f;
				var col = CrearPiezaCaja(
					$"Col_P{piso}_{i}",
					TipoPiezaEstructural.Columna,
					piso,
					new Vector3(posXZ.X, yCentro, posXZ.Y),
					Basis.Identity,
					new Vector3(anchoCol, altoPanel, anchoCol),
					hpMax: 1100.0f,
					matColumna,
					matColumnaDanada,
					colConcreto
				);
				pesoPiso += 2.2f;
				_piezas.Add(col);
			}

			// 1B. Paredes de bloque de arcilla subdivididas en paneles rompibles
			// En planta baja recortamos VANOS REALES de puertas/portones y pasamos UV2.y negativo (CERO puertas pintadas falsas!)
			float styleSeed = ((registro.Id * 73 + registro.ColorIdx * 19) % 100) / 100.0f;
			float altoPuertaStd = Mathf.Clamp(altoPiso - 0.36f, 2.05f, 2.26f);
			float altoPorton = Mathf.Clamp(altoPiso - 0.28f, 2.38f, 2.82f);

			for (int i = 0; i < n; i++)
			{
				Vector2 p0 = fp[i];
				Vector2 p1 = fp[(i + 1) % n];
				float largo = p0.DistanceTo(p1);
				if (largo < 0.08f) continue;

				Vector2 dir2 = (p1 - p0) / largo;
				Vector3 dir3 = new Vector3(dir2.X, 0.0f, dir2.Y);
				Vector3 outNormal = new Vector3(dir2.Y * signCW, 0.0f, -dir2.X * signCW);
				Basis wallBasis = new Basis(dir3, Vector3.Up, -outNormal);
				float grosor = 0.34f;
				bool esMedianera = registro.Clase == "muro_perimetral" || (registro.BlindEdges != null && registro.BlindEdges.Contains(i));
				// Planta baja siempre lleva -largo para prohibir puertas falsas pintadas sobre bloques sólidos
				float wallLenUv2 = (piso == 0 || esMedianera) ? -largo : largo;

				// Recolectar accesos reales en planta baja para esta arista
				List<(float uA, float uB, float hVano, TipoPuertaInteractiva tipoP)> vanosArista = null;
				if (piso == 0 && planAccesos != null && planAccesos.Accesos != null)
				{
					foreach (var acc in planAccesos.Accesos)
					{
						if (acc.IndiceArista != i) continue;
						float wV = Mathf.Clamp(acc.Ancho, 0.96f, Mathf.Max(0.96f, largo - 0.44f));
						float hV = (acc.Tipo == TipoPuertaInteractiva.PortonGarajeDoble || acc.Tipo == TipoPuertaInteractiva.SantaMariaComercial)
							? altoPorton
							: altoPuertaStd;
						float uCen = Mathf.Clamp(acc.UEnArista, wV * 0.5f + 0.22f, largo - wV * 0.5f - 0.22f);
						float uA = uCen - wV * 0.5f;
						float uB = uCen + wV * 0.5f;
						vanosArista ??= new List<(float, float, float, TipoPuertaInteractiva)>(2);
						bool solapa = false;
						foreach (var ex in vanosArista)
						{
							if (uA < ex.uB + 0.24f && uB > ex.uA - 0.24f) { solapa = true; break; }
						}
						if (!solapa) vanosArista.Add((uA, uB, hV, acc.Tipo));
					}
					vanosArista?.Sort((a, b) => a.uA.CompareTo(b.uA));
				}

				int segCounter = 0;
				void EmitirFranjaPared(float uIni, float uFin)
				{
					float span = uFin - uIni;
					if (span < 0.08f) return;
					int subSegs = Mathf.Clamp(Mathf.RoundToInt(span / (pisosVisuales > 5 ? 5.2f : 3.1f)), 1, pisosVisuales > 5 ? 6 : 9);
					float anchoSeg = span / subSegs;
					for (int s = 0; s < subSegs; s++)
					{
						float u0 = uIni + s * anchoSeg;
						float u1 = u0 + anchoSeg;
						Vector2 mid2 = p0 + dir2 * ((u0 + u1) * 0.5f);
						Vector3 pos = new Vector3(mid2.X, yCentro, mid2.Y) - outNormal * (grosor * 0.5f);
						// Pequeño solape de cierre en extremos de arista para cero rendijas en esquinas
						float extraExtremo = (s == 0 && uIni <= 0.01f ? 0.03f : 0.0f) + (s == subSegs - 1 && uFin >= largo - 0.01f ? 0.03f : 0.0f);
						Vector3 tamPanel = new Vector3(Mathf.Max(0.08f, anchoSeg + extraExtremo), altoPanel, grosor);
						ArrayMesh mallaPanel = CrearMallaPanelFachada(tamPanel, u0, u1, flBotMuro, flTopMuro, styleSeed, wallLenUv2);

						var pared = CrearPiezaConMalla(
							$"Pared_P{piso}_{i}_{segCounter++}",
							TipoPiezaEstructural.Pared,
							piso,
							pos,
							wallBasis,
							tamPanel,
							mallaPanel,
							hpMax: 480.0f,
							matFachada,
							matDanado,
							colFachada
						);
						pesoPiso += 1.0f;
						_piezas.Add(pared);
						if (piso == 0)
						{
							_aristaPorPiezaP0[pared] = i;
							aristasConParedP0.Add(i);
						}
					}
				}

				if (vanosArista == null || vanosArista.Count == 0)
				{
					EmitirFranjaPared(0.0f, largo);
				}
				else
				{
					float uCur = 0.0f;
					int dIdx = 0;
					foreach (var v in vanosArista)
					{
						if (v.uA > uCur + 0.24f) EmitirFranjaPared(uCur, v.uA);

						float uMid = (v.uA + v.uB) * 0.5f;
						float anchoV = v.uB - v.uA;
						Vector2 mid2 = p0 + dir2 * uMid;

						// Faldón de cimiento bajo el umbral de la puerta (tapa cualquier desnivel de calle sin bloquear el paso!)
						if (pisoBaseY - 0.04f > yBotReal + 0.08f)
						{
							float hCim = (pisoBaseY - 0.04f) - yBotReal;
							Vector3 posCim = new Vector3(mid2.X, yBotReal + hCim * 0.5f, mid2.Y) - outNormal * (grosor * 0.5f);
							Vector3 tamCim = new Vector3(anchoV, hCim, grosor);
							var cimBody = new StaticBody3D { Name = $"CimientoVano_{i}_{dIdx}", Transform = new Transform3D(wallBasis, posCim) };
							cimBody.SetMeta("destructible_building_id", registro.Id);
							cimBody.AddChild(new MeshInstance3D
							{
								Mesh = CrearMallaPanelFachada(tamCim, v.uA, v.uB, flBotMuro, 0.0f, styleSeed, wallLenUv2),
								MaterialOverride = matFachada,
								CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
							});
							cimBody.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamCim } });
							AddChild(cimBody);
							_cimientosEstaticos.Add(cimBody);
						}

						// Dintel rompible encima del vano abierto de la puerta
						float yDintelBot = pisoBaseY + v.hVano;
						float hDintel = yTopPiso - yDintelBot;
						if (hDintel > 0.14f)
						{
							Vector3 posDin = new Vector3(mid2.X, yDintelBot + hDintel * 0.5f, mid2.Y) - outNormal * (grosor * 0.5f);
							Vector3 tamDin = new Vector3(anchoV, hDintel - 0.004f, grosor);
							float flDinBot = (v.hVano / altoPiso) * pisosPorModulo;
							ArrayMesh mallaDin = CrearMallaPanelFachada(tamDin, v.uA, v.uB, flDinBot, flTopMuro, styleSeed, wallLenUv2);
							var dintel = CrearPiezaConMalla(
								$"Dintel_P0_{i}_{dIdx}",
								TipoPiezaEstructural.Pared,
								0,
								posDin,
								wallBasis,
								tamDin,
								mallaDin,
								hpMax: 320.0f,
								matFachada,
								matDanado,
								colFachada
							);
							pesoPiso += 0.45f;
							_piezas.Add(dintel);
							_esDintel.Add(dintel);
						}

						// Umbral/rampa transitable para poder caminar dentro del edificio dañado aunque la calle tenga pendiente
						CrearUmbralEntradaDestructible(mid2, outNormal, wallBasis, anchoV, pisoBaseY);

						// Si este edificio no tenía interior activo cargado, instanciar puerta real interactiva en el vano
						// para evitar vanos vacíos fantasma en fachadas convertidas a destructible.
						if (crearPuertasFaltantes)
						{
							var puertaDest = new PuertaInteractiva();
							AddChild(puertaDest);
							Vector3 posPuerta = new Vector3(mid2.X, pisoBaseY, mid2.Y) - outNormal * (grosor * 0.5f);
							puertaDest.Inicializar(registro.Id, 500 + i * 10 + dIdx, v.tipoP, posPuerta, wallBasis, anchoV, v.hVano, false, _mundo?.Interiores);
							_puertasPropias.Add(puertaDest);
						}

						dIdx++;
						uCur = v.uB;
					}
					if (uCur < largo - 0.24f) EmitirFranjaPared(uCur, largo);
				}
			}

			// 1B-2. Tabiques interiores (cuartos reales al abrir brecha o entrar por la puerta, respetando hueco vertical)
			float anchoB = registro.MaxX - registro.MinX;
			float largoB = registro.MaxZ - registro.MinZ;
			if (registro.Area >= 34.0f && (anchoB >= 6.2f || largoB >= 6.2f))
			{
				GenerarTabiquesInterioresPiso(fp, registro, piso, yCentroTabique, altoTabique, huecoInterior, matLosa, matDanado, colConcreto);
			}

			_capacidadInicialPorPiso[piso] = Mathf.Max(1.0f, pesoPiso);

			// 1C. Losa de entrepiso / Platabanda superior (recortando el hueco exacto de escalera/ascensor si existía interior!)
			bool esTecho = (piso == pisos - 1);
			float slabY = esTecho ? registro.TopY : yTopPiso;
			Material matSlab = esTecho ? matTecho : matLosa;
			Color colSlab = esTecho ? new Color(0.42f, 0.40f, 0.38f) : new Color(0.56f, 0.55f, 0.53f);

			var rt = registro.RoofTris;
			int idxLosa = 0;
			for (int t = 0; t + 2 < rt.Length; t += 3)
			{
				Vector2 a = fp[rt[t]];
				Vector2 b = fp[rt[t + 1]];
				Vector2 c = fp[rt[t + 2]];

				bool recortarHueco = huecoInterior.Existe && !(esTecho && Mundo.TieneTechoInclinado(registro));
				if (recortarHueco)
				{
					var subTris = EdificioInterior.RecortarTrianguloContraHueco(
						a, b, c, huecoInterior.MinX, huecoInterior.MaxX, huecoInterior.MinZ, huecoInterior.MaxZ);
					foreach (var st in subTris)
					{
						float areaSub = 0.5f * Mathf.Abs((st.b.X - st.a.X) * (st.c.Y - st.a.Y) - (st.c.X - st.a.X) * (st.b.Y - st.a.Y));
						if (areaSub < 0.35f) continue;
						var losaSub = CrearPiezaLosaTriangular(
							$"Losa_P{piso}_{idxLosa++}",
							piso,
							st.a, st.b, st.c,
							slabY,
							grosor: 0.24f,
							hpMax: esTecho ? 780.0f : 900.0f,
							matSlab,
							matColumnaDanada,
							colSlab
						);
						_piezas.Add(losaSub);
						_triLosa[losaSub] = (st.a, st.b, st.c, areaSub);
					}
				}
				else
				{
					// Ignorar triángulos minúsculos degenerados
					float areaTri = 0.5f * Mathf.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
					if (areaTri < 0.8f) continue;

					var losa = CrearPiezaLosaTriangular(
						$"Losa_P{piso}_{idxLosa++}",
						piso,
						a, b, c,
						slabY,
						grosor: 0.24f,
						hpMax: esTecho ? 780.0f : 900.0f,
						matSlab,
						matColumnaDanada,
						colSlab
					);
					_piezas.Add(losa);
					_triLosa[losa] = (a, b, c, areaTri);
				}
			}
		}

		_totalAristasP0 = aristasConParedP0.Count;
	}

	private void CrearUmbralEntradaDestructible(Vector2 posExteriorXZ, Vector3 outNormal, Basis wallBasis, float ancho, float yPiso)
	{
		if (_mundo == null || EdificioInterior.EsEdificioMinasGrill(Registro)) return;
		Vector2 puntoAfuera = posExteriorXZ + new Vector2(outNormal.X, outNormal.Z) * 0.95f;
		float yCalle = _mundo.ObtenerAlturaSuelo(puntoAfuera.X, puntoAfuera.Y);
		float diff = yPiso - yCalle;
		if (diff < 0.08f || diff > 2.85f) return;

		// Bloque de rampa macizo anclado al suelo (sin hueco inferior para que ningún NPC quede atrapado debajo)
		float largoRampa = Mathf.Clamp(diff * 2.45f, 0.85f, 3.60f);
		float angPitch = Mathf.Atan2(diff, largoRampa);
		float grosorMacizo = Mathf.Max(0.42f, diff + 0.35f);
		Vector3 centroSuperficie = new Vector3(posExteriorXZ.X, yPiso - diff * 0.5f, posExteriorXZ.Y) + outNormal * (largoRampa * 0.5f);
		Basis rotRampa = wallBasis * Basis.FromEuler(new Vector3(-angPitch, 0.0f, 0.0f));
		Vector3 centroBloque = centroSuperficie - rotRampa.Y * (grosorMacizo * 0.5f);

		var rampa = new StaticBody3D
		{
			Name = "UmbralEntradaDest",
			Transform = new Transform3D(rotRampa, centroBloque)
		};
		rampa.SetMeta("is_road_surface", true);

		Vector3 tam = new Vector3(ancho + 0.22f, grosorMacizo, largoRampa + 0.14f);
		rampa.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tam },
			MaterialOverride = BibliotecaInteriores.MatUmbralConcreto,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		rampa.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tam } });
		AddChild(rampa);
		_cimientosEstaticos.Add(rampa);
	}

	private void GenerarTabiquesInterioresPiso(
		Vector2[] fp,
		Mundo.EdificioRegistro reg,
		int piso,
		float yCentro,
		float altoPanel,
		EdificioInterior.HuecoVertical hueco,
		Material matInterior,
		Material matDanado,
		Color colInterior)
	{
		float cx = reg.CentroXZ.X;
		float cz = reg.CentroXZ.Y;
		float anchoX = reg.MaxX - reg.MinX;
		float anchoZ = reg.MaxZ - reg.MinZ;

		// Dividir a lo largo del eje más corto, dejando abertura de puerta central (~1.5m)
		bool dividirEnX = anchoX >= anchoZ;
		float span = (dividirEnX ? anchoZ : anchoX) * 0.60f;
		if (span < 3.6f) return;

		float mitad = span * 0.5f;
		float puertaMedia = 0.78f;
		float largoAla = Mathf.Max(0.8f, mitad - puertaMedia);
		Vector2 dirEje = dividirEnX ? new Vector2(0.0f, 1.0f) : new Vector2(1.0f, 0.0f);

		bool ejeEscX = hueco.Existe && ((hueco.MaxX - hueco.MinX) >= (hueco.MaxZ - hueco.MinZ));
		float exMinX = hueco.MinX - (ejeEscX ? 2.15f : 1.05f) - 0.16f;
		float exMaxX = hueco.MaxX + (ejeEscX ? 2.15f : 1.05f) + 0.16f;
		float exMinZ = hueco.MinZ - (ejeEscX ? 1.05f : 2.15f) - 0.16f;
		float exMaxZ = hueco.MaxZ + (ejeEscX ? 1.05f : 2.15f) + 0.16f;

		for (int lado = -1; lado <= 1; lado += 2)
		{
			// Recorrer el ala en pasos finos (0.15m) para recortar limpiamente antes de llegar a fachada cóncava o escalera
			float uStart = puertaMedia;
			float uEnd = puertaMedia + largoAla;
			float uMaxValido = uStart;
			for (float u = uStart + 0.15f; u <= uEnd + 0.01f; u += 0.15f)
			{
				float uTest = Mathf.Min(u, uEnd);
				Vector2 pTest = new Vector2(cx, cz) + dirEje * (lado * uTest);
				if (!PuntoEnPoligono(pTest, fp)) break;
				if (hueco.Existe && pTest.X > exMinX && pTest.X < exMaxX && pTest.Y > exMinZ && pTest.Y < exMaxZ) break;
				uMaxValido = uTest;
			}
			float largoReal = uMaxValido - uStart;
			if (largoReal < 0.80f) continue;

			Vector2 ext1 = new Vector2(cx, cz) + dirEje * (lado * uStart);
			Vector2 ext2 = new Vector2(cx, cz) + dirEje * (lado * uMaxValido);
			Vector2 pt = (ext1 + ext2) * 0.5f;
			if (!PuntoEnPoligono(pt, fp) || !PuntoEnPoligono(ext1, fp) || !PuntoEnPoligono(ext2, fp)) continue;

			// Prueba geométrica EXACTA segmento-vs-AABB: jamás atravesar hueco de escalera/ascensor ni desembarcos!
			if (hueco.Existe && EdificioInterior.SegmentoIntersectaAabb2D(ext1, ext2, exMinX, exMaxX, exMinZ, exMaxZ))
			{
				continue;
			}

			// Prueba geométrica EXACTA segmento-vs-perímetro: jamás atravesar paredes exteriores en edificios cóncavos!
			float segMinX = Mathf.Min(ext1.X, ext2.X) - 0.12f;
			float segMaxX = Mathf.Max(ext1.X, ext2.X) + 0.12f;
			float segMinZ = Mathf.Min(ext1.Y, ext2.Y) - 0.12f;
			float segMaxZ = Mathf.Max(ext1.Y, ext2.Y) + 0.12f;
			bool cruzaPerimetro = false;
			int nFp = fp.Length;
			for (int e = 0; e < nFp; e++)
			{
				if (EdificioInterior.SegmentoIntersectaAabb2D(fp[e], fp[(e + 1) % nFp], segMinX, segMaxX, segMinZ, segMaxZ))
				{
					cruzaPerimetro = true;
					break;
				}
			}
			if (cruzaPerimetro) continue;

			Vector3 tam = dividirEnX
				? new Vector3(0.20f, altoPanel - 0.04f, largoReal)
				: new Vector3(largoReal, altoPanel - 0.04f, 0.20f);

			var tabique = CrearPiezaCaja(
				$"Tabique_P{piso}_{(lado < 0 ? "A" : "B")}",
				TipoPiezaEstructural.Pared,
				piso,
				new Vector3(pt.X, yCentro, pt.Y),
				Basis.Identity,
				tam,
				hpMax: 240.0f,
				matInterior,
				matDanado,
				colInterior
			);
			_piezas.Add(tabique);
		}
	}

	private static bool PuntoEnPoligono(Vector2 p, Vector2[] poly)
	{
		bool dentro = false;
		int n = poly.Length;
		for (int i = 0, j = n - 1; i < n; j = i++)
		{
			bool condY = (poly[i].Y > p.Y) != (poly[j].Y > p.Y);
			if (condY)
			{
				float xInt = (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / ((poly[j].Y - poly[i].Y) + 1e-6f) + poly[i].X;
				if (p.X < xInt) dentro = !dentro;
			}
		}
		return dentro;
	}

	private void CrearPisoBaseInterior(Vector2[] fp, int[] roofTris, float yBase, float yCimientoBot, float signCW, Material matPiso)
	{
		if (roofTris == null || roofTris.Length < 3) return;
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		var caras = new List<Vector3>(roofTris.Length + fp.Length * 6);

		for (int i = 0; i + 2 < roofTris.Length; i += 3)
		{
			Vector2 a = fp[roofTris[i]];
			Vector2 b = fp[roofTris[i + 1]];
			Vector2 c = fp[roofTris[i + 2]];
			Vector3 va = new Vector3(a.X, yBase, a.Y);
			Vector3 vb = new Vector3(b.X, yBase, b.Y);
			Vector3 vc = new Vector3(c.X, yBase, c.Y);

			st.SetNormal(Vector3.Up); st.AddVertex(va);
			st.SetNormal(Vector3.Up); st.AddVertex(vb);
			st.SetNormal(Vector3.Up); st.AddVertex(vc);

			caras.Add(va); caras.Add(vb); caras.Add(vc);
		}

		// Faldón macizo de cimentación hacia el terreno en pendientes (impide meterse debajo de la placa base en calles inclinadas)
		if (yBase - yCimientoBot > 0.12f)
		{
			int n = fp.Length;
			for (int i = 0; i < n; i++)
			{
				Vector2 p0 = fp[i];
				Vector2 p1 = fp[(i + 1) % n];
				Vector2 d = p1 - p0;
				float len = d.Length();
				if (len < 0.05f) continue;
				Vector3 nOut = new Vector3(d.Y * signCW / len, 0.0f, -d.X * signCW / len);
				Vector3 t0 = new Vector3(p0.X, yBase, p0.Y);
				Vector3 t1 = new Vector3(p1.X, yBase, p1.Y);
				Vector3 b0 = new Vector3(p0.X, yCimientoBot, p0.Y);
				Vector3 b1 = new Vector3(p1.X, yCimientoBot, p1.Y);

				st.SetNormal(nOut); st.AddVertex(t1);
				st.SetNormal(nOut); st.AddVertex(t0);
				st.SetNormal(nOut); st.AddVertex(b0);
				st.SetNormal(nOut); st.AddVertex(t1);
				st.SetNormal(nOut); st.AddVertex(b0);
				st.SetNormal(nOut); st.AddVertex(b1);

				caras.Add(t1); caras.Add(t0); caras.Add(b0);
				caras.Add(t1); caras.Add(b0); caras.Add(b1);
			}
		}
		if (caras.Count < 3) return;

		var body = new StaticBody3D { Name = "PisoBase" };
		body.SetMeta("destructible_building_id", Registro.Id);
		body.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = matPiso, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
		shape.SetFaces(caras.ToArray());
		body.AddChild(new CollisionShape3D { Shape = shape });
		AddChild(body);
		_cimientosEstaticos.Add(body);
	}

	private PiezaEstructural CrearPiezaConMalla(
		string nombre,
		TipoPiezaEstructural tipo,
		int piso,
		Vector3 posicion,
		Basis rotacion,
		Vector3 tamano,
		Mesh malla,
		float hpMax,
		Material matNormal,
		Material matDanado,
		Color colorBase)
	{
		var pieza = new PiezaEstructural
		{
			Name = nombre,
			EdificioPadre = this,
			Tipo = tipo,
			Piso = piso,
			Hp = hpMax,
			HpMax = hpMax,
			TamanoAprox = tamano,
			ColorBase = colorBase,
			MaterialDanado = matDanado,
			Transform = new Transform3D(rotacion, posicion)
		};

		var meshInst = new MeshInstance3D
		{
			Mesh = malla,
			MaterialOverride = matNormal,
			CastShadow = _esGpuIntegrada ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
			VisibilityRangeEnd = _esMovil ? 135.0f : (_esGpuIntegrada ? 210.0f : 0.0f)
		};
		pieza.Malla = meshInst;
		pieza.AddChild(meshInst);

		pieza.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamano } });
		AddChild(pieza);
		return pieza;
	}

	private static ArrayMesh CrearMallaPanelFachada(Vector3 tam, float u0, float u1, float flBot, float flTop, float seed, float wallLen)
	{
		float hx = tam.X * 0.5f;
		float hy = tam.Y * 0.5f;
		float hz = tam.Z * 0.5f;
		Vector2 uv2 = new Vector2(seed, wallLen);

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Cara exterior (-Z) con UVs exactos de fachada
		EmitirQuadUv(st,
			new Vector3(hx, hy, -hz), new Vector2(u1, flTop),
			new Vector3(-hx, hy, -hz), new Vector2(u0, flTop),
			new Vector3(-hx, -hy, -hz), new Vector2(u0, flBot),
			new Vector3(hx, -hy, -hz), new Vector2(u1, flBot),
			Vector3.Forward, uv2);

		// Cara interior (+Z) pared lisa
		Vector2 uvLiso = new Vector2(0.05f, flBot + 0.5f);
		EmitirQuadUv(st,
			new Vector3(-hx, hy, hz), uvLiso,
			new Vector3(hx, hy, hz), uvLiso,
			new Vector3(hx, -hy, hz), uvLiso,
			new Vector3(-hx, -hy, hz), uvLiso,
			Vector3.Back, uv2);

		// Caras laterales y top/bottom lisas
		EmitirQuadUv(st,
			new Vector3(-hx, hy, -hz), Vector2.Zero,
			new Vector3(hx, hy, -hz), Vector2.Zero,
			new Vector3(hx, hy, hz), Vector2.Zero,
			new Vector3(-hx, hy, hz), Vector2.Zero,
			Vector3.Up, uv2);

		EmitirQuadUv(st,
			new Vector3(-hx, -hy, hz), Vector2.Zero,
			new Vector3(hx, -hy, hz), Vector2.Zero,
			new Vector3(hx, -hy, -hz), Vector2.Zero,
			new Vector3(-hx, -hy, -hz), Vector2.Zero,
			Vector3.Down, uv2);

		EmitirQuadUv(st,
			new Vector3(hx, hy, hz), uvLiso,
			new Vector3(hx, hy, -hz), uvLiso,
			new Vector3(hx, -hy, -hz), uvLiso,
			new Vector3(hx, -hy, hz), uvLiso,
			Vector3.Right, uv2);

		EmitirQuadUv(st,
			new Vector3(-hx, hy, -hz), uvLiso,
			new Vector3(-hx, hy, hz), uvLiso,
			new Vector3(-hx, -hy, hz), uvLiso,
			new Vector3(-hx, -hy, -hz), uvLiso,
			Vector3.Left, uv2);

		return st.Commit();
	}

	private static void EmitirQuadUv(SurfaceTool st,
		Vector3 a, Vector2 uva,
		Vector3 b, Vector2 uvb,
		Vector3 c, Vector2 uvc,
		Vector3 d, Vector2 uvd,
		Vector3 normal, Vector2 uv2)
	{
		st.SetNormal(normal); st.SetUV(uva); st.SetUV2(uv2); st.AddVertex(a);
		st.SetNormal(normal); st.SetUV(uvb); st.SetUV2(uv2); st.AddVertex(b);
		st.SetNormal(normal); st.SetUV(uvc); st.SetUV2(uv2); st.AddVertex(c);

		st.SetNormal(normal); st.SetUV(uva); st.SetUV2(uv2); st.AddVertex(a);
		st.SetNormal(normal); st.SetUV(uvc); st.SetUV2(uv2); st.AddVertex(c);
		st.SetNormal(normal); st.SetUV(uvd); st.SetUV2(uv2); st.AddVertex(d);
	}

	private PiezaEstructural CrearPiezaCaja(
		string nombre,
		TipoPiezaEstructural tipo,
		int piso,
		Vector3 posicion,
		Basis rotacion,
		Vector3 tamano,
		float hpMax,
		Material matNormal,
		Material matDanado,
		Color colorBase)
	{
		var pieza = new PiezaEstructural
		{
			Name = nombre,
			EdificioPadre = this,
			Tipo = tipo,
			Piso = piso,
			Hp = hpMax,
			HpMax = hpMax,
			TamanoAprox = tamano,
			ColorBase = colorBase,
			MaterialDanado = matDanado,
			Transform = new Transform3D(rotacion, posicion)
		};

		var meshInst = new MeshInstance3D
		{
			Mesh = _gestor.MallaCuboUnitario,
			Scale = tamano,
			MaterialOverride = matNormal,
			CastShadow = _esGpuIntegrada ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
			VisibilityRangeEnd = _esMovil ? 135.0f : (_esGpuIntegrada ? 210.0f : 0.0f)
		};
		pieza.Malla = meshInst;
		pieza.AddChild(meshInst);

		var shape = new BoxShape3D { Size = tamano };
		pieza.AddChild(new CollisionShape3D { Shape = shape });

		AddChild(pieza);
		return pieza;
	}

	private PiezaEstructural CrearPiezaLosaTriangular(
		string nombre,
		int piso,
		Vector2 a, Vector2 b, Vector2 c,
		float ySuperior,
		float grosor,
		float hpMax,
		Material matNormal,
		Material matDanado,
		Color colorBase)
	{
		Vector2 cen = (a + b + c) / 3.0f;
		float halfG = grosor * 0.5f;
		Vector3 pos = new Vector3(cen.X, ySuperior - halfG, cen.Y);

		Vector3 t0 = new Vector3(a.X - cen.X, halfG, a.Y - cen.Y);
		Vector3 t1 = new Vector3(b.X - cen.X, halfG, b.Y - cen.Y);
		Vector3 t2 = new Vector3(c.X - cen.X, halfG, c.Y - cen.Y);
		Vector3 b0 = new Vector3(t0.X, -halfG, t0.Z);
		Vector3 b1 = new Vector3(t1.X, -halfG, t1.Z);
		Vector3 b2 = new Vector3(t2.X, -halfG, t2.Z);

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		// Cara superior (+Y, CW)
		EmitirTrianguloPlano(st, t0, t1, t2);
		// Cara inferior (-Y, CW visto desde abajo)
		EmitirTrianguloPlano(st, b0, b2, b1);
		// 3 bordes laterales exteriores
		EmitirQuadExterior(st, t0, t1, b0, b1);
		EmitirQuadExterior(st, t1, t2, b1, b2);
		EmitirQuadExterior(st, t2, t0, b2, b0);

		ArrayMesh mesh = st.Commit();

		float radio = Mathf.Max(
			Mathf.Max(a.DistanceTo(cen), b.DistanceTo(cen)),
			c.DistanceTo(cen)
		);

		var pieza = new PiezaEstructural
		{
			Name = nombre,
			EdificioPadre = this,
			Tipo = TipoPiezaEstructural.Losa,
			Piso = piso,
			Hp = hpMax,
			HpMax = hpMax,
			TamanoAprox = new Vector3(radio * 1.4f, grosor, radio * 1.4f),
			ColorBase = colorBase,
			MaterialDanado = matDanado,
			Position = pos
		};

		var meshInst = new MeshInstance3D
		{
			Mesh = mesh,
			MaterialOverride = matNormal,
			CastShadow = _esGpuIntegrada ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
			VisibilityRangeEnd = _esMovil ? 135.0f : (_esGpuIntegrada ? 210.0f : 0.0f)
		};
		pieza.Malla = meshInst;
		pieza.AddChild(meshInst);

		var shape = new ConvexPolygonShape3D
		{
			Points = new[] { t0, t1, t2, b0, b1, b2 }
		};
		pieza.AddChild(new CollisionShape3D { Shape = shape });

		AddChild(pieza);
		return pieza;
	}

	private static void EmitirTrianguloPlano(SurfaceTool st, Vector3 v0, Vector3 v1, Vector3 v2)
	{
		Vector3 n = (v2 - v0).Cross(v1 - v0);
		if (n.LengthSquared() < 1e-8f) return;
		n = n.Normalized();
		st.SetNormal(n); st.AddVertex(v0);
		st.SetNormal(n); st.AddVertex(v1);
		st.SetNormal(n); st.AddVertex(v2);
	}

	private static void EmitirQuadExterior(SurfaceTool st, Vector3 t0, Vector3 t1, Vector3 b0, Vector3 b1)
	{
		EmitirTrianguloPlano(st, t1, t0, b0);
		EmitirTrianguloPlano(st, t1, b0, b1);
	}

	public IReadOnlyList<PiezaEstructural> ObtenerPiezas() => _piezas;

	public bool TieneDanoReal()
	{
		if (Colapsado || _colaColapso.Count > 0) return true;
		for (int i = 0; i < _piezas.Count; i++)
		{
			var pz = _piezas[i];
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida || pz.Hp < pz.HpMax - 0.01f)
				return true;
		}
		return false;
	}

	public void NotificarPiezaDestruida(PiezaEstructural pieza, GestorDestruccion gestor)
	{
		if (pieza != null)
		{
			float radioNotif = Mathf.Max(4.2f, pieza.TamanoAprox.Length() + 1.8f);
			if (pieza.Tipo == TipoPiezaEstructural.Losa && _capacidadInicialPorPiso != null && pieza.Piso == _capacidadInicialPorPiso.Length - 1)
			{
				_mundo?.Ambientacion?.SoltarObjetosTechoEnArea(pieza.GlobalPosition, Mathf.Max(4.2f, pieza.TamanoAprox.X), gestor);
			}
			_mundo?.Interiores?.NotificarPiezaDestruida(Registro.Id, pieza.Piso, pieza.GlobalPosition, radioNotif);
		}
		EvaluarIntegridad(gestor);
	}

	private static float DistanciaPuntoASegmento2D(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 ab = b - a;
		float lenSq = ab.LengthSquared();
		if (lenSq < 1e-6f) return p.DistanceTo(a);
		float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
		return p.DistanceTo(a + ab * t);
	}

	private static bool PuntoEnTriangulo2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
	{
		float d1 = (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
		float d2 = (p.X - c.X) * (b.Y - c.Y) - (b.X - c.X) * (p.Y - c.Y);
		float d3 = (p.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (p.Y - a.Y);
		bool hasNeg = (d1 < 0.0f) || (d2 < 0.0f) || (d3 < 0.0f);
		bool hasPos = (d1 > 0.0f) || (d2 > 0.0f) || (d3 > 0.0f);
		return !(hasNeg && hasPos);
	}

	private static float DistanciaPuntoATriangulo2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
	{
		if (PuntoEnTriangulo2D(p, a, b, c)) return 0.0f;
		float d1 = DistanciaPuntoASegmento2D(p, a, b);
		float d2 = DistanciaPuntoASegmento2D(p, b, c);
		float d3 = DistanciaPuntoASegmento2D(p, c, a);
		return Mathf.Min(d1, Mathf.Min(d2, d3));
	}

	/// <summary>
	/// Evalúa la estabilidad real del edificio con propagación iterativa de gravedad:
	/// - Si un piso pierde más del 50% de su soporte o queda con <2 fachadas en PB, colapsa en cascada.
	/// - Ningún dintel, muro/columna de piso superior ni losa/platabanda puede quedar flotando sin apoyo real debajo.
	/// </summary>
	public void EvaluarIntegridad(GestorDestruccion gestor)
	{
		if (Colapsado) return;

		int pisos = _capacidadInicialPorPiso.Length;
		bool EstaViva(PiezaEstructural pz) => pz != null && IsInstanceValid(pz) && !pz.Destruida && !_enColapso.Contains(pz);

		// 1. Revisar colapso catastrófico por piso (de planta baja hacia arriba)
		float[] pesoActual = new float[pisos];
		var aristasVivasP0 = new HashSet<int>();
		foreach (var pz in _piezas)
		{
			if (!EstaViva(pz)) continue;
			if (pz.EsSoporte)
			{
				pesoActual[pz.Piso] += (pz.Tipo == TipoPiezaEstructural.Columna) ? 2.2f : 1.0f;
				if (pz.Piso == 0 && _aristaPorPiezaP0.TryGetValue(pz, out int idxArista))
				{
					aristasVivasP0.Add(idxArista);
				}
			}
		}

		int pisoColapsoBase = -1;
		for (int p = 0; p < pisos; p++)
		{
			if (_pisoColapsado[p]) continue;
			float ratio = pesoActual[p] / _capacidadInicialPorPiso[p];
			bool fachadaSola = (p == 0 && _totalAristasP0 >= 2 && aristasVivasP0.Count < 2);
			if (ratio < 0.50f || fachadaSola)
			{
				pisoColapsoBase = p;
				break;
			}
		}

		if (pisoColapsoBase >= 0)
		{
			DesencadenarDerrumbeDesdePiso(pisoColapsoBase, gestor);
			return;
		}

		// 2. Propagación iterativa de estabilidad física (dinteles, paredes/columnas de pisos altos y losas)
		for (int iter = 0; iter < 6; iter++)
		{
			var soportesPorPiso = new List<PiezaEstructural>[pisos];
			var losasPorPiso = new List<PiezaEstructural>[pisos];
			for (int p = 0; p < pisos; p++)
			{
				soportesPorPiso[p] = new List<PiezaEstructural>();
				losasPorPiso[p] = new List<PiezaEstructural>();
			}

			foreach (var pz in _piezas)
			{
				if (!EstaViva(pz)) continue;
				if (pz.EsSoporte && !_esDintel.Contains(pz))
				{
					soportesPorPiso[pz.Piso].Add(pz);
				}
				else if (pz.Tipo == TipoPiezaEstructural.Losa)
				{
					losasPorPiso[pz.Piso].Add(pz);
				}
			}

			bool huboColapso = false;

			// 2A. Dinteles (colgados sobre puertas): requieren al menos un muro/columna real adyacente
			foreach (var pz in _piezas)
			{
				if (!EstaViva(pz) || !_esDintel.Contains(pz)) continue;
				Vector2 dxz = new Vector2(pz.GlobalPosition.X, pz.GlobalPosition.Z);
				float alcance = pz.TamanoAprox.X * 0.5f + 1.35f;
				float alcanceSq = alcance * alcance;
				bool apoyado = false;
				foreach (var sop in soportesPorPiso[pz.Piso])
				{
					Vector2 sxz = new Vector2(sop.GlobalPosition.X, sop.GlobalPosition.Z);
					float margenSop = Mathf.Max(sop.TamanoAprox.X, sop.TamanoAprox.Z) * 0.5f;
					float lim = alcance + margenSop;
					if (dxz.DistanceSquaredTo(sxz) <= lim * lim) { apoyado = true; break; }
				}
				if (!apoyado)
				{
					EncolarColapso(pz, 0.04f, new Vector3(0.0f, -2.0f, 0.0f));
					huboColapso = true;
				}
			}

			// 2B. Paredes y columnas en pisos superiores (piso >= 1): requieren apoyo en piso - 1 debajo
			foreach (var pz in _piezas)
			{
				if (!EstaViva(pz) || !pz.EsSoporte || pz.Piso <= 0) continue;
				Vector2 pxz = new Vector2(pz.GlobalPosition.X, pz.GlobalPosition.Z);
				float margenP = Mathf.Max(pz.TamanoAprox.X, pz.TamanoAprox.Z) * 0.5f;
				bool apoyado = false;

				foreach (var sopInf in soportesPorPiso[pz.Piso - 1])
				{
					Vector2 sxz = new Vector2(sopInf.GlobalPosition.X, sopInf.GlobalPosition.Z);
					float lim = margenP + Mathf.Max(sopInf.TamanoAprox.X, sopInf.TamanoAprox.Z) * 0.5f + 0.95f;
					if (pxz.DistanceSquaredTo(sxz) <= lim * lim) { apoyado = true; break; }
				}
				if (!apoyado)
				{
					foreach (var losaInf in losasPorPiso[pz.Piso - 1])
					{
						if (_triLosa.TryGetValue(losaInf, out var tri))
						{
							if (DistanciaPuntoATriangulo2D(pxz, tri.a, tri.b, tri.c) <= margenP + 0.45f)
							{
								apoyado = true;
								break;
							}
						}
					}
				}

				if (!apoyado)
				{
					EncolarColapso(pz, 0.05f + iter * 0.03f, new Vector3((float)GD.RandRange(-1.2, 1.2), -2.2f, (float)GD.RandRange(-1.2, 1.2)));
					huboColapso = true;
				}
			}

			// 2C. Losas y platabandas: comprobar distancia exacta a su huella triangular real
			foreach (var pz in _piezas)
			{
				if (!EstaViva(pz) || pz.Tipo != TipoPiezaEstructural.Losa) continue;

				int soportesTocando = 0;
				float maxDistVertASoporte = 0.0f;

				if (_triLosa.TryGetValue(pz, out var tri))
				{
					float minA = float.MaxValue, minB = float.MaxValue, minC = float.MaxValue;
					foreach (var sop in soportesPorPiso[pz.Piso])
					{
						Vector2 sxz = new Vector2(sop.GlobalPosition.X, sop.GlobalPosition.Z);
						float halfSop = Mathf.Max(sop.TamanoAprox.X, sop.TamanoAprox.Z) * 0.5f;
						float dTri = DistanciaPuntoATriangulo2D(sxz, tri.a, tri.b, tri.c) - halfSop;
						if (dTri <= 1.25f) soportesTocando++;

						float da = Mathf.Max(0.0f, sxz.DistanceTo(tri.a) - halfSop);
						float db = Mathf.Max(0.0f, sxz.DistanceTo(tri.b) - halfSop);
						float dc = Mathf.Max(0.0f, sxz.DistanceTo(tri.c) - halfSop);
						if (da < minA) minA = da;
						if (db < minB) minB = db;
						if (dc < minC) minC = dc;
					}
					maxDistVertASoporte = Mathf.Max(minA, Mathf.Max(minB, minC));

					// Sin ningún muro/columna tocando la losa, o voladizo enorme (> 4.8m sin apoyo) con un solo punto tocando -> cae!
					bool colapsaLosa = (soportesTocando == 0) || (tri.area > 9.0f && soportesTocando <= 1 && maxDistVertASoporte > 4.8f);
					if (colapsaLosa)
					{
						if (pz.Piso == pisos - 1)
						{
							_mundo?.Ambientacion?.SoltarObjetosTechoEnArea(pz.GlobalPosition, Mathf.Max(4.2f, pz.TamanoAprox.X), gestor);
						}
						_mundo?.Interiores?.NotificarPiezaDestruida(Registro.Id, pz.Piso, pz.GlobalPosition, Mathf.Max(4.5f, pz.TamanoAprox.X + 1.5f));
						EncolarColapso(pz, 0.04f + iter * 0.03f, new Vector3((float)GD.RandRange(-0.9, 0.9), -2.4f, (float)GD.RandRange(-0.9, 0.9)));
						huboColapso = true;
					}
				}
				else
				{
					Vector2 lxz = new Vector2(pz.GlobalPosition.X, pz.GlobalPosition.Z);
					float radioSq = 3.2f * 3.2f;
					foreach (var sop in soportesPorPiso[pz.Piso])
					{
						Vector2 sxz = new Vector2(sop.GlobalPosition.X, sop.GlobalPosition.Z);
						if (lxz.DistanceSquaredTo(sxz) <= radioSq) { soportesTocando++; break; }
					}
					if (soportesTocando == 0)
					{
						if (pz.Piso == pisos - 1)
						{
							_mundo?.Ambientacion?.SoltarObjetosTechoEnArea(pz.GlobalPosition, Mathf.Max(4.2f, pz.TamanoAprox.X), gestor);
						}
						_mundo?.Interiores?.NotificarPiezaDestruida(Registro.Id, pz.Piso, pz.GlobalPosition, Mathf.Max(4.5f, pz.TamanoAprox.X + 1.5f));
						EncolarColapso(pz, 0.04f, new Vector3(0.0f, -2.4f, 0.0f));
						huboColapso = true;
					}
				}
			}

			if (!huboColapso) break;
		}
	}

	private void DesencadenarDerrumbeDesdePiso(int pisoBase, GestorDestruccion gestor)
	{
		for (int p = pisoBase; p < _pisoColapsado.Length; p++)
		{
			_pisoColapsado[p] = true;
		}

		if (pisoBase == 0 && !Colapsado)
		{
			Colapsado = true;
			// Retirar PisoBase, cimientos de vano y rampas al derrumbarse PB: jamás dejar planchas grises flotando sobre calles con pendiente!
			for (int c = _cimientosEstaticos.Count - 1; c >= 0; c--)
			{
				var cim = _cimientosEstaticos[c];
				if (cim != null && IsInstanceValid(cim))
				{
					cim.QueueFree();
				}
			}
			_cimientosEstaticos.Clear();
			_mundo?.RegistrarEdificioDerrumbado(Registro);
		}

		Vector3 centroEdificio = new Vector3(Registro.CentroXZ.X, Registro.BaseY + 2.0f, Registro.CentroXZ.Y);
		gestor?.NotificarDerrumbeEstructural(centroEdificio, Registro.Pisos);
		int pisoInteriorBase = (pisoBase == 0)
			? 0
			: Mathf.FloorToInt(pisoBase * ((float)Math.Max(1, Registro.Pisos) / Math.Max(1, _capacidadInicialPorPiso.Length)));
		_mundo?.Interiores?.NotificarColapsoPiso(Registro.Id, pisoInteriorBase);
		_mundo?.Ambientacion?.SoltarObjetosTechoEnEdificio(Registro, gestor);

		if (pisoBase == 0)
		{
			for (int i = _puertasPropias.Count - 1; i >= 0; i--)
			{
				var pu = _puertasPropias[i];
				if (pu != null && IsInstanceValid(pu) && !pu.Arrancada)
				{
					Vector3 impP = new Vector3((float)GD.RandRange(-5.5, 5.5), 1.8f, (float)GD.RandRange(-5.5, 5.5));
					pu.ArrancarDeBisagras(impP, gestor);
				}
				_puertasPropias.RemoveAt(i);
			}
		}

		int contador = 0;
		foreach (var pz in _piezas)
		{
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida) continue;
			if (pz.Piso < pisoBase) continue;

			// Cascada progresiva por piso (planta baja cae primero, pisos altos caen 0.08s..0.38s después)
			float retardo = (pz.Piso - pisoBase) * 0.11f + (contador % 7) * 0.035f;
			Vector3 haciaAfuera = (pz.GlobalPosition - centroEdificio);
			haciaAfuera.Y = 0.0f;
			if (haciaAfuera.LengthSquared() > 0.01f) haciaAfuera = haciaAfuera.Normalized();

			Vector3 empuje = haciaAfuera * (float)GD.RandRange(1.2, 3.8) + Vector3.Down * 2.2f;
			EncolarColapso(pz, retardo, empuje);
			contador++;
		}
	}

	public void AplicarExplosionAPuertasPropias(Vector3 centro, float radio, float danoMax, float fuerzaImpulso, GestorDestruccion gestor)
	{
		if (_puertasPropias.Count == 0) return;
		float rEff = radio + 1.6f;
		float rSq = rEff * rEff;
		for (int i = _puertasPropias.Count - 1; i >= 0; i--)
		{
			var p = _puertasPropias[i];
			if (p == null || !IsInstanceValid(p) || p.Arrancada)
			{
				_puertasPropias.RemoveAt(i);
				continue;
			}
			Vector3 d = p.CentroVanoWorld - centro;
			float dSq = d.LengthSquared();
			if (dSq > rSq) continue;
			float dist = Mathf.Max(0.35f, Mathf.Sqrt(dSq));
			float falloff = Mathf.Clamp(1.0f - (dist / rEff), 0.15f, 1.0f);
			Vector3 dir = dist > 0.05f ? (d / dist) : Vector3.Up;
			if (p.RecibirDano(danoMax * (0.45f + 0.55f * falloff), centro, (dir + Vector3.Up * 0.35f).Normalized() * (fuerzaImpulso * (0.45f + 0.55f * falloff)), gestor))
			{
				_puertasPropias.RemoveAt(i);
			}
		}
	}

	public void ForzarDerrumbePorTerremoto(GestorDestruccion gestor)
	{
		if (Colapsado) return;
		DesencadenarDerrumbeDesdePiso(0, gestor);
	}

	/// <summary>
	/// Prepara el edificio completo para ser tragado (parcial o totalmente) por la grieta abierta del terremoto:
	/// retira cimientos estáticos y puertas sueltas, PERO CONSERVA colisión sólida (Layer=1) en todas sus piezas
	/// para que el jugador y vehículos puedan pararse/trepar sobre techos y muros hundidos sin atravesarlos jamás.
	/// </summary>
	public void PrepararParaTragarPorTerremoto()
	{
		for (int c = _cimientosEstaticos.Count - 1; c >= 0; c--)
		{
			var cim = _cimientosEstaticos[c];
			if (cim != null && IsInstanceValid(cim)) cim.QueueFree();
		}
		_cimientosEstaticos.Clear();
		foreach (var pz in _piezas)
		{
			if (pz == null || !IsInstanceValid(pz)) continue;
			pz.CollisionLayer = 1;
			pz.CollisionMask = 1;
		}
		for (int i = _puertasPropias.Count - 1; i >= 0; i--)
		{
			var pu = _puertasPropias[i];
			if (pu != null && IsInstanceValid(pu))
			{
				pu.QueueFree();
			}
		}
		_puertasPropias.Clear();
	}

	/// <summary>
	/// Sincroniza en Jolt Physics la transformación real de todas las piezas tras hundir/inclinar el edificio.
	/// </summary>
	public void SincronizarColisionPiezasJolt()
	{
		foreach (var pz in _piezas)
		{
			if (pz == null || !IsInstanceValid(pz) || pz.Destruida) continue;
			Rid rid = pz.GetRid();
			if (rid.IsValid)
			{
				PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.Transform, pz.GlobalTransform);
			}
		}
	}

	private void EncolarColapso(PiezaEstructural pz, float retardo, Vector3 empuje)
	{
		if (!_enColapso.Add(pz)) return;
		_colaColapso.Add(new ColapsoPendiente
		{
			Pieza = pz,
			TiempoRestante = retardo,
			Empuje = empuje
		});
		SetProcess(true);
	}

	public override void _Process(double delta)
	{
		if (_colaColapso.Count == 0)
		{
			if (Colapsado)
			{
				_piezas.RemoveAll(p => p == null || !IsInstanceValid(p) || p.Destruida);
			}
			SetProcess(false);
			return;
		}

		float dt = (float)delta;
		bool esMovilCol = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		int maxDespFrame = esMovilCol ? 4 : int.MaxValue;
		int despEsteFrame = 0;
		for (int i = _colaColapso.Count - 1; i >= 0; i--)
		{
			var item = _colaColapso[i];
			item.TiempoRestante -= dt;
			if (item.TiempoRestante <= 0.0f)
			{
				if (despEsteFrame >= maxDespFrame)
				{
					_colaColapso[i] = item;
					continue;
				}
				_colaColapso.RemoveAt(i);
				if (item.Pieza != null && IsInstanceValid(item.Pieza) && !item.Pieza.Destruida)
				{
					item.Pieza.DesprenderPorColapso(_gestor, item.Empuje);
					despEsteFrame++;
				}
			}
			else
			{
				_colaColapso[i] = item;
			}
		}
	}
}

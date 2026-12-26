using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Hitos arquitectónicos fotorrealistas de La Coromoto / Sector 5 construidos con fotos reales:
/// 1) Iglesia Nuestra Señora de Coromoto (fachada real con frontón triangular, cruz, pendón jubilar,
///    rampa con balaustrada blanca y muro perimetral blanco con rejas negras sobre Calle Colón).
/// 2) Panadería Pastelería Charcutería "La Nueva Mansión del Trigo IV, C.A." (marquesina inclinada
///    de tejas rojas con letras doradas en esquina, zócalo de piedra laja PBR, marcos verdes, banner
///    navideño de Pan de Jamón, reductores amarillos en paso peatonal y Rigo Licorería Sports Bar al costado).
/// 3) Cuadra real de Calle Aragua junto a la Panadería y Casa #70 (casa 2 plantas con santamaría azul
///    y balcón abierto, muro blanco con portón negro, fachada verde menta con portón/puerta blancos,
///    respetando intacta la puerta interactiva de Casa #70).
/// 4) FETRARAGUA (Salón de Eventos con franjas azul/blanco, marquesina blanca de eventos, edificio Sur
///    planta baja azul eléctrico + pisos superiores crema, cerco de malla ciclón y valla real
///    "SALÓN DE EVENTOS FETRARAGUA") + Muro perimetral blanco desgastado con ladrillo expuesto y puerta
///    azul con cartel "SE VENDE TERRENO" de la parcela vecina al Sur de Fetraragua.
/// 5) Casa rosada con portón blanco de ventanas romboidales en la esquina frente a la Iglesia (Calle Málaga).
/// </summary>
public partial class HitosCoromotoManager : Node3D
{
	private Mundo _mundo;
	private bool _esMovil;
	private float _visHito;
	private float _visDetalle;

	private readonly List<(Mundo.EdificioRegistro Reg, Node3D Nodo)> _vinculosEdificio = new();
	private readonly Dictionary<string, Texture2D> _cacheTex = new();
	private float _acumCheckDestruccion = 0.0f;

	public void Inicializar(Mundo mundo, bool esMovil)
	{
		_mundo = mundo;
		_esMovil = esMovil;
		Name = "HitosCoromoto_Reales";
		_vinculosEdificio.Clear();

		bool esIntegrada = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		_visHito = _esMovil ? 210.0f : (esIntegrada ? 300.0f : 520.0f);
		_visDetalle = _esMovil ? 120.0f : (esIntegrada ? 180.0f : 320.0f);

		ConstruirIglesiaCoromoto();
		ConstruirCasaRosadaEsquinaIglesia();
		ConstruirMuroCasaSeVende();
		ConstruirFetraragua();
		ConstruirCuadraCalleAragua();

		TelemetriaLive.Info("HITOS", $"Hitos fotorrealistas construidos ({_vinculosEdificio.Count} fachadas vinculadas a destrucción).");
	}

	public override void _Process(double delta)
	{
		_acumCheckDestruccion += (float)delta;
		if (_acumCheckDestruccion < 0.45f) return;
		_acumCheckDestruccion = 0.0f;

		for (int i = _vinculosEdificio.Count - 1; i >= 0; i--)
		{
			var (reg, nodo) = _vinculosEdificio[i];
			if (nodo == null || !IsInstanceValid(nodo))
			{
				_vinculosEdificio.RemoveAt(i);
				continue;
			}
			if (reg != null && reg.Destruido)
			{
				nodo.Visible = false;
				_vinculosEdificio.RemoveAt(i);
			}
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
			if (d2 < mejorD2)
			{
				mejorD2 = d2;
				mejor = ed;
			}
		}
		return mejor;
	}

	private Texture2D CargarTex(string archivo)
	{
		if (_cacheTex.TryGetValue(archivo, out var hit)) return hit;
		string resPath = $"res://texturas_hitos/{archivo}";
		Texture2D tex = null;
		if (ResourceLoader.Exists(resPath))
		{
			tex = ResourceLoader.Load<Texture2D>(resPath);
		}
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
			if (nTex != null)
			{
				mat.NormalEnabled = true;
				mat.NormalTexture = nTex;
				mat.NormalScale = 1.15f;
			}
		}
		if (uvScale.HasValue)
		{
			mat.Uv1Scale = uvScale.Value;
		}
		return mat;
	}

	private static StandardMaterial3D CrearMatColor(Color col, float roughness = 0.85f, float metallic = 0.0f, bool doubleSided = false)
	{
		return new StandardMaterial3D
		{
			AlbedoColor = col,
			Roughness = roughness,
			Metallic = metallic,
			CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
		};
	}

	/// <summary>
	/// Crea un panel vertical mirando hacia outNormal (sin espejar el texto: u=0 izquierda del observador, u=1 derecha).
	/// </summary>
	private MeshInstance3D CrearPanelMuro(
		Node3D padre,
		string nombre,
		Vector3 centroBase,
		Vector3 outNormal,
		float ancho,
		float alto,
		Material mat,
		float visEnd,
		float tiltXRad = 0.0f,
		bool sombras = false)
	{
		Vector3 n = new Vector3(outNormal.X, 0.0f, outNormal.Z).Normalized();
		Vector3 right = Vector3.Up.Cross(n).Normalized();
		Basis basis = new Basis(right, Vector3.Up, n);
		if (Mathf.Abs(tiltXRad) > 0.0001f)
		{
			basis = basis * Basis.FromEuler(new Vector3(tiltXRad, 0.0f, 0.0f));
		}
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
		Node3D padre,
		string nombre,
		Vector3 centro,
		Basis basis,
		Vector3 tam,
		Material mat,
		float visEnd,
		bool conColision = false,
		StaticBody3D cuerpoCol = null,
		bool sombras = true)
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

	/// <summary>
	/// Encuentra la arista más alineada con dirNormalDeseada (ej. West=(-1,0), South=(0,1)) en el footprint del edificio.
	/// </summary>
	private static bool BuscarAristaPorNormal(Mundo.EdificioRegistro ed, Vector2 normalDeseada, out Vector2 pIzq, out Vector2 pDer, out Vector2 outN, out float largo)
	{
		pIzq = Vector2.Zero;
		pDer = Vector2.Zero;
		outN = normalDeseada.Normalized();
		largo = 0.0f;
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
			Vector2 a = fp[i];
			Vector2 b = fp[(i + 1) % n];
			float len = a.DistanceTo(b);
			if (len < 3.0f) continue;
			Vector2 d = (b - a) / len;
			Vector2 nOut = new Vector2(d.Y * signCW, -d.X * signCW).Normalized();
			float dot = nOut.Dot(nObj);
			if (dot < 0.70f) continue;
			float score = dot * 10.0f + len;
			if (score > mejorScore)
			{
				mejorScore = score;
				outN = nOut;
				largo = len;
				// Garantizar orden pIzq -> pDer visto desde afuera mirando el muro
				Vector3 right3 = Vector3.Up.Cross(new Vector3(nOut.X, 0.0f, nOut.Y)).Normalized();
				Vector2 right2 = new Vector2(right3.X, right3.Z);
				if ((b - a).Dot(right2) >= 0.0f) { pIzq = a; pDer = b; }
				else { pIzq = b; pDer = a; }
			}
		}
		return largo > 0.0f;
	}

	// =========================================================================
	// 1. IGLESIA NUESTRA SEÑORA DE COROMOTO (ID #36 en c=(-94.24, -15.20))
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
		float altoFachada = Mathf.Max(altoEdif + 2.35f, ancho / 1.70f); // Proporción exacta 1536x904 del frontón triangular

		// 1A. Fachada frontal real (RGBA con cielo recortado al milímetro sobre el frontón)
		var matIglesia = CrearMatTextura("iglesia_fachada_coromoto.png", roughness: 0.84f, alphaScissor: true, doubleSided: true);
		Vector3 baseFrente = new Vector3(mid2.X, ySuelo - 0.05f, mid2.Y) + outN * 0.22f;
		CrearPanelMuro(nodo, "FachadaReal_Iglesia", baseFrente, outN, ancho + 0.30f, altoFachada, matIglesia, _visHito, sombras: false);

		// 1B. Respaldo 3D gris del frontón triangular para que no sea plano al verlo de lado/dron
		var matGrisIglesia = CrearMatColor(new Color(0.56f, 0.60f, 0.64f), 0.88f);
		float hTri = altoFachada * 0.40f;
		float yBaseTri = ySuelo + altoFachada - hTri;
		for (int s = 0; s < 4; s++)
		{
			float frac = (s + 0.5f) / 4.0f;
			float wStep = ancho * (1.0f - frac * 0.82f);
			float yStep = yBaseTri + frac * hTri * 0.90f;
			CrearCaja(nodo, $"FrontonRespaldo_{s}",
				new Vector3(mid2.X, yStep, mid2.Y) - outN * 0.28f,
				basisFrente,
				new Vector3(wStep, hTri * 0.28f, 0.72f),
				matGrisIglesia, _visHito, sombras: false);
		}

		// 1C. Cruz 3D plateada/blanca en el vértice del frontón
		var matCruz = CrearMatColor(new Color(0.92f, 0.94f, 0.96f), 0.45f, 0.25f);
		Vector3 apexPos = new Vector3(mid2.X, ySuelo + altoFachada - 0.20f, mid2.Y) + outN * 0.16f;
		CrearCaja(nodo, "CruzV", apexPos + Vector3.Up * 0.75f, basisFrente, new Vector3(0.18f, 1.65f, 0.14f), matCruz, _visHito, sombras: false);
		CrearCaja(nodo, "CruzH", apexPos + Vector3.Up * 1.12f, basisFrente, new Vector3(0.95f, 0.18f, 0.14f), matCruz, _visHito, sombras: false);

		// 1D. Rampa de concreto de acceso central con balaustradas blancas (Foto #01)
		var matConcreto = CrearMatColor(new Color(0.72f, 0.72f, 0.70f), 0.90f);
		var matBalaustre = CrearMatColor(new Color(0.90f, 0.90f, 0.88f), 0.82f);
		var matHierro = CrearMatColor(new Color(0.10f, 0.11f, 0.13f), 0.55f, 0.45f);

		float largoRampa = 8.4f;
		float anchoRampa = 5.4f;
		Vector3 rampaInicio = new Vector3(mid2.X, ySuelo, mid2.Y) + outN * 0.4f;
		Vector3 rampaFin = rampaInicio + outN * largoRampa;
		float yFin = Suelo(rampaFin.X, rampaFin.Z);
		float yMedRampa = (ySuelo + yFin) * 0.5f;

		CrearCaja(nodo, "RampaAcceso",
			(rampaInicio + rampaFin) * 0.5f + Vector3.Up * (yMedRampa - rampaInicio.Y + 0.08f),
			basisFrente,
			new Vector3(anchoRampa, 0.24f, largoRampa),
			matConcreto, _visDetalle, conColision: true, cuerpoCol: col, sombras: false);

		// Balaustradas blancas a ambos lados de la rampa + faroles clásicos
		foreach (float lado in new[] { -1.0f, 1.0f })
		{
			Vector3 posBaranda = (rampaInicio + rampaFin) * 0.5f + right * (lado * (anchoRampa * 0.5f + 0.12f));
			posBaranda.Y = yMedRampa + 0.55f;
			CrearCaja(nodo, lado < 0 ? "BalaustradaIzq" : "BalaustradaDer",
				posBaranda, basisFrente, new Vector3(0.24f, 0.96f, largoRampa),
				matBalaustre, _visDetalle, conColision: true, cuerpoCol: col, sombras: false);
			CrearCaja(nodo, lado < 0 ? "PasamanoIzq" : "PasamanoDer",
				posBaranda + Vector3.Up * 0.50f, basisFrente, new Vector3(0.32f, 0.10f, largoRampa + 0.12f),
				matBalaustre, _visDetalle, sombras: false);

			// Farol negro junto al frente de la iglesia
			Vector3 posFarol = rampaInicio + outN * 1.4f + right * (lado * 3.25f);
			posFarol.Y = ySuelo + 1.35f;
			CrearCaja(nodo, lado < 0 ? "FarolIzq" : "FarolDer",
				posFarol, basisFrente, new Vector3(0.10f, 2.7f, 0.10f), matHierro, _visDetalle, sombras: false);
			CrearCaja(nodo, lado < 0 ? "LamparaIzq" : "LamparaDer",
				posFarol + Vector3.Up * 1.42f, basisFrente, new Vector3(0.28f, 0.38f, 0.28f),
				CrearMatColor(new Color(1.0f, 0.92f, 0.72f), 0.3f), _visDetalle, sombras: false);
		}

		// 1E. Muro perimetral blanco + rejas negras sobre Calle Colón (Fotos #02-#05)
		// Corre al Oeste del atrio (x ≈ -129.8, z de -40 a +4) con portón peatonal abierto frente a la rampa y portón vehicular al Norte
		var nodoCerco = new Node3D { Name = "CercoPerimetral_Iglesia" };
		AddChild(nodoCerco);
		var colCerco = new StaticBody3D { Name = "Col_CercoIglesia", CollisionLayer = 1, CollisionMask = 1 };
		nodoCerco.AddChild(colCerco);

		var matMuroBlanco = CrearMatColor(new Color(0.91f, 0.91f, 0.89f), 0.88f);
		float xCercoBase = mid2.X - 16.0f;
		// Segmentos [zStart, zEnd] dejando hueco peatonal (-17.3 .. -11.3) y hueco vehicular norte (-35.5 .. -29.5)
		var tramos = new (float zA, float zB)[]
		{
			(-41.5f, -35.5f),
			(-29.5f, -17.3f),
			(-11.3f,   5.5f),
		};
		foreach (var (zA, zB) in tramos)
		{
			float len = zB - zA;
			float zMid = (zA + zB) * 0.5f;
			float xMid = xCercoBase - (zMid + 15.0f) * 0.045f;
			float yC = Suelo(xMid, zMid);
			Vector3 posMuro = new Vector3(xMid, yC + 0.58f, zMid);

			// Muro inferior blanco de bloques (1.15m alto)
			CrearCaja(nodoCerco, $"MuroIglesia_{zA:F0}",
				posMuro, basisFrente, new Vector3(len, 1.18f, 0.26f),
				matMuroBlanco, _visDetalle, conColision: true, cuerpoCol: colCerco, sombras: false);

			// Travesaño superior e inferior de reja negra + pilares blancos cada ~4.2m
			CrearCaja(nodoCerco, $"RejaSup_{zA:F0}",
				posMuro + Vector3.Up * 1.12f, basisFrente, new Vector3(len, 0.07f, 0.08f),
				matHierro, _visDetalle, sombras: false);
			CrearCaja(nodoCerco, $"RejaMed_{zA:F0}",
				posMuro + Vector3.Up * 0.72f, basisFrente, new Vector3(len, 0.05f, 0.06f),
				matHierro, _visDetalle, sombras: false);

			int nPilares = Math.Max(2, Mathf.RoundToInt(len / 4.2f) + 1);
			for (int k = 0; k < nPilares; k++)
			{
				float t = k / (float)(nPilares - 1);
				float zP = Mathf.Lerp(zA, zB, t);
				float xP = xCercoBase - (zP + 15.0f) * 0.045f;
				float yP = Suelo(xP, zP);
				CrearCaja(nodoCerco, $"PilarIg_{zA:F0}_{k}",
					new Vector3(xP, yP + 1.15f, zP), basisFrente, new Vector3(0.30f, 2.30f, 0.30f),
					matMuroBlanco, _visDetalle, sombras: false);
			}
			// Barrotes verticales de la reja (espaciados 0.75m -> ligeros en móvil)
			int nBar = Math.Max(3, Mathf.RoundToInt(len / (_esMovil ? 0.95f : 0.60f)));
			for (int b = 1; b < nBar; b++)
			{
				float t = b / (float)nBar;
				float zB2 = Mathf.Lerp(zA, zB, t);
				float xB2 = xCercoBase - (zB2 + 15.0f) * 0.045f;
				float yB2 = Suelo(xB2, zB2);
				CrearCaja(nodoCerco, $"Barrote_{zA:F0}_{b}",
					new Vector3(xB2, yB2 + 1.68f, zB2), basisFrente, new Vector3(0.05f, 1.08f, 0.05f),
					matHierro, _visDetalle * 0.75f, sombras: false);
			}
		}

		// Portón negro corredizo al Norte (#04-#05)
		float zPort = -32.5f;
		float xPort = xCercoBase - (zPort + 15.0f) * 0.045f;
		float yPort = Suelo(xPort, zPort);
		CrearCaja(nodoCerco, "PortonNorteIglesia",
			new Vector3(xPort, yPort + 1.05f, zPort), basisFrente, new Vector3(5.8f, 2.10f, 0.14f),
			matHierro, _visDetalle, conColision: true, cuerpoCol: colCerco, sombras: false);
	}

	// =========================================================================
	// 2. CASA ROSADA CON PORTÓN BLANCO (Esquina Calle Málaga / Iglesia, #908, Foto #07)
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
		float ySuelo = Suelo(mid2.X, mid2.Y);
		float alto = Mathf.Clamp(reg.TopY - ySuelo, 3.6f, 4.6f);

		var matRosada = CrearMatTextura("casa_rosada_porton_blanco.jpg", roughness: 0.85f);
		CrearPanelMuro(nodo, "Fachada_CasaRosada",
			new Vector3(mid2.X, ySuelo - 0.05f, mid2.Y) + outN * 0.18f,
			outN, Mathf.Min(ancho, 15.0f), alto, matRosada, _visDetalle, sombras: false);
	}

	// =========================================================================
	// 3. MURO PERIMETRAL BLANCO DE LA PARCELA "SE VENDE TERRENO" (Al Sur de Fetraragua, Fotos #08-#10)
	// =========================================================================
	private void ConstruirMuroCasaSeVende()
	{
		// Parcela separada inmediatamente al Sur de Fetraragua sobre la acera Este de Calle Colón (z = -250 .. -220)
		var nodo = new Node3D { Name = "Hito_MuroCasaSeVende" };
		AddChild(nodo);
		var col = new StaticBody3D { Name = "Col_MuroSeVende", CollisionLayer = 1, CollisionMask = 1 };
		nodo.AddChild(col);

		// Ecuación real de Calle Colón usada en Mundo.cs + desplazamiento al borde Este de la acera (+5.5m)
		static float XAceraEsteColon(float z) => -162.9f + (z + 372.5f) * (11.4f / 149.7f) + 6.4f;

		Vector2 pNorte = new Vector2(XAceraEsteColon(-250.5f), -250.5f);
		Vector2 pSur = new Vector2(XAceraEsteColon(-220.5f), -220.5f);
		Vector2 dir2 = (pSur - pNorte).Normalized();
		Vector3 outN = new Vector3(-dir2.Y, 0.0f, dir2.X).Normalized(); // Hacia el Oeste (-X, hacia Calle Colón)
		Vector3 right = Vector3.Up.Cross(outN).Normalized();
		Basis basisMuro = new Basis(right, Vector3.Up, outN);

		var matSeVende = CrearMatTextura("muro_se_vende_puerta.jpg", roughness: 0.90f, normalArchivo: "muro_blanco_ladrillo_normal.png");
		var matBlancoLad = CrearMatTextura("muro_blanco_ladrillo_albedo.jpg", roughness: 0.92f, normalArchivo: "muro_blanco_ladrillo_normal.png");
		var matBaseMuro = CrearMatColor(new Color(0.84f, 0.83f, 0.79f), 0.92f);

		// 3 paños de 10m (total 30m): Norte (ladrillo expuesto #08) | Centro (puerta azul "SE VENDE TERRENO" #10) | Sur (ladrillo expuesto #09)
		for (int i = 0; i < 3; i++)
		{
			float t0 = i / 3.0f;
			float t1 = (i + 1) / 3.0f;
			Vector2 a = pNorte.Lerp(pSur, t0);
			Vector2 b = pNorte.Lerp(pSur, t1);
			Vector2 mid = (a + b) * 0.5f;
			float len = a.DistanceTo(b);
			float yS = Suelo(mid.X, mid.Y);
			float alto = 2.85f;

			CrearCaja(nodo, $"MuroSeVendeCuerpo_{i}",
				new Vector3(mid.X, yS + alto * 0.5f, mid.Y) - outN * 0.18f,
				basisMuro, new Vector3(len, alto, 0.34f),
				matBaseMuro, _visHito, conColision: true, cuerpoCol: col, sombras: false);

			Material matCara = (i == 1) ? matSeVende : matBlancoLad;
			CrearPanelMuro(nodo, $"MuroSeVendeCara_{i}",
				new Vector3(mid.X, yS - 0.02f, mid.Y) + outN * 0.02f,
				outN, len, alto, matCara, _visHito, sombras: false);
		}
	}

	// =========================================================================
	// 4. FETRARAGUA (Edificio Sur Azul/Crema #82 + Salón de Eventos #34 + Valla Real #16 + Cerco)
	// =========================================================================
	private void ConstruirFetraragua()
	{
		// 4A. Edificio Sur de Fetraragua (#82 en c=(-116.92, -261.47)): Planta baja azul eléctrico + pisos superiores crema con ventanales corridos (Foto #12)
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
			float yS = Suelo(mid.X, mid.Y);
			float altoTot = Mathf.Max(10.5f, regSur.TopY - yS);
			float altoAzul = 4.15f;

			var matAzulElec = CrearMatColor(new Color(0.05f, 0.52f, 0.96f), 0.78f);
			var matCremaSup = CrearMatColor(new Color(0.92f, 0.87f, 0.73f), 0.86f);
			var matVentana = CrearMatColor(new Color(0.18f, 0.24f, 0.30f), 0.25f, 0.35f);
			var matMarco = CrearMatColor(new Color(0.78f, 0.81f, 0.84f), 0.45f, 0.40f);

			// Planta baja azul eléctrico + ventanas con rejas claras
			CrearPanelMuro(nodoSur, "PB_Azul", new Vector3(mid.X, yS - 0.1f, mid.Y) + outN * 0.16f, outN, sAncho + 0.15f, altoAzul, matAzulElec, _visHito);
			CrearPanelMuro(nodoSur, "PB_VentIzq", new Vector3(mid.X, yS + 1.35f, mid.Y) + outN * 0.22f - right * (sAncho * 0.28f), outN, sAncho * 0.32f, 1.45f, matMarco, _visDetalle);
			CrearPanelMuro(nodoSur, "PB_VentDer", new Vector3(mid.X, yS + 1.35f, mid.Y) + outN * 0.22f + right * (sAncho * 0.28f), outN, sAncho * 0.34f, 1.45f, matMarco, _visDetalle);

			// Pisos superiores crema + 2 bandas horizontales de ventanales corridos
			float altoCrema = Mathf.Max(4.0f, altoTot - altoAzul);
			CrearPanelMuro(nodoSur, "PisosSup_Crema", new Vector3(mid.X, yS + altoAzul - 0.05f, mid.Y) + outN * 0.15f, outN, sAncho + 0.15f, altoCrema, matCremaSup, _visHito);
			for (int fl = 0; fl < 2; fl++)
			{
				float yV = yS + altoAzul + 1.15f + fl * 3.15f;
				if (yV + 1.6f > yS + altoTot) break;
				CrearPanelMuro(nodoSur, $"VentanaCorrida_{fl}",
					new Vector3(mid.X, yV, mid.Y) + outN * 0.22f,
					outN, sAncho * 0.86f, 1.55f, matVentana, _visHito);
				// Pequeño marco horizontal
				CrearCaja(nodoSur, $"Alfeizar_{fl}",
					new Vector3(mid.X, yV - 0.06f, mid.Y) + outN * 0.26f,
					basis, new Vector3(sAncho * 0.88f, 0.12f, 0.14f), matMarco, _visDetalle, sombras: false);
			}
		}

		// 4B. Salón de Eventos Fetraragua (#34 en c=(-118.80, -297.36)): franjas azules/blancas + claraboya crema + toldo blanco de eventos (Foto #15)
		var regSalon = BuscarEdificioPorCentro(-118.80f, -297.36f, 14.0f);
		if (regSalon != null && BuscarAristaPorNormal(regSalon, new Vector2(-1.0f, 0.0f), out var fIzq, out var fDer, out var fOutN2, out float fAncho))
		{
			var nodoSalon = new Node3D { Name = "Hito_Fetraragua_SalonEventos" };
			AddChild(nodoSalon);
			_vinculosEdificio.Add((regSalon, nodoSalon));

			Vector2 mid = (fIzq + fDer) * 0.5f;
			Vector3 outN = new Vector3(fOutN2.X, 0.0f, fOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);
			float alto = Mathf.Max(7.5f, regSalon.TopY - yS);

			var matBlanco = CrearMatColor(new Color(0.92f, 0.93f, 0.94f), 0.82f);
			var matAzulFetra = CrearMatColor(new Color(0.06f, 0.45f, 0.86f), 0.72f);
			var matCremaClaraboya = CrearMatColor(new Color(0.93f, 0.90f, 0.80f), 0.84f);
			var matBarandaCeleste = CrearMatColor(new Color(0.32f, 0.72f, 0.92f), 0.60f, 0.30f);

			// Base blanca + franja superior de paneles acanalados azules y blancos alternados + claraboya crema
			CrearPanelMuro(nodoSalon, "Salon_BaseBlanca", new Vector3(mid.X, yS - 0.1f, mid.Y) + outN * 0.16f, outN, fAncho, 3.3f, matBlanco, _visHito);
			CrearPanelMuro(nodoSalon, "Salon_FranjaAzul", new Vector3(mid.X, yS + 3.2f, mid.Y) + outN * 0.17f, outN, fAncho, 2.2f, matAzulFetra, _visHito);
			CrearPanelMuro(nodoSalon, "Salon_ClaraboyaCrema", new Vector3(mid.X, yS + 5.4f, mid.Y) + outN * 0.16f, outN, fAncho, Mathf.Max(2.2f, alto - 5.4f), matCremaClaraboya, _visHito);

			// Franjas blancas verticales sobre la banda azul (imitando láminas alternadas azul/blanco de Foto #15)
			int nFranjas = 12;
			for (int k = 0; k < nFranjas; k++)
			{
				float u = -0.45f + (k / (float)(nFranjas - 1)) * 0.90f;
				CrearPanelMuro(nodoSalon, $"Salon_Rayas_{k}",
					new Vector3(mid.X, yS + 3.22f, mid.Y) + outN * 0.21f + right * (u * fAncho),
					outN, 1.15f, 2.16f, matBlanco, _visDetalle);
			}

			// Marquesina blanca drapeada de entrada del Salón de Eventos + baranda celeste
			Vector3 posToldo = new Vector3(mid.X, yS + 3.25f, mid.Y) + outN * 1.85f;
			CrearCaja(nodoSalon, "ToldoBlancoEventos", posToldo, basis, new Vector3(7.4f, 0.85f, 3.6f), matBlanco, _visDetalle, sombras: false);
			CrearCaja(nodoSalon, "BarandaCelesteAcceso",
				new Vector3(mid.X, yS + 0.65f, mid.Y) + outN * 8.5f - right * 4.0f,
				basis, new Vector3(0.14f, 1.15f, 10.5f), matBarandaCeleste, _visDetalle, sombras: false);
		}

		// 4C. Valla Publicitaria Real "SALÓN DE EVENTOS FETRARAGUA" (Foto #16) + Cerco de malla ciclón sobre Calle Colón
		var nodoCercoF = new Node3D { Name = "Hito_Fetraragua_VallaYCerco" };
		AddChild(nodoCercoF);
		var colCercoF = new StaticBody3D { Name = "Col_FetraraguaCerco", CollisionLayer = 1, CollisionMask = 1 };
		nodoCercoF.AddChild(colCercoF);

		static float XCercoFetra(float z) => -162.9f + (z + 372.5f) * (11.4f / 149.7f) + 6.8f;
		Vector2 pfN = new Vector2(XCercoFetra(-322.0f), -322.0f);
		Vector2 pfS = new Vector2(XCercoFetra(-252.0f), -252.0f);
		Vector2 fDir = (pfS - pfN).Normalized();
		Vector3 fOut = new Vector3(-fDir.Y, 0.0f, fDir.X).Normalized(); // Hacia el Oeste (-X)
		Vector3 fRight = Vector3.Up.Cross(fOut).Normalized();
		Basis basisCerco = new Basis(fRight, Vector3.Up, fOut);

		var matPosteGalv = CrearMatColor(new Color(0.58f, 0.60f, 0.62f), 0.55f, 0.45f);
		var matMalla = CrearMatColor(new Color(0.52f, 0.54f, 0.56f, 0.35f), 0.65f, 0.35f, doubleSided: true);
		matMalla.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;

		// Valla gigante "SALÓN DE EVENTOS FETRARAGUA" justo al Norte del portón vehicular (z ≈ -306)
		float zValla = -306.5f;
		float xValla = XCercoFetra(zValla);
		float yValla = Suelo(xValla, zValla);
		var matValla = CrearMatTextura("fetraragua_valla.jpg", roughness: 0.42f);
		var matTrasValla = CrearMatColor(new Color(0.75f, 0.77f, 0.79f), 0.75f, 0.25f);

		CrearCaja(nodoCercoF, "VallaFetra_Marco",
			new Vector3(xValla, yValla + 3.05f, zValla) - fOut * 0.06f,
			basisCerco, new Vector3(4.95f, 2.50f, 0.10f), matTrasValla, _visHito, conColision: true, cuerpoCol: colCercoF, sombras: false);
		CrearPanelMuro(nodoCercoF, "VallaFetra_ArteReal",
			new Vector3(xValla, yValla + 1.82f, zValla) + fOut * 0.01f,
			fOut, 4.88f, 2.44f, matValla, _visHito, sombras: false);
		foreach (float sx in new[] { -1.85f, 1.85f })
		{
			CrearCaja(nodoCercoF, sx < 0 ? "VallaFetra_PosteIzq" : "VallaFetra_PosteDer",
				new Vector3(xValla, yValla + 1.80f, zValla) + fRight * sx - fOut * 0.08f,
				basisCerco, new Vector3(0.12f, 3.60f, 0.12f), matPosteGalv, _visDetalle, sombras: false);
		}

		// Cerco de malla ciclón con portón vehicular abierto (z = -301 .. -293 libre para carros/tanque!)
		var tramosFetra = new (float zA, float zB)[]
		{
			(-322.0f, -301.0f),
			(-293.0f, -252.0f),
		};
		foreach (var (zA, zB) in tramosFetra)
		{
			float len = zB - zA;
			float zM = (zA + zB) * 0.5f;
			float xM = XCercoFetra(zM);
			float yM = Suelo(xM, zM);

			// Tubo superior de malla ciclón + malla translúcida + colisión
			CrearCaja(nodoCercoF, $"CercoFetraTubo_{zA:F0}",
				new Vector3(xM, yM + 2.15f, zM), basisCerco, new Vector3(len, 0.08f, 0.08f),
				matPosteGalv, _visDetalle, sombras: false);
			CrearCaja(nodoCercoF, $"CercoFetraMalla_{zA:F0}",
				new Vector3(xM, yM + 1.08f, zM), basisCerco, new Vector3(len, 2.12f, 0.06f),
				matMalla, _visDetalle * 0.85f, conColision: true, cuerpoCol: colCercoF, sombras: false);

			int nPostes = Math.Max(2, Mathf.RoundToInt(len / 4.8f) + 1);
			for (int k = 0; k < nPostes; k++)
			{
				float t = k / (float)(nPostes - 1);
				float zp = Mathf.Lerp(zA, zB, t);
				float xp = XCercoFetra(zp);
				float yp = Suelo(xp, zp);
				CrearCaja(nodoCercoF, $"PosteFetra_{zA:F0}_{k}",
					new Vector3(xp, yp + 1.10f, zp), basisCerco, new Vector3(0.09f, 2.20f, 0.09f),
					matPosteGalv, _visDetalle, sombras: false);
			}
		}
	}

	// =========================================================================
	// 5. PANADERÍA "LA NUEVA MANSIÓN DEL TRIGO IV" + CUADRA REAL DE CALLE ARAGUA (Fotos #21-#28)
	// =========================================================================
	private void ConstruirCuadraCalleAragua()
	{
		// 5A. PANADERÍA LA NUEVA MANSIÓN DEL TRIGO IV, C.A. — Esquina Calle Colón & Calle Aragua (#517, Fotos #23, #24, #26)
		var regPan = BuscarEdificioPorCentro(-149.74f, -393.37f, 8.0f);
		if (regPan != null && BuscarAristaPorNormal(regPan, new Vector2(0.0f, 1.0f), out var pIzq, out var pDer, out var outN2, out float anchoPan))
		{
			var nodoPan = new Node3D { Name = "Hito_Panaderia_MansionDelTrigoIV" };
			AddChild(nodoPan);
			_vinculosEdificio.Add((regPan, nodoPan));
			var colPan = new StaticBody3D { Name = "Col_PanaderiaToldo", CollisionLayer = 1, CollisionMask = 1 };
			nodoPan.AddChild(colPan);

			Vector2 mid = (pIzq + pDer) * 0.5f;
			Vector3 outN = new Vector3(outN2.X, 0.0f, outN2.Y).Normalized(); // Sur (+Z) hacia Calle Aragua
			Vector3 right = Vector3.Up.Cross(outN).Normalized();             // Este (+X)
			Basis basisSur = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);

			var matToldoFrente = CrearMatTextura("panaderia_toldo_frente.jpg", roughness: 0.72f);
			var matToldoEsq = CrearMatTextura("panaderia_toldo_esquina.jpg", roughness: 0.72f);
			var matBannerJamon = CrearMatTextura("panaderia_banner_jamon.jpg", roughness: 0.55f);
			var matPiedra = CrearMatTextura("piedra_laja_maracay_albedo.jpg", roughness: 0.88f, normalArchivo: "piedra_laja_maracay_normal.png", uvScale: new Vector3(2.2f, 1.2f, 1.0f));
			var matTejaRoja = CrearMatColor(new Color(0.56f, 0.19f, 0.12f), 0.82f);
			var matVerdeMarco = CrearMatColor(new Color(0.11f, 0.48f, 0.22f), 0.55f, 0.15f);
			var matVidrioOsc = CrearMatColor(new Color(0.10f, 0.14f, 0.16f), 0.18f, 0.35f);

			// Marquesina inclinada roja con letras doradas reales (base sobresale 1.18m, tope se apoya contra fachada!)
			float anchoToldo = anchoPan + 1.35f;
			float altoToldo = 2.02f;
			Vector3 posToldoBase = new Vector3(mid.X, yS + 2.75f, mid.Y) + outN * 1.18f - right * 0.35f;
			Basis basisInclinada = basisSur * Basis.FromEuler(new Vector3(-0.42f, 0.0f, 0.0f));
			Vector3 centroToldoFrente = posToldoBase + basisInclinada.Y * (altoToldo * 0.5f);
			CrearCaja(nodoPan, "MarquesinaCuerpo",
				centroToldoFrente - basisInclinada.Z * 0.20f,
				basisInclinada, new Vector3(anchoToldo, altoToldo - 0.04f, 0.34f),
				matTejaRoja, _visHito, conColision: true, cuerpoCol: colPan, sombras: false);
			CrearPanelMuro(nodoPan, "MarquesinaLetreroFrente",
				posToldoBase,
				outN, anchoToldo, altoToldo, matToldoFrente, _visHito, tiltXRad: -0.42f, sombras: false);

			// Fachada inferior: zócalo de piedra laja real + vitrinas oscuras + marcos verde esmeralda + banner Pan de Jamón
			CrearPanelMuro(nodoPan, "VitrinaFondo", new Vector3(mid.X, yS + 0.05f, mid.Y) + outN * 0.16f, outN, anchoPan, 2.72f, matVidrioOsc, _visHito);
			// Pilares de piedra laja (izq, centro-izq, centro-der, der)
			foreach (float u in new[] { -0.46f, -0.17f, 0.18f, 0.46f })
			{
				CrearCaja(nodoPan, $"PilarPiedra_{u:F2}",
					new Vector3(mid.X, yS + 1.38f, mid.Y) + outN * 0.22f + right * (u * anchoPan),
					basisSur, new Vector3(0.68f, 2.76f, 0.24f), matPiedra, _visDetalle, sombras: false);
			}
			// Zócalo bajo de piedra laja
			CrearCaja(nodoPan, "ZocaloPiedraBajo",
				new Vector3(mid.X, yS + 0.32f, mid.Y) + outN * 0.20f,
				basisSur, new Vector3(anchoPan, 0.64f, 0.18f), matPiedra, _visDetalle, sombras: false);
			// Marcos verdes de puertas y ventanales
			foreach (float u in new[] { -0.32f, 0.0f, 0.32f })
			{
				CrearCaja(nodoPan, $"MarcoVerdeSup_{u:F2}",
					new Vector3(mid.X, yS + 2.66f, mid.Y) + outN * 0.24f + right * (u * anchoPan),
					basisSur, new Vector3(2.15f, 0.12f, 0.12f), matVerdeMarco, _visDetalle, sombras: false);
			}
			// Banner navideño "Rico Pan de Jamón · Combo Navideño $4.99" al centro de la vitrina
			CrearPanelMuro(nodoPan, "BannerPanDeJamon",
				new Vector3(mid.X, yS + 0.72f, mid.Y) + outN * 0.25f,
				outN, 2.35f, 1.85f, matBannerJamon, _visDetalle);

			// Esquina Oeste hacia Calle Colón ("CHARCUTERIA TRIGO IV C.A.") + muro lateral + Rigo Licorería Sports Bar (#23, #25)
			if (BuscarAristaPorNormal(regPan, new Vector2(-1.0f, 0.0f), out var wIzq, out var wDer, out var wOutN2, out float wAncho))
			{
				Vector3 wOut = new Vector3(wOutN2.X, 0.0f, wOutN2.Y).Normalized(); // Oeste (-X)
				Vector3 wRight = Vector3.Up.Cross(wOut).Normalized();              // Sur (+Z)
				Basis basisOeste = new Basis(wRight, Vector3.Up, wOut);

				// Esquina Sur-Oeste (wDer es el extremo Sur más cercano a Calle Aragua)
				Vector2 esqSW = wDer;
				Vector2 midToldoW = esqSW - new Vector2(wRight.X, wRight.Z) * 2.8f;
				float yW = Suelo(midToldoW.X, midToldoW.Y);
				Basis basisOesteIncl = basisOeste * Basis.FromEuler(new Vector3(-0.42f, 0.0f, 0.0f));
				Vector3 baseToldoW = new Vector3(midToldoW.X, yW + 2.75f, midToldoW.Y) + wOut * 1.18f;
				Vector3 centroToldoW = baseToldoW + basisOesteIncl.Y * 1.00f;
				CrearCaja(nodoPan, "MarquesinaEsquinaCuerpo",
					centroToldoW - basisOesteIncl.Z * 0.20f,
					basisOesteIncl, new Vector3(5.8f, 1.96f, 0.34f), matTejaRoja, _visHito, sombras: false);
				CrearPanelMuro(nodoPan, "MarquesinaEsquinaOeste",
					baseToldoW,
					wOut, 5.7f, 2.00f, matToldoEsq, _visHito, tiltXRad: -0.42f, sombras: false);

				// Zócalo piedra esquina Oeste
				CrearCaja(nodoPan, "ZocaloPiedraOeste",
					new Vector3(midToldoW.X, yW + 0.90f, midToldoW.Y) + wOut * 0.16f,
					basisOeste, new Vector3(5.6f, 1.80f, 0.22f), matPiedra, _visDetalle, sombras: false);

				// "RIGO LICORERÍA SPORTS BAR C.A." más al Norte sobre Calle Colón (Foto #25, ~24m al Norte de la esquina)
				Vector2 posRigo2 = esqSW - new Vector2(wRight.X, wRight.Z) * 24.5f;
				float yR = Suelo(posRigo2.X, posRigo2.Y);
				var matRigo = CrearMatTextura("licoreria_rigo_valla.jpg", roughness: 0.50f);
				var matToldoRojo = CrearMatColor(new Color(0.84f, 0.16f, 0.12f), 0.65f);
				CrearPanelMuro(nodoPan, "VallaRigoLicoreria",
					new Vector3(posRigo2.X, yR + 2.95f, posRigo2.Y) + wOut * 0.26f,
					wOut, 4.4f, 1.80f, matRigo, _visDetalle);
				CrearCaja(nodoPan, "ToldoRojoRigo",
					new Vector3(posRigo2.X, yR + 2.70f, posRigo2.Y) + wOut * 0.72f,
					basisOeste, new Vector3(4.5f, 0.42f, 1.10f), matToldoRojo, _visDetalle, sombras: false);
			}

			// Tachas / reductores amarillos y blancos del paso peatonal frente a la Panadería (MultiMesh -> 1 solo draw call, Foto #26)
			CrearTachasPasoPeatonal(nodoPan, new Vector2(-156.2f, -372.8f), outN, right);
		}

		// 5B. CASA 2 PLANTAS AL LADO ESTE DE LA PANADERÍA (#519, Foto #27: santamaría azul + taller + balcón techado abierto + portón negro)
		var reg519 = BuscarEdificioPorCentro(-141.13f, -392.85f, 8.0f);
		if (reg519 != null && BuscarAristaPorNormal(reg519, new Vector2(0.0f, 1.0f), out var bIzq, out var bDer, out var bOutN2, out float bAncho))
		{
			var nodo519 = new Node3D { Name = "Hito_Casa2Pisos_AlLadoPanaderia" };
			AddChild(nodo519);
			_vinculosEdificio.Add((reg519, nodo519));

			Vector2 mid = (bIzq + bDer) * 0.5f;
			Vector3 outN = new Vector3(bOutN2.X, 0.0f, bOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);

			var matCrema = CrearMatColor(new Color(0.88f, 0.85f, 0.80f), 0.88f);
			var matSantamariaAzul = CrearMatColor(new Color(0.11f, 0.34f, 0.48f), 0.52f, 0.35f);
			var matOscuroInterior = CrearMatColor(new Color(0.09f, 0.10f, 0.12f), 0.90f);
			var matLaminaGalv = CrearMatColor(new Color(0.68f, 0.72f, 0.76f), 0.45f, 0.45f);
			var matPortonNegro = CrearMatTextura("cuadra_porton_negro.jpg", roughness: 0.80f);

			// Planta baja: fachada crema + santamaría azul a la izquierda + portón negro a la derecha
			CrearPanelMuro(nodo519, "PB_Base", new Vector3(mid.X, yS - 0.05f, mid.Y) + outN * 0.16f, outN, bAncho, 3.25f, matCrema, _visHito);
			CrearPanelMuro(nodo519, "SantamariaAzul", new Vector3(mid.X, yS + 0.05f, mid.Y) + outN * 0.22f - right * (bAncho * 0.27f), outN, 2.85f, 2.45f, matSantamariaAzul, _visDetalle);
			CrearCaja(nodo519, "AleroSantamaria", new Vector3(mid.X, yS + 2.65f, mid.Y) + outN * 0.45f - right * (bAncho * 0.27f), basis, new Vector3(3.15f, 0.16f, 0.65f), matSantamariaAzul, _visDetalle, sombras: false);
			CrearPanelMuro(nodo519, "PortonNegroDer", new Vector3(mid.X, yS - 0.02f, mid.Y) + outN * 0.22f + right * (bAncho * 0.24f), outN, 3.85f, 2.85f, matPortonNegro, _visDetalle);

			// 2ª planta: antepecho metálico + terraza abierta techada en voladizo (silueta exacta de Foto #27)
			CrearCaja(nodo519, "AntepechoBalcon", new Vector3(mid.X, yS + 3.65f, mid.Y) + outN * 0.24f, basis, new Vector3(bAncho * 0.95f, 1.05f, 0.22f), matLaminaGalv, _visHito, sombras: false);
			CrearPanelMuro(nodo519, "SombraTerraza", new Vector3(mid.X, yS + 4.15f, mid.Y) + outN * 0.16f, outN, bAncho * 0.92f, 2.15f, matOscuroInterior, _visHito);
			CrearCaja(nodo519, "TechoTerrazaVoladizo", new Vector3(mid.X, yS + 6.35f, mid.Y) + outN * 0.52f, basis, new Vector3(bAncho + 0.45f, 0.26f, 1.45f), matLaminaGalv, _visHito, sombras: false);
		}

		// 5C. FACHADA VERDE MENTA CON PORTÓN BLANCO Y PUERTA BLANCA (#521, Foto #28) + Borde superior Casa #70 (#1)
		var reg521 = BuscarEdificioPorCentro(-132.32f, -391.99f, 8.0f);
		if (reg521 != null && BuscarAristaPorNormal(reg521, new Vector2(0.0f, 1.0f), out var vIzq, out var vDer, out var vOutN2, out float vAncho))
		{
			var nodo521 = new Node3D { Name = "Hito_MuroVerdeMenta_CalleAragua" };
			AddChild(nodo521);
			_vinculosEdificio.Add((reg521, nodo521));

			Vector2 mid = (vIzq + vDer) * 0.5f;
			Vector3 outN = new Vector3(vOutN2.X, 0.0f, vOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);

			var matVerdeMenta = CrearMatTextura("cuadra_muro_verde_menta.jpg", roughness: 0.84f);
			var matTejaBorde = CrearMatColor(new Color(0.76f, 0.34f, 0.18f), 0.82f);

			CrearPanelMuro(nodo521, "FachadaVerdeMentaReal",
				new Vector3(mid.X, yS - 0.05f, mid.Y) + outN * 0.18f,
				outN, vAncho + 0.15f, 3.15f, matVerdeMenta, _visHito);
			CrearCaja(nodo521, "CornisaTejaVerde",
				new Vector3(mid.X, yS + 3.16f, mid.Y) + outN * 0.26f,
				basis, new Vector3(vAncho + 0.22f, 0.20f, 0.34f), matTejaBorde, _visDetalle, sombras: false);
		}

		// 5D. CASA #70 (TU CASA · ID #1 en c=(-124.45, -384.33)):
		// Cornisa de teja y cenefa verde menta SOLO en la franja superior (>2.55m) para mantener 100% libre y operable la puerta interactiva hacia la Sala VIP + Smart TV 55"!
		var regCasa70 = BuscarEdificioPorCentro(-124.45f, -384.33f, 6.0f);
		if (regCasa70 != null && BuscarAristaPorNormal(regCasa70, new Vector2(0.0f, 1.0f), out var cIzq, out var cDer, out var cOutN2, out float cAncho))
		{
			var nodo70 = new Node3D { Name = "Hito_FrenteCasa70" };
			AddChild(nodo70);
			_vinculosEdificio.Add((regCasa70, nodo70));

			Vector2 mid = (cIzq + cDer) * 0.5f;
			Vector3 outN = new Vector3(cOutN2.X, 0.0f, cOutN2.Y).Normalized();
			Vector3 right = Vector3.Up.Cross(outN).Normalized();
			Basis basis = new Basis(right, Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);

			var matMentaSuave = CrearMatColor(new Color(0.28f, 0.80f, 0.56f), 0.84f);
			var matTeja = CrearMatColor(new Color(0.76f, 0.34f, 0.18f), 0.82f);

			// Cenefa superior + pilastras en extremos (deja el centro 100% libre para puertas/portón de Casa #70!)
			CrearCaja(nodo70, "CenefaSuperior_Casa70",
				new Vector3(mid.X, yS + 3.08f, mid.Y) + outN * 0.20f,
				basis, new Vector3(cAncho + 0.12f, 0.82f, 0.18f), matMentaSuave, _visHito, sombras: false);
			CrearCaja(nodo70, "TejaRemate_Casa70",
				new Vector3(mid.X, yS + 3.55f, mid.Y) + outN * 0.28f,
				basis, new Vector3(cAncho + 0.24f, 0.18f, 0.36f), matTeja, _visHito, sombras: false);
			foreach (float lado in new[] { -1.0f, 1.0f })
			{
				CrearCaja(nodo70, lado < 0 ? "PilastraIzq_Casa70" : "PilastraDer_Casa70",
					new Vector3(mid.X, yS + 1.50f, mid.Y) + outN * 0.22f + right * (lado * (cAncho * 0.47f)),
					basis, new Vector3(0.45f, 3.00f, 0.22f), matMentaSuave, _visDetalle, sombras: false);
			}
		}
	}

	private void CrearTachasPasoPeatonal(Node3D padre, Vector2 centroXZ, Vector3 outN, Vector3 right)
	{
		// 3 filas escalonadas de 14 tachas amarillas/blancas (reductores reales de Foto #26) -> 1 MultiMeshInstance3D
		int filas = 3;
		int porFila = 14;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			InstanceCount = filas * porFila,
			Mesh = new CylinderMesh { TopRadius = 0.085f, BottomRadius = 0.105f, Height = 0.042f, RadialSegments = 6, Rings = 1 }
		};
		Color colAmarillo = new Color(0.98f, 0.84f, 0.16f);
		Color colBlanco = new Color(0.94f, 0.95f, 0.96f);

		int idx = 0;
		for (int f = 0; f < filas; f++)
		{
			for (int k = 0; k < porFila; k++)
			{
				float dx = (f - 1) * 0.36f;
				float dz = (k - (porFila - 1) * 0.5f) * 0.52f;
				Vector3 p = new Vector3(centroXZ.X, 0.0f, centroXZ.Y) + right * dx + outN * dz;
				p.Y = Suelo(p.X, p.Z) + 0.03f;
				mm.SetInstanceTransform(idx, new Transform3D(Basis.Identity, p));
				mm.SetInstanceColor(idx, (f == 1 || (k % 2 == 0)) ? colAmarillo : colBlanco);
				idx++;
			}
		}
		var matTacha = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.38f, Metallic = 0.12f };
		padre.AddChild(new MultiMeshInstance3D
		{
			Name = "TachasReductoras_Panaderia",
			Multimesh = mm,
			MaterialOverride = matTacha,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _visDetalle * 0.75f,
		});
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Hitos arquitectónicos fotorrealistas e interactivos de La Coromoto / Sector 5 (optimizados para 0 costo de FPS a distancia):
/// 1) Iglesia Nuestra Señora de Coromoto (#36): fachada real, frontón, cruz 3D, rampa con balaustrada y cerco blanco/negro.
/// 2) Panadería "La Nueva Mansión del Trigo IV, C.A." (#517):
///    - Marquesina de 3 caras unidas en chaflán (Oeste + Diagonal 45° + Sur) sin huecos ni solapamientos.
///    - Vitrinas de vidrio transparente + 2 puertas batientes de vidrio transparente operables con [E].
///    - Interior completo con pack de panadería, 2 panaderos/cajeros y 3 clientes ACTIVADOS BAJO DEMANDA solo al acercarse/abrir puertas.
/// 3) Tu Casa Real (#519, junto a la Panadería) + Local de Carpintería alquilado:
///    - Portón negro de 2 hojas que abren hacia ADENTRO + puerta peatonal incrustada en la hoja derecha que abre hacia ADENTRO con [E].
///    - Santamaría azul enrollable en el local de Carpintería (horario real 8:00 AM – 2:00 AM).
///    - Pack completo de carpintería, muebles exhibidos en la acera y 3 carpinteros ACTIVADOS BAJO DEMANDA solo si hay un avatar cerca.
/// 4) FETRARAGUA (#82, #34, cerco y valla real) + Muro perimetral blanco "SE VENDE TERRENO" de la parcela vecina al Sur.
/// 5) Muro verde menta (#521), Rigo Licorería Sports Bar y Casa rosada esquina Iglesia (#908).
/// </summary>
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
	// ACCESOS INTERACTIVOS A MEDIDA (Vidrio Panadería, Portón Negro 2 hojas + Puerta Incrustada, Santamaría Carpintería)
	// =========================================================================
	private enum TipoAccesoHito
	{
		PuertaVidrioPanaderia = 0,
		PortonNegroDobleAdentro = 1,
		PuertaPeatonalPortonAdentro = 2,
		SantaMariaCarpinteria = 3
	}

	private sealed class AccesoHito
	{
		public int Id;
		public TipoAccesoHito Tipo;
		public string EtiquetaAbrir;
		public string EtiquetaCerrar;
		public bool Abierta;
		public bool OverrideManualHorario;
		public float Progreso;
		public float Objetivo;
		public Node3D PivoteA;
		public Node3D PivoteB;
		public float AngA; // radianes al abrir
		public float AngB; // radianes al abrir
		public Node3D VisualSanta;
		public CollisionShape3D ColSanta;
		public float AltoSanta;
		public Action AlAbrir;
	}

	private readonly List<AccesoHito> _accesos = new();

	// NPCs articulados ultra-ligeros (solo se mueven cuando su edificio está hidratado bajo demanda!)
	private sealed class NpcHitoLigero
	{
		public Node3D Raiz;
		public Node3D BrazoIzq;
		public Node3D BrazoDer;
		public Node3D Cabeza;
		public float Fase;
		public float VelAnim;
		public bool EsTrabajador;
	}

	// Estado bajo demanda: Panadería (#517)
	private Mundo.EdificioRegistro _regPanaderia;
	private Vector2 _centroPanaderiaXZ;
	private Node3D _interiorPanaderia;
	private readonly List<NpcHitoLigero> _npcsPanaderia = new();
	private bool _panaderiaActiva = false;
	private bool _panaderiaPuertaAbierta = false;

	// Estado bajo demanda: Tu Casa Real (#519) + Carpintería (8:00 AM - 2:00 AM)
	private Mundo.EdificioRegistro _regCasa519;
	private Vector2 _centroCasa519XZ;
	private Node3D _interiorCasa519;
	private Node3D _exhibicionAceraCarpinteria;
	private Node3D _nodoCarpinteros;
	private readonly List<NpcHitoLigero> _npcsCarpinteria = new();
	private AccesoHito _santaCarpinteria;
	private bool _casa519Activa = false;
	private bool _carpinteriaHorarioAbierto = true;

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

		TelemetriaLive.Info("HITOS", $"Hitos reales + Panadería 3 caras + Tu Casa #519 (portón doble + Carpintería 8AM-2AM) listos ({_accesos.Count} accesos interactivos).");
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

	public bool IntentarObtenerEtiquetaCollider(Node col, out string etiquetaLarga, out string botonCorto)
	{
		etiquetaLarga = "";
		botonCorto = "";
		var acc = ResolverAcceso(col);
		if (acc == null) return false;
		etiquetaLarga = acc.Abierta ? acc.EtiquetaCerrar : acc.EtiquetaAbrir;
		botonCorto = acc.Abierta ? "CERRAR" : "ABRIR";
		return true;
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
	// LOOP ULTRA-LIGERO: ANIMACIÓN DE PUERTAS + ACTIVACIÓN BAJO DEMANDA (AHORRO FPS)
	// =========================================================================
	public override void _Process(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);

		// 1. Interpolar solo puertas/portones que se estén moviendo activamente (0 costo cuando están quietos)
		for (int i = 0; i < _accesos.Count; i++)
		{
			var a = _accesos[i];
			if (Mathf.Abs(a.Progreso - a.Objetivo) <= 0.001f) continue;
			float vel = a.Tipo == TipoAccesoHito.SantaMariaCarpinteria ? 1.45f : 2.8f;
			a.Progreso = Mathf.MoveToward(a.Progreso, a.Objetivo, dt * vel);
			AplicarEstadoAcceso(a);
		}

		// 2. Animar NPCs ligeros ÚNICAMENTE cuando su local está activo bajo demanda!
		if (_panaderiaActiva || (_casa519Activa && _carpinteriaHorarioAbierto))
		{
			_tiempoNpc += dt;
			if (_panaderiaActiva) AnimarListaNpcs(_npcsPanaderia, _tiempoNpc);
			if (_casa519Activa && _carpinteriaHorarioAbierto) AnimarListaNpcs(_npcsCarpinteria, _tiempoNpc);
		}

		// 3. Evaluación periódica (cada 0.35s) de proximidad de avatar, horario Carpintería (8AM–2AM) y destrucción
		_acumCheck += dt;
		if (_acumCheck < 0.35f) return;
		_acumCheck = 0.0f;

		// Ocultar fachadas de edificios destruidos
		for (int i = _vinculosEdificio.Count - 1; i >= 0; i--)
		{
			var (reg, nodo) = _vinculosEdificio[i];
			if (nodo == null || !IsInstanceValid(nodo)) { _vinculosEdificio.RemoveAt(i); continue; }
			if (reg != null && reg.Destruido)
			{
				nodo.Visible = false;
				if (reg == _regPanaderia && _interiorPanaderia != null) _interiorPanaderia.Visible = false;
				if (reg == _regCasa519 && _interiorCasa519 != null) _interiorCasa519.Visible = false;
				_vinculosEdificio.RemoveAt(i);
			}
		}

		Vector2 jugXZ = (_jugador != null && IsInstanceValid(_jugador))
			? new Vector2(_jugador.GlobalPosition.X, _jugador.GlobalPosition.Z)
			: new Vector2(-145.0f, -370.0f);

		// 3A. Activación bajo demanda: PANADERÍA (#517) — solo cuando alguien entra, abre puertas o se acerca (<15m)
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
				_regPanaderia.InteriorActivo = _panaderiaActiva;
				_mundo?.ReconstruirChunk(_regPanaderia.Chunk);
			}
		}

		// 3B. Activación bajo demanda: TU CASA #519 + CARPINTERÍA (horario 8:00 AM – 2:00 AM)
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
			bool quiereCasa = _casa519Activa ? distCasa < 30.0f : distCasa < 21.0f;
			if (quiereCasa != _casa519Activa)
			{
				_casa519Activa = quiereCasa;
				_interiorCasa519.Visible = _casa519Activa;
				_regCasa519.InteriorActivo = _casa519Activa;
				_mundo?.ReconstruirChunk(_regCasa519.Chunk);
			}

			bool verCarpinteriaAbierta = _casa519Activa && _carpinteriaHorarioAbierto;
			if (_exhibicionAceraCarpinteria != null && _exhibicionAceraCarpinteria.Visible != verCarpinteriaAbierta)
				_exhibicionAceraCarpinteria.Visible = verCarpinteriaAbierta;
			if (_nodoCarpinteros != null && _nodoCarpinteros.Visible != verCarpinteriaAbierta)
				_nodoCarpinteros.Visible = verCarpinteriaAbierta;
		}
	}

	private static void AplicarEstadoAcceso(AccesoHito a)
	{
		float p = Mathf.SmoothStep(0.0f, 1.0f, a.Progreso);
		if (a.Tipo == TipoAccesoHito.SantaMariaCarpinteria)
		{
			if (a.VisualSanta != null)
			{
				float escY = Mathf.Lerp(1.0f, 0.06f, p);
				a.VisualSanta.Scale = new Vector3(1.0f, escY, 1.0f);
				a.VisualSanta.Position = new Vector3(0.0f, a.AltoSanta * (1.0f - escY), 0.0f);
			}
			if (a.ColSanta != null) a.ColSanta.Disabled = p > 0.60f;
			return;
		}
		if (a.PivoteA != null) a.PivoteA.Rotation = new Vector3(0.0f, a.AngA * p, 0.0f);
		if (a.PivoteB != null) a.PivoteB.Rotation = new Vector3(0.0f, a.AngB * p, 0.0f);
	}

	private static void AnimarListaNpcs(List<NpcHitoLigero> lista, float t)
	{
		for (int i = 0; i < lista.Count; i++)
		{
			var n = lista[i];
			if (n.Raiz == null) continue;
			float s = Mathf.Sin(t * n.VelAnim + n.Fase);
			if (n.EsTrabajador)
			{
				if (n.BrazoDer != null) n.BrazoDer.Rotation = new Vector3(-0.65f + s * 0.35f, 0.0f, 0.0f);
				if (n.BrazoIzq != null) n.BrazoIzq.Rotation = new Vector3(-0.45f - s * 0.20f, 0.0f, 0.0f);
			}
			else
			{
				if (n.BrazoDer != null) n.BrazoDer.Rotation = new Vector3(-0.18f + s * 0.14f, 0.0f, 0.0f);
			}
			if (n.Cabeza != null) n.Cabeza.Rotation = new Vector3(0.0f, Mathf.Sin(t * 0.9f + n.Fase) * 0.24f, 0.0f);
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

	private static StandardMaterial3D CrearMatColor(Color col, float roughness = 0.85f, float metallic = 0.0f, bool doubleSided = false)
	{
		var m = new StandardMaterial3D
		{
			AlbedoColor = col,
			Roughness = roughness,
			Metallic = metallic,
			CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
		};
		if (col.A < 0.99f) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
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

	private NpcHitoLigero CrearNpcLigero(Node3D padre, Vector3 pos, float yawRad, Color colCamisa, Color colPant, Color colPiel, Color? colDelantal, bool gorroBlanco, bool esTrabajador, float fase)
	{
		var raiz = new Node3D { Position = pos, Rotation = new Vector3(0.0f, yawRad, 0.0f) };
		padre.AddChild(raiz);
		var matCam = CrearMatColor(colCamisa, 0.85f);
		var matPan = CrearMatColor(colPant, 0.88f);
		var matPiel = CrearMatColor(colPiel, 0.78f);
		var matPelo = CrearMatColor(new Color(0.11f, 0.09f, 0.08f), 0.90f);

		// Piernas + torso
		raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.78f, 0.17f) }, Position = new Vector3(-0.11f, 0.39f, 0.0f), MaterialOverride = matPan, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.78f, 0.17f) }, Position = new Vector3(0.11f, 0.39f, 0.0f), MaterialOverride = matPan, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.56f, 0.24f) }, Position = new Vector3(0.0f, 1.06f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		if (colDelantal.HasValue)
		{
			raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.38f, 0.62f, 0.05f) }, Position = new Vector3(0.0f, 0.86f, 0.13f), MaterialOverride = CrearMatColor(colDelantal.Value, 0.82f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}

		// Cabeza
		var pivCab = new Node3D { Position = new Vector3(0.0f, 1.38f, 0.0f) };
		raiz.AddChild(pivCab);
		pivCab.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.26f, 0.24f) }, Position = new Vector3(0.0f, 0.13f, 0.0f), MaterialOverride = matPiel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		pivCab.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.26f, 0.10f, 0.26f) }, Position = new Vector3(0.0f, 0.25f, 0.0f), MaterialOverride = gorroBlanco ? CrearMatColor(new Color(0.97f, 0.97f, 0.96f), 0.78f) : matPelo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Brazos pivotados en hombros
		var bIzq = new Node3D { Position = new Vector3(-0.27f, 1.28f, 0.0f) };
		bIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.52f, 0.13f) }, Position = new Vector3(0.0f, -0.24f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		raiz.AddChild(bIzq);

		var bDer = new Node3D { Position = new Vector3(0.27f, 1.28f, 0.0f) };
		bDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.52f, 0.13f) }, Position = new Vector3(0.0f, -0.24f, 0.0f), MaterialOverride = matCam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		raiz.AddChild(bDer);

		return new NpcHitoLigero { Raiz = raiz, BrazoIzq = bIzq, BrazoDer = bDer, Cabeza = pivCab, Fase = fase, VelAnim = esTrabajador ? 3.4f : 1.7f, EsTrabajador = esTrabajador };
	}

	private void ColocarModeloGlb(Node3D padre, string ruta, Vector3 pos, float yawRad, Vector3 tamObjetivo)
	{
		Node3D inst = BibliotecaInteriores.InstanciarNormalizado(ruta, tamObjetivo, pivoteBisagraIzq: false);
		if (inst == null) return;
		inst.Position = pos;
		inst.Rotation = new Vector3(0.0f, yawRad, 0.0f);
		padre.AddChild(inst);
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
			CrearCaja(nodoSalon, "ToldoBlancoEventos", new Vector3(mid.X, yS + 3.25f, mid.Y) + outN * 1.85f, basis, new Vector3(7.4f, 0.85f, 3.6f), matBlanco, _visDetalle);
			CrearCaja(nodoSalon, "BarandaCelesteAcceso", new Vector3(mid.X, yS + 0.65f, mid.Y) + outN * 8.5f - right * 4.0f, basis, new Vector3(0.14f, 1.15f, 10.5f), matCeleste, _visDetalle);
		}

		var nodoCercoF = new Node3D { Name = "Hito_Fetraragua_VallaYCerco" };
		AddChild(nodoCercoF);
		var colCercoF = new StaticBody3D { Name = "Col_FetraraguaCerco", CollisionLayer = 1, CollisionMask = 1 };
		nodoCercoF.AddChild(colCercoF);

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
			CrearCaja(nodoCercoF, sx < 0 ? "VallaPosteIzq" : "VallaPosteDer", new Vector3(xValla, yValla + 1.80f, zValla) + fRight * sx - fOut * 0.08f, basisCerco, new Vector3(0.12f, 3.60f, 0.12f), matPoste, _visDetalle);

		foreach (var (zA, zB) in new (float, float)[] { (-322.0f, -301.0f), (-293.0f, -252.0f) })
		{
			float len = zB - zA, zM = (zA + zB) * 0.5f, xM = XCercoFetra(zM), yM = Suelo(xM, zM);
			CrearCaja(nodoCercoF, $"CercoFetraTubo_{zA:F0}", new Vector3(xM, yM + 2.15f, zM), basisCerco, new Vector3(len, 0.08f, 0.08f), matPoste, _visDetalle);
			CrearCaja(nodoCercoF, $"CercoFetraMalla_{zA:F0}", new Vector3(xM, yM + 1.08f, zM), basisCerco, new Vector3(len, 2.12f, 0.06f), matMalla, _visDetalle * 0.85f, true, colCercoF);
			int nP = Math.Max(2, Mathf.RoundToInt(len / 4.8f) + 1);
			for (int k = 0; k < nP; k++)
			{
				float zp = Mathf.Lerp(zA, zB, k / (float)(nP - 1)), xp = XCercoFetra(zp);
				CrearCaja(nodoCercoF, $"PosteFetra_{zA:F0}_{k}", new Vector3(xp, Suelo(xp, zp) + 1.10f, zp), basisCerco, new Vector3(0.09f, 2.20f, 0.09f), matPoste, _visDetalle);
			}
		}
	}

	// =========================================================================
	// 5. CUADRA CALLE ARAGUA: PANADERÍA 3 CARAS + TU CASA #519 (PORTÓN + CARPINTERÍA) + MURO VERDE MENTA
	// =========================================================================
	private void ConstruirCuadraCalleAragua()
	{
		ConstruirPanaderiaMansionDelTrigo();
		ConstruirCasa519YCarpinteria();

		// Muro verde menta con portón blanco y puerta blanca (#521, al lado Este de Tu Casa #519)
		var reg521 = BuscarEdificioPorCentro(-132.32f, -391.99f, 8.0f);
		if (reg521 != null && BuscarAristaPorNormal(reg521, new Vector2(0.0f, 1.0f), out var vIzq, out var vDer, out var vOutN2, out float vAncho))
		{
			var nodo521 = new Node3D { Name = "Hito_MuroVerdeMenta_CalleAragua" };
			AddChild(nodo521);
			_vinculosEdificio.Add((reg521, nodo521));

			Vector2 mid = (vIzq + vDer) * 0.5f;
			Vector3 outN = new Vector3(vOutN2.X, 0.0f, vOutN2.Y).Normalized();
			Basis basis = new Basis(Vector3.Up.Cross(outN).Normalized(), Vector3.Up, outN);
			float yS = Suelo(mid.X, mid.Y);

			CrearPanelMuro(nodo521, "FachadaVerdeMentaReal", new Vector3(mid.X, yS - 0.05f, mid.Y) + outN * 0.18f, outN, vAncho + 0.15f, 3.15f, CrearMatTextura("cuadra_muro_verde_menta.jpg", 0.84f), _visHito);
			CrearCaja(nodo521, "CornisaTejaVerde", new Vector3(mid.X, yS + 3.16f, mid.Y) + outN * 0.26f, basis, new Vector3(vAncho + 0.22f, 0.20f, 0.34f), CrearMatColor(new Color(0.76f, 0.34f, 0.18f), 0.82f), _visDetalle);
		}
	}

	// =========================================================================
	// 5A. PANADERÍA LA NUEVA MANSIÓN DEL TRIGO IV (#517):
	//     Techo 3 caras unidas en chaflán 45° + Vidrios transparentes + 2 Puertas de vidrio + Interior & NPCs bajo demanda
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
		Vector3 esqSW = new Vector3(pIzq.X, yS, pIzq.Y); // Esquina exacta Calle Colón & Calle Aragua

		// 1) TECHO / MARQUESINA DE 3 CARAS UNIDAS EN CHAFLÁN 45° (Oeste + Diagonal 45° + Sur — CERO HUECOS!)
		float yBotT = yS + 2.78f;
		float yTopT = yS + 4.78f;
		float saliente = 1.24f;
		float cutChaflan = 1.85f;

		Vector3 nDiag = (nW + nS).Normalized();
		float invCos225 = 1.0f / Mathf.Cos(Mathf.DegToRad(22.5f));
		Vector3 b1 = (nW + nDiag).Normalized() * invCos225;
		Vector3 b2 = (nDiag + nS).Normalized() * invCos225;

		Vector3 t0 = esqSW + uWNorth * 8.20f + nW * 0.10f; t0.Y = yTopT;
		Vector3 t1 = esqSW + uWNorth * cutChaflan + nW * 0.10f; t1.Y = yTopT;
		Vector3 t2 = esqSW + uS * cutChaflan + nS * 0.10f; t2.Y = yTopT;
		Vector3 t3 = esqSW + uS * (anchoPan + 0.15f) + nS * 0.10f; t3.Y = yTopT;

		Vector3 bot0 = new Vector3(t0.X, yBotT, t0.Z) + nW * saliente;
		Vector3 bot1 = new Vector3(t1.X, yBotT, t1.Z) + b1 * saliente;
		Vector3 bot2 = new Vector3(t2.X, yBotT, t2.Z) + b2 * saliente;
		Vector3 bot3 = new Vector3(t3.X, yBotT, t3.Z) + nS * saliente;

		// Puntos traseros en la pared a altura yBotT para cerrar el plafón inferior (soffit sólido)
		Vector3 w0 = new Vector3(t0.X, yBotT, t0.Z) - nW * 0.25f;
		Vector3 w1 = new Vector3(t1.X, yBotT, t1.Z) - nW * 0.25f;
		Vector3 w2 = new Vector3(t2.X, yBotT, t2.Z) - nS * 0.25f;
		Vector3 w3 = new Vector3(t3.X, yBotT, t3.Z) - nS * 0.25f;

		MeshInstance3D CrearCaraMarquesina(string nm, Vector3 tl, Vector3 tr, Vector3 br, Vector3 bl, Material mat)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			AddQuadToSurfaceTool(st, tl, tr, br, bl);
			var mi = new MeshInstance3D { Name = nm, Mesh = st.Commit(), MaterialOverride = mat, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			nodoPan.AddChild(mi);
			return mi;
		}

		// Cara 1: Oeste (PANADERIA PASTELERIA / LA NUEVA MANSION)
		CrearCaraMarquesina("Marquesina_CaraOeste", t0, t1, bot1, bot0, CrearMatTextura("panaderia_toldo_oeste.jpg", 0.72f, doubleSided: true));
		// Cara 2: Diagonal 45° Esquina (CHARCUTERIA / TRIGO IV c.a. / RIF)
		CrearCaraMarquesina("Marquesina_CaraDiagonal", t1, t2, bot2, bot1, CrearMatTextura("panaderia_toldo_chaflan.jpg", 0.72f, doubleSided: true));
		// Cara 3: Sur Frente Calle Aragua (PANADERIA PASTELERIA CHARCUTERIA / LA NUEVA MANSION DEL TRIGO IV c.a.)
		CrearCaraMarquesina("Marquesina_CaraSur", t2, t3, bot3, bot2, CrearMatTextura("panaderia_toldo_frente.jpg", 0.72f, doubleSided: true));

		// Plafón inferior + tapas laterales + remate superior para volumen 100% sólido
		var matSoffit = CrearMatColor(new Color(0.24f, 0.14f, 0.11f), 0.85f, doubleSided: true);
		var matTejaRoja = CrearMatColor(new Color(0.56f, 0.19f, 0.12f), 0.82f, doubleSided: true);
		var stSof = new SurfaceTool();
		stSof.Begin(Mesh.PrimitiveType.Triangles);
		AddQuadToSurfaceTool(stSof, bot0, bot1, w1, w0);
		AddQuadToSurfaceTool(stSof, bot1, bot2, w2, w1);
		AddQuadToSurfaceTool(stSof, bot2, bot3, w3, w2);
		nodoPan.AddChild(new MeshInstance3D { Name = "Marquesina_PlafonInferior", Mesh = stSof.Commit(), MaterialOverride = matSoffit, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		var stTapas = new SurfaceTool();
		stTapas.Begin(Mesh.PrimitiveType.Triangles);
		AddQuadToSurfaceTool(stTapas, t0, new Vector3(t0.X, yTopT, t0.Z) - nW * 0.25f, w0, bot0);
		AddQuadToSurfaceTool(stTapas, new Vector3(t3.X, yTopT, t3.Z) - nS * 0.25f, t3, bot3, w3);
		nodoPan.AddChild(new MeshInstance3D { Name = "Marquesina_Tapas", Mesh = stTapas.Commit(), MaterialOverride = matTejaRoja, VisibilityRangeEnd = _visHito, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// 2) FACHADA FRONTAL CON VIDRIOS TRANSPARENTES + 2 PUERTAS DE VIDRIO TRANSPARENTES + PILARES PIEDRA LAJA
		var matPiedra = CrearMatTextura("piedra_laja_maracay_albedo.jpg", 0.88f, normalArchivo: "piedra_laja_maracay_normal.png", uvScale: new Vector3(2.2f, 1.2f, 1.0f));
		var matVerdeMarco = CrearMatColor(new Color(0.11f, 0.50f, 0.23f), 0.48f, 0.18f);
		var matVidrioTransp = CrearMatColor(new Color(0.68f, 0.88f, 0.92f, 0.24f), 0.12f, 0.15f, doubleSided: true);
		var matBannerJamon = CrearMatTextura("panaderia_banner_jamon.jpg", 0.52f, doubleSided: true);
		var matFrisoBlanco = CrearMatColor(new Color(0.92f, 0.91f, 0.88f), 0.88f);

		// Pilares de piedra laja (4 columnas reales en fachada Sur)
		foreach (float u in new[] { -0.46f, -0.16f, 0.16f, 0.46f })
		{
			CrearCaja(nodoPan, $"PilarPiedra_{u:F2}",
				new Vector3(midS.X, yS + 1.40f, midS.Y) + nS * 0.14f + uS * (u * anchoPan),
				basisSur, new Vector3(0.56f, 2.80f, 0.28f), matPiedra, _visHito, true, colPan);
		}
		// Paño central: zócalo bajo de piedra + VIDRIO TRANSPARENTE + banner Pan de Jamón (centrado sobre el vidrio)
		float anchoCentro = anchoPan * 0.26f;
		CrearCaja(nodoPan, "ZocaloCentroPiedra", new Vector3(midS.X, yS + 0.36f, midS.Y) + nS * 0.12f, basisSur, new Vector3(anchoCentro, 0.72f, 0.20f), matPiedra, _visDetalle, true, colPan);
		CrearPanelMuro(nodoPan, "VidrioCentroTransp", new Vector3(midS.X, yS + 0.72f, midS.Y) + nS * 0.12f, nS, anchoCentro, 2.02f, matVidrioTransp, _visHito);
		CrearPanelMuro(nodoPan, "BannerPanDeJamon", new Vector3(midS.X, yS + 0.82f, midS.Y) + nS * 0.18f, nS, Mathf.Min(2.05f, anchoCentro * 0.92f), 1.65f, matBannerJamon, _visDetalle);

		// Dintel verde superior en los 3 vanos
		CrearCaja(nodoPan, "DintelVerdePanaderia", new Vector3(midS.X, yS + 2.74f, midS.Y) + nS * 0.14f, basisSur, new Vector3(anchoPan, 0.14f, 0.22f), matVerdeMarco, _visDetalle);

		// 2 PUERTAS DE VIDRIO TRANSPARENTES OPERABLES CON [E] (izquierda en u=-0.31, derecha en u=+0.31) + paño fijo vidrio al lado
		void CrearVanoVidrioConPuerta(string sufijo, float uCentro, float dirApertura)
		{
			float anchoVano = anchoPan * 0.25f;
			float anchoPuerta = 1.12f;
			float altoPuerta = 2.42f;
			Vector3 posVano = new Vector3(midS.X, yS, midS.Y) + nS * 0.12f + uS * (uCentro * anchoPan);

			// Paño fijo de vidrio transparente al lado de la puerta
			float anchoFijo = Mathf.Max(0.45f, anchoVano - anchoPuerta);
			Vector3 posFijo = posVano + uS * (-dirApertura * (anchoPuerta * 0.5f));
			CrearCaja(nodoPan, $"ZocaloFijo_{sufijo}", posFijo + Vector3.Up * 0.34f, basisSur, new Vector3(anchoFijo, 0.68f, 0.18f), matPiedra, _visDetalle, true, colPan);
			CrearPanelMuro(nodoPan, $"VidrioFijo_{sufijo}", posFijo + Vector3.Up * 0.68f, nS, anchoFijo, 2.00f, matVidrioTransp, _visHito);

			// Puerta batiente de vidrio transparente con marco verde esmeralda y manilla plateada (abre hacia adentro!)
			Vector3 posPuertaCentro = posVano + uS * (dirApertura * (anchoFijo * 0.5f));
			Vector3 posBisagra = posPuertaCentro - uS * (anchoPuerta * 0.5f);
			var pivote = new Node3D { Name = $"PivotePuertaVidrio_{sufijo}", Transform = new Transform3D(basisSur, posBisagra) };
			nodoPan.AddChild(pivote);

			var cuerpo = new AnimatableBody3D { Name = $"BodyPuertaVidrio_{sufijo}", SyncToPhysics = true };
			int accId = _accesos.Count;
			cuerpo.SetMeta("hito_acceso_id", accId);
			pivote.AddChild(cuerpo);

			// Marco perimetral verde esmeralda + vidrio transparente central + manilla metálica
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
				PivoteA = pivote,
				AngA = Mathf.DegToRad(94.0f), // Abre hacia ADENTRO (-Z local = -nS)
				AlAbrir = () =>
				{
					_panaderiaPuertaAbierta = true;
					if (!_panaderiaActiva && _regPanaderia != null && !_regPanaderia.Destruido && _interiorPanaderia != null)
					{
						_panaderiaActiva = true;
						_interiorPanaderia.Visible = true;
						_regPanaderia.InteriorActivo = true;
						_mundo?.ReconstruirChunk(_regPanaderia.Chunk);
					}
				}
			});
		}

		CrearVanoVidrioConPuerta("Izq", -0.31f, 1.0f);
		CrearVanoVidrioConPuerta("Der", 0.31f, -1.0f);

		// Pared lateral Oeste de la Panadería (friso blanco + zócalo piedra laja real de Foto #23-#24) + Rigo Licorería (#25)
		Vector3 midParedW = esqSW + uWNorth * 4.9f;
		float yW = Suelo(midParedW.X, midParedW.Z);
		CrearCaja(nodoPan, "ParedOesteZocaloPiedra", new Vector3(midParedW.X, yW + 0.55f, midParedW.Z) + nW * 0.14f, basisOeste, new Vector3(6.6f, 1.10f, 0.22f), matPiedra, _visHito);
		CrearCaja(nodoPan, "ParedOesteFrisoBlanco", new Vector3(midParedW.X, yW + 1.95f, midParedW.Z) + nW * 0.13f, basisOeste, new Vector3(6.6f, 1.72f, 0.20f), matFrisoBlanco, _visHito);

		// Rigo Licorería Sports Bar sobre Calle Colón (#25)
		Vector3 posRigo = esqSW + uWNorth * 24.5f;
		float yR = Suelo(posRigo.X, posRigo.Z);
		CrearPanelMuro(nodoPan, "VallaRigoLicoreria", new Vector3(posRigo.X, yR + 2.95f, posRigo.Z) + nW * 0.26f, nW, 4.4f, 1.80f, CrearMatTextura("licoreria_rigo_valla.jpg", 0.50f), _visDetalle);
		CrearCaja(nodoPan, "ToldoRojoRigo", new Vector3(posRigo.X, yR + 2.70f, posRigo.Z) + nW * 0.72f, basisOeste, new Vector3(4.5f, 0.42f, 1.10f), CrearMatColor(new Color(0.84f, 0.16f, 0.12f), 0.65f), _visDetalle);

		CrearTachasPasoPeatonal(nodoPan, new Vector2(-156.2f, -372.8f), nS, uS);

		// 3) INTERIOR DE LA PANADERÍA + PACK DE PANADERÍA + 2 PANADEROS + 3 CLIENTES (OCULTO HASTA ENTRAR/ACERCARSE -> 0 FPS!)
		_interiorPanaderia = new Node3D
		{
			Name = "InteriorPanaderia_OnDemand",
			Transform = new Transform3D(basisSur, new Vector3(midS.X, yS, midS.Y)),
			Visible = false
		};
		AddChild(_interiorPanaderia);

		var colIntPan = new StaticBody3D { Name = "Col_InteriorPanaderia", CollisionLayer = 1, CollisionMask = 1 };
		_interiorPanaderia.AddChild(colIntPan);

		float wInt = anchoPan - 0.30f;
		float dInt = 11.2f;
		float hInt = 3.55f;

		var matPisoPan = CrearMatColor(new Color(0.92f, 0.87f, 0.78f), 0.55f);
		var matParedInt = CrearMatColor(new Color(0.96f, 0.93f, 0.86f), 0.85f);
		var matTechoInt = CrearMatColor(new Color(0.94f, 0.94f, 0.93f), 0.85f);
		var matMostrador = CrearMatColor(new Color(0.45f, 0.24f, 0.12f), 0.60f);
		var matVidrioVitrina = CrearMatColor(new Color(0.82f, 0.95f, 0.98f, 0.32f), 0.10f, 0.12f, doubleSided: true);
		var matPanDorado = CrearMatColor(new Color(0.82f, 0.56f, 0.24f), 0.78f);
		var matPanJamon = CrearMatColor(new Color(0.68f, 0.38f, 0.15f), 0.72f);
		var matTorta = CrearMatColor(new Color(0.96f, 0.82f, 0.86f), 0.65f);
		var matAcero = CrearMatColor(new Color(0.76f, 0.79f, 0.82f), 0.32f, 0.68f);

		// Cascarón interior navegable (piso, techo, pared trasera, paredes laterales) -> eje -Z local es HACIA ADENTRO!
		CrearCaja(_interiorPanaderia, "PisoPan", new Vector3(0, 0.04f, -dInt * 0.5f), Basis.Identity, new Vector3(wInt, 0.10f, dInt), matPisoPan, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "TechoPan", new Vector3(0, hInt, -dInt * 0.5f), Basis.Identity, new Vector3(wInt + 0.3f, 0.24f, dInt + 0.3f), matTechoInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedFondoPan", new Vector3(0, hInt * 0.5f, -dInt), Basis.Identity, new Vector3(wInt + 0.3f, hInt, 0.30f), matParedInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedIzqPan", new Vector3(-wInt * 0.5f, hInt * 0.5f, -dInt * 0.5f), Basis.Identity, new Vector3(0.30f, hInt, dInt), matParedInt, _visDetalle, true, colIntPan);
		CrearCaja(_interiorPanaderia, "ParedDerPan", new Vector3(wInt * 0.5f, hInt * 0.5f, -dInt * 0.5f), Basis.Identity, new Vector3(0.30f, hInt, dInt), matParedInt, _visDetalle, true, colIntPan);

		// Iluminación LED cálida interior (sin sombras para 0 impacto FPS!)
		var luzPan = new OmniLight3D { Position = new Vector3(0, hInt - 0.45f, -4.5f), LightColor = new Color(1.0f, 0.93f, 0.78f), LightEnergy = 1.65f, OmniRange = 11.5f, ShadowEnabled = false };
		_interiorPanaderia.AddChild(luzPan);

		// 2 Vitrinas de panadería y pastelería (izquierda y derecha) con panes, pan de jamón y tortas
		foreach (float xVit in new[] { -2.05f, 1.85f })
		{
			CrearCaja(_interiorPanaderia, $"MostradorBase_{xVit:F1}", new Vector3(xVit, 0.52f, -4.8f), Basis.Identity, new Vector3(3.15f, 0.96f, 0.95f), matMostrador, _visDetalle, true, colIntPan);
			CrearCaja(_interiorPanaderia, $"VitrinaVidrio_{xVit:F1}", new Vector3(xVit, 1.24f, -4.78f), Basis.Identity, new Vector3(3.10f, 0.52f, 0.86f), matVidrioVitrina, _visDetalle);
			// Bandejas con panes canilla, pan de jamón y tortas dentro de la vitrina
			for (int k = -2; k <= 2; k++)
			{
				float bx = xVit + k * 0.55f;
				CrearCaja(_interiorPanaderia, $"Bandeja_{xVit:F1}_{k}", new Vector3(bx, 1.03f, -4.78f), Basis.Identity, new Vector3(0.46f, 0.04f, 0.62f), matAcero, _visDetalle);
				if (xVit < 0)
				{
					// Panes canilla y Pan de Jamón dorados
					CrearCaja(_interiorPanaderia, $"PanA_{k}", new Vector3(bx - 0.08f, 1.11f, -4.78f), Basis.Identity, new Vector3(0.14f, 0.11f, 0.48f), k % 2 == 0 ? matPanDorado : matPanJamon, _visDetalle);
					CrearCaja(_interiorPanaderia, $"PanB_{k}", new Vector3(bx + 0.10f, 1.11f, -4.78f), Basis.Identity, new Vector3(0.14f, 0.11f, 0.48f), matPanDorado, _visDetalle);
				}
				else
				{
					// Tortas y pasteles
					_interiorPanaderia.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 0.16f, RadialSegments = 10 }, Position = new Vector3(bx, 1.13f, -4.78f), MaterialOverride = k % 2 == 0 ? matTorta : matPanJamon, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				}
			}
		}

		// Equipamiento real GLB (caja registradora, nevera de bebidas, estantes de pan, horno, mesita de café)
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/corotos/caja_registradora.glb", new Vector3(-0.05f, 1.02f, -4.75f), 0.0f, new Vector3(0.55f, 0.48f, 0.50f));
		CrearCaja(_interiorPanaderia, "MesonCaja", new Vector3(-0.05f, 0.50f, -4.80f), Basis.Identity, new Vector3(0.95f, 0.96f, 0.95f), matMostrador, _visDetalle, true, colIntPan);
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/nevera_industrial.glb", new Vector3(-3.35f, 0.08f, -8.4f), 0.0f, new Vector3(1.25f, 2.15f, 0.90f));
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(-0.2f, 0.08f, -9.2f), 0.0f, new Vector3(2.8f, 2.25f, 0.65f));
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/estufa_industrial.glb", new Vector3(2.85f, 0.08f, -9.0f), 0.0f, new Vector3(1.65f, 1.25f, 0.95f));
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/mesa_restaurante.glb", new Vector3(-2.65f, 0.08f, -2.35f), 0.0f, new Vector3(0.95f, 0.78f, 0.95f));
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/silla_restaurante.glb", new Vector3(-2.65f, 0.08f, -1.65f), Mathf.Pi, new Vector3(0.52f, 0.85f, 0.52f));
		ColocarModeloGlb(_interiorPanaderia, "res://modelos/interiores/restaurante/silla_restaurante.glb", new Vector3(-2.65f, 0.08f, -3.05f), 0.0f, new Vector3(0.52f, 0.85f, 0.52f));

		// Letrero interior menú Panadería
		_interiorPanaderia.AddChild(new Label3D
		{
			Text = "LA NUEVA MANSIÓN DEL TRIGO IV\nPAN CANILLA · PAN DE JAMÓN · CAFÉ · CHARCUTERÍA",
			Position = new Vector3(0.0f, 2.65f, -9.6f),
			FontSize = 26,
			PixelSize = 0.0085f,
			Modulate = new Color(1.0f, 0.88f, 0.38f),
			OutlineSize = 6
		});

		// Personal atendiendo (2 panaderos/cajeros detrás del mostrador) + 3 clientes comprando
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(-1.45f, 0.08f, -6.15f), 0.0f, new Color(0.96f, 0.96f, 0.96f), new Color(0.18f, 0.22f, 0.28f), new Color(0.78f, 0.58f, 0.44f), new Color(0.94f, 0.94f, 0.92f), true, true, 0.0f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(1.15f, 0.08f, -6.15f), 0.0f, new Color(0.96f, 0.96f, 0.96f), new Color(0.20f, 0.20f, 0.24f), new Color(0.62f, 0.43f, 0.31f), new Color(0.14f, 0.52f, 0.26f), true, true, 1.9f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(-1.55f, 0.08f, -3.55f), Mathf.Pi, new Color(0.22f, 0.52f, 0.86f), new Color(0.16f, 0.22f, 0.34f), new Color(0.84f, 0.65f, 0.50f), null, false, false, 0.7f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(0.85f, 0.08f, -3.45f), Mathf.Pi - 0.18f, new Color(0.88f, 0.32f, 0.44f), new Color(0.20f, 0.20f, 0.26f), new Color(0.55f, 0.36f, 0.24f), null, false, false, 2.5f));
		_npcsPanaderia.Add(CrearNpcLigero(_interiorPanaderia, new Vector3(2.35f, 0.08f, -2.55f), Mathf.Pi + 0.30f, new Color(0.92f, 0.76f, 0.24f), new Color(0.22f, 0.26f, 0.32f), new Color(0.74f, 0.54f, 0.40f), null, false, false, 4.1f));
	}

	// =========================================================================
	// 5B. TU CASA REAL (#519, al lado Este de la Panadería):
	//     Mitad Derecha: Portón Negro Doble (2 hojas abren hacia ADENTRO) + Puerta peatonal incrustada (abre hacia ADENTRO)
	//     Mitad Izquierda: Local Alquilado CARPINTERÍA (Santamaría azul, horario 8AM-2AM, 3 carpinteros, muebles en acera y pack taller)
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

		var matCrema = CrearMatColor(new Color(0.88f, 0.85f, 0.80f), 0.88f);
		var matSantamariaAzul = CrearMatColor(new Color(0.11f, 0.35f, 0.50f), 0.50f, 0.35f);
		var matOscuro = CrearMatColor(new Color(0.09f, 0.10f, 0.12f), 0.90f);
		var matGalv = CrearMatColor(new Color(0.68f, 0.72f, 0.76f), 0.45f, 0.45f);
		var matNegroPorton = CrearMatColor(new Color(0.14f, 0.14f, 0.15f), 0.58f, 0.42f);
		var matBordePorton = CrearMatColor(new Color(0.08f, 0.08f, 0.09f), 0.48f, 0.55f);
		var matManilla = CrearMatColor(new Color(0.82f, 0.84f, 0.86f), 0.30f, 0.75f);

		// Pilares frontales de fachada (Izq, Separador Central Carpintería/Casa, Der) + dintel superior
		float altoPB = 3.25f;
		CrearCaja(nodo519, "PilarIzq519", new Vector3(mid.X, yS + altoPB * 0.5f, mid.Y) + outN * 0.14f - right * (bAncho * 0.47f), basis, new Vector3(0.55f, altoPB, 0.28f), matCrema, _visHito, true, col519);
		CrearCaja(nodo519, "PilarCentro519", new Vector3(mid.X, yS + altoPB * 0.5f, mid.Y) + outN * 0.14f - right * 0.15f, basis, new Vector3(0.65f, altoPB, 0.28f), matCrema, _visHito, true, col519);
		CrearCaja(nodo519, "PilarDer519", new Vector3(mid.X, yS + altoPB * 0.5f, mid.Y) + outN * 0.14f + right * (bAncho * 0.47f), basis, new Vector3(0.55f, altoPB, 0.28f), matCrema, _visHito, true, col519);
		CrearCaja(nodo519, "DintelPB519", new Vector3(mid.X, yS + 2.95f, mid.Y) + outN * 0.14f, basis, new Vector3(bAncho, 0.62f, 0.28f), matCrema, _visHito, true, col519);

		// 2ª planta real (Foto #27): antepecho metálico + terraza techada en voladizo
		CrearCaja(nodo519, "AntepechoBalcon", new Vector3(mid.X, yS + 3.72f, mid.Y) + outN * 0.24f, basis, new Vector3(bAncho * 0.96f, 1.05f, 0.22f), matGalv, _visHito);
		CrearPanelMuro(nodo519, "SombraTerraza", new Vector3(mid.X, yS + 4.22f, mid.Y) + outN * 0.15f, outN, bAncho * 0.92f, 2.15f, matOscuro, _visHito);
		CrearCaja(nodo519, "TechoTerrazaVoladizo", new Vector3(mid.X, yS + 6.40f, mid.Y) + outN * 0.52f, basis, new Vector3(bAncho + 0.45f, 0.26f, 1.45f), matGalv, _visHito);

		// --- MITAD IZQUIERDA: SANTAMARÍA AZUL ENROLLABLE DE LA CARPINTERÍA (abierta 8AM–2AM) ---
		float anchoSanta = 3.25f;
		float altoSanta = 2.62f;
		Vector3 posSanta = new Vector3(mid.X, yS, mid.Y) + outN * 0.12f - right * (bAncho * 0.26f);
		CrearCaja(nodo519, "AleroCarpinteria", posSanta + Vector3.Up * (altoSanta + 0.10f) + outN * 0.34f, basis, new Vector3(anchoSanta + 0.32f, 0.16f, 0.68f), matSantamariaAzul, _visDetalle);

		var nodoSanta = new Node3D { Name = "SantaMariaCarpinteria", Transform = new Transform3D(basis, posSanta) };
		nodo519.AddChild(nodoSanta);
		var bodySanta = new AnimatableBody3D { Name = "BodySantaCarpinteria", SyncToPhysics = true };
		int idSanta = _accesos.Count;
		bodySanta.SetMeta("hito_acceso_id", idSanta);
		nodoSanta.AddChild(bodySanta);

		var visSanta = new Node3D { Name = "VisSantaCarpinteria" };
		visSanta.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoSanta, altoSanta, 0.08f) }, Position = new Vector3(0.0f, altoSanta * 0.5f, 0.0f), MaterialOverride = matSantamariaAzul, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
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
			AltoSanta = altoSanta
		};
		_accesos.Add(_santaCarpinteria);
		AplicarEstadoAcceso(_santaCarpinteria);

		// --- MITAD DERECHA: PORTÓN NEGRO DOBLE (2 HOJAS HACIA ADENTRO) + PUERTA PEATONAL INCRUSTADA EN HOJA DERECHA (HACIA ADENTRO!) ---
		float anchoPorton = 3.70f;
		float altoPorton = 2.62f;
		float anchoHoja = anchoPorton * 0.5f - 0.015f;
		Vector3 posPortonCentro = new Vector3(mid.X, yS, mid.Y) + outN * 0.12f + right * (bAncho * 0.23f);

		int idPortonDoble = _accesos.Count;

		// Hoja Izquierda (bisagra en extremo izquierdo, rota +92° hacia ADENTRO!)
		var pivIzq = new Node3D { Name = "PivotePortonNegro_Izq", Transform = new Transform3D(basis, posPortonCentro - right * (anchoPorton * 0.5f)) };
		nodo519.AddChild(pivIzq);
		var bodyIzq = new AnimatableBody3D { Name = "BodyPortonNegro_Izq", SyncToPhysics = true };
		bodyIzq.SetMeta("hito_acceso_id", idPortonDoble);
		pivIzq.AddChild(bodyIzq);
		bodyIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoHoja, altoPorton, 0.08f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Paneles en relieve estilo portón metálico negro de Foto #28
		bodyIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(anchoHoja - 0.14f, 0.06f, 0.10f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.52f, 0.0f), MaterialOverride = matBordePorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyIzq.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(anchoHoja, altoPorton, 0.12f) }, Position = new Vector3(anchoHoja * 0.5f, altoPorton * 0.5f, 0.0f) });

		// Hoja Derecha (bisagra en extremo derecho, rota -92° hacia ADENTRO!) con marco alrededor de la PUERTA PEATONAL INCRUSTADA
		var pivDer = new Node3D { Name = "PivotePortonNegro_Der", Transform = new Transform3D(basis, posPortonCentro + right * (anchoPorton * 0.5f)) };
		nodo519.AddChild(pivDer);
		var bodyDer = new AnimatableBody3D { Name = "BodyPortonNegro_Der", SyncToPhysics = true };
		bodyDer.SetMeta("hito_acceso_id", idPortonDoble);
		pivDer.AddChild(bodyDer);

		float wPuertaInc = 0.88f;
		float hPuertaInc = 2.06f;
		float xPuertaDerLocal = -0.34f; // La puerta incrustada queda en x=[-1.22 .. -0.34] dentro de la hoja derecha [-anchoHoja .. 0]
		float xPuertaIzqLocal = xPuertaDerLocal - wPuertaInc;
		float wFranjaDer = -xPuertaDerLocal;
		float wFranjaIzq = anchoHoja + xPuertaIzqLocal;

		// Marco fijo de la hoja derecha rodeando el vano de la puerta peatonal incrustada
		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wFranjaDer, altoPorton, 0.08f) }, Position = new Vector3(-wFranjaDer * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wFranjaIzq, altoPorton, 0.08f) }, Position = new Vector3(-anchoHoja + wFranjaIzq * 0.5f, altoPorton * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		float hDintelInc = altoPorton - hPuertaInc;
		bodyDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc, hDintelInc, 0.08f) }, Position = new Vector3(xPuertaIzqLocal + wPuertaInc * 0.5f, hPuertaInc + hDintelInc * 0.5f, 0.0f), MaterialOverride = matNegroPorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyDer.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wFranjaDer, altoPorton, 0.12f) }, Position = new Vector3(-wFranjaDer * 0.5f, altoPorton * 0.5f, 0.0f) });
		bodyDer.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wFranjaIzq, altoPorton, 0.12f) }, Position = new Vector3(-anchoHoja + wFranjaIzq * 0.5f, altoPorton * 0.5f, 0.0f) });

		_accesos.Add(new AccesoHito
		{
			Id = idPortonDoble,
			Tipo = TipoAccesoHito.PortonNegroDobleAdentro,
			EtiquetaAbrir = "ABRIR PORTÓN NEGRO (2 HOJAS)",
			EtiquetaCerrar = "CERRAR PORTÓN NEGRO",
			PivoteA = pivIzq,
			PivoteB = pivDer,
			AngA = Mathf.DegToRad(92.0f),  // Hoja izquierda abre hacia ADENTRO (-Z local)
			AngB = Mathf.DegToRad(-92.0f), // Hoja derecha abre hacia ADENTRO (-Z local)
			AlAbrir = ActivarCasa519Inmediato
		});

		// PUERTA PEATONAL INCRUSTADA DENTRO DE LA HOJA DERECHA (hija de pivDer -> acompaña a la hoja y TAMBIÉN abre hacia ADENTRO de forma independiente!)
		int idPuertaInc = _accesos.Count;
		var pivPuertaInc = new Node3D { Name = "PivotePuertaPeatonalIncrustada", Position = new Vector3(xPuertaDerLocal, 0.0f, 0.0f) };
		pivDer.AddChild(pivPuertaInc);
		var bodyPuertaInc = new AnimatableBody3D { Name = "BodyPuertaPeatonalIncrustada", SyncToPhysics = true };
		bodyPuertaInc.SetMeta("hito_acceso_id", idPuertaInc);
		pivPuertaInc.AddChild(bodyPuertaInc);

		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc - 0.03f, hPuertaInc - 0.03f, 0.075f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc * 0.5f, 0.0f), MaterialOverride = CrearMatColor(new Color(0.17f, 0.17f, 0.19f), 0.52f, 0.48f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Perfil remarcado de la puerta incrustada + manilla
		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(wPuertaInc, 0.05f, 0.095f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc - 0.025f, 0.0f), MaterialOverride = matBordePorton, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuertaInc.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.24f, 0.14f) }, Position = new Vector3(-wPuertaInc + 0.12f, 1.04f, 0.0f), MaterialOverride = matManilla, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		bodyPuertaInc.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(wPuertaInc - 0.02f, hPuertaInc, 0.11f) }, Position = new Vector3(-wPuertaInc * 0.5f, hPuertaInc * 0.5f, 0.0f) });

		_accesos.Add(new AccesoHito
		{
			Id = idPuertaInc,
			Tipo = TipoAccesoHito.PuertaPeatonalPortonAdentro,
			EtiquetaAbrir = "ABRIR PUERTA DEL PORTÓN",
			EtiquetaCerrar = "CERRAR PUERTA DEL PORTÓN",
			PivoteA = pivPuertaInc,
			AngA = Mathf.DegToRad(-95.0f), // Bisagra a la derecha -> rota -95° hacia ADENTRO (-Z local)!
			AlAbrir = ActivarCasa519Inmediato
		});

		// --- INTERIOR BAJO DEMANDA DE TU CASA #519 + CARPINTERÍA (0 FPS cuando no hay ningún avatar cerca!) ---
		_interiorCasa519 = new Node3D
		{
			Name = "InteriorCasa519_Carpinteria_OnDemand",
			Transform = new Transform3D(basis, new Vector3(mid.X, yS, mid.Y)),
			Visible = false
		};
		AddChild(_interiorCasa519);

		var colInt519 = new StaticBody3D { Name = "Col_InteriorCasa519", CollisionLayer = 1, CollisionMask = 1 };
		_interiorCasa519.AddChild(colInt519);

		float w519 = bAncho - 0.24f;
		float d519 = 12.0f;
		float h519 = 3.45f;

		var matCemento = CrearMatColor(new Color(0.68f, 0.67f, 0.64f), 0.90f);
		var matPared519 = CrearMatColor(new Color(0.92f, 0.90f, 0.85f), 0.88f);
		var matMaderaPino = CrearMatColor(new Color(0.76f, 0.56f, 0.34f), 0.78f);
		var matMaderaCedro = CrearMatColor(new Color(0.54f, 0.31f, 0.16f), 0.72f);
		var matAserrin = CrearMatColor(new Color(0.86f, 0.72f, 0.48f), 0.95f);
		var matAceroSierra = CrearMatColor(new Color(0.74f, 0.77f, 0.80f), 0.30f, 0.75f);

		// Cascarón interior (piso, techo, paredes laterales, pared trasera y tabique divisor entre Carpintería izq y Garaje/Casa der)
		CrearCaja(_interiorCasa519, "Piso519", new Vector3(0, 0.04f, -d519 * 0.5f), Basis.Identity, new Vector3(w519, 0.10f, d519), matCemento, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "Techo519", new Vector3(0, h519, -d519 * 0.5f), Basis.Identity, new Vector3(w519 + 0.3f, 0.24f, d519 + 0.3f), matPared519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedFondo519", new Vector3(0, h519 * 0.5f, -d519), Basis.Identity, new Vector3(w519 + 0.3f, h519, 0.30f), matPared519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedIzq519", new Vector3(-w519 * 0.5f, h519 * 0.5f, -d519 * 0.5f), Basis.Identity, new Vector3(0.30f, h519, d519), matPared519, _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "ParedDer519", new Vector3(w519 * 0.5f, h519 * 0.5f, -d519 * 0.5f), Basis.Identity, new Vector3(0.30f, h519, d519), matPared519, _visDetalle, true, colInt519);
		// Tabique divisor entre local de Carpintería (X < -0.15) y Garaje/Entrada de Tu Casa (X > -0.15)
		CrearCaja(_interiorCasa519, "TabiqueDivisorCarpinteria", new Vector3(-0.15f, h519 * 0.5f, -d519 * 0.48f), Basis.Identity, new Vector3(0.24f, h519, d519 * 0.92f), matPared519, _visDetalle, true, colInt519);

		// Luz interior taller (sin sombras -> 0 caída FPS)
		_interiorCasa519.AddChild(new OmniLight3D { Position = new Vector3(-2.15f, h519 - 0.45f, -4.5f), LightColor = new Color(1.0f, 0.94f, 0.80f), LightEnergy = 1.55f, OmniRange = 10.5f, ShadowEnabled = false });

		// --- PACK DE CARPINTERÍA DENTRO DEL LOCAL (X en [-4.1 .. -0.35]) ---
		// 1) Banco de carpintero robusto + prensa metálica + tablón en trabajo
		CrearCaja(_interiorCasa519, "BancoCarpinteroTop", new Vector3(-2.45f, 0.88f, -5.2f), Basis.Identity, new Vector3(2.35f, 0.12f, 0.92f), matMaderaPino, _visDetalle, true, colInt519);
		foreach (float lx in new[] { -3.45f, -1.45f })
			foreach (float lz in new[] { -5.55f, -4.85f })
				CrearCaja(_interiorCasa519, $"PataBanco_{lx:F1}_{lz:F1}", new Vector3(lx, 0.44f, lz), Basis.Identity, new Vector3(0.12f, 0.84f, 0.12f), matMaderaCedro, _visDetalle);
		CrearCaja(_interiorCasa519, "PrensaMetal", new Vector3(-1.32f, 0.82f, -4.85f), Basis.Identity, new Vector3(0.26f, 0.16f, 0.22f), matAceroSierra, _visDetalle);

		// 2) Sierra circular de mesa (con disco de acero y guía)
		CrearCaja(_interiorCasa519, "SierraMesaBase", new Vector3(-2.10f, 0.46f, -2.95f), Basis.Identity, new Vector3(0.95f, 0.84f, 0.95f), CrearMatColor(new Color(0.16f, 0.36f, 0.56f), 0.55f, 0.35f), _visDetalle, true, colInt519);
		CrearCaja(_interiorCasa519, "SierraMesaTop", new Vector3(-2.10f, 0.90f, -2.95f), Basis.Identity, new Vector3(1.18f, 0.06f, 1.05f), matAceroSierra, _visDetalle);
		_interiorCasa519.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.02f, RadialSegments = 14 }, Position = new Vector3(-2.10f, 0.97f, -2.95f), Rotation = new Vector3(0.0f, 0.0f, Mathf.Pi * 0.5f), MaterialOverride = matAceroSierra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// 3) Pilas de tablones de madera (pino/cedro) + viruta/aserrín en el piso + latas de barniz + muebles en armado
		for (int t = 0; t < 5; t++)
		{
			CrearCaja(_interiorCasa519, $"TablonApilado_{t}", new Vector3(-3.65f, 0.14f + t * 0.09f, -7.8f), Basis.Identity, new Vector3(0.62f, 0.07f, 3.20f), t % 2 == 0 ? matMaderaPino : matMaderaCedro, _visDetalle);
		}
		CrearCaja(_interiorCasa519, "AserrinPiso", new Vector3(-2.25f, 0.095f, -4.1f), Basis.Identity, new Vector3(1.85f, 0.02f, 1.55f), matAserrin, _visDetalle);
		// Latas de barniz/pega en el banco
		foreach (float bx in new[] { -3.20f, -2.92f })
			_interiorCasa519.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.22f, RadialSegments = 10 }, Position = new Vector3(bx, 1.05f, -5.40f), MaterialOverride = CrearMatColor(new Color(0.85f, 0.62f, 0.14f), 0.35f, 0.45f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		// Muebles y herramientas dentro del taller
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/escritorio_estudio.glb", new Vector3(-1.35f, 0.08f, -8.5f), 0.0f, new Vector3(1.45f, 0.85f, 0.80f));
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/estante_mercancia.glb", new Vector3(-0.65f, 0.08f, -5.2f), -Mathf.Pi * 0.5f, new Vector3(2.2f, 2.1f, 0.55f));
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(-1.55f, 0.08f, -7.3f), 0.4f, new Vector3(0.55f, 0.90f, 0.55f));

		// Letrero taller Carpintería
		_interiorCasa519.AddChild(new Label3D
		{
			Text = "CARPINTERÍA · MUEBLES A MEDIDA\nHORARIO: 8:00 AM – 2:00 AM",
			Position = new Vector3(-2.15f, 2.72f, -9.8f),
			FontSize = 24,
			PixelSize = 0.0085f,
			Modulate = new Color(0.98f, 0.82f, 0.42f),
			OutlineSize = 6
		});

		// --- MUEBLES EXHIBIDOS EN LA ACERA (solo visibles de 8:00 AM a 2:00 AM y cuando hay avatar cerca!) ---
		_exhibicionAceraCarpinteria = new Node3D { Name = "ExhibicionMuebles_Acera" };
		_interiorCasa519.AddChild(_exhibicionAceraCarpinteria);
		// +Z local = HACIA LA ACERA (frente al local de carpintería, sin invadir el asfalto!)
		ColocarModeloGlb(_exhibicionAceraCarpinteria, "res://modelos/interiores/corotos/mesa_comedor.glb", new Vector3(-2.65f, 0.05f, 1.05f), 0.12f, new Vector3(1.35f, 0.80f, 0.85f));
		ColocarModeloGlb(_exhibicionAceraCarpinteria, "res://modelos/interiores/corotos/silla_comedor.glb", new Vector3(-3.55f, 0.05f, 1.05f), 0.65f, new Vector3(0.52f, 0.88f, 0.52f));
		ColocarModeloGlb(_exhibicionAceraCarpinteria, "res://modelos/interiores/restaurante/taburete_barra.glb", new Vector3(-1.65f, 0.05f, 1.12f), 0.0f, new Vector3(0.45f, 0.72f, 0.45f));
		ColocarModeloGlb(_exhibicionAceraCarpinteria, "res://modelos/interiores/corotos/escaparate_closet.glb", new Vector3(-0.95f, 0.05f, 0.78f), 0.0f, new Vector3(0.92f, 1.85f, 0.56f));

		// --- EXACTAMENTE 3 CARPINTEROS ATENDIENDO (solo activos 8:00 AM – 2:00 AM y cerca!) ---
		_nodoCarpinteros = new Node3D { Name = "Carpinteros_3Personas" };
		_interiorCasa519.AddChild(_nodoCarpinteros);
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-2.15f, 0.08f, -3.75f), 0.0f, new Color(0.24f, 0.44f, 0.72f), new Color(0.18f, 0.22f, 0.30f), new Color(0.76f, 0.55f, 0.41f), new Color(0.52f, 0.34f, 0.18f), false, true, 0.2f));
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-2.55f, 0.08f, -6.05f), 0.15f, new Color(0.84f, 0.82f, 0.76f), new Color(0.22f, 0.25f, 0.30f), new Color(0.62f, 0.44f, 0.32f), new Color(0.46f, 0.28f, 0.14f), false, true, 2.1f));
		_npcsCarpinteria.Add(CrearNpcLigero(_nodoCarpinteros, new Vector3(-1.35f, 0.08f, -1.25f), -0.25f, new Color(0.28f, 0.56f, 0.42f), new Color(0.18f, 0.20f, 0.26f), new Color(0.82f, 0.62f, 0.48f), new Color(0.50f, 0.32f, 0.18f), false, true, 3.8f));

		// --- LADO DERECHO DETRÁS DEL PORTÓN NEGRO: GARAJE / PATIO DE TU CASA #519 ---
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/sofa_3puestos.glb", new Vector3(2.85f, 0.08f, -8.8f), 0.0f, new Vector3(2.15f, 0.90f, 0.95f));
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/mesita_centro.glb", new Vector3(2.85f, 0.08f, -7.2f), 0.0f, new Vector3(1.10f, 0.48f, 0.65f));
		ColocarModeloGlb(_interiorCasa519, "res://modelos/interiores/corotos/televisor_pantalla_plana.glb", new Vector3(2.85f, 1.35f, -11.6f), 0.0f, new Vector3(1.55f, 0.92f, 0.14f));
	}

	private void ActivarCasa519Inmediato()
	{
		if (!_casa519Activa && _regCasa519 != null && !_regCasa519.Destruido && _interiorCasa519 != null)
		{
			_casa519Activa = true;
			_interiorCasa519.Visible = true;
			_regCasa519.InteriorActivo = true;
			_mundo?.ReconstruirChunk(_regCasa519.Chunk);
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

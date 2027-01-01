using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Caché central y normalizador métrico para el kit CC0 (Kenney) de interiores, puertas, ventanas,
/// escaleras y corotos. Calcula el AABB real de cada .glb una sola vez y genera materiales compartidos
/// ultra-ligeros (0 sombras proyectadas, mínimo overhead de draw calls para Intel HD 4600 y Moto G15).
/// </summary>
public static class BibliotecaInteriores
{
	public sealed class ModeloMeta
	{
		public PackedScene Escena;
		public ArrayMesh MallaFusionada;
		public Aabb Limites;
		public bool Valido;
	}

	private static readonly Dictionary<string, ModeloMeta> _cacheModelos = new();
	private static ArrayMesh _mallaBombonaAmarilla;
	private static ArrayMesh _mallaBombonaGris;
	private static bool _esMovil = false;

	// Materiales compartidos (1 sola instancia global por tipo -> ahorro masivo de RAM/shaders)
	public static StandardMaterial3D MatVidrioVentana { get; private set; }
	public static StandardMaterial3D MatVidrioRotoShard { get; private set; }
	public static StandardMaterial3D MatParedInterior { get; private set; }
	public static StandardMaterial3D MatTechoInterior { get; private set; }
	public static StandardMaterial3D MatPisoCeramica { get; private set; }
	public static StandardMaterial3D MatConcretoEscalera { get; private set; }
	public static StandardMaterial3D MatEscaleraContraste { get; private set; }
	public static StandardMaterial3D MatMarcoHuecoEscalera { get; private set; }
	public static StandardMaterial3D MatBarandaMetal { get; private set; }
	public static StandardMaterial3D MatAscensorAcero { get; private set; }
	public static StandardMaterial3D MatAscensorPuerta { get; private set; }
	public static StandardMaterial3D MatLuzTechoOff { get; private set; }
	public static StandardMaterial3D MatLuzTechoOn { get; private set; }
	public static StandardMaterial3D MatBotonVerde { get; private set; }
	public static StandardMaterial3D MatBotonAmbar { get; private set; }
	public static StandardMaterial3D MatBotonRojo { get; private set; }
	public static StandardMaterial3D MatBombonaAmarilla { get; private set; }
	public static StandardMaterial3D MatBombonaGris { get; private set; }
	public static StandardMaterial3D MatMetalValvula { get; private set; }
	public static StandardMaterial3D MatMarcoAluminio { get; private set; }
	public static StandardMaterial3D MatMaderaPuertaFallback { get; private set; }
	public static StandardMaterial3D MatHierroPuertaFallback { get; private set; }
	public static StandardMaterial3D MatSantaMariaFallback { get; private set; }
	public static StandardMaterial3D MatUmbralConcreto { get; private set; }
	public static ShaderMaterial MatPantallaTvRuidoCosmico { get; private set; }

	private static bool _inicializado = false;

	public static void AsegurarInicializado()
	{
		if (_inicializado) return;
		_inicializado = true;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		MatVidrioVentana = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.68f, 0.85f, 0.96f, 0.27f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			Roughness = 0.08f,
			Metallic = 0.15f,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};

		MatVidrioRotoShard = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.80f, 0.92f, 1.0f, 0.62f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			Roughness = 0.12f,
			Metallic = 0.20f
		};

		// Paredes interiores con VertexColorUseAsAlbedo para iluminación horneada gratuita (0 OmniLight3D en móvil)
		MatParedInterior = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			AlbedoColor = Colors.White,
			Roughness = 0.92f,
			Metallic = 0.0f,
			EmissionEnabled = true,
			Emission = new Color(0.95f, 0.88f, 0.72f),
			EmissionEnergyMultiplier = 0.08f
		};

		MatTechoInterior = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.88f, 0.86f, 0.82f),
			Roughness = 0.94f,
			EmissionEnabled = true,
			Emission = new Color(0.92f, 0.88f, 0.78f),
			EmissionEnergyMultiplier = 0.12f
		};

		MatPisoCeramica = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			AlbedoColor = new Color(0.80f, 0.77f, 0.71f),
			Roughness = 0.72f,
			Metallic = 0.04f,
			EmissionEnabled = true,
			Emission = new Color(0.86f, 0.82f, 0.74f),
			EmissionEnergyMultiplier = 0.06f
		};

		MatConcretoEscalera = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.56f, 0.55f, 0.52f),
			Roughness = 0.90f
		};

		MatEscaleraContraste = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			AlbedoColor = Colors.White,
			Roughness = 0.78f,
			Metallic = 0.06f
		};

		MatMarcoHuecoEscalera = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.16f, 0.18f, 0.22f),
			Roughness = 0.65f,
			Metallic = 0.18f
		};

		MatBarandaMetal = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.20f, 0.22f, 0.25f),
			Roughness = 0.48f,
			Metallic = 0.55f
		};

		MatAscensorAcero = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.58f, 0.61f, 0.65f),
			Roughness = 0.38f,
			Metallic = 0.62f
		};

		MatAscensorPuerta = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.42f, 0.46f, 0.52f),
			Roughness = 0.34f,
			Metallic = 0.68f
		};

		MatLuzTechoOff = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.82f, 0.82f, 0.80f),
			Roughness = 0.45f
		};

		MatLuzTechoOn = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.95f, 0.80f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.90f, 0.65f),
			EmissionEnergyMultiplier = 1.65f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		MatBotonVerde = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.20f, 0.92f, 0.45f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.88f, 0.40f),
			EmissionEnergyMultiplier = 1.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		MatBotonAmbar = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.78f, 0.18f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.72f, 0.14f),
			EmissionEnergyMultiplier = 1.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		MatBotonRojo = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.24f, 0.20f),
			EmissionEnabled = true,
			Emission = new Color(0.95f, 0.22f, 0.18f),
			EmissionEnergyMultiplier = 1.4f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		// Bombona de gas típica venezolana (amarilla PDVSA Gas / gris doméstico)
		MatBombonaAmarilla = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.92f, 0.68f, 0.10f),
			Roughness = 0.46f,
			Metallic = 0.35f
		};

		MatBombonaGris = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.46f, 0.50f, 0.54f),
			Roughness = 0.50f,
			Metallic = 0.38f
		};

		MatMetalValvula = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.75f, 0.62f, 0.25f),
			Roughness = 0.35f,
			Metallic = 0.75f
		};

		MatMarcoAluminio = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.76f, 0.78f, 0.80f),
			Roughness = 0.42f,
			Metallic = 0.45f
		};

		MatMaderaPuertaFallback = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.46f, 0.28f, 0.15f),
			Roughness = 0.76f
		};

		MatHierroPuertaFallback = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.22f, 0.25f, 0.29f),
			Roughness = 0.48f,
			Metallic = 0.50f
		};

		MatSantaMariaFallback = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.36f, 0.41f, 0.47f),
			Roughness = 0.46f,
			Metallic = 0.48f
		};

		MatUmbralConcreto = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.54f, 0.53f, 0.50f),
			Roughness = 0.92f
		};

		var shTvCosmico = new Shader
		{
			Code = @"shader_type spatial;
render_mode cull_back;

varying vec3 v_local_pos;
varying vec3 v_local_nrm;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void vertex() {
	v_local_pos = VERTEX;
	v_local_nrm = NORMAL;
}

void fragment() {
	// Solo visible mirando la pantalla frontal (+Z) de frente; de lado o atrás queda vidrio oscuro
	float frenteCara = step(0.5, v_local_nrm.z);
	float frenteCam = smoothstep(0.18, 0.52, dot(normalize(NORMAL), normalize(VIEW)));
	float visFrente = frenteCara * frenteCam;

	// Ruido cósmico analógico (Fondo Cósmico de Microondas del Big Bang) animado a ~24 Hz
	float frame = floor(TIME * 24.0);
	vec2 pix = floor(v_local_pos.xy * 180.0);
	float ruidoBase = hash12(pix + vec2(frame * 17.31, frame * 9.73));
	float ruidoFino = hash12(floor(v_local_pos.xy * 340.0) + vec2(frame * 31.17, -frame * 13.41));

	// Finas líneas de escaneo CRT + onda/banda de barrido VHF
	float scan = 0.86 + 0.14 * sin(v_local_pos.y * 540.0 + TIME * 4.5);
	float barra = exp(-pow(fract(v_local_pos.y * 1.45 - TIME * 0.32) - 0.5, 2.0) * 60.0);

	float nieve = smoothstep(0.10, 0.90, mix(ruidoBase, ruidoFino, 0.45));
	float chispaCmb = step(0.962, hash12(pix + vec2(frame * 47.1, frame * 23.7)));
	vec3 colNieve = mix(vec3(0.04, 0.05, 0.07), vec3(0.93, 0.96, 1.0), nieve);
	colNieve += vec3(0.20, 0.28, 0.44) * chispaCmb + vec3(0.10, 0.13, 0.18) * barra;
	colNieve *= scan;

	vec3 vidrioApagado = vec3(0.035, 0.04, 0.048);
	ALBEDO = mix(vidrioApagado, colNieve, visFrente);
	EMISSION = colNieve * (0.95 * visFrente);
	ROUGHNESS = mix(0.22, 0.46, visFrente);
	METALLIC = 0.05;
}
"
		};
		MatPantallaTvRuidoCosmico = new ShaderMaterial { Shader = shTvCosmico };
	}

	/// <summary>
	/// Sincroniza la emisión ambiental horneada de los interiores con el ciclo día/noche de ClimaMaracay (0 luces reales).
	/// </summary>
	public static void ActualizarIluminacionNocturna(float factorOscuridad)
	{
		if (!_inicializado) return;
		float f = Mathf.Clamp(factorOscuridad, 0.0f, 1.0f);
		MatParedInterior.EmissionEnergyMultiplier = Mathf.Lerp(0.05f, 0.34f, f);
		MatTechoInterior.EmissionEnergyMultiplier = Mathf.Lerp(0.08f, 0.42f, f);
		MatLuzTechoOn.EmissionEnergyMultiplier = Mathf.Lerp(0.45f, 2.20f, f);
	}

	public static ModeloMeta ObtenerModelo(string ruta)
	{
		AsegurarInicializado();
		if (_cacheModelos.TryGetValue(ruta, out var meta)) return meta;

		meta = new ModeloMeta { Valido = false };
		if (ResourceLoader.Exists(ruta))
		{
			var packed = ResourceLoader.Load<PackedScene>(ruta);
			if (packed != null)
			{
				Node inst = packed.Instantiate();
				if (inst is Node3D n3)
				{
					Aabb aabb = CalcularAabbRecursivo(n3, Transform3D.Identity);
					if (aabb.Size.X > 0.001f && aabb.Size.Y > 0.001f)
					{
						bool esTelevisor = ruta.Contains("televisor_", StringComparison.OrdinalIgnoreCase);
						meta.Escena = packed;
						meta.MallaFusionada = HornearMallaUnica(n3, esTelevisor);
						meta.Limites = aabb;
						meta.Valido = true;
					}
				}
				inst.Free();
			}
		}
		_cacheModelos[ruta] = meta;
		return meta;
	}

	/// <summary>
	/// Fusiona todas las sub-mallas de un .glb de interior/coroto una sola vez al cargarlo (agrupadas por Material),
	/// reduciendo de 6-11 draw calls y sub-nodos a 1 solo MeshInstance3D instantáneo al hidratar casas.
	/// </summary>
	private static ArrayMesh HornearMallaUnica(Node3D raiz, bool esTelevisor = false)
	{
		var grupos = new Dictionary<Material, SurfaceTool>();
		var orden = new List<Material>();
		Material fallback = MatMaderaPuertaFallback;

		void Recorrer(Node n, Transform3D acum)
		{
			Transform3D cur = acum;
			if (n is Node3D n3) cur = acum * n3.Transform;
			if (n is MeshInstance3D mi && mi.Mesh != null)
			{
				for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
				{
					Material mat = mi.GetActiveMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s) ?? fallback;
					if (esTelevisor && MatPantallaTvRuidoCosmico != null &&
						string.Equals(mat.ResourceName, "metal", StringComparison.OrdinalIgnoreCase))
					{
						mat = MatPantallaTvRuidoCosmico;
					}
					if (!grupos.TryGetValue(mat, out var st))
					{
						st = new SurfaceTool();
						st.Begin(Mesh.PrimitiveType.Triangles);
						grupos[mat] = st;
						orden.Add(mat);
					}
					st.AppendFrom(mi.Mesh, s, cur);
				}
			}
			foreach (Node h in n.GetChildren())
			{
				if (h is StaticBody3D || h is CollisionShape3D) continue;
				Recorrer(h, cur);
			}
		}

		Recorrer(raiz, Transform3D.Identity);
		if (orden.Count == 0) return null;

		var merged = new ArrayMesh();
		for (int i = 0; i < orden.Count; i++)
		{
			grupos[orden[i]].Commit(merged);
			merged.SurfaceSetMaterial(i, orden[i]);
		}
		return merged;
	}

	/// <summary>
	/// Instancia un .glb CC0 escalado con precisión métrica a tamanoObjetivo.
	/// - Si pivoteBisagraIzq == true: origen en esquina inferior izquierda (X=0..W, Y=0..H, Z centrado) -> ideal para puertas batientes.
	/// - Si pivoteBisagraIzq == false: origen en el centro de la base (X centrado, Y=0..H, Z centrado) -> ideal para muebles/corotos.
	/// </summary>
	public static Node3D InstanciarNormalizado(
		string ruta,
		Vector3 tamanoObjetivo,
		bool pivoteBisagraIzq = false,
		bool preservarProporcion = false,
		float rotacionInternaYDeg = 0.0f)
	{
		var meta = ObtenerModelo(ruta);
		if (!meta.Valido) return null;

		Node3D modelo;
		if (meta.MallaFusionada != null)
		{
			modelo = new MeshInstance3D
			{
				Name = "BatchGLB",
				Mesh = meta.MallaFusionada,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = _esMovil ? 28.0f : 72.0f
			};
		}
		else if (meta.Escena != null)
		{
			Node inst = meta.Escena.Instantiate();
			if (inst is not Node3D m3)
			{
				inst?.QueueFree();
				return null;
			}
			DesactivarSombrasYColisionRecursivo(m3);
			modelo = m3;
		}
		else
		{
			return null;
		}

		Aabb ab = meta.Limites;
		Vector3 sz = ab.Size;
		float sx = sz.X > 0.005f ? tamanoObjetivo.X / sz.X : 1.0f;
		float sy = sz.Y > 0.005f ? tamanoObjetivo.Y / sz.Y : 1.0f;
		float szScale = sz.Z > 0.005f ? tamanoObjetivo.Z / sz.Z : 1.0f;

		if (preservarProporcion)
		{
			float sUnif = Mathf.Min(sx, Mathf.Min(sy, szScale));
			sx = sy = szScale = sUnif;
		}

		Vector3 scale = new Vector3(sx, sy, szScale);
		Vector3 center = ab.Position + sz * 0.5f;

		Vector3 offset;
		if (pivoteBisagraIzq)
		{
			// Borde izquierdo (minX) en X=0, base (minY) en Y=0, profundidad centrada en Z=0
			offset = new Vector3(-ab.Position.X * scale.X, -ab.Position.Y * scale.Y, -center.Z * scale.Z);
		}
		else
		{
			// Centrado en XZ, apoyado exacto en el piso Y=0
			offset = new Vector3(-center.X * scale.X, -ab.Position.Y * scale.Y, -center.Z * scale.Z);
		}

		var contenedor = new Node3D { Name = "VisualGLB" };
		modelo.Scale = scale;
		modelo.Position = offset;
		if (Mathf.Abs(rotacionInternaYDeg) > 0.1f)
		{
			var rotPivot = new Node3D { RotationDegrees = new Vector3(0.0f, rotacionInternaYDeg, 0.0f) };
			rotPivot.AddChild(modelo);
			contenedor.AddChild(rotPivot);
		}
		else
		{
			contenedor.AddChild(modelo);
		}
		return contenedor;
	}

	/// <summary>
	/// Construye el modelo ligero de una Bombona de Gas doméstica maracayera (10kg amarilla o 18kg gris).
	/// </summary>
	public static Node3D CrearVisualBombonaGas(bool esAmarilla)
	{
		AsegurarInicializado();
		ref ArrayMesh cache = ref (esAmarilla ? ref _mallaBombonaAmarilla : ref _mallaBombonaGris);
		if (cache == null)
		{
			Material matCuerpo = esAmarilla ? MatBombonaAmarilla : MatBombonaGris;
			var stC = new SurfaceTool();
			stC.Begin(Mesh.PrimitiveType.Triangles);
			stC.AppendFrom(new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.17f, Height = 0.46f, RadialSegments = 8, Rings = 1 }, 0, new Transform3D(Basis.Identity, new Vector3(0.0f, 0.25f, 0.0f)));
			stC.AppendFrom(new SphereMesh { Radius = 0.17f, Height = 0.18f, RadialSegments = 8, Rings = 3 }, 0, new Transform3D(Basis.Identity, new Vector3(0.0f, 0.48f, 0.0f)));
			stC.AppendFrom(new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.12f, Height = 0.10f, RadialSegments = 6, Rings = 1 }, 0, new Transform3D(Basis.Identity, new Vector3(0.0f, 0.58f, 0.0f)));

			var stV = new SurfaceTool();
			stV.Begin(Mesh.PrimitiveType.Triangles);
			stV.AppendFrom(new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.032f, Height = 0.08f, RadialSegments = 6, Rings = 1 }, 0, new Transform3D(Basis.Identity, new Vector3(0.0f, 0.59f, 0.0f)));

			var merged = new ArrayMesh();
			stC.Commit(merged);
			merged.SurfaceSetMaterial(0, matCuerpo);
			stV.Commit(merged);
			merged.SurfaceSetMaterial(1, MatMetalValvula);
			cache = merged;
		}

		var root = new Node3D { Name = "VisualBombonaGas" };
		root.AddChild(new MeshInstance3D
		{
			Mesh = cache,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = _esMovil ? 38.0f : 0.0f
		});
		return root;
	}

	private static Aabb CalcularAabbRecursivo(Node nodo, Transform3D parentXform)
	{
		Aabb total = new Aabb();
		bool tiene = false;

		Transform3D curr = parentXform;
		if (nodo is Node3D n3) curr = parentXform * n3.Transform;

		if (nodo is MeshInstance3D mi && mi.Mesh != null)
		{
			Aabb local = mi.Mesh.GetAabb();
			Aabb world = TransformarAabb(local, curr);
			total = world;
			tiene = true;
		}

		foreach (Node hijo in nodo.GetChildren())
		{
			Aabb sub = CalcularAabbRecursivo(hijo, curr);
			if (sub.Size.LengthSquared() > 1e-6f)
			{
				total = tiene ? total.Merge(sub) : sub;
				tiene = true;
			}
		}

		return tiene ? total : new Aabb(Vector3.Zero, Vector3.Zero);
	}

	private static Aabb TransformarAabb(Aabb aabb, Transform3D xform)
	{
		Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
		Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
		Vector3 p = aabb.Position;
		Vector3 s = aabb.Size;
		for (int ix = 0; ix <= 1; ix++)
		{
			for (int iy = 0; iy <= 1; iy++)
			{
				for (int iz = 0; iz <= 1; iz++)
				{
					Vector3 corner = xform * new Vector3(p.X + ix * s.X, p.Y + iy * s.Y, p.Z + iz * s.Z);
					min = new Vector3(Mathf.Min(min.X, corner.X), Mathf.Min(min.Y, corner.Y), Mathf.Min(min.Z, corner.Z));
					max = new Vector3(Mathf.Max(max.X, corner.X), Mathf.Max(max.Y, corner.Y), Mathf.Max(max.Z, corner.Z));
				}
			}
		}
		return new Aabb(min, max - min);
	}

	private static void DesactivarSombrasYColisionRecursivo(Node nodo)
	{
		if (nodo is GeometryInstance3D gi)
		{
			gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}
		// Eliminar colisiones pesadas/triangulares que pudieran venir en el .glb; usamos 1 BoxShape3D exacto
		if (nodo is StaticBody3D || nodo is CollisionShape3D)
		{
			nodo.QueueFree();
			return;
		}
		foreach (Node h in nodo.GetChildren())
		{
			DesactivarSombrasYColisionRecursivo(h);
		}
	}

	private static StandardMaterial3D _matLadrillo;
	private static StandardMaterial3D _matBotellaVidrio;
	private static StandardMaterial3D _matLataMetal;
	private static StandardMaterial3D _matHerramienta;
	private static StandardMaterial3D _matBotiquinRojo;
	private static StandardMaterial3D _matBotiquinCruz;

	/// <summary>
	/// Crea el visual 3D ligero para objetos livianos agarrables/guardables en mochila (<= 2.5 kg):
	/// 0=Ladrillo, 1=Botella de vidrio, 2=Lata metálica, 3=Herramienta/Llave, 4=Botiquín táctico.
	/// </summary>
	public static Node3D CrearVisualObjetoLiviano(int subTipo, Vector3 tam)
	{
		AsegurarInicializado();
		if (_matLadrillo == null)
		{
			_matLadrillo = new StandardMaterial3D { AlbedoColor = new Color(0.66f, 0.27f, 0.16f), Roughness = 0.92f };
			_matBotellaVidrio = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.18f, 0.62f, 0.30f, 0.80f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				Roughness = 0.12f,
				Metallic = 0.10f
			};
			_matLataMetal = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.22f, 0.18f), Roughness = 0.34f, Metallic = 0.68f };
			_matHerramienta = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.66f, 0.72f), Roughness = 0.32f, Metallic = 0.80f };
			_matBotiquinRojo = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.14f, 0.14f), Roughness = 0.48f };
			_matBotiquinCruz = new StandardMaterial3D { AlbedoColor = new Color(0.98f, 0.98f, 0.98f), Roughness = 0.55f };
		}

		var cont = new Node3D { Name = $"VisualLiviano_{subTipo}" };
		float visRange = _esMovil ? 28.0f : 65.0f;

		if (subTipo == 1) // Botella de vidrio
		{
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.042f, BottomRadius = 0.044f, Height = 0.18f, RadialSegments = 8, Rings = 1 },
				Position = new Vector3(0.0f, 0.09f, 0.0f),
				MaterialOverride = _matBotellaVidrio,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.036f, Height = 0.11f, RadialSegments = 8, Rings = 1 },
				Position = new Vector3(0.0f, 0.23f, 0.0f),
				MaterialOverride = _matBotellaVidrio,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
		}
		else if (subTipo == 2) // Lata metálica
		{
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.045f, Height = 0.15f, RadialSegments = 8, Rings = 1 },
				Position = new Vector3(0.0f, 0.075f, 0.0f),
				MaterialOverride = _matLataMetal,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
		}
		else if (subTipo == 3) // Llave inglesa / Herramienta
		{
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.045f, 0.025f, 0.32f) },
				Position = new Vector3(0.0f, 0.025f, 0.0f),
				MaterialOverride = _matHerramienta,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.030f, 0.08f) },
				Position = new Vector3(0.0f, 0.025f, -0.15f),
				MaterialOverride = _matHerramienta,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
		}
		else if (subTipo == 4) // Botiquín táctico
		{
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.28f, 0.14f, 0.22f) },
				Position = new Vector3(0.0f, 0.07f, 0.0f),
				MaterialOverride = _matBotiquinRojo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.015f, 0.04f) },
				Position = new Vector3(0.0f, 0.142f, 0.0f),
				MaterialOverride = _matBotiquinCruz,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.04f, 0.015f, 0.12f) },
				Position = new Vector3(0.0f, 0.142f, 0.0f),
				MaterialOverride = _matBotiquinCruz,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
		}
		else // 0 = Ladrillo / Escombro de obra
		{
			Vector3 sz = new Vector3(Mathf.Max(0.16f, tam.X), Mathf.Max(0.08f, tam.Y), Mathf.Max(0.10f, tam.Z));
			cont.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = sz },
				Position = new Vector3(0.0f, sz.Y * 0.5f, 0.0f),
				MaterialOverride = _matLadrillo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = visRange
			});
		}

		return cont;
	}
}

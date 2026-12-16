using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Efectos físicos y visuales de armas 3D (compatible con OpenGL Compatibility PC/Android y Forward+):
/// 1) Twin DShK 12.7mm (Opción A): cintas Object_4 (37 cartuchos) y Object_10 (36 cartuchos) ordenadas
///    exactamente de recámara a cola para ocultar bala a bala al disparar, avanzar cada eslabón hacia
///    la recámara en cada tiro, expulsar casquillos de latón y desplegar cintas nuevas al recargar.
/// 2) Calentamiento realista del cañón por arma (M16A2, Dual Deagle izq/der, Dual SMGs izq/der,
///    Sniper .50 Cal, Minigun M134, Lanzallamas, Twin DShK doble cañón y Revólver .44) mediante
///    NextPass aditivo de cuerpo negro sin alterar ninguna textura PBR original y con 0 costo en frío.
/// 3) Volutas sutiles de humo de cañón caliente tras fuego sostenido (pool fijo ligero sin GC).
/// </summary>
public sealed class EfectosArmas3D
{
	private static Shader _shaderCintaDshk;
	private static Shader _shaderCalorCanon;
	private static Shader _shaderHumoCanon;
	private static ArrayMesh _mallaCintaDerCache;
	private static ArrayMesh _mallaCintaIzqCache;
	private static SphereMesh _mallaHumoCache;
	private static CylinderMesh _mallaCasquilloCache;
	private static StandardMaterial3D _matCasquilloCache;

	private readonly struct PerfilCalor
	{
		public readonly float CalorPorDisparo;
		public readonly float VelocidadEnfriado;
		public readonly float CalorMax;
		public readonly float UmbralHumo;
		public readonly float LargoCalor;
		public readonly float RadioCalor;
		public readonly Vector3 Boca1;
		public readonly Vector3 Boca2;
		public readonly bool TieneBoca2;
		public readonly Vector3 EjeAtras;
		public readonly string[] MallasCanon;

		public PerfilCalor(
			float calorPorDisparo, float velEnfriado, float calorMax, float umbralHumo,
			float largoCalor, float radioCalor,
			Vector3 boca1, Vector3 ejeAtras, string[] mallasCanon,
			bool tieneBoca2 = false, Vector3 boca2 = default)
		{
			CalorPorDisparo = calorPorDisparo;
			VelocidadEnfriado = velEnfriado;
			CalorMax = calorMax;
			UmbralHumo = umbralHumo;
			LargoCalor = largoCalor;
			RadioCalor = radioCalor;
			Boca1 = boca1;
			Boca2 = boca2;
			TieneBoca2 = tieneBoca2;
			EjeAtras = ejeAtras.Normalized();
			MallasCanon = mallasCanon;
		}
	}

	// Clave de canal de calor:
	// 0=M16A2, 1=DeagleDer, 2=SmgDer, 3=Sniper50, 4=Minigun, 5=Flamer, 7=TwinDshk, 16=Revolver, 21=DeagleIzq, 22=SmgIzq
	private const int CanalDeagleIzq = 21;
	private const int CanalSmgIzq = 22;

	private static readonly Dictionary<int, PerfilCalor> Perfiles = new()
	{
		// M16A2: cañón delgado 5.56mm + apagallamas (rojo cereza moderado en ráfagas sostenidas)
		[0] = new PerfilCalor(
			calorPorDisparo: 0.032f, velEnfriado: 0.135f, calorMax: 0.80f, umbralHumo: 0.34f,
			largoCalor: 0.21f, radioCalor: 0.026f,
			boca1: new Vector3(-0.0044f, 0.0729f, -0.5984f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "m16a2_base_m16a2_0" }),

		// Dual Desert Eagle .50 AE (semiautomática pesada: apenas enrojece la punta si se dispara muy rápido)
		[1] = new PerfilCalor(
			calorPorDisparo: 0.048f, velEnfriado: 0.155f, calorMax: 0.56f, umbralHumo: 0.28f,
			largoCalor: 0.095f, radioCalor: 0.024f,
			boca1: new Vector3(0.0052f, 0.0874f, -0.201f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "Gun_Lowpoly_DesertEagle_0", "Barrel_Lowpoly_DesertEagle_0" }),

		// Dual SMGs (alta cadencia: freno de boca compacto se pone rojo cereza rápidamente)
		[2] = new PerfilCalor(
			calorPorDisparo: 0.028f, velEnfriado: 0.145f, calorMax: 0.78f, umbralHumo: 0.30f,
			largoCalor: 0.135f, radioCalor: 0.026f,
			boca1: new Vector3(0.0006f, 0.1538f, -0.260f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "base_smg2_0" }),

		// Sniper Antimaterial .50 Cal (cañón grueso alargado hacia +Z: pico térmico por tiro, enfría lento, voluta nítida)
		[3] = new PerfilCalor(
			calorPorDisparo: 0.145f, velEnfriado: 0.088f, calorMax: 0.62f, umbralHumo: 0.24f,
			largoCalor: 0.36f, radioCalor: 0.044f,
			boca1: new Vector3(0.0f, 0.045f, 0.628f), ejeAtras: Vector3.Forward,
			mallasCanon: new[] { "base_bmg_0" }),

		// Minigun M134 Vulcan (6 cañones rotativos a ~1100 RPM: rojo cereza -> naranja incandescente brillante)
		[4] = new PerfilCalor(
			calorPorDisparo: 0.020f, velEnfriado: 0.082f, calorMax: 1.00f, umbralHumo: 0.28f,
			largoCalor: 0.44f, radioCalor: 0.082f,
			boca1: new Vector3(0.001f, -0.0935f, -0.684f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "barrels_minigun_0" }),

		// Lanzallamas Táctico M2 (boquilla e ignitor al rojo-naranja vivo durante chorro continuo)
		[5] = new PerfilCalor(
			calorPorDisparo: 0.055f, velEnfriado: 0.125f, calorMax: 0.86f, umbralHumo: 0.26f,
			largoCalor: 0.16f, radioCalor: 0.038f,
			boca1: new Vector3(0.0368f, 0.0564f, -0.6912f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "base_flamer_0" }),

		// Twin DShK 12.7mm (doble cañón pesado y frenos de boca masivos: rojo fundido a naranja intenso, enfría lento)
		[7] = new PerfilCalor(
			calorPorDisparo: 0.036f, velEnfriado: 0.078f, calorMax: 0.96f, umbralHumo: 0.26f,
			largoCalor: 0.42f, radioCalor: 0.044f,
			boca1: new Vector3(-0.0634f, 0.0848f, -0.8274f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "Object_28" },
			tieneBoca2: true, boca2: new Vector3(0.0467f, 0.0846f, -0.8274f)),

		// Revólver Magnum .44 (solo una sutil brasa rojiza en la punta tras varios tambores rápidos + hilito de humo)
		[16] = new PerfilCalor(
			calorPorDisparo: 0.042f, velEnfriado: 0.135f, calorMax: 0.45f, umbralHumo: 0.22f,
			largoCalor: 0.085f, radioCalor: 0.018f,
			boca1: new Vector3(0.0f, 0.0727f, -0.263f), ejeAtras: Vector3.Back,
			mallasCanon: new[] { "base_revolver_0" }),
	};

	private sealed class BindingCalor
	{
		public Material MatBase;
		public ShaderMaterial MatHeat;
		public bool Activo;
	}

	private sealed class EstadoCanalCalor
	{
		public PerfilCalor Perfil;
		public float Calor = 0.0f;
		public float AcumHumo = 0.0f;
		public readonly List<BindingCalor> Bindings = new();
	}

	private sealed class VolutaHumo
	{
		public MeshInstance3D Nodo;
		public ShaderMaterial Mat;
		public Vector3 Vel;
		public float Edad;
		public float Duracion;
		public float EscalaIni;
		public float EscalaFin;
		public float AlphaMax;
		public bool Activa;
	}

	private sealed class CasquilloLaton
	{
		public MeshInstance3D Nodo;
		public Vector3 Vel;
		public Vector3 VelRot;
		public float Edad;
		public float Duracion;
		public bool Activo;
	}

	private readonly Dictionary<int, EstadoCanalCalor> _canalesCalor = new();

	// Cintas Twin DShK
	private ShaderMaterial _matCintaDer;
	private ShaderMaterial _matCintaIzq;
	private Node3D _dshkRoot;
	private float _dshkAmmoRatio = 1.0f;
	private float _dshkFeedPhase = 0.0f;
	private float _dshkReloadTimer = 0.0f;
	private float _dshkReloadDur = 1.35f;

	// Pools fijos ligeros (sin GC en combate, apto para Moto G15)
	private Node3D _contenedorVfx;
	private readonly List<VolutaHumo> _poolHumo = new();
	private int _idxHumo = 0;
	private readonly List<CasquilloLaton> _poolCasquillos = new();
	private int _idxCasquillo = 0;

	public float TwinDshkReloadPitchRad
	{
		get
		{
			if (_dshkReloadTimer <= 0.0f || _dshkReloadDur <= 0.01f) return 0.0f;
			float p = 1.0f - (_dshkReloadTimer / _dshkReloadDur);
			// Inclinación táctica suave hacia arriba al insertar las cintas nuevas y volver a apuntar
			float arco = Mathf.Sin(Mathf.Clamp(p, 0.0f, 1.0f) * Mathf.Pi);
			return arco * 0.14f;
		}
	}

	public void Limpiar()
	{
		_canalesCalor.Clear();
		_matCintaDer = null;
		_matCintaIzq = null;
		_dshkRoot = null;
		_dshkAmmoRatio = 1.0f;
		_dshkFeedPhase = 0.0f;
		_dshkReloadTimer = 0.0f;

		if (_contenedorVfx != null && GodotObject.IsInstanceValid(_contenedorVfx))
		{
			_contenedorVfx.QueueFree();
		}
		_contenedorVfx = null;
		_poolHumo.Clear();
		_poolCasquillos.Clear();
		_idxHumo = 0;
		_idxCasquillo = 0;
	}

	public void InicializarPools(Node padreHost)
	{
		if (padreHost == null || (_contenedorVfx != null && GodotObject.IsInstanceValid(_contenedorVfx))) return;
		AsegurarShadersYRecursos();

		_contenedorVfx = new Node3D { Name = "VfxArmas3DPool", TopLevel = true };
		padreHost.AddChild(_contenedorVfx);

		const int NumHumo = 14;
		for (int i = 0; i < NumHumo; i++)
		{
			var matH = new ShaderMaterial { Shader = _shaderHumoCanon };
			matH.SetShaderParameter("smoke_color", new Color(0.84f, 0.85f, 0.87f, 0.0f));
			var mi = new MeshInstance3D
			{
				Name = $"HumoCanon_{i}",
				Mesh = _mallaHumoCache,
				MaterialOverride = matH,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			_contenedorVfx.AddChild(mi);
			_poolHumo.Add(new VolutaHumo { Nodo = mi, Mat = matH });
		}

		const int NumCasquillos = 12;
		for (int i = 0; i < NumCasquillos; i++)
		{
			var mi = new MeshInstance3D
			{
				Name = $"CasquilloDshk_{i}",
				Mesh = _mallaCasquilloCache,
				MaterialOverride = _matCasquilloCache,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			_contenedorVfx.AddChild(mi);
			_poolCasquillos.Add(new CasquilloLaton { Nodo = mi });
		}
	}

	public void RegistrarArmaCalor(int canalId, Node3D weaponRoot, int perfilBaseId = -1)
	{
		if (weaponRoot == null || !GodotObject.IsInstanceValid(weaponRoot)) return;
		int pid = perfilBaseId >= 0 ? perfilBaseId : canalId;
		if (!Perfiles.TryGetValue(pid, out var perfil)) return;

		AsegurarShadersYRecursos();
		var estado = new EstadoCanalCalor { Perfil = perfil };

		foreach (string meshName in perfil.MallasCanon)
		{
			var mi = weaponRoot.FindChild(meshName, true, false) as MeshInstance3D;
			if (mi == null || mi.Mesh == null) continue;
			Transform3D relXf = CalcularTransformRelativo(mi, weaponRoot);

			int surfCount = mi.Mesh.GetSurfaceCount();
			for (int s = 0; s < surfCount; s++)
			{
				Material origMat = mi.GetActiveMaterial(s);
				if (origMat == null) continue;
				Material matBase = (Material)origMat.Duplicate();
				mi.SetSurfaceOverrideMaterial(s, matBase);

				var matHeat = new ShaderMaterial { Shader = _shaderCalorCanon };
				matHeat.SetShaderParameter("to_root_mat", Variant.From(relXf));
				matHeat.SetShaderParameter("muzzle1", perfil.Boca1);
				matHeat.SetShaderParameter("muzzle2", perfil.Boca2);
				matHeat.SetShaderParameter("has_muzzle2", perfil.TieneBoca2 ? 1.0f : 0.0f);
				matHeat.SetShaderParameter("axis_back", perfil.EjeAtras);
				matHeat.SetShaderParameter("heat_len", perfil.LargoCalor);
				matHeat.SetShaderParameter("heat_rad", perfil.RadioCalor);
				matHeat.SetShaderParameter("heat", 0.0f);

				estado.Bindings.Add(new BindingCalor
				{
					MatBase = matBase,
					MatHeat = matHeat,
					Activo = false
				});
			}
		}

		if (estado.Bindings.Count > 0)
		{
			_canalesCalor[canalId] = estado;
		}
	}

	public void ConfigurarTwinDshkCintas(Node3D dshkRoot)
	{
		if (dshkRoot == null || !GodotObject.IsInstanceValid(dshkRoot)) return;
		AsegurarShadersYRecursos();
		_dshkRoot = dshkRoot;

		_matCintaDer = PrepararUnaCintaDshk(dshkRoot, "Object_4", ref _mallaCintaDerCache);
		_matCintaIzq = PrepararUnaCintaDshk(dshkRoot, "Object_10", ref _mallaCintaIzqCache);
		AplicarUniformsCintas(_dshkAmmoRatio, 0.0f, 0.0f);
	}

	public void EstablecerMunicionTwinDshk(float ratio, bool disparando = false)
	{
		_dshkAmmoRatio = Mathf.Clamp(ratio, 0.0f, 1.0f);
		if (disparando)
		{
			_dshkFeedPhase = 1.0f;
			_dshkReloadTimer = 0.0f;
		}
		if (_dshkReloadTimer <= 0.0f)
		{
			AplicarUniformsCintas(_dshkAmmoRatio, _dshkFeedPhase, 0.0f);
		}
	}

	public void IniciarRecargaVisualTwinDshk(float duracionSeg = 1.35f)
	{
		_dshkReloadDur = Mathf.Max(0.45f, duracionSeg);
		_dshkReloadTimer = _dshkReloadDur;
		_dshkFeedPhase = 0.0f;
		_dshkAmmoRatio = 0.0f;
		AplicarUniformsCintas(0.0f, 0.0f, 1.0f);
	}

	public void RegistrarDisparo(int armaSlot, bool dualFueDerecha = true)
	{
		int canal = armaSlot switch
		{
			1 => dualFueDerecha ? 1 : CanalDeagleIzq,
			2 => dualFueDerecha ? 2 : CanalSmgIzq,
			_ => armaSlot
		};

		if (_canalesCalor.TryGetValue(canal, out var st))
		{
			// Curva ligeramente asintótica para que el calor suba de forma orgánica y realista
			float margen = Mathf.Max(0.18f, 1.0f - (st.Calor / Mathf.Max(0.01f, st.Perfil.CalorMax)) * 0.45f);
			st.Calor = Mathf.Min(st.Perfil.CalorMax, st.Calor + st.Perfil.CalorPorDisparo * margen);
		}

		if (armaSlot == 7 && _dshkReloadTimer <= 0.0f)
		{
			_dshkFeedPhase = 1.0f;
			ExpulsarCasquillosTwinDshk();
		}
	}

	/// <summary>Solo para verificación/diagnóstico visual de calor de cañones.</summary>
	public void ForzarCalorDebug(int canalId, float calorNorm)
	{
		if (_canalesCalor.TryGetValue(canalId, out var st))
		{
			st.Calor = Mathf.Clamp(calorNorm, 0.0f, st.Perfil.CalorMax);
			AplicarCalorABindings(st);
		}
	}

	public void Actualizar(
		float dt,
		int armaActiva,
		bool armaVisible,
		bool enPrimeraPersona,
		Func<int, bool, Vector3?> obtenerPosBoca)
	{
		// 1. Cintas del Twin DShK (avance por disparo y despliegue visual de recarga)
		if (_matCintaDer != null || _matCintaIzq != null)
		{
			if (_dshkReloadTimer > 0.0f)
			{
				_dshkReloadTimer = Mathf.Max(0.0f, _dshkReloadTimer - dt);
				float p = 1.0f - (_dshkReloadTimer / Mathf.Max(0.01f, _dshkReloadDur));
				// Primer 22% despeja la cinta vacía; del 22% al 95% alimenta bala por bala hacia abajo hasta llenar el lazo
				float feedFill = Mathf.Clamp((p - 0.22f) / 0.73f, 0.0f, 1.0f);
				float smoothFill = feedFill * feedFill * (3.0f - 2.0f * feedFill);
				float slide = (1.0f - smoothFill) * (feedFill > 0.001f ? 1.0f : 0.0f);
				if (_dshkReloadTimer <= 0.0f)
				{
					_dshkAmmoRatio = 1.0f;
					AplicarUniformsCintas(1.0f, 0.0f, 0.0f);
				}
				else
				{
					AplicarUniformsCintas(smoothFill, 0.0f, slide);
				}
			}
			else if (_dshkFeedPhase > 0.001f)
			{
				_dshkFeedPhase = Mathf.MoveToward(_dshkFeedPhase, 0.0f, dt * 11.5f);
				AplicarUniformsCintas(_dshkAmmoRatio, _dshkFeedPhase, 0.0f);
			}
		}

		// 2. Enfriamiento físico de todos los cañones + volutas sutiles de humo en el arma equipada caliente
		foreach (var kv in _canalesCalor)
		{
			int canal = kv.Key;
			var st = kv.Value;
			if (st.Calor > 0.0005f)
			{
				// Enfriamiento tipo ley de Newton: más rápido muy caliente, remanente tibio realista al bajar
				float tasa = st.Perfil.VelocidadEnfriado * (0.55f + 0.85f * st.Calor);
				st.Calor = Mathf.Max(0.0f, st.Calor - tasa * dt);
				AplicarCalorABindings(st);

				// Humo apenas perceptible SOLO si disparó suficiente rato seguido (calor > UmbralHumo)
				bool correspondeActiva = armaVisible && (
					canal == armaActiva ||
					(armaActiva == 1 && canal == CanalDeagleIzq) ||
					(armaActiva == 2 && canal == CanalSmgIzq));

				if (correspondeActiva && st.Calor >= st.Perfil.UmbralHumo && obtenerPosBoca != null)
				{
					float exceso = Mathf.Clamp((st.Calor - st.Perfil.UmbralHumo) / Mathf.Max(0.15f, st.Perfil.CalorMax - st.Perfil.UmbralHumo), 0.0f, 1.0f);
					// Frecuencia sutil: ~2.8 a 6.5 volutas/seg según qué tan caliente esté el cañón
					float tasaHumo = Mathf.Lerp(2.6f, 6.2f, exceso);
					st.AcumHumo += dt * tasaHumo;
					if (st.AcumHumo >= 1.0f)
					{
						st.AcumHumo -= 1.0f;
						bool esLadoIzq = canal == CanalDeagleIzq || canal == CanalSmgIzq;
						if (canal == 7)
						{
							// Twin DShK: alternar humo entre ambos cañones calientes
							bool usarIzq = (_idxHumo & 1) == 0;
							Vector3? pBoca = obtenerPosBoca(7, usarIzq);
							if (pBoca.HasValue) EmitirVolutaHumo(pBoca.Value, exceso, enPrimeraPersona, esFlamer: false);
						}
						else
						{
							Vector3? pBoca = obtenerPosBoca(armaActiva, esLadoIzq);
							if (pBoca.HasValue) EmitirVolutaHumo(pBoca.Value, exceso, enPrimeraPersona, esFlamer: canal == 5);
						}
					}
				}
			}
			else if (st.Bindings.Count > 0 && st.Bindings[0].Activo)
			{
				st.Calor = 0.0f;
				AplicarCalorABindings(st);
			}
		}

		// 3. Actualizar volutas de humo activas
		for (int i = 0; i < _poolHumo.Count; i++)
		{
			var h = _poolHumo[i];
			if (!h.Activa) continue;
			h.Edad += dt;
			if (h.Edad >= h.Duracion)
			{
				h.Activa = false;
				h.Nodo.Visible = false;
				continue;
			}
			float t = h.Edad / h.Duracion;
			// Curvatura suave ascendente del humo tibio
			h.Vel.X *= Mathf.Max(0.0f, 1.0f - dt * 1.4f);
			h.Vel.Z *= Mathf.Max(0.0f, 1.0f - dt * 1.4f);
			h.Vel.Y = Mathf.Lerp(h.Vel.Y, 0.48f, Mathf.Clamp(dt * 2.5f, 0.0f, 1.0f));
			h.Nodo.GlobalPosition += h.Vel * dt;
			float sc = Mathf.Lerp(h.EscalaIni, h.EscalaFin, Mathf.Pow(t, 0.72f));
			// Voluta alargada verticalmente como hilo real de humo tibio subiendo del cañón
			h.Nodo.Scale = new Vector3(sc * 0.68f, sc * 1.32f, sc * 0.68f);
			// Fade-in rapidísimo (0..12%) y disolución delicada hasta 0
			float env = t < 0.12f ? (t / 0.12f) : Mathf.Pow(1.0f - (t - 0.12f) / 0.88f, 1.55f);
			Color c = (Color)h.Mat.GetShaderParameter("smoke_color");
			c.A = h.AlphaMax * env;
			h.Mat.SetShaderParameter("smoke_color", c);
		}

		// 4. Actualizar casquillos de latón expulsados del Twin DShK
		for (int i = 0; i < _poolCasquillos.Count; i++)
		{
			var c = _poolCasquillos[i];
			if (!c.Activo) continue;
			c.Edad += dt;
			if (c.Edad >= c.Duracion)
			{
				c.Activo = false;
				c.Nodo.Visible = false;
				continue;
			}
			c.Vel.Y -= 9.8f * dt;
			c.Nodo.GlobalPosition += c.Vel * dt;
			c.Nodo.Rotation += c.VelRot * dt;
		}
	}

	private void EmitirVolutaHumo(Vector3 posMundo, float intensidad, bool enPrimeraPersona, bool esFlamer)
	{
		if (_poolHumo.Count == 0) return;
		var h = _poolHumo[_idxHumo];
		_idxHumo = (_idxHumo + 1) % _poolHumo.Count;

		h.Activa = true;
		h.Edad = 0.0f;
		h.Duracion = (float)GD.RandRange(0.80, 1.20);
		h.EscalaIni = Mathf.Lerp(0.32f, 0.46f, intensidad);
		h.EscalaFin = Mathf.Lerp(1.20f, 1.85f, intensidad);
		// Humo bien sutil ("apenas un poquito"): aún más translúcido en 1P para no tapar la mira
		float baseAlpha = Mathf.Lerp(0.11f, 0.21f, intensidad);
		h.AlphaMax = enPrimeraPersona ? baseAlpha * 0.65f : baseAlpha;

		h.Nodo.GlobalPosition = posMundo + new Vector3(
			(float)GD.RandRange(-0.008, 0.008),
			(float)GD.RandRange(0.004, 0.014),
			(float)GD.RandRange(-0.008, 0.008));
		h.Nodo.Scale = new Vector3(h.EscalaIni * 0.68f, h.EscalaIni * 1.25f, h.EscalaIni * 0.68f);
		h.Vel = new Vector3(
			(float)GD.RandRange(-0.14, 0.14),
			(float)GD.RandRange(0.26, 0.44),
			(float)GD.RandRange(-0.14, 0.14));

		Color tono = esFlamer
			? new Color(0.58f, 0.55f, 0.52f, 0.0f) // hollín tibio sutil en lanzallamas
			: new Color(0.84f, 0.85f, 0.88f, 0.0f); // humo claro de pólvora/aceite caliente
		h.Mat.SetShaderParameter("smoke_color", tono);
		h.Nodo.Visible = true;
	}

	private void ExpulsarCasquillosTwinDshk()
	{
		if (_poolCasquillos.Count == 0 || _dshkRoot == null || !GodotObject.IsInstanceValid(_dshkRoot) || !_dshkRoot.IsInsideTree()) return;
		Transform3D xf = _dshkRoot.GlobalTransform;
		Basis b = xf.Basis.Orthonormalized();
		// Dos ventanas de eyección laterales (izquierda y derecha de la recámara del Twin DShK)
		LanzarUnCasquillo(xf * new Vector3(0.082f, 0.078f, -0.21f), b, ladoSigno: 1.0f);
		LanzarUnCasquillo(xf * new Vector3(-0.095f, 0.078f, -0.21f), b, ladoSigno: -1.0f);
	}

	private void LanzarUnCasquillo(Vector3 posMundo, Basis gunBasis, float ladoSigno)
	{
		var c = _poolCasquillos[_idxCasquillo];
		_idxCasquillo = (_idxCasquillo + 1) % _poolCasquillos.Count;
		c.Activo = true;
		c.Edad = 0.0f;
		c.Duracion = 0.62f;
		c.Nodo.GlobalPosition = posMundo;
		c.Nodo.Rotation = new Vector3((float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28), (float)GD.RandRange(0, 6.28));
		Vector3 dirLado = gunBasis.X * ladoSigno;
		Vector3 dirAtras = gunBasis.Z;
		c.Vel = dirLado * (float)GD.RandRange(1.45, 2.35)
			+ Vector3.Up * (float)GD.RandRange(0.75, 1.55)
			+ dirAtras * (float)GD.RandRange(0.25, 0.85);
		c.VelRot = new Vector3(
			(float)GD.RandRange(-16.0, 16.0),
			(float)GD.RandRange(-16.0, 16.0),
			(float)GD.RandRange(-16.0, 16.0));
		c.Nodo.Visible = true;
	}

	private static void AplicarCalorABindings(EstadoCanalCalor st)
	{
		bool encender = st.Calor > 0.012f;
		for (int i = 0; i < st.Bindings.Count; i++)
		{
			var b = st.Bindings[i];
			if (b.MatBase == null || b.MatHeat == null) continue;
			if (encender)
			{
				if (!b.Activo)
				{
					b.MatBase.NextPass = b.MatHeat;
					b.Activo = true;
				}
				b.MatHeat.SetShaderParameter("heat", st.Calor);
			}
			else if (b.Activo)
			{
				b.MatBase.NextPass = null;
				b.Activo = false;
			}
		}
	}

	private void AplicarUniformsCintas(float ammoRatio, float feedPhase, float reloadSlide)
	{
		if (_matCintaDer != null)
		{
			_matCintaDer.SetShaderParameter("ammo_ratio", ammoRatio);
			_matCintaDer.SetShaderParameter("feed_phase", feedPhase);
			_matCintaDer.SetShaderParameter("reload_slide", reloadSlide);
		}
		if (_matCintaIzq != null)
		{
			_matCintaIzq.SetShaderParameter("ammo_ratio", ammoRatio);
			_matCintaIzq.SetShaderParameter("feed_phase", feedPhase);
			_matCintaIzq.SetShaderParameter("reload_slide", reloadSlide);
		}
	}

	private static ShaderMaterial PrepararUnaCintaDshk(Node3D dshkRoot, string nombreMalla, ref ArrayMesh mallaCache)
	{
		var mi = dshkRoot.FindChild(nombreMalla, true, false) as MeshInstance3D;
		if (mi == null || mi.Mesh == null || mi.Mesh.GetSurfaceCount() == 0) return null;

		StandardMaterial3D origSm = mi.GetActiveMaterial(0) as StandardMaterial3D;
		if (mallaCache == null)
		{
			Transform3D relXf = CalcularTransformRelativo(mi, dshkRoot);
			mallaCache = HornearCintaOrdenada(mi.Mesh, relXf);
		}
		if (mallaCache != null)
		{
			mi.Mesh = mallaCache;
		}

		var mat = new ShaderMaterial { Shader = _shaderCintaDshk };
		if (origSm != null)
		{
			if (origSm.AlbedoTexture != null) mat.SetShaderParameter("albedo_tex", origSm.AlbedoTexture);
			mat.SetShaderParameter("metallic_val", origSm.Metallic);
			mat.SetShaderParameter("roughness_val", origSm.Roughness);
		}
		mat.SetShaderParameter("ammo_ratio", 1.0f);
		mat.SetShaderParameter("feed_phase", 0.0f);
		mat.SetShaderParameter("reload_slide", 0.0f);
		mi.SetSurfaceOverrideMaterial(0, mat);
		return mat;
	}

	/// <summary>
	/// Separa las islas conectadas de una cinta Twin DShK (Object_4 / Object_10), construye la cadena
	/// hamiltoniana exacta sin saltos desde la recámara (Z min) hasta la cola colgante (Z max), y hornea:
	/// - UV2.x = índice normalizado del cartucho (0.0 cola colgante -> 1.0 entrada recámara)
	/// - COLOR.rgb = desplazamiento local exacto de 1 eslabón hacia la recámara (compensa escala no uniforme)
	/// </summary>
	private static ArrayMesh HornearCintaOrdenada(Mesh origMesh, Transform3D relXf)
	{
		var arrays = origMesh.SurfaceGetArrays(0);
		var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		var idxs = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
		if (verts == null || verts.Length == 0 || idxs == null || idxs.Length == 0) return null;

		int nv = verts.Length;
		var rootPos = new Vector3[nv];
		var weldMap = new Dictionary<Vector3I, int>(nv);
		var parent = new List<int>(nv);
		var vPid = new int[nv];

		for (int i = 0; i < nv; i++)
		{
			Vector3 p = relXf * verts[i];
			rootPos[i] = p;
			var key = new Vector3I(Mathf.RoundToInt(p.X * 5000.0f), Mathf.RoundToInt(p.Y * 5000.0f), Mathf.RoundToInt(p.Z * 5000.0f));
			if (!weldMap.TryGetValue(key, out int pid))
			{
				pid = parent.Count;
				weldMap[key] = pid;
				parent.Add(pid);
			}
			vPid[i] = pid;
		}

		int Find(int a)
		{
			int r = a;
			while (parent[r] != r) r = parent[r];
			int c = a;
			while (parent[c] != r)
			{
				int nxt = parent[c];
				parent[c] = r;
				c = nxt;
			}
			return r;
		}

		for (int k = 0; k + 2 < idxs.Length; k += 3)
		{
			int ra = Find(vPid[idxs[k]]);
			int rb = Find(vPid[idxs[k + 1]]);
			int rc = Find(vPid[idxs[k + 2]]);
			if (ra != rb) parent[rb] = ra;
			if (ra != rc) parent[rc] = ra;
		}

		var compSum = new Dictionary<int, Vector3>();
		var compCnt = new Dictionary<int, int>();
		var vRoot = new int[nv];
		for (int i = 0; i < nv; i++)
		{
			int r = Find(vPid[i]);
			vRoot[i] = r;
			compSum[r] = compSum.TryGetValue(r, out var s) ? s + rootPos[i] : rootPos[i];
			compCnt[r] = compCnt.TryGetValue(r, out int cnt) ? cnt + 1 : 1;
		}

		var bigIds = new List<int>();
		var bigCen = new List<Vector3>();
		foreach (var kv in compCnt)
		{
			if (kv.Value >= 100)
			{
				bigIds.Add(kv.Key);
				bigCen.Add(compSum[kv.Key] / kv.Value);
			}
		}
		int n = bigIds.Count;
		if (n < 4) return null;

		// Probar todos los posibles inicios y elegir la cadena de vecino más cercano con MENOR salto máximo (0 saltos garantizado)
		int[] bestOrder = null;
		float bestMaxStep = float.MaxValue;
		var used = new bool[n];
		var curOrder = new int[n];
		for (int start = 0; start < n; start++)
		{
			Array.Clear(used, 0, n);
			int cur = start;
			float maxStep = 0.0f;
			for (int step = 0; step < n; step++)
			{
				used[cur] = true;
				curOrder[step] = cur;
				if (step == n - 1) break;
				int nextIdx = -1;
				float bestD = float.MaxValue;
				for (int j = 0; j < n; j++)
				{
					if (used[j]) continue;
					float d = bigCen[cur].DistanceSquaredTo(bigCen[j]);
					if (d < bestD)
					{
						bestD = d;
						nextIdx = j;
					}
				}
				if (nextIdx < 0) break;
				float dReal = Mathf.Sqrt(bestD);
				if (dReal > maxStep) maxStep = dReal;
				cur = nextIdx;
			}
			if (maxStep < bestMaxStep)
			{
				bestMaxStep = maxStep;
				bestOrder = (int[])curOrder.Clone();
			}
		}

		if (bestOrder == null) return null;

		// Garantizar que el índice 0 sea la entrada de la RECÁMARA (Z más negativo, ~ -0.23m) y n-1 la COLA colgante (+0.13m)
		if (bigCen[bestOrder[0]].Z > bigCen[bestOrder[n - 1]].Z)
		{
			Array.Reverse(bestOrder);
		}

		// Mapear cada isla (cartucho principal + puntas/eslabones pequeños) a su orden k ∈ [0..n-1]
		var compToK = new Dictionary<int, int>(compCnt.Count);
		var chainPos = new Vector3[n];
		for (int k = 0; k < n; k++)
		{
			int bi = bestOrder[k];
			compToK[bigIds[bi]] = k;
			chainPos[k] = bigCen[bi];
		}
		foreach (var kv in compCnt)
		{
			if (compToK.ContainsKey(kv.Key)) continue;
			Vector3 cen = compSum[kv.Key] / kv.Value;
			int bestK = 0;
			float bestD = float.MaxValue;
			for (int k = 0; k < n; k++)
			{
				float d = cen.DistanceSquaredTo(chainPos[k]);
				if (d < bestD) { bestD = d; bestK = k; }
			}
			compToK[kv.Key] = bestK;
		}

		// Precalcular desplazamiento local de 1 paso hacia la recámara (k -> k-1) compensando la escala no uniforme del nodo
		Basis invBasis = relXf.AffineInverse().Basis;
		var localStepByK = new Vector3[n];
		for (int k = 0; k < n; k++)
		{
			Vector3 rootStep = k > 0 ? (chainPos[k - 1] - chainPos[k]) : (chainPos[0] - chainPos[1]);
			localStepByK[k] = invBasis * rootStep;
		}

		var uv2 = new Vector2[nv];
		var cols = new Color[nv];
		for (int i = 0; i < nv; i++)
		{
			int k = compToK.TryGetValue(vRoot[i], out int idxK) ? idxK : 0;
			// k=n-1 (cola colgante) -> t ≈ 0.014 (se gasta primero); k=0 (recámara) -> t ≈ 0.986 (se gasta último)
			float t = 1.0f - (k + 0.5f) / n;
			uv2[i] = new Vector2(t, 0.0f);

			Vector3 ls = localStepByK[k];
			cols[i] = new Color(
				Mathf.Clamp(ls.X / 0.10f * 0.5f + 0.5f, 0.0f, 1.0f),
				Mathf.Clamp(ls.Y / 0.10f * 0.5f + 0.5f, 0.0f, 1.0f),
				Mathf.Clamp(ls.Z / 0.10f * 0.5f + 0.5f, 0.0f, 1.0f),
				1.0f);
		}

		var newArrays = new Godot.Collections.Array();
		newArrays.Resize((int)Mesh.ArrayType.Max);
		for (int tIdx = 0; tIdx < (int)Mesh.ArrayType.Max; tIdx++)
		{
			newArrays[tIdx] = arrays[tIdx];
		}
		newArrays[(int)Mesh.ArrayType.TexUV2] = uv2;
		newArrays[(int)Mesh.ArrayType.Color] = cols;

		var baked = new ArrayMesh();
		baked.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, newArrays);
		return baked;
	}

	private static Transform3D CalcularTransformRelativo(Node3D nodo, Node3D raiz)
	{
		Transform3D xf = Transform3D.Identity;
		Node cur = nodo;
		while (cur != null && cur != raiz)
		{
			if (cur is Node3D n3) xf = n3.Transform * xf;
			cur = cur.GetParent();
		}
		return xf;
	}

	private static void AsegurarShadersYRecursos()
	{
		_shaderCintaDshk ??= new Shader
		{
			Code = @"
shader_type spatial;
render_mode cull_disabled;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.6158;
uniform float roughness_val : hint_range(0.0, 1.0) = 0.8946;
uniform float ammo_ratio : hint_range(0.0, 1.0) = 1.0;
uniform float feed_phase : hint_range(0.0, 1.0) = 0.0;
uniform float reload_slide : hint_range(0.0, 1.0) = 0.0;

varying float v_cart_t;

void vertex() {
	v_cart_t = UV2.x;
	vec3 step_local = (COLOR.rgb * 2.0 - 1.0) * 0.10;
	VERTEX += step_local * (feed_phase * 0.90 - reload_slide * 1.55);
}

void fragment() {
	float cutoff = 1.0 - clamp(ammo_ratio, 0.0, 1.0);
	if (v_cart_t < cutoff) {
		discard;
	}
	vec4 tex = texture(albedo_tex, UV);
	ALBEDO = tex.rgb;
	METALLIC = metallic_val;
	ROUGHNESS = roughness_val;
}
"
		};

		_shaderCalorCanon ??= new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform mat4 to_root_mat;
uniform vec3 muzzle1 = vec3(0.0);
uniform vec3 muzzle2 = vec3(0.0);
uniform float has_muzzle2 = 0.0;
uniform vec3 axis_back = vec3(0.0, 0.0, 1.0);
uniform float heat_len = 0.25;
uniform float heat_rad = 0.03;
uniform float heat : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_root_pos;

void vertex() {
	v_root_pos = (to_root_mat * vec4(VERTEX, 1.0)).xyz;
}

float barrel_mask(vec3 p, vec3 mpos, vec3 ax, float hlen, float hrad, float h) {
	vec3 rel = p - mpos;
	float along = dot(rel, ax);
	float active_len = hlen * mix(0.45, 1.0, h);
	float front_ok = smoothstep(-0.035, 0.004, along);
	float back_fade = clamp(1.0 - smoothstep(active_len * 0.12, active_len, along), 0.0, 1.0);
	vec3 radial_v = rel - ax * along;
	float rad = length(radial_v);
	float rad_ok = 1.0 - smoothstep(hrad * 0.35, hrad, rad);
	float shimmer = 0.94 + 0.06 * sin(TIME * 7.5 + along * 28.0);
	return front_ok * back_fade * sqrt(max(back_fade, 0.0001)) * rad_ok * shimmer;
}

void fragment() {
	float m = barrel_mask(v_root_pos, muzzle1, axis_back, heat_len, heat_rad, heat);
	if (has_muzzle2 > 0.5) {
		float m2 = barrel_mask(v_root_pos, muzzle2, axis_back, heat_len, heat_rad, heat);
		m = max(m, m2);
	}
	float lh = clamp(heat * m, 0.0, 1.0);
	if (lh < 0.008) {
		discard;
	}
	vec3 c0 = vec3(0.0);
	vec3 c1 = vec3(0.42, 0.015, 0.0);
	vec3 c2 = vec3(0.95, 0.10, 0.008);
	vec3 c3 = vec3(1.00, 0.34, 0.025);
	vec3 c4 = vec3(1.00, 0.62, 0.10);
	vec3 col;
	if (lh < 0.28) {
		col = mix(c0, c1, lh / 0.28);
	} else if (lh < 0.58) {
		col = mix(c1, c2, (lh - 0.28) / 0.30);
	} else if (lh < 0.85) {
		col = mix(c2, c3, (lh - 0.58) / 0.27);
	} else {
		col = mix(c3, c4, (lh - 0.85) / 0.15);
	}
	ALBEDO = col;
	ALPHA = 1.0;
}
"
		};

		_shaderHumoCanon ??= new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled;

uniform vec4 smoke_color : source_color = vec4(0.84, 0.85, 0.88, 0.0);
varying vec3 v_loc;

void vertex() {
	v_loc = VERTEX * 42.0;
}

void fragment() {
	float fres = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	// Turbulencia orgánica suave para disolver bordes redondos en hilillos de humo real
	float w1 = sin(v_loc.x * 2.1 + TIME * 2.6 + v_loc.y * 1.7);
	float w2 = cos(v_loc.z * 2.5 - TIME * 2.1 + v_loc.x * 1.4);
	float wisp = clamp(0.62 + 0.38 * (w1 * w2), 0.15, 1.0);
	float soft = pow(fres, 2.55) * wisp;
	ALBEDO = smoke_color.rgb;
	ALPHA = smoke_color.a * soft;
}
"
		};

		_mallaHumoCache ??= new SphereMesh
		{
			Radius = 0.026f,
			Height = 0.052f,
			RadialSegments = 7,
			Rings = 5
		};

		_mallaCasquilloCache ??= new CylinderMesh
		{
			TopRadius = 0.007f,
			BottomRadius = 0.0085f,
			Height = 0.088f,
			RadialSegments = 6,
			Rings = 1
		};

		_matCasquilloCache ??= new StandardMaterial3D
		{
			AlbedoColor = new Color(0.86f, 0.68f, 0.24f),
			Metallic = 0.85f,
			Roughness = 0.32f
		};
	}
}

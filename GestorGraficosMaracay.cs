using Godot;
using System;

/// <summary>
/// Fase 4 — Gestor de Perfil Dual Inteligente (Compatible vs Ultra Forward+).
/// - Detecta automáticamente el backend activo (gl_compatibility vs forward_plus) y la GPU (integrada vs dedicada).
/// - Calibra dinámicamente sombras, antialiasing, escala 3D y post-procesado para mantener alta fluidez
///   en Intel HD 4600 / Moto G15 y desbloquear SDFGI, SSAO, SSIL, Bloom HDR y Niebla Volumétrica en Forward+.
/// - Persiste el perfil seleccionado en user://graficos.cfg y permite cambiar de backend en PC con [Shift+J].
/// </summary>
public sealed class GestorGraficosMaracay
{
	private const string RutaConfig = "user://graficos.cfg";
	private static bool? _esGpuIntegradaCache;
	public static float FactorEscalaUiPc { get; private set; } = 1.0f;

	/// <summary>
	/// Detecta de forma segura (y cacheada) si la GPU activa es móvil o integrada (ej. Intel HD 4600 / UHD / Mali / Adreno)
	/// para calibrar presupuestos de draw calls, interiores, tráfico, escombros y distancias de visión.
	/// </summary>
	public static bool EsGpuIntegradaActual
	{
		get
		{
			if (_esGpuIntegradaCache.HasValue) return _esGpuIntegradaCache.Value;
			bool movil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
			if (movil) { _esGpuIntegradaCache = true; return true; }
			string nombre = RenderingServer.GetVideoAdapterName() ?? "";
			string vendor = RenderingServer.GetVideoAdapterVendor() ?? "";
			bool dedicada = DetectarGpuDedicada(nombre, vendor);
			_esGpuIntegradaCache = !dedicada;
			return _esGpuIntegradaCache.Value;
		}
	}

	public string BackendActual { get; private set; } = "gl_compatibility";
	public bool EsForwardPlus { get; private set; }
	public bool EsMovil { get; private set; }
	public bool EsGpuDedicada { get; private set; }
	public string NombreGpu { get; private set; } = "GPU";
	public string NombreGpuCorto { get; private set; } = "GPU";
	public int NivelActual { get; private set; } = 1; // 0=BAJO, 1=MEDIO, 2=ALTO, 3=ULTRA (solo Forward+)
	public int TotalNiveles => EsForwardPlus ? 4 : 3;

	public string EtiquetaNivel => NivelActual switch
	{
		0 => "BAJO",
		1 => "MEDIO",
		2 => "ALTO",
		_ => "ULTRA+"
	};

	public string EtiquetaBackend => EsForwardPlus ? "Forward+" : "Compat";

	public void Inicializar(bool esMovil)
	{
		EsMovil = esMovil;
		BackendActual = RenderingServer.GetCurrentRenderingMethod() ?? "gl_compatibility";
		EsForwardPlus = BackendActual.Equals("forward_plus", StringComparison.OrdinalIgnoreCase);

		NombreGpu = RenderingServer.GetVideoAdapterName() ?? "GPU Desconocida";
		string vendor = RenderingServer.GetVideoAdapterVendor() ?? "";
		EsGpuDedicada = !EsMovil && DetectarGpuDedicada(NombreGpu, vendor);
		NombreGpuCorto = AcortarNombreGpu(NombreGpu);

		int defecto = EsForwardPlus ? 3 : (EsMovil ? 0 : (EsGpuDedicada ? 2 : 1));
		NivelActual = CargarNivelGuardado(defecto);

		Engine.PhysicsTicksPerSecond = EsMovil ? 30 : 60;
		Engine.MaxPhysicsStepsPerFrame = 2;
		if (!EsMovil && !EsGpuDedicada)
		{
			// Evitar el escalón brusco de VSync 60 Hz (30 -> 20 -> 15 FPS) en GPUs integradas Intel HD/UHD
			DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
			Engine.MaxFps = 60;
		}

		TelemetriaLive.Info("GFX",
			$"Backend={BackendActual} | GPU='{NombreGpuCorto}' | Dedicada={EsGpuDedicada} | Movil={EsMovil} | NivelInicial={EtiquetaNivel} ({NivelActual}) | PhysHz={Engine.PhysicsTicksPerSecond}");
	}

	private static bool DetectarGpuDedicada(string nombre, string vendor)
	{
		string n = (nombre ?? "").ToUpperInvariant();
		string v = (vendor ?? "").ToUpperInvariant();

		// Descartar explícitamente integradas, software renderers y GPUs móviles
		if (n.Contains("INTEL(R) HD") || n.Contains("INTEL HD") ||
			n.Contains("INTEL(R) UHD") || n.Contains("INTEL UHD") ||
			n.Contains("IRIS") || n.Contains("GMA") ||
			n.Contains("MICROSOFT BASIC") || n.Contains("LLVMPIPE") ||
			n.Contains("SWIFTSHADER") || n.Contains("MALI") || n.Contains("ADRENO") ||
			n.Contains("POWERVR") || n.Contains("VEGA 3") || n.Contains("VEGA 6") ||
			n.Contains("VEGA 7") || n.Contains("VEGA 8"))
		{
			return false;
		}

		// GPUs dedicadas NVIDIA / AMD RX / Intel Arc
		if (n.Contains("NVIDIA") || n.Contains("GEFORCE") || n.Contains("RTX") || n.Contains("GTX") ||
			n.Contains("QUADRO") || n.Contains("RADEON RX") || n.Contains("RADEON PRO") ||
			n.Contains("RX 5") || n.Contains("RX 6") || n.Contains("RX 7") || n.Contains("RX 9") ||
			n.Contains("ARC ") || n.Contains("ARC(") || v.Contains("NVIDIA"))
		{
			return true;
		}

		return false;
	}

	private static string AcortarNombreGpu(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return "GPU";
		string s = raw;
		// Limpiar prefijo ANGLE (Intel, Intel(R) HD Graphics 4600 (...) Direct3D11...)
		int idx = s.IndexOf("ANGLE (", StringComparison.OrdinalIgnoreCase);
		if (idx >= 0)
		{
			s = s.Substring(idx + 7);
			int comma = s.IndexOf(',');
			if (comma >= 0 && comma + 1 < s.Length) s = s.Substring(comma + 1).Trim();
			int hexIdx = s.IndexOf(" (0x", StringComparison.OrdinalIgnoreCase);
			if (hexIdx > 4) s = s.Substring(0, hexIdx).Trim();
			int d3dIdx = s.IndexOf(" Direct3D", StringComparison.OrdinalIgnoreCase);
			if (d3dIdx > 4) s = s.Substring(0, d3dIdx).Trim();
		}
		if (s.Length > 34) s = s.Substring(0, 34).Trim();
		return s;
	}

	private int CargarNivelGuardado(int defecto)
	{
		var cfg = new ConfigFile();
		if (cfg.Load(RutaConfig) == Error.Ok)
		{
			string clave = EsForwardPlus ? "nivel_forward_plus" : "nivel_compat";
			if (cfg.HasSectionKey("graficos", clave))
			{
				int val = (int)cfg.GetValue("graficos", clave, defecto);
				return Mathf.Clamp(val, 0, TotalNiveles - 1);
			}
		}
		return Mathf.Clamp(defecto, 0, TotalNiveles - 1);
	}

	private void GuardarNivel(int nivel)
	{
		var cfg = new ConfigFile();
		cfg.Load(RutaConfig);
		string clave = EsForwardPlus ? "nivel_forward_plus" : "nivel_compat";
		cfg.SetValue("graficos", clave, nivel);
		cfg.Save(RutaConfig);
	}

	public string AplicarNivel(
		int nivel,
		Viewport vp,
		DirectionalLight3D sol,
		WorldEnvironment worldEnv,
		ClimaMaracay clima,
		bool guardar = true)
	{
		NivelActual = Mathf.PosMod(nivel, TotalNiveles);
		if (guardar) GuardarNivel(NivelActual);

		Godot.Environment env = worldEnv?.Environment;

		if (NivelActual == 0)
		{
			// BAJO: Pack PBR completo + AO horneado, sin sombras dinámicas -> máximos FPS
			if (sol != null) sol.ShadowEnabled = false;
			if (vp != null)
			{
				vp.Msaa3D = Viewport.Msaa.Disabled;
				vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
				vp.MeshLodThreshold = EsMovil ? 3.5f : (!EsGpuDedicada ? 2.6f : 1.0f);
				AplicarEscalaResolucion(vp, EsMovil ? 0.50f : (EsGpuDedicada ? 0.95f : 0.62f), maxCortoIntegrada: 500);
			}
			AplicarEfectosForwardPlus(env, ssao: false, ssil: false, sdfgi: false, glow: false, volFog: false, radSize: Sky.RadianceSizeEnum.Size64);
		}
		else if (NivelActual == 1)
		{
			// MEDIO: PBR + AO + Sombras solares direccionales optimizadas (en móvil: 1 pase Orthogonal 512px + escala 0.48 -> fluido en Moto G15)
			if (sol != null)
			{
				sol.ShadowEnabled = true;
				sol.DirectionalShadowMode = (EsMovil || !EsGpuDedicada)
					? DirectionalLight3D.ShadowMode.Orthogonal
					: DirectionalLight3D.ShadowMode.Parallel2Splits;
				sol.DirectionalShadowSplit1 = 0.28f;
				sol.DirectionalShadowMaxDistance = EsMovil ? 24.0f : (EsGpuDedicada ? 96.0f : 44.0f);
				sol.DirectionalShadowFadeStart = 0.78f;
				sol.ShadowBias = 0.05f;
				sol.ShadowNormalBias = 0.62f;
				sol.ShadowBlur = EsMovil ? 0.0f : (EsGpuDedicada ? 1.0f : 0.20f);
			}
			RenderingServer.DirectionalShadowAtlasSetSize(EsMovil ? 512 : (EsGpuDedicada ? 2048 : 768), false);
			if (vp != null)
			{
				vp.Msaa3D = Viewport.Msaa.Disabled;
				vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
				vp.MeshLodThreshold = EsMovil ? 2.8f : (!EsGpuDedicada ? 2.0f : 1.0f);
				AplicarEscalaResolucion(vp, EsMovil ? 0.48f : (EsGpuDedicada ? 1.0f : 0.74f), maxCortoIntegrada: 580);
			}
			AplicarEfectosForwardPlus(env,
				ssao: EsForwardPlus,
				ssil: false,
				sdfgi: false,
				glow: EsForwardPlus,
				volFog: false,
				radSize: EsForwardPlus ? Sky.RadianceSizeEnum.Size128 : Sky.RadianceSizeEnum.Size64);
		}
		else if (NivelActual == 2)
		{
			// ALTO: Adaptativo! En móvil usa 1 pase Orthogonal 768px sin blur + MeshLod 2.3 + escala 0.52 fluido;
			// en Intel HD usa 2 splits 1536/2048px; en GPU dedicada (o Forward+) sube a 4096px + 4 splits + MSAA 2x + SSAO/SSIL/Bloom!
			bool usarAltoDedicado = EsForwardPlus || EsGpuDedicada;
			if (sol != null)
			{
				sol.ShadowEnabled = true;
				sol.DirectionalShadowMode = usarAltoDedicado
					? DirectionalLight3D.ShadowMode.Parallel4Splits
					: (EsMovil ? DirectionalLight3D.ShadowMode.Orthogonal : DirectionalLight3D.ShadowMode.Parallel2Splits);
				sol.DirectionalShadowSplit1 = 0.24f;
				sol.DirectionalShadowMaxDistance = usarAltoDedicado ? 200.0f : (EsMovil ? 30.0f : 92.0f);
				sol.DirectionalShadowFadeStart = 0.80f;
				sol.ShadowBias = 0.05f;
				sol.ShadowNormalBias = 0.62f;
				sol.ShadowBlur = usarAltoDedicado ? 1.25f : (EsMovil ? 0.0f : 0.50f);
			}
			RenderingServer.DirectionalShadowAtlasSetSize(usarAltoDedicado ? 4096 : (EsMovil ? 768 : 1536), false);
			if (vp != null)
			{
				vp.Msaa3D = usarAltoDedicado ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
				vp.ScreenSpaceAA = usarAltoDedicado ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
				vp.MeshLodThreshold = EsMovil ? 2.3f : (!EsGpuDedicada ? 1.8f : 1.0f);
				AplicarEscalaResolucion(vp, EsMovil ? 0.52f : 1.0f);
			}
			AplicarEfectosForwardPlus(env,
				ssao: EsForwardPlus,
				ssil: EsForwardPlus,
				sdfgi: false,
				glow: EsForwardPlus,
				volFog: false,
				radSize: EsForwardPlus ? Sky.RadianceSizeEnum.Size256 : Sky.RadianceSizeEnum.Size128);
		}
		else
		{
			// ULTRA+ (Forward+): Iluminación Global SDFGI + SSAO + SSIL + Bloom HDR + Niebla Volumétrica + Sombras 4K + MSAA 4x
			if (sol != null)
			{
				sol.ShadowEnabled = true;
				sol.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
				sol.DirectionalShadowMaxDistance = 260.0f;
				sol.DirectionalShadowFadeStart = 0.82f;
				sol.ShadowBias = 0.04f;
				sol.ShadowNormalBias = 0.62f;
				sol.ShadowBlur = 1.35f;
			}
			RenderingServer.DirectionalShadowAtlasSetSize(4096, false);
			if (vp != null)
			{
				vp.Msaa3D = Viewport.Msaa.Msaa4X;
				vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
				AplicarEscalaResolucion(vp, 1.0f);
			}
			AplicarEfectosForwardPlus(env,
				ssao: true,
				ssil: true,
				sdfgi: true,
				glow: true,
				volFog: true,
				radSize: Sky.RadianceSizeEnum.Size256);
		}

		clima?.ForzarActualizacionIluminacion();

		return NivelActual switch
		{
			0 => $"BAJO ({EtiquetaBackend} · PBR + AO · Máx FPS)",
			1 => $"MEDIO ({EtiquetaBackend} · PBR + Sombras)",
			2 => EsForwardPlus
				? "ALTO (Forward+ · SSAO + SSIL + Bloom + 4K)"
				: (EsGpuDedicada ? "ALTO (GPU Dedicada · Sombras 4K + MSAA)" : "ALTO (Optimizado GPU Integrada · Sombras + FXAA)"),
			_ => "ULTRA+ (Forward+ · SDFGI + SSAO + SSIL + Volumétricos + 4K)"
		};
	}

	private float _ultimoFactorEscala = 1.0f;
	private float _factorAntesAr = -1.0f;
	private int _ultimoMaxCortoIntegrada = 0;
	private bool _resizeHookConectado = false;
	private Vector2I _ultimaVentanaFisica = Vector2I.Zero;

	/// <summary>
	/// En Modo AR la ciudad de 2,388 edificios está oculta (~80 draw calls): eleva limpiamente la resolución
	/// móvil a 0.72x (1728x778 en Moto G15) para cámara y HUD súper nítidos, y restaura al salir.
	/// </summary>
	public void EstablecerEscalaAr(Viewport vp, bool activo)
	{
		if (vp == null || !EsMovil) return;
		if (activo)
		{
			if (_factorAntesAr < 0.0f) _factorAntesAr = _ultimoFactorEscala;
			AplicarEscalaResolucion(vp, Mathf.Max(_ultimoFactorEscala, 0.72f), _ultimoMaxCortoIntegrada);
		}
		else if (_factorAntesAr > 0.0f)
		{
			float orig = _factorAntesAr;
			_factorAntesAr = -1.0f;
			AplicarEscalaResolucion(vp, orig, _ultimoMaxCortoIntegrada);
		}
	}

	private void AplicarEscalaResolucion(Viewport vp, float factor, int maxCortoIntegrada = 0)
	{
		if (vp == null) return;
		_ultimoFactorEscala = factor;
		_ultimoMaxCortoIntegrada = maxCortoIntegrada;
		vp.Scaling3DScale = EsForwardPlus ? factor : 1.0f;
		FactorEscalaUiPc = 1.0f;

		// En Godot 4 gl_compatibility (GLES3/ANGLE):
		// - Android: ContentScaleMode=Viewport + Expand + ContentScaleFactor=f (conserva coordenadas HUD móvil intactas).
		// - PC GPU integrada: ContentScaleMode=Viewport + Expand + ContentScaleFactor=1.0f -> framebuffer real reducido w x h
		//   (ej. 960x500 en 1920x1000 para 26-30+ FPS), con relación de aspecto 1:1 y FactorEscalaUiPc escalando toda la UI PC.
		if ((EsMovil || !EsGpuDedicada) && !EsForwardPlus && vp is Window win)
		{
			if (!_resizeHookConectado)
			{
				_resizeHookConectado = true;
				win.SizeChanged += () =>
				{
					Vector2I cur = DisplayServer.WindowGetSize();
					if (cur != _ultimaVentanaFisica && cur.X > 320 && cur.Y > 240)
					{
						AplicarEscalaResolucion(win, _ultimoFactorEscala, _ultimoMaxCortoIntegrada);
					}
				};
			}
			Vector2I phys = DisplayServer.WindowGetSize();
			_ultimaVentanaFisica = phys;
			if (phys.X > 320 && phys.Y > 240)
			{
				float minScale = EsMovil ? 0.42f : 0.42f;
				float f = Mathf.Clamp(factor, minScale, 1.0f);
				int ejeCorto = Math.Min(phys.X, phys.Y);
				if (!EsMovil && maxCortoIntegrada > 0 && ejeCorto * f > maxCortoIntegrada)
				{
					f = Mathf.Clamp(maxCortoIntegrada / (float)ejeCorto, minScale, f);
				}
				// Piso mínimo en el eje corto para mantener texto y miras siempre nítidos
				int minCorto = EsMovil ? 416 : 460;
				if (ejeCorto * f < minCorto && ejeCorto > minCorto) f = minCorto / (float)ejeCorto;

				if (f < 0.99f)
				{
					int w = Math.Max(320, Mathf.RoundToInt(phys.X * f));
					int h = Math.Max(240, Mathf.RoundToInt(phys.Y * f));
					win.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
					win.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
					win.ContentScaleStretch = Window.ContentScaleStretchEnum.Fractional;
					win.ContentScaleSize = new Vector2I(w, h);
					if (EsMovil)
					{
						win.ContentScaleFactor = f;
						FactorEscalaUiPc = 1.0f;
						TelemetriaLive.Info("GFX", $"Framebuffer móvil escalado a {w}x{h} (factor={f:F2}, físico={phys.X}x{phys.Y})");
					}
					else
					{
						win.ContentScaleFactor = 1.0f;
						FactorEscalaUiPc = Mathf.Clamp((float)h / phys.Y, 0.42f, 1.0f);
						TelemetriaLive.Info("GFX", $"Framebuffer GPU integrada escalado REAL a {w}x{h} (factor={f:F2}, uiEsc={FactorEscalaUiPc:F2}, físico={phys.X}x{phys.Y})");
					}
				}
				else
				{
					win.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
					win.ContentScaleFactor = 1.0f;
					FactorEscalaUiPc = 1.0f;
				}
			}
		}
	}

	public static void RestaurarVentanaNativa(Viewport vp)
	{
		FactorEscalaUiPc = 1.0f;
		if (vp is Window win)
		{
			win.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
			win.ContentScaleFactor = 1.0f;
		}
	}

	private void AplicarEfectosForwardPlus(
		Godot.Environment env,
		bool ssao,
		bool ssil,
		bool sdfgi,
		bool glow,
		bool volFog,
		Sky.RadianceSizeEnum radSize)
	{
		if (env == null) return;

		if (env.Sky != null)
		{
			env.Sky.RadianceSize = radSize;
		}

		if (EsForwardPlus)
		{
			env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
			env.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;

			env.SsaoEnabled = ssao;
			if (ssao)
			{
				env.SsaoRadius = sdfgi ? 1.35f : 1.15f;
				env.SsaoIntensity = sdfgi ? 1.65f : 1.30f;
				env.SsaoPower = 1.35f;
				env.SsaoDetail = 0.55f;
			}

			env.SsilEnabled = ssil;
			if (ssil)
			{
				env.SsilRadius = 4.5f;
				env.SsilIntensity = 0.72f;
				env.SsilSharpness = 0.90f;
			}

			env.SdfgiEnabled = sdfgi;
			if (sdfgi)
			{
				env.SdfgiUseOcclusion = true;
				env.SdfgiReadSkyLight = true;
				env.SdfgiCascades = 5;
				env.SdfgiMinCellSize = 0.45f;
				env.SdfgiEnergy = 0.85f;
				env.SdfgiBounceFeedback = 0.45f;
			}

			env.GlowEnabled = glow;
			if (glow)
			{
				env.GlowNormalized = true;
				env.GlowIntensity = sdfgi ? 0.42f : 0.28f;
				env.GlowBloom = sdfgi ? 0.08f : 0.04f;
				env.GlowHdrThreshold = 1.14f;
				env.GlowStrength = 0.85f;
			}

			env.VolumetricFogEnabled = volFog;
			if (volFog)
			{
				env.VolumetricFogDensity = 0.0042f;
				env.VolumetricFogLength = 140.0f;
				env.VolumetricFogAnisotropy = 0.45f;
				env.VolumetricFogSkyAffect = 0.25f;
			}
		}
		else
		{
			// En gl_compatibility aseguramos que nada de Forward+ quede activo por accidente
			env.SsaoEnabled = false;
			env.SsilEnabled = false;
			env.SdfgiEnabled = false;
			env.GlowEnabled = false;
			env.VolumetricFogEnabled = false;

			if (EsMovil)
			{
				// En Mali-G52 / GLES3: eliminar muestreo de cubemap de reflexión en cada fragmento y
				// en nivel BAJO saltar el pase fullscreen de Tonemap ACES + Color Adjustment (ahorra ~12-18ms GPU!)
				env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
				env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
				bool usarPostMovil = NivelActual >= 1;
				env.AdjustmentEnabled = usarPostMovil;
				env.TonemapMode = usarPostMovil
					? Godot.Environment.ToneMapper.Aces
					: Godot.Environment.ToneMapper.Linear;
			}
		}
	}

	/// <summary>
	/// Relanza el mismo ejecutable PC cambiando entre gl_compatibility y forward_plus (solo en PC Desktop).
	/// Protege GPUs integradas antiguas (como Intel HD 4600) para evitar crashes al forzar DX12/Vulkan Forward+.
	/// </summary>
	public bool IntentarCambiarBackendPc(SceneTree tree, out string mensaje)
	{
		if (EsMovil)
		{
			mensaje = "En Android se usa perfil Compatible optimizado (usa el botón GFX para BAJO/MEDIO/ALTO).";
			return false;
		}

		string exe = OS.GetExecutablePath();
		if (string.IsNullOrWhiteSpace(exe) || !System.IO.File.Exists(exe))
		{
			mensaje = "No se encontró el ejecutable para relanzar el backend.";
			return false;
		}

		bool irAForwardPlus = !EsForwardPlus;
		if (irAForwardPlus && !EsGpuDedicada)
		{
			mensaje = $"GPU integrada ({NombreGpuCorto}): Forward+ requiere GTX/RTX/RX. Para forzarlo usa Jugar_Ultra_ForwardPlus.bat";
			return false;
		}

		string destino = irAForwardPlus ? "forward_plus" : "gl_compatibility";
		if (irAForwardPlus) GuardarNivel(3);
		string[] args = irAForwardPlus
			? new[] { "--rendering-method", "forward_plus", "--rendering-driver", "d3d12" }
			: new[] { "--rendering-method", "gl_compatibility" };

		int pid = OS.CreateProcess(exe, args);
		if (pid <= 0)
		{
			mensaje = $"No se pudo relanzar en modo {destino}.";
			return false;
		}

		mensaje = irAForwardPlus
			? "Relanzando en MODO ULTRA (Forward+ D3D12)..."
			: "Relanzando en MODO COMPATIBLE (OpenGL/ANGLE)...";
		tree?.Quit();
		return true;
	}
}

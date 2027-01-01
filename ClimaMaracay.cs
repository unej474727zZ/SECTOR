using Godot;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

/// <summary>
/// Sistema de Clima y Ciclo Solar 24h en Tiempo Real sincronizado con Maracay (Venezuela, UTC-4)
/// a través del VPS gratuito (http://162.35.32.113/maracay/clima.json -> Open-Meteo / wttr.in).
/// - Sincroniza posición del sol, amanecer, mediodía, atardecer y noche en tiempo real 24h.
/// - Nubes procedurales en 1 solo plano/draw call (cero impacto en FPS).
/// - Lluvia 3D ultra-ligera (1 MultiMesh) + pavimento mojado + relámpagos cuando llueve en Maracay.
/// - Controla encendido/apagado automático de faros de motos, tanques, postes y ventanas.
/// </summary>
public partial class ClimaMaracay : Node3D
{
	private const string ClimaUrl = "http://162.35.32.113/maracay/clima.json";
	private static readonly System.Net.Http.HttpClient _http = new System.Net.Http.HttpClient
	{
		Timeout = TimeSpan.FromSeconds(6)
	};

	public float HoraDecimal { get; private set; } = 12.0f;
	public string HoraTexto => $"{Mathf.PosMod((int)HoraDecimal, 24):D2}:{Mathf.Clamp((int)((HoraDecimal - Mathf.Floor(HoraDecimal)) * 60.0f), 0, 59):D2}";
	public float TemperaturaC { get; private set; } = 28.0f;
	public float Nubosidad { get; private set; } = 0.20f;
	public float IntensidadLluvia { get; private set; } = 0.0f;
	/// <summary>
	/// Humedad física real del asfalto y terreno (0 = seco, 1 = empapado).
	/// Sube con la lluvia y tarda en secarse según calor y sol de Maracay.
	/// </summary>
	public float HumedadSuperficie { get; private set; } = 0.0f;
	public float VientoKmh { get; private set; } = 6.0f;
	public string DescripcionClima { get; private set; } = "Sincronizando...";
	public float FactorOscuridad { get; private set; } = 0.0f; // 0 = pleno día, 1 = noche cerrada
	public bool LucesAutomaticasActivas => (FactorOscuridad >= 0.34f || IntensidadLluvia >= 0.35f) && !ApagonElectricoActivo;
	public bool EsModoReal => _modoPreview == 0;
	public ClimaExtremoMaracay Extremo { get; private set; }
	public NieveYHuellasManager Nieve { get; private set; }
	public float IntensidadNieve { get; private set; } = 0.0f;
	public float CoberturaNieve { get; private set; } = 0.0f;
	public float NivelInundacion => Extremo?.NivelInundacion ?? 0.0f;
	public float IntensidadGranizo => Extremo?.IntensidadGranizo ?? 0.0f;
	public float IntensidadNieblaExtrema => Extremo?.IntensidadNiebla ?? 0.0f;
	public bool ClimaExtremoActivo => Extremo != null && Extremo.EstaActivo;
	public bool TornadoActivo => Extremo != null && Extremo.TornadoActivo;
	public bool ApagonElectricoActivo => Extremo != null && Extremo.ApagonElectricoActivo;
	public bool PausarSkyPorAr { get; set; } = false;
	public string EtiquetaModoPreview => _modoPreview switch
	{
		1 => "DÍA SOLEADO",
		2 => "ATARDECER",
		3 => "NOCHE",
		4 => "LLUVIA NOCTURNA",
		5 => "TORMENTA ELÉCTRICA",
		6 => "HURACÁN + INUNDACIÓN",
		7 => "TORNADO EF-4",
		8 => "TERREMOTO M 8.6",
		9 => "INCENDIOS URBANOS",
		10 => "IMPACTO DE METEORITO",
		11 => "ECLIPSE SOLAR TOTAL",
		12 => "APOCALIPSIS TOTAL",
		13 => "NEVADA",
		14 => "TORMENTA DE NIEVE",
		15 => "NEBLINA DENSA",
		16 => "NIEVE + GRANIZO",
		_ => "REAL 24H"
	};
	public string EtiquetaCortaMovil => _modoPreview switch
	{
		1 => "DÍA",
		2 => "TARDE",
		3 => "NOCHE",
		4 => "LLUVIA",
		5 => "RAYOS",
		6 => "HURACÁN",
		7 => "TORNADO",
		8 => "SISMO",
		9 => "FUEGO",
		10 => "METEORO",
		11 => "ECLIPSE",
		12 => "EXTREMO",
		13 => "NIEVE",
		14 => "VENTISCA",
		15 => "NEBLINA",
		16 => "NIEVE+GRZ",
		_ => "REAL"
	};

	private sealed class ClimaDto
	{
		[JsonPropertyName("utc_offset_sec")] public int UtcOffsetSec { get; set; } = -14400;
		[JsonPropertyName("server_unix_utc")] public long ServerUnixUtc { get; set; }
		[JsonPropertyName("amanecer_decimal")] public float AmanecerDecimal { get; set; } = 6.40f;
		[JsonPropertyName("atardecer_decimal")] public float AtardecerDecimal { get; set; } = 18.10f;
		[JsonPropertyName("temperatura_c")] public float TemperaturaC { get; set; } = 28.0f;
		[JsonPropertyName("humedad_pct")] public int HumedadPct { get; set; } = 60;
		[JsonPropertyName("nubosidad_pct")] public int NubosidadPct { get; set; } = 20;
		[JsonPropertyName("lluvia_mm")] public float LluviaMm { get; set; } = 0.0f;
		[JsonPropertyName("viento_kmh")] public float VientoKmh { get; set; } = 6.0f;
		[JsonPropertyName("weather_code")] public int WeatherCode { get; set; } = 0;
		[JsonPropertyName("descripcion")] public string Descripcion { get; set; } = "Despejado";
	}

	private Mundo _mundo;
	private DirectionalLight3D _sol;
	private WorldEnvironment _worldEnv;
	private ProceduralSkyMaterial _skyMat;

	private MeshInstance3D _capaNubes;
	private ShaderMaterial _matNubes;
	private ImageTexture _texNubes;

	private MultiMeshInstance3D _lluviaNodo;
	private MultiMesh _mmLluvia;
	private const int NumGotas = 220;
	private Vector3[] _gotasOffset = new Vector3[NumGotas];
	private float[] _gotasVel = new float[NumGotas];
	private readonly List<Mundo.EdificioRegistro> _edificiosTechoCache = new();
	private float _acumCacheTecho = 9.0f;

	private readonly List<ShaderMaterial> _matsAsfalto = new();
	private readonly List<ShaderMaterial> _matsSuelo = new();
	private readonly List<ShaderMaterial> _matsFachada = new();

	private readonly object _lock = new();
	private ClimaDto _ultimoClima;
	private double _desfaseRelojUtcSeg = 0.0;
	private bool _tieneSyncServidor = false;
	private float _amanecer = 6.40f;
	private float _atardecer = 18.10f;
	private int _weatherCodeReal = 0;
	private float _nubosidadReal = 0.20f;
	private float _lluviaReal = 0.0f;
	private string _descReal = "Maracay";

	private float _tiempoNubes = 0.0f;
	private double _acumSync = 0.0;
	private float _acumShaderEnv = 0.25f;
	private float _acumSkyUpdate = 99.0f;
	private float _acumRelampago = 6.0f;
	private float _flashRelampago = 0.0f;
	private float _vientoRealKmh = 6.0f;
	private bool _ultimoApagon = false;
	private int _modoPreview = 0; // 0=Real24h (clima real puro de Maracay, sin sorpresas), 1=Día, 2=Atardecer, 3=Noche, 4=Lluvia Nocturna, 5=Tormenta Eléctrica, 6=Huracán+Inundación, 7=Tornado EF-4, 8=Apocalipsis
	private bool _horaMisionActiva = false;
	private float _horaMisionDecimal = 17.30f;
	private bool _forzarSkyUpdate = true;
	private bool _sombraPausadaNoche = false;
	private bool _esMovil = false;
	private Color _ultimoTop = new Color(-1, -1, -1);
	private Color _ultimoHor = new Color(-1, -1, -1);

	public void Inicializar(Mundo mundo, DirectionalLight3D sol, WorldEnvironment worldEnv)
	{
		_mundo = mundo;
		_sol = sol;
		_worldEnv = worldEnv;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "ClimaMaracay_24h";

		if (_worldEnv?.Environment != null)
		{
			bool esGpuIntegrada = _esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
			if (esGpuIntegrada)
			{
				// En GPU móvil GLES3 e integradas (Intel HD 4600 ANGLE), usar luz ambiental por color directo evita hornear
				// cubemaps HDR y elimina muestreos de IBL en cada píxel de edificios/asfalto (+8..15 FPS sin perder el look)
				_worldEnv.Environment.AmbientLightSource = Godot.Environment.AmbientSource.Color;
				_worldEnv.Environment.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
			}
			if (_worldEnv.Environment.Sky?.SkyMaterial is ProceduralSkyMaterial psm)
			{
				_skyMat = psm;
				bool esForwardPlus = (RenderingServer.GetCurrentRenderingMethod() ?? "").Equals("forward_plus", StringComparison.OrdinalIgnoreCase);
				if (!esForwardPlus)
				{
					_worldEnv.Environment.Sky.RadianceSize = Sky.RadianceSizeEnum.Size64;
				}
				_worldEnv.Environment.Sky.ProcessMode = Sky.ProcessModeEnum.Incremental;
			}
		}

		ConstruirNubesLigeras();
		ConstruirLluviaLigera();

		Extremo = new ClimaExtremoMaracay();
		AddChild(Extremo);
		Extremo.Inicializar(_mundo, this, _texNubes, _esMovil);

		Nieve = new NieveYHuellasManager();
		AddChild(Nieve);
		Nieve.Inicializar(this, _esMovil);

		// Si iniciamos en Modo Misión, arrancar de inmediato con la hora cinemática de la misión (17:30 Tarde)
		// para evitar que se cuele el sonido nocturno (grillos) o lluvia del reloj real de Maracay en el arranque!
		if (SistemaMisiones.EnModoMision)
		{
			_horaMisionActiva = true;
			_horaMisionDecimal = 17.30f;
		}

		// Calcular inmediatamente hora activa (cinemática de misión o reloj real local UTC-4 Venezuela)
		ActualizarHoraDesdeReloj();
		AplicarAmbiente(0.016f);

		// Consultar clima real desde el VPS sin bloquear el hilo principal
		_ = ConsultarClimaVpsAsync();
	}

	public void RegistrarMaterialAsfalto(Material mat)
	{
		if (mat is ShaderMaterial sm && !_matsAsfalto.Contains(sm)) _matsAsfalto.Add(sm);
	}

	public void RegistrarMaterialSuelo(Material mat)
	{
		if (mat is ShaderMaterial sm && !_matsSuelo.Contains(sm)) _matsSuelo.Add(sm);
	}

	public void AplicarParametrosGrietaYCrater(float grietaActiva, Vector4 grietaSeg, float grietaAncho, Vector4 craterInfo, float grietaSinZigZag = 0.0f)
	{
		foreach (var sm in _matsAsfalto)
		{
			if (sm == null) continue;
			sm.SetShaderParameter("grieta_activa", grietaActiva);
			sm.SetShaderParameter("grieta_seg", grietaSeg);
			sm.SetShaderParameter("grieta_ancho", grietaAncho);
			sm.SetShaderParameter("grieta_sin_zigzag", grietaSinZigZag);
			sm.SetShaderParameter("crater_info", craterInfo);
		}
		foreach (var sm in _matsSuelo)
		{
			if (sm == null) continue;
			sm.SetShaderParameter("grieta_activa", grietaActiva);
			sm.SetShaderParameter("grieta_seg", grietaSeg);
			sm.SetShaderParameter("grieta_ancho", grietaAncho);
			sm.SetShaderParameter("grieta_sin_zigzag", grietaSinZigZag);
			sm.SetShaderParameter("crater_info", craterInfo);
		}
	}

	public void RegistrarMaterialFachada(Material mat)
	{
		if (mat is ShaderMaterial sm && !_matsFachada.Contains(sm)) _matsFachada.Add(sm);
	}

	public int ModoPreviewActual => _modoPreview;

	public float ObtenerVientoKmhActual()
	{
		float extra = Extremo != null ? Extremo.VientoKmhExtra : 0.0f;
		return Mathf.Max(VientoKmh, extra);
	}

	public Vector3 ObtenerVectorVientoMundo()
	{
		if (Extremo != null && Extremo.VectorViento.LengthSquared() > 0.25f)
		{
			return Extremo.VectorViento;
		}
		float ms = VientoKmh / 3.6f;
		if (ms < 0.2f) return Vector3.Zero;
		float ang = 0.65f + Mathf.Sin(_tiempoNubes * 0.08f) * 0.16f;
		return new Vector3(Mathf.Cos(ang) * ms, 0.0f, Mathf.Sin(ang) * ms);
	}

	public void AplicarPresetClimaExacto(int modoPreview)
	{
		_modoPreview = Mathf.Clamp(modoPreview, 0, 16);
		_horaMisionActiva = false;
		if (_modoPreview == 13)
		{
			IntensidadNieve = 0.62f;
			CoberturaNieve = 0.88f;
			HumedadSuperficie = 0.0f;
		}
		else if (_modoPreview == 14)
		{
			IntensidadNieve = 1.0f;
			CoberturaNieve = 1.0f;
			HumedadSuperficie = 0.0f;
		}
		else if (_modoPreview == 16)
		{
			IntensidadNieve = 0.92f;
			CoberturaNieve = 1.0f;
			HumedadSuperficie = 0.22f;
		}
		else
		{
			IntensidadNieve = 0.0f;
			CoberturaNieve = 0.0f;
			Nieve?.LimpiarHuellas();
		}
		SincronizarModoExtremoManual();
		ActualizarHoraDesdeReloj();
		_forzarSkyUpdate = true;
		_acumSkyUpdate = 99.0f;
		_acumShaderEnv = 0.25f;
		_ultimoTop = new Color(-1, -1, -1);
		AplicarAmbiente(0.016f);
	}

	public void AlternarModoPreview()
	{
		_modoPreview = (_modoPreview + 1) % 17;
		SincronizarModoExtremoManual();
		ActualizarHoraDesdeReloj();
		_forzarSkyUpdate = true;
		_acumSkyUpdate = 99.0f;
		_acumShaderEnv = 0.25f;
		_ultimoTop = new Color(-1, -1, -1);
		AplicarAmbiente(0.016f);
	}

	private void SincronizarModoExtremoManual()
	{
		if (Extremo == null) return;
		var tipo = _modoPreview switch
		{
			5 => ClimaExtremoMaracay.TipoClimaExtremo.TormentaElectrica,
			6 => ClimaExtremoMaracay.TipoClimaExtremo.HuracanInundacion,
			7 => ClimaExtremoMaracay.TipoClimaExtremo.TornadoEf4,
			8 => ClimaExtremoMaracay.TipoClimaExtremo.Terremoto,
			9 => ClimaExtremoMaracay.TipoClimaExtremo.IncendiosUrbanos,
			10 => ClimaExtremoMaracay.TipoClimaExtremo.Meteorito,
			11 => ClimaExtremoMaracay.TipoClimaExtremo.EclipseTotal,
			12 => ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal,
			13 => ClimaExtremoMaracay.TipoClimaExtremo.Nevada,
			14 => ClimaExtremoMaracay.TipoClimaExtremo.TormentaNieve,
			15 => ClimaExtremoMaracay.TipoClimaExtremo.NeblinaDensa,
			16 => ClimaExtremoMaracay.TipoClimaExtremo.NieveYGranizo,
			_ => ClimaExtremoMaracay.TipoClimaExtremo.Ninguno
		};
		Extremo.EstablecerTipo(tipo, esSorpresivo: false);
	}

	public void ForzarActualizacionIluminacion()
	{
		_forzarSkyUpdate = true;
		_acumSkyUpdate = 99.0f;
		AplicarAmbiente(0.016f);
	}

	private void ConstruirNubesLigeras()
	{
		var shader = ResourceLoader.Load<Shader>("res://shaders/nubes_maracay.gdshader");
		if (shader == null) return;

		_texNubes = CrearTexturaNubesSeamless();
		_matNubes = new ShaderMaterial { Shader = shader };
		_matNubes.SetShaderParameter("tex_nubes", _texNubes);
		_matNubes.SetShaderParameter("cobertura", 0.20f);
		_capaNubes = new MeshInstance3D
		{
			Name = "Nubes_Procedurales_1DrawCall",
			Mesh = new PlaneMesh { Size = new Vector2(2600.0f, 2600.0f), SubdivideWidth = 1, SubdivideDepth = 1 },
			MaterialOverride = _matNubes,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Position = new Vector3(150.0f, 235.0f, 0.0f)
		};
		AddChild(_capaNubes);
	}

	private static ImageTexture CrearTexturaNubesSeamless()
	{
		const int size = 128;
		byte[] bytes = new byte[size * size];

		static float HashTile(int ix, int iy, int period, int seed)
		{
			int x = ((ix % period) + period) % period;
			int y = ((iy % period) + period) % period;
			uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
			h = (h ^ (h >> 13)) * 1274126177u;
			return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0f;
		}

		static float NoiseTile(float u, float v, int period, int seed)
		{
			float fx = u * period;
			float fy = v * period;
			int x0 = (int)MathF.Floor(fx);
			int y0 = (int)MathF.Floor(fy);
			float tx = fx - x0;
			float ty = fy - y0;
			float sx = tx * tx * (3.0f - 2.0f * tx);
			float sy = ty * ty * (3.0f - 2.0f * ty);
			float a = HashTile(x0, y0, period, seed);
			float b = HashTile(x0 + 1, y0, period, seed);
			float c = HashTile(x0, y0 + 1, period, seed);
			float d = HashTile(x0 + 1, y0 + 1, period, seed);
			return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
		}

		for (int y = 0; y < size; y++)
		{
			float v = y / (float)size;
			for (int x = 0; x < size; x++)
			{
				float u = x / (float)size;
				float f =
					NoiseTile(u, v, 4, 11) * 0.50f +
					NoiseTile(u, v, 8, 23) * 0.27f +
					NoiseTile(u, v, 16, 47) * 0.15f +
					NoiseTile(u, v, 32, 89) * 0.08f;
				bytes[y * size + x] = (byte)Mathf.Clamp((int)(f * 255.0f), 0, 255);
			}
		}

		var img = Image.CreateFromData(size, size, false, Image.Format.L8, bytes);
		return ImageTexture.CreateFromImage(img);
	}

	private void ConstruirLluviaLigera()
	{
		_mmLluvia = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new BoxMesh { Size = new Vector3(0.018f, 0.95f, 0.018f) },
			InstanceCount = NumGotas
		};

		var matGota = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.76f, 0.86f, 0.96f, 0.42f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};

		var rng = new Random(2026);
		for (int i = 0; i < NumGotas; i++)
		{
			_gotasOffset[i] = new Vector3(
				(float)(rng.NextDouble() * 34.0 - 17.0),
				(float)(rng.NextDouble() * 18.0 - 2.0),
				(float)(rng.NextDouble() * 34.0 - 17.0)
			);
			_gotasVel[i] = 18.0f + (float)rng.NextDouble() * 9.0f;
		}

		_lluviaNodo = new MultiMeshInstance3D
		{
			Name = "Lluvia_3D_1DrawCall",
			Multimesh = _mmLluvia,
			MaterialOverride = matGota,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_lluviaNodo);
	}

	private async Task ConsultarClimaVpsAsync()
	{
		try
		{
			string url = $"{ClimaUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
			string json = await _http.GetStringAsync(url).ConfigureAwait(false);
			var dto = JsonSerializer.Deserialize<ClimaDto>(json);
			if (dto == null) return;

			double nowUtcUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			lock (_lock)
			{
				_ultimoClima = dto;
				if (dto.ServerUnixUtc > 1700000000)
				{
					_desfaseRelojUtcSeg = dto.ServerUnixUtc - nowUtcUnix;
					_tieneSyncServidor = true;
				}
			}

			Callable.From(AplicarDatosClimaRecibidos).CallDeferred();
		}
		catch (Exception ex)
		{
			TelemetriaLive.Warn("CLIMA", $"Clima VPS sin respuesta (usando reloj local Maracay UTC-4): {ex.Message}");
		}
	}

	private void AplicarDatosClimaRecibidos()
	{
		ClimaDto dto;
		lock (_lock) { dto = _ultimoClima; }
		if (dto == null) return;

		_amanecer = dto.AmanecerDecimal > 4.0f ? dto.AmanecerDecimal : 6.40f;
		_atardecer = dto.AtardecerDecimal > 16.0f ? dto.AtardecerDecimal : 18.10f;
		TemperaturaC = dto.TemperaturaC;
		_vientoRealKmh = dto.VientoKmh;
		if (!_horaMisionActiva || _modoPreview != 0) VientoKmh = dto.VientoKmh;
		_nubosidadReal = Mathf.Clamp(dto.NubosidadPct / 100.0f, 0.0f, 1.0f);
		_weatherCodeReal = dto.WeatherCode;
		_descReal = string.IsNullOrWhiteSpace(dto.Descripcion) ? "Maracay" : dto.Descripcion;

		// Filtrar ruido numérico de "llovizna traza" (0.05mm en modelo global con aire seco <68% HR o cielo parcialmente despejado)
		bool esRuidoLloviznaSeca =
			(dto.WeatherCode == 51 || dto.WeatherCode == 53) &&
			(dto.LluviaMm < 0.25f || (dto.HumedadPct > 0 && dto.HumedadPct < 68 && dto.LluviaMm < 0.45f) || (dto.NubosidadPct < 55 && dto.LluviaMm < 0.40f));

		int wcodeEff = dto.WeatherCode;
		float lluviaMmEff = dto.LluviaMm;
		if (esRuidoLloviznaSeca)
		{
			lluviaMmEff = 0.0f;
			wcodeEff = dto.NubosidadPct >= 80 ? 3 : (dto.NubosidadPct >= 38 ? 2 : (dto.NubosidadPct >= 15 ? 1 : 0));
			_descReal = wcodeEff switch { 3 => "Nublado", 2 => "Parcialmente nublado", 1 => "Mayormente despejado", _ => "Despejado" };
		}
		_weatherCodeReal = wcodeEff;

		// Calcular intensidad de lluvia real (0..1) desde mm/h o código WMO (51..99)
		float rainFromMm = lluviaMmEff >= 0.20f ? Mathf.Clamp(lluviaMmEff / 5.5f, 0.0f, 1.0f) : 0.0f;
		float rainFromCode = wcodeEff switch
		{
			>= 95 => 1.0f,
			65 or 82 => 0.90f,
			63 or 81 => 0.65f,
			61 or 80 => 0.42f,
			51 or 53 or 55 => 0.25f,
			_ => 0.0f
		};
		_lluviaReal = Mathf.Max(rainFromMm, rainFromCode);
		if (_modoPreview == 0)
		{
			_forzarSkyUpdate = true;
			_acumShaderEnv = 0.25f;
		}

		TelemetriaLive.Info("CLIMA",
			$"Sync VPS OK | Hora={HoraTexto} VET | {TemperaturaC:F1}°C | Nubes={dto.NubosidadPct}% | " +
			$"Lluvia={dto.LluviaMm:F1}mm (WMO {dto.WeatherCode}: {_descReal}) | LucesAuto={LucesAutomaticasActivas}");
	}

	public void EstablecerHoraMisionCinematica(float horaDecimal, bool activar)
	{
		_horaMisionActiva = activar;
		if (activar) _horaMisionDecimal = Mathf.Clamp(horaDecimal, 0.0f, 23.99f);
		_forzarSkyUpdate = true;
		_acumShaderEnv = 0.25f;
		// Si el jugador NO ha cambiado manualmente el clima/hora con [N], sincronizar audio y cielo al instante
		if (_modoPreview == 0)
		{
			ActualizarHoraDesdeReloj();
			AplicarAmbiente(0.016f);
		}
	}

	private void ActualizarHoraDesdeReloj()
	{
		if (_horaMisionActiva && _modoPreview == 0)
		{
			HoraDecimal = _horaMisionDecimal;
			Nubosidad = 0.34f;
			IntensidadLluvia = 0.0f;
			VientoKmh = 9.0f;
			DescripcionClima = HoraDecimal >= 17.75f ? "Atardecer" : "Tarde";
			return;
		}
		if (_modoPreview == 1) { HoraDecimal = 13.00f; Nubosidad = 0.22f; IntensidadLluvia = 0.0f; VientoKmh = 8.0f; DescripcionClima = "Día Soleado"; return; }
		if (_modoPreview == 2) { HoraDecimal = 18.08f; Nubosidad = 0.45f; IntensidadLluvia = 0.0f; VientoKmh = 10.0f; DescripcionClima = "Atardecer"; return; }
		if (_modoPreview == 3) { HoraDecimal = 21.50f; Nubosidad = 0.28f; IntensidadLluvia = 0.0f; VientoKmh = 6.0f; DescripcionClima = "Noche"; return; }
		if (_modoPreview == 4) { HoraDecimal = 20.40f; Nubosidad = 0.92f; IntensidadLluvia = 0.85f; VientoKmh = 26.0f; DescripcionClima = "Tormenta"; return; }
		if (_modoPreview == 5) { HoraDecimal = 19.60f; Nubosidad = 0.98f; IntensidadLluvia = 0.95f; VientoKmh = Mathf.Max(48.0f, Extremo?.VientoKmhExtra ?? 52.0f); DescripcionClima = "Tormenta Eléctrica Extrema"; return; }
		if (_modoPreview == 6) { HoraDecimal = 16.40f; Nubosidad = 1.00f; IntensidadLluvia = 1.00f; VientoKmh = Mathf.Max(96.0f, Extremo?.VientoKmhExtra ?? 112.0f); DescripcionClima = "Huracán · Granizo · Inundación"; return; }
		if (_modoPreview == 7) { HoraDecimal = 17.10f; Nubosidad = 0.96f; IntensidadLluvia = 0.58f; VientoKmh = Mathf.Max(118.0f, Extremo?.VientoKmhExtra ?? 128.0f); DescripcionClima = "Tornado EF-4"; return; }
		if (_modoPreview == 8) { HoraDecimal = 15.60f; Nubosidad = 0.48f; IntensidadLluvia = 0.0f; VientoKmh = 24.0f; DescripcionClima = "Terremoto M 8.6 · Falla Abierta"; return; }
		if (_modoPreview == 9) { HoraDecimal = 17.65f; Nubosidad = 0.62f; IntensidadLluvia = 0.0f; VientoKmh = 36.0f; DescripcionClima = "Incendios Urbanos Múltiples"; return; }
		if (_modoPreview == 10) { HoraDecimal = 16.80f; Nubosidad = 0.42f; IntensidadLluvia = 0.0f; VientoKmh = 42.0f; DescripcionClima = "Alerta Roja · Meteorito"; return; }
		if (_modoPreview == 11) { HoraDecimal = 13.40f; Nubosidad = 0.14f; IntensidadLluvia = 0.0f; VientoKmh = 18.0f; DescripcionClima = "Eclipse Solar Total"; return; }
		if (_modoPreview == 12) { HoraDecimal = 18.25f; Nubosidad = 1.00f; IntensidadLluvia = 1.00f; VientoKmh = Mathf.Max(142.0f, Extremo?.VientoKmhExtra ?? 156.0f); DescripcionClima = "Apocalipsis Total"; return; }
		if (_modoPreview == 13) { HoraDecimal = 11.20f; Nubosidad = 0.88f; IntensidadLluvia = 0.0f; VientoKmh = Mathf.Max(24.0f, Extremo?.VientoKmhExtra ?? 24.0f); TemperaturaC = -2.5f; DescripcionClima = "Nevada"; return; }
		if (_modoPreview == 14) { HoraDecimal = 15.10f; Nubosidad = 1.00f; IntensidadLluvia = 0.0f; VientoKmh = Mathf.Max(92.0f, Extremo?.VientoKmhExtra ?? 98.0f); TemperaturaC = -9.0f; DescripcionClima = "Tormenta de Nieve"; return; }
		if (_modoPreview == 15) { HoraDecimal = 6.95f; Nubosidad = 0.94f; IntensidadLluvia = 0.0f; VientoKmh = Mathf.Max(14.0f, Extremo?.VientoKmhExtra ?? 14.0f); DescripcionClima = "Neblina Densa"; return; }
		if (_modoPreview == 16) { HoraDecimal = 14.30f; Nubosidad = 0.98f; IntensidadLluvia = 0.0f; VientoKmh = Mathf.Max(74.0f, Extremo?.VientoKmhExtra ?? 78.0f); TemperaturaC = -6.5f; DescripcionClima = "Nieve + Granizo"; return; }

		int offsetSec = -14400; // Venezuela UTC-4
		lock (_lock)
		{
			if (_ultimoClima != null) offsetSec = _ultimoClima.UtcOffsetSec;
		}
		double unixUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (_tieneSyncServidor ? _desfaseRelojUtcSeg : 0.0);
		DateTimeOffset localMaracay = DateTimeOffset.FromUnixTimeSeconds((long)unixUtc).ToOffset(TimeSpan.FromSeconds(offsetSec));
		HoraDecimal = (float)(localMaracay.Hour + localMaracay.Minute / 60.0 + localMaracay.Second / 3600.0);
		Nubosidad = _nubosidadReal;
		IntensidadLluvia = _lluviaReal;
		VientoKmh = _vientoRealKmh;
		DescripcionClima = _descReal;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_tiempoNubes += dt;

		_acumSync += delta;
		if (_acumSync >= 180.0)
		{
			_acumSync = 0.0;
			_ = ConsultarClimaVpsAsync();
		}

		ActualizarHoraDesdeReloj();
		AplicarAmbiente(dt);
		ActualizarNubesYLluvia(dt);
	}

	private void AplicarAmbiente(float dt)
	{
		// 1. Ángulo solar real basado en amanecer/atardecer de Maracay (fijo y determinista durante cinemática de misión)
		float amanecerEff = _horaMisionActiva ? 6.40f : _amanecer;
		float atardecerEff = _horaMisionActiva ? 18.10f : _atardecer;
		float durDia = Mathf.Max(6.0f, atardecerEff - amanecerEff);
		float progresoDia = (HoraDecimal - amanecerEff) / durDia; // 0 = amanecer, 0.5 = cenit, 1.0 = atardecer

		float elevSolDeg;
		float azimutDeg;
		if (progresoDia >= 0.0f && progresoDia <= 1.0f)
		{
			elevSolDeg = Mathf.Sin(progresoDia * Mathf.Pi) * 76.0f;
			azimutDeg = Mathf.Lerp(-82.0f, 82.0f, progresoDia);
		}
		else
		{
			// Noche: elevación negativa para calcular oscuridad
			float horasDesdePuesta = HoraDecimal > atardecerEff ? (HoraDecimal - atardecerEff) : (HoraDecimal + 24.0f - atardecerEff);
			float horasHastaAlba = HoraDecimal < amanecerEff ? (amanecerEff - HoraDecimal) : (24.0f - HoraDecimal + amanecerEff);
			float minBorde = Mathf.Min(horasDesdePuesta, horasHastaAlba);
			elevSolDeg = -Mathf.Clamp(minBorde * 18.0f, 0.5f, 45.0f);
			azimutDeg = 35.0f;
		}

		// Factor de luz diurna (0 = noche cerrada, 1 = pleno día) y factor de crepúsculo (amanecer/atardecer)
		float luzDia = Mathf.Clamp((elevSolDeg + 7.5f) / 18.0f, 0.0f, 1.0f);
		float crepusculo = Mathf.Clamp(1.0f - Mathf.Abs(elevSolDeg - 1.5f) / 13.0f, 0.0f, 1.0f);
		float atenuacionClima = 1.0f - Nubosidad * 0.34f - IntensidadLluvia * 0.28f;
		atenuacionClima = Mathf.Clamp(atenuacionClima, 0.32f, 1.0f);

		FactorOscuridad = Mathf.Clamp(1.0f - luzDia, 0.0f, 1.0f);

		// Humedad física persistente del asfalto: se empapa al llover y seca gradualmente con el sol/calor
		float objNieve = _modoPreview == 13 ? 0.62f : (_modoPreview == 14 ? 1.0f : (_modoPreview == 16 ? 0.92f : 0.0f));
		IntensidadNieve = Mathf.MoveToward(IntensidadNieve, objNieve, dt * (objNieve > IntensidadNieve ? 0.95f : 0.55f));
		float objCobNieve = objNieve > 0.05f ? ((_modoPreview == 14 || _modoPreview == 16) ? 1.0f : 0.88f) : 0.0f;
		CoberturaNieve = Mathf.MoveToward(CoberturaNieve, objCobNieve, dt * (objCobNieve > CoberturaNieve ? 0.22f : 0.16f));

		if (_modoPreview == 16)
		{
			// Asfalto congelado brillante (no inundación tropical)
			HumedadSuperficie = Mathf.MoveToward(HumedadSuperficie, 0.24f, dt * 0.65f);
		}
		else if ((_modoPreview == 4 || ClimaExtremoActivo) && objNieve <= 0.01f && _modoPreview != 15 && HumedadSuperficie < 0.90f)
		{
			HumedadSuperficie = Mathf.MoveToward(HumedadSuperficie, 0.96f, dt * 1.6f);
		}
		else if (_modoPreview == 1 && IntensidadLluvia <= 0.01f)
		{
			HumedadSuperficie = Mathf.MoveToward(HumedadSuperficie, 0.0f, dt * 0.45f);
		}
		else if (IntensidadLluvia > 0.03f)
		{
			float objHum = Mathf.Clamp(IntensidadLluvia * 1.12f, 0.25f, 1.0f);
			HumedadSuperficie = Mathf.MoveToward(HumedadSuperficie, objHum, dt * (0.10f + IntensidadLluvia * 0.14f));
		}
		else if (HumedadSuperficie > 0.0f)
		{
			float tasaSecado = 0.009f + Mathf.Clamp((TemperaturaC - 20.0f) * 0.0007f, 0.0f, 0.014f) + luzDia * 0.014f;
			HumedadSuperficie = Mathf.MoveToward(HumedadSuperficie, 0.0f, dt * tasaSecado);
		}

		// Relámpagos si hay tormenta real (WMO 95..99 en modo Real 24h) o modo Lluvia Nocturna (en Extreme Weather los rayos 3D generan el flash)
		bool hayTormenta = (_modoPreview == 4) || (_modoPreview == 0 && !ClimaExtremoActivo && _weatherCodeReal >= 95 && IntensidadLluvia > 0.35f);
		if (hayTormenta)
		{
			_acumRelampago -= dt;
			if (_acumRelampago <= 0.0f)
			{
				_flashRelampago = 1.0f;
				_acumRelampago = (float)GD.RandRange(6.5, 15.0);
				_mundo?.Gestor?.Audio?.ReproducirTrueno(Mathf.Clamp(0.55f + IntensidadLluvia * 0.45f, 0.55f, 1.0f), (float)GD.RandRange(0.25, 0.85));
			}
		}
		if (_flashRelampago > 0.0f)
		{
			_flashRelampago = Mathf.MoveToward(_flashRelampago, 0.0f, dt * 3.8f);
		}

		// Actualizar motor de Extreme Weather (no dispara sorpresas climáticas durante cinemática de misión salvo cambio manual [N])
		Color horRef = _ultimoHor.R >= 0.0f ? _ultimoHor : new Color(0.28f, 0.33f, 0.38f);
		Extremo?.Actualizar(dt, _modoPreview == 0 && !_horaMisionActiva, luzDia, horRef);
		float eclipse01 = Extremo?.IntensidadEclipse ?? 0.0f;
		float flashDiamante = Extremo?.FlashAnilloDiamante ?? 0.0f;
		if (eclipse01 > 0.01f)
		{
			// Eclipse Solar Total: oscurece el mediodía a crepúsculo profundo (enciende postes, ventanas, faros y estrellas en pleno día!)
			luzDia *= Mathf.Lerp(1.0f, 0.12f, eclipse01);
			FactorOscuridad = Mathf.Max(FactorOscuridad, eclipse01 * 0.94f);
		}
		float flashTotal = Mathf.Max(_flashRelampago, Mathf.Max(Extremo?.FlashRelampagoExtra ?? 0.0f, flashDiamante * 0.95f));
		float nieblaExt = IntensidadNieblaExtrema;

		// 2. Luz direccional + Cielo procedural: actualizar rápido durante Eclipse/flash/misión
		_acumSkyUpdate += dt;
		float intervaloSky = (_horaMisionActiva || eclipse01 > 0.01f) ? 0.25f : 15.0f;
		bool actualizarSkyYSol = _forzarSkyUpdate || _acumSkyUpdate >= intervaloSky || flashTotal > 0.01f;
		if (actualizarSkyYSol)
		{
			_forzarSkyUpdate = false;
			if (flashTotal <= 0.01f) _acumSkyUpdate = 0.0f;

			bool conSombras = _sol != null && _sol.ShadowEnabled;
			if (_sol != null)
			{
				if (elevSolDeg > -3.5f)
				{
					if (_sombraPausadaNoche)
					{
						_sol.ShadowEnabled = true;
						_sombraPausadaNoche = false;
						conSombras = true;
					}
					float pitchLuz = -Mathf.Max(6.0f, elevSolDeg);
					_sol.RotationDegrees = new Vector3(pitchLuz, azimutDeg, 0.0f);
					Color colDia = conSombras ? new Color(1.0f, 0.94f, 0.84f) : new Color(1.0f, 0.96f, 0.89f);
					Color colCrep = new Color(1.0f, 0.56f, 0.26f);
					_sol.LightColor = colDia.Lerp(colCrep, crepusculo * 0.85f);
					float energiaDia = conSombras ? 1.56f : 1.38f;
					_sol.LightEnergy = Mathf.Lerp(0.30f, energiaDia, luzDia) * atenuacionClima + flashTotal * 1.65f;
				}
				else
				{
					_sol.RotationDegrees = new Vector3(-42.0f, -35.0f, 0.0f);
					_sol.LightColor = new Color(0.58f, 0.72f, 0.98f);
					_sol.LightEnergy = 0.34f * (1.0f - IntensidadLluvia * 0.30f) + flashTotal * 2.1f;
					// En móvil de noche cerrada la luz lunar es tenue: omitir el shadow pass ahorra +30% GPU sin cambio visual
					if (_esMovil && _sol.ShadowEnabled)
					{
						_sol.ShadowEnabled = false;
						_sombraPausadaNoche = true;
					}
				}
			}

			Color cieloTopDia = new Color(0.14f, 0.46f, 0.90f);
			Color cieloHorDia = new Color(0.76f, 0.88f, 0.96f);
			Color cieloTopCrep = new Color(0.16f, 0.20f, 0.44f);
			Color cieloHorCrep = new Color(0.95f, 0.48f, 0.24f);
			Color cieloTopNoche = new Color(0.025f, 0.040f, 0.095f);
			Color cieloHorNoche = new Color(0.075f, 0.110f, 0.190f);

			Color top = cieloTopNoche.Lerp(cieloTopDia, luzDia).Lerp(cieloTopCrep, crepusculo * 0.78f);
			Color hor = cieloHorNoche.Lerp(cieloHorDia, luzDia).Lerp(cieloHorCrep, crepusculo * 0.88f);

			Color grisTormenta = TornadoActivo
				? new Color(0.16f, 0.24f, 0.23f) * Mathf.Lerp(0.34f, 1.0f, luzDia)
				: new Color(0.26f, 0.30f, 0.36f) * Mathf.Lerp(0.26f, 1.0f, luzDia);
			float pesoGris = Mathf.Clamp(Nubosidad * 0.45f + IntensidadLluvia * 0.50f + nieblaExt * 0.35f, 0.0f, 0.92f);
			top = top.Lerp(grisTormenta, pesoGris);
			hor = hor.Lerp(grisTormenta * 1.15f, pesoGris);

			if (eclipse01 > 0.01f)
			{
				// Fenómeno real del Eclipse Total: cenit azul índigo profundo + horizonte 360° naranja crepuscular!
				Color topEclipse = new Color(0.022f, 0.036f, 0.115f);
				Color horEclipse = new Color(0.92f, 0.44f, 0.17f);
				top = top.Lerp(topEclipse, eclipse01 * 0.94f);
				hor = hor.Lerp(horEclipse, eclipse01 * 0.88f);
			}

			if (flashTotal > 0.05f)
			{
				top = top.Lerp(new Color(0.78f, 0.87f, 1.0f), flashTotal * 0.72f);
				hor = hor.Lerp(new Color(0.88f, 0.93f, 1.0f), flashTotal * 0.72f);
			}

			if (_skyMat != null && !PausarSkyPorAr)
			{
				float deltaCol =
					Mathf.Abs(top.R - _ultimoTop.R) + Mathf.Abs(top.G - _ultimoTop.G) + Mathf.Abs(top.B - _ultimoTop.B) +
					Mathf.Abs(hor.R - _ultimoHor.R) + Mathf.Abs(hor.G - _ultimoHor.G) + Mathf.Abs(hor.B - _ultimoHor.B);
				float minDeltaCol = _horaMisionActiva ? 0.005f : 0.015f;
				if (deltaCol > minDeltaCol || flashTotal > 0.05f)
				{
					_ultimoTop = top;
					_ultimoHor = hor;
					_skyMat.SkyTopColor = top;
					_skyMat.SkyHorizonColor = hor;
					_skyMat.GroundHorizonColor = hor * 0.82f;
					_skyMat.GroundBottomColor = new Color(0.05f, 0.07f, 0.10f).Lerp(new Color(0.26f, 0.27f, 0.25f), luzDia);
				}
			}

			if (_worldEnv?.Environment != null && !PausarSkyPorAr)
			{
				var env = _worldEnv.Environment;
				Color ambDia = conSombras ? new Color(0.74f, 0.85f, 1.0f) : new Color(0.80f, 0.88f, 0.98f);
				Color ambNoche = new Color(0.30f, 0.40f, 0.62f);
				env.AmbientLightColor = ambNoche.Lerp(ambDia, luzDia).Lerp(new Color(0.95f, 0.64f, 0.42f), crepusculo * 0.55f);
				float ambDiaE = conSombras ? 0.44f : 0.58f;
				float ambNocheE = conSombras ? 0.38f : 0.45f;
				env.AmbientLightEnergy = Mathf.Lerp(ambNocheE, ambDiaE, luzDia) * Mathf.Lerp(1.0f, 0.72f, IntensidadLluvia) + flashTotal * 0.55f;
				env.FogLightColor = hor;
				float fogBase = Mathf.Lerp(0.00034f, 0.0022f, Mathf.Clamp(IntensidadLluvia * 0.85f + FactorOscuridad * 0.20f, 0.0f, 1.0f));
				env.FogDensity = fogBase + nieblaExt * 0.0115f;
				if (env.VolumetricFogEnabled)
				{
					env.VolumetricFogAlbedo = hor.Lerp(Colors.White, 0.28f);
					env.VolumetricFogDensity = Mathf.Lerp(0.0032f, 0.016f, Mathf.Clamp(IntensidadLluvia * 0.80f + Nubosidad * 0.25f, 0.0f, 1.0f)) + nieblaExt * 0.022f;
				}
			}
		}

		// 4. Sincronizar materiales de edificios (ventanas iluminadas de noche), asfalto (mojado), postes, niebla y audio ambiente (cada 0.25s o al cambiar apagón)
		_acumShaderEnv += dt;
		bool cambioApagon = ApagonElectricoActivo != _ultimoApagon;
		if (_acumShaderEnv >= 0.25f || cambioApagon)
		{
			_acumShaderEnv = 0.0f;
			_ultimoApagon = ApagonElectricoActivo;
			float factorVentanas = Mathf.Clamp((FactorOscuridad - 0.25f) / 0.45f, 0.0f, 1.0f);
			if (ApagonElectricoActivo) factorVentanas *= 0.12f;
			foreach (var sm in _matsFachada)
			{
				sm?.SetShaderParameter("factor_noche", factorVentanas);
				sm?.SetShaderParameter("nieve_cobertura", CoberturaNieve);
			}
			foreach (var sm in _matsAsfalto)
			{
				sm?.SetShaderParameter("humedad_lluvia", HumedadSuperficie);
				sm?.SetShaderParameter("nieve_cobertura", CoberturaNieve);
			}
			foreach (var sm in _matsSuelo)
			{
				sm?.SetShaderParameter("nieve_cobertura", CoberturaNieve);
			}
			if (_worldEnv?.Environment != null && !PausarSkyPorAr)
			{
				var env = _worldEnv.Environment;
				float fogBase = Mathf.Lerp(0.00034f, 0.0022f, Mathf.Clamp(IntensidadLluvia * 0.85f + FactorOscuridad * 0.20f, 0.0f, 1.0f));
				env.FogDensity = fogBase + nieblaExt * 0.0115f;
				if (env.VolumetricFogEnabled)
				{
					env.VolumetricFogDensity = Mathf.Lerp(0.0032f, 0.016f, Mathf.Clamp(IntensidadLluvia * 0.80f + Nubosidad * 0.25f, 0.0f, 1.0f)) + nieblaExt * 0.022f;
				}
			}
			_mundo?.Ambientacion?.ActualizarLucesPostes(LucesAutomaticasActivas, FactorOscuridad, GetViewport()?.GetCamera3D());
			_mundo?.Gestor?.Audio?.ActualizarAudioLluvia(IntensidadLluvia);
			// En cinemática de misión (mientras el usuario NO haya elegido manualmente otro clima/hora con [N]),
			// silenciar grillos nocturnos para que jamás se cuele audio de noche real; si cambia clima manual, se respeta 100%!
			bool silenciarGrillosMision = _horaMisionActiva && _modoPreview == 0;
			_mundo?.Gestor?.Audio?.ActualizarAudioAmbienteCiudad(HoraDecimal, IntensidadLluvia, silenciarGrillosMision);
		}
	}

	/// <summary>
	/// Comprueba ultra-rápido (AABB + polígono 2D) si un punto 3D está bajo techo/dentro de un edificio intacto,
	/// impidiendo que la lluvia, el granizo o las ráfagas de viento atraviesen techos y paredes interiores.
	/// </summary>
	public bool PuntoBajoTechoEdificio(Vector3 posWorld)
	{
		for (int i = 0; i < _edificiosTechoCache.Count; i++)
		{
			var ed = _edificiosTechoCache[i];
			if (ed.Destruido) continue;
			// Estar ENCIMA de una azotea no es estar bajo techo (así nieva, sopla el viento y quedan huellas en techos)
			if (posWorld.Y >= ed.TopY - 0.35f) continue;
			if (posWorld.X < ed.MinX - 0.35f || posWorld.X > ed.MaxX + 0.35f ||
				posWorld.Z < ed.MinZ - 0.35f || posWorld.Z > ed.MaxZ + 0.35f) continue;
			if (PuntoEnPoligonoXZ(posWorld.X, posWorld.Z, ed.Footprint))
				return true;
		}
		return false;
	}

	private static bool PuntoEnPoligonoXZ(float x, float z, Vector2[] poly)
	{
		if (poly == null || poly.Length < 3) return true;
		bool dentro = false;
		int j = poly.Length - 1;
		for (int i = 0; i < poly.Length; i++)
		{
			float xi = poly[i].X, zi = poly[i].Y;
			float xj = poly[j].X, zj = poly[j].Y;
			bool cruza = ((zi > z) != (zj > z)) &&
						 (x < (xj - xi) * (z - zi) / (zj - zi + 1e-6f) + xi);
			if (cruza) dentro = !dentro;
			j = i;
		}
		return dentro;
	}

	private void ActualizarNubesYLluvia(float dt)
	{
		var cam = GetViewport()?.GetCamera3D();
		Vector3 camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;

		// Actualizar caché ligera de edificios intactos cercanos (para bloquear lluvia/granizo/viento dentro de casas)
		_acumCacheTecho += dt;
		if (_acumCacheTecho >= 0.35f && _mundo != null)
		{
			_acumCacheTecho = 0.0f;
			_edificiosTechoCache.Clear();
			foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(camPos, 28.0f))
			{
				if (!ed.Destruido) _edificiosTechoCache.Add(ed);
			}
		}

		// 1. Nubes ligeras siguiendo a la cámara en XZ (ocultas al atardecer/noche en móvil para ahorrar fill-rate Mali-G52)
		if (_capaNubes != null && _matNubes != null)
		{
			float coberturaEf = Mathf.Clamp(Nubosidad + IntensidadLluvia * 0.35f, 0.0f, 1.0f);
			bool mostrarNubes = !PausarSkyPorAr && coberturaEf >= 0.06f && !(_esMovil && FactorOscuridad > 0.38f);
			_capaNubes.Visible = mostrarNubes;
			if (mostrarNubes)
			{
				_capaNubes.GlobalPosition = new Vector3(camPos.X, 235.0f, camPos.Z);
				if (!_esMovil || _acumShaderEnv < 0.02f)
				{
					float luz = 1.0f - FactorOscuridad;
					float vel = 0.004f + Mathf.Clamp(VientoKmh, 2.0f, 45.0f) * 0.00055f;
					Color colLuz = new Color(0.16f, 0.20f, 0.30f).Lerp(new Color(0.98f, 0.98f, 1.0f), luz);
					Color colSombra = new Color(0.06f, 0.08f, 0.14f).Lerp(new Color(0.56f, 0.62f, 0.72f), luz);
					if (IntensidadLluvia > 0.1f)
					{
						colLuz = colLuz.Lerp(new Color(0.32f, 0.36f, 0.42f) * Mathf.Lerp(0.35f, 1.0f, luz), IntensidadLluvia * 0.8f);
						colSombra = colSombra.Lerp(new Color(0.14f, 0.16f, 0.20f) * Mathf.Lerp(0.30f, 1.0f, luz), IntensidadLluvia * 0.85f);
					}
					_matNubes.SetShaderParameter("cobertura", coberturaEf);
					_matNubes.SetShaderParameter("tiempo", _tiempoNubes);
					_matNubes.SetShaderParameter("velocidad_viento", vel);
					_matNubes.SetShaderParameter("color_luz", colLuz);
					_matNubes.SetShaderParameter("color_sombra", colSombra);
				}
			}
		}

		// 2. Nieve ligera + huellas universales (1 MultiMesh cada uno)
		Nieve?.Actualizar(dt, cam);

		// 3. Lluvia 3D ultra-ligera (solo activa cuando llueve)
		if (_lluviaNodo != null && _mmLluvia != null)
		{
			bool lloviendo = IntensidadLluvia > 0.03f;
			_lluviaNodo.Visible = lloviendo;
			if (lloviendo)
			{
				int activas = Mathf.Clamp((int)(NumGotas * Mathf.Clamp(IntensidadLluvia + 0.25f, 0.25f, 1.0f)), 40, NumGotas);
				float inclinacionViento = Mathf.Clamp(VientoKmh * 0.0055f, 0.03f, 0.52f);
				Basis bGota = Basis.FromEuler(new Vector3(0.0f, 0.0f, inclinacionViento));
				Transform3D oculta = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0, -500, 0));

				for (int i = 0; i < NumGotas; i++)
				{
					if (i >= activas)
					{
						_mmLluvia.SetInstanceTransform(i, oculta);
						continue;
					}
					Vector3 off = _gotasOffset[i];
					off.Y -= _gotasVel[i] * dt * (0.8f + IntensidadLluvia * 0.6f);
					off.X += inclinacionViento * 14.0f * dt;
					if (off.Y < -3.0f) off.Y += 18.0f;
					if (off.X > 17.0f) off.X -= 34.0f;
					_gotasOffset[i] = off;
					Vector3 posGota = camPos + off;
					if (PuntoBajoTechoEdificio(posGota))
					{
						_mmLluvia.SetInstanceTransform(i, oculta);
					}
					else
					{
						_mmLluvia.SetInstanceTransform(i, new Transform3D(bGota, posGota));
					}
				}
			}
		}
	}
}

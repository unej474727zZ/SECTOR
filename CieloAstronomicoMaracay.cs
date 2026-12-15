using Godot;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

/// <summary>
/// Bóveda Celeste Real de Maracay sincronizada en tiempo real con el VPS (http://162.35.32.113/maracay/sky/):
/// - Catálogo estelar real Hipparcos / Yale BSC5 (1,198 estrellas reales hasta mag 4.75 + 18 objetos Messier/NGC)
///   dibujado en 1 SOLO draw call (MultiMeshInstance3D) con color espectral B-V real y rotación sideral viva (LST).
/// - Efemérides reales en vivo (PyEphem VSOP87/Meeus en VPS): Sol, Luna con fase real exacta, Mercurio, Venus,
///   Marte, Júpiter (+ sus 4 lunas galileanas en vivo), Saturno (+ anillos inclinados reales), Urano y Neptuno.
/// - Cero impacto en FPS: 1 draw call para todas las estrellas; anillos de Saturno, lunas de Júpiter y nebulosas
///   se materializan ópticamente solo al apuntar con los Binoculares Astronómicos [F8 / BINOC].
/// </summary>
public partial class CieloAstronomicoMaracay : Node3D
{
	private const string SkyLiveUrl = "http://162.35.32.113/maracay/sky/live";
	private const string SkyCatalogUrl = "http://162.35.32.113/maracay/sky/catalog";
	private const double LatMaracayRad = 10.2615 * Math.PI / 180.0;
	private const double SinLat = 0.178141428; // sin(10.2615°)
	private const double CosLat = 0.984004894; // cos(10.2615°)

	private static readonly System.Net.Http.HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };

	public sealed class ObjetoCelesteInfo
	{
		public string Id;
		public string Nombre;
		public string Tipo;        // "Planeta", "Luna", "Sol", "Estrella", "Nebulosa", "Galaxia", "Cúmulo"
		public string Constelacion;
		public float AzimutDeg;
		public float ElevacionDeg;
		public float Magnitud;
		public string DetalleExtra;
		public Vector3 DireccionWorld;
		public Vector3 PosicionWorld;
		public Color ColorUi;
	}

	private sealed class StarDto
	{
		[JsonPropertyName("ra")] public float Ra { get; set; }
		[JsonPropertyName("dec")] public float Dec { get; set; }
		[JsonPropertyName("mag")] public float Mag { get; set; }
		[JsonPropertyName("bv")] public float Bv { get; set; }
		[JsonPropertyName("n")] public string Name { get; set; } = "";
		[JsonPropertyName("c")] public string Con { get; set; } = "";
	}

	private sealed class DsoDto
	{
		[JsonPropertyName("id")] public string Id { get; set; } = "";
		[JsonPropertyName("n")] public string Name { get; set; } = "";
		[JsonPropertyName("t")] public string Kind { get; set; } = "";
		[JsonPropertyName("ra")] public float Ra { get; set; }
		[JsonPropertyName("dec")] public float Dec { get; set; }
		[JsonPropertyName("mag")] public float Mag { get; set; }
		[JsonPropertyName("sz")] public float SizeDeg { get; set; }
		[JsonPropertyName("dist")] public string Dist { get; set; } = "";
		[JsonPropertyName("c")] public string Con { get; set; } = "";
		[JsonPropertyName("col")] public float[] Col { get; set; }
	}

	private sealed class CatalogDto
	{
		[JsonPropertyName("stars")] public List<StarDto> Stars { get; set; }
		[JsonPropertyName("dsos")] public List<DsoDto> Dsos { get; set; }
	}

	private sealed class MoonJupDto
	{
		[JsonPropertyName("n")] public string Name { get; set; } = "";
		[JsonPropertyName("x")] public float X { get; set; }
		[JsonPropertyName("y")] public float Y { get; set; }
	}

	private sealed class BodyDto
	{
		[JsonPropertyName("id")] public string Id { get; set; } = "";
		[JsonPropertyName("name")] public string Name { get; set; } = "";
		[JsonPropertyName("kind")] public string Kind { get; set; } = "";
		[JsonPropertyName("az")] public float Az { get; set; }
		[JsonPropertyName("alt")] public float Alt { get; set; }
		[JsonPropertyName("ra")] public float Ra { get; set; }
		[JsonPropertyName("dec")] public float Dec { get; set; }
		[JsonPropertyName("mag")] public float Mag { get; set; }
		[JsonPropertyName("dist_au")] public float DistAu { get; set; }
		[JsonPropertyName("dist_km")] public double DistKm { get; set; }
		[JsonPropertyName("size_arcsec")] public float SizeArcsec { get; set; }
		[JsonPropertyName("phase_pct")] public float PhasePct { get; set; }
		[JsonPropertyName("waxing")] public bool Waxing { get; set; }
		[JsonPropertyName("phase_name")] public string PhaseName { get; set; } = "";
		[JsonPropertyName("ring_tilt_deg")] public float RingTiltDeg { get; set; }
		[JsonPropertyName("con")] public string Con { get; set; } = "";
		[JsonPropertyName("col")] public float[] Col { get; set; }
		[JsonPropertyName("moons")] public List<MoonJupDto> Moons { get; set; }
	}

	private sealed class SkyLiveDto
	{
		[JsonPropertyName("ok")] public bool Ok { get; set; }
		[JsonPropertyName("lst_deg")] public double LstDeg { get; set; }
		[JsonPropertyName("server_unix_utc")] public double ServerUnixUtc { get; set; }
		[JsonPropertyName("bodies")] public List<BodyDto> Bodies { get; set; }
	}

	private sealed class CuerpoVisual
	{
		public BodyDto Datos;
		public Node3D Pivote;
		public MeshInstance3D Punto;
		public MeshInstance3D DiscoDetalle;
		public MeshInstance3D AnilloSaturno;
		public MeshInstance3D[] LunasGalileanas;
		public ShaderMaterial MatLuna;
		public StandardMaterial3D MatPunto;
		public Vector3 DirWorld;
		public Vector3 PosWorld;
	}

	private sealed class DsoVisual
	{
		public DsoDto Datos;
		public MeshInstance3D Nube;
		public ShaderMaterial Mat;
		public Vector3 DirWorld;
		public Vector3 PosWorld;
		public float AzDeg;
		public float AltDeg;
	}

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esHeadless;
	private bool _esMovil;

	private readonly object _lock = new();
	private List<StarDto> _catalogoEstrellas;
	private List<DsoDto> _catalogoDsos;
	private bool _catalogoPendienteAplicar = false;
	private SkyLiveDto _ultimoLive;
	private bool _livePendienteAplicar = false;
	private double _lstBaseDeg = 0.0;
	private double _lstStampSec = 0.0;
	private bool _tieneLive = false;
	private bool _peticionLiveEnCurso = false;
	private bool _peticionCatalogEnCurso = false;
	private double _acumPollLive = 0.0;
	private double _acumReproyEstrellas = 99.0;
	private float _ultimoCamFar = -1.0f;
	private bool _ultimoEnBinoc = false;

	// Contenedor que sigue a la cámara (bóveda infinita adaptada a cam.Far)
	private Node3D _domoRaiz;
	private MultiMeshInstance3D _mmEstrellasNodo;
	private MultiMesh _mmEstrellas;
	private ShaderMaterial _matEstrellas;
	private float _visibilidadEstrellasActual = -1.0f;
	private readonly List<StarDto> _estrellasActivas = new();
	private readonly List<(StarDto star, Vector3 dir, float az, float alt)> _estrellasNombradasVisibles = new();

	private readonly Dictionary<string, CuerpoVisual> _cuerpos = new();
	private readonly List<DsoVisual> _dsos = new();

	private static Shader _shaderEstrellaSuave;
	private static Shader _shaderLunaFase;
	private static Shader _shaderDsoGlow;

	public bool SincronizadoVps => _tieneLive;
	public string ResumenVisiblesAhora { get; private set; } = "";

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "CieloAstronomicoMaracay";
		_esHeadless = DisplayServer.GetName() == "headless";
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		if (_esHeadless) return;

		_domoRaiz = new Node3D { Name = "DomoCelesteMaracay" };
		AddChild(_domoRaiz);

		// Calcular LST local inicial inmediatamente mientras responde el VPS
		_lstBaseDeg = CalcularLstAproximadoMaracay(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		_lstStampSec = Time.GetTicksMsec() / 1000.0;

		_ = DescargarCatalogoAsync();
		_ = DescargarLiveAsync();
	}

	private static double CalcularLstAproximadoMaracay(double unixSec)
	{
		// GMST en grados desde J2000 + longitud de Maracay (-67.6180°)
		double jd = unixSec / 86400.0 + 2440587.5;
		double d = jd - 2451545.0;
		double gmst = (280.46061837 + 360.98564736629 * d) % 360.0;
		double lst = (gmst - 67.6180) % 360.0;
		if (lst < 0.0) lst += 360.0;
		return lst;
	}

	private double ObtenerLstActualDeg()
	{
		double nowS = Time.GetTicksMsec() / 1000.0;
		double dtS = Math.Clamp(nowS - _lstStampSec, 0.0, 3600.0);
		// Velocidad sideral real: 360.985647° / 86400s = 0.0041780746°/s
		double lst = (_lstBaseDeg + dtS * 0.0041780746) % 360.0;
		if (lst < 0.0) lst += 360.0;
		return lst;
	}

	private async Task DescargarCatalogoAsync()
	{
		if (_peticionCatalogEnCurso) return;
		_peticionCatalogEnCurso = true;
		try
		{
			using var resp = await _http.GetAsync(SkyCatalogUrl);
			if (resp.IsSuccessStatusCode)
			{
				string json = await resp.Content.ReadAsStringAsync();
				var dto = JsonSerializer.Deserialize<CatalogDto>(json);
				if (dto != null && dto.Stars != null && dto.Stars.Count > 0)
				{
					lock (_lock)
					{
						_catalogoEstrellas = dto.Stars;
						_catalogoDsos = dto.Dsos ?? new List<DsoDto>();
						_catalogoPendienteAplicar = true;
					}
				}
			}
		}
		catch
		{
			// Reintentará silenciosamente si no hay red
		}
		finally
		{
			_peticionCatalogEnCurso = false;
		}
	}

	private async Task DescargarLiveAsync()
	{
		if (_peticionLiveEnCurso) return;
		_peticionLiveEnCurso = true;
		try
		{
			using var resp = await _http.GetAsync(SkyLiveUrl);
			if (resp.IsSuccessStatusCode)
			{
				string json = await resp.Content.ReadAsStringAsync();
				var dto = JsonSerializer.Deserialize<SkyLiveDto>(json);
				if (dto != null && dto.Ok && dto.Bodies != null)
				{
					lock (_lock)
					{
						_ultimoLive = dto;
						_livePendienteAplicar = true;
					}
				}
			}
		}
		catch
		{
			// Sin internet: mantiene último estado sideral propagado
		}
		finally
		{
			_peticionLiveEnCurso = false;
		}
	}

	private static Shader ObtenerShaderEstrella()
	{
		if (_shaderEstrellaSuave != null) return _shaderEstrellaSuave;
		_shaderEstrellaSuave = new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;

uniform float sky_alpha : hint_range(0.0, 1.0) = 1.0;

void vertex() {
	// Billboard suave siempre mirando a la cámara manteniendo escala de la instancia MultiMesh
	vec3 sc = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(INV_VIEW_MATRIX[0].xyz * sc.x, 0.0),
		vec4(INV_VIEW_MATRIX[1].xyz * sc.y, 0.0),
		vec4(INV_VIEW_MATRIX[2].xyz * sc.z, 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	vec2 p = UV * 2.0 - vec2(1.0);
	float r = length(p);
	if (r > 1.0) discard;
	float core = exp(-r * r * 11.5);
	float halo = exp(-r * r * 3.0) * 0.42;
	float intensity = clamp(core + halo, 0.0, 1.0) * sky_alpha;
	ALBEDO = COLOR.rgb * (0.95 + core * 1.45);
	ALPHA = intensity * COLOR.a;
}
"
		};
		return _shaderEstrellaSuave;
	}

	private static Shader ObtenerShaderLunaFase()
	{
		if (_shaderLunaFase != null) return _shaderLunaFase;
		_shaderLunaFase = new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, fog_disabled;

uniform float phase_frac : hint_range(0.0, 1.0) = 0.5;
uniform float waxing = 1.0;
uniform float sky_vis : hint_range(0.0, 1.0) = 1.0;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}
float n2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
	           mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	vec3 sc = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(INV_VIEW_MATRIX[0].xyz * sc.x, 0.0),
		vec4(INV_VIEW_MATRIX[1].xyz * sc.y, 0.0),
		vec4(INV_VIEW_MATRIX[2].xyz * sc.z, 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	vec2 p = UV * 2.0 - vec2(1.0);
	float r2 = dot(p, p);
	if (r2 > 1.0) discard;
	float z = sqrt(max(0.0, 1.0 - r2));
	vec3 n = vec3(p.x, p.y, z);

	// Dirección solar real desde la fracción de fase lunar (0=nueva, 0.5=cuarto, 1=llena)
	float ang = (1.0 - clamp(phase_frac, 0.0, 1.0)) * 3.14159265;
	float lado = waxing > 0.5 ? 1.0 : -1.0;
	vec3 sunDir = normalize(vec3(sin(ang) * lado, 0.14, cos(ang)));
	float ndl = smoothstep(-0.06, 0.14, dot(n, sunDir));

	// Mares lunares y cráteres procedurales realistas
	float m1 = n2(p * 3.8 + vec2(1.4, 2.7));
	float m2 = n2(p * 11.0 + vec2(4.2, 0.8));
	float maria = smoothstep(0.38, 0.68, m1 * 0.72 + m2 * 0.28);
	vec3 albedoLuna = mix(vec3(0.56, 0.56, 0.54), vec3(0.96, 0.94, 0.88), maria);
	float luzCeniza = 0.055 * sky_vis; // Luz cenicienta sutil del lado oscuro de la Luna
	vec3 col = albedoLuna * (luzCeniza + ndl * 1.18);
	float bordeSuave = smoothstep(1.0, 0.92, sqrt(r2));
	ALBEDO = col;
	ALPHA = bordeSuave * clamp(0.38 + sky_vis * 0.62, 0.38, 1.0);
}
"
		};
		return _shaderLunaFase;
	}

	private static Shader ObtenerShaderDsoGlow()
	{
		if (_shaderDsoGlow != null) return _shaderDsoGlow;
		_shaderDsoGlow = new Shader
		{
			Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;

uniform vec3 tint_col = vec3(0.95, 0.58, 0.80);
uniform float intensity : hint_range(0.0, 1.0) = 0.65;

void vertex() {
	vec3 sc = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(INV_VIEW_MATRIX[0].xyz * sc.x, 0.0),
		vec4(INV_VIEW_MATRIX[1].xyz * sc.y, 0.0),
		vec4(INV_VIEW_MATRIX[2].xyz * sc.z, 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	vec2 p = UV * 2.0 - vec2(1.0);
	float r = length(p);
	if (r > 1.0) discard;
	float nube = exp(-r * r * 3.8) * 0.75 + exp(-r * r * 14.0) * 0.55;
	ALBEDO = tint_col;
	ALPHA = clamp(nube * intensity, 0.0, 0.88);
}
"
		};
		return _shaderDsoGlow;
	}

	private static Color ColorDesdeIndiceBV(float bv)
	{
		// Conversión astrofísica real de índice espectral B-V (O/B azul -> A blanco -> G amarillo -> K/M naranja-rojo)
		bv = Mathf.Clamp(bv, -0.35f, 2.0f);
		if (bv < 0.0f)
		{
			float t = (bv + 0.35f) / 0.35f;
			return new Color(0.62f, 0.78f, 1.0f).Lerp(new Color(0.92f, 0.96f, 1.0f), t);
		}
		if (bv < 0.45f)
		{
			float t = bv / 0.45f;
			return new Color(0.92f, 0.96f, 1.0f).Lerp(new Color(1.0f, 0.99f, 0.92f), t);
		}
		if (bv < 1.05f)
		{
			float t = (bv - 0.45f) / 0.60f;
			return new Color(1.0f, 0.99f, 0.92f).Lerp(new Color(1.0f, 0.85f, 0.58f), t);
		}
		float tRed = Mathf.Clamp((bv - 1.05f) / 0.95f, 0.0f, 1.0f);
		return new Color(1.0f, 0.85f, 0.58f).Lerp(new Color(1.0f, 0.56f, 0.34f), tRed);
	}

	private static (Vector3 dir, float azDeg, float altDeg) EcuatorialAHorizonte(double raDeg, double decDeg, double lstDeg)
	{
		double haRad = (lstDeg - raDeg) * Math.PI / 180.0;
		double decRad = decDeg * Math.PI / 180.0;
		double sinDec = Math.Sin(decRad);
		double cosDec = Math.Cos(decRad);
		double cosHa = Math.Cos(haRad);
		double sinHa = Math.Sin(haRad);

		double sinAlt = Math.Clamp(sinDec * SinLat + cosDec * CosLat * cosHa, -1.0, 1.0);
		double altRad = Math.Asin(sinAlt);
		double cosAlt = Math.Cos(altRad);

		double azRad = 0.0;
		if (cosAlt > 1e-6)
		{
			double sinAz = -cosDec * sinHa / cosAlt;
			double cosAz = (sinDec - sinAlt * SinLat) / (cosAlt * CosLat);
			azRad = Math.Atan2(sinAz, cosAz);
			if (azRad < 0.0) azRad += Math.PI * 2.0;
		}

		// Coordenadas Maracay: -Z = Norte, +X = Este, +Y = Arriba
		float dirX = (float)(Math.Sin(azRad) * cosAlt);
		float dirY = (float)sinAlt;
		float dirZ = (float)(-Math.Cos(azRad) * cosAlt);
		return (new Vector3(dirX, dirY, dirZ).Normalized(), (float)(azRad * 180.0 / Math.PI), (float)(altRad * 180.0 / Math.PI));
	}

	private static Vector3 DirDesdeAzAlt(float azDeg, float altDeg)
	{
		float az = Mathf.DegToRad(azDeg);
		float al = Mathf.DegToRad(altDeg);
		float c = Mathf.Cos(al);
		return new Vector3(Mathf.Sin(az) * c, Mathf.Sin(al), -Mathf.Cos(az) * c).Normalized();
	}

	private void ConstruirCapaEstrellas(List<StarDto> stars, List<DsoDto> dsos)
	{
		_estrellasActivas.Clear();
		int maxStars = _esMovil ? 540 : stars.Count;
		for (int i = 0; i < Math.Min(maxStars, stars.Count); i++)
		{
			_estrellasActivas.Add(stars[i]);
		}

		if (_mmEstrellasNodo != null && IsInstanceValid(_mmEstrellasNodo))
		{
			_mmEstrellasNodo.QueueFree();
		}
		_matEstrellas = new ShaderMaterial { Shader = ObtenerShaderEstrella() };
		_matEstrellas.SetShaderParameter("sky_alpha", 0.0f);

		_mmEstrellas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = new QuadMesh { Size = Vector2.One },
			InstanceCount = _estrellasActivas.Count
		};
		_mmEstrellasNodo = new MultiMeshInstance3D
		{
			Name = "EstrellasHipparcosMultiMesh",
			Multimesh = _mmEstrellas,
			MaterialOverride = _matEstrellas,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			ExtraCullMargin = 4096.0f
		};
		_domoRaiz.AddChild(_mmEstrellasNodo);

		// Construir objetos de cielo profundo (Messier / NGC — visibles al mirar con Binoculares!)
		foreach (var dv in _dsos)
		{
			if (dv.Nube != null && IsInstanceValid(dv.Nube)) dv.Nube.QueueFree();
		}
		_dsos.Clear();
		foreach (var d in dsos)
		{
			var matD = new ShaderMaterial { Shader = ObtenerShaderDsoGlow() };
			Color cD = (d.Col != null && d.Col.Length >= 3) ? new Color(d.Col[0], d.Col[1], d.Col[2]) : new Color(0.75f, 0.86f, 1.0f);
			matD.SetShaderParameter("tint_col", new Vector3(cD.R, cD.G, cD.B));
			matD.SetShaderParameter("intensity", 0.55f);
			var mi = new MeshInstance3D
			{
				Name = $"DSO_{d.Id}",
				Mesh = new QuadMesh { Size = Vector2.One },
				MaterialOverride = matD,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			_domoRaiz.AddChild(mi);
			_dsos.Add(new DsoVisual { Datos = d, Nube = mi, Mat = matD });
		}

		_acumReproyEstrellas = 99.0;
		TelemetriaLive.Info("SKY", $"Catálogo estelar real cargado desde VPS: {_estrellasActivas.Count} estrellas Hipparcos + {_dsos.Count} objetos Messier/NGC");
	}

	private void AplicarDatosLive(SkyLiveDto dto)
	{
		_lstBaseDeg = dto.LstDeg;
		_lstStampSec = Time.GetTicksMsec() / 1000.0;
		_tieneLive = true;

		var visiblesList = new List<string>();
		foreach (var b in dto.Bodies)
		{
			if (!_cuerpos.TryGetValue(b.Id, out var cv))
			{
				cv = CrearVisualCuerpo(b);
				_cuerpos[b.Id] = cv;
			}
			cv.Datos = b;
			cv.DirWorld = DirDesdeAzAlt(b.Az, b.Alt);

			if (b.Id == "moon" && cv.MatLuna != null)
			{
				cv.MatLuna.SetShaderParameter("phase_frac", Mathf.Clamp(b.PhasePct / 100.0f, 0.0f, 1.0f));
				cv.MatLuna.SetShaderParameter("waxing", b.Waxing ? 1.0f : 0.0f);
			}
			if (b.Alt >= 2.0f && b.Id != "sun")
			{
				string card = RumboCorto(b.Az);
				visiblesList.Add($"{b.Name} ({card} {b.Alt:F0}°)");
			}
		}
		ResumenVisiblesAhora = visiblesList.Count > 0
			? "VISIBLES AHORA: " + string.Join(" · ", visiblesList)
			: "EXPLORA ESTRELLAS Y NEBULOSAS EN EL CIELO DE MARACAY";
		_acumReproyEstrellas = 99.0;
	}

	private static string RumboCorto(float az)
	{
		string[] dirs = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };
		int i = Mathf.RoundToInt(az / 45.0f) & 7;
		return dirs[i];
	}

	private CuerpoVisual CrearVisualCuerpo(BodyDto b)
	{
		var piv = new Node3D { Name = $"Astro_{b.Id}", Visible = false };
		_domoRaiz.AddChild(piv);

		Color col = (b.Col != null && b.Col.Length >= 3)
			? new Color(b.Col[0], b.Col[1], b.Col[2])
			: Colors.White;

		var cv = new CuerpoVisual { Datos = b, Pivote = piv };

		if (b.Id == "moon")
		{
			var matLuna = new ShaderMaterial { Shader = ObtenerShaderLunaFase() };
			matLuna.SetShaderParameter("phase_frac", Mathf.Clamp(b.PhasePct / 100.0f, 0.0f, 1.0f));
			matLuna.SetShaderParameter("waxing", b.Waxing ? 1.0f : 0.0f);
			var discoLuna = new MeshInstance3D
			{
				Name = "DiscoLunaFaseReal",
				Mesh = new QuadMesh { Size = Vector2.One },
				MaterialOverride = matLuna,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			piv.AddChild(discoLuna);
			cv.MatLuna = matLuna;
			cv.DiscoDetalle = discoLuna;
			return cv;
		}

		// Punto luminoso a simple vista (estrellas/planetas con DisableFog)
		var matPt = new StandardMaterial3D
		{
			AlbedoColor = col,
			EmissionEnabled = true,
			Emission = col,
			EmissionEnergyMultiplier = b.Id == "venus" || b.Id == "jupiter" ? 5.2f : (b.Id == "mars" || b.Id == "saturn" ? 4.0f : 2.6f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			DisableFog = true
		};
		var ptMesh = new MeshInstance3D
		{
			Name = $"Punto_{b.Id}",
			Mesh = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 8, Rings = 6 },
			MaterialOverride = matPt,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		piv.AddChild(ptMesh);
		cv.Punto = ptMesh;
		cv.MatPunto = matPt;

		// Disco planetario detallado 3D visible al acercar con Binoculares (Saturno con anillos, Júpiter + 4 lunas, Marte, Venus, etc.)
		if (b.Kind == "planet")
		{
			var matDisco = new StandardMaterial3D
			{
				AlbedoColor = col,
				EmissionEnabled = true,
				Emission = col,
				EmissionEnergyMultiplier = 1.35f,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				DisableFog = true
			};
			var disco = new MeshInstance3D
			{
				Name = $"Disco_{b.Id}",
				Mesh = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 16, Rings = 10 },
				MaterialOverride = matDisco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			piv.AddChild(disco);
			cv.DiscoDetalle = disco;

			if (b.Id == "saturn")
			{
				var matRing = new StandardMaterial3D
				{
					AlbedoColor = new Color(0.95f, 0.86f, 0.64f, 0.85f),
					EmissionEnabled = true,
					Emission = new Color(0.95f, 0.84f, 0.58f),
					EmissionEnergyMultiplier = 1.15f,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					CullMode = BaseMaterial3D.CullModeEnum.Disabled,
					DisableFog = true
				};
				var ring = new MeshInstance3D
				{
					Name = "AnillosSaturno",
					Mesh = new TorusMesh { InnerRadius = 0.72f, OuterRadius = 1.18f, Rings = 24, RingSegments = 8 },
					MaterialOverride = matRing,
					Scale = new Vector3(1.0f, 0.08f, 1.0f),
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					Visible = false
				};
				piv.AddChild(ring);
				cv.AnilloSaturno = ring;
			}
			else if (b.Id == "jupiter")
			{
				cv.LunasGalileanas = new MeshInstance3D[4];
				var matL = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.96f, 0.86f),
					EmissionEnabled = true,
					Emission = new Color(1.0f, 0.96f, 0.86f),
					EmissionEnergyMultiplier = 3.2f,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					DisableFog = true
				};
				for (int m = 0; m < 4; m++)
				{
					var lm = new MeshInstance3D
					{
						Name = $"LunaGalileana_{m}",
						Mesh = new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 6, Rings = 4 },
						MaterialOverride = matL,
						CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
						Visible = false
					};
					piv.AddChild(lm);
					cv.LunasGalileanas[m] = lm;
				}
			}
		}

		return cv;
	}

	private void ReproyectarEstrellasYDsos(float distDomo, float factorOscuridad, bool enBinoculares)
	{
		if (_mmEstrellas == null || _estrellasActivas.Count == 0) return;

		double lst = ObtenerLstActualDeg();
		_estrellasNombradasVisibles.Clear();

		float escalaBase = distDomo / 100.0f;
		for (int i = 0; i < _estrellasActivas.Count; i++)
		{
			var s = _estrellasActivas[i];
			var (dir, az, alt) = EcuatorialAHorizonte(s.Ra, s.Dec, lst);
			if (alt < 0.8f)
			{
				// Bajo el horizonte: escala 0 (descartada al instante por GPU)
				_mmEstrellas.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Down * 10.0f));
				continue;
			}

			// Tamaño y brillo reales según magnitud aparente (Sirius -1.44 destaca, mag 4.7 es sutil)
			float magNorm = Mathf.Clamp((4.9f - s.Mag) / 6.3f, 0.08f, 1.0f);
			float size = escalaBase * Mathf.Lerp(0.32f, 1.85f, magNorm * magNorm);
			if (enBinoculares) size *= 0.62f; // Más nítidas y puntuales bajo aumento óptico!

			// Extinción atmosférica real cerca del horizonte (< 12°)
			float extHoriz = Mathf.Clamp((alt - 0.8f) / 11.0f, 0.18f, 1.0f);
			Color col = ColorDesdeIndiceBV(s.Bv);
			col.A = Mathf.Clamp((0.26f + magNorm * 0.74f) * extHoriz, 0.08f, 1.0f);

			_mmEstrellas.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), dir * distDomo));
			_mmEstrellas.SetInstanceColor(i, col);

			if (!string.IsNullOrEmpty(s.Name) && s.Mag <= 3.2f)
			{
				_estrellasNombradasVisibles.Add((s, dir, az, alt));
			}
		}

		// Proyectar objetos de cielo profundo (Messier / NGC)
		float distDso = distDomo * 0.96f;
		foreach (var dv in _dsos)
		{
			var (dir, az, alt) = EcuatorialAHorizonte(dv.Datos.Ra, dv.Datos.Dec, lst);
			dv.DirWorld = dir;
			dv.AzDeg = az;
			dv.AltDeg = alt;
			bool visDso = alt >= 3.0f && factorOscuridad >= 0.42f && enBinoculares;
			dv.Nube.Visible = visDso;
			if (visDso)
			{
				float szWorld = Mathf.Clamp(dv.Datos.SizeDeg, 0.45f, 3.6f) * (distDso * 0.018f);
				dv.Nube.Position = dir * distDso;
				dv.Nube.Scale = Vector3.One * szWorld;
				dv.Mat.SetShaderParameter("intensity", Mathf.Clamp((factorOscuridad - 0.35f) * 0.95f, 0.15f, 0.78f));
			}
		}
	}

	public override void _Process(double delta)
	{
		if (_esHeadless || _domoRaiz == null) return;

		// Aplicar descargas asíncronas en hilo principal
		List<StarDto> starsPend = null;
		List<DsoDto> dsosPend = null;
		SkyLiveDto livePend = null;
		lock (_lock)
		{
			if (_catalogoPendienteAplicar)
			{
				starsPend = _catalogoEstrellas;
				dsosPend = _catalogoDsos;
				_catalogoPendienteAplicar = false;
			}
			if (_livePendienteAplicar)
			{
				livePend = _ultimoLive;
				_livePendienteAplicar = false;
			}
		}
		if (starsPend != null) ConstruirCapaEstrellas(starsPend, dsosPend);
		if (livePend != null) AplicarDatosLive(livePend);

		// Polling suave al VPS cada 60s para mantener planetas, Luna y LST exactos
		_acumPollLive += delta;
		if (_acumPollLive >= 60.0)
		{
			_acumPollLive = 0.0;
			_ = DescargarLiveAsync();
			if (_estrellasActivas.Count == 0) _ = DescargarCatalogoAsync();
		}

		var cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam)) return;

		_domoRaiz.GlobalPosition = cam.GlobalPosition;

		float osc = _mundo?.Clima?.FactorOscuridad ?? 0.85f;
		bool enBinoc = _jugador != null && IsInstanceValid(_jugador) && _jugador.BinocularesActivos;
		float distDomo = Mathf.Clamp(cam.Far * 0.90f, 132.0f, 980.0f);

		// Visibilidad de estrellas según hora del día / clima (se ocultan bajo nubes espesas o niebla de Extreme Weather)
		float nubClima = _mundo?.Clima?.Nubosidad ?? 0.0f;
		float niebExt = _mundo?.Clima?.IntensidadNieblaExtrema ?? 0.0f;
		float atenuacionNubes = 1.0f - Mathf.Clamp(nubClima * 0.65f + niebExt * 0.92f, 0.0f, 0.96f);
		float alphaEstrellas = Mathf.Clamp((osc - 0.18f) / 0.52f, 0.0f, 1.0f) * atenuacionNubes;
		if (_mmEstrellasNodo != null)
		{
			_mmEstrellasNodo.Visible = alphaEstrellas > 0.02f;
			if (_matEstrellas != null && Mathf.Abs(alphaEstrellas - _visibilidadEstrellasActual) > 0.01f)
			{
				_visibilidadEstrellasActual = alphaEstrellas;
				_matEstrellas.SetShaderParameter("sky_alpha", alphaEstrellas);
			}
		}

		// Reproyectar catálogo estelar cada 10s, al cambiar cam.Far o al instante al abrir/cerrar binoculares
		_acumReproyEstrellas += delta;
		if (_acumReproyEstrellas >= 10.0 || Mathf.Abs(cam.Far - _ultimoCamFar) > 2.0f || enBinoc != _ultimoEnBinoc)
		{
			_acumReproyEstrellas = 0.0;
			_ultimoCamFar = cam.Far;
			_ultimoEnBinoc = enBinoc;
			ReproyectarEstrellasYDsos(distDomo, osc, enBinoc);
		}

		// Actualizar posiciones de cuerpos del Sistema Solar (Luna, Sol, Planetas)
		float distPlanetas = distDomo * 0.94f;
		Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
		foreach (var kv in _cuerpos)
		{
			var cv = kv.Value;
			var b = cv.Datos;
			if (b == null) continue;

			// El Sol ya lo dibuja ProceduralSkyMaterial; solo lo mantenemos disponible para consulta en binoculares
			if (b.Id == "sun")
			{
				cv.Pivote.Visible = false;
				cv.PosWorld = cam.GlobalPosition + cv.DirWorld * distPlanetas;
				continue;
			}

			bool sobreHoriz = b.Alt >= (b.Id == "moon" ? -1.0f : 0.8f);
			if (!sobreHoriz)
			{
				cv.Pivote.Visible = false;
				continue;
			}

			// Urano y Neptuno (mag > 5.0) solo se ven de noche con binoculares; planetas brillantes visibles desde crepúsculo
			bool visibleAhora = b.Id == "moon"
				|| (b.Mag <= -2.0f && osc >= 0.10f)
				|| (b.Mag <= 2.0f && osc >= 0.24f)
				|| (enBinoc && osc >= 0.32f);

			cv.Pivote.Visible = visibleAhora;
			if (!visibleAhora) continue;

			cv.Pivote.Position = cv.DirWorld * distPlanetas;
			cv.PosWorld = cam.GlobalPosition + cv.DirWorld * distPlanetas;

			if (b.Id == "moon" && cv.DiscoDetalle != null)
			{
				// Diámetro angular real de la Luna (~0.52°), ligeramente realzado a simple vista para lectura natural (~1.6°)
				float tamLuna = distPlanetas * (enBinoc ? 0.022f : 0.032f);
				cv.DiscoDetalle.Scale = Vector3.One * tamLuna;
				cv.MatLuna?.SetShaderParameter("sky_vis", osc);
				continue;
			}

			float angCamDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(camFwd.Dot(cv.DirWorld), -1.0f, 1.0f)));
			bool zoomPlaneta = enBinoc && angCamDeg <= 14.0f && cv.DiscoDetalle != null;

			if (zoomPlaneta)
			{
				if (cv.Punto != null) cv.Punto.Visible = false;
				cv.DiscoDetalle.Visible = true;
				float escDisco = distPlanetas * (b.Id == "jupiter" ? 0.011f : (b.Id == "saturn" ? 0.0095f : (b.Id == "venus" || b.Id == "mars" ? 0.0075f : 0.0055f)));
				cv.DiscoDetalle.Scale = Vector3.One * escDisco;

				if (b.Id == "saturn" && cv.AnilloSaturno != null)
				{
					cv.AnilloSaturno.Visible = true;
					cv.AnilloSaturno.Scale = new Vector3(escDisco * 1.15f, escDisco * 0.09f, escDisco * 1.15f);
					// Orientar anillos mirando hacia Maracay con la inclinación real de Saturno (earth_tilt)
					Vector3 upSafe = Mathf.Abs(cv.DirWorld.Y) > 0.96f ? Vector3.Forward : Vector3.Up;
					cv.Pivote.LookAt(cam.GlobalPosition, upSafe);
					cv.AnilloSaturno.Rotation = new Vector3(Mathf.DegToRad(90.0f - b.RingTiltDeg), 0.0f, Mathf.DegToRad(18.0f));
				}
				else if (b.Id == "jupiter" && cv.LunasGalileanas != null && b.Moons != null)
				{
					Vector3 upSafe = Mathf.Abs(cv.DirWorld.Y) > 0.96f ? Vector3.Forward : Vector3.Up;
					cv.Pivote.LookAt(cam.GlobalPosition, upSafe);
					for (int m = 0; m < Math.Min(4, b.Moons.Count); m++)
					{
						var lm = cv.LunasGalileanas[m];
						var md = b.Moons[m];
						lm.Visible = true;
						lm.Position = new Vector3(md.X * escDisco * 0.55f, md.Y * escDisco * 0.55f, 0.0f);
						lm.Scale = Vector3.One * (escDisco * 0.9f);
					}
				}
			}
			else
			{
				if (cv.DiscoDetalle != null) cv.DiscoDetalle.Visible = false;
				if (cv.AnilloSaturno != null) cv.AnilloSaturno.Visible = false;
				if (cv.LunasGalileanas != null)
				{
					foreach (var lm in cv.LunasGalileanas) lm.Visible = false;
				}
				if (cv.Punto != null)
				{
					cv.Punto.Visible = true;
					float magF = Mathf.Clamp((3.0f - b.Mag) / 7.5f, 0.25f, 1.0f);
					float escPt = (distPlanetas / 100.0f) * Mathf.Lerp(0.45f, 1.35f, magF);
					cv.Punto.Scale = Vector3.One * escPt;
				}
			}
		}

		// Actualizar PosWorld de los DSOs para puntería en Binoculares
		foreach (var dv in _dsos)
		{
			dv.PosWorld = cam.GlobalPosition + dv.DirWorld * (distDomo * 0.96f);
		}
	}

	/// <summary>
	/// Busca el objeto celeste real (planeta, Luna, Sol, estrella brillante nombrada o nebulosa/galaxia Messier)
	/// más cercano al eje óptico de los Binoculares dentro de un cono de maxAngDeg grados.
	/// </summary>
	public ObjetoCelesteInfo BuscarObjetoEnMira(Vector3 camFwd, float maxAngDeg = 4.5f)
	{
		if (_esHeadless) return null;
		var cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam)) return null;

		ObjetoCelesteInfo mejor = null;
		float mejorAng = maxAngDeg;

		// 1. Prioridad a Planetas, Luna y Sol
		foreach (var kv in _cuerpos)
		{
			var cv = kv.Value;
			var b = cv.Datos;
			if (b == null || b.Alt < 0.5f) continue;
			float ang = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(camFwd.Dot(cv.DirWorld), -1.0f, 1.0f)));
			if (ang < mejorAng)
			{
				mejorAng = ang;
				string extra;
				if (b.Id == "moon") extra = $"{b.PhaseName} ({b.PhasePct:F0}%) · {b.DistKm:N0} km";
				else if (b.Id == "saturn") extra = $"Anillos {b.RingTiltDeg:F1}° · {b.DistAu:F2} UA";
				else if (b.Id == "jupiter") extra = $"4 Lunas Galileanas · {b.DistAu:F2} UA";
				else if (b.Id == "sun") extra = $"{b.DistAu:F3} UA";
				else extra = $"{b.DistAu:F2} UA · Fase {b.PhasePct:F0}%";

				Color colUi = (b.Col != null && b.Col.Length >= 3) ? new Color(b.Col[0], b.Col[1], b.Col[2]) : Colors.White;
				mejor = new ObjetoCelesteInfo
				{
					Id = b.Id,
					Nombre = b.Name,
					Tipo = b.Id == "moon" ? "Luna" : (b.Id == "sun" ? "Sol" : "Planeta"),
					Constelacion = b.Con,
					AzimutDeg = b.Az,
					ElevacionDeg = b.Alt,
					Magnitud = b.Mag,
					DetalleExtra = extra,
					DireccionWorld = cv.DirWorld,
					PosicionWorld = cv.PosWorld,
					ColorUi = colUi
				};
			}
		}

		// 2. Objetos de Cielo Profundo (Messier / NGC)
		float osc = _mundo?.Clima?.FactorOscuridad ?? 0.85f;
		if (osc >= 0.35f)
		{
			foreach (var dv in _dsos)
			{
				if (dv.AltDeg < 2.0f) continue;
				float ang = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(camFwd.Dot(dv.DirWorld), -1.0f, 1.0f)));
				if (ang < mejorAng)
				{
					mejorAng = ang;
					mejor = new ObjetoCelesteInfo
					{
						Id = dv.Datos.Id,
						Nombre = dv.Datos.Name,
						Tipo = dv.Datos.Kind,
						Constelacion = dv.Datos.Con,
						AzimutDeg = dv.AzDeg,
						ElevacionDeg = dv.AltDeg,
						Magnitud = dv.Datos.Mag,
						DetalleExtra = dv.Datos.Dist,
						DireccionWorld = dv.DirWorld,
						PosicionWorld = dv.PosWorld,
						ColorUi = new Color(0.92f, 0.68f, 1.0f)
					};
				}
			}

			// 3. Estrellas brillantes nombradas del catálogo Hipparcos
			float distDomo = Mathf.Clamp(cam.Far * 0.90f, 132.0f, 980.0f);
			foreach (var (s, dir, az, alt) in _estrellasNombradasVisibles)
			{
				float ang = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(camFwd.Dot(dir), -1.0f, 1.0f)));
				if (ang < mejorAng * 0.78f)
				{
					mejorAng = ang;
					mejor = new ObjetoCelesteInfo
					{
						Id = s.Name,
						Nombre = s.Name,
						Tipo = "Estrella",
						Constelacion = s.Con,
						AzimutDeg = az,
						ElevacionDeg = alt,
						Magnitud = s.Mag,
						DetalleExtra = $"Índice B-V {s.Bv:F2} · Hipparcos",
						DireccionWorld = dir,
						PosicionWorld = cam.GlobalPosition + dir * distDomo,
						ColorUi = ColorDesdeIndiceBV(s.Bv)
					};
				}
			}
		}

		return mejor;
	}
}

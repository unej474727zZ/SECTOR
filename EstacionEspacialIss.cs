using Godot;
using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

/// <summary>
/// Rastreador en vivo de la Estación Espacial Internacional (ISS — NORAD 25544) sobre Maracay:
/// - Consulta la órbita real en tiempo real (https://api.wheretheiss.at/v1/satellites/25544) cada 12s en segundo plano.
/// - Calcula Azimut, Elevación y Distancia Slant exactos desde La Coromoto, Maracay (10.2615° N, -67.6180° E).
/// - "Truco de la Cochera Espacial" (0 FPS cuando no se observa):
///     * Bajo el horizonte (Elev < 1.5°): nada visible ni instanciado (0 draw calls, 0 CPU/GPU).
///     * Sobre Maracay a simple vista: solo 1 estrella brillante blanco-dorada cruzando el cielo.
///     * Con Binoculares apuntando hacia la ISS: materializa el clon 3D oficial de la NASA (iss_hq_nasa.glb / iss_clon_nasa.glb)
///       proyectado a 780m en la dirección exacta real con paneles solares dorados iluminados por el sol.
/// - Incluye simulación de paso en vivo (F9 / botón en Binoculares) de 95s (SO -> NE, Elev máx 68°) para pruebas inmediatas.
/// </summary>
public partial class EstacionEspacialIss : Node3D
{
	private const double LatMaracayDeg = 10.2615;
	private const double LonMaracayDeg = -67.6180;
	private const double RadioTierraKm = 6371.0;

	public const string RutaIssHq = "res://assets/models/space/iss_hq_nasa.glb";
	public const string RutaIssClon = "res://assets/models/space/iss_clon_nasa.glb";

	public double LatitudActual { get; private set; } = 10.26;
	public double LongitudActual { get; private set; } = -67.62;
	public double AltitudKm { get; private set; } = 418.2;
	public double VelocidadKmh { get; private set; } = 27595.0;
	public float AzimutDeg { get; private set; } = 225.0f;
	public float ElevacionDeg { get; private set; } = -45.0f;
	public float DistanciaSlantKm { get; private set; } = 4200.0f;
	public bool VisibleSobreHorizonte => ElevacionDeg >= 1.5f;
	public bool ModeloMaterializado { get; private set; } = false;
	public bool ModoSimulacion { get; private set; } = false;
	public float TiempoSimRestante { get; private set; } = 0.0f;
	public bool DatosRealesRecibidos { get; private set; } = false;
	public Vector3 DireccionCieloWorld { get; private set; } = Vector3.Up;
	public Vector3 PosicionProyectadaActual { get; private set; } = Vector3.Zero;

	private static readonly System.Net.Http.HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esHeadless;

	// Datos orbitales reales recibidos del API + velocidad de derivación para interpolación suave
	private readonly object _lockDatos = new();
	private double _apiLat, _apiLon, _apiAlt = 418.2, _apiVel = 27595.0;
	private double _prevApiLat, _prevApiLon;
	private double _apiLatVelDegS = 0.0, _apiLonVelDegS = 0.065;
	private double _apiStampSec = 0.0;
	private bool _tieneDosMuestras = false;
	private bool _peticionEnCurso = false;
	private double _acumPoll = 10.5;

	// Simulación de paso real sobre Maracay (SO -> NE, 95s)
	private float _simProgreso = 0.0f;
	private const float DuracionSimSeg = 95.0f;
	private bool _alertaPasoMostrada = false;

	// Capa 1 (simple vista): 1 solo quad brillante blanco-dorado (0.00 ms GPU)
	private MeshInstance3D _estrellaSprite;
	// Capa 2 (binoculares): clon 3D oficial de la NASA instanciado de forma perezosa solo al enfocar
	private Node3D _pivoteModeloIss;
	private Node3D _modeloNasaInstancia;
	private bool _intentoCargarModelo = false;
	private float _rotOrbital = 0.0f;

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		Name = "EstacionEspacialIss";
		_esHeadless = DisplayServer.GetName() == "headless";
		if (_esHeadless) return;

		CrearEstrellaSimpleVista();
		_pivoteModeloIss = new Node3D { Name = "PivoteIssNasa3D", Visible = false };
		AddChild(_pivoteModeloIss);

		// Primera consulta real inmediata en segundo plano
		_ = ConsultarApiIssAsync();
	}

	private void CrearEstrellaSimpleVista()
	{
		var matEstrella = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.96f, 0.80f, 1.0f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.94f, 0.72f),
			EmissionEnergyMultiplier = 5.5f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			DisableFog = true,
			NoDepthTest = false
		};
		_estrellaSprite = new MeshInstance3D
		{
			Name = "EstrellaIssCielo",
			Mesh = new SphereMesh { Radius = 4.2f, Height = 8.4f, RadialSegments = 8, Rings = 6 },
			MaterialOverride = matEstrella,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_estrellaSprite);
	}

	private void AsegurarModeloNasaCargado()
	{
		if (_intentoCargarModelo) return;
		_intentoCargarModelo = true;

		bool esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		string rutaPreferida = esMovil ? RutaIssClon : RutaIssHq;
		string rutaFallback = esMovil ? RutaIssHq : RutaIssClon;
		string ruta = ResourceLoader.Exists(rutaPreferida)
			? rutaPreferida
			: (ResourceLoader.Exists(rutaFallback) ? rutaFallback : "");
		if (string.IsNullOrEmpty(ruta)) return;

		var ps = ResourceLoader.Load<PackedScene>(ruta);
		if (ps == null) return;

		_modeloNasaInstancia = ps.Instantiate<Node3D>();
		_modeloNasaInstancia.Name = "IssNasaClon3D";
		// Escala visible y fiel a 780m al observarla con binoculares 15x-45x (envergadura real ~109m; bbox del GLB ~45u)
		_modeloNasaInstancia.Scale = Vector3.One * 1.15f;
		AplicarIluminacionSolarIss(_modeloNasaInstancia);
		_pivoteModeloIss.AddChild(_modeloNasaInstancia);
		TelemetriaLive.Info("ISS", $"Modelo 3D oficial NASA cargado bajo demanda ({ruta})");
	}

	private static void AplicarIluminacionSolarIss(Node nodo)
	{
		if (nodo is MeshInstance3D mi)
		{
			mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			// La ISS en órbita a 418 km recibe luz solar directa intensa incluso cuando Maracay está de noche!
			int sc = mi.Mesh != null ? mi.Mesh.GetSurfaceCount() : 0;
			for (int i = 0; i < sc; i++)
			{
				var matOrig = mi.GetActiveMaterial(i);
				if (matOrig is StandardMaterial3D sm)
				{
					var dup = (StandardMaterial3D)sm.Duplicate();
					dup.EmissionEnabled = true;
					dup.Emission = new Color(
						Mathf.Clamp(dup.AlbedoColor.R * 0.72f + 0.14f, 0.12f, 1.0f),
						Mathf.Clamp(dup.AlbedoColor.G * 0.68f + 0.12f, 0.10f, 0.96f),
						Mathf.Clamp(dup.AlbedoColor.B * 0.58f + 0.08f, 0.08f, 0.88f)
					);
					dup.EmissionEnergyMultiplier = 1.15f;
					dup.DisableFog = true;
					mi.SetSurfaceOverrideMaterial(i, dup);
				}
			}
		}
		foreach (Node h in nodo.GetChildren()) AplicarIluminacionSolarIss(h);
	}

	public void ActivarPasoSimulado()
	{
		ModoSimulacion = true;
		_simProgreso = 0.0f;
		TiempoSimRestante = DuracionSimSeg;
		_alertaPasoMostrada = false;
		_mundo?.Combate?.MostrarAlerta("🛰️ PASO SIMULADO DE LA ISS SOBRE MARACAY (SO → NE · 95s) — Abre Binoculares [F8]", 4.2f);
	}

	public void DesactivarPasoSimulado()
	{
		ModoSimulacion = false;
		TiempoSimRestante = 0.0f;
	}

	private async Task ConsultarApiIssAsync()
	{
		if (_peticionEnCurso) return;
		_peticionEnCurso = true;
		try
		{
			using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.wheretheiss.at/v1/satellites/25544");
			req.Headers.UserAgent.ParseAdd("Sector5Maracay/2.0");
			using var resp = await _http.SendAsync(req);
			if (resp.IsSuccessStatusCode)
			{
				string json = await resp.Content.ReadAsStringAsync();
				using var doc = JsonDocument.Parse(json);
				var root = doc.RootElement;
				double lat = root.GetProperty("latitude").GetDouble();
				double lon = root.GetProperty("longitude").GetDouble();
				double alt = root.GetProperty("altitude").GetDouble();
				double vel = root.GetProperty("velocity").GetDouble();
				double nowS = Time.GetTicksMsec() / 1000.0;

				lock (_lockDatos)
				{
					if (DatosRealesRecibidos && (nowS - _apiStampSec) > 2.0)
					{
						double dtApi = nowS - _apiStampSec;
						double dLon = lon - _apiLon;
						if (dLon > 180.0) dLon -= 360.0;
						if (dLon < -180.0) dLon += 360.0;
						_apiLatVelDegS = Math.Clamp((lat - _apiLat) / dtApi, -0.15, 0.15);
						_apiLonVelDegS = Math.Clamp(dLon / dtApi, -0.25, 0.25);
						_tieneDosMuestras = true;
					}
					_prevApiLat = _apiLat;
					_prevApiLon = _apiLon;
					_apiLat = lat;
					_apiLon = lon;
					_apiAlt = alt;
					_apiVel = vel;
					_apiStampSec = nowS;
					DatosRealesRecibidos = true;
				}
			}
		}
		catch
		{
			// Sin internet o API lenta: mantiene última órbita propagada silenciosamente
		}
		finally
		{
			_peticionEnCurso = false;
		}
	}

	public override void _Process(double delta)
	{
		if (_esHeadless) return;
		float dt = (float)delta;

		if (!ModoSimulacion)
		{
			_acumPoll += delta;
			if (_acumPoll >= 12.0)
			{
				_acumPoll = 0.0;
				_ = ConsultarApiIssAsync();
			}
		}

		if (ModoSimulacion)
		{
			_simProgreso += dt / DuracionSimSeg;
			TiempoSimRestante = Mathf.Max(0.0f, (1.0f - _simProgreso) * DuracionSimSeg);
			if (_simProgreso >= 1.0f)
			{
				ModoSimulacion = false;
				TiempoSimRestante = 0.0f;
			}
			else
			{
				// Trayectoria orbital realista inclinación 51.6° cruzando de SO -> NE directamente sobre La Coromoto, Maracay
				double t = _simProgreso;
				LatitudActual = LatMaracayDeg + (-7.5 + 15.0 * t);
				LongitudActual = LonMaracayDeg + (-8.2 + 16.4 * t);
				AltitudKm = 418.4;
				VelocidadKmh = 27598.0;
			}
		}
		else if (DatosRealesRecibidos)
		{
			double nowS = Time.GetTicksMsec() / 1000.0;
			lock (_lockDatos)
			{
				double elapsed = Math.Clamp(nowS - _apiStampSec, 0.0, 25.0);
				LatitudActual = Math.Clamp(_apiLat + (_tieneDosMuestras ? _apiLatVelDegS : 0.0) * elapsed, -52.0, 52.0);
				LongitudActual = _apiLon + _apiLonVelDegS * elapsed;
				if (LongitudActual > 180.0) LongitudActual -= 360.0;
				if (LongitudActual < -180.0) LongitudActual += 360.0;
				AltitudKm = _apiAlt;
				VelocidadKmh = _apiVel;
			}
		}
		else
		{
			OcultarTodo();
			return;
		}

		CalcularAzimutElevacion();

		if (!VisibleSobreHorizonte)
		{
			_alertaPasoMostrada = false;
			OcultarTodo();
			return;
		}

		// Avisar una vez cuando la ISS entra sobre el horizonte de Maracay
		if (!_alertaPasoMostrada && ElevacionDeg >= 6.0f && !ModoSimulacion)
		{
			_alertaPasoMostrada = true;
			_mundo?.Combate?.MostrarAlerta($"🛰️ ¡ISS EN VIVO PASANDO SOBRE MARACAY! (Elev {ElevacionDeg:F0}° · Az {AzimutDeg:F0}°) — [F8] Binoculares", 5.0f);
		}

		var cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam))
		{
			OcultarTodo();
			return;
		}

		// Dirección 3D en coordenadas de Maracay (-Z = Norte, +X = Este, +Y = Arriba)
		float azRad = Mathf.DegToRad(AzimutDeg);
		float elRad = Mathf.DegToRad(ElevacionDeg);
		float cosEl = Mathf.Cos(elRad);
		DireccionCieloWorld = new Vector3(
			Mathf.Sin(azRad) * cosEl,
			Mathf.Sin(elRad),
			-Mathf.Cos(azRad) * cosEl
		).Normalized();

		bool enBinoculares = _jugador != null && IsInstanceValid(_jugador) && _jugador.BinocularesActivos;
		Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
		float anguloMiraDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(camFwd.Dot(DireccionCieloWorld), -1.0f, 1.0f)));
		bool mirandoConBinoculares = enBinoculares && anguloMiraDeg <= 22.0f;

		if (mirandoConBinoculares)
		{
			// Materializar clon 3D oficial de la NASA SOLO al mirarla con binoculares!
			AsegurarModeloNasaCargado();
			if (_estrellaSprite != null) _estrellaSprite.Visible = false;
			if (_pivoteModeloIss != null && _modeloNasaInstancia != null)
			{
				// Distancia adaptada dinámicamente a cam.Far (funciona igual en Moto G15 165m, Intel HD 360m y Ultra 1600m)
				float distModelo = Mathf.Clamp(cam.Far * 0.78f, 115.0f, 780.0f);
				float factorEscala = distModelo / 780.0f;
				_pivoteModeloIss.Visible = true;
				PosicionProyectadaActual = cam.GlobalPosition + DireccionCieloWorld * distModelo;
				_pivoteModeloIss.GlobalPosition = PosicionProyectadaActual;
				_pivoteModeloIss.Scale = Vector3.One * factorEscala;
				_rotOrbital += dt * 0.045f;
				// Actitud orbital estable mostrando paneles solares dorados y módulos hacia Maracay
				_pivoteModeloIss.Rotation = new Vector3(
					Mathf.DegToRad(26.0f),
					azRad + Mathf.DegToRad(52.0f) + Mathf.Sin(_rotOrbital) * 0.08f,
					Mathf.DegToRad(-14.0f)
				);
				ModeloMaterializado = true;
			}
		}
		else
		{
			// A simple vista (sin binoculares): solo el punto luminoso blanco-dorado cruzando el cielo (0 FPS!)
			ModeloMaterializado = false;
			if (_pivoteModeloIss != null) _pivoteModeloIss.Visible = false;
			if (_estrellaSprite != null)
			{
				float distEstrella = Mathf.Clamp(cam.Far * 0.88f, 125.0f, 920.0f);
				float factorEstrella = distEstrella / 920.0f;
				_estrellaSprite.Visible = true;
				PosicionProyectadaActual = cam.GlobalPosition + DireccionCieloWorld * distEstrella;
				_estrellaSprite.GlobalPosition = PosicionProyectadaActual;
				_estrellaSprite.Scale = Vector3.One * factorEstrella;
			}
		}
	}

	private void OcultarTodo()
	{
		ModeloMaterializado = false;
		if (_estrellaSprite != null && _estrellaSprite.Visible) _estrellaSprite.Visible = false;
		if (_pivoteModeloIss != null && _pivoteModeloIss.Visible) _pivoteModeloIss.Visible = false;
	}

	private void CalcularAzimutElevacion()
	{
		// Conversión ECEF precisa observador Maracay -> satélite ISS (Lat, Lon, AltKm)
		double obsLat = LatMaracayDeg * Math.PI / 180.0;
		double obsLon = LonMaracayDeg * Math.PI / 180.0;
		double satLat = LatitudActual * Math.PI / 180.0;
		double satLon = LongitudActual * Math.PI / 180.0;

		double rObs = RadioTierraKm + 0.45;
		double rSat = RadioTierraKm + AltitudKm;

		double ox = rObs * Math.Cos(obsLat) * Math.Cos(obsLon);
		double oy = rObs * Math.Cos(obsLat) * Math.Sin(obsLon);
		double oz = rObs * Math.Sin(obsLat);

		double sx = rSat * Math.Cos(satLat) * Math.Cos(satLon);
		double sy = rSat * Math.Cos(satLat) * Math.Sin(satLon);
		double sz = rSat * Math.Sin(satLat);

		double dx = sx - ox;
		double dy = sy - oy;
		double dz = sz - oz;

		// Proyección al marco local ENU (Este, Norte, Arriba) en Maracay
		double sinLat = Math.Sin(obsLat), cosLat = Math.Cos(obsLat);
		double sinLon = Math.Sin(obsLon), cosLon = Math.Cos(obsLon);

		double east = -sinLon * dx + cosLon * dy;
		double north = -sinLat * cosLon * dx - sinLat * sinLon * dy + cosLat * dz;
		double up = cosLat * cosLon * dx + cosLat * sinLon * dy + sinLat * dz;

		double slant = Math.Sqrt(east * east + north * north + up * up);
		double horiz = Math.Sqrt(east * east + north * north);
		double elev = Math.Atan2(up, horiz) * 180.0 / Math.PI;
		double az = Math.Atan2(east, north) * 180.0 / Math.PI;
		if (az < 0.0) az += 360.0;

		DistanciaSlantKm = (float)slant;
		ElevacionDeg = (float)elev;
		AzimutDeg = (float)az;
	}
}

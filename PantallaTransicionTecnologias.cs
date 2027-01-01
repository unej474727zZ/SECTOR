using Godot;
using System;

/// <summary>
/// Pantalla de transición 100% pantalla completa (sin barras de progreso, sin porcentajes ni pie de carga)
/// con las 48 tecnologías reales usadas para construir Maracay Destructible animadas en mosaico 8x6
/// mientras Godot carga res://mundo.tscn en segundo plano (LoadThreadedRequest).
/// </summary>
public partial class PantallaTransicionTecnologias : CanvasLayer
{
	private readonly struct TechTile
	{
		public readonly string Id;
		public readonly string Nombre;
		public readonly string Subtitulo;
		public readonly Color Acento;
		public readonly Color Fondo;

		public TechTile(string id, string nombre, string subtitulo, Color acento, Color fondo)
		{
			Id = id;
			Nombre = nombre;
			Subtitulo = subtitulo;
			Acento = acento;
			Fondo = fondo;
		}
	}

	private static readonly TechTile[] Tecnologias =
	{
		// Orden alfabético estricto (A → Z por Nombre) — 8 columnas x 6 filas = 48 tecnologías reales del proyecto
		new("graph_routes",  "16 RUTAS GRAFO",     "DYNAMIC AI",      new Color(1.00f, 0.78f, 0.22f), new Color(0.165f, 0.115f, 0.035f)),
		new("imu_9dof",      "9-DOF IMU · GPS",    "TRUE NORTH AR",   new Color(0.28f, 0.86f, 1.00f), new Color(0.045f, 0.120f, 0.175f)),
		new("camera2_ar",    "ANDROID CAMERA2",    "LIVE AR FEED",    new Color(0.16f, 0.94f, 0.82f), new Color(0.035f, 0.145f, 0.130f)),
		new("android",       "ANDROID NDK",        "ARM64 APK",       new Color(0.24f, 0.86f, 0.52f), new Color(0.045f, 0.140f, 0.080f)),
		new("antigravity",   "ANTIGRAVITY",        "AGENTIC IDE",     new Color(0.30f, 0.88f, 1.00f), new Color(0.045f, 0.125f, 0.180f)),
		new("ar_crowdmap",   "AR CROWD-MAP",       "OFFLINE → VPS",   new Color(0.22f, 0.92f, 0.56f), new Color(0.040f, 0.145f, 0.085f)),
		new("csharp",        "C# / .NET 9",        "RUNTIME",         new Color(0.61f, 0.31f, 0.85f), new Color(0.110f, 0.055f, 0.165f)),
		new("d3d12_angle",   "D3D12 / ANGLE",      "DUAL BACKEND",    new Color(0.24f, 0.68f, 0.98f), new Color(0.045f, 0.105f, 0.175f)),
		new("deno",          "DENO",               "JS RUNTIME",      new Color(0.84f, 0.92f, 1.00f), new Color(0.080f, 0.095f, 0.130f)),
		new("dsp_audio",     "DSP AUDIO 3D",       "SPATIAL · SFX",   new Color(0.96f, 0.64f, 0.92f), new Color(0.145f, 0.075f, 0.145f)),
		new("elevenlabs",    "ELEVENLABS v3",      "VOICES · SFX",    new Color(0.98f, 0.46f, 0.24f), new Color(0.170f, 0.070f, 0.040f)),
		new("enet",          "ENET UDP",           "MULTIPLAYER",     new Color(1.00f, 0.72f, 0.16f), new Color(0.155f, 0.105f, 0.040f)),
		new("ffmpeg",        "FFMPEG",             "AUDIO · VIDEO",   new Color(0.16f, 0.75f, 0.42f), new Color(0.040f, 0.125f, 0.070f)),
		new("gemini_carbon", "GEMINI 4 CARBON",    "CORE MODEL",      new Color(0.68f, 0.76f, 0.92f), new Color(0.080f, 0.095f, 0.145f)),
		new("gemini_hydro",  "GEMINI 4 HIDRÓGENO", "ATOMIC CORE",     new Color(0.22f, 0.96f, 0.92f), new Color(0.040f, 0.145f, 0.155f)),
		new("gemini_neon",   "GEMINI 4 NEON",      "NEON ENGINE",     new Color(1.00f, 0.24f, 0.78f), new Color(0.175f, 0.045f, 0.135f)),
		new("github",        "GITHUB",             "SOURCE · CI",     new Color(0.75f, 0.78f, 0.88f), new Color(0.085f, 0.095f, 0.135f)),
		new("shaders",       "GLSL SHADERS",       "SNOW · WATER · SKY",new Color(0.16f, 0.88f, 0.65f), new Color(0.040f, 0.140f, 0.110f)),
		new("gltf",          "GLTF 2.0 / GLB",     "3D AVATARS",      new Color(0.55f, 0.78f, 0.25f), new Color(0.090f, 0.135f, 0.045f)),
		new("godot",         "GODOT 4.7",          "3D ENGINE",       new Color(0.28f, 0.55f, 0.75f), new Color(0.055f, 0.095f, 0.145f)),
		new("google_25d",    "GOOGLE 2.5D",        "HEIGHTS 0.5M",    new Color(0.34f, 0.90f, 0.62f), new Color(0.045f, 0.140f, 0.095f)),
		new("google_ob",     "GOOGLE OB v3",       "BUILDINGS 2D",    new Color(0.32f, 0.74f, 1.00f), new Color(0.050f, 0.105f, 0.170f)),
		new("hipparcos",     "HIPPARCOS BSC5",     "1,198 REAL STARS",new Color(0.66f, 0.86f, 1.00f), new Color(0.055f, 0.105f, 0.180f)),
		new("humanoid_ik",   "HUMANOID IK",        "2H · SPINE PITCH",new Color(0.40f, 0.94f, 0.78f), new Color(0.045f, 0.145f, 0.125f)),
		new("jolt",          "JOLT PHYSICS",       "MASS · IMPACT",   new Color(0.96f, 0.52f, 0.14f), new Color(0.165f, 0.085f, 0.035f)),
		new("kenney",        "KENNEY CC0",         "CITY · GRILL",    new Color(0.98f, 0.78f, 0.20f), new Color(0.155f, 0.120f, 0.040f)),
		new("vps",           "LINUX VPS",          "DEDICATED",       new Color(0.95f, 0.63f, 0.15f), new Color(0.155f, 0.095f, 0.040f)),
		new("messier",       "MESSIER / NGC",      "DEEP SKY · DSO",  new Color(0.92f, 0.48f, 0.96f), new Color(0.155f, 0.055f, 0.165f)),
		new("mixamo",        "MIXAMO FBX",         "KUNG FU · ANIMS", new Color(1.00f, 0.36f, 0.24f), new Color(0.170f, 0.055f, 0.045f)),
		new("nasa_3d",       "NASA 3D ISS",        "SPACE STATION",   new Color(1.00f, 0.80f, 0.24f), new Color(0.150f, 0.110f, 0.040f)),
		new("nginx",         "NGINX",              "OTA · RELAY",     new Color(0.00f, 0.78f, 0.45f), new Color(0.035f, 0.130f, 0.085f)),
		new("meteo",         "OPEN-METEO",         "24H WEATHER",     new Color(0.25f, 0.78f, 0.96f), new Color(0.045f, 0.115f, 0.165f)),
		new("gles",          "OPENGLES 3",         "MOBILE GPU",      new Color(0.22f, 0.78f, 0.96f), new Color(0.045f, 0.125f, 0.165f)),
		new("osm",           "OPENSTREETMAP",      "REAL MARACAY",    new Color(0.49f, 0.81f, 0.38f), new Color(0.070f, 0.130f, 0.060f)),
		new("audio",         "OPUS / ADPCM",       "LIVE VOICE",      new Color(0.92f, 0.30f, 0.67f), new Color(0.155f, 0.055f, 0.120f)),
		new("orchestrator",  "ORCHESTRATOR",       "MULTI-AGENT",     new Color(1.00f, 0.78f, 0.24f), new Color(0.160f, 0.110f, 0.040f)),
		new("overture",      "OVERTURE MAPS",      "PARQUET · ROADS", new Color(0.64f, 0.48f, 1.00f), new Color(0.105f, 0.065f, 0.175f)),
		new("pip_scope",     "PIP FISHEYE",        "SCOPE · C4 CCTV", new Color(0.18f, 0.96f, 0.84f), new Color(0.035f, 0.145f, 0.135f)),
		new("pyephem",       "PYEPHEM VSOP87",     "PLANETS · MOON",  new Color(0.98f, 0.70f, 0.34f), new Color(0.165f, 0.095f, 0.045f)),
		new("python",        "PYTHON 3",           "BUILD · MAP",     new Color(0.24f, 0.56f, 0.84f), new Color(0.055f, 0.095f, 0.150f)),
		new("quaternius",    "QUATERNIUS",         "3D VEHICLES",     new Color(0.32f, 0.67f, 1.00f), new Color(0.055f, 0.105f, 0.170f)),
		new("sdfgi",         "SDFGI / HDR",        "FORWARD+ GI",     new Color(1.00f, 0.74f, 0.24f), new Color(0.165f, 0.105f, 0.035f)),
		new("shapely",       "SHAPELY",            "POLYGONS 2D",     new Color(0.95f, 0.48f, 0.20f), new Color(0.160f, 0.080f, 0.045f)),
		new("terrarium",     "TERRARIUM DEM",      "AWS ELEV Z15",    new Color(0.96f, 0.60f, 0.24f), new Color(0.160f, 0.090f, 0.040f)),
		new("vr_box_ar",     "VR PASSTHROUGH",     "STEREO MIXED",    new Color(0.74f, 0.36f, 1.00f), new Color(0.120f, 0.050f, 0.180f)),
		new("vulkan",        "VULKAN",             "DESKTOP GPU",     new Color(0.88f, 0.20f, 0.25f), new Color(0.165f, 0.045f, 0.065f)),
		new("iss_api",       "WHERETHEISS API",    "LIVE ISS ORBIT",  new Color(0.28f, 0.90f, 1.00f), new Color(0.040f, 0.125f, 0.175f)),
		new("ytdlp",         "YT-DLP",             "LIVE TV STREAM",  new Color(1.00f, 0.22f, 0.30f), new Color(0.170f, 0.040f, 0.060f)),
	};

	private string _escenaDestino = "res://mundo.tscn";
	private Control _lienzo;
	private float _tiempo = 0.0f;
	private bool _cargaIniciada = false;
	private bool _cambiandoEscena = false;
	private const float DuracionMinimaSeg = 0.55f;

	public void Iniciar(string escenaDestino)
	{
		_escenaDestino = string.IsNullOrWhiteSpace(escenaDestino) ? "res://mundo.tscn" : escenaDestino;
		Layer = 120;
		Name = "PantallaTransicionTecnologias";

		_lienzo = new Control
		{
			Name = "LienzoTecnologiasFull",
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_lienzo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_lienzo.Draw += DibujarMosaico;
		AddChild(_lienzo);

		// Parsear el JSON del mapa (4 MB) en segundo plano solo si NO vamos a un modo AR (todos usan AR Fast-Boot ligero!)
		if (SistemaMisiones.EsEntradaDirectaAr)
		{
			Mundo.DescartarPrecargaMapa();
		}
		else
		{
			try { Mundo.IniciarPrecargaMapa(); }
			catch (Exception ex) { GD.PushWarning($"[Transicion] Precarga de mapa falló: {ex.Message}"); }
		}

		var err = ResourceLoader.LoadThreadedRequest(_escenaDestino, "", true);
		_cargaIniciada = (err == Error.Ok);
		if (!_cargaIniciada)
		{
			GD.PushWarning($"[Transicion] LoadThreadedRequest devolvió {err}, usando cambio directo al completar animación.");
		}
	}

	public override void _Process(double delta)
	{
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
		_tiempo += dt;
		_lienzo?.QueueRedraw();

		if (_cambiandoEscena || _tiempo < DuracionMinimaSeg) return;

		if (!_cargaIniciada)
		{
			_cambiandoEscena = true;
			GetTree().ChangeSceneToFile(_escenaDestino);
			return;
		}

		var status = ResourceLoader.LoadThreadedGetStatus(_escenaDestino);
		if (status == ResourceLoader.ThreadLoadStatus.Loaded)
		{
			_cambiandoEscena = true;
			var res = ResourceLoader.LoadThreadedGet(_escenaDestino);
			if (res is PackedScene packed)
			{
				GetTree().ChangeSceneToPacked(packed);
			}
			else
			{
				GetTree().ChangeSceneToFile(_escenaDestino);
			}
		}
		else if (status == ResourceLoader.ThreadLoadStatus.Failed || status == ResourceLoader.ThreadLoadStatus.InvalidResource)
		{
			_cambiandoEscena = true;
			GetTree().ChangeSceneToFile(_escenaDestino);
		}
	}

	private void DibujarMosaico()
	{
		if (_lienzo == null) return;
		Vector2 vp = _lienzo.Size;
		if (vp.X < 32.0f || vp.Y < 32.0f) return;

		Font font = ThemeDB.FallbackFont;
		_lienzo.DrawRect(new Rect2(Vector2.Zero, vp), new Color(0.02f, 0.03f, 0.06f, 1.0f), true);

		const int cols = 8;
		const int rows = 6;
		float gap = Mathf.Clamp(Mathf.Min(vp.X, vp.Y) * 0.0038f, 2.0f, 5.0f);
		float tileW = (vp.X - gap * (cols + 1)) / cols;
		float tileH = (vp.Y - gap * (rows + 1)) / rows;
		float escalaTile = Mathf.Min(tileW / 192.0f, tileH / 128.0f);

		// Onda diagonal neón recorriendo toda la pantalla en bucle suave
		float phase = _tiempo * 2.4f;
		float beamPos = ((_tiempo * 0.58f) % 1.35f) - 0.175f;

		for (int idx = 0; idx < Tecnologias.Length; idx++)
		{
			int r = idx / cols;
			int c = idx % cols;
			var tech = Tecnologias[idx];

			float x0 = gap + c * (tileW + gap);
			float y0 = gap + r * (tileH + gap);
			Rect2 rect = new Rect2(x0, y0, tileW, tileH);

			// Pulso diagonal por celda (0..1)
			float wave = 0.5f + 0.5f * Mathf.Sin(phase - c * 0.62f - r * 0.55f);
			float hoverY = Mathf.Sin(phase * 1.15f + idx * 0.72f) * 3.8f * escalaTile;

			// Fondo con brillo dinámico
			Color bg = tech.Fondo.Lerp(tech.Acento * 0.34f, 0.14f + 0.24f * wave);
			bg.A = 1.0f;
			_lienzo.DrawRect(rect, bg, true);

			// Trama de brillo superior sutil
			_lienzo.DrawRect(new Rect2(x0, y0, tileW, tileH * 0.24f), new Color(tech.Acento.R, tech.Acento.G, tech.Acento.B, 0.06f + 0.08f * wave), true);

			// Borde neón + esquinas tácticas
			Color borderCol = new Color(tech.Acento.R, tech.Acento.G, tech.Acento.B, 0.38f + 0.56f * wave);
			_lienzo.DrawRect(rect, borderCol, false, Mathf.Max(1.2f, 2.0f * escalaTile));
			float brk = Mathf.Min(tileW, tileH) * 0.11f;
			Color brkCol = new Color(
				Mathf.Min(1.0f, tech.Acento.R * 1.25f),
				Mathf.Min(1.0f, tech.Acento.G * 1.25f),
				Mathf.Min(1.0f, tech.Acento.B * 1.25f),
				0.65f + 0.35f * wave);
			float lw = Mathf.Max(1.6f, 2.5f * escalaTile);
			_lienzo.DrawLine(new Vector2(x0, y0), new Vector2(x0 + brk, y0), brkCol, lw);
			_lienzo.DrawLine(new Vector2(x0, y0), new Vector2(x0, y0 + brk), brkCol, lw);
			_lienzo.DrawLine(new Vector2(x0 + tileW, y0 + tileH), new Vector2(x0 + tileW - brk, y0 + tileH), brkCol, lw);
			_lienzo.DrawLine(new Vector2(x0 + tileW, y0 + tileH), new Vector2(x0 + tileW, y0 + tileH - brk), brkCol, lw);

			// Centro del emblema animado
			Vector2 center = new Vector2(x0 + tileW * 0.5f, y0 + tileH * 0.41f + hoverY);
			float radius = Mathf.Min(tileW, tileH) * 0.255f;

			// Halo suave + arco orbital giratorio
			_lienzo.DrawCircle(center, radius * (1.28f + 0.14f * wave), new Color(tech.Acento.R, tech.Acento.G, tech.Acento.B, 0.11f + 0.10f * wave));
			float angBase = _tiempo * (1.15f + (idx % 3) * 0.32f) * ((idx % 2 == 0) ? 1.0f : -1.0f);
			_lienzo.DrawArc(center, radius * 1.18f, angBase, angBase + 1.85f, 20, new Color(tech.Acento.R, tech.Acento.G, tech.Acento.B, 0.58f + 0.36f * wave), Mathf.Max(1.4f, 2.2f * escalaTile));
			_lienzo.DrawArc(center, radius * 1.18f, angBase + Mathf.Pi, angBase + Mathf.Pi + 1.25f, 16, new Color(1.0f, 1.0f, 1.0f, 0.24f + 0.26f * wave), Mathf.Max(1.1f, 1.6f * escalaTile));

			// Emblema vectorial propio de cada tecnología
			DibujarEmblema(_lienzo, tech.Id, center, radius * (0.94f + 0.08f * wave), tech.Acento, _tiempo + idx * 0.45f, font);

			// Nombre y subtítulo de la tecnología dentro del tile (sin texto de carga global)
			if (font != null)
			{
				int fsTitle = Mathf.Clamp(Mathf.RoundToInt(14.5f * escalaTile), 10, 22);
				int fsSub = Mathf.Clamp(Mathf.RoundToInt(10.5f * escalaTile), 8, 15);

				Vector2 szT = font.GetStringSize(tech.Nombre, HorizontalAlignment.Left, -1, fsTitle);
				if (szT.X > tileW - 10.0f && fsTitle > 9)
				{
					fsTitle = Mathf.Max(9, Mathf.FloorToInt(fsTitle * ((tileW - 10.0f) / Mathf.Max(1.0f, szT.X))));
					szT = font.GetStringSize(tech.Nombre, HorizontalAlignment.Left, -1, fsTitle);
				}
				Vector2 pT = new Vector2(x0 + (tileW - szT.X) * 0.5f, y0 + tileH * 0.80f);
				_lienzo.DrawString(font, pT + new Vector2(1.0f, 1.0f), tech.Nombre, HorizontalAlignment.Left, -1, fsTitle, new Color(0, 0, 0, 0.65f));
				_lienzo.DrawString(font, pT, tech.Nombre, HorizontalAlignment.Left, -1, fsTitle, new Color(0.95f, 0.98f, 1.0f, 0.92f + 0.08f * wave));

				Vector2 szS = font.GetStringSize(tech.Subtitulo, HorizontalAlignment.Left, -1, fsSub);
				if (szS.X > tileW - 10.0f && fsSub > 7)
				{
					fsSub = Mathf.Max(7, Mathf.FloorToInt(fsSub * ((tileW - 10.0f) / Mathf.Max(1.0f, szS.X))));
					szS = font.GetStringSize(tech.Subtitulo, HorizontalAlignment.Left, -1, fsSub);
				}
				Vector2 pS = new Vector2(x0 + (tileW - szS.X) * 0.5f, y0 + tileH * 0.92f);
				_lienzo.DrawString(font, pS, tech.Subtitulo, HorizontalAlignment.Left, -1, fsSub, new Color(tech.Acento.R, tech.Acento.G, tech.Acento.B, 0.86f));
			}
		}

		// Haz diagonal de barrido suave cubriendo toda la pantalla
		float bx = beamPos * vp.X;
		float bw = vp.X * 0.14f;
		float slant = vp.Y * 0.22f;
		var beamPts = new Vector2[]
		{
			new(bx, 0.0f),
			new(bx + bw, 0.0f),
			new(bx + bw - slant, vp.Y),
			new(bx - slant, vp.Y)
		};
		_lienzo.DrawColoredPolygon(beamPts, new Color(0.38f, 0.90f, 1.0f, 0.065f));
	}

	private static void DibujarEmblema(Control c, string id, Vector2 p, float r, Color acc, float t, Font font)
	{
		Color bright = new Color(
			Mathf.Min(1.0f, acc.R * 1.25f + 0.18f),
			Mathf.Min(1.0f, acc.G * 1.25f + 0.18f),
			Mathf.Min(1.0f, acc.B * 1.25f + 0.18f),
			0.96f);
		Color dark = new Color(0.05f, 0.07f, 0.12f, 0.92f);
		float lw = Mathf.Max(1.6f, r * 0.095f);

		switch (id)
		{
			case "godot":
			{
				// Silueta robot Godot + corona superior y dos ojos
				c.DrawCircle(p, r * 0.78f, acc);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.62f, -r * 0.85f), new Vector2(r * 0.26f, r * 0.34f)), acc, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.13f, -r * 0.94f), new Vector2(r * 0.26f, r * 0.40f)), acc, true);
				c.DrawRect(new Rect2(p + new Vector2(r * 0.36f, -r * 0.85f), new Vector2(r * 0.26f, r * 0.34f)), acc, true);
				c.DrawCircle(p + new Vector2(-r * 0.28f, -r * 0.06f), r * 0.20f, Colors.White);
				c.DrawCircle(p + new Vector2(r * 0.28f, -r * 0.06f), r * 0.20f, Colors.White);
				c.DrawCircle(p + new Vector2(-r * 0.28f, -r * 0.06f), r * 0.10f, dark);
				c.DrawCircle(p + new Vector2(r * 0.28f, -r * 0.06f), r * 0.10f, dark);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.44f, r * 0.28f), new Vector2(r * 0.88f, r * 0.14f)), Colors.White, true);
				break;
			}
			case "csharp":
			{
				DibujarPoligonoRegular(c, p, r * 0.86f, 6, Mathf.Pi / 6.0f, acc, true, 0);
				DibujarPoligonoRegular(c, p, r * 0.72f, 6, Mathf.Pi / 6.0f, dark, true, 0);
				DibujarTextoCentrado(c, font, p, "C#", Mathf.Max(13, Mathf.RoundToInt(r * 0.95f)), bright);
				break;
			}
			case "vulkan":
			{
				var vPts = new Vector2[]
				{
					p + new Vector2(-r * 0.78f, -r * 0.56f),
					p + new Vector2(-r * 0.34f, -r * 0.56f),
					p + new Vector2(0.0f, r * 0.34f),
					p + new Vector2(r * 0.34f, -r * 0.56f),
					p + new Vector2(r * 0.78f, -r * 0.56f),
					p + new Vector2(0.0f, r * 0.84f)
				};
				c.DrawColoredPolygon(vPts, bright);
				c.DrawArc(p + new Vector2(0.0f, -r * 0.08f), r * 0.90f, 0.45f, Mathf.Pi - 0.45f, 18, acc, lw);
				break;
			}
			case "gles":
			{
				c.DrawArc(p, r * 0.78f, 0.0f, Mathf.Tau, 28, bright, lw);
				c.DrawArc(p, r * 0.46f, t, t + Mathf.Pi * 1.4f, 18, acc, lw);
				DibujarTextoCentrado(c, font, p, "GL3", Mathf.Max(11, Mathf.RoundToInt(r * 0.68f)), Colors.White);
				break;
			}
			case "shaders":
			{
				var tri = new Vector2[]
				{
					p + new Vector2(0.0f, -r * 0.85f),
					p + new Vector2(r * 0.82f, r * 0.68f),
					p + new Vector2(-r * 0.82f, r * 0.68f)
				};
				c.DrawColoredPolygon(tri, new Color(acc.R, acc.G, acc.B, 0.32f));
				c.DrawPolyline(new[] { tri[0], tri[1], tri[2], tri[0] }, bright, lw);
				c.DrawLine(p + new Vector2(-r * 0.92f, 0.0f), p + new Vector2(-r * 0.28f, 0.0f), Colors.White, lw);
				c.DrawLine(p + new Vector2(r * 0.25f, -r * 0.14f), p + new Vector2(r * 0.92f, -r * 0.36f), new Color(1.0f, 0.35f, 0.45f), lw);
				c.DrawLine(p + new Vector2(r * 0.28f, 0.04f), p + new Vector2(r * 0.94f, 0.04f), new Color(0.25f, 1.0f, 0.55f), lw);
				c.DrawLine(p + new Vector2(r * 0.25f, r * 0.22f), p + new Vector2(r * 0.92f, r * 0.42f), new Color(0.28f, 0.72f, 1.0f), lw);
				break;
			}
			case "android":
			{
				// Cabeza de bot Android + antenas
				var dome = new Vector2[17];
				for (int i = 0; i <= 16; i++)
				{
					float a = Mathf.Pi + (Mathf.Pi * i / 16.0f);
					dome[i] = p + new Vector2(Mathf.Cos(a) * r * 0.78f, r * 0.28f + Mathf.Sin(a) * r * 0.74f);
				}
				c.DrawColoredPolygon(dome, acc);
				c.DrawLine(p + new Vector2(-r * 0.36f, -r * 0.35f), p + new Vector2(-r * 0.60f, -r * 0.76f), bright, lw);
				c.DrawLine(p + new Vector2(r * 0.36f, -r * 0.35f), p + new Vector2(r * 0.60f, -r * 0.76f), bright, lw);
				c.DrawCircle(p + new Vector2(-r * 0.28f, -r * 0.08f), r * 0.10f, dark);
				c.DrawCircle(p + new Vector2(r * 0.28f, -r * 0.08f), r * 0.10f, dark);
				break;
			}
			case "enet":
			{
				Vector2[] nodes =
				{
					p + new Vector2(0, -r * 0.72f),
					p + new Vector2(r * 0.72f, r * 0.42f),
					p + new Vector2(-r * 0.72f, r * 0.42f)
				};
				for (int i = 0; i < 3; i++)
				{
					c.DrawLine(nodes[i], nodes[(i + 1) % 3], acc, lw);
					c.DrawLine(p, nodes[i], new Color(bright.R, bright.G, bright.B, 0.55f), lw * 0.8f);
				}
				foreach (var n in nodes) c.DrawCircle(n, r * 0.19f, bright);
				c.DrawCircle(p, r * 0.22f, Colors.White);
				break;
			}
			case "python":
			{
				Color pyBlue = new Color(0.22f, 0.54f, 0.84f);
				Color pyGold = new Color(1.00f, 0.82f, 0.24f);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.58f, -r * 0.62f), new Vector2(r * 0.90f, r * 0.52f)), pyBlue, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.32f, r * 0.10f), new Vector2(r * 0.90f, r * 0.52f)), pyGold, true);
				c.DrawCircle(p + new Vector2(-r * 0.32f, -r * 0.38f), r * 0.10f, dark);
				c.DrawCircle(p + new Vector2(r * 0.32f, r * 0.36f), r * 0.10f, dark);
				break;
			}
			case "osm":
			{
				// Pin de mapa + anillo
				c.DrawCircle(p + new Vector2(0, -r * 0.20f), r * 0.56f, acc);
				var tip = new Vector2[]
				{
					p + new Vector2(-r * 0.44f, 0.0f),
					p + new Vector2(r * 0.44f, 0.0f),
					p + new Vector2(0.0f, r * 0.88f)
				};
				c.DrawColoredPolygon(tip, acc);
				c.DrawCircle(p + new Vector2(0, -r * 0.20f), r * 0.24f, dark);
				break;
			}
			case "shapely":
			{
				var poly = new Vector2[]
				{
					p + new Vector2(-r * 0.72f, -r * 0.34f),
					p + new Vector2(r * 0.12f, -r * 0.76f),
					p + new Vector2(r * 0.76f, -r * 0.12f),
					p + new Vector2(r * 0.42f, r * 0.72f),
					p + new Vector2(-r * 0.58f, r * 0.52f)
				};
				c.DrawColoredPolygon(poly, new Color(acc.R, acc.G, acc.B, 0.30f));
				var closed = new Vector2[poly.Length + 1];
				Array.Copy(poly, closed, poly.Length);
				closed[poly.Length] = poly[0];
				c.DrawPolyline(closed, bright, lw);
				foreach (var pt in poly) c.DrawCircle(pt, r * 0.11f, Colors.White);
				break;
			}
			case "gltf":
			{
				// Cubo isométrico 3D
				Vector2 top = p + new Vector2(0, -r * 0.82f);
				Vector2 mid = p;
				Vector2 bot = p + new Vector2(0, r * 0.82f);
				Vector2 tl = p + new Vector2(-r * 0.72f, -r * 0.38f);
				Vector2 tr = p + new Vector2(r * 0.72f, -r * 0.38f);
				Vector2 bl = p + new Vector2(-r * 0.72f, r * 0.38f);
				Vector2 br = p + new Vector2(r * 0.72f, r * 0.38f);
				c.DrawColoredPolygon(new[] { top, tr, mid, tl }, bright);
				c.DrawColoredPolygon(new[] { tl, mid, bot, bl }, acc);
				c.DrawColoredPolygon(new[] { mid, tr, br, bot }, acc * 0.68f);
				break;
			}
			case "kenney":
			{
				// Bloques de arquitectura modular + estrella
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.72f, -r * 0.25f), new Vector2(r * 0.44f, r * 0.90f)), acc, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.22f, -r * 0.68f), new Vector2(r * 0.44f, r * 1.33f)), bright, true);
				c.DrawRect(new Rect2(p + new Vector2(r * 0.28f, -r * 0.05f), new Vector2(r * 0.44f, r * 0.70f)), acc * 0.82f, true);
				break;
			}
			case "quaternius":
			{
				// Diamante poligonal 3D
				var d = new Vector2[]
				{
					p + new Vector2(0, -r * 0.86f),
					p + new Vector2(r * 0.78f, 0),
					p + new Vector2(0, r * 0.86f),
					p + new Vector2(-r * 0.78f, 0)
				};
				c.DrawColoredPolygon(d, new Color(acc.R, acc.G, acc.B, 0.34f));
				c.DrawPolyline(new[] { d[0], d[1], d[2], d[3], d[0] }, bright, lw);
				c.DrawLine(d[0], d[2], acc, lw * 0.85f);
				c.DrawLine(d[3], d[1], acc, lw * 0.85f);
				break;
			}
			case "audio":
			{
				// Barras de ecualizador animadas
				int bars = 5;
				float bw = r * 0.20f;
				float step = r * 0.30f;
				for (int i = 0; i < bars; i++)
				{
					float h = r * (0.35f + 0.55f * (0.5f + 0.5f * Mathf.Sin(t * 4.5f + i * 1.1f)));
					float bx = p.X + (i - 2) * step - bw * 0.5f;
					c.DrawRect(new Rect2(bx, p.Y - h, bw, h * 2.0f), (i % 2 == 0) ? bright : acc, true);
				}
				break;
			}
			case "ffmpeg":
			{
				// Patrón en zigzag de FFmpeg
				Vector2[] zig =
				{
					p + new Vector2(-r * 0.70f, -r * 0.52f),
					p + new Vector2(-r * 0.15f, -r * 0.52f),
					p + new Vector2(-r * 0.70f, r * 0.12f),
					p + new Vector2(r * 0.35f, -r * 0.52f),
					p + new Vector2(-r * 0.30f, r * 0.58f),
					p + new Vector2(r * 0.70f, -r * 0.10f),
					p + new Vector2(r * 0.22f, r * 0.58f),
					p + new Vector2(r * 0.70f, r * 0.58f)
				};
				c.DrawPolyline(zig, bright, lw * 1.35f);
				break;
			}
			case "vps":
			{
				// Rack de servidor con LEDs pulsantes
				for (int i = -1; i <= 1; i++)
				{
					float ry = p.Y + i * r * 0.52f;
					c.DrawRect(new Rect2(p.X - r * 0.76f, ry - r * 0.18f, r * 1.52f, r * 0.36f), dark, true);
					c.DrawRect(new Rect2(p.X - r * 0.76f, ry - r * 0.18f, r * 1.52f, r * 0.36f), bright, false, lw * 0.85f);
					bool ledOn = Mathf.Sin(t * 5.0f + i * 1.8f) > 0.0f;
					c.DrawCircle(new Vector2(p.X - r * 0.52f, ry), r * 0.08f, ledOn ? new Color(0.25f, 1.0f, 0.55f) : acc);
					c.DrawLine(new Vector2(p.X - r * 0.25f, ry), new Vector2(p.X + r * 0.55f, ry), acc, lw * 0.8f);
				}
				break;
			}
			case "nginx":
			{
				DibujarPoligonoRegular(c, p, r * 0.86f, 6, Mathf.Pi / 6.0f, acc, true, 0);
				DibujarPoligonoRegular(c, p, r * 0.70f, 6, Mathf.Pi / 6.0f, dark, true, 0);
				DibujarTextoCentrado(c, font, p, "N", Mathf.Max(14, Mathf.RoundToInt(r * 1.05f)), bright);
				break;
			}
			case "meteo":
			{
				// Sol + nube
				c.DrawCircle(p + new Vector2(r * 0.24f, -r * 0.24f), r * 0.36f, new Color(1.0f, 0.82f, 0.22f));
				c.DrawCircle(p + new Vector2(-r * 0.24f, r * 0.18f), r * 0.34f, bright);
				c.DrawCircle(p + new Vector2(r * 0.10f, r * 0.10f), r * 0.38f, bright);
				c.DrawCircle(p + new Vector2(r * 0.42f, r * 0.24f), r * 0.28f, bright);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.32f, r * 0.22f), new Vector2(r * 0.78f, r * 0.30f)), bright, true);
				break;
			}
			case "github":
			{
				// Rama Git (commit tree)
				Vector2 b0 = p + new Vector2(-r * 0.36f, r * 0.62f);
				Vector2 b1 = p + new Vector2(-r * 0.36f, -r * 0.62f);
				Vector2 b2 = p + new Vector2(r * 0.40f, -r * 0.12f);
				c.DrawLine(b0, b1, bright, lw * 1.2f);
				c.DrawLine(p + new Vector2(-r * 0.36f, r * 0.15f), b2, acc, lw * 1.2f);
				c.DrawCircle(b0, r * 0.18f, bright);
				c.DrawCircle(b1, r * 0.18f, bright);
				c.DrawCircle(b2, r * 0.18f, Colors.White);
				break;
			}
			case "gemini_carbon":
			{
				// Red hexagonal cristalina de Carbono + destello Gemini de 4 puntas
				DibujarPoligonoRegular(c, p, r * 0.84f, 6, t * 0.25f, new Color(acc.R, acc.G, acc.B, 0.28f), true, 0);
				DibujarPoligonoRegular(c, p, r * 0.84f, 6, t * 0.25f, bright, false, lw);
				DibujarPoligonoRegular(c, p, r * 0.52f, 6, -t * 0.35f, acc, false, lw * 0.85f);
				var gemC = new Vector2[]
				{
					p + new Vector2(0, -r * 0.48f),
					p + new Vector2(r * 0.14f, -r * 0.14f),
					p + new Vector2(r * 0.48f, 0),
					p + new Vector2(r * 0.14f, r * 0.14f),
					p + new Vector2(0, r * 0.48f),
					p + new Vector2(-r * 0.14f, r * 0.14f),
					p + new Vector2(-r * 0.48f, 0),
					p + new Vector2(-r * 0.14f, -r * 0.14f)
				};
				c.DrawColoredPolygon(gemC, Colors.White);
				break;
			}
			case "gemini_neon":
			{
				// Doble aura neón magenta/cian + estrella Gemini vibrante
				Color neonCyan = new Color(0.22f, 0.96f, 1.00f, 0.94f);
				c.DrawArc(p, r * 0.84f, t * 1.4f, t * 1.4f + Mathf.Pi * 1.25f, 22, neonCyan, lw * 1.15f);
				c.DrawArc(p, r * 0.64f, -t * 1.7f, -t * 1.7f + Mathf.Pi * 1.35f, 20, bright, lw * 1.15f);
				var gemN = new Vector2[]
				{
					p + new Vector2(0, -r * 0.64f),
					p + new Vector2(r * 0.17f, -r * 0.17f),
					p + new Vector2(r * 0.64f, 0),
					p + new Vector2(r * 0.17f, r * 0.17f),
					p + new Vector2(0, r * 0.64f),
					p + new Vector2(-r * 0.17f, r * 0.17f),
					p + new Vector2(-r * 0.64f, 0),
					p + new Vector2(-r * 0.17f, -r * 0.17f)
				};
				c.DrawColoredPolygon(gemN, bright);
				c.DrawCircle(p, r * 0.18f, Colors.White);
				break;
			}
			case "gemini_hydro":
			{
				// Átomo de Hidrógeno (núcleo luminoso + electrón en órbita rápida + brillo Gemini)
				c.DrawArc(p, r * 0.78f, 0.0f, Mathf.Tau, 28, new Color(acc.R, acc.G, acc.B, 0.55f), lw * 0.9f);
				c.DrawArc(p, r * 0.50f, t * 2.1f, t * 2.1f + Mathf.Pi * 1.15f, 20, bright, lw);
				Vector2 elec = p + new Vector2(Mathf.Cos(t * 2.8f), Mathf.Sin(t * 2.8f)) * (r * 0.78f);
				c.DrawCircle(elec, r * 0.14f, Colors.White);
				c.DrawCircle(p, r * 0.30f, acc);
				DibujarTextoCentrado(c, font, p, "H", Mathf.Max(12, Mathf.RoundToInt(r * 0.62f)), Colors.White);
				break;
			}
			case "jolt":
			{
				// Rayo físico + bloques colisionando (Jolt 3D)
				DibujarPoligonoRegular(c, p, r * 0.80f, 6, Mathf.Pi / 6.0f, acc, false, lw);
				var bolt = new Vector2[]
				{
					p + new Vector2(r * 0.12f, -r * 0.56f),
					p + new Vector2(-r * 0.28f, r * 0.06f),
					p + new Vector2(r * 0.04f, r * 0.06f),
					p + new Vector2(-r * 0.14f, r * 0.58f),
					p + new Vector2(r * 0.30f, -r * 0.08f),
					p + new Vector2(-r * 0.02f, -r * 0.08f)
				};
				c.DrawColoredPolygon(bolt, bright);
				break;
			}
			case "mixamo":
			{
				// Silueta marcial dinámica (patada / puño Kung Fu)
				c.DrawCircle(p + new Vector2(-r * 0.08f, -r * 0.46f), r * 0.18f, bright);
				c.DrawLine(p + new Vector2(-r * 0.06f, -r * 0.26f), p + new Vector2(-r * 0.04f, r * 0.18f), bright, lw * 1.3f);
				c.DrawLine(p + new Vector2(-r * 0.06f, -r * 0.12f), p + new Vector2(r * 0.52f, -r * 0.26f), acc, lw * 1.15f);
				c.DrawLine(p + new Vector2(-r * 0.06f, -r * 0.12f), p + new Vector2(-r * 0.48f, r * 0.08f), acc, lw * 1.15f);
				c.DrawLine(p + new Vector2(-r * 0.04f, r * 0.18f), p + new Vector2(-r * 0.34f, r * 0.62f), bright, lw * 1.2f);
				c.DrawLine(p + new Vector2(-r * 0.04f, r * 0.18f), p + new Vector2(r * 0.56f, r * 0.32f), Colors.White, lw * 1.25f);
				break;
			}
			case "humanoid_ik":
			{
				// Cadena IK de columna/brazos con nodos articulares
				Vector2[] jts =
				{
					p + new Vector2(0, r * 0.52f),
					p + new Vector2(0, r * 0.10f),
					p + new Vector2(0, -r * 0.28f),
					p + new Vector2(-r * 0.46f, -r * 0.18f),
					p + new Vector2(r * 0.46f, -r * 0.18f),
					p + new Vector2(0, -r * 0.58f)
				};
				c.DrawLine(jts[0], jts[1], acc, lw);
				c.DrawLine(jts[1], jts[2], acc, lw);
				c.DrawLine(jts[2], jts[5], acc, lw);
				c.DrawLine(jts[2], jts[3], bright, lw);
				c.DrawLine(jts[2], jts[4], bright, lw);
				foreach (var jt in jts) c.DrawCircle(jt, r * 0.12f, Colors.White);
				break;
			}
			case "ytdlp":
			{
				// Pantalla TV + botón Play de streaming en vivo
				c.DrawRect(new Rect2(p - new Vector2(r * 0.72f, r * 0.50f), new Vector2(r * 1.44f, r * 1.00f)), acc, false, lw * 1.2f);
				var playTri = new Vector2[]
				{
					p + new Vector2(-r * 0.22f, -r * 0.30f),
					p + new Vector2(r * 0.36f, 0.0f),
					p + new Vector2(-r * 0.22f, r * 0.30f)
				};
				c.DrawColoredPolygon(playTri, Colors.White);
				break;
			}
			case "deno":
			{
				// Emblema circular estilo Deno con anillo limpio
				c.DrawCircle(p, r * 0.72f, acc);
				c.DrawCircle(p, r * 0.54f, dark);
				DibujarTextoCentrado(c, font, p, "JS", Mathf.Max(11, Mathf.RoundToInt(r * 0.58f)), Colors.White);
				break;
			}
			case "dsp_audio":
			{
				// Ondas espaciales 3D de audio
				for (int i = -2; i <= 2; i++)
				{
					float h = r * (0.28f + 0.44f * Mathf.Abs(Mathf.Sin(t * 2.6f + i * 0.85f)));
					c.DrawLine(p + new Vector2(i * r * 0.24f, -h), p + new Vector2(i * r * 0.24f, h), i == 0 ? Colors.White : bright, lw * 1.25f);
				}
				break;
			}
			case "iss_api":
			{
				// Tierra + órbita elíptica inclinada 51.6° + satélite en movimiento con pulso de telemetría
				c.DrawCircle(p, r * 0.42f, new Color(0.12f, 0.44f, 0.72f, 0.95f));
				c.DrawArc(p, r * 0.42f, 0.0f, Mathf.Tau, 24, bright, lw * 0.85f);
				var orbPts = new Vector2[33];
				for (int i = 0; i <= 32; i++)
				{
					float a = Mathf.Tau * i / 32.0f;
					Vector2 q = new Vector2(Mathf.Cos(a) * r * 0.88f, Mathf.Sin(a) * r * 0.36f);
					float rot = -0.52f;
					orbPts[i] = p + new Vector2(q.X * Mathf.Cos(rot) - q.Y * Mathf.Sin(rot), q.X * Mathf.Sin(rot) + q.Y * Mathf.Cos(rot));
				}
				c.DrawPolyline(orbPts, acc, lw);
				float aSat = t * 1.45f;
				Vector2 qS = new Vector2(Mathf.Cos(aSat) * r * 0.88f, Mathf.Sin(aSat) * r * 0.36f);
				Vector2 satPos = p + new Vector2(qS.X * Mathf.Cos(-0.52f) - qS.Y * Mathf.Sin(-0.52f), qS.X * Mathf.Sin(-0.52f) + qS.Y * Mathf.Cos(-0.52f));
				c.DrawCircle(satPos, r * 0.14f, Colors.White);
				c.DrawArc(satPos, r * (0.22f + 0.08f * Mathf.Sin(t * 4.0f)), 0.0f, Mathf.Tau, 14, bright, lw * 0.8f);
				break;
			}
			case "nasa_3d":
			{
				// Silueta icónica de la ISS: viga central, módulos presurizados y 4 pares de paneles solares dorados
				c.DrawLine(p + new Vector2(-r * 0.84f, 0), p + new Vector2(r * 0.84f, 0), Colors.White, lw * 1.3f);
				c.DrawLine(p + new Vector2(0, -r * 0.36f), p + new Vector2(0, r * 0.36f), Colors.White, lw * 1.6f);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.16f, -r * 0.14f), new Vector2(r * 0.32f, r * 0.28f)), bright, true);
				float[] xWings = { -0.70f, -0.46f, 0.46f, 0.70f };
				foreach (float xw in xWings)
				{
					c.DrawRect(new Rect2(p + new Vector2(r * (xw - 0.08f), -r * 0.64f), new Vector2(r * 0.16f, r * 0.54f)), acc, true);
					c.DrawRect(new Rect2(p + new Vector2(r * (xw - 0.08f), r * 0.10f), new Vector2(r * 0.16f, r * 0.54f)), acc, true);
				}
				break;
			}
			case "pyephem":
			{
				// Planeta Saturno con anillo inclinado + luna orbitando
				c.DrawCircle(p, r * 0.42f, acc);
				var ringPts = new Vector2[25];
				for (int i = 0; i <= 24; i++)
				{
					float a = Mathf.Tau * i / 24.0f;
					Vector2 q = new Vector2(Mathf.Cos(a) * r * 0.88f, Mathf.Sin(a) * r * 0.26f);
					float rot = -0.35f;
					ringPts[i] = p + new Vector2(q.X * Mathf.Cos(rot) - q.Y * Mathf.Sin(rot), q.X * Mathf.Sin(rot) + q.Y * Mathf.Cos(rot));
				}
				c.DrawPolyline(ringPts, Colors.White, lw * 1.1f);
				float aM = t * 1.3f;
				c.DrawCircle(p + new Vector2(Mathf.Cos(aM) * r * 0.74f, Mathf.Sin(aM) * r * 0.56f), r * 0.11f, bright);
				break;
			}
			case "hipparcos":
			{
				// Constelación real (Orión / estrellas espectrales conectadas)
				Vector2[] pts =
				{
					p + new Vector2(-r * 0.52f, -r * 0.58f),
					p + new Vector2(r * 0.44f, -r * 0.48f),
					p + new Vector2(-r * 0.24f, 0.0f),
					p + new Vector2(0.0f, -r * 0.04f),
					p + new Vector2(r * 0.24f, -r * 0.08f),
					p + new Vector2(-r * 0.40f, r * 0.56f),
					p + new Vector2(r * 0.50f, r * 0.52f)
				};
				c.DrawLine(pts[0], pts[2], new Color(acc.R, acc.G, acc.B, 0.55f), lw * 0.7f);
				c.DrawLine(pts[1], pts[4], new Color(acc.R, acc.G, acc.B, 0.55f), lw * 0.7f);
				c.DrawLine(pts[2], pts[4], new Color(acc.R, acc.G, acc.B, 0.70f), lw * 0.85f);
				c.DrawLine(pts[2], pts[5], new Color(acc.R, acc.G, acc.B, 0.55f), lw * 0.7f);
				c.DrawLine(pts[4], pts[6], new Color(acc.R, acc.G, acc.B, 0.55f), lw * 0.7f);
				for (int i = 0; i < pts.Length; i++)
				{
					Color sc = i == 0 ? new Color(1.0f, 0.62f, 0.40f) : (i == 6 ? new Color(0.66f, 0.84f, 1.0f) : Colors.White);
					c.DrawCircle(pts[i], r * (i == 0 || i == 6 ? 0.13f : 0.09f), sc);
				}
				break;
			}
			case "messier":
			{
				// Galaxia espiral / nebulosa de cielo profundo con brazos giratorios
				c.DrawCircle(p, r * 0.24f, Colors.White);
				c.DrawCircle(p, r * 0.48f, new Color(acc.R, acc.G, acc.B, 0.34f));
				for (int arm = 0; arm < 2; arm++)
				{
					var sp = new Vector2[16];
					for (int i = 0; i < 16; i++)
					{
						float f = i / 15.0f;
						float a = t * 0.6f + arm * Mathf.Pi + f * 3.1f;
						float rad = r * (0.14f + f * 0.72f);
						sp[i] = p + new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad * 0.62f);
					}
					c.DrawPolyline(sp, arm == 0 ? bright : acc, lw);
				}
				break;
			}
			case "d3d12_angle":
			{
				// Dos tarjetas/capas de render dual acopladas (Direct3D 12 + ANGLE GLES)
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.72f, -r * 0.52f), new Vector2(r * 0.86f, r * 0.68f)), new Color(acc.R, acc.G, acc.B, 0.30f), true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.72f, -r * 0.52f), new Vector2(r * 0.86f, r * 0.68f)), acc, false, lw);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.14f, -r * 0.16f), new Vector2(r * 0.86f, r * 0.68f)), dark, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.14f, -r * 0.16f), new Vector2(r * 0.86f, r * 0.68f)), bright, false, lw);
				DibujarTextoCentrado(c, font, p + new Vector2(r * 0.28f, r * 0.18f), "D12", Mathf.Max(10, Mathf.RoundToInt(r * 0.48f)), Colors.White);
				break;
			}
			case "sdfgi":
			{
				// Sol radiante + grilla de luz global rebotada (SDFGI / HDR)
				c.DrawCircle(p, r * 0.34f, Colors.White);
				c.DrawCircle(p, r * 0.52f, new Color(acc.R, acc.G, acc.B, 0.40f));
				for (int i = 0; i < 8; i++)
				{
					float a = t * 0.7f + i * (Mathf.Tau / 8.0f);
					Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
					c.DrawLine(p + d * (r * 0.46f), p + d * (r * 0.86f), (i % 2 == 0) ? bright : acc, lw);
				}
				break;
			}
			case "pip_scope":
			{
				// Lente circular ojo de pez con curvatura óptica + retícula Mil-Dot central iluminada
				c.DrawCircle(p, r * 0.82f, dark);
				c.DrawArc(p, r * 0.82f, 0.0f, Mathf.Tau, 32, bright, lw * 1.25f);
				c.DrawArc(p, r * 0.62f, -2.5f, -0.9f, 16, new Color(0.85f, 1.0f, 1.0f, 0.55f), lw * 0.85f);
				c.DrawLine(p + new Vector2(-r * 0.76f, 0), p + new Vector2(-r * 0.16f, 0), acc, lw * 0.85f);
				c.DrawLine(p + new Vector2(r * 0.16f, 0), p + new Vector2(r * 0.76f, 0), acc, lw * 0.85f);
				c.DrawLine(p + new Vector2(0, -r * 0.76f), p + new Vector2(0, -r * 0.16f), acc, lw * 0.85f);
				c.DrawLine(p + new Vector2(0, r * 0.16f), p + new Vector2(0, r * 0.76f), acc, lw * 0.85f);
				c.DrawCircle(p, r * 0.14f, new Color(1.0f, 0.24f, 0.20f, 0.96f));
				break;
			}
			case "google_ob":
			{
				// Huellas 2D satelitales de manzanas/casas vistas en planta (Open Buildings v3)
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.72f, -r * 0.62f), new Vector2(r * 0.60f, r * 0.50f)), acc, true);
				c.DrawRect(new Rect2(p + new Vector2(r * 0.02f, -r * 0.62f), new Vector2(r * 0.70f, r * 0.38f)), bright, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.72f, r * 0.02f), new Vector2(r * 0.46f, r * 0.60f)), bright * 0.85f, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.14f, -r * 0.12f), new Vector2(r * 0.86f, r * 0.74f)), new Color(acc.R, acc.G, acc.B, 0.45f), true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.14f, -r * 0.12f), new Vector2(r * 0.86f, r * 0.74f)), Colors.White, false, lw * 0.9f);
				break;
			}
			case "google_25d":
			{
				// Barras extruidas de altura real 2.5D con cota de elevación
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.70f, r * 0.05f), new Vector2(r * 0.36f, r * 0.62f)), acc * 0.85f, true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.18f, -r * 0.62f), new Vector2(r * 0.36f, r * 1.29f)), bright, true);
				c.DrawRect(new Rect2(p + new Vector2(r * 0.34f, -r * 0.24f), new Vector2(r * 0.36f, r * 0.91f)), acc, true);
				c.DrawLine(p + new Vector2(-r * 0.82f, r * 0.67f), p + new Vector2(r * 0.82f, r * 0.67f), Colors.White, lw * 0.9f);
				break;
			}
			case "overture":
			{
				// Red vial vectorial GeoParquet con intersección iluminada
				c.DrawLine(p + new Vector2(-r * 0.80f, -r * 0.22f), p + new Vector2(r * 0.80f, r * 0.22f), acc, lw * 1.4f);
				c.DrawLine(p + new Vector2(-r * 0.24f, -r * 0.80f), p + new Vector2(r * 0.24f, r * 0.80f), bright, lw * 1.4f);
				c.DrawCircle(p, r * 0.24f, Colors.White);
				c.DrawCircle(p, r * 0.11f, dark);
				break;
			}
			case "terrarium":
			{
				// Curvas topográficas y cumbre de elevación DEM (AWS Terrarium z15)
				var mt = new Vector2[]
				{
					p + new Vector2(-r * 0.84f, r * 0.62f),
					p + new Vector2(-r * 0.22f, -r * 0.58f),
					p + new Vector2(r * 0.14f, r * 0.06f),
					p + new Vector2(r * 0.44f, -r * 0.34f),
					p + new Vector2(r * 0.84f, r * 0.62f)
				};
				c.DrawColoredPolygon(mt, new Color(acc.R, acc.G, acc.B, 0.35f));
				c.DrawPolyline(mt, bright, lw);
				c.DrawLine(p + new Vector2(-r * 0.66f, r * 0.34f), p + new Vector2(r * 0.66f, r * 0.34f), new Color(1.0f, 1.0f, 1.0f, 0.45f), lw * 0.7f);
				break;
			}
			case "elevenlabs":
			{
				// Ondas vocales neuronales + pulso SFX
				for (int i = -2; i <= 2; i++)
				{
					float hBar = r * (0.34f + 0.50f * Mathf.Abs(Mathf.Sin(t * 4.2f + i * 0.95f)));
					c.DrawRect(new Rect2(p + new Vector2(i * r * 0.28f - r * 0.08f, -hBar * 0.5f), new Vector2(r * 0.16f, hBar)), i == 0 ? Colors.White : bright, true);
				}
				break;
			}
			case "camera2_ar":
			{
				// Lente de cámara trasera AR + esquinas de enfoque passthrough
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.78f, -r * 0.52f), new Vector2(r * 1.56f, r * 1.04f)), new Color(acc.R, acc.G, acc.B, 0.25f), true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.78f, -r * 0.52f), new Vector2(r * 1.56f, r * 1.04f)), bright, false, lw);
				c.DrawCircle(p, r * 0.38f, acc);
				c.DrawCircle(p, r * 0.20f, dark);
				c.DrawCircle(p + new Vector2(r * 0.10f, -r * 0.10f), r * 0.07f, Colors.White);
				break;
			}
			case "imu_9dof":
			{
				// Giroscopio 3 ejes + aguja de brújula Norte Geográfico
				c.DrawArc(p, r * 0.78f, 0.0f, Mathf.Tau, 28, acc, lw);
				c.DrawArc(p, r * 0.48f, t, t + Mathf.Pi * 1.35f, 18, bright, lw * 0.9f);
				var agujaN = new Vector2[] { p + new Vector2(0, -r * 0.68f), p + new Vector2(r * 0.16f, 0), p + new Vector2(-r * 0.16f, 0) };
				var agujaS = new Vector2[] { p + new Vector2(0, r * 0.68f), p + new Vector2(r * 0.16f, 0), p + new Vector2(-r * 0.16f, 0) };
				c.DrawColoredPolygon(agujaN, new Color(1.0f, 0.28f, 0.22f));
				c.DrawColoredPolygon(agujaS, Colors.White);
				break;
			}
			case "vr_box_ar":
			{
				// Visor estéreo VR Box doble lente con passthrough
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.84f, -r * 0.46f), new Vector2(r * 1.68f, r * 0.92f)), new Color(acc.R, acc.G, acc.B, 0.30f), true);
				c.DrawRect(new Rect2(p + new Vector2(-r * 0.84f, -r * 0.46f), new Vector2(r * 1.68f, r * 0.92f)), bright, false, lw);
				c.DrawCircle(p + new Vector2(-r * 0.38f, 0.0f), r * 0.26f, dark);
				c.DrawCircle(p + new Vector2(r * 0.38f, 0.0f), r * 0.26f, dark);
				c.DrawArc(p + new Vector2(-r * 0.38f, 0.0f), r * 0.26f, 0, Mathf.Tau, 18, Colors.White, lw * 0.85f);
				c.DrawArc(p + new Vector2(r * 0.38f, 0.0f), r * 0.26f, 0, Mathf.Tau, 18, Colors.White, lw * 0.85f);
				break;
			}
			case "ar_crowdmap":
			{
				// Nube VPS + flecha de subida de capturas georreferenciadas
				c.DrawCircle(p + new Vector2(-r * 0.32f, r * 0.10f), r * 0.34f, acc);
				c.DrawCircle(p + new Vector2(r * 0.32f, r * 0.12f), r * 0.30f, acc);
				c.DrawCircle(p + new Vector2(0.0f, -r * 0.14f), r * 0.40f, bright);
				c.DrawLine(p + new Vector2(0, r * 0.56f), p + new Vector2(0, -r * 0.22f), Colors.White, lw * 1.2f);
				c.DrawLine(p + new Vector2(-r * 0.22f, 0.0f), p + new Vector2(0, -r * 0.24f), Colors.White, lw * 1.1f);
				c.DrawLine(p + new Vector2(r * 0.22f, 0.0f), p + new Vector2(0, -r * 0.24f), Colors.White, lw * 1.1f);
				break;
			}
			case "graph_routes":
			{
				// Grafo de 16 rutas tácticas conectadas por nodos
				Vector2[] pts =
				{
					p + new Vector2(-r * 0.70f, r * 0.48f),
					p + new Vector2(-r * 0.20f, -r * 0.52f),
					p + new Vector2(r * 0.28f, r * 0.24f),
					p + new Vector2(r * 0.72f, -r * 0.44f),
				};
				c.DrawPolyline(pts, bright, lw * 1.2f);
				foreach (var pt in pts) c.DrawCircle(pt, r * 0.15f, Colors.White);
				break;
			}
			case "orchestrator":
			{
				// Núcleo director central sincronizando 5 agentes en anillo orbital
				c.DrawArc(p, r * 0.74f, 0.0f, Mathf.Tau, 28, new Color(acc.R, acc.G, acc.B, 0.40f), lw * 0.85f);
				for (int i = 0; i < 5; i++)
				{
					float a = t * 0.85f + i * (Mathf.Tau / 5.0f);
					Vector2 sat = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r * 0.74f);
					c.DrawLine(p, sat, acc, lw * 0.9f);
					c.DrawCircle(sat, r * 0.15f, (i % 2 == 0) ? Colors.White : bright);
				}
				c.DrawCircle(p, r * 0.26f, bright);
				c.DrawCircle(p, r * 0.12f, dark);
				break;
			}
			default: // antigravity
			{
				// Estrella orbital IA + anillos cruzados
				c.DrawArc(p, r * 0.76f, t, t + Mathf.Tau * 0.78f, 24, bright, lw);
				c.DrawArc(p, r * 0.52f, -t * 1.4f, -t * 1.4f + Mathf.Pi * 1.3f, 20, acc, lw * 0.9f);
				var star = new Vector2[]
				{
					p + new Vector2(0, -r * 0.64f),
					p + new Vector2(r * 0.18f, -r * 0.18f),
					p + new Vector2(r * 0.64f, 0),
					p + new Vector2(r * 0.18f, r * 0.18f),
					p + new Vector2(0, r * 0.64f),
					p + new Vector2(-r * 0.18f, r * 0.18f),
					p + new Vector2(-r * 0.64f, 0),
					p + new Vector2(-r * 0.18f, -r * 0.18f)
				};
				c.DrawColoredPolygon(star, Colors.White);
				break;
			}
		}
	}

	private static void DibujarPoligonoRegular(Control c, Vector2 p, float r, int lados, float angIni, Color col, bool relleno, float lw)
	{
		var pts = new Vector2[lados];
		for (int i = 0; i < lados; i++)
		{
			float a = angIni + Mathf.Tau * i / lados;
			pts[i] = p + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
		}
		if (relleno)
		{
			c.DrawColoredPolygon(pts, col);
		}
		else
		{
			var closed = new Vector2[lados + 1];
			Array.Copy(pts, closed, lados);
			closed[lados] = pts[0];
			c.DrawPolyline(closed, col, lw);
		}
	}

	private static void DibujarTextoCentrado(Control c, Font font, Vector2 p, string texto, int fs, Color col)
	{
		if (font == null) return;
		Vector2 sz = font.GetStringSize(texto, HorizontalAlignment.Left, -1, fs);
		c.DrawString(font, p + new Vector2(-sz.X * 0.5f, sz.Y * 0.34f), texto, HorizontalAlignment.Left, -1, fs, col);
	}
}

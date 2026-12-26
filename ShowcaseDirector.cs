using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

/// <summary>
/// Director automatizado de capturas HD (nativo 1280x720) y clips de video en vivo.
/// SOLO se activa cuando se pasa --showcase-dir=&lt;ruta&gt; en los argumentos de usuario.
/// Cero costo en el juego normal.
/// </summary>
public partial class ShowcaseDirector : Node
{
	private Mundo _mundo;
	private Jugador _jugador;
	private string _outDir;
	private Camera3D _freeCam;
	private readonly List<CanvasLayer> _hiddenLayers = new();
	private bool _suppressAllUi = false;

	public void Iniciar(Mundo mundo, Jugador jugador, string outDir)
	{
		_mundo = mundo;
		_jugador = jugador;
		_outDir = outDir;
		Directory.CreateDirectory(_outDir);
		CallDeferred(nameof(EjecutarSecuencia));
	}

	private async Task EsperarFrames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}
	}

	public override void _Process(double delta)
	{
		if (!_suppressAllUi) return;
		_jugador?.ShowcaseDismissOverlayOnly();
		RecorrerCanvasLayers(GetTree().Root, cl =>
		{
			if (cl.Visible)
			{
				cl.Visible = false;
				if (!_hiddenLayers.Contains(cl)) _hiddenLayers.Add(cl);
			}
		});
		if (_mundo?.GetNodeOrNull<Node3D>("MiraBalisticaAvanzada") is Node3D mb) mb.Visible = false;
	}

	private void SetHudVisible(bool visible)
	{
		_suppressAllUi = !visible;
		_jugador?.ShowcaseDismissOverlayOnly();
		_jugador?.ShowcaseSetHudMode(visible ? 0 : 2);

		if (!visible)
		{
			RecorrerCanvasLayers(GetTree().Root, cl =>
			{
				if (cl.Visible)
				{
					cl.Visible = false;
					if (!_hiddenLayers.Contains(cl)) _hiddenLayers.Add(cl);
				}
			});
			foreach (Node n in GetTree().GetNodesInGroup("hud"))
			{
				if (n is CanvasItem ci) ci.Visible = false;
			}
			OcultarMiraBalistica(GetTree().Root, true);
		}
		else
		{
			foreach (var cl in _hiddenLayers)
			{
				if (cl != null && GodotObject.IsInstanceValid(cl)) cl.Visible = true;
			}
			_hiddenLayers.Clear();
			OcultarMiraBalistica(GetTree().Root, false);
			_jugador?.ShowcaseDismissOverlayOnly();
		}
	}

	private static void OcultarMiraBalistica(Node n, bool ocultar)
	{
		if (n is MiraBalisticaAvanzada mba)
		{
			mba.Visible = !ocultar;
			mba.SetProcess(!ocultar);
			mba.SetPhysicsProcess(!ocultar);
		}
		foreach (Node ch in n.GetChildren()) OcultarMiraBalistica(ch, ocultar);
	}

	private static void RecorrerCanvasLayers(Node n, Action<CanvasLayer> fn)
	{
		if (n is CanvasLayer cl) fn(cl);
		foreach (Node ch in n.GetChildren())
		{
			RecorrerCanvasLayers(ch, fn);
		}
	}

	private void GuardarJpg(string relPath, int quality = 93)
	{
		var img = GetViewport().GetTexture()?.GetImage();
		if (img == null) return;
		string full = Path.Combine(_outDir, relPath);
		Directory.CreateDirectory(Path.GetDirectoryName(full));
		img.SaveJpg(full, quality / 100.0f);
	}

	private void EstablecerClimaContiene(string substr)
	{
		if (_mundo?.Clima == null) return;
		for (int i = 0; i < 12; i++)
		{
			string label = _mundo.Clima.EtiquetaModoPreview ?? "";
			if (label.Contains(substr, StringComparison.OrdinalIgnoreCase)) break;
			_mundo.Clima.AlternarModoPreview();
		}
		_mundo.Clima.ForzarActualizacionIluminacion();
	}

	private void ActivarCamLibre(Vector3 pos, Vector3 lookAt, float fov = 58.0f)
	{
		if (_freeCam == null)
		{
			_freeCam = new Camera3D { Name = "ShowcaseFreeCam", Far = 2400.0f, Near = 0.25f };
			GetTree().CurrentScene.AddChild(_freeCam);
		}
		_freeCam.GlobalPosition = pos;
		_freeCam.Fov = fov;
		_freeCam.LookAt(lookAt, Vector3.Up);
		_freeCam.Current = true;
	}

	private void RestaurarCamJugador()
	{
		var camJ = _jugador?.ObtenerCamaraShowcase();
		if (camJ != null) camJ.Current = true;
	}

	private void PosicionarJugadorEn(Vector3 pos, float yawRad)
	{
		if (_jugador == null) return;
		_jugador.GlobalPosition = pos;
		_jugador.Velocity = Vector3.Zero;
		_jugador.Rotation = new Vector3(0.0f, yawRad, 0.0f);
	}

	private async Task GrabarFrames(string carpeta, int numFrames, Action<int, float> updateFrame, int skipFrames = 1, int calidad = 84)
	{
		string dir = Path.Combine(_outDir, "frames", carpeta);
		if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
		Directory.CreateDirectory(dir);
		for (int i = 0; i < numFrames; i++)
		{
			float t = numFrames > 1 ? (float)i / (numFrames - 1) : 1.0f;
			updateFrame?.Invoke(i, t);
			await EsperarFrames(skipFrames);
			GuardarJpg(Path.Combine("frames", carpeta, $"f_{i:D4}.jpg"), calidad);
		}
	}

	private async void EjecutarSecuencia()
	{
		try
		{
			GD.Print("[SHOWCASE] Iniciando captura HD limpia en: " + _outDir);
			Input.MouseMode = Input.MouseModeEnum.Visible;
			var win = GetWindow();
			if (win != null)
			{
				win.Size = new Vector2I(1280, 720);
				win.ContentScaleFactor = 1.0f;
			}
			// Renderizar a 100% resolución nativa para nitidez total en capturas y videos
			GetViewport().Scaling3DScale = 1.0f;

			await EsperarFrames(25);
			// Salir inmediatamente de cualquier vehículo aleatorio del spawn y ocultar cartel
			_jugador.ShowcaseDismissAndExit();
			await EsperarFrames(8);
			_jugador.ShowcaseDismissOverlayOnly();

			// Día Soleado nítido
			EstablecerClimaContiene("Soleado");
			await EsperarFrames(14);

			// ==========================================================
			// 1. VERIFICACIÓN IMG 2: Esquina NW reja Parque Santos Michelena (350, -304)
			// ==========================================================
			SetHudVisible(false);
			float yNw = _mundo.ObtenerAlturaSuelo(350.0f, -304.0f);
			ActivarCamLibre(
				new Vector3(345.2f, yNw + 1.85f, -296.5f),
				new Vector3(351.2f, yNw + 1.25f, -304.2f),
				fov: 64.0f);
			_mundo.ActualizarCullingChunks(forzar: true);
			await EsperarFrames(14);
			GuardarJpg("verify_img2_fence_corner.jpg", 94);

			// Foto galería Parque + Moto Urbana junto a la reja continua y árboles
			var motos = _mundo.ObtenerMotos();
			MotoUrbana motoShow = (motos != null && motos.Count > 0) ? motos[0] : null;
			if (motoShow != null)
			{
				float yMoto = _mundo.ObtenerAlturaSuelo(341.5f, -281.0f);
				motoShow.GlobalPosition = new Vector3(341.5f, yMoto + 0.15f, -281.0f);
				motoShow.Rotation = new Vector3(0.0f, Mathf.DegToRad(-12.0f), 0.0f);
			}
			ActivarCamLibre(
				new Vector3(334.8f, _mundo.ObtenerAlturaSuelo(334.8f, -274.5f) + 2.0f, -274.5f),
				new Vector3(346.5f, _mundo.ObtenerAlturaSuelo(346.5f, -293.0f) + 1.5f, -293.0f),
				fov: 60.0f);
			await EsperarFrames(12);
			GuardarJpg("shot_parque_moto.jpg", 94);

			// Clip de video: recorrido Parque Santos Michelena hacia esquina cerrada
			await GrabarFrames("clip_parque", 42, (i, t) =>
			{
				float px = Mathf.Lerp(332.5f, 344.8f, t);
				float pz = Mathf.Lerp(-268.0f, -294.0f, t);
				float py = _mundo.ObtenerAlturaSuelo(px, pz) + 2.1f + Mathf.Sin(t * Mathf.Pi) * 0.55f;
				Vector3 target = new Vector3(Mathf.Lerp(345.0f, 353.0f, t), _mundo.ObtenerAlturaSuelo(350.0f, -304.0f) + 1.45f, -304.0f);
				ActivarCamLibre(new Vector3(px, py, pz), target, 60.0f);
			}, skipFrames: 1, calidad: 82);

			// ==========================================================
			// 2. VERIFICACIÓN IMG 3 & 4: M16A2 1ª Persona ADS (a pie!)
			// ==========================================================
			_jugador.ShowcaseDismissAndExit();
			RestaurarCamJugador();
			_jugador.SeleccionarArmaPorIndiceMovil(0); // M16A2
			float yCalle = _mundo.ObtenerAlturaSuelo(336.0f, -238.0f);
			PosicionarJugadorEn(new Vector3(336.0f, yCalle + 0.1f, -238.0f), Mathf.DegToRad(-14.0f));
			_mundo.ActualizarCullingChunks(forzar: true);

			// IMG 3: Zoom ADS mirando recto al frente (con HUD apagado para captura de galería + ON para verificación)
			_jugador.ShowcaseSetView(terceraPersona: false, pitchRad: 0.02f, fovObj: 48.0f);
			SetHudVisible(false);
			await EsperarFrames(20);
			GuardarJpg("verify_img3_m16_ads.jpg", 95);
			GuardarJpg("shot_m16_ads.jpg", 94);

			// Clip M16A2: cadera -> zoom suave ADS -> ráfagas!
			await GrabarFrames("clip_m16", 42, (i, t) =>
			{
				float fov = t < 0.35f ? Mathf.Lerp(75.0f, 44.0f, t / 0.35f) : 44.0f;
				float yaw = Mathf.DegToRad(-14.0f) + Mathf.Sin(t * Mathf.Pi * 2.0f) * 0.03f;
				_jugador.Rotation = new Vector3(0.0f, yaw, 0.0f);
				_jugador.ShowcaseSetView(false, 0.02f, fov);
				if (i >= 18 && i % 4 == 0) _jugador.ShowcaseDispararUnaVez();
			}, skipFrames: 1, calidad: 82);

			// IMG 4: 1ª persona mirando abajo con 1 toque de rueda (FOV=66) — verificar manos sujetando el rifle!
			_jugador.ShowcaseSetView(terceraPersona: false, pitchRad: -1.16f, fovObj: 66.0f);
			await EsperarFrames(18);
			GuardarJpg("verify_img4_m16_wheel_down.jpg", 95);

			// ==========================================================
			// 3. VERIFICACIÓN IMG 5: Tanque T-72 destruyendo Estadio Olímpico Ghersi Páez
			// ==========================================================
			var tanques = _mundo.ObtenerTanques();
			TanqueT72 tanq = (tanques != null && tanques.Count > 0) ? tanques[0] : null;
			float yTk = _mundo.ObtenerAlturaSuelo(624.93f, 44.23f);
			Vector3 posTk = new Vector3(624.93f, yTk + 0.35f, 44.23f);
			Vector3 objetivoGhersi = new Vector3(649.03f, _mundo.ObtenerAlturaSuelo(649.03f, 38.70f) + 4.8f, 38.70f);
			if (tanq != null)
			{
				tanq.GlobalPosition = posTk;
				tanq.Velocity = Vector3.Zero;
				float yawTk = Mathf.Atan2(-(objetivoGhersi.X - posTk.X), -(objetivoGhersi.Z - posTk.Z));
				tanq.Rotation = new Vector3(0.0f, yawTk, 0.0f);
				_jugador.EntrarEnTanque(tanq);
				_mundo.ActualizarCullingChunks(forzar: true);
				SetHudVisible(true);
				await EsperarFrames(20);
				GuardarJpg("verify_img5_before.jpg", 94);
			}

			int modsAntes = _mundo.Estadios?.ModulosIntactos ?? -1;
			GD.Print($"[SHOWCASE] Estadio módulos intactos ANTES: {modsAntes}/{_mundo.Estadios?.TotalModulosDestructibles}");

			// Vista cinemática LIMPIA (sin HUD, sin casa delante) del T-72 volando la Tribuna Oeste de Ghersi!
			SetHudVisible(false);
			await GrabarFrames("clip_estadio", 48, (i, t) =>
			{
				float cx = Mathf.Lerp(622.0f, 634.0f, t);
				float cy = yTk + Mathf.Lerp(8.5f, 12.0f, t);
				float cz = Mathf.Lerp(64.0f, 52.0f, t);
				ActivarCamLibre(new Vector3(cx, cy, cz), new Vector3(654.0f, yTk + 4.5f, 32.0f), 58.0f);
				if (i == 6)
				{
					_mundo.Gestor?.DetonarExplosion(objetivoGhersi, radio: 15.0f, danoMax: 560.0f, fuerzaImpulso: 36.0f, GestorDestruccion.OrigenExplosion.CanonTanque);
				}
				if (i == 18)
				{
					_mundo.Gestor?.DetonarExplosion(objetivoGhersi + new Vector3(0.0f, 0.5f, -12.0f), radio: 15.0f, danoMax: 560.0f, fuerzaImpulso: 36.0f, GestorDestruccion.OrigenExplosion.CanonTanque);
				}
				if (i == 28)
				{
					GuardarJpg("shot_estadio_ghersi.jpg", 94);
				}
			}, skipFrames: 1, calidad: 84);

			int modsDespues = _mundo.Estadios?.ModulosIntactos ?? -1;
			GD.Print($"[SHOWCASE] Estadio módulos intactos DESPUÉS: {modsDespues}/{_mundo.Estadios?.TotalModulosDestructibles}");

			ActivarCamLibre(new Vector3(624.0f, yTk + 4.5f, 46.0f), new Vector3(658.0f, yTk + 4.0f, 34.0f), 62.0f);
			await EsperarFrames(8);
			GuardarJpg("verify_img5_after.jpg", 94);

			// ==========================================================
			// 4. GALERÍA: Estadio José Pérez Colmenares (limpio, sin HUD!)
			// ==========================================================
			float yColm = _mundo.ObtenerAlturaSuelo(782.0f, -58.5f);
			ActivarCamLibre(new Vector3(712.0f, yColm + 38.0f, 18.0f), new Vector3(785.0f, yColm + 4.0f, -92.0f), 58.0f);
			_mundo.ActualizarCullingChunks(forzar: true);
			await EsperarFrames(18);
			GuardarJpg("shot_estadio_colmenares.jpg", 94);

			// ==========================================================
			// 5. ATARDECER: Panorámica La Coromoto + Hero Video épico
			// ==========================================================
			EstablecerClimaContiene("Atardecer");
			await EsperarFrames(18);
			ActivarCamLibre(new Vector3(-16.0f, _mundo.ObtenerAlturaSuelo(-16.0f, -20.0f) + 46.0f, 80.0f), new Vector3(260.0f, 12.0f, -180.0f), 58.0f);
			_mundo.ActualizarCullingChunks(forzar: true);
			await EsperarFrames(20);
			GuardarJpg("shot_panorama_maracay.jpg", 94);

			// Hero reel + demolición épica sobre edificios reales de La Coromoto al atardecer!
			Vector3 posBoomHero = new Vector3(-28.0f, _mundo.ObtenerAlturaSuelo(-28.0f, -142.0f) + 4.0f, -142.0f);
			if (tanq != null)
			{
				float yt = _mundo.ObtenerAlturaSuelo(-62.0f, -155.0f);
				tanq.GlobalPosition = new Vector3(-62.0f, yt + 0.35f, -155.0f);
				float yawH = Mathf.Atan2(-(posBoomHero.X - (-62.0f)), -(posBoomHero.Z - (-155.0f)));
				tanq.Rotation = new Vector3(0.0f, yawH, 0.0f);
			}
			_mundo.ActualizarCullingChunks(forzar: true);
			await EsperarFrames(14);

			await GrabarFrames("clip_hero", 54, (i, t) =>
			{
				float ang = Mathf.Lerp(-0.38f, 0.25f, t);
				float dist = Mathf.Lerp(26.0f, 36.0f, t);
				float yt0 = _mundo.ObtenerAlturaSuelo(-62.0f, -155.0f);
				Vector3 camPos = new Vector3(-62.0f - Mathf.Sin(ang) * dist, yt0 + Mathf.Lerp(4.8f, 17.5f, t), -155.0f + Mathf.Cos(ang) * dist);
				ActivarCamLibre(camPos, posBoomHero, 58.0f);
				if (i == 8)
				{
					_mundo.Gestor?.DetonarExplosion(posBoomHero, radio: 18.0f, danoMax: 680.0f, fuerzaImpulso: 42.0f, GestorDestruccion.OrigenExplosion.CanonTanque);
				}
				if (i == 16)
				{
					GuardarJpg("shot_hero.jpg", 95);
				}
				if (i == 24)
				{
					_mundo.Gestor?.DetonarExplosion(posBoomHero + new Vector3(12.0f, 2.0f, -10.0f), radio: 16.0f, danoMax: 620.0f, fuerzaImpulso: 38.0f, GestorDestruccion.OrigenExplosion.CoheteRpg);
				}
				if (i == 32)
				{
					GuardarJpg("shot_explosion_calle.jpg", 94);
				}
			}, skipFrames: 1, calidad: 84);

			// ==========================================================
			// 6. NOCHE: Iluminación nocturna de estadios y ciudad
			// ==========================================================
			EstablecerClimaContiene("Noche");
			await EsperarFrames(22);
			ActivarCamLibre(new Vector3(690.0f, yColm + 34.0f, 18.0f), new Vector3(772.0f, yColm + 5.0f, -88.0f), 60.0f);
			_mundo.ActualizarCullingChunks(forzar: true);
			await EsperarFrames(18);
			GuardarJpg("shot_noche_luces.jpg", 94);

			GD.Print("[SHOWCASE] Capturas HD y clips limpios completados!");
		}
		catch (Exception ex)
		{
			GD.PrintErr("[SHOWCASE] ERROR: " + ex);
		}
		finally
		{
			GetTree().Quit(0);
		}
	}
}

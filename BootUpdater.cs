using Godot;
using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

/// <summary>
/// Escena inicial de arranque y auto-actualización OTA para Windows y Android.
/// Al abrir la app consulta http://162.35.32.113/maracay/version.json:
/// - Si hay un nuevo patch.pck (nuevos sectores/mapas/shaders/escenas), lo descarga, monta en memoria y entra al juego.
/// - Si hay un binario más reciente (cambios C#), ofrece descarga directa (.exe/.zip en Windows o .apk en Android).
/// - En el Editor de Godot (F5) o sin internet, entra directo a La Coromoto sin demoras.
/// </summary>
public partial class BootUpdater : Control
{
	// Estas constantes las actualiza automáticamente compilar_y_publicar.py en cada publicación
	public const int LocalBinVersion = 112;
	public const string LocalBinVersionName = "1.111";
	public const int DefaultLocalPckVersion = 111;

	private const string VersionCheckUrl = "http://162.35.32.113/maracay/version.json";
	private const string TargetMainScene = "res://lobby_avatar.tscn";
	private const string HeadlessMainScene = "res://mundo.tscn";
	private const string LocalPckUserPath = "user://maracay_patch.pck";
	private const string LocalPckVerFile = "user://maracay_pck_ver.dat";

	private static readonly System.Net.Http.HttpClient _http = new System.Net.Http.HttpClient
	{
		Timeout = TimeSpan.FromSeconds(15)
	};

	private sealed class ServerVersionInfo
	{
		[JsonPropertyName("bin_version")] public int BinVersion { get; set; }
		[JsonPropertyName("bin_version_name")] public string BinVersionName { get; set; }
		[JsonPropertyName("pck_version")] public int PckVersion { get; set; }
		[JsonPropertyName("pck_url")] public string PckUrl { get; set; }
		[JsonPropertyName("apk_url")] public string ApkUrl { get; set; }
		[JsonPropertyName("win_url")] public string WinUrl { get; set; }
		[JsonPropertyName("changelog")] public string Changelog { get; set; }
	}

	private enum EstadoBoot
	{
		Comprobando,
		DescargandoPck,
		RequiereBinario,
		ListoParaEntrar
	}

	private readonly object _lock = new();
	private EstadoBoot _estado = EstadoBoot.Comprobando;
	private string _titulo = "MARACAY DESTRUCTIBLE";
	private string _detalle = "Comprobando actualizaciones en el servidor...";
	private float _progreso = 0.0f;
	private string _urlBinarioPendiente = "";
	private bool _cambioPendienteEscena = false;
	private float _esperaCambio = 0.35f;

	private Label _lblTitulo;
	private Label _lblDetalle;
	private ProgressBar _barra;
	private Button _btnActualizar;
	private Button _btnSaltar;

	public override void _Ready()
	{
		TelemetriaLive.NuevaSesion();
		TelemetriaLive.Info("UPDATER", $"BootUpdater listo | OS={OS.GetName()} | Ver=v{LocalBinVersionName} (bin={LocalBinVersion}, pck=r{DefaultLocalPckVersion})");
		ConstruirUi();

		// En desarrollo dentro del Editor (F5), entramos de una vez a la escena local sin montar .pck externos
		if (DisplayServer.GetName() == "headless")
		{
			GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, HeadlessMainScene);
			return;
		}
		if (OS.HasFeature("editor"))
		{
			GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, TargetMainScene);
			return;
		}

		AplicarParcheCacheadoSiValido();
		_ = Task.Run(VerificarYActualizarAsync);
	}

	private void ConstruirUi()
	{
		var fondo = new ColorRect
		{
			Color = new Color(0.035f, 0.05f, 0.08f, 1.0f)
		};
		fondo.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(fondo);

		var center = new CenterContainer();
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(center);

		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(540, 250)
		};
		var estilo = new StyleBoxFlat
		{
			BgColor = new Color(0.07f, 0.10f, 0.15f, 0.94f),
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10,
			ContentMarginLeft = 28,
			ContentMarginRight = 28,
			ContentMarginTop = 24,
			ContentMarginBottom = 24
		};
		panel.AddThemeStyleboxOverride("panel", estilo);
		center.AddChild(panel);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 14);
		panel.AddChild(vbox);

		_lblTitulo = new Label
		{
			Text = $"MARACAY DESTRUCTIBLE  v{LocalBinVersionName}",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_lblTitulo.AddThemeFontSizeOverride("font_size", 22);
		_lblTitulo.AddThemeColorOverride("font_color", new Color(0.32f, 0.85f, 1.0f));
		vbox.AddChild(_lblTitulo);

		_lblDetalle = new Label
		{
			Text = "Conectando con servidor de actualizaciones (162.35.32.113)...",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word
		};
		_lblDetalle.AddThemeFontSizeOverride("font_size", 14);
		_lblDetalle.AddThemeColorOverride("font_color", new Color(0.88f, 0.92f, 0.96f));
		vbox.AddChild(_lblDetalle);

		_barra = new ProgressBar
		{
			MinValue = 0.0,
			MaxValue = 100.0,
			Value = 10.0,
			CustomMinimumSize = new Vector2(0, 22)
		};
		vbox.AddChild(_barra);

		var hbox = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center
		};
		hbox.AddThemeConstantOverride("separation", 14);
		vbox.AddChild(hbox);

		_btnActualizar = new Button
		{
			Text = "Descargar nueva versión",
			Visible = false,
			CustomMinimumSize = new Vector2(210, 42)
		};
		_btnActualizar.Pressed += () =>
		{
			if (!string.IsNullOrEmpty(_urlBinarioPendiente))
			{
				OS.ShellOpen(_urlBinarioPendiente);
			}
		};
		hbox.AddChild(_btnActualizar);

		_btnSaltar = new Button
		{
			Text = "Entrar con versión actual",
			Visible = false,
			CustomMinimumSize = new Vector2(200, 42)
		};
		_btnSaltar.Pressed += () =>
		{
			GetTree().ChangeSceneToFile(TargetMainScene);
		};
		hbox.AddChild(_btnSaltar);
	}

	private void AplicarParcheCacheadoSiValido()
	{
		int savedVer = LeerVersionPckLocal();
		if (savedVer < DefaultLocalPckVersion)
		{
			string abs = ProjectSettings.GlobalizePath(LocalPckUserPath);
			if (File.Exists(abs)) File.Delete(abs);
			GuardarVersionPckLocal(DefaultLocalPckVersion);
			return;
		}

		if (Godot.FileAccess.FileExists(LocalPckUserPath))
		{
			bool ok = ProjectSettings.LoadResourcePack(LocalPckUserPath, true);
			GD.Print($"[UPDATER] Parche OTA cacheado v{savedVer} montado: {ok}");
		}
	}

	private static int LeerVersionPckLocal()
	{
		if (Godot.FileAccess.FileExists(LocalPckVerFile))
		{
			using var f = Godot.FileAccess.Open(LocalPckVerFile, Godot.FileAccess.ModeFlags.Read);
			if (f != null) return (int)f.Get32();
		}
		return DefaultLocalPckVersion;
	}

	private static void GuardarVersionPckLocal(int ver)
	{
		using var f = Godot.FileAccess.Open(LocalPckVerFile, Godot.FileAccess.ModeFlags.Write);
		f?.Store32((uint)ver);
	}

	private async Task VerificarYActualizarAsync()
	{
		try
		{
			using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(4));
			string url = $"{VersionCheckUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
			string json = await _http.GetStringAsync(url, cts.Token).ConfigureAwait(false);
			var info = JsonSerializer.Deserialize<ServerVersionInfo>(json);

			if (info == null)
			{
				MarcarListo("Iniciando La Coromoto...", 100.0f);
				return;
			}

			// 1. Verificar si hay actualización de código binario (EXE/APK)
			if (info.BinVersion > LocalBinVersion)
			{
				bool esAndroid = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);
				string targetUrl = esAndroid ? info.ApkUrl : info.WinUrl;
				if (!string.IsNullOrWhiteSpace(targetUrl))
				{
					lock (_lock)
					{
						_estado = EstadoBoot.RequiereBinario;
						_titulo = $"ACTUALIZACIÓN DISPONIBLE v{info.BinVersionName}";
						_detalle = string.IsNullOrWhiteSpace(info.Changelog)
							? "Hay una nueva compilación lista en el servidor."
							: info.Changelog;
						_urlBinarioPendiente = targetUrl;
					}
					return;
				}
			}

			// 2. Verificar si hay nuevo paquete OTA de mapas/recursos (.pck)
			int localPckVer = Math.Max(LeerVersionPckLocal(), DefaultLocalPckVersion);
			if (info.PckVersion > localPckVer && !string.IsNullOrWhiteSpace(info.PckUrl))
			{
				await DescargarYAplicarPckAsync(info).ConfigureAwait(false);
				return;
			}

			MarcarListo($"Actualizado (v{LocalBinVersionName} · mapa r{localPckVer}). Entrando a La Coromoto...", 100.0f);
		}
		catch (Exception ex)
		{
			TelemetriaLive.Warn("UPDATER", $"Modo offline/sin respuesta del servidor: {ex.GetType().Name}: {ex.Message}");
			// Modo offline o servidor temporalmente inalcanzable: arranca directo con lo local
			MarcarListo("Modo local sin conexión. Cargando La Coromoto...", 100.0f);
		}
	}

	private async Task DescargarYAplicarPckAsync(ServerVersionInfo info)
	{
		lock (_lock)
		{
			_estado = EstadoBoot.DescargandoPck;
			_titulo = $"ACTUALIZANDO MAPAS Y RECURSOS (r{info.PckVersion})";
			_detalle = string.IsNullOrWhiteSpace(info.Changelog) ? "Descargando paquete OTA..." : info.Changelog;
			_progreso = 0.0f;
		}

		string tempPath = ProjectSettings.GlobalizePath("user://maracay_patch.tmp");
		string finalPath = ProjectSettings.GlobalizePath(LocalPckUserPath);

		using var resp = await _http.GetAsync(info.PckUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
		resp.EnsureSuccessStatusCode();

		long totalBytes = resp.Content.Headers.ContentLength ?? -1L;
		long descargados = 0L;

		using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
		using (var dst = new FileStream(tempPath, FileMode.Create, System.IO.FileAccess.Write, FileShare.None, 65536, true))
		{
			byte[] buf = new byte[65536];
			int read;
			while ((read = await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
			{
				await dst.WriteAsync(buf, 0, read).ConfigureAwait(false);
				descargados += read;
				if (totalBytes > 0)
				{
					float pct = (float)(descargados * 100.0 / totalBytes);
					double mbD = descargados / (1024.0 * 1024.0);
					double mbT = totalBytes / (1024.0 * 1024.0);
					lock (_lock)
					{
						_progreso = pct;
						_detalle = $"Descargando parche: {pct:F0}% ({mbD:F1} / {mbT:F1} MB)\n{info.Changelog}";
					}
				}
			}
		}

		if (File.Exists(finalPath)) File.Delete(finalPath);
		File.Move(tempPath, finalPath);

		GuardarVersionPckLocal(info.PckVersion);
		// Montar paquete recién descargado antes de abrir mundo.tscn
		Callable.From(() =>
		{
			bool ok = ProjectSettings.LoadResourcePack(LocalPckUserPath, true);
			GD.Print($"[UPDATER] Parche OTA r{info.PckVersion} aplicado en caliente: {ok}");
			MarcarListo($"¡Actualizado a r{info.PckVersion}! Entrando a Maracay...", 100.0f);
		}).CallDeferred();
	}

	private void MarcarListo(string detalle, float progreso)
	{
		lock (_lock)
		{
			_estado = EstadoBoot.ListoParaEntrar;
			_detalle = detalle;
			_progreso = progreso;
			_cambioPendienteEscena = true;
		}
	}

	public override void _Process(double delta)
	{
		EstadoBoot est;
		string tit, det;
		float prog;
		bool cambiar;

		lock (_lock)
		{
			est = _estado;
			tit = _titulo;
			det = _detalle;
			prog = _progreso;
			cambiar = _cambioPendienteEscena;
		}

		if (_lblTitulo != null) _lblTitulo.Text = tit;
		if (_lblDetalle != null) _lblDetalle.Text = det;
		if (_barra != null)
		{
			_barra.Visible = (est != EstadoBoot.RequiereBinario);
			_barra.Value = est == EstadoBoot.Comprobando ? 25.0 : prog;
		}

		bool reqBin = (est == EstadoBoot.RequiereBinario);
		if (_btnActualizar != null) _btnActualizar.Visible = reqBin;
		if (_btnSaltar != null) _btnSaltar.Visible = reqBin;

		if (cambiar)
		{
			_esperaCambio -= (float)delta;
			if (_esperaCambio <= 0.0f)
			{
				lock (_lock) { _cambioPendienteEscena = false; }
				GetTree().ChangeSceneToFile(TargetMainScene);
			}
		}
	}
}

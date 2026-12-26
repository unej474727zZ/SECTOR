using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

/// <summary>
/// Cola persistente offline -> VPS para capturas georreferenciadas del Visor AR / VR Mixta.
/// - Toma 1 foto JPEG ligera (~45-80 KB) solo cuando el jugador se mueve >= 6m (GPS) o gira >= 25° (IMU)
///   con enfriamiento >= 3.0 s para cuidar bateria y datos.
/// - Si no hay internet, guarda en user://ar_captures_queue/ con tope estricto de 100 MB (FIFO).
/// - Al detectar red, sube automaticamente a http://162.35.32.113/maracay/ar_map/upload y borra el archivo
///   local unicamente tras recibir HTTP 200 OK.
/// </summary>
public partial class ArMapaCapturaCola : Node
{
	public const string UrlUploadVps = "http://162.35.32.113/maracay/ar_map/upload";
	private const string DirCola = "user://ar_captures_queue";
	private const long TopeDiscoBytes = 350L * 1024L * 1024L; // 350 MB maximo offline para recorridos largos en Mapeo Bici HD

	public bool CapturaActiva { get; set; } = true;
	public bool ModoBiciHd { get; set; } = false;
	public int FotosBiciSesion { get; private set; } = 0;
	public int PendientesEnCola { get; private set; } = 0;
	public int SubidasExitosasSesion { get; private set; } = 0;
	public string UltimoEstado { get; private set; } = "LISTO";

	private HttpRequest _http;
	private bool _subiendo = false;
	private bool _subidaEnRam = false;
	private byte[] _ramJpgEnVuelo = null;
	private string _ramMetaEnVuelo = "";
	private string _archivoActualBase = "";
	private float _acumCheckCola = 0.0f;
	private float _cooldownCaptura = 0.0f;
	private long _bytesEstimadosCola = 0L;
	private readonly Queue<string> _basesCache = new();

	// Ultimo punto donde se tomo foto (para filtrar capturas redundantes)
	private bool _tieneUltima = false;
	private double _ultLat = 0.0;
	private double _ultLon = 0.0;
	private float _ultAzimut = 0.0f;
	private Vector2 _ultLocalXZ = Vector2.Zero;

	public override void _Ready()
	{
		Name = "ArMapaCapturaCola";
		AsegurarDirectorio();
		_http = new HttpRequest { Name = "HttpArUpload", Timeout = 12.0 };
		_http.RequestCompleted += AlCompletarSubida;
		AddChild(_http);
		RecontarCola();
	}

	private void AsegurarDirectorio()
	{
		string abs = ProjectSettings.GlobalizePath(DirCola);
		if (!DirAccess.DirExistsAbsolute(abs))
		{
			DirAccess.MakeDirRecursiveAbsolute(abs);
		}
	}

	public void Tick(float dt)
	{
		if (_cooldownCaptura > 0.0f) _cooldownCaptura -= dt;
		_acumCheckCola += dt;
		if (_acumCheckCola >= 6.0f)
		{
			_acumCheckCola = 0.0f;
			if (!_subiendo && PendientesEnCola > 0)
			{
				IntentarSubirSiguiente();
			}
		}
	}

	/// <summary>
	/// Evalua si corresponde tomar una captura ligera (modo normal >=6m / >=25°) o continua manos libres (Modo Bici HD cada 2.0s / 4m).
	/// </summary>
	public bool DebeCapturarAhora(double lat, double lon, bool hasGps, float azimuthDeg, Vector2 localXZ)
	{
		if ((!CapturaActiva && !ModoBiciHd) || _cooldownCaptura > 0.0f) return false;
		if (!_tieneUltima) return true;

		// En Mapeo Bici HD manos libres: dispara automaticamente cada 2.0s (cuando termina el cooldown) sin preocuparse!
		if (ModoBiciHd) return true;

		float dAng = Mathf.Abs(Mathf.Wrap(azimuthDeg - _ultAzimut, -180.0f, 180.0f));
		if (dAng >= 25.0f) return true;

		if (hasGps && (Math.Abs(_ultLat) > 0.001 || Math.Abs(_ultLon) > 0.001))
		{
			double dLatM = (lat - _ultLat) * 110574.0;
			double dLonM = (lon - _ultLon) * 111320.0 * Math.Cos(lat * Math.PI / 180.0);
			double dGps = Math.Sqrt(dLatM * dLatM + dLonM * dLonM);
			if (dGps >= 6.0) return true;
		}
		else if (_ultLocalXZ.DistanceTo(localXZ) >= 6.0f)
		{
			return true;
		}
		return false;
	}

	public void EncolarCaptura(
		byte[] jpegBytes,
		double lat,
		double lon,
		double accuracyM,
		float azimuthDeg,
		float pitchDeg,
		float rollDeg,
		Vector2 localXZ,
		bool vrMode)
	{
		if (jpegBytes == null || jpegBytes.Length < 256) return;
		AsegurarDirectorio();
		AplicarTopeDisco(jpegBytes.Length + 1024);

		string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
		string baseName = $"ar_{stamp}";
		string jpgPath = $"{DirCola}/{baseName}.jpg";
		string metaPath = $"{DirCola}/{baseName}.json";

		var meta = new Dictionary<string, object>
		{
			["lat"] = Math.Round(lat, 7),
			["lon"] = Math.Round(lon, 7),
			["accuracy_m"] = Math.Round(accuracyM, 2),
			["azimuth_deg"] = Math.Round(azimuthDeg, 2),
			["pitch_deg"] = Math.Round(pitchDeg, 2),
			["roll_deg"] = Math.Round(rollDeg, 2),
			["local_x"] = Math.Round(localXZ.X, 2),
			["local_z"] = Math.Round(localXZ.Y, 2),
			["vr_mode"] = vrMode,
			["mode"] = ModoBiciHd ? "bici_hd" : "ar_std",
			["player"] = string.IsNullOrWhiteSpace(AvatarCatalog.PerfilActual?.Nickname) ? "Operador" : AvatarCatalog.PerfilActual.Nickname,
			["device"] = $"{OS.GetName()}-{OS.GetModelName()}",
			["ts_utc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
		};

		string jsonMeta = JsonSerializer.Serialize(meta);
		_tieneUltima = true;
		_ultLat = lat;
		_ultLon = lon;
		_ultAzimut = azimuthDeg;
		_ultLocalXZ = localXZ;
		_cooldownCaptura = ModoBiciHd ? 2.0f : 10.0f;
		if (ModoBiciHd) FotosBiciSesion++;

		// Camino rápido 100% en RAM cuando estamos online y sin cola pendiente (0 escritura/lectura/borrado eMMC en hilo principal!)
		if (!_subiendo && _basesCache.Count == 0 && _http != null)
		{
			string metaLimpia = jsonMeta.Replace("\r", " ").Replace("\n", " ").Trim();
			string[] headers = { "Content-Type: image/jpeg", $"X-Sector5-Meta: {metaLimpia}" };
			_subiendo = true;
			_subidaEnRam = true;
			_ramJpgEnVuelo = jpegBytes;
			_ramMetaEnVuelo = jsonMeta;
			_archivoActualBase = baseName;
			Error err = _http.RequestRaw(UrlUploadVps, headers, HttpClient.Method.Post, jpegBytes);
			if (err == Error.Ok)
			{
				UltimoEstado = $"SUBIENDO_RAM ({jpegBytes.Length / 1024}KB)";
				return;
			}
			_subiendo = false;
			_subidaEnRam = false;
			_ramJpgEnVuelo = null;
			_ramMetaEnVuelo = "";
		}

		GuardarEnColaDisco(baseName, jpegBytes, jsonMeta);
		if (!_subiendo) IntentarSubirSiguiente();
	}

	private void GuardarEnColaDisco(string baseName, byte[] jpegBytes, string jsonMeta)
	{
		if (jpegBytes == null || jpegBytes.Length < 256) return;
		AsegurarDirectorio();
		AplicarTopeDisco(jpegBytes.Length + 1024);
		string jpgPath = $"{DirCola}/{baseName}.jpg";
		string metaPath = $"{DirCola}/{baseName}.json";
		try
		{
			using (var fj = FileAccess.Open(jpgPath, FileAccess.ModeFlags.Write))
			{
				fj?.StoreBuffer(jpegBytes);
			}
			using (var fm = FileAccess.Open(metaPath, FileAccess.ModeFlags.Write))
			{
				fm?.StoreString(jsonMeta);
			}
			_basesCache.Enqueue(baseName);
			_bytesEstimadosCola += jpegBytes.Length + 512L;
			PendientesEnCola = _basesCache.Count;
			UltimoEstado = $"OFFLINE_COLA ({PendientesEnCola})";
		}
		catch (Exception ex)
		{
			UltimoEstado = $"ERR_DISCO: {ex.Message}";
		}
	}

	private List<string> ListarBasesOrdenadas()
	{
		var res = new List<string>();
		string abs = ProjectSettings.GlobalizePath(DirCola);
		using var dir = DirAccess.Open(abs);
		if (dir == null) return res;
		dir.ListDirBegin();
		string fn = dir.GetNext();
		while (!string.IsNullOrEmpty(fn))
		{
			if (!dir.CurrentIsDir() && fn.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
			{
				res.Add(fn.Substring(0, fn.Length - 4));
			}
			fn = dir.GetNext();
		}
		dir.ListDirEnd();
		res.Sort(StringComparer.Ordinal);
		return res;
	}

	private void RecontarCola()
	{
		var bases = ListarBasesOrdenadas();
		_basesCache.Clear();
		long total = 0L;
		foreach (var b in bases)
		{
			_basesCache.Enqueue(b);
			string jp = $"{DirCola}/{b}.jpg";
			if (FileAccess.FileExists(jp))
			{
				using var f = FileAccess.Open(jp, FileAccess.ModeFlags.Read);
				if (f != null) total += (long)f.GetLength() + 512L;
			}
		}
		_bytesEstimadosCola = total;
		PendientesEnCola = _basesCache.Count;
	}

	private void AplicarTopeDisco(long bytesEntrantes)
	{
		if (_bytesEstimadosCola + bytesEntrantes <= TopeDiscoBytes) return;
		var bases = ListarBasesOrdenadas();
		long total = 0;
		var tamanos = new List<(string b, long sz)>(bases.Count);
		foreach (var b in bases)
		{
			long sz = 0;
			string jp = $"{DirCola}/{b}.jpg";
			if (FileAccess.FileExists(jp))
			{
				using var f = FileAccess.Open(jp, FileAccess.ModeFlags.Read);
				if (f != null) sz += (long)f.GetLength();
			}
			total += sz;
			tamanos.Add((b, sz));
		}
		int idx = 0;
		while (total + bytesEntrantes > TopeDiscoBytes && idx < tamanos.Count)
		{
			BorrarPar(tamanos[idx].b);
			total -= tamanos[idx].sz;
			idx++;
		}
		RecontarCola();
	}

	private void BorrarPar(string baseName)
	{
		string absJpg = ProjectSettings.GlobalizePath($"{DirCola}/{baseName}.jpg");
		string absJson = ProjectSettings.GlobalizePath($"{DirCola}/{baseName}.json");
		if (FileAccess.FileExists($"{DirCola}/{baseName}.jpg")) DirAccess.RemoveAbsolute(absJpg);
		if (FileAccess.FileExists($"{DirCola}/{baseName}.json")) DirAccess.RemoveAbsolute(absJson);
	}

	private void IntentarSubirSiguiente()
	{
		if (_subiendo || _http == null) return;
		PendientesEnCola = _basesCache.Count;
		if (_basesCache.Count == 0) return;

		string baseName = _basesCache.Peek();
		string jpgPath = $"{DirCola}/{baseName}.jpg";
		string metaPath = $"{DirCola}/{baseName}.json";
		if (!FileAccess.FileExists(jpgPath))
		{
			_basesCache.Dequeue();
			BorrarPar(baseName);
			PendientesEnCola = _basesCache.Count;
			return;
		}

		byte[] imgBytes = FileAccess.GetFileAsBytes(jpgPath);
		string metaJson = FileAccess.FileExists(metaPath) ? FileAccess.GetFileAsString(metaPath) : "{}";
		if (imgBytes == null || imgBytes.Length < 128)
		{
			_basesCache.Dequeue();
			BorrarPar(baseName);
			PendientesEnCola = _basesCache.Count;
			return;
		}

		// Cabecera limpia en una sola linea ASCII/UTF8
		string metaLimpia = metaJson.Replace("\r", " ").Replace("\n", " ").Trim();
		string[] headers =
		{
			"Content-Type: image/jpeg",
			$"X-Sector5-Meta: {metaLimpia}",
		};

		_subiendo = true;
		_subidaEnRam = false;
		_archivoActualBase = baseName;
		Error err = _http.RequestRaw(UrlUploadVps, headers, HttpClient.Method.Post, imgBytes);
		if (err != Error.Ok)
		{
			_subiendo = false;
			UltimoEstado = "OFFLINE_EN_COLA";
		}
	}

	private void AlCompletarSubida(long result, long responseCode, string[] headers, byte[] body)
	{
		_subiendo = false;
		bool ok = result == (long)HttpRequest.Result.Success && responseCode >= 200 && responseCode < 300;
		if (_subidaEnRam)
		{
			_subidaEnRam = false;
			byte[] jpgTmp = _ramJpgEnVuelo;
			string metaTmp = _ramMetaEnVuelo;
			_ramJpgEnVuelo = null;
			_ramMetaEnVuelo = "";
			if (ok)
			{
				SubidasExitosasSesion++;
				UltimoEstado = $"VPS_OK ({SubidasExitosasSesion})";
			}
			else
			{
				// Sin internet -> persistir en cola offline en disco sin perder la foto
				GuardarEnColaDisco(_archivoActualBase, jpgTmp, metaTmp);
			}
			return;
		}

		if (ok)
		{
			if (_basesCache.Count > 0 && _basesCache.Peek() == _archivoActualBase) _basesCache.Dequeue();
			BorrarPar(_archivoActualBase);
			SubidasExitosasSesion++;
			PendientesEnCola = _basesCache.Count;
			if (PendientesEnCola == 0) _bytesEstimadosCola = 0L;
			UltimoEstado = $"VPS_OK ({SubidasExitosasSesion})";
			if (PendientesEnCola > 0)
			{
				CallDeferred(MethodName.IntentarSubirSiguiente);
			}
		}
		else
		{
			UltimoEstado = $"OFFLINE_COLA ({PendientesEnCola})";
		}
	}
}

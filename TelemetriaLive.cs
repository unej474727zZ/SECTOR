using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Telemetría y logs en vivo multi-plataforma (PC + Android).
/// Envía por HTTP puerto 80 vía Nginx (http://162.35.32.113/maracay/log — nunca bloqueado por operadoras móviles),
/// UDP directo (162.35.32.113:8766) y servidor local PC (127.0.0.1:8765/log)
/// sin bloquear nunca el hilo principal de Godot.
/// También conserva un búfer en memoria y escribe session_live.log (se reinicia en 0 al abrir el juego).
/// </summary>
public partial class TelemetriaLive : Node
{
	private const string LocalHttpEndpoint = "http://127.0.0.1:8765/log";
	private const string VpsHost = "162.35.32.113";
	private const int VpsUdpPort = 8766;
	private const string VpsHttpPort80Endpoint = "http://162.35.32.113/maracay/log";
	private const int MaxHistorial = 400;
	private const int MaxReporteChars = 24000;
	private const long MaxSessionLogBytes = 2 * 1024 * 1024;

	private static readonly System.Net.Http.HttpClient _http = new System.Net.Http.HttpClient
	{
		Timeout = TimeSpan.FromMilliseconds(2500)
	};

	private static readonly UdpClient _udp = new UdpClient();
	private static readonly ConcurrentQueue<string> _cola = new();
	private static readonly ConcurrentQueue<string> _colaArchivo = new();
	private static readonly object _histLock = new();
	private static readonly object _fileLock = new();
	private static readonly Queue<string> _historial = new();
	private static string _sessionLogPath = "";
	private static long _sessionLogBytes = 0;
	private static int _workerActivo = 0;
	private static int _hookRegistrado = 0;
	private static readonly string _deviceTag = $"{OS.GetName()}-{OS.GetUniqueId().GetHashCode():X4}";

	public static void NuevaSesion()
	{
		if (Interlocked.Exchange(ref _hookRegistrado, 1) == 0)
		{
			AppDomain.CurrentDomain.UnhandledException += (_, e) =>
			{
				Error("CRASH", $"UnhandledException: {e.ExceptionObject}");
			};
		}

		try
		{
			string userDir = OS.GetUserDataDir();
			if (!string.IsNullOrWhiteSpace(userDir))
			{
				Directory.CreateDirectory(userDir);
				string path = Path.Combine(userDir, "session_live.log");
				string cab = $"=== SESSION START {DateTime.Now:yyyy-MM-dd HH:mm:ss} | App=v{BootUpdater.LocalBinVersionName} (bin={BootUpdater.LocalBinVersion}, pck=r{BootUpdater.DefaultLocalPckVersion}) | Device={_deviceTag} | Model={OS.GetModelName()} | OS={OS.GetName()} {OS.GetVersion()} ==={System.Environment.NewLine}";
				lock (_fileLock)
				{
					_sessionLogPath = path;
					File.WriteAllText(path, cab, Encoding.UTF8);
					_sessionLogBytes = Encoding.UTF8.GetByteCount(cab);
				}
			}
		}
		catch { }

		Encolar("SESSION_START", "BOOT", $"Inicio de partida en {_deviceTag} | Model={OS.GetModelName()} | OS={OS.GetVersion()}");
	}

	public static void Info(string tag, string msg)
	{
		GD.Print($"[{tag}] {msg}");
		Encolar("INFO", tag, msg);
	}

	public static void Warn(string tag, string msg)
	{
		GD.PushWarning($"[{tag}] {msg}");
		Encolar("WARN", tag, msg);
	}

	public static void Error(string tag, string msg)
	{
		GD.PushError($"[{tag}] {msg}");
		Encolar("ERROR", tag, msg);
	}

	private static void Encolar(string level, string tag, string msg)
	{
		string lineaHist = $"[{DateTime.Now:HH:mm:ss}] [{level}] [{tag}] {msg}";
		lock (_histLock)
		{
			while (_historial.Count >= MaxHistorial)
			{
				_historial.Dequeue();
			}
			_historial.Enqueue(lineaHist);
		}

		if (!string.IsNullOrEmpty(_sessionLogPath) && _colaArchivo.Count < 400)
		{
			_colaArchivo.Enqueue(lineaHist);
		}

		if (_cola.Count > 120) return;
		string payload = JsonSerializer.Serialize(new
		{
			level,
			tag = $"{_deviceTag}:{tag}",
			msg
		});
		_cola.Enqueue(payload);

		if (Interlocked.CompareExchange(ref _workerActivo, 1, 0) == 0)
		{
			_ = Task.Run(ProcesarColaAsync);
		}
	}

	public static (string Texto, int Lineas) GenerarReporteLogs(string resumenExtra = null)
	{
		string[] captura;
		lock (_histLock)
		{
			captura = _historial.ToArray();
		}

		var cab = new StringBuilder();
		cab.AppendLine("=== MARACAY DESTRUCTIBLE LOGS ===");
		cab.AppendLine($"App: v{BootUpdater.LocalBinVersionName} (bin={BootUpdater.LocalBinVersion}, pck=r{BootUpdater.DefaultLocalPckVersion})");
		cab.AppendLine($"Dispositivo: {OS.GetModelName()} | OS: {OS.GetName()} {OS.GetVersion()} | Tag: {_deviceTag}");
		cab.AppendLine($"GPU: {RenderingServer.GetVideoAdapterName()} | FPS: {Engine.GetFramesPerSecond():F0}");
		cab.AppendLine($"Fecha: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
		if (!string.IsNullOrWhiteSpace(resumenExtra))
		{
			cab.AppendLine(resumenExtra);
		}

		var godotLines = new List<string>();
		try
		{
			const string godotLogPath = "user://logs/godot.log";
			if (Godot.FileAccess.FileExists(godotLogPath))
			{
				using var f = Godot.FileAccess.Open(godotLogPath, Godot.FileAccess.ModeFlags.Read);
				if (f != null)
				{
					string raw = f.GetAsText();
					if (!string.IsNullOrEmpty(raw))
					{
						string[] todas = raw.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
						int inicio = Math.Max(0, todas.Length - 25);
						for (int i = inicio; i < todas.Length; i++)
						{
							godotLines.Add($"[GODOT] {todas[i]}");
						}
					}
				}
			}
		}
		catch { }

		var todasLineas = new List<string>(captura.Length + godotLines.Count);
		todasLineas.AddRange(captura);
		if (godotLines.Count > 0)
		{
			todasLineas.Add("--- Últimas líneas godot.log ---");
			todasLineas.AddRange(godotLines);
		}

		var seleccionadas = new List<string>();
		int charsRestantes = Math.Max(1024, MaxReporteChars - cab.Length - 32);
		for (int i = todasLineas.Count - 1; i >= 0; i--)
		{
			string l = todasLineas[i];
			if (l.Length + 1 > charsRestantes && seleccionadas.Count > 0) break;
			seleccionadas.Add(l);
			charsRestantes -= (l.Length + 1);
		}
		seleccionadas.Reverse();

		cab.AppendLine($"--- Eventos ({seleccionadas.Count} líneas) ---");
		foreach (string l in seleccionadas)
		{
			cab.AppendLine(l);
		}

		return (cab.ToString().TrimEnd(), seleccionadas.Count);
	}

	public static int CopiarLogsAlPortapapeles(string resumenExtra = null)
	{
		var (texto, lineas) = GenerarReporteLogs(resumenExtra);
		DisplayServer.ClipboardSet(texto);
		Info("LOGS", $"Logs copiados al portapapeles ({lineas} líneas, {texto.Length} chars)");
		return lineas;
	}

	private static void VolcarColaArchivo()
	{
		if (string.IsNullOrEmpty(_sessionLogPath) || _colaArchivo.IsEmpty) return;
		var lote = new List<string>();
		while (lote.Count < 64 && _colaArchivo.TryDequeue(out string linea))
		{
			lote.Add(linea);
		}
		if (lote.Count == 0) return;
		try
		{
			lock (_fileLock)
			{
				if (_sessionLogBytes >= MaxSessionLogBytes) return;
				File.AppendAllLines(_sessionLogPath, lote, Encoding.UTF8);
				for (int i = 0; i < lote.Count; i++)
				{
					_sessionLogBytes += Encoding.UTF8.GetByteCount(lote[i]) + 2;
				}
			}
		}
		catch { }
	}

	private static async Task ProcesarColaAsync()
	{
		try
		{
			VolcarColaArchivo();
			while (_cola.TryDequeue(out string payload))
			{
				VolcarColaArchivo();
				// 1. HTTP puerto 80 vía Nginx (/maracay/log — pasa cualquier firewall/operadora 4G)
				try
				{
					using var contentVps = new StringContent(payload, Encoding.UTF8, "application/json");
					await _http.PostAsync(VpsHttpPort80Endpoint, contentVps).ConfigureAwait(false);
				}
				catch { }

				// 2. Túnel UDP directo al VPS (respaldo de baja latencia)
				try
				{
					byte[] bytes = Encoding.UTF8.GetBytes(payload);
					await _udp.SendAsync(bytes, bytes.Length, VpsHost, VpsUdpPort).ConfigureAwait(false);
				}
				catch { }

				// 3. Servidor local en PC de desarrollo
				if (OS.HasFeature("editor") || OS.GetName().Equals("Windows", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						using var contentLocal = new StringContent(payload, Encoding.UTF8, "application/json");
						await _http.PostAsync(LocalHttpEndpoint, contentLocal).ConfigureAwait(false);
					}
					catch { }
				}
			}
		}
		finally
		{
			VolcarColaArchivo();
			Interlocked.Exchange(ref _workerActivo, 0);
			if ((!_cola.IsEmpty || !_colaArchivo.IsEmpty) && Interlocked.CompareExchange(ref _workerActivo, 1, 0) == 0)
			{
				_ = Task.Run(ProcesarColaAsync);
			}
		}
	}
}

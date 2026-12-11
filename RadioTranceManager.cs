using Godot;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Radio Trance en Vivo persistente (Autoload):
/// - Reproduce stream PCM (22050 Hz estéreo s16le) desde el VPS http://162.35.32.113/maracay/radio/
/// - Estilo Trance con 6 variaciones (Uplifting, Psytrance/Goa, Progressive, Vocal, Tech/Hard, Classic)
/// - Cero cortes entre Lobby y Mundo, reconexión automática en Wi-Fi / 4G y cero caídas de FPS.
/// </summary>
public partial class RadioTranceManager : Node
{
	public static RadioTranceManager Instancia { get; private set; }

	public sealed class CanalTrance
	{
		public string Id { get; init; }
		public string Nombre { get; init; }
		public Color Color1 { get; init; }
		public Color Color2 { get; init; }
		public string[] Emisoras { get; init; }
	}

	public static readonly IReadOnlyList<CanalTrance> Canales = new[]
	{
		new CanalTrance { Id = "uplifting",   Nombre = "UPLIFTING",   Color1 = new Color(0.05f, 0.88f, 1.00f), Color2 = new Color(0.18f, 0.45f, 1.00f), Emisoras = new[] { "Technolovers Uplifting", "DFM Armin van Buuren", "Play Trance Uplifting" } },
		new CanalTrance { Id = "psytrance",   Nombre = "PSY / GOA",   Color1 = new Color(0.10f, 0.96f, 0.52f), Color2 = new Color(0.05f, 0.78f, 0.85f), Emisoras = new[] { "1.FM BOM Psytrance", "RauteMusik Trance", "Psyndora Goa/Chill" } },
		new CanalTrance { Id = "progressive", Nombre = "PROGRESSIVE", Color1 = new Color(0.54f, 0.44f, 1.00f), Color2 = new Color(0.22f, 0.72f, 1.00f), Emisoras = new[] { "Technolovers Trance", "Joint Radio Beat", "Ganorium Radio" } },
		new CanalTrance { Id = "vocal",       Nombre = "VOCAL TRANCE",Color1 = new Color(1.00f, 0.24f, 0.68f), Color2 = new Color(0.68f, 0.18f, 1.00f), Emisoras = new[] { "Radioparty Vocal", "Radio Caprice Vocal", "Play Trance Uplifting" } },
		new CanalTrance { Id = "hardtrance",  Nombre = "TECH / HARD", Color1 = new Color(1.00f, 0.34f, 0.18f), Color2 = new Color(1.00f, 0.64f, 0.10f), Emisoras = new[] { "Skyline Hard Trance", "ADRN Hard Trance", "Truckers Rave" } },
		new CanalTrance { Id = "classic",     Nombre = "CLASSIC",     Color1 = new Color(1.00f, 0.82f, 0.14f), Color2 = new Color(0.95f, 0.42f, 0.14f), Emisoras = new[] { "Dance Wave!", "Intense Radio 256K", "XDDance Eurotrance" } },
	};

	private const float SampleRate = 22050.0f;
	private const int MaxBufBytes = 264600;
	private const int PrebufBytes = 32768;

	public string CanalActual { get; private set; } = "";
	public int EmisoraIdx { get; private set; } = 0;
	public string EmisoraNombre { get; private set; } = "";
	public string EstadoTexto { get; private set; } = "RADIO APAGADA";
	public float Volumen { get; private set; } = 0.65f;
	public float AudioLevel { get; private set; } = 0.0f;
	public float BeatLevel { get; private set; } = 0.0f;
	public bool EstaSonando => !string.IsNullOrEmpty(CanalActual);

	public event Action<string, string, string> EstadoRadioCambiado;

	private AudioStreamPlayer _player;
	private AudioStreamGeneratorPlayback _playback;
	private readonly object _lock = new();
	private readonly List<byte> _pcmCola = new(MaxBufBytes);
	private CancellationTokenSource _cts;
	private int _sessionId = 0;
	private bool _buffering = true;
	private bool _pendingEmit = false;
	private string _pendingStation = "";
	private string _pendingStatus = "";
	private float _avgEnergy = 0.08f;
	private bool _esHeadless = false;

	private static readonly System.Net.Http.HttpClient _http = new()
	{
		Timeout = TimeSpan.FromMilliseconds(Timeout.Infinite)
	};

	public override void _Ready()
	{
		Instancia = this;
		ProcessMode = ProcessModeEnum.Always;
		_esHeadless = DisplayServer.GetName() == "headless";
		if (_esHeadless) return;

		AvatarCatalog.CargarPerfil();
		Volumen = Mathf.Clamp(AvatarCatalog.PerfilActual.RadioVolumen, 0.0f, 1.0f);

		_player = new AudioStreamPlayer
		{
			Name = "TranceRadioPlayer",
			ProcessMode = ProcessModeEnum.Always,
			Stream = new AudioStreamGenerator
			{
				MixRate = SampleRate,
				BufferLength = 1.6f
			}
		};
		AplicarVolumen();
		AddChild(_player);

		if (!string.IsNullOrEmpty(AvatarCatalog.PerfilActual.RadioCanal))
		{
			ReproducirCanal(AvatarCatalog.PerfilActual.RadioCanal, 0);
		}
	}

	public override void _ExitTree()
	{
		DetenerRadio();
	}

	public static CanalTrance ObtenerCanal(string id)
	{
		foreach (var c in Canales)
		{
			if (c.Id == id) return c;
		}
		return null;
	}

	public void EstablecerVolumen(float v)
	{
		Volumen = Mathf.Clamp(v, 0.0f, 1.0f);
		AvatarCatalog.PerfilActual.RadioVolumen = Volumen;
		AvatarCatalog.GuardarPerfil();
		AplicarVolumen();
		EstadoRadioCambiado?.Invoke(CanalActual, EmisoraNombre, EstadoTexto);
	}

	public void AjustarVolumen(float deltaV) => EstablecerVolumen(Volumen + deltaV);

	private void AplicarVolumen()
	{
		if (_player == null) return;
		_player.VolumeDb = Volumen > 0.005f ? Mathf.LinearToDb(Mathf.Max(Volumen, 0.001f)) : -80.0f;
	}

	public void ReproducirCanal(string canalId, int idx = 0)
	{
		if (_esHeadless) return;
		var info = ObtenerCanal(canalId);
		if (info == null)
		{
			DetenerRadio();
			return;
		}

		CancelarWorker();
		CanalActual = canalId;
		EmisoraIdx = Mathf.PosMod(idx, info.Emisoras.Length);
		EmisoraNombre = info.Emisoras[EmisoraIdx];
		EstadoTexto = $"SINTONIZANDO {info.Nombre}...";
		_buffering = true;

		AvatarCatalog.PerfilActual.RadioCanal = CanalActual;
		AvatarCatalog.GuardarPerfil();

		int mySid;
		lock (_lock)
		{
			_pcmCola.Clear();
			_sessionId++;
			mySid = _sessionId;
			_cts = new CancellationTokenSource();
		}

		if (_player != null)
		{
			if (_player.Playing) _player.Stop();
			_player.Play();
			_playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}

		EstadoRadioCambiado?.Invoke(CanalActual, EmisoraNombre, EstadoTexto);

		var token = _cts.Token;
		_ = Task.Run(() => WorkerStreamAsync(info, EmisoraIdx, mySid, token));
	}

	public void SiguienteEmisora()
	{
		if (string.IsNullOrEmpty(CanalActual))
		{
			ReproducirCanal("uplifting", 0);
			return;
		}
		ReproducirCanal(CanalActual, EmisoraIdx + 1);
	}

	public void SiguienteCanal()
	{
		if (string.IsNullOrEmpty(CanalActual))
		{
			ReproducirCanal(Canales[0].Id, 0);
			return;
		}
		int idx = 0;
		for (int i = 0; i < Canales.Count; i++)
		{
			if (Canales[i].Id == CanalActual)
			{
				idx = (i + 1) % Canales.Count;
				break;
			}
		}
		ReproducirCanal(Canales[idx].Id, 0);
	}

	public void DetenerRadio()
	{
		CancelarWorker();
		CanalActual = "";
		EmisoraNombre = "";
		EstadoTexto = "RADIO APAGADA";
		AudioLevel = 0.0f;
		BeatLevel = 0.0f;
		_buffering = true;

		AvatarCatalog.PerfilActual.RadioCanal = "";
		AvatarCatalog.GuardarPerfil();

		if (_player != null && _player.Playing) _player.Stop();
		_playback = null;
		lock (_lock) _pcmCola.Clear();
		EstadoRadioCambiado?.Invoke(CanalActual, EmisoraNombre, EstadoTexto);
	}

	private void CancelarWorker()
	{
		lock (_lock)
		{
			_sessionId++;
			try { _cts?.Cancel(); } catch { }
			_cts = null;
		}
	}

	private bool EstaCancelado(int mySid, CancellationToken ct)
	{
		if (ct.IsCancellationRequested) return true;
		lock (_lock) return _sessionId != mySid;
	}

	private void SetWorkerStatus(int mySid, string station, string status)
	{
		lock (_lock)
		{
			if (_sessionId == mySid)
			{
				_pendingStation = station;
				_pendingStatus = status;
				_pendingEmit = true;
			}
		}
	}

	private async Task WorkerStreamAsync(CanalTrance canal, int startIdx, int mySid, CancellationToken ct)
	{
		string host = string.IsNullOrWhiteSpace(AvatarCatalog.PerfilActual.HostVps)
			? "162.35.32.113"
			: AvatarCatalog.PerfilActual.HostVps.Trim();
		int curIdx = startIdx;
		int failStreak = 0;
		byte[] buf = new byte[8192];

		while (!EstaCancelado(mySid, ct))
		{
			try
			{
				string url = $"http://{host}/maracay/radio/stream?channel={canal.Id}&idx={curIdx}";
				using var req = new HttpRequestMessage(HttpMethod.Get, url);
				using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
				if (!resp.IsSuccessStatusCode)
				{
					failStreak++;
					if (failStreak >= 2)
					{
						curIdx = (curIdx + 1) % canal.Emisoras.Length;
						failStreak = 0;
					}
					SetWorkerStatus(mySid, "", $"CAMBIANDO SEÑAL {canal.Nombre}...");
					await Task.Delay(1000, ct).ConfigureAwait(false);
					continue;
				}

				string showName = canal.Emisoras[curIdx];
				if (resp.Headers.TryGetValues("X-Radio-Station", out var vals))
				{
					foreach (string v in vals)
					{
						if (!string.IsNullOrWhiteSpace(v)) { showName = v.Trim(); break; }
					}
				}
				SetWorkerStatus(mySid, showName, $"EN VIVO · {canal.Nombre}: {showName}");
				failStreak = 0;

				using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
				while (!EstaCancelado(mySid, ct))
				{
					using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
					readTimeout.CancelAfter(TimeSpan.FromSeconds(10));
					int read = await stream.ReadAsync(buf, 0, buf.Length, readTimeout.Token).ConfigureAwait(false);
					if (read <= 0) break;

					lock (_lock)
					{
						if (_pcmCola.Count + read <= MaxBufBytes)
						{
							for (int i = 0; i < read; i++) _pcmCola.Add(buf[i]);
						}
					}
				}
			}
			catch (OperationCanceledException)
			{
				if (EstaCancelado(mySid, ct)) return;
			}
			catch
			{
				if (EstaCancelado(mySid, ct)) return;
			}

			failStreak++;
			if (failStreak >= 2)
			{
				curIdx = (curIdx + 1) % canal.Emisoras.Length;
				failStreak = 0;
			}
			SetWorkerStatus(mySid, "", $"RECONECTANDO {canal.Nombre}...");
			try { await Task.Delay(900, ct).ConfigureAwait(false); } catch { return; }
		}
	}

	public override void _Process(double delta)
	{
		if (_esHeadless) return;
		float dt = (float)delta;

		if (_pendingEmit)
		{
			string stN, stT;
			lock (_lock)
			{
				stN = _pendingStation;
				stT = _pendingStatus;
				_pendingEmit = false;
			}
			if (!string.IsNullOrEmpty(stN)) EmisoraNombre = stN;
			EstadoTexto = stT;
			EstadoRadioCambiado?.Invoke(CanalActual, EmisoraNombre, EstadoTexto);
		}

		if (string.IsNullOrEmpty(CanalActual))
		{
			AudioLevel = Mathf.Lerp(AudioLevel, 0.0f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
			BeatLevel = Mathf.Lerp(BeatLevel, 0.0f, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
			return;
		}

		if (_player != null && !_player.Playing)
		{
			_player.Play();
			_playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}
		if (_playback == null) return;

		int availFrames = _playback.GetFramesAvailable();
		if (availFrames <= 0)
		{
			BeatLevel = Mathf.Lerp(BeatLevel, 0.0f, Mathf.Clamp(dt * 6.0f, 0.0f, 1.0f));
			return;
		}

		byte[] localChunk = null;
		lock (_lock)
		{
			if (_buffering && _pcmCola.Count >= PrebufBytes) _buffering = false;
			if (!_buffering)
			{
				int maxFrames = Mathf.Min(availFrames, _pcmCola.Count / 4);
				if (maxFrames > 0)
				{
					int nbytes = maxFrames * 4;
					localChunk = _pcmCola.GetRange(0, nbytes).ToArray();
					_pcmCola.RemoveRange(0, nbytes);
				}
			}
		}

		if (localChunk == null || localChunk.Length == 0)
		{
			BeatLevel = Mathf.Lerp(BeatLevel, 0.0f, Mathf.Clamp(dt * 7.0f, 0.0f, 1.0f));
			return;
		}

		int nFrames = localChunk.Length / 4;
		var frames = new Vector2[nFrames];
		const float inv32768 = 1.0f / 32768.0f;
		float energySum = 0.0f;

		for (int i = 0; i < nFrames; i++)
		{
			int off = i * 4;
			short lRaw = (short)(localChunk[off] | (localChunk[off + 1] << 8));
			short rRaw = (short)(localChunk[off + 2] | (localChunk[off + 3] << 8));
			float lf = lRaw * inv32768;
			float rf = rRaw * inv32768;
			frames[i] = new Vector2(lf, rf);
			energySum += (lf * lf + rf * rf) * 0.5f;
		}

		_playback.PushBuffer(frames);

		float rms = Mathf.Sqrt(energySum / Mathf.Max(1, nFrames));
		float normLvl = Mathf.Clamp(rms * 3.1f, 0.0f, 1.0f);
		AudioLevel = Mathf.Lerp(AudioLevel, normLvl, Mathf.Clamp(dt * 16.0f, 0.0f, 1.0f));
		_avgEnergy = Mathf.Lerp(_avgEnergy, Mathf.Max(normLvl, 0.06f), Mathf.Clamp(dt * 2.4f, 0.0f, 1.0f));
		float spike = Mathf.Clamp((normLvl - _avgEnergy * 1.06f) * 3.8f, 0.0f, 1.0f);
		BeatLevel = Mathf.Max(BeatLevel * Mathf.Exp(-dt * 7.5f), spike);
	}
}

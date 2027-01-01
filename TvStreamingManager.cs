using Godot;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Autoload de Smart TV Streaming en Vivo vía VPS (http://<VPS>/maracay/tv/):
/// - Activa streaming SOLO cuando el jugador mira un TV operativo dentro de rango y con línea de vista (0% red/CPU fuera).
/// - Máximo 1 stream activo simultáneo; múltiples TVs del mismo canal (ej. columnas de Minas Grill) comparten la misma ImageTexture.
/// - Video MJPEG decodificado en hilo background (cero tirones de FPS en Intel HD 4600 y Moto G15) + Audio PCM espacial 3D en el TV.
/// - Soporta control en tiempo real de Casa #70 (PlayStation, 3D/Freak, URL libre en vivo, Ruido Cósmico) y compartir a Chat/WhatsApp.
/// </summary>
public partial class TvStreamingManager : Node
{
	public static TvStreamingManager Instancia { get; private set; }

	private const float SampleRate = 22050.0f;
	private const int MaxPcmBytes = 132300;
	private const int PrebufPcmBytes = 16384;

	public string CanalActivo { get; private set; } = "";
	public string ModoCasa70 { get; private set; } = "playstation";
	public string TituloActual { get; private set; } = "En espera";
	public string UrlActual { get; private set; } = "";
	public string EstadoTexto { get; private set; } = "TV EN REPOSO";
	public string SintonizadoPor { get; private set; } = "Sistema";
	public int EspectadoresActuales { get; private set; } = 0;
	public float Volumen { get; private set; } = 0.78f;
	public bool Silenciado { get; private set; } = false;
	public bool EstaTransmitiendo => !string.IsNullOrEmpty(CanalActivo);

	public event Action EstadoTvCambiado;

	private bool _esHeadless = false;
	private double _acumScan = 0.0;
	private double _acumStatus = 0.0;
	private float _tiempoSinVista = 0.0f;
	private TvPantallaLive _tvPrincipalActual;

	private ImageTexture _liveTexture;
	private AudioStreamPlayer3D _audioPlayer3D;
	private AudioStreamGeneratorPlayback _audioPlayback;

	private readonly object _lock = new();
	private readonly Queue<Image> _colaFrames = new(8);
	private const int MaxFramesCola = 6;
	private double _acumRitmoFrame = 0.0;
	private double _intervaloFrameSeg = 1.0 / 24.0;
	private readonly List<byte> _pcmCola = new(MaxPcmBytes);
	private bool _pcmBuffering = true;
	private CancellationTokenSource _cts;
	private int _sessionId = 0;

	private static readonly System.Net.Http.HttpClient _httpStream = new()
	{
		Timeout = TimeSpan.FromMilliseconds(Timeout.Infinite)
	};
	private static readonly System.Net.Http.HttpClient _httpApi = new()
	{
		Timeout = TimeSpan.FromSeconds(14)
	};

	private string BaseTvUrl
	{
		get
		{
			string host = AvatarCatalog.PerfilActual?.HostVps;
			if (string.IsNullOrWhiteSpace(host)) host = "162.35.32.113";
			return $"http://{host.Trim()}/maracay/tv";
		}
	}

	public override void _Ready()
	{
		Instancia = this;
		ProcessMode = ProcessModeEnum.Always;
		_esHeadless = DisplayServer.GetName() == "headless";
		if (_esHeadless) return;

		_audioPlayer3D = new AudioStreamPlayer3D
		{
			Name = "TvAudioSpatial3D",
			MaxDistance = 22.0f,
			UnitSize = 5.5f,
			AttenuationFilterCutoffHz = 12000.0f,
			Stream = new AudioStreamGenerator
			{
				MixRate = SampleRate,
				BufferLength = 1.2f
			}
		};
		AplicarVolumenAudio();
		AddChild(_audioPlayer3D);
	}

	public override void _ExitTree()
	{
		DetenerStream();
	}

	public void EstablecerVolumen(float vol)
	{
		Volumen = Mathf.Clamp(vol, 0.0f, 1.0f);
		if (Volumen > 0.02f) Silenciado = false;
		AplicarVolumenAudio();
		EstadoTvCambiado?.Invoke();
	}

	public void AlternarSilencio()
	{
		Silenciado = !Silenciado;
		AplicarVolumenAudio();
		EstadoTvCambiado?.Invoke();
	}

	private void AplicarVolumenAudio()
	{
		if (_audioPlayer3D == null) return;
		float v = Silenciado ? 0.0f : Volumen;
		_audioPlayer3D.VolumeDb = v > 0.01f ? Mathf.LinearToDb(v) : -80.0f;
	}

	public override void _Process(double delta)
	{
		if (_esHeadless) return;
		float dt = (float)delta;

		// 1. Subir fotogramas decodificados con pacing fluido (jitter buffer de 2-6 frames -> reproduce suave sin tirones ni saltos!)
		Image imgLista = null;
		int enCola = 0;
		lock (_lock)
		{
			enCola = _colaFrames.Count;
			if (enCola > 0)
			{
				_acumRitmoFrame += delta;
				// Si se acumulan >= 4 frames por ráfaga TCP, acelerar ligeramente para mantener baja latencia; si hay 1-3, dosificar parejo!
				double paso = enCola >= 4 ? (_intervaloFrameSeg * 0.55) : (enCola == 1 ? 0.0 : _intervaloFrameSeg * 0.88);
				if (_acumRitmoFrame >= paso)
				{
					_acumRitmoFrame = Math.Min(_acumRitmoFrame - paso, _intervaloFrameSeg);
					imgLista = _colaFrames.Dequeue();
				}
			}
			else
			{
				_acumRitmoFrame = _intervaloFrameSeg;
			}
		}
		if (imgLista != null && !string.IsNullOrEmpty(CanalActivo))
		{
			if (_liveTexture == null || _liveTexture.GetWidth() != imgLista.GetWidth() || _liveTexture.GetHeight() != imgLista.GetHeight())
			{
				_liveTexture = ImageTexture.CreateFromImage(imgLista);
			}
			else
			{
				_liveTexture.Update(imgLista);
			}
			AplicarTexturaATvsDelCanal(CanalActivo, _liveTexture);
		}

		// 2. Alimentar audio PCM 3D al televisor activo
		AlimentarAudioPcm();

		// 3. Evaluar cada 0.25s qué TV está mirando el jugador
		_acumScan += delta;
		if (_acumScan >= 0.25)
		{
			_acumScan = 0.0;
			EvaluarTvVisible(0.25f);
		}

		// 4. Sincronizar título/estado desde VPS cada 4.5s mientras un canal esté activo
		if (!string.IsNullOrEmpty(CanalActivo))
		{
			_acumStatus += delta;
			if (_acumStatus >= 4.5)
			{
				_acumStatus = 0.0;
				_ = ConsultarEstadoAsync(CanalActivo);
			}
		}
	}

	private void EvaluarTvVisible(float stepSec)
	{
		var pantallas = TvPantallaLive.TodasLasPantallas;
		if (pantallas.Count == 0)
		{
			if (!string.IsNullOrEmpty(CanalActivo)) DetenerStream();
			return;
		}

		var cam = GetViewport()?.GetCamera3D();
		if (cam == null || !GodotObject.IsInstanceValid(cam))
		{
			if (!string.IsNullOrEmpty(CanalActivo)) DetenerStream();
			return;
		}

		Vector3 camPos = cam.GlobalPosition;
		Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
		var world3d = cam.GetWorld3D();
		var space = world3d?.DirectSpaceState;

		// Si el jugador está sentado en un sofá/sillón vinculado a un TV operativo, mantener ese TV siempre activo!
		var jugLocal = GetTree()?.CurrentScene?.GetNodeOrNull<Jugador>("Jugador");
		TvPantallaLive tvAsientoVinculado = (jugLocal != null && GodotObject.IsInstanceValid(jugLocal) && jugLocal.EnAsiento)
			? jugLocal.AsientoActual?.TvAsociado
			: null;

		TvPantallaLive mejorTv = null;
		float mejorScore = float.MaxValue;

		for (int i = 0; i < pantallas.Count; i++)
		{
			var tv = pantallas[i];
			if (tv == null || !GodotObject.IsInstanceValid(tv) || !tv.EstaOperativa) continue;
			if (tv.CanalId == "cosmic")
			{
				tv.MostrarRuidoCosmico();
				continue;
			}
			if (tv.EsCasa70 && ModoCasa70 == "cosmic")
			{
				tv.MostrarRuidoCosmico();
				continue;
			}

			Vector3 tvPos = tv.GlobalPosition;
			float dist = camPos.DistanceTo(tvPos);
			if (dist > tv.RangoActivacion) continue;

			bool sentadoViendoEsteTv = tvAsientoVinculado == tv;
			if (!sentadoViendoEsteTv)
			{
				Vector3 toCam = (camPos - tvPos) / Mathf.Max(dist, 0.001f);
				// Debe estar frente a la pantalla (+Z del TV)
				if (tv.DireccionFrontalWorld.Dot(toCam) < 0.08f) continue;

				// Debe estar en el campo de visión (o muy cerca en la misma sala mirando aproximadamente hacia ella)
				bool enVista = cam.IsPositionInFrustum(tvPos) || (dist < 4.8f && camFwd.Dot(-toCam) > 0.20f);
				if (!enVista) continue;

				// Comprobación rápida de línea de vista: solo bloquear si hay una PARED sólida (StaticBody3D),
				// jamás por sofá (AsientoInteractivo), mesita de centro (mueble_bajo_tv), NPCs, jugador ni corotos!
				if (space != null && dist > 3.2f)
				{
					Vector3 finRayo = tvPos + tv.DireccionFrontalWorld * 0.28f;
					var exclLos = new Godot.Collections.Array<Rid>();
					var q = PhysicsRayQueryParameters3D.Create(camPos, finRayo);
					q.CollisionMask = 1;
					bool paredEnMedio = false;
					for (int paso = 0; paso < 4; paso++)
					{
						q.Exclude = exclLos;
						var hit = space.IntersectRay(q);
						if (hit.Count == 0) break;
						var hitObj = hit["collider"].AsGodotObject();
						if (hitObj is Node nHit && (nHit is AsientoInteractivo || nHit.HasMeta("asiento_interactivo") || nHit.HasMeta("mueble_bajo_tv") || nHit is CorotoReactivo))
						{
							if (hitObj is CollisionObject3D coH) exclLos.Add(coH.GetRid());
							q.From = hit["position"].AsVector3() + (finRayo - camPos).Normalized() * 0.08f;
							continue;
						}
						if (hitObj is StaticBody3D)
						{
							Vector3 hp = hit["position"].AsVector3();
							if (hp.DistanceTo(tvPos) > 1.35f) paredEnMedio = true;
						}
						break;
					}
					if (paredEnMedio) continue;
				}
			}

			float score = dist - (tv.EsCasa70 ? 2.5f : 0.0f) - (sentadoViendoEsteTv ? 8.0f : 0.0f);
			if (score < mejorScore)
			{
				mejorScore = score;
				mejorTv = tv;
			}
		}

		if (mejorTv != null)
		{
			_tiempoSinVista = 0.0f;
			_tvPrincipalActual = mejorTv;
			if (_audioPlayer3D != null && GodotObject.IsInstanceValid(_audioPlayer3D))
			{
				_audioPlayer3D.GlobalPosition = mejorTv.GlobalPosition;
			}

			if (CanalActivo != mejorTv.CanalId)
			{
				IniciarStreamCanal(mejorTv.CanalId);
			}
			else if (_liveTexture != null)
			{
				AplicarTexturaATvsDelCanal(CanalActivo, _liveTexture);
			}
		}
		else if (!string.IsNullOrEmpty(CanalActivo))
		{
			_tiempoSinVista += stepSec;
			if (_tiempoSinVista >= 4.5f)
			{
				DetenerStream();
			}
		}
	}

	private void AplicarTexturaATvsDelCanal(string canalId, ImageTexture tex)
	{
		var pantallas = TvPantallaLive.TodasLasPantallas;
		for (int i = 0; i < pantallas.Count; i++)
		{
			var tv = pantallas[i];
			if (tv == null || !GodotObject.IsInstanceValid(tv)) continue;
			if (tv.EstaOperativa && tv.CanalId == canalId && !(tv.EsCasa70 && ModoCasa70 == "cosmic"))
			{
				tv.AplicarTexturaEnVivo(tex);
			}
			else if (tv.EstaReproduciendo)
			{
				tv.MostrarRuidoCosmico();
			}
		}
	}

	private void IniciarStreamCanal(string canalId)
	{
		DetenerStream();
		if (string.IsNullOrWhiteSpace(canalId) || canalId == "cosmic") return;

		CanalActivo = canalId.Trim().ToLowerInvariant();
		EstadoTexto = $"SINTONIZANDO {CanalActivo.ToUpperInvariant()}...";
		_liveTexture = null;
		_acumStatus = 0.0;

		int mySid;
		CancellationToken ct;
		lock (_lock)
		{
			_sessionId++;
			mySid = _sessionId;
			_colaFrames.Clear();
			_acumRitmoFrame = _intervaloFrameSeg;
			_pcmCola.Clear();
			_pcmBuffering = true;
			_cts = new CancellationTokenSource();
			ct = _cts.Token;
		}

		if (_audioPlayer3D != null && GodotObject.IsInstanceValid(_audioPlayer3D))
		{
			if (_audioPlayer3D.Playing) _audioPlayer3D.Stop();
			_audioPlayer3D.Play();
			_audioPlayback = _audioPlayer3D.GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}

		EstadoTvCambiado?.Invoke();
		string baseUrl = BaseTvUrl;
		string ch = CanalActivo;
		_ = Task.Run(() => WorkerVideoAsync(baseUrl, ch, mySid, ct));
		_ = Task.Run(() => WorkerAudioAsync(baseUrl, ch, mySid, ct));
		_ = ConsultarEstadoAsync(ch);
	}

	public void DetenerStream()
	{
		lock (_lock)
		{
			_sessionId++;
			try { _cts?.Cancel(); } catch { }
			_cts = null;
			_colaFrames.Clear();
			_pcmCola.Clear();
			_pcmBuffering = true;
		}

		CanalActivo = "";
		_tvPrincipalActual = null;
		_liveTexture = null;
		_tiempoSinVista = 0.0f;
		EstadoTexto = "TV EN REPOSO";

		if (_audioPlayer3D != null && GodotObject.IsInstanceValid(_audioPlayer3D) && _audioPlayer3D.Playing)
		{
			_audioPlayer3D.Stop();
		}
		_audioPlayback = null;

		var pantallas = TvPantallaLive.TodasLasPantallas;
		for (int i = 0; i < pantallas.Count; i++)
		{
			var tv = pantallas[i];
			if (tv != null && GodotObject.IsInstanceValid(tv) && tv.EstaReproduciendo)
			{
				tv.MostrarRuidoCosmico();
			}
		}

		EstadoTvCambiado?.Invoke();
	}

	private bool EstaCancelado(int mySid, CancellationToken ct)
	{
		if (ct.IsCancellationRequested) return true;
		lock (_lock) return _sessionId != mySid;
	}

	private async Task WorkerVideoAsync(string baseUrl, string canal, int mySid, CancellationToken ct)
	{
		byte[] readBuf = new byte[16384];
		byte[] acc = new byte[262144];
		int accLen = 0;

		while (!EstaCancelado(mySid, ct))
		{
			try
			{
				accLen = 0;
				using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/video?ch={Uri.EscapeDataString(canal)}");
				using var resp = await _httpStream.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
				if (!resp.IsSuccessStatusCode)
				{
					await Task.Delay(1500, ct).ConfigureAwait(false);
					continue;
				}

				using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
				while (!EstaCancelado(mySid, ct))
				{
					using var readTo = CancellationTokenSource.CreateLinkedTokenSource(ct);
					readTo.CancelAfter(TimeSpan.FromSeconds(22));
					int n = await stream.ReadAsync(readBuf, 0, readBuf.Length, readTo.Token).ConfigureAwait(false);
					if (n <= 0) break;

					if (accLen + n > acc.Length)
					{
						int newCap = Math.Max(acc.Length * 2, accLen + n);
						if (newCap > 1024 * 1024) { accLen = 0; }
						else Array.Resize(ref acc, newCap);
					}
					Buffer.BlockCopy(readBuf, 0, acc, accLen, n);
					accLen += n;

					// Extraer frames JPEG (FFD8 .. FFD9) sin copias byte-a-byte lentas
					int cursor = 0;
					while (cursor < accLen - 1)
					{
						int soi = BuscarMarcadorArr(acc, cursor, accLen, 0xFF, 0xD8);
						if (soi < 0)
						{
							cursor = Math.Max(0, accLen - 1);
							break;
						}
						int eoi = BuscarMarcadorArr(acc, soi + 2, accLen, 0xFF, 0xD9);
						if (eoi < 0)
						{
							cursor = soi;
							break;
						}

						int frameLen = (eoi + 2) - soi;
						cursor = eoi + 2;

						if (frameLen >= 128)
						{
							byte[] jpg = new byte[frameLen];
							Buffer.BlockCopy(acc, soi, jpg, 0, frameLen);
							var img = new Image();
							if (img.LoadJpgFromBuffer(jpg) == Error.Ok)
							{
								lock (_lock)
								{
									if (_sessionId == mySid)
									{
										while (_colaFrames.Count >= MaxFramesCola) _colaFrames.Dequeue();
										_colaFrames.Enqueue(img);
									}
								}
							}
						}
					}

					if (cursor > 0)
					{
						int rem = accLen - cursor;
						if (rem > 0) Buffer.BlockCopy(acc, cursor, acc, 0, rem);
						accLen = rem;
					}
					if (accLen > 512 * 1024) accLen = 0;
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

			try { await Task.Delay(1200, ct).ConfigureAwait(false); } catch { return; }
		}
	}

	private static int BuscarMarcadorArr(byte[] buf, int start, int len, byte b0, byte b1)
	{
		int lim = len - 1;
		for (int i = start; i < lim; i++)
		{
			if (buf[i] == b0 && buf[i + 1] == b1) return i;
		}
		return -1;
	}

	private async Task WorkerAudioAsync(string baseUrl, string canal, int mySid, CancellationToken ct)
	{
		byte[] buf = new byte[4096];
		while (!EstaCancelado(mySid, ct))
		{
			try
			{
				using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/audio?ch={Uri.EscapeDataString(canal)}");
				using var resp = await _httpStream.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
				if (!resp.IsSuccessStatusCode)
				{
					await Task.Delay(1500, ct).ConfigureAwait(false);
					continue;
				}
				using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
				while (!EstaCancelado(mySid, ct))
				{
					using var readTo = CancellationTokenSource.CreateLinkedTokenSource(ct);
					readTo.CancelAfter(TimeSpan.FromSeconds(22));
					int n = await stream.ReadAsync(buf, 0, buf.Length, readTo.Token).ConfigureAwait(false);
					if (n <= 0) break;

					lock (_lock)
					{
						if (_sessionId != mySid) return;
						if (_pcmCola.Count + n <= MaxPcmBytes)
						{
							for (int i = 0; i < n; i++) _pcmCola.Add(buf[i]);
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
			try { await Task.Delay(1200, ct).ConfigureAwait(false); } catch { return; }
		}
	}

	private void AlimentarAudioPcm()
	{
		if (string.IsNullOrEmpty(CanalActivo) || _audioPlayer3D == null) return;
		if (!_audioPlayer3D.Playing)
		{
			_audioPlayer3D.Play();
			_audioPlayback = _audioPlayer3D.GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}
		if (_audioPlayback == null) return;

		int avail = _audioPlayback.GetFramesAvailable();
		if (avail <= 0) return;

		byte[] chunk = null;
		lock (_lock)
		{
			if (_pcmBuffering && _pcmCola.Count >= PrebufPcmBytes) _pcmBuffering = false;
			if (!_pcmBuffering)
			{
				int maxFrames = Mathf.Min(avail, _pcmCola.Count / 2); // mono s16le = 2 bytes/frame
				if (maxFrames > 0)
				{
					int nbytes = maxFrames * 2;
					chunk = _pcmCola.GetRange(0, nbytes).ToArray();
					_pcmCola.RemoveRange(0, nbytes);
				}
			}
		}

		if (chunk == null || chunk.Length < 2) return;
		int nFrames = chunk.Length / 2;
		var frames = new Vector2[nFrames];
		const float inv = 1.0f / 32768.0f;
		for (int i = 0; i < nFrames; i++)
		{
			short raw = (short)(chunk[i * 2] | (chunk[i * 2 + 1] << 8));
			float sample = raw * inv;
			frames[i] = new Vector2(sample, sample);
		}
		_audioPlayback.PushBuffer(frames);
	}

	public void RefrescarEstadoCasa70()
	{
		_ = ConsultarEstadoAsync("casa70");
	}

	private async Task ConsultarEstadoAsync(string canal)
	{
		try
		{
			string json = await _httpApi.GetStringAsync($"{BaseTvUrl}/status?ch={Uri.EscapeDataString(canal)}").ConfigureAwait(false);
			using var doc = JsonDocument.Parse(json);
			if (!doc.RootElement.TryGetProperty("channel", out var chEl)) return;

			string mode = chEl.TryGetProperty("mode", out var mEl) ? mEl.GetString() ?? "" : "";
			string state = chEl.TryGetProperty("state", out var sEl) ? sEl.GetString() ?? "" : "";
			string title = chEl.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "" : "";
			string url = chEl.TryGetProperty("url", out var uEl) ? uEl.GetString() ?? "" : "";
			string tunedBy = chEl.TryGetProperty("tuned_by", out var bEl) ? bEl.GetString() ?? "" : "";
			int viewers = chEl.TryGetProperty("viewers", out var vEl) ? vEl.GetInt32() : 0;
			int fpsSrv = chEl.TryGetProperty("fps", out var fEl) ? fEl.GetInt32() : 24;

			Callable.From(() =>
			{
				if (fpsSrv >= 8 && fpsSrv <= 60) _intervaloFrameSeg = 1.0 / fpsSrv;
				if (canal == "casa70")
				{
					ModoCasa70 = string.IsNullOrEmpty(mode) ? ModoCasa70 : mode;
					if (ModoCasa70 == "cosmic" && CanalActivo == "casa70")
					{
						DetenerStream();
					}
				}
				if (canal == CanalActivo || canal == "casa70")
				{
					TituloActual = string.IsNullOrEmpty(title) ? "TV en Vivo" : title;
					UrlActual = url ?? "";
					SintonizadoPor = string.IsNullOrEmpty(tunedBy) ? "Sistema" : tunedBy;
					EspectadoresActuales = viewers;
					EstadoTexto = state switch
					{
						"playing" => $"EN VIVO · {TituloActual}",
						"tuning" => "SINTONIZANDO SEÑAL...",
						"cosmic" => "RUIDO CÓSMICO (SIN SEÑAL)",
						"error" => $"SIN SEÑAL ({TituloActual})",
						_ => "TV EN REPOSO"
					};
					EstadoTvCambiado?.Invoke();
				}
			}).CallDeferred();
		}
		catch
		{
			// Silencioso en fallo transitorio de red
		}
	}

	public async Task<(bool ok, string msg)> SintonizarCasa70Async(string mode, string url = "")
	{
		try
		{
			string sender = AvatarCatalog.ObtenerNombreVisibleLocal();
			string payload = JsonSerializer.Serialize(new
			{
				mode = mode ?? "url",
				url = url ?? "",
				sender
			});
			using var content = new StringContent(payload, Encoding.UTF8, "application/json");
			using var resp = await _httpApi.PostAsync($"{BaseTvUrl}/casa70/tune", content).ConfigureAwait(false);
			string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
			using var doc = JsonDocument.Parse(body);
			bool ok = doc.RootElement.TryGetProperty("ok", out var okEl) && okEl.GetBoolean();
			string msg = doc.RootElement.TryGetProperty("message", out var msgEl) ? msgEl.GetString() ?? "" : "";

			Callable.From(() =>
			{
				if (ok)
				{
					ModoCasa70 = (mode ?? "url").ToLowerInvariant();
					if (!string.IsNullOrWhiteSpace(url)) UrlActual = url.Trim();
					if (ModoCasa70 == "cosmic")
					{
						if (CanalActivo == "casa70") DetenerStream();
						EstadoTexto = "RUIDO CÓSMICO (CASA #70)";
					}
					else
					{
						EstadoTexto = "SINTONIZANDO CASA #70...";
						if (CanalActivo == "casa70")
						{
							lock (_lock) { _pcmCola.Clear(); _pcmBuffering = true; }
						}
					}
					EstadoTvCambiado?.Invoke();
					_ = ConsultarEstadoAsync("casa70");
				}
			}).CallDeferred();

			return (ok, ok ? "Canal actualizado en Smart TV Casa #70" : (string.IsNullOrEmpty(msg) ? "Error al sintonizar" : msg));
		}
		catch (Exception ex)
		{
			return (false, $"Error conectando al VPS: {ex.Message}");
		}
	}

	public async Task<bool> SiguienteVideoAsync(string canal = "casa70")
	{
		try
		{
			string payload = JsonSerializer.Serialize(new { ch = canal });
			using var content = new StringContent(payload, Encoding.UTF8, "application/json");
			using var resp = await _httpApi.PostAsync($"{BaseTvUrl}/next", content).ConfigureAwait(false);
			if (resp.IsSuccessStatusCode)
			{
				_ = ConsultarEstadoAsync(canal);
				return true;
			}
		}
		catch { }
		return false;
	}

	public void CompartirActualEnChat(string sala = "global")
	{
		string link = UrlActual;
		string tit = string.IsNullOrWhiteSpace(TituloActual) ? "Smart TV Casa #70" : TituloActual;
		string txt = !string.IsNullOrWhiteSpace(link)
			? $"📺 [TV CASA #70] {tit} — {link}"
			: $"📺 [TV CASA #70] Viendo ahora: {tit}";
		ChatSocialManager.Instancia?.EnviarTexto(sala, txt);
	}

	public void CompartirEnWhatsApp(string titulo, string url)
	{
		string tit = string.IsNullOrWhiteSpace(titulo) ? "Sector 5 Smart TV" : titulo.Trim();
		string msg = !string.IsNullOrWhiteSpace(url)
			? $"📺 Mira lo que estoy viendo en Sector 5 (Maracay Destructible): {tit}\n{url.Trim()}"
			: $"📺 Viendo en mi Smart TV de Casa #70 (Sector 5): {tit}";
		string waUrl = "https://wa.me/?text=" + Uri.EscapeDataString(msg);
		OS.ShellOpen(waUrl);
	}
}

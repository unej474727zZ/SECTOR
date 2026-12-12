using Godot;
using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Autoload de Voz en Vivo Push-to-Talk (PC + Android) y Grabador de Notas de Voz:
/// - Captura por micrófono (bus dedicado "MicCapture" silenciado -> cero eco local).
/// - Resampling a 16 kHz mono + códec IMA-ADPCM puro en C# (~8 KB/s únicamente al hablar).
/// - Canal Proximidad 3D (0) y Radio Global (1) vía RedMultijugador (ENet UDP Unreliable).
/// - Grabación de notas de voz (.wav 16 kHz mono) para el Chat Multimedia VPS.
/// - Manejo seguro de permisos RECORD_AUDIO en Android y PCs sin micrófono.
/// </summary>
public partial class VozLiveManager : Node
{
	public static VozLiveManager Instancia { get; private set; }

	public const int VoiceSampleRate = 16000;
	public const int FrameSamples = 640; // 40 ms @ 16 kHz -> 324 bytes IMA-ADPCM
	private const int MaxVoiceNoteSeconds = 60;
	private const string BusMicName = "MicCapture";

	public bool MicHabilitado { get; private set; } = true;
	public bool CanalGlobal { get; private set; } = false;
	public bool SilenciarRecepcion { get; private set; } = false;
	public float VolumenRecepcion { get; private set; } = 1.0f;
	public bool PttActivo { get; private set; } = false;
	public bool ProbandoLobby { get; private set; } = false;
	public bool GrabandoNotaVoz { get; private set; } = false;
	public float NivelMic { get; private set; } = 0.0f;
	public string EstadoTexto { get; private set; } = "Micrófono listo";
	public bool CapturaActiva => _micPlayer != null && _micPlayer.Playing && _capture != null;
	public float DuracionNotaSeg => _notaSamples.Count / (float)VoiceSampleRate;

	public event Action EstadoVozCambiado;

	private bool _esHeadless = false;
	private bool _esAndroid = false;
	private int _busIdx = -1;
	private AudioEffectCapture _capture;
	private AudioStreamPlayer _micPlayer;
	private bool _permisoSolicitado = false;
	private int _seq = 0;

	// Resampler lineal continuo desde AudioServer.GetMixRate() hacia 16 kHz
	private double _resamplePhase = 0.0;
	private readonly List<short> _pcmCola = new(2048);
	private readonly List<short> _notaSamples = new();
	private readonly HashSet<long> _peersSilenciados = new();

	// Tablas estándar IMA-ADPCM
	private static readonly int[] IndexTable =
	{
		-1, -1, -1, -1, 2, 4, 6, 8,
		-1, -1, -1, -1, 2, 4, 6, 8
	};

	private static readonly int[] StepTable =
	{
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
		19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
		50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
		130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
		337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
		876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
		2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
		5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
		15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
	};

	public override void _Ready()
	{
		Instancia = this;
		ProcessMode = ProcessModeEnum.Always;
		_esHeadless = DisplayServer.GetName() == "headless";
		_esAndroid = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);
		if (_esHeadless) return;

		AvatarCatalog.CargarPerfil();
		MicHabilitado = AvatarCatalog.PerfilActual.MicHabilitado;
		CanalGlobal = AvatarCatalog.PerfilActual.VozGlobal;
		VolumenRecepcion = Mathf.Clamp(AvatarCatalog.PerfilActual.VozVolumen, 0.0f, 1.5f);

		ConfigurarBusCaptura();
		if (MicHabilitado)
		{
			AplicarDispositivoEntrada(AvatarCatalog.PerfilActual.MicDispositivo, guardar: false);
			IntentarIniciarCaptura(solicitarPermisoAndroid: false);
		}
		else
		{
			EstadoTexto = "Micrófono desactivado";
		}
	}

	private void ConfigurarBusCaptura()
	{
		try
		{
			_busIdx = AudioServer.GetBusIndex(BusMicName);
			if (_busIdx < 0)
			{
				_busIdx = AudioServer.BusCount;
				AudioServer.AddBus(_busIdx);
				AudioServer.SetBusName(_busIdx, BusMicName);
			}
			AudioServer.SetBusMute(_busIdx, true);

			_capture = null;
			int effCount = AudioServer.GetBusEffectCount(_busIdx);
			for (int i = 0; i < effCount; i++)
			{
				if (AudioServer.GetBusEffect(_busIdx, i) is AudioEffectCapture existing)
				{
					_capture = existing;
					break;
				}
			}
			if (_capture == null)
			{
				_capture = new AudioEffectCapture { BufferLength = 0.25f };
				AudioServer.AddBusEffect(_busIdx, _capture);
			}

			_micPlayer = new AudioStreamPlayer
			{
				Name = "MicStreamPlayer",
				Bus = BusMicName,
				ProcessMode = ProcessModeEnum.Always,
				Stream = new AudioStreamMicrophone()
			};
			AddChild(_micPlayer);
		}
		catch (Exception ex)
		{
			EstadoTexto = $"Audio mic no disponible: {ex.Message}";
			TelemetriaLive.Warn("VOZ", $"Error configurando bus MicCapture: {ex.Message}");
		}
	}

	public bool TienePermisoMicrofonoAndroid()
	{
		if (!_esAndroid) return true;
		try
		{
			string[] granted = OS.GetGrantedPermissions();
			foreach (string p in granted)
			{
				if (p.Contains("RECORD_AUDIO", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		catch { }
		return false;
	}

	public string[] ObtenerDispositivosEntrada()
	{
		if (_esHeadless) return Array.Empty<string>();
		try
		{
			string[] list = AudioServer.GetInputDeviceList();
			return list ?? Array.Empty<string>();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	public void AplicarDispositivoEntrada(string nombre, bool guardar = true)
	{
		if (_esHeadless || _esAndroid) return;
		try
		{
			string[] devs = ObtenerDispositivosEntrada();
			if (devs.Length == 0)
			{
				EstadoTexto = "Sin micrófono detectado en PC";
				return;
			}
			string elegido = "Default";
			foreach (string d in devs)
			{
				if (d.Equals(nombre, StringComparison.OrdinalIgnoreCase))
				{
					elegido = d;
					break;
				}
			}
			AudioServer.InputDevice = elegido;
			if (guardar)
			{
				AvatarCatalog.PerfilActual.MicDispositivo = elegido;
				AvatarCatalog.GuardarPerfil();
			}
			EstadoTexto = $"Mic: {elegido}";
			EstadoVozCambiado?.Invoke();
		}
		catch (Exception ex)
		{
			TelemetriaLive.Warn("VOZ", $"No se pudo asignar dispositivo mic '{nombre}': {ex.Message}");
		}
	}

	public void EstablecerMicHabilitado(bool habilitado, bool solicitarPermisoAndroid = true)
	{
		MicHabilitado = habilitado;
		AvatarCatalog.PerfilActual.MicHabilitado = habilitado;
		AvatarCatalog.GuardarPerfil();

		if (habilitado)
		{
			IntentarIniciarCaptura(solicitarPermisoAndroid);
		}
		else
		{
			PttActivo = false;
			ProbandoLobby = false;
			NivelMic = 0.0f;
			if (_micPlayer != null && _micPlayer.Playing) _micPlayer.Stop();
			EstadoTexto = "Micrófono desactivado";
		}
		EstadoVozCambiado?.Invoke();
	}

	public bool IntentarIniciarCaptura(bool solicitarPermisoAndroid = true)
	{
		if (_esHeadless || _micPlayer == null) return false;

		if (_esAndroid && !TienePermisoMicrofonoAndroid())
		{
			if (solicitarPermisoAndroid)
			{
				_permisoSolicitado = true;
				try { OS.RequestPermissions(); } catch { }
				EstadoTexto = "Acepta el permiso de micrófono en Android";
				TelemetriaLive.Info("VOZ", "Solicitando permiso RECORD_AUDIO en Android...");
			}
			else
			{
				EstadoTexto = "Toca MIC / PROBAR para autorizar micrófono";
			}
			EstadoVozCambiado?.Invoke();
			return false;
		}

		try
		{
			if (!_esAndroid)
			{
				string[] devs = ObtenerDispositivosEntrada();
				bool tieneMicReal = false;
				foreach (string d in devs)
				{
					if (!string.IsNullOrWhiteSpace(d) && !d.Equals("Default", StringComparison.OrdinalIgnoreCase))
					{
						tieneMicReal = true;
						break;
					}
				}
				if (!tieneMicReal)
				{
					EstadoTexto = "Sin micrófono conectado (solo escucha)";
					EstadoVozCambiado?.Invoke();
					return false;
				}
			}

			if (!_micPlayer.Playing)
			{
				_micPlayer.Stream = new AudioStreamMicrophone();
				_micPlayer.Play();
				_capture?.ClearBuffer();
			}
			EstadoTexto = _esAndroid ? "Micrófono Android listo" : $"Mic listo ({AudioServer.InputDevice})";
			EstadoVozCambiado?.Invoke();
			return true;
		}
		catch (Exception ex)
		{
			EstadoTexto = $"Mic no disponible: {ex.Message}";
			TelemetriaLive.Warn("VOZ", $"Error iniciando captura mic: {ex.Message}");
			EstadoVozCambiado?.Invoke();
			return false;
		}
	}

	public void AlternarCanalVoz()
	{
		CanalGlobal = !CanalGlobal;
		AvatarCatalog.PerfilActual.VozGlobal = CanalGlobal;
		AvatarCatalog.GuardarPerfil();
		TelemetriaLive.Info("VOZ", $"Canal voz cambiado a: {(CanalGlobal ? "RADIO GLOBAL" : "PROXIMIDAD 3D")}");
		EstadoVozCambiado?.Invoke();
	}

	public void EstablecerCanalGlobal(bool global)
	{
		if (CanalGlobal == global) return;
		CanalGlobal = global;
		AvatarCatalog.PerfilActual.VozGlobal = CanalGlobal;
		AvatarCatalog.GuardarPerfil();
		EstadoVozCambiado?.Invoke();
	}

	public void AlternarSilenciarRecepcion()
	{
		SilenciarRecepcion = !SilenciarRecepcion;
		EstadoVozCambiado?.Invoke();
	}

	public bool EstaPeerSilenciado(long peerId) => SilenciarRecepcion || _peersSilenciados.Contains(peerId);

	public void AlternarSilenciarPeer(long peerId)
	{
		if (!_peersSilenciados.Add(peerId))
		{
			_peersSilenciados.Remove(peerId);
		}
		EstadoVozCambiado?.Invoke();
	}

	public void EstablecerPruebaLobby(bool probando)
	{
		ProbandoLobby = probando;
		if (probando)
		{
			if (!MicHabilitado) EstablecerMicHabilitado(true, true);
			else IntentarIniciarCaptura(true);
		}
		else if (!PttActivo && !GrabandoNotaVoz)
		{
			NivelMic = 0.0f;
		}
		EstadoVozCambiado?.Invoke();
	}

	public void EstablecerPttPresionado(bool presionado)
	{
		if (presionado == PttActivo) return;
		if (presionado)
		{
			if (!MicHabilitado)
			{
				EstablecerMicHabilitado(true, true);
			}
			else if (!CapturaActiva)
			{
				IntentarIniciarCaptura(true);
			}
			if (!CapturaActiva)
			{
				PttActivo = false;
				return;
			}
			_capture?.ClearBuffer();
			_pcmCola.Clear();
			PttActivo = true;
		}
		else
		{
			PttActivo = false;
			if (!ProbandoLobby && !GrabandoNotaVoz) NivelMic = 0.0f;
			_pcmCola.Clear();
		}
		EstadoVozCambiado?.Invoke();
	}

	public bool IniciarGrabacionNotaVoz()
	{
		if (_esHeadless) return false;
		if (!MicHabilitado) EstablecerMicHabilitado(true, true);
		else if (!CapturaActiva) IntentarIniciarCaptura(true);
		if (!CapturaActiva) return false;

		_capture?.ClearBuffer();
		_notaSamples.Clear();
		GrabandoNotaVoz = true;
		EstadoVozCambiado?.Invoke();
		TelemetriaLive.Info("VOZ", "Grabación de nota de voz iniciada");
		return true;
	}

	public byte[] DetenerGrabacionNotaVozWav()
	{
		GrabandoNotaVoz = false;
		if (!PttActivo && !ProbandoLobby) NivelMic = 0.0f;
		EstadoVozCambiado?.Invoke();

		if (_notaSamples.Count < VoiceSampleRate / 5) // < 0.2s
		{
			_notaSamples.Clear();
			return Array.Empty<byte>();
		}

		short[] pcm = _notaSamples.ToArray();
		_notaSamples.Clear();
		return ConstruirWav16kMono(pcm);
	}

	public void CancelarGrabacionNotaVoz()
	{
		GrabandoNotaVoz = false;
		_notaSamples.Clear();
		if (!PttActivo && !ProbandoLobby) NivelMic = 0.0f;
		EstadoVozCambiado?.Invoke();
	}

	public override void _Process(double delta)
	{
		if (_esHeadless || _capture == null) return;

		// Si el usuario acaba de aceptar el permiso Android, activar captura automáticamente
		if (_esAndroid && _permisoSolicitado && MicHabilitado && !CapturaActiva && TienePermisoMicrofonoAndroid())
		{
			_permisoSolicitado = false;
			IntentarIniciarCaptura(false);
		}

		if (!CapturaActiva) return;

		int disponibles = _capture.GetFramesAvailable();
		if (disponibles <= 0)
		{
			if (!PttActivo && !ProbandoLobby && !GrabandoNotaVoz)
			{
				NivelMic = Mathf.MoveToward(NivelMic, 0.0f, (float)delta * 4.0f);
			}
			return;
		}

		bool necesitamosMuestras = PttActivo || ProbandoLobby || GrabandoNotaVoz;
		if (!necesitamosMuestras)
		{
			_capture.ClearBuffer();
			return;
		}
		Vector2[] frames = _capture.GetBuffer(Mathf.Min(disponibles, 4096));
		if (frames == null || frames.Length == 0)
		{
			return;
		}

		double mixRate = AudioServer.GetMixRate();
		if (mixRate < 8000.0) mixRate = 48000.0;
		double step = mixRate / VoiceSampleRate;

		double sumSq = 0.0;
		int countIn = frames.Length;
		for (int i = 0; i < countIn; i++)
		{
			float m = (frames[i].X + frames[i].Y) * 0.5f;
			sumSq += m * m;
		}
		float rms = Mathf.Sqrt((float)(sumSq / Math.Max(1, countIn)));
		NivelMic = Mathf.Lerp(NivelMic, Mathf.Clamp(rms * 5.2f, 0.0f, 1.0f), 0.35f);

		// Resampling lineal a 16 kHz mono
		while (_resamplePhase < countIn)
		{
			int i0 = (int)_resamplePhase;
			int i1 = Math.Min(i0 + 1, countIn - 1);
			float frac = (float)(_resamplePhase - i0);
			float s0 = (frames[i0].X + frames[i0].Y) * 0.5f;
			float s1 = (frames[i1].X + frames[i1].Y) * 0.5f;
			float sample = Mathf.Clamp((s0 + (s1 - s0) * frac) * 1.35f, -1.0f, 1.0f);
			short s16 = (short)Mathf.Clamp((int)(sample * 32767.0f), -32768, 32767);

			if (PttActivo) _pcmCola.Add(s16);
			if (GrabandoNotaVoz && _notaSamples.Count < VoiceSampleRate * MaxVoiceNoteSeconds)
			{
				_notaSamples.Add(s16);
			}

			_resamplePhase += step;
		}
		_resamplePhase -= countIn;
		if (_resamplePhase < 0.0) _resamplePhase = 0.0;

		if (PttActivo && _pcmCola.Count >= FrameSamples)
		{
			while (_pcmCola.Count >= FrameSamples)
			{
				short[] bloque = new short[FrameSamples];
				_pcmCola.CopyTo(0, bloque, 0, FrameSamples);
				_pcmCola.RemoveRange(0, FrameSamples);

				byte[] adpcm = CodificarImaAdpcm(bloque);
				byte canal = CanalGlobal ? (byte)1 : (byte)0;
				RedMultijugador.Instancia?.EnviarPaqueteVoz(adpcm, canal, _seq++);
			}
		}
	}

	public static byte[] CodificarImaAdpcm(short[] pcm)
	{
		int n = pcm.Length;
		if (n == 0) return Array.Empty<byte>();

		int predictor = pcm[0];
		int index = 0;
		byte[] outBuf = new byte[4 + ((n + 1) / 2)];
		outBuf[0] = (byte)(predictor & 0xFF);
		outBuf[1] = (byte)((predictor >> 8) & 0xFF);
		outBuf[2] = (byte)index;
		outBuf[3] = 0;

		int outPos = 4;
		bool high = false;
		byte currentByte = 0;

		for (int i = 0; i < n; i++)
		{
			int diff = pcm[i] - predictor;
			int sign = 0;
			if (diff < 0)
			{
				sign = 8;
				diff = -diff;
			}

			int step = StepTable[index];
			int delta = 0;
			int vpdiff = step >> 3;

			if (diff >= step) { delta |= 4; diff -= step; vpdiff += step; }
			step >>= 1;
			if (diff >= step) { delta |= 2; diff -= step; vpdiff += step; }
			step >>= 1;
			if (diff >= step) { delta |= 1; vpdiff += step; }

			if (sign != 0) predictor -= vpdiff;
			else predictor += vpdiff;
			predictor = Math.Clamp(predictor, -32768, 32767);

			int nibble = delta | sign;
			index = Math.Clamp(index + IndexTable[nibble], 0, 88);

			if (!high)
			{
				currentByte = (byte)(nibble & 0x0F);
				high = true;
			}
			else
			{
				outBuf[outPos++] = (byte)(currentByte | ((nibble & 0x0F) << 4));
				high = false;
			}
		}
		if (high && outPos < outBuf.Length)
		{
			outBuf[outPos] = currentByte;
		}
		return outBuf;
	}

	public static float[] DecodificarImaAdpcm(byte[] packet)
	{
		if (packet == null || packet.Length < 5) return Array.Empty<float>();

		int predictor = (short)(packet[0] | (packet[1] << 8));
		int index = Math.Clamp((int)packet[2], 0, 88);
		int payloadBytes = packet.Length - 4;
		float[] samples = new float[payloadBytes * 2];
		int sIdx = 0;

		for (int i = 4; i < packet.Length; i++)
		{
			byte b = packet[i];
			for (int half = 0; half < 2; half++)
			{
				int nibble = half == 0 ? (b & 0x0F) : ((b >> 4) & 0x0F);
				int step = StepTable[index];
				int vpdiff = step >> 3;
				if ((nibble & 4) != 0) vpdiff += step;
				if ((nibble & 2) != 0) vpdiff += (step >> 1);
				if ((nibble & 1) != 0) vpdiff += (step >> 2);

				if ((nibble & 8) != 0) predictor -= vpdiff;
				else predictor += vpdiff;
				predictor = Math.Clamp(predictor, -32768, 32767);

				index = Math.Clamp(index + IndexTable[nibble], 0, 88);
				samples[sIdx++] = predictor / 32768.0f;
			}
		}
		return samples;
	}

	private static byte[] ConstruirWav16kMono(short[] pcm)
	{
		int dataBytes = pcm.Length * 2;
		using var ms = new MemoryStream(44 + dataBytes);
		using var bw = new BinaryWriter(ms);
		bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
		bw.Write(36 + dataBytes);
		bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
		bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
		bw.Write(16);
		bw.Write((short)1); // PCM
		bw.Write((short)1); // Mono
		bw.Write(VoiceSampleRate);
		bw.Write(VoiceSampleRate * 2);
		bw.Write((short)2);
		bw.Write((short)16);
		bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
		bw.Write(dataBytes);
		for (int i = 0; i < pcm.Length; i++)
		{
			bw.Write(pcm[i]);
		}
		return ms.ToArray();
	}
}

using Godot;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Autoload de red multijugador (ENet UDP) con soporte simultáneo para:
/// - Juego Solo (offline)
/// - Host LAN en Teléfono o PC (+ anuncio automático UDP Broadcast en puerto 7781)
/// - Cliente LAN (descubrimiento automático o IP manual)
/// - Cliente / Servidor Dedicado VPS (--server --port=7780 en Linux --headless)
/// </summary>
public partial class RedMultijugador : Node
{
	public static RedMultijugador Instancia { get; private set; }

	public const int PuertoJuegoDefault = 7780;
	public const int PuertoDiscoveryLan = 7781;
	public const int MaxJugadoresSala = 12;

	public const ushort FlagCorriendo = 1 << 0;
	public const ushort FlagEnSuelo = 1 << 1;
	public const ushort FlagMuerto = 1 << 2;
	public const ushort FlagEnDron = 1 << 3;
	public const ushort FlagEnMoto = 1 << 4;
	public const ushort FlagEnTanque = 1 << 5;
	public const ushort FlagSatelite = 1 << 6;
	public const ushort FlagSentado = 1 << 7;
	public const ushort FlagProne = 1 << 8;

	public enum ModoRed
	{
		Solo,
		HostLan,
		ClienteLan,
		ClienteVps,
		ServidorDedicado
	}

	public sealed class SalaLanInfo
	{
		[JsonPropertyName("app")] public string App { get; set; }
		[JsonPropertyName("sala")] public string Sala { get; set; }
		[JsonPropertyName("puerto")] public int Puerto { get; set; }
		[JsonPropertyName("jugadores")] public int Jugadores { get; set; }
		[JsonPropertyName("max")] public int Max { get; set; }
		[JsonPropertyName("ver")] public int Ver { get; set; }
		[JsonIgnore] public string Ip { get; set; }
		[JsonIgnore] public double UltimoVistoSeg { get; set; }
	}

	private sealed class PerfilPeer
	{
		public long PeerId;
		public string Nombre;
		public int AvatarId;
		public byte ArmaId;
	}

	public ModoRed ModoActual { get; private set; } = ModoRed.Solo;
	public bool EsMultijugadorActivo => ModoActual != ModoRed.Solo;
	public bool EsServidor => Multiplayer.MultiplayerPeer != null && Multiplayer.IsServer();
	public int TotalJugadoresConectados => _perfiles.Count + (ModoActual == ModoRed.ServidorDedicado ? 0 : 1);

	private sealed class MotoSyncInfo
	{
		public int MotoNetId;
		public long DuenoPeerId;
		public Vector3 Pos;
		public float Yaw;
		public float Salud;
		public bool Ocupada;
		public bool Destruida;
		public bool Tumbada;
		public bool EnFuego;
	}

	public event Action SalasLanActualizadas;
	public event Action<string, bool> EstadoConexionCambiado; // mensaje, conectadoOk
	public event Action<long, float, long> DanoRecibidoParaJugadorLocal;
	public event Action<int, long, string> MotoRobadaPorOtro;
	public event Action<Vector3, Vector3, string, string> DisparoRemotoDetectado;

	// ===== Sincronización Misión 04 · FRANCO (Online FFA / Travesía + Acuerdo de Clima) =====
	public bool SalaEnModoFranco { get; private set; } = false;
	public event Action<long, int, int, int, int, bool> FrancoVotoRecibido;
	public event Action<int, int, int, int> FrancoPartidaIniciada;
	public event Action<long, long, string> FrancoBajaRecibida;
	public event Action<long, string> FrancoVictoriaRecibida;

	public void EstablecerSalaModoFranco(bool activa)
	{
		SalaEnModoFranco = activa;
		if (EsServidor && Conectado())
		{
			Rpc(MethodName.RpcFrancoAnunciarSala, activa);
		}
	}

	public List<(long PeerId, string Nombre)> ObtenerListaParticipantesSala()
	{
		var res = new List<(long PeerId, string Nombre)>();
		if (ModoActual != ModoRed.ServidorDedicado)
		{
			long miId = Multiplayer?.MultiplayerPeer != null ? Multiplayer.GetUniqueId() : 1;
			string miNom = string.IsNullOrWhiteSpace(AvatarCatalog.NombreEnPartida) ? "Tú" : AvatarCatalog.NombreEnPartida;
			res.Add((miId, miNom));
		}
		foreach (var kv in _perfiles)
		{
			if (res.Exists(x => x.PeerId == kv.Key)) continue;
			string nom = string.IsNullOrWhiteSpace(kv.Value?.Nombre) ? $"Operador_{kv.Key}" : kv.Value.Nombre;
			res.Add((kv.Key, nom));
		}
		return res;
	}

	public void NotificarFrancoVoto(int submodo, int climaPreset, int npcCount, int tiempoSeg, bool listo)
	{
		if (!Conectado()) return;
		long miId = Multiplayer.GetUniqueId();
		Rpc(MethodName.RpcFrancoVotoConfig, miId, submodo, climaPreset, npcCount, tiempoSeg, listo);
	}

	public void NotificarFrancoIniciarPartida(int submodo, int climaPreset, int semillaRuta, int tiempoSeg)
	{
		if (!Conectado()) return;
		Rpc(MethodName.RpcFrancoIniciarPartida, submodo, climaPreset, semillaRuta, tiempoSeg);
	}

	public void NotificarFrancoBaja(long victimaPeer, long atacantePeer, string motivo)
	{
		if (!Conectado()) return;
		Rpc(MethodName.RpcFrancoEventoBaja, victimaPeer, atacantePeer, motivo ?? "");
	}

	public void NotificarFrancoVictoria(long ganadorPeer, string motivo)
	{
		if (!Conectado()) return;
		Rpc(MethodName.RpcFrancoVictoria, ganadorPeer, motivo ?? "");
	}

	public IReadOnlyDictionary<long, JugadorRemoto> ObtenerRemotos() => _remotos;

	public bool IntentarObtenerPosicionPeer(long peerId, out Vector3 pos, out string nombre)
	{
		if (_remotos.TryGetValue(peerId, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			pos = rem.GlobalPosition + Vector3.Up * 1.2f;
			nombre = string.IsNullOrWhiteSpace(rem.Nickname) ? $"player_{peerId}" : rem.Nickname;
			return true;
		}
		pos = Vector3.Zero;
		nombre = _perfiles.TryGetValue(peerId, out var perf) ? perf.Nombre : $"player_{peerId}";
		return false;
	}

	private readonly Dictionary<long, PerfilPeer> _perfiles = new();
	private readonly Dictionary<long, JugadorRemoto> _remotos = new();
	private readonly Dictionary<string, SalaLanInfo> _salasLan = new();
	private readonly List<(Vector3 pos, Vector3 normal)> _historialC4 = new();
	private readonly Dictionary<int, MotoSyncInfo> _motosRed = new();
	private int _nextMotoNetId = 1;

	private Mundo _mundo;
	private Jugador _jugadorLocal;
	private GestorDestruccion _gestor;
	private bool _esHeadless = false;

	// Discovery UDP LAN
	private PacketPeerUdp _udpBroadcaster;
	private PacketPeerUdp _udpListener;
	private double _acumBroadcast = 0.0;
	private double _acumLimpiezaSalas = 0.0;
	private double _acumEnvioEstado = 0.0;
	private int _puertoActivo = PuertoJuegoDefault;

	public override void _Ready()
	{
		Instancia = this;
		_esHeadless = DisplayServer.GetName() == "headless" || TieneArg("--server");
		AvatarCatalog.CargarPerfil();

		Multiplayer.PeerConnected += OnPeerConnected;
		Multiplayer.PeerDisconnected += OnPeerDisconnected;
		Multiplayer.ConnectedToServer += OnConnectedToServer;
		Multiplayer.ConnectionFailed += OnConnectionFailed;
		Multiplayer.ServerDisconnected += OnServerDisconnected;

		if (_esHeadless)
		{
			int puerto = ParsearPuertoArgs(PuertoJuegoDefault);
			IniciarServidorDedicado(puerto);
		}
	}

	private static bool TieneArg(string flag)
	{
		foreach (string a in OS.GetCmdlineArgs())
			if (a.Equals(flag, StringComparison.OrdinalIgnoreCase)) return true;
		foreach (string a in OS.GetCmdlineUserArgs())
			if (a.Equals(flag, StringComparison.OrdinalIgnoreCase)) return true;
		return false;
	}

	private static int ParsearPuertoArgs(int defPort)
	{
		foreach (string a in OS.GetCmdlineUserArgs())
		{
			if (a.StartsWith("--port=", StringComparison.OrdinalIgnoreCase) &&
				int.TryParse(a.Substring(7), out int p) && p > 0 && p <= 65535)
				return p;
		}
		foreach (string a in OS.GetCmdlineArgs())
		{
			if (a.StartsWith("--port=", StringComparison.OrdinalIgnoreCase) &&
				int.TryParse(a.Substring(7), out int p) && p > 0 && p <= 65535)
				return p;
		}
		return defPort;
	}

	public void IniciarSolo()
	{
		Desconectar();
		ModoActual = ModoRed.Solo;
		EstadoConexionCambiado?.Invoke("Modo Solo listo.", true);
	}

	public bool CrearHostLan(int puerto = PuertoJuegoDefault)
	{
		Desconectar();
		var peer = new ENetMultiplayerPeer();
		Error err = peer.CreateServer(puerto, MaxJugadoresSala);
		if (err != Error.Ok)
		{
			EstadoConexionCambiado?.Invoke($"No se pudo abrir sala en puerto {puerto}: {err}", false);
			return false;
		}
		Multiplayer.MultiplayerPeer = peer;
		_puertoActivo = puerto;
		ModoActual = ModoRed.HostLan;
		string hostNombre = AsignarNombreDisponibleEnSala(AvatarCatalog.ObtenerNombreSolicitado(), 1);
		AvatarCatalog.NombreEnPartida = hostNombre;
		_perfiles[1] = new PerfilPeer
		{
			PeerId = 1,
			Nombre = hostNombre,
			AvatarId = AvatarCatalog.PerfilActual.AvatarId,
			ArmaId = 0
		};
		IniciarBroadcasterLan();
		GD.Print($"[RED] Sala LAN creada en UDP :{puerto} como {hostNombre}");
		EstadoConexionCambiado?.Invoke($"Sala LAN activa en puerto {puerto} ({hostNombre}).", true);
		return true;
	}

	public bool IniciarServidorDedicado(int puerto = PuertoJuegoDefault)
	{
		Desconectar();
		var peer = new ENetMultiplayerPeer();
		Error err = peer.CreateServer(puerto, MaxJugadoresSala);
		if (err != Error.Ok)
		{
			GD.PushError($"[RED] Servidor dedicado falló en puerto {puerto}: {err}");
			return false;
		}
		Multiplayer.MultiplayerPeer = peer;
		_puertoActivo = puerto;
		ModoActual = ModoRed.ServidorDedicado;
		GD.Print($"[RED] Servidor dedicado ENet escuchando en UDP {puerto}");
		return true;
	}

	public bool UnirseAServidor(string host, int puerto, bool esVps)
	{
		Desconectar();
		if (string.IsNullOrWhiteSpace(host))
		{
			EstadoConexionCambiado?.Invoke("IP o servidor inválido.", false);
			return false;
		}
		var peer = new ENetMultiplayerPeer();
		Error err = peer.CreateClient(host.Trim(), puerto);
		if (err != Error.Ok)
		{
			EstadoConexionCambiado?.Invoke($"Error al iniciar conexión a {host}:{puerto}: {err}", false);
			return false;
		}
		Multiplayer.MultiplayerPeer = peer;
		_puertoActivo = puerto;
		ModoActual = esVps ? ModoRed.ClienteVps : ModoRed.ClienteLan;
		EstadoConexionCambiado?.Invoke($"Conectando a {host}:{puerto}...", false);
		return true;
	}

	public void Desconectar()
	{
		DetenerDiscoveryLan();
		if (Multiplayer.MultiplayerPeer != null)
		{
			Multiplayer.MultiplayerPeer.Close();
			Multiplayer.MultiplayerPeer = null;
		}
		LimpiarRemotos();
		_perfiles.Clear();
		_historialC4.Clear();
		_motosRed.Clear();
		ModoActual = ModoRed.Solo;
	}

	public void IniciarEscuchaLan()
	{
		if (_udpListener != null) return;
		var udp = new PacketPeerUdp();
		Error err = udp.Bind(PuertoDiscoveryLan);
		if (err == Error.Ok)
		{
			_udpListener = udp;
		}
	}

	public void DetenerEscuchaLan()
	{
		if (_udpListener != null)
		{
			_udpListener.Close();
			_udpListener = null;
		}
	}

	private void IniciarBroadcasterLan()
	{
		DetenerBroadcasterLan();
		var udp = new PacketPeerUdp();
		udp.SetBroadcastEnabled(true);
		udp.SetDestAddress("255.255.255.255", PuertoDiscoveryLan);
		_udpBroadcaster = udp;
	}

	private void DetenerBroadcasterLan()
	{
		if (_udpBroadcaster != null)
		{
			_udpBroadcaster.Close();
			_udpBroadcaster = null;
		}
	}

	private void DetenerDiscoveryLan()
	{
		DetenerBroadcasterLan();
		DetenerEscuchaLan();
	}

	public IReadOnlyList<SalaLanInfo> ObtenerSalasLan()
	{
		return new List<SalaLanInfo>(_salasLan.Values);
	}

	public void VincularMundo(Mundo mundo, Jugador jugador, GestorDestruccion gestor)
	{
		_mundo = mundo;
		_jugadorLocal = jugador;
		_gestor = gestor;
		LimpiarRemotos();

		if (!EsMultijugadorActivo) return;
		foreach (var kv in _perfiles)
		{
			SpawnearRemoto(kv.Key, kv.Value);
		}
		if (!_esHeadless)
		{
			foreach (var ms in _motosRed.Values)
			{
				if (!ms.Destruida) AplicarMotoRedEnMundo(ms);
			}
		}
	}

	private void LimpiarRemotos()
	{
		foreach (var kv in _remotos)
		{
			if (kv.Value != null && GodotObject.IsInstanceValid(kv.Value))
			{
				kv.Value.QueueFree();
			}
		}
		_remotos.Clear();
	}

	private void SpawnearRemoto(long peerId, PerfilPeer perfil)
	{
		if (_mundo == null || peerId == Multiplayer.GetUniqueId()) return;
		if (_remotos.TryGetValue(peerId, out var existente) && GodotObject.IsInstanceValid(existente))
		{
			existente.ActualizarPerfil(perfil.Nombre, perfil.AvatarId);
			return;
		}
		var rem = new JugadorRemoto();
		rem.Configurar(peerId, perfil.Nombre, perfil.AvatarId, _esHeadless);
		_mundo.AddChild(rem);
		_remotos[peerId] = rem;
	}

	public override void _Process(double delta)
	{
		if (ModoActual == ModoRed.HostLan && _udpBroadcaster != null)
		{
			_acumBroadcast += delta;
			if (_acumBroadcast >= 1.0)
			{
				_acumBroadcast = 0.0;
				var info = new SalaLanInfo
				{
					App = "sector5",
					Sala = $"Sala de {AvatarCatalog.ObtenerNombreVisibleLocal()}",
					Puerto = _puertoActivo,
					Jugadores = TotalJugadoresConectados,
					Max = MaxJugadoresSala,
					Ver = BootUpdater.LocalBinVersion
				};
				byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(info));
				_udpBroadcaster.PutPacket(bytes);
			}
		}

		if (_udpListener != null)
		{
			bool cambio = false;
			while (_udpListener.GetAvailablePacketCount() > 0)
			{
				byte[] pkt = _udpListener.GetPacket();
				string ip = _udpListener.GetPacketIP();
				try
				{
					var info = JsonSerializer.Deserialize<SalaLanInfo>(Encoding.UTF8.GetString(pkt));
					if (info != null && info.App == "sector5")
					{
						info.Ip = ip;
						info.UltimoVistoSeg = Time.GetTicksMsec() / 1000.0;
						string key = $"{ip}:{info.Puerto}";
						_salasLan[key] = info;
						cambio = true;
					}
				}
				catch { }
			}

			_acumLimpiezaSalas += delta;
			if (_acumLimpiezaSalas >= 1.5)
			{
				_acumLimpiezaSalas = 0.0;
				double ahora = Time.GetTicksMsec() / 1000.0;
				var expiradas = new List<string>();
				foreach (var kv in _salasLan)
				{
					if (ahora - kv.Value.UltimoVistoSeg > 4.5) expiradas.Add(kv.Key);
				}
				foreach (var k in expiradas)
				{
					_salasLan.Remove(k);
					cambio = true;
				}
			}
			if (cambio) SalasLanActualizadas?.Invoke();
		}
	}

	public void EnviarEstadoJugadorLocal(double delta, Vector3 pos, float yaw, float pitch, Vector2 velLocal, byte armaId, ushort flags)
	{
		if (!EsMultijugadorActivo || Multiplayer.MultiplayerPeer == null) return;
		if (Multiplayer.MultiplayerPeer.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Connected) return;

		_acumEnvioEstado += delta;
		if (_acumEnvioEstado < 0.05) return; // 20 Hz
		_acumEnvioEstado = 0.0;

		Rpc(MethodName.RpcEstadoJugador, pos, yaw, pitch, velLocal, armaId, flags);
	}

	public void NotificarDisparoFusil(Vector3 origen, Vector3 dir, float dano = 28.0f, float alcance = 220.0f, bool esPesado = false)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionDisparoFusil, origen, dir, dano, alcance, esPesado);
	}
	public void NotificarLlamarada(Vector3 origen, Vector3 dir)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionLlamarada, origen, dir);
	}
	public void NotificarMotosierra(Vector3 origen, Vector3 dir)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionMotosierra, origen, dir);
	}
	public void NotificarAtaqueMelee(Vector3 origen, Vector3 dir, bool esPalanca, int comboIdx)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionMelee, origen, dir, esPalanca, comboIdx);
	}
	public void NotificarDisparoRpg(Vector3 origen, Vector3 dir)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionRpg, origen, dir);
	}
	public void NotificarDisparoAtgm(Vector3 origen, Vector3 dir, Vector3 objetivo)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionAtgm, origen, dir, objetivo);
	}
	public void NotificarAtaqueSatelite(Vector3 objetivo)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionAtaqueSatelite, objetivo);
	}
	public void NotificarPlantarC4(Vector3 hitPos, Vector3 hitNormal, bool enSuelo)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionPlantarC4, hitPos, hitNormal, enSuelo);
	}
	public void NotificarDetonarC4()
	{
		if (Conectado()) Rpc(MethodName.RpcAccionDetonarC4);
	}
	public void NotificarLanzarGranada(Vector3 origen, Vector3 dir, bool esAntitanque)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionLanzarGranada, origen, dir, esAntitanque);
	}
	public void NotificarRecarga()
	{
		if (Conectado()) Rpc(MethodName.RpcAccionRecargar);
	}
	public void NotificarAccionKungFu(string anim, float dur)
	{
		if (Conectado()) Rpc(MethodName.RpcAccionKungFu, anim, dur);
	}
	public void NotificarDanoAPeer(long objetivoPeerId, float dano)
	{
		if (Conectado()) RpcId(objetivoPeerId, MethodName.RpcRecibirDanoDesdePeer, dano, Multiplayer.GetUniqueId());
	}

	public void EnviarPaqueteVoz(byte[] adpcm, byte canal, int seq)
	{
		if (adpcm == null || adpcm.Length == 0 || !Conectado()) return;
		Rpc(MethodName.RpcPaqueteVoz, adpcm, canal, seq);
	}

	public void SincronizarNombreOficialLocal(string nombreOficial)
	{
		if (string.IsNullOrWhiteSpace(nombreOficial)) return;
		AvatarCatalog.NombreEnPartida = nombreOficial.Trim();
		if (Conectado() && ModoActual != ModoRed.ServidorDedicado)
		{
			var p = AvatarCatalog.PerfilActual;
			Rpc(MethodName.RpcRegistrarPerfil, AvatarCatalog.NombreEnPartida, p.AvatarId, (byte)0);
		}
	}

	public int GenerarMotoNetId()
	{
		long uid = Multiplayer.MultiplayerPeer != null ? Multiplayer.GetUniqueId() : 1;
		int baseId = (int)((Math.Abs(uid) % 20000) * 1000) + (_nextMotoNetId++ % 999);
		return Math.Max(1, baseId);
	}

	public void NotificarMotoEstado(int motoNetId, long duenoPeerId, Vector3 pos, float yaw, float salud, bool ocupada, bool destruida, bool tumbada, bool enFuego, bool confiable)
	{
		if (!Conectado() || motoNetId <= 0) return;
		_motosRed[motoNetId] = new MotoSyncInfo
		{
			MotoNetId = motoNetId,
			DuenoPeerId = duenoPeerId,
			Pos = pos,
			Yaw = yaw,
			Salud = salud,
			Ocupada = ocupada,
			Destruida = destruida,
			Tumbada = tumbada,
			EnFuego = enFuego
		};
		if (confiable)
			Rpc(MethodName.RpcSincronizarMotoConfiable, motoNetId, duenoPeerId, pos, yaw, salud, ocupada, destruida, tumbada, enFuego);
		else
			Rpc(MethodName.RpcSincronizarMotoRapido, motoNetId, duenoPeerId, pos, yaw, salud, ocupada, destruida, tumbada, enFuego);
	}

	public void NotificarRoboMoto(int motoNetId, float saludActual)
	{
		if (!Conectado() || motoNetId <= 0) return;
		long nuevoDueno = Multiplayer.GetUniqueId();
		string nombreLadron = AvatarCatalog.ObtenerNombreVisibleLocal();
		if (_motosRed.TryGetValue(motoNetId, out var ms))
		{
			ms.DuenoPeerId = nuevoDueno;
			ms.Salud = saludActual;
		}
		Rpc(MethodName.RpcReclamarMotoRobada, motoNetId, nuevoDueno, nombreLadron, saludActual);
	}

	public void NotificarRemoverMoto(int motoNetId)
	{
		if (motoNetId <= 0) return;
		_motosRed.Remove(motoNetId);
		if (Conectado()) Rpc(MethodName.RpcRemoverMotoDeMundo, motoNetId);
	}

	private string AsignarNombreDisponibleEnSala(string deseado, long peerId)
	{
		var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var kv in _perfiles)
		{
			if (kv.Key != peerId && !string.IsNullOrWhiteSpace(kv.Value.Nombre))
			{
				usados.Add(kv.Value.Nombre.Trim());
			}
		}

		string clean = (deseado ?? "").Trim();
		if (clean.Length > 20) clean = clean.Substring(0, 20);
		bool esAuto = string.IsNullOrWhiteSpace(clean) ||
					  clean.Equals("Operador", StringComparison.OrdinalIgnoreCase) ||
					  clean.Equals("AUTO", StringComparison.OrdinalIgnoreCase);

		if (esAuto)
		{
			int n = 1;
			while (true)
			{
				string cand = $"player_{n:D2}";
				if (!usados.Contains(cand)) return cand;
				n++;
			}
		}

		if (!usados.Contains(clean)) return clean;

		int suf = 2;
		while (true)
		{
			string baseStr = clean.Length > 16 ? clean.Substring(0, 16) : clean;
			string cand = $"{baseStr}_{suf}";
			if (!usados.Contains(cand)) return cand;
			suf++;
		}
	}

	private bool Conectado()
	{
		return EsMultijugadorActivo &&
			   Multiplayer.MultiplayerPeer != null &&
			   Multiplayer.MultiplayerPeer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected;
	}

	// ---- Eventos de conexión ENet ----
	private void OnPeerConnected(long id)
	{
		GD.Print($"[RED] Peer conectado: {id}");
		if (ModoActual != ModoRed.ServidorDedicado)
		{
			var p = AvatarCatalog.PerfilActual;
			string reqName = string.IsNullOrWhiteSpace(AvatarCatalog.ObtenerNombreSolicitado())
				? (EsServidor ? AvatarCatalog.NombreEnPartida : "")
				: AvatarCatalog.ObtenerNombreSolicitado();
			RpcId(id, MethodName.RpcRegistrarPerfil, reqName, p.AvatarId, (byte)0);
		}
		if (EsServidor)
		{
			// Reenviar perfiles ya conectados al nuevo jugador (clave para servidor dedicado VPS)
			foreach (var kv in _perfiles)
			{
				if (kv.Key != id)
				{
					RpcId(id, MethodName.RpcConfirmarPerfilPeer, kv.Key, kv.Value.Nombre, kv.Value.AvatarId, kv.Value.ArmaId);
				}
			}
			// Enviar C4 plantados actuales al nuevo jugador
			foreach (var c4 in _historialC4)
			{
				RpcId(id, MethodName.RpcSincronizarC4Existente, c4.pos, c4.normal);
			}
			// Enviar motos activas en el mundo al nuevo jugador
			foreach (var ms in _motosRed.Values)
			{
				if (!ms.Destruida)
				{
					RpcId(id, MethodName.RpcSincronizarMotoConfiable,
						ms.MotoNetId, ms.DuenoPeerId, ms.Pos, ms.Yaw, ms.Salud, ms.Ocupada, ms.Destruida, ms.Tumbada, ms.EnFuego);
				}
			}
			if (SalaEnModoFranco)
			{
				RpcId(id, MethodName.RpcFrancoAnunciarSala, true);
			}
		}
	}

	private void OnPeerDisconnected(long id)
	{
		GD.Print($"[RED] Peer desconectado: {id}");
		_perfiles.Remove(id);
		if (_remotos.TryGetValue(id, out var rem))
		{
			if (GodotObject.IsInstanceValid(rem)) rem.QueueFree();
			_remotos.Remove(id);
		}
		// Si dejó una moto en la calle ocupada por él, liberarla para que otro jugador pueda agarrarla
		foreach (var ms in _motosRed.Values)
		{
			if (ms.DuenoPeerId == id && ms.Ocupada)
			{
				ms.Ocupada = false;
			}
		}
		if (!_esHeadless && _mundo != null)
		{
			foreach (var m in _mundo.ObtenerMotos())
			{
				if (m != null && GodotObject.IsInstanceValid(m) && m.DuenoPeerId == id && m.Ocupada)
				{
					m.AplicarEstadoDesdeRed(m.GlobalPosition, m.Rotation.Y, m.Salud, ocupada: false, m.Destruida, m.TumbadaEnSuelo, m.EnFuego);
				}
			}
		}
	}

	private void OnConnectedToServer()
	{
		GD.Print("[RED] Conectado al servidor.");
		var p = AvatarCatalog.PerfilActual;
		Rpc(MethodName.RpcRegistrarPerfil, AvatarCatalog.ObtenerNombreSolicitado(), p.AvatarId, (byte)0);
		EstadoConexionCambiado?.Invoke("¡Conectado a la sala!", true);
	}

	private void OnConnectionFailed()
	{
		GD.PushWarning("[RED] Conexión fallida.");
		Desconectar();
		EstadoConexionCambiado?.Invoke("No se pudo conectar al servidor (revisa IP/puerto/Wi-Fi).", false);
	}

	private void OnServerDisconnected()
	{
		GD.PushWarning("[RED] Desconectado del servidor.");
		Desconectar();
		EstadoConexionCambiado?.Invoke("El servidor cerró la sala.", false);
	}

	// ---- RPCs ----
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcRegistrarPerfil(string nombre, int avatarId, byte armaId)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		int avClamped = Mathf.Clamp(avatarId, 0, AvatarCatalog.Avatares.Count - 1);

		if (EsServidor)
		{
			string oficial = AsignarNombreDisponibleEnSala(nombre, sender);
			var perfil = new PerfilPeer
			{
				PeerId = sender,
				Nombre = oficial,
				AvatarId = avClamped,
				ArmaId = armaId
			};
			_perfiles[sender] = perfil;
			SpawnearRemoto(sender, perfil);
			// Difundir el nombre oficial asignado a todos los clientes (incluyendo al propio jugador)
			Rpc(MethodName.RpcConfirmarPerfilPeer, sender, oficial, avClamped, armaId);
			GD.Print($"[RED] Perfil asignado en servidor: peer={sender} -> {oficial}");
			return;
		}

		var perfilCli = new PerfilPeer
		{
			PeerId = sender,
			Nombre = string.IsNullOrWhiteSpace(nombre) ? $"player_{sender}" : nombre.Trim(),
			AvatarId = avClamped,
			ArmaId = armaId
		};
		_perfiles[sender] = perfilCli;
		SpawnearRemoto(sender, perfilCli);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcConfirmarPerfilPeer(long peerId, string nombreOficial, int avatarId, byte armaId)
	{
		if (peerId == Multiplayer.GetUniqueId())
		{
			if (!string.IsNullOrWhiteSpace(nombreOficial))
			{
				AvatarCatalog.NombreEnPartida = nombreOficial.Trim();
			}
			return;
		}
		var perfil = new PerfilPeer
		{
			PeerId = peerId,
			Nombre = string.IsNullOrWhiteSpace(nombreOficial) ? $"player_{peerId}" : nombreOficial.Trim(),
			AvatarId = Mathf.Clamp(avatarId, 0, AvatarCatalog.Avatares.Count - 1),
			ArmaId = armaId
		};
		_perfiles[peerId] = perfil;
		SpawnearRemoto(peerId, perfil);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
	private void RpcPaqueteVoz(byte[] adpcm, byte canal, int seq)
	{
		if (_esHeadless || adpcm == null || adpcm.Length < 5) return;
		long sender = Multiplayer.GetRemoteSenderId();
		if (VozLiveManager.Instancia != null && VozLiveManager.Instancia.EstaPeerSilenciado(sender)) return;
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.RecibirPaqueteVoz(adpcm, canal);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
	private void RpcEstadoJugador(Vector3 pos, float yaw, float pitch, Vector2 velLocal, byte armaId, ushort flags)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.ActualizarDesdeRed(pos, yaw, pitch, velLocal, armaId, flags);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionDisparoFusil(Vector3 origen, Vector3 dir, float dano, float alcance, bool esPesado)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		JugadorRemoto rem = _remotos.GetValueOrDefault(sender);
		rem?.EjecutarAccionDisparo();
		string tirador = rem?.Nickname ?? (_perfiles.TryGetValue(sender, out var pf) ? pf.Nombre : "JUGADOR");
		DisparoRemotoDetectado?.Invoke(origen, dir, esPesado ? "CALIBRE .50" : "FUSIL", tirador);
		if (_esHeadless || _gestor == null) return;
		Vector3 vis = rem != null ? rem.ObtenerOrigenVisualDisparo(origen) : origen;
		_gestor.ProcesarDisparoFusil(origen, dir, rem != null ? rem.GetRid() : new Rid(), vis, dano, alcance, esPesado,
			armaSlotAudio: rem != null ? rem.ArmaActual : 0, posAudioRemoto: origen);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
	private void RpcAccionLlamarada(Vector3 origen, Vector3 dir)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		JugadorRemoto rem = _remotos.GetValueOrDefault(sender);
		rem?.EjecutarAccionDisparo();
		string tirador = rem?.Nickname ?? (_perfiles.TryGetValue(sender, out var pf) ? pf.Nombre : "JUGADOR");
		DisparoRemotoDetectado?.Invoke(origen, dir, "LANZALLAMAS", tirador);
		if (_esHeadless || _gestor == null) return;
		Vector3 vis = rem != null ? rem.ObtenerOrigenVisualDisparo(origen) : origen;
		_gestor.ProcesarLlamarada(origen, dir, rem != null ? rem.GetRid() : new Rid(), vis, posAudioRemoto: origen);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
	private void RpcAccionMotosierra(Vector3 origen, Vector3 dir)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		JugadorRemoto rem = _remotos.GetValueOrDefault(sender);
		rem?.EjecutarAccionDisparo();
		if (_esHeadless || _gestor == null) return;
		_gestor.ProcesarCorteMotosierra(origen, dir, rem != null ? rem.GetRid() : new Rid(), posAudioRemoto: origen);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
	private void RpcAccionMelee(Vector3 origen, Vector3 dir, bool esPalanca, int comboIdx)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		JugadorRemoto rem = _remotos.GetValueOrDefault(sender);
		rem?.EjecutarAccionDisparo();
		if (_esHeadless || _gestor == null) return;
		_gestor.ProcesarAtaqueMelee(origen, dir, rem != null ? rem.GetRid() : new Rid(), esPalanca, comboIdx);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionRpg(Vector3 origen, Vector3 dir)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		string tirador = _perfiles.TryGetValue(sender, out var pf) ? pf.Nombre : "JUGADOR";
		DisparoRemotoDetectado?.Invoke(origen, dir, "COHETE RPG", tirador);
		if (_esHeadless || _gestor == null) return;
		_gestor.LanzarCoheteRpg(origen, dir);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionAtgm(Vector3 origen, Vector3 dir, Vector3 objetivo)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		string tirador = _perfiles.TryGetValue(sender, out var pf) ? pf.Nombre : "JUGADOR";
		DisparoRemotoDetectado?.Invoke(origen, dir, "MISIL ATGM", tirador);
		if (_esHeadless || _gestor == null) return;
		_gestor.LanzarMisilAtgm(origen, dir, objetivo);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionKungFu(string anim, float dur)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.EjecutarAccionKungFu(anim, dur);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionAtaqueSatelite(Vector3 objetivo)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		string tirador = _perfiles.TryGetValue(sender, out var pf) ? pf.Nombre : "SATÉLITE";
		DisparoRemotoDetectado?.Invoke(objetivo + Vector3.Up * 80.0f, Vector3.Down, "BOMBARDEO SATELITAL", tirador);
		if (_esHeadless || _mundo == null) return;
		_mundo.ModoGeneral?.RecibirAtaqueAereoRemoto(objetivo, tirador);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionPlantarC4(Vector3 hitPos, Vector3 hitNormal, bool enSuelo)
	{
		if (EsServidor) _historialC4.Add((hitPos, hitNormal));
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.EjecutarAccionPlantarC4(hitPos, hitNormal, enSuelo, _esHeadless ? null : _gestor);
		}
		else if (!_esHeadless)
		{
			_gestor?.PlantarC4EnPunto(hitPos, hitNormal);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSincronizarC4Existente(Vector3 hitPos, Vector3 hitNormal)
	{
		if (!_esHeadless) _gestor?.PlantarC4EnPunto(hitPos, hitNormal);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionDetonarC4()
	{
		if (EsServidor) _historialC4.Clear();
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.EjecutarAccionDetonarC4(_esHeadless ? null : _gestor);
		}
		else if (!_esHeadless)
		{
			_gestor?.DetonarTodosC4();
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionLanzarGranada(Vector3 origen, Vector3 dir, bool esAntitanque)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.EjecutarAccionLanzarGranada(origen, dir, esAntitanque, _esHeadless ? null : _gestor);
		}
		else if (!_esHeadless)
		{
			_gestor?.LanzarGranada(origen, dir, esAntitanqueRkg3: esAntitanque, soltarVerticalDesdeDron: false);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcAccionRecargar()
	{
		long sender = Multiplayer.GetRemoteSenderId();
		if (_remotos.TryGetValue(sender, out var rem) && GodotObject.IsInstanceValid(rem))
		{
			rem.EjecutarAccionRecarga();
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcRecibirDanoDesdePeer(float dano, long atacantePeerId)
	{
		long sender = Multiplayer.GetRemoteSenderId();
		DanoRecibidoParaJugadorLocal?.Invoke(sender, dano, atacantePeerId);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcSincronizarMotoConfiable(int motoNetId, long duenoPeerId, Vector3 pos, float yaw, float salud, bool ocupada, bool destruida, bool tumbada, bool enFuego)
	{
		ProcesarSyncMotoRed(motoNetId, duenoPeerId, pos, yaw, salud, ocupada, destruida, tumbada, enFuego);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
	private void RpcSincronizarMotoRapido(int motoNetId, long duenoPeerId, Vector3 pos, float yaw, float salud, bool ocupada, bool destruida, bool tumbada, bool enFuego)
	{
		ProcesarSyncMotoRed(motoNetId, duenoPeerId, pos, yaw, salud, ocupada, destruida, tumbada, enFuego);
	}

	private void ProcesarSyncMotoRed(int motoNetId, long duenoPeerId, Vector3 pos, float yaw, float salud, bool ocupada, bool destruida, bool tumbada, bool enFuego)
	{
		if (motoNetId <= 0) return;
		var info = new MotoSyncInfo
		{
			MotoNetId = motoNetId,
			DuenoPeerId = duenoPeerId,
			Pos = pos,
			Yaw = yaw,
			Salud = salud,
			Ocupada = ocupada,
			Destruida = destruida,
			Tumbada = tumbada,
			EnFuego = enFuego
		};
		_motosRed[motoNetId] = info;
		if (!_esHeadless && _mundo != null)
		{
			AplicarMotoRedEnMundo(info);
		}
	}

	private void AplicarMotoRedEnMundo(MotoSyncInfo info)
	{
		if (_mundo == null) return;
		var moto = _mundo.BuscarMotoPorNetId(info.MotoNetId);
		if (moto == null)
		{
			if (info.Destruida) return;
			moto = _mundo.CrearMotoDinamicaEn(info.Pos, info.Yaw, info.MotoNetId, info.DuenoPeerId, info.Salud, info.EnFuego);
		}
		moto.DuenoPeerId = info.DuenoPeerId;
		moto.AplicarEstadoDesdeRed(info.Pos, info.Yaw, info.Salud, info.Ocupada, info.Destruida, info.Tumbada, info.EnFuego);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcReclamarMotoRobada(int motoNetId, long nuevoDuenoPeer, string nombreLadron, float saludActual)
	{
		if (_motosRed.TryGetValue(motoNetId, out var ms))
		{
			ms.DuenoPeerId = nuevoDuenoPeer;
			ms.Salud = saludActual;
		}
		if (!_esHeadless && _mundo != null)
		{
			var moto = _mundo.BuscarMotoPorNetId(motoNetId);
			if (moto != null && GodotObject.IsInstanceValid(moto))
			{
				moto.DuenoPeerId = nuevoDuenoPeer;
				moto.NombreDueno = nombreLadron;
				moto.EstablecerSaludDirecta(saludActual, moto.EnFuego);
			}
			MotoRobadaPorOtro?.Invoke(motoNetId, nuevoDuenoPeer, nombreLadron);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcRemoverMotoDeMundo(int motoNetId)
	{
		_motosRed.Remove(motoNetId);
		if (!_esHeadless && _mundo != null)
		{
			var moto = _mundo.BuscarMotoPorNetId(motoNetId);
			if (moto != null) _mundo.EliminarMotoDeMundo(moto);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFrancoAnunciarSala(bool activa)
	{
		SalaEnModoFranco = activa;
		if (activa && !_esHeadless)
		{
			SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.Misiones;
			SistemaMisiones.MisionSeleccionadaId = SistemaMisiones.IdMision04Franco;
		}
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFrancoVotoConfig(long peerId, int submodo, int climaPreset, int npcCount, int tiempoSeg, bool listo)
	{
		FrancoVotoRecibido?.Invoke(peerId, submodo, climaPreset, npcCount, tiempoSeg, listo);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFrancoIniciarPartida(int submodo, int climaPreset, int semillaRuta, int tiempoSeg)
	{
		SalaEnModoFranco = true;
		FrancoPartidaIniciada?.Invoke(submodo, climaPreset, semillaRuta, tiempoSeg);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFrancoEventoBaja(long victimaPeer, long atacantePeer, string motivo)
	{
		FrancoBajaRecibida?.Invoke(victimaPeer, atacantePeer, motivo);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RpcFrancoVictoria(long ganadorPeer, string motivo)
	{
		FrancoVictoriaRecibida?.Invoke(ganadorPeer, motivo);
	}
}

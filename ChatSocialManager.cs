using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Autoload del Sistema de Chat Social + Privados con Invitación + Multimedia vía VPS:
/// - Conecta a http://<VPS>/maracay/chat/api/... (puerto 80 Nginx, pasa 4G/5G y firewalls).
/// - Asigna nombre automático consecutivo (player_01, player_02...) si el jugador no eligió nombre propio.
/// - Canales: Global, Proximidad (<= 48m) y Chats Privados 1-a-1 con invitación de más jugadores.
/// - Adjuntos: imágenes, audio/notas de voz, videos (con miniatura ffmpeg) y documentos (máx 25 MB).
/// - Al salir del juego envía /api/session/leave para borrar de inmediato todos los archivos del jugador en el VPS.
/// </summary>
public partial class ChatSocialManager : Node
{
	public static ChatSocialManager Instancia { get; private set; }

	public const long MaxFileBytes = 25L * 1024 * 1024; // 25 MB exactos

	public sealed class ChatPlayerInfo
	{
		[JsonPropertyName("sid")] public string Sid { get; set; } = "";
		[JsonPropertyName("name")] public string Name { get; set; } = "";
		[JsonPropertyName("avatar_id")] public int AvatarId { get; set; }
		[JsonPropertyName("pos")] public float[] Pos { get; set; }
	}

	public sealed class ChatPrivateRoomInfo
	{
		[JsonPropertyName("room_id")] public string RoomId { get; set; } = "";
		[JsonPropertyName("title")] public string Title { get; set; } = "";
		[JsonPropertyName("members")] public List<ChatPlayerInfo> Members { get; set; } = new();
		[JsonPropertyName("updated_id")] public int UpdatedId { get; set; }
	}

	public sealed class ChatFileInfo
	{
		[JsonPropertyName("file_id")] public string FileId { get; set; } = "";
		[JsonPropertyName("name")] public string Name { get; set; } = "";
		[JsonPropertyName("kind")] public string Kind { get; set; } = "doc";
		[JsonPropertyName("size")] public long Size { get; set; }
		[JsonPropertyName("mime")] public string Mime { get; set; } = "";
		[JsonPropertyName("url")] public string Url { get; set; } = "";
		[JsonPropertyName("has_thumb")] public bool HasThumb { get; set; }
		[JsonPropertyName("thumb_url")] public string ThumbUrl { get; set; } = "";
		[JsonPropertyName("deleted")] public bool Deleted { get; set; }
	}

	public sealed class ChatMessageInfo
	{
		[JsonPropertyName("id")] public int Id { get; set; }
		[JsonPropertyName("room_id")] public string RoomId { get; set; } = "global";
		[JsonPropertyName("sender_sid")] public string SenderSid { get; set; } = "";
		[JsonPropertyName("sender_name")] public string SenderName { get; set; } = "";
		[JsonPropertyName("text")] public string Text { get; set; } = "";
		[JsonPropertyName("time")] public string Time { get; set; } = "";
		[JsonPropertyName("system")] public bool System { get; set; }
		[JsonPropertyName("file")] public ChatFileInfo File { get; set; }
	}

	private sealed class JoinResp
	{
		[JsonPropertyName("ok")] public bool Ok { get; set; }
		[JsonPropertyName("session_id")] public string SessionId { get; set; } = "";
		[JsonPropertyName("player_name")] public string PlayerName { get; set; } = "";
		[JsonPropertyName("last_id")] public int LastId { get; set; }
		[JsonPropertyName("players")] public List<ChatPlayerInfo> Players { get; set; } = new();
		[JsonPropertyName("private_rooms")] public List<ChatPrivateRoomInfo> PrivateRooms { get; set; } = new();
		[JsonPropertyName("messages")] public List<ChatMessageInfo> Messages { get; set; } = new();
	}

	private sealed class PollResp
	{
		[JsonPropertyName("ok")] public bool Ok { get; set; }
		[JsonPropertyName("player_name")] public string PlayerName { get; set; } = "";
		[JsonPropertyName("last_id")] public int LastId { get; set; }
		[JsonPropertyName("sig")] public string Sig { get; set; } = "";
		[JsonPropertyName("messages")] public List<ChatMessageInfo> Messages { get; set; } = new();
		[JsonPropertyName("players")] public List<ChatPlayerInfo> Players { get; set; } = new();
		[JsonPropertyName("private_rooms")] public List<ChatPrivateRoomInfo> PrivateRooms { get; set; } = new();
		[JsonPropertyName("deleted_files")] public List<string> DeletedFiles { get; set; } = new();
	}

	private sealed class RoomResp
	{
		[JsonPropertyName("ok")] public bool Ok { get; set; }
		[JsonPropertyName("room")] public ChatPrivateRoomInfo Room { get; set; }
		[JsonPropertyName("error")] public string Error { get; set; } = "";
	}

	private sealed class UploadResp
	{
		[JsonPropertyName("ok")] public bool Ok { get; set; }
		[JsonPropertyName("file_id")] public string FileId { get; set; } = "";
		[JsonPropertyName("error")] public string Error { get; set; } = "";
	}

	public bool Conectado { get; private set; } = false;
	public string SessionId { get; private set; } = "";
	public string NombreOficial { get; private set; } = "player_01";
	public string EstadoTexto { get; private set; } = "Desconectado";
	public bool SubiendoArchivo { get; private set; } = false;
	public string AudioReproduciendoFileId { get; private set; } = "";

	public IReadOnlyList<ChatPlayerInfo> JugadoresOnline => _jugadores;
	public IReadOnlyList<ChatPrivateRoomInfo> SalasPrivadas => _salasPrivadas;
	public IReadOnlyDictionary<string, List<ChatMessageInfo>> MensajesPorSala => _mensajesPorSala;
	public IReadOnlyDictionary<string, int> NoLeidosPorSala => _noLeidos;

	public int TotalNoLeidos
	{
		get
		{
			int sum = 0;
			foreach (var kv in _noLeidos) sum += kv.Value;
			return sum;
		}
	}

	public event Action DatosActualizados;
	public event Action<ChatMessageInfo> MensajeRecibido;
	public event Action<string> NotificacionEstado;
	public event Action<string> MiniaturaLista;
	public event Action<string> NombreOficialAsignado;

	private readonly List<ChatPlayerInfo> _jugadores = new();
	private readonly List<ChatPrivateRoomInfo> _salasPrivadas = new();
	private readonly Dictionary<string, List<ChatMessageInfo>> _mensajesPorSala = new();
	private readonly Dictionary<string, int> _noLeidos = new();
	private readonly HashSet<int> _mensajesVistos = new();
	private readonly Dictionary<string, ImageTexture> _thumbsCache = new();
	private readonly HashSet<string> _thumbsEnDescarga = new();
	private readonly ConcurrentQueue<Action> _colaMain = new();

	private static readonly System.Net.Http.HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
	private static readonly System.Net.Http.HttpClient _httpUpload = new() { Timeout = TimeSpan.FromSeconds(120) };

	private CancellationTokenSource _cts;
	private bool _esHeadless = false;
	private Vector3 _posJugador = Vector3.Zero;
	private double _acumHeartbeat = 0.0;
	private AudioStreamPlayer _audioPlayer;
	private string _salaActivaUi = "global";
	private bool _chatAbiertoUi = false;

	private string BaseOrigin
	{
		get
		{
			string host = AvatarCatalog.PerfilActual?.HostVps;
			if (string.IsNullOrWhiteSpace(host)) host = "162.35.32.113";
			return $"http://{host.Trim()}";
		}
	}

	private string ApiBase => $"{BaseOrigin}/maracay/chat/api";

	public override void _Ready()
	{
		Instancia = this;
		ProcessMode = ProcessModeEnum.Always;
		_esHeadless = DisplayServer.GetName() == "headless";
		if (_esHeadless) return;

		_mensajesPorSala["global"] = new List<ChatMessageInfo>();
		_mensajesPorSala["proximity"] = new List<ChatMessageInfo>();

		_audioPlayer = new AudioStreamPlayer
		{
			Name = "ChatAudioNotePlayer",
			ProcessMode = ProcessModeEnum.Always
		};
		_audioPlayer.Finished += () =>
		{
			AudioReproduciendoFileId = "";
			DatosActualizados?.Invoke();
		};
		AddChild(_audioPlayer);
	}

	public override void _Notification(int what)
	{
		if (_esHeadless) return;
		if (what == NotificationWMCloseRequest || what == NotificationCrash || what == NotificationPredelete)
		{
			DesconectarSesionSync();
		}
	}

	public override void _ExitTree()
	{
		if (!_esHeadless)
		{
			DesconectarSesionSync();
		}
	}

	public void EstablecerEstadoUi(bool abierto, string salaActiva)
	{
		_chatAbiertoUi = abierto;
		if (!string.IsNullOrEmpty(salaActiva)) _salaActivaUi = salaActiva;
		if (abierto && !string.IsNullOrEmpty(_salaActivaUi))
		{
			_noLeidos[_salaActivaUi] = 0;
			DatosActualizados?.Invoke();
		}
	}

	public void ActualizarPosicionJugador(Vector3 pos)
	{
		_posJugador = pos;
	}

	public void ConectarSesion(string desiredName, int avatarId)
	{
		if (_esHeadless) return;
		DetenerLoopInterno();

		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		string reqSid = SessionId;
		string api = ApiBase;

		EstadoTexto = "Conectando chat VPS...";
		DatosActualizados?.Invoke();

		_ = Task.Run(async () =>
		{
			int lastId = 0;
			string sig = "";

			while (!ct.IsCancellationRequested)
			{
				try
				{
					// 1. Join / Re-join si no tenemos sesion activa
					if (string.IsNullOrEmpty(reqSid) || !Conectado)
					{
						var joinPayload = JsonSerializer.Serialize(new
						{
							session_id = reqSid,
							desired_name = desiredName ?? "",
							avatar_id = avatarId,
							pos = new[] { _posJugador.X, _posJugador.Y, _posJugador.Z }
						});
						using var content = new StringContent(joinPayload, Encoding.UTF8, "application/json");
						using var resp = await _http.PostAsync($"{api}/session/join", content, ct).ConfigureAwait(false);
						if (!resp.IsSuccessStatusCode)
						{
							await Task.Delay(3500, ct).ConfigureAwait(false);
							continue;
						}
						string raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
						var jr = JsonSerializer.Deserialize<JoinResp>(raw);
						if (jr == null || !jr.Ok)
						{
							await Task.Delay(3500, ct).ConfigureAwait(false);
							continue;
						}

						reqSid = jr.SessionId;
						lastId = Math.Max(lastId, jr.LastId);
						EncolarMain(() =>
						{
							SessionId = jr.SessionId;
							Conectado = true;
							AplicarNombreOficial(jr.PlayerName);
							EstadoTexto = $"Conectado como {NombreOficial}";
							AplicarJugadoresYSalas(jr.Players, jr.PrivateRooms);
							ProcesarMensajesNuevos(jr.Messages, notificarSinLeer: false);
							TelemetriaLive.Info("CHAT", $"Conectado al Chat VPS como '{NombreOficial}' (sid={SessionId}, online={jr.Players.Count})");
							DatosActualizados?.Invoke();
						});
					}

					// 2. Long-poll continuo
					string pollUrl = $"{api}/poll?session_id={Uri.EscapeDataString(reqSid)}&since_id={lastId}&sig={Uri.EscapeDataString(sig)}&wait=7";
					using var pollResp = await _http.GetAsync(pollUrl, ct).ConfigureAwait(false);
					if ((int)pollResp.StatusCode == 404)
					{
						reqSid = "";
						EncolarMain(() => { Conectado = false; });
						await Task.Delay(1200, ct).ConfigureAwait(false);
						continue;
					}
					if (!pollResp.IsSuccessStatusCode)
					{
						await Task.Delay(2500, ct).ConfigureAwait(false);
						continue;
					}

					string pollRaw = await pollResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
					var pr = JsonSerializer.Deserialize<PollResp>(pollRaw);
					if (pr != null && pr.Ok)
					{
						lastId = Math.Max(lastId, pr.LastId);
						sig = pr.Sig ?? "";
						EncolarMain(() =>
						{
							if (!string.IsNullOrWhiteSpace(pr.PlayerName) && pr.PlayerName != NombreOficial)
							{
								AplicarNombreOficial(pr.PlayerName);
							}
							AplicarJugadoresYSalas(pr.Players, pr.PrivateRooms);
							MarcarArchivosBorrados(pr.DeletedFiles);
							ProcesarMensajesNuevos(pr.Messages, notificarSinLeer: true);
							DatosActualizados?.Invoke();
						});
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch (Exception)
				{
					EncolarMain(() =>
					{
						EstadoTexto = "Reconectando chat VPS...";
						DatosActualizados?.Invoke();
					});
					try { await Task.Delay(3000, ct).ConfigureAwait(false); } catch { break; }
				}
			}
		}, ct);
	}

	public void DesconectarSesionSync()
	{
		DetenerLoopInterno();
		string sid = SessionId;
		SessionId = "";
		Conectado = false;
		EstadoTexto = "Desconectado";

		if (!string.IsNullOrEmpty(sid))
		{
			try
			{
				using var shortHttp = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMilliseconds(1800) };
				string payload = JsonSerializer.Serialize(new { session_id = sid });
				using var content = new StringContent(payload, Encoding.UTF8, "application/json");
				shortHttp.PostAsync($"{ApiBase}/session/leave", content).GetAwaiter().GetResult();
				TelemetriaLive.Info("CHAT", $"Sesión {sid} cerrada en VPS (archivos purgados)");
			}
			catch { }
		}

		LimpiarCacheLocal();
	}

	private void DetenerLoopInterno()
	{
		if (_cts != null)
		{
			try { _cts.Cancel(); } catch { }
			try { _cts.Dispose(); } catch { }
			_cts = null;
		}
	}

	private void LimpiarCacheLocal()
	{
		try
		{
			string dir = Path.Combine(OS.GetUserDataDir(), "chat_cache");
			if (Directory.Exists(dir)) Directory.Delete(dir, true);
		}
		catch { }
	}

	private void AplicarNombreOficial(string nombre)
	{
		if (string.IsNullOrWhiteSpace(nombre)) return;
		NombreOficial = nombre.Trim();
		AvatarCatalog.NombreEnPartida = NombreOficial;
		NombreOficialAsignado?.Invoke(NombreOficial);
	}

	private void AplicarJugadoresYSalas(List<ChatPlayerInfo> players, List<ChatPrivateRoomInfo> rooms)
	{
		_jugadores.Clear();
		if (players != null) _jugadores.AddRange(players);

		_salasPrivadas.Clear();
		if (rooms != null)
		{
			_salasPrivadas.AddRange(rooms);
			foreach (var r in rooms)
			{
				if (!_mensajesPorSala.ContainsKey(r.RoomId))
				{
					_mensajesPorSala[r.RoomId] = new List<ChatMessageInfo>();
				}
			}
		}
	}

	private void MarcarArchivosBorrados(List<string> deletedIds)
	{
		if (deletedIds == null || deletedIds.Count == 0) return;
		var set = new HashSet<string>(deletedIds);
		foreach (var lista in _mensajesPorSala.Values)
		{
			foreach (var m in lista)
			{
				if (m.File != null && set.Contains(m.File.FileId))
				{
					m.File.Deleted = true;
					m.File.Url = "";
					m.File.ThumbUrl = "";
				}
			}
		}
	}

	private void ProcesarMensajesNuevos(List<ChatMessageInfo> msgs, bool notificarSinLeer)
	{
		if (msgs == null || msgs.Count == 0) return;
		foreach (var m in msgs)
		{
			if (!_mensajesVistos.Add(m.Id)) continue;
			string rid = string.IsNullOrEmpty(m.RoomId) ? "global" : m.RoomId;
			if (!_mensajesPorSala.TryGetValue(rid, out var lista))
			{
				lista = new List<ChatMessageInfo>();
				_mensajesPorSala[rid] = lista;
			}
			lista.Add(m);
			if (lista.Count > 140) lista.RemoveRange(0, lista.Count - 120);

			bool esMio = m.SenderSid == SessionId;
			if (notificarSinLeer && !esMio && (!_chatAbiertoUi || _salaActivaUi != rid))
			{
				_noLeidos[rid] = _noLeidos.GetValueOrDefault(rid, 0) + 1;
			}

			if (m.File != null && !m.File.Deleted && (m.File.Kind == "image" || m.File.Kind == "video"))
			{
				SolicitarMiniatura(m.File);
			}

			MensajeRecibido?.Invoke(m);
		}
	}

	public override void _Process(double delta)
	{
		if (_esHeadless) return;

		int proc = 0;
		while (proc < 32 && _colaMain.TryDequeue(out var act))
		{
			proc++;
			try { act(); } catch { }
		}

		if (Conectado && !string.IsNullOrEmpty(SessionId))
		{
			_acumHeartbeat += delta;
			if (_acumHeartbeat >= 10.0)
			{
				_acumHeartbeat = 0.0;
				string sid = SessionId;
				Vector3 p = _posJugador;
				string api = ApiBase;
				_ = Task.Run(async () =>
				{
					try
					{
						string body = JsonSerializer.Serialize(new { session_id = sid, pos = new[] { p.X, p.Y, p.Z } });
						using var c = new StringContent(body, Encoding.UTF8, "application/json");
						await _http.PostAsync($"{api}/session/heartbeat", c).ConfigureAwait(false);
					}
					catch { }
				});
			}
		}
	}

	public void EnviarTexto(string roomId, string text)
	{
		if (!Conectado || string.IsNullOrWhiteSpace(text)) return;
		string sid = SessionId;
		string rid = string.IsNullOrEmpty(roomId) ? "global" : roomId;
		Vector3 p = _posJugador;
		string api = ApiBase;

		_ = Task.Run(async () =>
		{
			try
			{
				string payload = JsonSerializer.Serialize(new
				{
					session_id = sid,
					room_id = rid,
					text = text.Trim(),
					pos = new[] { p.X, p.Y, p.Z }
				});
				using var c = new StringContent(payload, Encoding.UTF8, "application/json");
				await _http.PostAsync($"{api}/messages/send", c).ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				EncolarMain(() => NotificacionEstado?.Invoke($"Error enviando mensaje: {ex.Message}"));
			}
		});
	}

	public void CrearChatPrivado(string targetSid, Action<ChatPrivateRoomInfo> alCrear = null)
	{
		if (!Conectado || string.IsNullOrWhiteSpace(targetSid)) return;
		string sid = SessionId;
		string api = ApiBase;

		_ = Task.Run(async () =>
		{
			try
			{
				string payload = JsonSerializer.Serialize(new { session_id = sid, target_sids = new[] { targetSid } });
				using var c = new StringContent(payload, Encoding.UTF8, "application/json");
				using var resp = await _http.PostAsync($"{api}/rooms/private/create", c).ConfigureAwait(false);
				string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
				var rr = JsonSerializer.Deserialize<RoomResp>(raw);
				EncolarMain(() =>
				{
					if (rr != null && rr.Ok && rr.Room != null)
					{
						if (!_mensajesPorSala.ContainsKey(rr.Room.RoomId))
							_mensajesPorSala[rr.Room.RoomId] = new List<ChatMessageInfo>();
						bool existe = _salasPrivadas.Exists(r => r.RoomId == rr.Room.RoomId);
						if (!existe) _salasPrivadas.Add(rr.Room);
						alCrear?.Invoke(rr.Room);
						DatosActualizados?.Invoke();
					}
					else
					{
						NotificacionEstado?.Invoke("No se pudo abrir chat privado (jugador desconectado).");
					}
				});
			}
			catch (Exception ex)
			{
				EncolarMain(() => NotificacionEstado?.Invoke($"Error creando privado: {ex.Message}"));
			}
		});
	}

	public void InvitarAChatPrivado(string roomId, string targetSid)
	{
		if (!Conectado || string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(targetSid)) return;
		string sid = SessionId;
		string api = ApiBase;

		_ = Task.Run(async () =>
		{
			try
			{
				string payload = JsonSerializer.Serialize(new { session_id = sid, room_id = roomId, target_sid = targetSid });
				using var c = new StringContent(payload, Encoding.UTF8, "application/json");
				using var resp = await _http.PostAsync($"{api}/rooms/private/invite", c).ConfigureAwait(false);
				string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
				var rr = JsonSerializer.Deserialize<RoomResp>(raw);
				EncolarMain(() =>
				{
					if (rr != null && rr.Ok)
					{
						NotificacionEstado?.Invoke("Jugador invitado al chat privado.");
						DatosActualizados?.Invoke();
					}
					else
					{
						NotificacionEstado?.Invoke("No se pudo invitar a ese jugador.");
					}
				});
			}
			catch (Exception ex)
			{
				EncolarMain(() => NotificacionEstado?.Invoke($"Error invitando: {ex.Message}"));
			}
		});
	}

	public void SalirChatPrivado(string roomId)
	{
		if (!Conectado || string.IsNullOrWhiteSpace(roomId)) return;
		string sid = SessionId;
		string api = ApiBase;
		_salasPrivadas.RemoveAll(r => r.RoomId == roomId);
		_noLeidos.Remove(roomId);
		DatosActualizados?.Invoke();

		_ = Task.Run(async () =>
		{
			try
			{
				string payload = JsonSerializer.Serialize(new { session_id = sid, room_id = roomId });
				using var c = new StringContent(payload, Encoding.UTF8, "application/json");
				await _http.PostAsync($"{api}/rooms/private/leave", c).ConfigureAwait(false);
			}
			catch { }
		});
	}

	public void SubirYEnviarArchivo(string roomId, string rutaArchivo, string caption = "", string kindHint = "")
	{
		if (!Conectado)
		{
			NotificacionEstado?.Invoke("Conéctate primero al chat VPS.");
			return;
		}
		if (string.IsNullOrWhiteSpace(rutaArchivo)) return;

		try
		{
			byte[] data;
			string fname;
			if (Godot.FileAccess.FileExists(rutaArchivo))
			{
				using var f = Godot.FileAccess.Open(rutaArchivo, Godot.FileAccess.ModeFlags.Read);
				if (f == null)
				{
					NotificacionEstado?.Invoke("No se pudo leer el archivo seleccionado.");
					return;
				}
				long len = (long)f.GetLength();
				if (len <= 0)
				{
					NotificacionEstado?.Invoke("El archivo está vacío.");
					return;
				}
				if (len > MaxFileBytes)
				{
					NotificacionEstado?.Invoke($"Archivo demasiado grande ({len / (1024f * 1024f):F1} MB). Máximo permitido: 25 MB.");
					return;
				}
				data = f.GetBuffer(len);
				fname = Path.GetFileName(rutaArchivo);
			}
			else if (File.Exists(rutaArchivo))
			{
				var fi = new FileInfo(rutaArchivo);
				if (fi.Length <= 0)
				{
					NotificacionEstado?.Invoke("El archivo está vacío.");
					return;
				}
				if (fi.Length > MaxFileBytes)
				{
					NotificacionEstado?.Invoke($"Archivo demasiado grande ({fi.Length / (1024f * 1024f):F1} MB). Máximo permitido: 25 MB.");
					return;
				}
				data = File.ReadAllBytes(rutaArchivo);
				fname = fi.Name;
			}
			else
			{
				NotificacionEstado?.Invoke("No se encontró el archivo seleccionado.");
				return;
			}

			if (string.IsNullOrWhiteSpace(fname)) fname = "archivo.bin";
			SubirYEnviarBytes(roomId, data, fname, kindHint, caption);
		}
		catch (Exception ex)
		{
			NotificacionEstado?.Invoke($"Error abriendo archivo: {ex.Message}");
		}
	}

	public void SubirYEnviarBytes(string roomId, byte[] bytes, string fileName, string kindHint = "", string caption = "")
	{
		if (!Conectado || bytes == null || bytes.Length == 0) return;
		if (bytes.Length > MaxFileBytes)
		{
			NotificacionEstado?.Invoke($"Archivo demasiado grande ({bytes.Length / (1024f * 1024f):F1} MB). Máximo: 25 MB.");
			return;
		}

		string sid = SessionId;
		string rid = string.IsNullOrEmpty(roomId) ? "global" : roomId;
		Vector3 p = _posJugador;
		string api = ApiBase;

		SubiendoArchivo = true;
		NotificacionEstado?.Invoke($"Subiendo {fileName} ({bytes.Length / 1024f:F0} KB)...");
		DatosActualizados?.Invoke();

		_ = Task.Run(async () =>
		{
			try
			{
				using var req = new HttpRequestMessage(HttpMethod.Post, $"{api}/files/upload");
				req.Headers.Add("X-Session-Id", sid);
				req.Headers.Add("X-File-Name", Uri.EscapeDataString(fileName));
				if (!string.IsNullOrEmpty(kindHint)) req.Headers.Add("X-Media-Kind", kindHint);
				req.Content = new ByteArrayContent(bytes);
				req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

				using var resp = await _httpUpload.SendAsync(req).ConfigureAwait(false);
				string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
				var ur = JsonSerializer.Deserialize<UploadResp>(raw);

				if (!resp.IsSuccessStatusCode || ur == null || !ur.Ok || string.IsNullOrEmpty(ur.FileId))
				{
					string err = ur?.Error ?? resp.StatusCode.ToString();
					EncolarMain(() =>
					{
						SubiendoArchivo = false;
						NotificacionEstado?.Invoke($"Error subiendo archivo: {err}");
						DatosActualizados?.Invoke();
					});
					return;
				}

				string msgPayload = JsonSerializer.Serialize(new
				{
					session_id = sid,
					room_id = rid,
					text = caption ?? "",
					file_id = ur.FileId,
					pos = new[] { p.X, p.Y, p.Z }
				});
				using var c2 = new StringContent(msgPayload, Encoding.UTF8, "application/json");
				await _http.PostAsync($"{api}/messages/send", c2).ConfigureAwait(false);

				EncolarMain(() =>
				{
					SubiendoArchivo = false;
					NotificacionEstado?.Invoke($"Enviado: {fileName}");
					TelemetriaLive.Info("CHAT", $"Adjunto enviado a {rid}: {fileName} ({bytes.Length / 1024f:F1} KB)");
					DatosActualizados?.Invoke();
				});
			}
			catch (Exception ex)
			{
				EncolarMain(() =>
				{
					SubiendoArchivo = false;
					NotificacionEstado?.Invoke($"Fallo de subida: {ex.Message}");
					DatosActualizados?.Invoke();
				});
			}
		});
	}

	public ImageTexture ObtenerMiniaturaCache(string fileId)
	{
		return _thumbsCache.TryGetValue(fileId, out var tex) ? tex : null;
	}

	public void SolicitarMiniatura(ChatFileInfo file)
	{
		if (file == null || file.Deleted || string.IsNullOrEmpty(file.FileId)) return;
		if (_thumbsCache.ContainsKey(file.FileId) || !_thumbsEnDescarga.Add(file.FileId)) return;

		string urlPath = !string.IsNullOrEmpty(file.ThumbUrl) ? file.ThumbUrl : $"/maracay/chat/api/files/{file.FileId}/thumb";
		string fullUrl = BaseOrigin + urlPath;
		string fid = file.FileId;

		_ = Task.Run(async () =>
		{
			try
			{
				// En videos ffmpeg tarda ~0.4s en generar miniatura; reintentar brevemente si 404
				byte[] data = null;
				for (int attempt = 0; attempt < 4; attempt++)
				{
					using var resp = await _http.GetAsync(fullUrl).ConfigureAwait(false);
					if (resp.IsSuccessStatusCode)
					{
						data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
						break;
					}
					if ((int)resp.StatusCode == 410) break;
					await Task.Delay(700).ConfigureAwait(false);
				}

				if (data != null && data.Length > 32)
				{
					EncolarMain(() =>
					{
						var img = DecodificarImagen(data);
						if (img != null && !img.IsEmpty())
						{
							_thumbsCache[fid] = ImageTexture.CreateFromImage(img);
							MiniaturaLista?.Invoke(fid);
							DatosActualizados?.Invoke();
						}
						_thumbsEnDescarga.Remove(fid);
					});
					return;
				}
			}
			catch { }
			EncolarMain(() => _thumbsEnDescarga.Remove(fid));
		});
	}

	public void AbrirODescargarAdjunto(ChatFileInfo file, Action<ImageTexture, string> alAbrirImagen = null)
	{
		if (file == null || file.Deleted || string.IsNullOrEmpty(file.Url))
		{
			NotificacionEstado?.Invoke("Archivo ya eliminado (el jugador salió del juego).");
			return;
		}

		if (file.Kind == "audio")
		{
			ReproducirAudioAdjunto(file);
			return;
		}

		string fullUrl = BaseOrigin + file.Url;
		NotificacionEstado?.Invoke($"Descargando {file.Name}...");

		_ = Task.Run(async () =>
		{
			try
			{
				using var resp = await _httpUpload.GetAsync(fullUrl).ConfigureAwait(false);
				if ((int)resp.StatusCode == 410)
				{
					EncolarMain(() =>
					{
						file.Deleted = true;
						NotificacionEstado?.Invoke("Archivo eliminado (el jugador salió del juego).");
						DatosActualizados?.Invoke();
					});
					return;
				}
				if (!resp.IsSuccessStatusCode)
				{
					EncolarMain(() => NotificacionEstado?.Invoke($"Error descargando ({resp.StatusCode})."));
					return;
				}
				byte[] data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

				string cacheDir = Path.Combine(OS.GetUserDataDir(), "chat_cache");
				Directory.CreateDirectory(cacheDir);
				string localPath = Path.Combine(cacheDir, $"{file.FileId}_{file.Name}");
				File.WriteAllBytes(localPath, data);

				EncolarMain(() =>
				{
					if (file.Kind == "image" && alAbrirImagen != null)
					{
						var img = DecodificarImagen(data);
						if (img != null && !img.IsEmpty())
						{
							alAbrirImagen(ImageTexture.CreateFromImage(img), localPath);
							NotificacionEstado?.Invoke($"Imagen cargada: {file.Name}");
							return;
						}
					}
					OS.ShellOpen(localPath);
					NotificacionEstado?.Invoke($"Abriendo {file.Name}...");
				});
			}
			catch (Exception ex)
			{
				EncolarMain(() => NotificacionEstado?.Invoke($"Error abriendo archivo: {ex.Message}"));
			}
		});
	}

	public void ReproducirAudioAdjunto(ChatFileInfo file)
	{
		if (file == null || file.Deleted || string.IsNullOrEmpty(file.Url)) return;
		if (AudioReproduciendoFileId == file.FileId && _audioPlayer.Playing)
		{
			_audioPlayer.Stop();
			AudioReproduciendoFileId = "";
			DatosActualizados?.Invoke();
			return;
		}

		string fullUrl = BaseOrigin + file.Url;
		NotificacionEstado?.Invoke($"Cargando audio {file.Name}...");

		_ = Task.Run(async () =>
		{
			try
			{
				using var resp = await _httpUpload.GetAsync(fullUrl).ConfigureAwait(false);
				if ((int)resp.StatusCode == 410)
				{
					EncolarMain(() =>
					{
						file.Deleted = true;
						NotificacionEstado?.Invoke("Audio eliminado (el jugador salió del juego).");
						DatosActualizados?.Invoke();
					});
					return;
				}
				if (!resp.IsSuccessStatusCode) return;
				byte[] data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

				EncolarMain(() =>
				{
					AudioStream stream = CrearStreamAudio(data, file.Name);
					if (stream != null)
					{
						_audioPlayer.Stop();
						_audioPlayer.Stream = stream;
						_audioPlayer.Play();
						AudioReproduciendoFileId = file.FileId;
						NotificacionEstado?.Invoke($"Reproduciendo {file.Name}");
						DatosActualizados?.Invoke();
					}
					else
					{
						// Fallback: abrir en reproductor del sistema (m4a/aac/opus)
						string cacheDir = Path.Combine(OS.GetUserDataDir(), "chat_cache");
						Directory.CreateDirectory(cacheDir);
						string localPath = Path.Combine(cacheDir, $"{file.FileId}_{file.Name}");
						File.WriteAllBytes(localPath, data);
						OS.ShellOpen(localPath);
						NotificacionEstado?.Invoke($"Abriendo audio {file.Name}...");
					}
				});
			}
			catch (Exception ex)
			{
				EncolarMain(() => NotificacionEstado?.Invoke($"Error reproduciendo audio: {ex.Message}"));
			}
		});
	}

	private static Image DecodificarImagen(byte[] data)
	{
		var img = new Image();
		if (img.LoadJpgFromBuffer(data) == Error.Ok && !img.IsEmpty()) return img;
		if (img.LoadPngFromBuffer(data) == Error.Ok && !img.IsEmpty()) return img;
		if (img.LoadWebpFromBuffer(data) == Error.Ok && !img.IsEmpty()) return img;
		if (img.LoadBmpFromBuffer(data) == Error.Ok && !img.IsEmpty()) return img;
		return null;
	}

	private static AudioStream CrearStreamAudio(byte[] data, string filename)
	{
		string ext = Path.GetExtension(filename ?? "").ToLowerInvariant();
		try
		{
			if (ext == ".mp3")
			{
				return new AudioStreamMP3 { Data = data };
			}
			if (ext == ".ogg")
			{
				return AudioStreamOggVorbis.LoadFromBuffer(data);
			}
			if (ext == ".wav" && data.Length > 44 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F')
			{
				int channels = BitConverter.ToInt16(data, 22);
				int sampleRate = BitConverter.ToInt32(data, 24);
				int bitsPerSample = BitConverter.ToInt16(data, 34);
				int pos = 12;
				while (pos + 8 < data.Length)
				{
					string chunkId = Encoding.ASCII.GetString(data, pos, 4);
					int chunkLen = BitConverter.ToInt32(data, pos + 4);
					pos += 8;
					if (chunkId == "data" && pos + chunkLen <= data.Length)
					{
						byte[] pcm = new byte[chunkLen];
						Buffer.BlockCopy(data, pos, pcm, 0, chunkLen);
						return new AudioStreamWav
						{
							Data = pcm,
							Format = bitsPerSample == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
							MixRate = sampleRate > 4000 ? sampleRate : 16000,
							Stereo = channels >= 2
						};
					}
					pos += chunkLen + (chunkLen & 1);
				}
			}
		}
		catch { }
		return null;
	}

	private void EncolarMain(Action act)
	{
		_colaMain.Enqueue(act);
	}
}

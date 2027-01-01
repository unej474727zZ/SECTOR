using Godot;
using System;

/// <summary>
/// Representación ligera de un jugador conectado en sala multijugador (LAN o VPS).
/// Interpola posición/rotación de paquetes a 20 Hz, anima el AvatarRigController con
/// Animation LOD por distancia, y en servidor --headless no instancia mallas ni texturas.
/// </summary>
public partial class JugadorRemoto : CharacterBody3D
{
	public long PeerId { get; private set; }
	public string Nickname { get; private set; } = "Operador";
	public int AvatarId { get; private set; } = 0;
	public int ArmaActual => _armaActual;
	public bool EstaMuerto { get; private set; } = false;

	private AvatarRigController _rig;
	private Label3D _etiquetaNombre;
	private CollisionShape3D _colision;
	private AudioStreamPlayer3D _vozPlayer3D;
	private AudioStreamGeneratorPlayback _vozPlayback3D;
	private AudioStreamPlayer _vozPlayerGlobal;
	private AudioStreamGeneratorPlayback _vozPlaybackGlobal;
	private float _timerHablando = 0.0f;
	private byte _ultimoCanalVoz = 0;

	private Vector3 _targetPos;
	private float _targetYaw;
	private float _targetPitch;
	private Vector2 _targetVelLocal;
	private byte _armaActual = 0;
	private ushort _flags = 0;
	private bool _esHeadless = false;
	private bool _primerEstado = true;
	private MeshInstance3D _laserFrancoRemoto;
	private StandardMaterial3D _matLaserFranco;

	// Vuelo visual corto de C-4 al plantar a > 2.2m
	private readonly System.Collections.Generic.List<VueloC4Remoto> _vuelosC4 = new();
	private sealed class VueloC4Remoto
	{
		public Node3D Nodo;
		public Vector3 Inicio;
		public Vector3 Fin;
		public Vector3 Normal;
		public float Tiempo;
		public float Duracion;
		public GestorDestruccion Gestor;
	}

	public void Configurar(long peerId, string nickname, int avatarId, bool esHeadless)
	{
		PeerId = peerId;
		Nickname = string.IsNullOrWhiteSpace(nickname) ? $"Operador_{peerId}" : nickname;
		AvatarId = Mathf.Clamp(avatarId, 0, AvatarCatalog.Avatares.Count - 1);
		_esHeadless = esHeadless;
		Name = $"JugadorRemoto_{peerId}";

		_colision = new CollisionShape3D
		{
			Name = "CollisionShape3D",
			Position = new Vector3(0.0f, 0.9f, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.30f, Height = 1.80f }
		};
		AddChild(_colision);

		if (!_esHeadless)
		{
			_rig = new AvatarRigController { Name = "AvatarRigRemoto" };
			AddChild(_rig);
			_rig.CargarAvatar(AvatarId, modoPreview: false);
			_rig.EstablecerModoPrimeraPersona(false);
			_rig.EquiparArma(_armaActual);

			_etiquetaNombre = new Label3D
			{
				Name = "EtiquetaNombre",
				Text = Nickname,
				Position = new Vector3(0.0f, 2.08f, 0.0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 36,
				PixelSize = 0.0055f,
				Modulate = AvatarCatalog.Obtener(AvatarId).ColorAcento,
				OutlineModulate = new Color(0.02f, 0.03f, 0.05f, 0.95f),
				OutlineSize = 8,
				NoDepthTest = false
			};
			AddChild(_etiquetaNombre);

			// Reproductor de voz espacial 3D (proximidad realista en calles, plazas, bares y antros)
			_vozPlayer3D = new AudioStreamPlayer3D
			{
				Name = "VozProximidad3D",
				Position = new Vector3(0.0f, 1.72f, 0.0f),
				MaxDistance = 38.0f,
				UnitSize = 5.5f,
				AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
				Stream = new AudioStreamGenerator
				{
					MixRate = VozLiveManager.VoiceSampleRate,
					BufferLength = 0.35f
				}
			};
			AddChild(_vozPlayer3D);

			// Reproductor de voz canal Radio Global (se escucha en todo el mapa)
			_vozPlayerGlobal = new AudioStreamPlayer
			{
				Name = "VozRadioGlobal",
				Stream = new AudioStreamGenerator
				{
					MixRate = VozLiveManager.VoiceSampleRate,
					BufferLength = 0.35f
				}
			};
			AddChild(_vozPlayerGlobal);

			// Destello / haz láser sutil para duelos justos de francotirador en Misión FRANCO Online
			_matLaserFranco = new StandardMaterial3D
			{
				AlbedoColor = new Color(1.0f, 0.16f, 0.12f, 0.52f),
				EmissionEnabled = true,
				Emission = new Color(1.0f, 0.18f, 0.12f),
				EmissionEnergyMultiplier = 2.6f,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled
			};
			_laserFrancoRemoto = new MeshInstance3D
			{
				Name = "LaserFrancoRemoto",
				Mesh = new BoxMesh { Size = new Vector3(0.016f, 0.016f, 1.0f) },
				MaterialOverride = _matLaserFranco,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			AddChild(_laserFrancoRemoto);
		}
	}

	public void RecibirPaqueteVoz(byte[] adpcm, byte canal)
	{
		if (_esHeadless || adpcm == null || adpcm.Length < 5) return;
		float[] samples = VozLiveManager.DecodificarImaAdpcm(adpcm);
		if (samples.Length == 0) return;

		_timerHablando = 0.35f;
		_ultimoCanalVoz = canal;
		float vol = VozLiveManager.Instancia != null ? VozLiveManager.Instancia.VolumenRecepcion : 1.0f;

		AudioStreamGeneratorPlayback pb;
		if (canal == 1)
		{
			if (_vozPlayerGlobal == null) return;
			if (!_vozPlayerGlobal.Playing) _vozPlayerGlobal.Play();
			_vozPlaybackGlobal ??= _vozPlayerGlobal.GetStreamPlayback() as AudioStreamGeneratorPlayback;
			pb = _vozPlaybackGlobal;
		}
		else
		{
			if (_vozPlayer3D == null) return;
			if (!_vozPlayer3D.Playing) _vozPlayer3D.Play();
			_vozPlayback3D ??= _vozPlayer3D.GetStreamPlayback() as AudioStreamGeneratorPlayback;
			pb = _vozPlayback3D;
		}

		if (pb == null) return;
		int avail = pb.GetFramesAvailable();
		int count = Math.Min(avail, samples.Length);
		for (int i = 0; i < count; i++)
		{
			float s = Mathf.Clamp(samples[i] * vol, -1.0f, 1.0f);
			pb.PushFrame(new Vector2(s, s));
		}
	}

	public void ActualizarPerfil(string nickname, int avatarId)
	{
		Nickname = string.IsNullOrWhiteSpace(nickname) ? Nickname : nickname;
		int nuevoId = Mathf.Clamp(avatarId, 0, AvatarCatalog.Avatares.Count - 1);
		if (_etiquetaNombre != null)
		{
			_etiquetaNombre.Text = Nickname;
			_etiquetaNombre.Modulate = AvatarCatalog.Obtener(nuevoId).ColorAcento;
		}
		if (!_esHeadless && _rig != null && nuevoId != AvatarId)
		{
			AvatarId = nuevoId;
			_rig.CargarAvatar(AvatarId, modoPreview: false);
			_rig.EstablecerModoPrimeraPersona(false);
			_rig.EquiparArma(_armaActual);
		}
		else
		{
			AvatarId = nuevoId;
		}
	}

	public void ActualizarDesdeRed(Vector3 pos, float yaw, float pitch, Vector2 velLocal, byte armaId, ushort flags)
	{
		_targetPos = pos;
		_targetYaw = yaw;
		_targetPitch = pitch;
		_targetVelLocal = velLocal;
		_flags = flags;
		bool eraMuerto = EstaMuerto;
		EstaMuerto = (flags & RedMultijugador.FlagMuerto) != 0;
		if (!eraMuerto && EstaMuerto && !_primerEstado)
		{
			var comb = GetTree()?.Root?.FindChild("GestorCombate", true, false) as GestorCombate;
			comb?.NotificarBajaAvatarRemoto(_armaActual < 19 ? _armaActual : -1, GlobalPosition);
		}

		if (_primerEstado)
		{
			_primerEstado = false;
			GlobalPosition = pos;
			Rotation = new Vector3(0.0f, yaw, 0.0f);
		}

		if (armaId != _armaActual)
		{
			_armaActual = armaId;
			bool esCasual = (_armaActual == 255);
			bool esKungFu = (_armaActual == 254 || _armaActual == 253);
			bool esKatanaFight = (_armaActual == 253);
			_rig?.EstablecerModoCasual(esCasual);
			_rig?.EstablecerModoKungFu(esKungFu);
			_rig?.EstablecerModoKatanaFight(esKatanaFight);
			if (!esCasual && !esKungFu) _rig?.EquiparArma(_armaActual);
		}

		if (_colision != null)
		{
			bool enVeh = (flags & (RedMultijugador.FlagEnTanque | RedMultijugador.FlagEnMoto)) != 0;
			_colision.Disabled = EstaMuerto || enVeh;
		}
		if (_etiquetaNombre != null)
		{
			if (_timerHablando > 0.0f)
			{
				string canalTag = _ultimoCanalVoz == 1 ? "[RADIO]" : "";
				_etiquetaNombre.Text = $"🎙 {Nickname} {canalTag}".Trim();
				_etiquetaNombre.Modulate = new Color(0.28f, 1.0f, 0.54f);
			}
			else
			{
				_etiquetaNombre.Text = EstaMuerto ? $"{Nickname} [K.I.A.]" : Nickname;
				_etiquetaNombre.Modulate = AvatarCatalog.Obtener(AvatarId).ColorAcento;
			}
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (_timerHablando > 0.0f)
		{
			_timerHablando = Mathf.Max(0.0f, _timerHablando - dt);
			if (_timerHablando <= 0.0f && _etiquetaNombre != null)
			{
				_etiquetaNombre.Text = EstaMuerto ? $"{Nickname} [K.I.A.]" : Nickname;
				_etiquetaNombre.Modulate = AvatarCatalog.Obtener(AvatarId).ColorAcento;
			}
			else if (_timerHablando > 0.0f && _etiquetaNombre != null)
			{
				string canalTag = _ultimoCanalVoz == 1 ? "[RADIO]" : "";
				_etiquetaNombre.Text = $"🎙 {Nickname} {canalTag}".Trim();
				_etiquetaNombre.Modulate = new Color(0.28f, 1.0f, 0.54f);
			}
		}
		if (!_primerEstado)
		{
			float lerpT = Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f);
			GlobalPosition = GlobalPosition.Lerp(_targetPos, lerpT);
			float newYaw = Mathf.LerpAngle(Rotation.Y, _targetYaw, lerpT);
			Rotation = new Vector3(0.0f, newYaw, 0.0f);
		}

		if (!_esHeadless && _rig != null)
		{
			bool enSuelo = (_flags & RedMultijugador.FlagEnSuelo) != 0;
			bool enVeh = (_flags & (RedMultijugador.FlagEnTanque | RedMultijugador.FlagEnMoto)) != 0;
			bool sat = (_flags & RedMultijugador.FlagSatelite) != 0;
			bool sentado = (_flags & RedMultijugador.FlagSentado) != 0;
			bool prone = (_flags & RedMultijugador.FlagProne) != 0;
			_rig.Visible = !enVeh;
			if (!enVeh)
			{
				var cam = GetViewport()?.GetCamera3D();
				if (cam != null)
				{
					_rig.EstablecerLodDistancia(cam.GlobalPosition.DistanceTo(GlobalPosition));
				}
				_rig.EstablecerProne(prone);
				_rig.EstablecerSentado(sentado, _timerHablando > 0.0f);
				_rig.ActualizarMovimiento(_targetVelLocal, enSuelo, false, sat, _targetPitch, EstaMuerto);
				if (enSuelo && !EstaMuerto && !sentado && _targetVelLocal.LengthSquared() > 0.04f)
				{
					var mundoRef = GetParent()?.GetParent() as Mundo;
					mundoRef?.Clima?.Nieve?.RegistrarPasoNieve(GetInstanceId(), GlobalPosition, -GlobalTransform.Basis.Z, prone);
				}
			}

			if (_laserFrancoRemoto != null)
			{
				bool mostrarLaserPvp = !EstaMuerto && !enVeh && _armaActual == (byte)Jugador.ArmaTipo.Sniper50Cal
					&& RedMultijugador.Instancia != null && RedMultijugador.Instancia.SalaEnModoFranco;
				_laserFrancoRemoto.Visible = mostrarLaserPvp;
				if (mostrarLaserPvp)
				{
					float alt = prone ? 0.42f : 1.38f;
					Vector3 ori = GlobalPosition + Vector3.Up * alt + (-GlobalTransform.Basis.Z) * 0.65f;
					Vector3 dirL = (Basis.FromEuler(new Vector3(_targetPitch, Rotation.Y, 0.0f)) * Vector3.Forward).Normalized();
					float lenL = 18.0f;
					Vector3 fin = ori + dirL * lenL;
					Vector3 upRef = Mathf.Abs(dirL.Dot(Vector3.Up)) > 0.96f ? Vector3.Right : Vector3.Up;
					_laserFrancoRemoto.LookAtFromPosition(ori + dirL * (lenL * 0.5f), fin, upRef);
					_laserFrancoRemoto.Scale = new Vector3(1.0f, 1.0f, lenL);
				}
			}
		}

		for (int i = _vuelosC4.Count - 1; i >= 0; i--)
		{
			var v = _vuelosC4[i];
			v.Tiempo += dt;
			float t = Mathf.Clamp(v.Tiempo / v.Duracion, 0.0f, 1.0f);
			if (v.Nodo != null && GodotObject.IsInstanceValid(v.Nodo))
			{
				Vector3 p = v.Inicio.Lerp(v.Fin, t);
				p.Y += Mathf.Sin(t * Mathf.Pi) * 0.45f;
				v.Nodo.GlobalPosition = p;
			}
			if (t >= 1.0f)
			{
				if (v.Nodo != null && GodotObject.IsInstanceValid(v.Nodo)) v.Nodo.QueueFree();
				v.Gestor?.PlantarC4EnPunto(v.Fin, v.Normal);
				_vuelosC4.RemoveAt(i);
			}
		}
	}

	public Vector3 ObtenerOrigenVisualDisparo(Vector3 fallbackOrigen)
	{
		if (!_esHeadless && _rig != null && _rig.Visible)
			return _rig.ObtenerPosicionBocaCanon();
		return fallbackOrigen;
	}

	public void EjecutarAccionDisparo() => _rig?.ReproducirDisparo();
	public void EjecutarAccionRecarga() => _rig?.ReproducirRecarga();
	public void EjecutarAccionImpacto() => _rig?.ReproducirImpacto();
	public void EjecutarAccionKungFu(string anim, float dur) => _rig?.ReproducirAccionKungFu(anim, dur);

	public void EjecutarAccionPlantarC4(Vector3 hitPos, Vector3 hitNormal, bool enSuelo, GestorDestruccion gestor)
	{
		_rig?.ReproducirPlantarC4(enSuelo);
		_rig?.OcultarPropManoTemporalmente(0.24f);
		if (gestor == null) return;

		Vector3 mano = _rig != null ? _rig.ObtenerPosicionManoDerecha() : GlobalPosition + Vector3.Up * 1.3f;
		if (!_esHeadless && mano.DistanceTo(hitPos) > 2.2f)
		{
			var bloque = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.16f, 0.09f) },
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.23f) },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			gestor.AddChild(bloque);
			bloque.GlobalPosition = mano;
			_vuelosC4.Add(new VueloC4Remoto
			{
				Nodo = bloque,
				Inicio = mano,
				Fin = hitPos,
				Normal = hitNormal,
				Tiempo = 0.0f,
				Duracion = 0.15f,
				Gestor = gestor
			});
		}
		else
		{
			gestor.PlantarC4EnPunto(hitPos, hitNormal);
		}
	}

	public void EjecutarAccionDetonarC4(GestorDestruccion gestor)
	{
		_rig?.ReproducirDetonarC4();
		gestor?.DetonarTodosC4();
	}

	public void EjecutarAccionLanzarGranada(Vector3 origen, Vector3 dir, bool esAntitanque, GestorDestruccion gestor)
	{
		_rig?.ReproducirLanzarGranada();
		_rig?.OcultarPropManoTemporalmente(0.32f);
		gestor?.LanzarGranada(origen, dir, esAntitanqueRkg3: esAntitanque, soltarVerticalDesdeDron: false);
	}
}

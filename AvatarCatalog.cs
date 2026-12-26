using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Registro central de los 7 avatares optimizados, catálogo de armas limpias de o_s_s_vr,
/// perfil local persistente del jugador (3ª persona por defecto) y caché compartida.
/// </summary>
public static class AvatarCatalog
{
	public sealed class AvatarInfo
	{
		public int Id { get; init; }
		public string Codigo { get; init; }
		public string Nombre { get; init; }
		public string Rol { get; init; }
		public Color ColorAcento { get; init; }
		public string RutaGlb => $"res://assets/models/avatars/{Codigo}.glb";
		public string RutaThumb => $"res://assets/models/avatars/thumbs/{Codigo}.webp";
	}

	public const int VersionPerfilActual = 4;

	public sealed class PlayerProfile
	{
		[JsonPropertyName("perfil_version")] public int PerfilVersion { get; set; } = 0;
		[JsonPropertyName("avatar_id")] public int AvatarId { get; set; } = 0;
		[JsonPropertyName("nickname")] public string Nickname { get; set; } = "";
		[JsonPropertyName("ultima_ip_lan")] public string UltimaIpLan { get; set; } = "192.168.1.100";
		[JsonPropertyName("host_vps")] public string HostVps { get; set; } = "162.35.32.113";
		[JsonPropertyName("puerto_vps")] public int PuertoVps { get; set; } = 7780;
		[JsonPropertyName("vista_tercera_persona")] public bool VistaTerceraPersona { get; set; } = true;
		[JsonPropertyName("radio_canal")] public string RadioCanal { get; set; } = "";
		[JsonPropertyName("radio_volumen")] public float RadioVolumen { get; set; } = 0.65f;
		[JsonPropertyName("mic_habilitado")] public bool MicHabilitado { get; set; } = true;
		[JsonPropertyName("mic_dispositivo")] public string MicDispositivo { get; set; } = "Default";
		[JsonPropertyName("voz_global")] public bool VozGlobal { get; set; } = false;
		[JsonPropertyName("voz_volumen")] public float VozVolumen { get; set; } = 1.0f;
	}

	/// <summary>
	/// Nombre oficial activo en partida (el elegido por el jugador o el consecutivo asignado: player_01, player_02...).
	/// </summary>
	public static string NombreEnPartida { get; set; } = "player_01";

	public static string ObtenerNombreSolicitado()
	{
		string raw = (PerfilActual?.Nickname ?? "").Trim();
		if (string.IsNullOrWhiteSpace(raw) || raw.Equals("Operador", StringComparison.OrdinalIgnoreCase))
		{
			return "";
		}
		return raw;
	}

	public static string ObtenerNombreVisibleLocal()
	{
		string req = ObtenerNombreSolicitado();
		if (!string.IsNullOrWhiteSpace(NombreEnPartida)) return NombreEnPartida;
		return string.IsNullOrWhiteSpace(req) ? "player_01" : req;
	}

	public static bool EsAvatarFemenino(int avatarId) => avatarId == 0 || avatarId == 4 || avatarId == 5;

	public const string RutaAnimLibrary = "res://assets/animations/humanoid_combat.res";
	public const string RutaJumpOss = "res://assets/animations/jump_oss.res";
	public const string RutaLocoIdle = "res://assets/animations/loco_idle.res";
	public const string RutaLocoWalk = "res://assets/animations/loco_walk.res";
	public const string RutaLocoJog = "res://assets/animations/loco_jog.res";
	public const string RutaLocoRunMed = "res://assets/animations/loco_run_med.res";
	public const string RutaLocoRunFast = "res://assets/animations/loco_run_fast.res";
	public const string RutaLocoJump = "res://assets/animations/loco_jump.res";
	public const string RutaLocoClimb1m = "res://assets/animations/loco_climb_1m.res";
	public const string RutaLocoFallLoop = "res://assets/animations/loco_fall_loop.res";
	public const string RutaLocoLandSoft = "res://assets/animations/loco_land_soft.res";
	public const string RutaLocoLandHeavy = "res://assets/animations/loco_land_heavy.res";
	public const string RutaProneCrawl = "res://assets/animations/prone_crawl.res";
	public const string RutaProneCrawlBwd = "res://assets/animations/prone_crawl_bwd.res";
	public const string RutaProneCrawlLeft = "res://assets/animations/prone_crawl_left.res";
	public const string RutaProneCrawlRight = "res://assets/animations/prone_crawl_right.res";
	public const string RutaProneIdle = "res://assets/animations/prone_idle.res";
	public const string RutaProneEnter = "res://assets/animations/prone_enter.res";
	public const string RutaProneExit = "res://assets/animations/prone_exit.res";
	public const string RutaSitEnter = "res://assets/animations/sit_enter.res";
	public const string RutaSitIdle = "res://assets/animations/sit_idle.res";
	public const string RutaSitTalking = "res://assets/animations/sit_talking.res";
	public const string RutaSitExit = "res://assets/animations/sit_exit.res";
	public const string RutaKfIdle = "res://assets/animations/kf_idle.res";
	public const string RutaKfJab = "res://assets/animations/kf_jab.res";
	public const string RutaKfCross = "res://assets/animations/kf_cross.res";
	public const string RutaKfHook = "res://assets/animations/kf_hook.res";
	public const string RutaKfBoxing = "res://assets/animations/kf_boxing.res";
	public const string RutaKfKick = "res://assets/animations/kf_kick.res";
	public const string RutaKfBlock = "res://assets/animations/kf_block.res";
	public const string RutaKfRoll = "res://assets/animations/kf_roll.res";
	public const string RutaKfSlide = "res://assets/animations/kf_slide.res";
	public const string RutaKfTaunt = "res://assets/animations/kf_taunt.res";
	public const string RutaKfHitChest = "res://assets/animations/kf_hit_chest.res";
	public const string RutaKfHitHead = "res://assets/animations/kf_hit_head.res";
	public const string RutaKfKnockback = "res://assets/animations/kf_knockback.res";
	public const string RutaKfKatanaIdle = "res://assets/animations/kf_katana_idle.res";
	public const string RutaKfKatanaA = "res://assets/animations/kf_katana_a.res";
	public const string RutaKfKatanaB = "res://assets/animations/kf_katana_b.res";
	public const string RutaKfKatanaC = "res://assets/animations/kf_katana_c.res";
	public const string RutaKfKatanaHeavy = "res://assets/animations/kf_katana_heavy.res";
	public const string RutaKfKatanaDash = "res://assets/animations/kf_katana_dash.res";
	public const string RutaKfKatanaBlock = "res://assets/animations/kf_katana_block.res";
	public const string RutaKfKatanaDraw = "res://assets/animations/kf_katana_draw.res";
	public const string RutaKfKatanaSheath = "res://assets/animations/kf_katana_sheath.res";
	public const string RutaRifleM16 = "res://assets/models/weapons/m16a2_clean.glb";
	public const string RutaDesertEagle = "res://assets/models/weapons/desert_eagle_clean.glb";
	public const string RutaSmg = "res://assets/models/weapons/smg_clean.glb";
	public const string RutaSniper50Cal = "res://assets/models/weapons/sniper_50cal_clean.glb";
	public const string RutaMinigun = "res://assets/models/weapons/minigun_clean.glb";
	public const string RutaFlamethrower = "res://assets/models/weapons/flamethrower_clean.glb";
	public const string RutaChainsaw = "res://assets/models/weapons/chainsaw_clean.glb";
	public const string RutaTwinDshk = "res://assets/models/weapons/twin_dshk_clean.glb";
	public const string RutaGrappleGun = "res://assets/models/weapons/grapple_gun_clean.glb";
	public const string RutaRevolver = "res://assets/models/weapons/revolver_clean.glb";
	public const string RutaCuchillo = "res://assets/models/weapons/knife_clean.glb";
	public const string RutaPalanca = "res://assets/models/weapons/crowbar_clean.glb";
	public const string RutaKatana = "res://assets/models/weapons/katana_clean.glb";
	public const string RutaKatanaVaina = "res://assets/models/weapons/katana_sheath_clean.glb";

	private const string RutaPerfil = "user://player_profile.json";

	public static readonly IReadOnlyList<AvatarInfo> Avatares = new[]
	{
		new AvatarInfo { Id = 0, Codigo = "avatar_01", Nombre = "Operador Alfa",    Rol = "Asalto Urbano",     ColorAcento = new Color(0.24f, 0.78f, 1.00f) },
		new AvatarInfo { Id = 1, Codigo = "avatar_02", Nombre = "Táctico Bravo",    Rol = "Infiltración",      ColorAcento = new Color(0.28f, 0.92f, 0.56f) },
		new AvatarInfo { Id = 2, Codigo = "avatar_03", Nombre = "Comando Charlie",  Rol = "Demoliciones",      ColorAcento = new Color(1.00f, 0.64f, 0.22f) },
		new AvatarInfo { Id = 3, Codigo = "avatar_04", Nombre = "Vanguardia Delta", Rol = "Choque Pesado",     ColorAcento = new Color(0.95f, 0.34f, 0.34f) },
		new AvatarInfo { Id = 4, Codigo = "avatar_05", Nombre = "Explorador Eco",   Rol = "Reconocimiento",    ColorAcento = new Color(0.70f, 0.52f, 1.00f) },
		new AvatarInfo { Id = 5, Codigo = "avatar_06", Nombre = "Asalto Foxtrot",   Rol = "Fuerza Especial",   ColorAcento = new Color(1.00f, 0.84f, 0.28f) },
		new AvatarInfo { Id = 6, Codigo = "avatar_07", Nombre = "Fuerza Golf",      Rol = "Ingeniero Táctico", ColorAcento = new Color(0.32f, 0.94f, 0.86f) },
	};

	private static PlayerProfile _perfil;
	private static AnimationLibrary _cacheAnimLib;
	private static readonly Dictionary<string, PackedScene> _cacheEscenasArma = new();

	public static PlayerProfile PerfilActual
	{
		get
		{
			if (_perfil == null) CargarPerfil();
			return _perfil;
		}
	}

	public static AvatarInfo Obtener(int id)
	{
		int idx = Mathf.Clamp(id, 0, Avatares.Count - 1);
		return Avatares[idx];
	}

	public static void CargarPerfil()
	{
		if (FileAccess.FileExists(RutaPerfil))
		{
			try
			{
				using var f = FileAccess.Open(RutaPerfil, FileAccess.ModeFlags.Read);
				if (f != null)
				{
					var parsed = JsonSerializer.Deserialize<PlayerProfile>(f.GetAsText());
					if (parsed != null)
					{
						parsed.AvatarId = Mathf.Clamp(parsed.AvatarId, 0, Avatares.Count - 1);
						if (parsed.Nickname == null) parsed.Nickname = "";
						if (string.IsNullOrWhiteSpace(parsed.HostVps)) parsed.HostVps = "162.35.32.113";
						bool migro = false;
						if (parsed.PerfilVersion < VersionPerfilActual)
						{
							if (parsed.PerfilVersion < 3)
							{
								parsed.VistaTerceraPersona = true;
								parsed.PuertoVps = 7780;
							}
							if (parsed.Nickname.Trim().Equals("Operador", StringComparison.OrdinalIgnoreCase))
							{
								parsed.Nickname = "";
							}
							if (parsed.VozVolumen <= 0.01f) parsed.VozVolumen = 1.0f;
							if (string.IsNullOrWhiteSpace(parsed.MicDispositivo)) parsed.MicDispositivo = "Default";
							parsed.PerfilVersion = VersionPerfilActual;
							migro = true;
						}
						if (parsed.PuertoVps <= 0 || parsed.PuertoVps > 65535) { parsed.PuertoVps = 7780; migro = true; }
						_perfil = parsed;
						NombreEnPartida = string.IsNullOrWhiteSpace(parsed.Nickname) ? "player_01" : parsed.Nickname.Trim();
						if (migro) GuardarPerfil();
						return;
					}
				}
			}
			catch (Exception ex)
			{
				GD.PushWarning($"[AVATAR] Error leyendo perfil, usando defaults: {ex.Message}");
			}
		}
		_perfil = new PlayerProfile
		{
			PerfilVersion = VersionPerfilActual,
			Nickname = "",
			VistaTerceraPersona = true,
			PuertoVps = 7780,
			MicHabilitado = true,
			MicDispositivo = "Default",
			VozGlobal = false,
			VozVolumen = 1.0f
		};
		NombreEnPartida = "player_01";
		GuardarPerfil();
	}

	public static void GuardarPerfil()
	{
		if (_perfil == null) _perfil = new PlayerProfile();
		_perfil.AvatarId = Mathf.Clamp(_perfil.AvatarId, 0, Avatares.Count - 1);
		try
		{
			using var f = FileAccess.Open(RutaPerfil, FileAccess.ModeFlags.Write);
			if (f != null)
			{
				var json = JsonSerializer.Serialize(_perfil, new JsonSerializerOptions { WriteIndented = true });
				f.StoreString(json);
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[AVATAR] Error guardando perfil: {ex.Message}");
		}
	}

	public static AnimationLibrary ObtenerAnimLibraryCompartida()
	{
		if (_cacheAnimLib == null && ResourceLoader.Exists(RutaAnimLibrary))
		{
			_cacheAnimLib = ResourceLoader.Load<AnimationLibrary>(RutaAnimLibrary);
			AsegurarAnimacionesLocomocionYProne(_cacheAnimLib);
			AsegurarAnimacionSaltoOss(_cacheAnimLib);
			AsegurarAnimacionSaltoLimpia(_cacheAnimLib);
			AsegurarAnimacionesSentado(_cacheAnimLib);
			AsegurarAnimacionesKungFu(_cacheAnimLib);
		}
		return _cacheAnimLib;
	}

	private static void AsegurarAnimacionesLocomocionYProne(AnimationLibrary lib)
	{
		if (lib == null) return;
		(string nombre, string ruta, Animation.LoopModeEnum loop)[] clips =
		{
			("loco_idle", RutaLocoIdle, Animation.LoopModeEnum.Linear),
			("loco_walk", RutaLocoWalk, Animation.LoopModeEnum.Linear),
			("loco_jog", RutaLocoJog, Animation.LoopModeEnum.Linear),
			("loco_run_med", RutaLocoRunMed, Animation.LoopModeEnum.Linear),
			("loco_run_fast", RutaLocoRunFast, Animation.LoopModeEnum.Linear),
			("loco_jump", RutaLocoJump, Animation.LoopModeEnum.None),
			("loco_climb_1m", RutaLocoClimb1m, Animation.LoopModeEnum.None),
			("loco_fall_loop", RutaLocoFallLoop, Animation.LoopModeEnum.Linear),
			("loco_land_soft", RutaLocoLandSoft, Animation.LoopModeEnum.None),
			("loco_land_heavy", RutaLocoLandHeavy, Animation.LoopModeEnum.None),
			("loco_lay_to_idle", "res://assets/animations/loco_lay_to_idle.res", Animation.LoopModeEnum.None),
			("prone_crawl", RutaProneCrawl, Animation.LoopModeEnum.Linear),
			("prone_crawl_bwd", RutaProneCrawlBwd, Animation.LoopModeEnum.Linear),
			("prone_crawl_left", RutaProneCrawlLeft, Animation.LoopModeEnum.Linear),
			("prone_crawl_right", RutaProneCrawlRight, Animation.LoopModeEnum.Linear),
			("prone_idle", RutaProneIdle, Animation.LoopModeEnum.Linear),
			("prone_enter", RutaProneEnter, Animation.LoopModeEnum.None),
			("prone_exit", RutaProneExit, Animation.LoopModeEnum.None),
		};
		foreach (var (nombre, ruta, loop) in clips)
		{
			if (!ResourceLoader.Exists(ruta)) continue;
			var anim = ResourceLoader.Load<Animation>(ruta);
			if (anim != null)
			{
				anim.LoopMode = loop;
				if (lib.HasAnimation(nombre)) lib.RemoveAnimation(nombre);
				lib.AddAnimation(nombre, anim);
			}
		}
	}

	private static void AsegurarAnimacionesSentado(AnimationLibrary lib)
	{
		if (lib == null) return;
		(string nombre, string ruta, Animation.LoopModeEnum loop)[] clips =
		{
			("sit_enter", RutaSitEnter, Animation.LoopModeEnum.None),
			("sit_idle", RutaSitIdle, Animation.LoopModeEnum.Linear),
			("sit_talking", RutaSitTalking, Animation.LoopModeEnum.Linear),
			("sit_exit", RutaSitExit, Animation.LoopModeEnum.None),
		};
		foreach (var (nombre, ruta, loop) in clips)
		{
			if (lib.HasAnimation(nombre) || !ResourceLoader.Exists(ruta)) continue;
			var anim = ResourceLoader.Load<Animation>(ruta);
			if (anim != null)
			{
				anim.LoopMode = loop;
				lib.AddAnimation(nombre, anim);
			}
		}
	}

	private static void AsegurarAnimacionesKungFu(AnimationLibrary lib)
	{
		if (lib == null) return;
		(string nombre, string ruta, Animation.LoopModeEnum loop)[] clips =
		{
			("kf_idle", RutaKfIdle, Animation.LoopModeEnum.Linear),
			("kf_jab", RutaKfJab, Animation.LoopModeEnum.None),
			("kf_cross", RutaKfCross, Animation.LoopModeEnum.None),
			("kf_hook", RutaKfHook, Animation.LoopModeEnum.None),
			("kf_boxing", RutaKfBoxing, Animation.LoopModeEnum.None),
			("kf_kick", RutaKfKick, Animation.LoopModeEnum.None),
			("kf_block", RutaKfBlock, Animation.LoopModeEnum.Linear),
			("kf_roll", RutaKfRoll, Animation.LoopModeEnum.None),
			("kf_slide", RutaKfSlide, Animation.LoopModeEnum.Linear),
			("kf_taunt", RutaKfTaunt, Animation.LoopModeEnum.None),
			("kf_hit_chest", RutaKfHitChest, Animation.LoopModeEnum.None),
			("kf_hit_head", RutaKfHitHead, Animation.LoopModeEnum.None),
			("kf_knockback", RutaKfKnockback, Animation.LoopModeEnum.None),
			("kf_katana_idle", RutaKfKatanaIdle, Animation.LoopModeEnum.Linear),
			("kf_katana_a", RutaKfKatanaA, Animation.LoopModeEnum.None),
			("kf_katana_b", RutaKfKatanaB, Animation.LoopModeEnum.None),
			("kf_katana_c", RutaKfKatanaC, Animation.LoopModeEnum.None),
			("kf_katana_heavy", RutaKfKatanaHeavy, Animation.LoopModeEnum.None),
			("kf_katana_dash", RutaKfKatanaDash, Animation.LoopModeEnum.None),
			("kf_katana_block", RutaKfKatanaBlock, Animation.LoopModeEnum.Linear),
			("kf_katana_draw", RutaKfKatanaDraw, Animation.LoopModeEnum.None),
			("kf_katana_sheath", RutaKfKatanaSheath, Animation.LoopModeEnum.None),
			// Combate cuerpo a cuerpo y caídas adicionales (UAL2)
			("kf_ninja_jump_start", "res://assets/animations/kf_ninja_jump_start.res", Animation.LoopModeEnum.None),
			("kf_ninja_jump_loop", "res://assets/animations/kf_ninja_jump_loop.res", Animation.LoopModeEnum.Linear),
			("kf_slide_start", "res://assets/animations/kf_slide_start.res", Animation.LoopModeEnum.None),
			("kf_slide_exit", "res://assets/animations/kf_slide_exit.res", Animation.LoopModeEnum.None),
			("kf_hook_rec", "res://assets/animations/kf_hook_rec.res", Animation.LoopModeEnum.None),
			// Katana: desenfunde/enfunde alternativos y ataques/combos completos (Pro Sword + UAL1/UAL2)
			("kf_katana_draw_2", "res://assets/animations/kf_katana_draw_2.res", Animation.LoopModeEnum.None),
			("kf_katana_sheath_2", "res://assets/animations/kf_katana_sheath_2.res", Animation.LoopModeEnum.None),
			("kat_ual_attack", "res://assets/animations/kat_ual_attack.res", Animation.LoopModeEnum.None),
			("kat_ual_reg_combo", "res://assets/animations/kat_ual_reg_combo.res", Animation.LoopModeEnum.None),
			("kat_reg_a_rec", "res://assets/animations/kat_reg_a_rec.res", Animation.LoopModeEnum.None),
			("kat_reg_b_rec", "res://assets/animations/kat_reg_b_rec.res", Animation.LoopModeEnum.None),
			("kat_slash_1", "res://assets/animations/kat_slash_1.res", Animation.LoopModeEnum.None),
			("kat_slash_2", "res://assets/animations/kat_slash_2.res", Animation.LoopModeEnum.None),
			("kat_slash_3", "res://assets/animations/kat_slash_3.res", Animation.LoopModeEnum.None),
			("kat_slash_4", "res://assets/animations/kat_slash_4.res", Animation.LoopModeEnum.None),
			("kat_slash_5", "res://assets/animations/kat_slash_5.res", Animation.LoopModeEnum.None),
			("kat_attack_1", "res://assets/animations/kat_attack_1.res", Animation.LoopModeEnum.None),
			("kat_attack_2", "res://assets/animations/kat_attack_2.res", Animation.LoopModeEnum.None),
			("kat_attack_3", "res://assets/animations/kat_attack_3.res", Animation.LoopModeEnum.None),
			("kat_attack_4", "res://assets/animations/kat_attack_4.res", Animation.LoopModeEnum.None),
			// Especiales con espada
			("kat_kick", "res://assets/animations/kat_kick.res", Animation.LoopModeEnum.None),
			("kat_power_up", "res://assets/animations/kat_power_up.res", Animation.LoopModeEnum.None),
			("kat_casting_1", "res://assets/animations/kat_casting_1.res", Animation.LoopModeEnum.None),
			("kat_casting_2", "res://assets/animations/kat_casting_2.res", Animation.LoopModeEnum.None),
			// Locomoción completa con espada (walk/run/strafe/jump/turn/idle)
			("kat_walk_fwd", "res://assets/animations/kat_walk_fwd.res", Animation.LoopModeEnum.Linear),
			("kat_walk_back", "res://assets/animations/kat_walk_back.res", Animation.LoopModeEnum.Linear),
			("kat_run_fwd", "res://assets/animations/kat_run_fwd.res", Animation.LoopModeEnum.Linear),
			("kat_run_back", "res://assets/animations/kat_run_back.res", Animation.LoopModeEnum.Linear),
			("kat_strafe_l", "res://assets/animations/kat_strafe_l.res", Animation.LoopModeEnum.Linear),
			("kat_strafe_r", "res://assets/animations/kat_strafe_r.res", Animation.LoopModeEnum.Linear),
			("kat_strafe_run_l", "res://assets/animations/kat_strafe_run_l.res", Animation.LoopModeEnum.Linear),
			("kat_strafe_run_r", "res://assets/animations/kat_strafe_run_r.res", Animation.LoopModeEnum.Linear),
			("kat_jump_run", "res://assets/animations/kat_jump_run.res", Animation.LoopModeEnum.None),
			("kat_jump_idle", "res://assets/animations/kat_jump_idle.res", Animation.LoopModeEnum.None),
			("kat_turn_l", "res://assets/animations/kat_turn_l.res", Animation.LoopModeEnum.None),
			("kat_turn_r", "res://assets/animations/kat_turn_r.res", Animation.LoopModeEnum.None),
			("kat_turn_180_l", "res://assets/animations/kat_turn_180_l.res", Animation.LoopModeEnum.None),
			("kat_turn_180_r", "res://assets/animations/kat_turn_180_r.res", Animation.LoopModeEnum.None),
			("kat_idle_1", "res://assets/animations/kat_idle_1.res", Animation.LoopModeEnum.Linear),
			("kat_idle_2", "res://assets/animations/kat_idle_2.res", Animation.LoopModeEnum.Linear),
			("kat_idle_3", "res://assets/animations/kat_idle_3.res", Animation.LoopModeEnum.Linear),
			("kat_idle_4", "res://assets/animations/kat_idle_4.res", Animation.LoopModeEnum.Linear),
			// Bloqueo, agachado, impactos y muertes con espada
			("kat_block_in", "res://assets/animations/kat_block_in.res", Animation.LoopModeEnum.None),
			("kat_block_idle", "res://assets/animations/kat_block_idle.res", Animation.LoopModeEnum.Linear),
			("kat_block_out", "res://assets/animations/kat_block_out.res", Animation.LoopModeEnum.None),
			("kat_crouch_enter", "res://assets/animations/kat_crouch_enter.res", Animation.LoopModeEnum.None),
			("kat_crouch_exit", "res://assets/animations/kat_crouch_exit.res", Animation.LoopModeEnum.None),
			("kat_crouch_idle", "res://assets/animations/kat_crouch_idle.res", Animation.LoopModeEnum.Linear),
			("kat_crouch_move_1", "res://assets/animations/kat_crouch_move_1.res", Animation.LoopModeEnum.Linear),
			("kat_crouch_move_2", "res://assets/animations/kat_crouch_move_2.res", Animation.LoopModeEnum.Linear),
			("kat_crouch_block_in", "res://assets/animations/kat_crouch_block_in.res", Animation.LoopModeEnum.None),
			("kat_crouch_block_idle", "res://assets/animations/kat_crouch_block_idle.res", Animation.LoopModeEnum.Linear),
			("kat_crouch_block_hit", "res://assets/animations/kat_crouch_block_hit.res", Animation.LoopModeEnum.None),
			("kat_impact_1", "res://assets/animations/kat_impact_1.res", Animation.LoopModeEnum.None),
			("kat_impact_2", "res://assets/animations/kat_impact_2.res", Animation.LoopModeEnum.None),
			("kat_impact_3", "res://assets/animations/kat_impact_3.res", Animation.LoopModeEnum.None),
			("kat_death_1", "res://assets/animations/kat_death_1.res", Animation.LoopModeEnum.None),
			("kat_death_2", "res://assets/animations/kat_death_2.res", Animation.LoopModeEnum.None),
		};
		foreach (var (nombre, ruta, loop) in clips)
		{
			if (lib.HasAnimation(nombre) || !ResourceLoader.Exists(ruta)) continue;
			var anim = ResourceLoader.Load<Animation>(ruta);
			if (anim != null)
			{
				anim.LoopMode = loop;
				lib.AddAnimation(nombre, anim);
			}
		}
	}

	/// <summary>
	/// Registra la animación de salto exacta de D:\o_s_s ('jump_oss.res', retargeteada a SkeletonProfileHumanoid
	/// empezando en t=0.12s igual que o_s_s seek(0.12) para despegue instantáneo).
	/// </summary>
	private static void AsegurarAnimacionSaltoOss(AnimationLibrary lib)
	{
		if (lib == null || lib.HasAnimation("jump_oss")) return;
		if (!ResourceLoader.Exists(RutaJumpOss)) return;
		var anim = ResourceLoader.Load<Animation>(RutaJumpOss);
		if (anim != null)
		{
			anim.LoopMode = Animation.LoopModeEnum.None;
			lib.AddAnimation("jump_oss", anim);
		}
	}

	/// <summary>
	/// Corrige la animación 'rifle_jump' en memoria creando 'rifle_jump_clean' (estilo D:\o_s_s):
	/// 1) Endereza la rotación Yaw de Hips (-74° lateral -> frente limpio).
	/// 2) Elimina el levante artificial de Hips (+0.37m extra) dejando solo el encogimiento atlético natural.
	/// 3) Ajusta la duración de 0.60s -> ~0.97s para acompañar todo el arco de salto real sin congelarse en el aire.
	/// </summary>
	private static void AsegurarAnimacionSaltoLimpia(AnimationLibrary lib)
	{
		if (lib == null || !lib.HasAnimation("rifle_jump") || lib.HasAnimation("rifle_jump_clean")) return;
		var orig = lib.GetAnimation("rifle_jump");
		if (orig == null) return;

		var clean = (Animation)orig.Duplicate(true);
		const float factorTiempo = 1.62f;
		Quaternion corrYaw = new Quaternion(Vector3.Up, Mathf.DegToRad(68.0f));

		int trackCount = clean.GetTrackCount();
		for (int t = 0; t < trackCount; t++)
		{
			string path = clean.TrackGetPath(t).ToString();
			bool esHips = path.EndsWith(":Hips", StringComparison.OrdinalIgnoreCase);
			var tipo = clean.TrackGetType(t);
			int keyCount = clean.TrackGetKeyCount(t);

			if (esHips && tipo == Animation.TrackType.Position3D && keyCount > 0)
			{
				float minY = float.MaxValue;
				float maxY = float.MinValue;
				for (int k = 0; k < keyCount; k++)
				{
					Vector3 p = clean.TrackGetKeyValue(t, k).AsVector3();
					if (p.Y < minY) minY = p.Y;
					if (p.Y > maxY) maxY = p.Y;
				}
				float spanY = Mathf.Max(0.05f, maxY - minY);
				for (int k = 0; k < keyCount; k++)
				{
					Vector3 p = clean.TrackGetKeyValue(t, k).AsVector3();
					float norm = Mathf.Clamp((p.Y - minY) / spanY, 0.0f, 1.0f);
					// Base de cadera coherente con idle/walk (0.94m) + ligero tuck atlético de +0.09m
					clean.TrackSetKeyValue(t, k, new Vector3(0.0f, 0.94f + norm * 0.09f, 0.0f));
				}
			}
			else if (esHips && tipo == Animation.TrackType.Rotation3D && keyCount > 0)
			{
				for (int k = 0; k < keyCount; k++)
				{
					Quaternion q = clean.TrackGetKeyValue(t, k).AsQuaternion();
					clean.TrackSetKeyValue(t, k, (corrYaw * q).Normalized());
				}
			}

			// Estirar tiempos en orden inverso para no reordenar keyframes al ampliar la duración
			for (int k = keyCount - 1; k >= 0; k--)
			{
				double kt = clean.TrackGetKeyTime(t, k);
				clean.TrackSetKeyTime(t, k, kt * factorTiempo);
			}
		}

		clean.Length = Mathf.Max(0.85f, orig.Length * factorTiempo);
		clean.LoopMode = Animation.LoopModeEnum.None;
		lib.AddAnimation("rifle_jump_clean", clean);
	}

	public static PackedScene ObtenerEscenaArma(string rutaGlb)
	{
		if (string.IsNullOrEmpty(rutaGlb)) return null;
		if (!_cacheEscenasArma.TryGetValue(rutaGlb, out var ps))
		{
			if (ResourceLoader.Exists(rutaGlb))
			{
				ps = ResourceLoader.Load<PackedScene>(rutaGlb);
				_cacheEscenasArma[rutaGlb] = ps;
			}
		}
		return ps;
	}

	public static PackedScene ObtenerEscenaM16() => ObtenerEscenaArma(RutaRifleM16);
}

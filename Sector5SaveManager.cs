using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Sistema de guardado persistente de Sector 5 con 3 Ranuras de Jugador + Cuenta Admin:
/// - 3 Ranuras independientes para Cuenta Jugador (user://sector5_slot_1..3.json) + migración automática del save previo.
/// - Cuenta Admin independiente (user://sector5_save_admin.json) con todo liberado ($999,999, 19 armas, accesorios gratis).
/// - Guarda estado completo: posición exacta (X,Y,Z), rotación, HP/Energía, sector, fecha, mochila, puertas forzadas,
///   armas poseídas, accesorios de Armería (Silenciador, Cargador Ext., Mira/Láser, Compensador, Skins, Estela Katana),
///   vehículo propio y factura/deuda del Hospital con reloj real UTC de 24 horas.
/// </summary>
public static class Sector5SaveManager
{
	public const int TotalRanuras = 3;
	private const string RutaSaveJugadorLegacy = "user://sector5_save.json";
	private const string RutaSaveAdmin = "user://sector5_save_admin.json";
	private const string RutaPerfilCuenta = "user://sector5_cuenta_activa.txt";

	/// <summary>
	/// true = Cuenta ADMINISTRADOR (todo liberado: 19 armas, 200 HP/EN, $999,999, todos los accesorios/skins).
	/// false = Cuenta JUGADOR NORMAL (empieza en $0, manos desnudas, progresión real en la ranura activa 0..2).
	/// </summary>
	public static bool EsModoAdmin { get; private set; } = false;
	public static int RanuraActiva { get; private set; } = 0;
	/// <summary>Si es true al entrar al Mundo Abierto, restaura posición exacta, HP, energía y puertas forzadas.</summary>
	public static bool CargarDesdePartidaGuardada { get; set; } = false;
	private static bool _perfilCuentaCargado = false;

	private static string RutaRanura(int slot) => $"user://sector5_slot_{Mathf.Clamp(slot, 0, TotalRanuras - 1) + 1}.json";
	private static string RutaSaveActual => EsModoAdmin ? RutaSaveAdmin : RutaRanura(RanuraActiva);

	public enum TipoAccesorioArma
	{
		Silenciador = 0,
		CargadorExt = 1,
		MiraLaser = 2,
		Compensador = 3,
	}

	public const int PrecioSilenciadorUsd = 280;
	public const int PrecioCargadorExtUsd = 320;
	public const int PrecioMiraLaserUsd = 350;
	public const int PrecioCompensadorUsd = 300;
	public const int PrecioSkinArmaUsd = 200;
	public const int PrecioEstelaKatanaUsd = 240;

	public static readonly (string Nombre, Color? Tinte, float Metallic, float Roughness)[] SkinsArma =
	{
		("Estándar",      null,                              -1.0f, -1.0f),
		("Negro Táctico", new Color(0.18f, 0.19f, 0.22f),     0.45f, 0.42f),
		("Oro Maracay",   new Color(1.00f, 0.80f, 0.24f),     0.88f, 0.22f),
		("Cromo Plata",   new Color(0.86f, 0.90f, 0.96f),     0.92f, 0.16f),
		("Rojo Carmesí",  new Color(0.92f, 0.16f, 0.20f),     0.50f, 0.32f),
		("Cian Neón",     new Color(0.16f, 0.90f, 1.00f),     0.55f, 0.28f),
		("Camo Selva",    new Color(0.30f, 0.48f, 0.24f),     0.18f, 0.68f),
		("Fucsia Cyber",  new Color(0.96f, 0.22f, 0.72f),     0.60f, 0.28f),
	};

	public static readonly (string Nombre, Color Color)[] EstelasKatana =
	{
		("Verde Neón",     new Color(0.24f, 1.00f, 0.46f)),
		("Azul Eléctrico", new Color(0.18f, 0.78f, 1.00f)),
		("Rojo Sangre",    new Color(1.00f, 0.18f, 0.22f)),
		("Oro Samurai",    new Color(1.00f, 0.84f, 0.20f)),
		("Violeta Plasma", new Color(0.76f, 0.30f, 1.00f)),
		("Blanco Puro",    new Color(0.96f, 0.99f, 1.00f)),
	};

	public sealed class WeaponCustomData
	{
		[JsonPropertyName("sil_buy")] public bool SilenciadorComprado { get; set; } = false;
		[JsonPropertyName("sil_on")] public bool SilenciadorEquipado { get; set; } = false;
		[JsonPropertyName("mag_buy")] public bool CargadorExtComprado { get; set; } = false;
		[JsonPropertyName("mag_on")] public bool CargadorExtEquipado { get; set; } = false;
		[JsonPropertyName("opt_buy")] public bool MiraLaserComprada { get; set; } = false;
		[JsonPropertyName("opt_on")] public bool MiraLaserEquipada { get; set; } = false;
		[JsonPropertyName("cmp_buy")] public bool CompensadorComprado { get; set; } = false;
		[JsonPropertyName("cmp_on")] public bool CompensadorEquipado { get; set; } = false;
		[JsonPropertyName("skin_idx")] public int SkinIdx { get; set; } = 0;
		[JsonPropertyName("skins_buy")] public List<int> SkinsCompradas { get; set; } = new() { 0 };
		[JsonPropertyName("kat_estela")] public int KatanaEstelaIdx { get; set; } = 0;
		[JsonPropertyName("kat_estelas_buy")] public List<int> EstelasCompradas { get; set; } = new() { 0 };
	}

	public sealed class ResumenRanura
	{
		public int Indice;
		public bool Ocupada;
		public string Nombre = "";
		public int Dolares;
		public string Rango = "NOVATO";
		public string Sector = "";
		public string Fecha = "";
		public int ArmasCount;
		public int Deuda;
	}

	private static void MigrarLegacySiCorresponde()
	{
		string slot1 = RutaRanura(0);
		if (!FileAccess.FileExists(slot1) && FileAccess.FileExists(RutaSaveJugadorLegacy))
		{
			try
			{
				string txt = FileAccess.GetFileAsString(RutaSaveJugadorLegacy);
				using var fw = FileAccess.Open(slot1, FileAccess.ModeFlags.Write);
				fw?.StoreString(txt);
			}
			catch { }
		}
	}

	public static void AsegurarPerfilCuentaCargado()
	{
		if (_perfilCuentaCargado) return;
		_perfilCuentaCargado = true;
		MigrarLegacySiCorresponde();
		if (FileAccess.FileExists(RutaPerfilCuenta))
		{
			try
			{
				string t = FileAccess.GetFileAsString(RutaPerfilCuenta).Trim().ToLowerInvariant();
				if (t == "admin")
				{
					EsModoAdmin = true;
				}
				else if (t.StartsWith("jugador:"))
				{
					EsModoAdmin = false;
					if (int.TryParse(t.Substring("jugador:".Length), out int sl))
					{
						RanuraActiva = Mathf.Clamp(sl, 0, TotalRanuras - 1);
					}
				}
				else
				{
					EsModoAdmin = false;
				}
			}
			catch { EsModoAdmin = false; RanuraActiva = 0; }
		}
	}

	private static void GuardarPerfilCuenta()
	{
		try
		{
			using var f = FileAccess.Open(RutaPerfilCuenta, FileAccess.ModeFlags.Write);
			f?.StoreString(EsModoAdmin ? "admin" : $"jugador:{RanuraActiva}");
		}
		catch { }
	}

	public static void EstablecerModoAdmin(bool admin)
	{
		_perfilCuentaCargado = true;
		EsModoAdmin = admin;
		GuardarPerfilCuenta();
		_datos = null;
		Cargar();
	}

	public static void SeleccionarRanura(int slot)
	{
		_perfilCuentaCargado = true;
		EsModoAdmin = false;
		RanuraActiva = Mathf.Clamp(slot, 0, TotalRanuras - 1);
		GuardarPerfilCuenta();
		_datos = null;
		Cargar();
	}

	public static void ReiniciarCuentaJugadorDesdeCero()
	{
		EsModoAdmin = false;
		_perfilCuentaCargado = true;
		CargarDesdePartidaGuardada = false;
		GuardarPerfilCuenta();
		_datos = new SaveData();
		Guardar();
	}

	public static void BorrarRanura(int slot)
	{
		int sl = Mathf.Clamp(slot, 0, TotalRanuras - 1);
		string ruta = RutaRanura(sl);
		try
		{
			var vacio = new SaveData();
			using var f = FileAccess.Open(ruta, FileAccess.ModeFlags.Write);
			f?.StoreString(JsonSerializer.Serialize(vacio, new JsonSerializerOptions { WriteIndented = true }));
		}
		catch { }
		if (!EsModoAdmin && RanuraActiva == sl)
		{
			_datos = new SaveData();
		}
	}

	public static ResumenRanura ObtenerResumenRanura(int slot)
	{
		AsegurarPerfilCuentaCargado();
		int sl = Mathf.Clamp(slot, 0, TotalRanuras - 1);
		var res = new ResumenRanura { Indice = sl };
		string ruta = RutaRanura(sl);
		if (!FileAccess.FileExists(ruta)) return res;
		try
		{
			using var f = FileAccess.Open(ruta, FileAccess.ModeFlags.Read);
			if (f == null) return res;
			var d = JsonSerializer.Deserialize<SaveData>(f.GetAsText());
			if (d == null) return res;
			bool tieneAlgo = d.TienePartidaGuardada || d.Dolares > 0 || d.TotalGanadoUsd > 0 || (d.ArmasPoseidasOpen != null && d.ArmasPoseidasOpen.Count > 0);
			res.Ocupada = tieneAlgo;
			res.Nombre = string.IsNullOrWhiteSpace(d.NombreJugador) ? AvatarCatalog.ObtenerNombreVisibleLocal() : d.NombreJugador;
			res.Dolares = Math.Max(0, d.Dolares);
			res.Rango = CalcularRangoPorGanado(d.TotalGanadoUsd);
			res.Sector = string.IsNullOrWhiteSpace(d.SectorGuardado) ? "Residencias Coromoto" : d.SectorGuardado;
			res.Fecha = d.FechaGuardadoUtc ?? "";
			res.ArmasCount = d.ArmasPoseidasOpen?.Count ?? 0;
			res.Deuda = Math.Max(0, d.DeudaHospitalUsd);
		}
		catch { }
		return res;
	}

	private static SaveData CrearDatosAdminLiberados()
	{
		var d = new SaveData
		{
			Dolares = 999999,
			TotalGanadoUsd = 999999,
			NivelSaludMax = MaxNivelSalud,
			NivelEnergiaMax = MaxNivelEnergia,
			DeudaHospitalUsd = 0,
			DeudaVenceUnixUtc = 0,
			VehiculoPropioTipo = "Moto Urbana Admin",
			VehiculoPropioValorUsd = 25000,
			NombreJugador = AvatarCatalog.ObtenerNombreVisibleLocal(),
		};
		for (int i = 0; i < PreciosArmasUsd.Length; i++) d.ArmasPoseidasOpen.Add(i);
		return d;
	}

	public const int MaxNivelSalud = 5;   // 100 -> 200 HP (+20 por nivel)
	public const int MaxNivelEnergia = 4; // 100 -> 200 Energía (+25 por nivel)

	public const int PrecioBotiquinUsd = 150;
	public const int PrecioBebidaEnergiaUsd = 60;

	public sealed class ItemMochilaSave
	{
		[JsonPropertyName("nombre")] public string NombreDisplay { get; set; } = "";
		[JsonPropertyName("tipo")] public int TipoInt { get; set; } = 0;
		[JsonPropertyName("ruta_glb")] public string RutaGlb { get; set; } = "";
		[JsonPropertyName("tam_x")] public float TamX { get; set; } = 0.25f;
		[JsonPropertyName("tam_y")] public float TamY { get; set; } = 0.25f;
		[JsonPropertyName("tam_z")] public float TamZ { get; set; } = 0.25f;
		[JsonPropertyName("masa")] public float Masa { get; set; } = 1.0f;
		[JsonPropertyName("hp")] public float Hp { get; set; } = 20.0f;
		[JsonPropertyName("subtipo")] public int SubTipoLiviano { get; set; } = 0;
	}

	public sealed class SaveData
	{
		[JsonPropertyName("version")] public int Version { get; set; } = 2;
		[JsonPropertyName("tiene_guardado")] public bool TienePartidaGuardada { get; set; } = false;
		[JsonPropertyName("nombre_jugador")] public string NombreJugador { get; set; } = "";
		[JsonPropertyName("fecha_guardado")] public string FechaGuardadoUtc { get; set; } = "";
		[JsonPropertyName("sector_guardado")] public string SectorGuardado { get; set; } = "Residencias Coromoto";
		[JsonPropertyName("pos_x")] public float PosX { get; set; } = 0.0f;
		[JsonPropertyName("pos_y")] public float PosY { get; set; } = 0.0f;
		[JsonPropertyName("pos_z")] public float PosZ { get; set; } = 0.0f;
		[JsonPropertyName("yaw_rad")] public float YawRad { get; set; } = 0.0f;
		[JsonPropertyName("salud_actual")] public float SaludActual { get; set; } = 100.0f;
		[JsonPropertyName("energia_actual")] public float EnergiaActual { get; set; } = 100.0f;
		[JsonPropertyName("puertas_forzadas")] public List<string> PuertasForzadas { get; set; } = new();
		[JsonPropertyName("armas_custom")] public Dictionary<string, WeaponCustomData> ArmasCustom { get; set; } = new();
		[JsonPropertyName("dolares")] public int Dolares { get; set; } = 0;
		[JsonPropertyName("total_ganado_usd")] public int TotalGanadoUsd { get; set; } = 0;
		[JsonPropertyName("nivel_salud_max")] public int NivelSaludMax { get; set; } = 0;
		[JsonPropertyName("nivel_energia_max")] public int NivelEnergiaMax { get; set; } = 0;
		[JsonPropertyName("armas_poseidas_open")] public List<int> ArmasPoseidasOpen { get; set; } = new();
		[JsonPropertyName("deuda_hospital_usd")] public int DeudaHospitalUsd { get; set; } = 0;
		[JsonPropertyName("deuda_vence_unix_utc")] public long DeudaVenceUnixUtc { get; set; } = 0;
		[JsonPropertyName("vehiculo_propio_tipo")] public string VehiculoPropioTipo { get; set; } = "";
		[JsonPropertyName("vehiculo_propio_valor_usd")] public int VehiculoPropioValorUsd { get; set; } = 0;
		[JsonPropertyName("mochila")] public List<ItemMochilaSave> MochilaGuardada { get; set; } = new();
		[JsonPropertyName("muertes_open")] public int MuertesOpen { get; set; } = 0;
		[JsonPropertyName("autos_vendidos")] public int AutosVendidos { get; set; } = 0;
		[JsonPropertyName("cortes_aereos")] public int CortesAereos { get; set; } = 0;
		[JsonPropertyName("bajas_totales")] public int BajasTotales { get; set; } = 0;
	}

	// Precios progresivos en dólares ($) para desbloquear cada una de las 19 armas en Mundo Abierto
	public static readonly int[] PreciosArmasUsd =
	{
		650,  // 0: M16A2
		750,  // 1: Dual Desert Eagle .50
		850,  // 2: Dual SMGs
		1300, // 3: Sniper .50 Cal
		1900, // 4: Minigun M134
		1100, // 5: Lanzallamas M2
		900,  // 6: Motosierra Cyber
		2200, // 7: Twin DShK 12.7
		700,  // 8: Pistola de Gancho
		1500, // 9: RPG-7
		2500, // 10: ATGM Javelin
		600,  // 11: Mina C-4
		400,  // 12: Granada M67
		550,  // 13: Granada AT RKG-3
		3500, // 14: Designador Satélite
		300,  // 15: Granada Humo M18
		450,  // 16: Revólver .44 Magnum
		200,  // 17: Cuchillo Táctico
		250,  // 18: Palanca Industrial
	};

	private static SaveData _datos;
	public static event Action<int> AlPagarDeudaAutomatica;

	public static SaveData Datos
	{
		get
		{
			if (_datos == null) Cargar();
			return _datos;
		}
	}

	public static int Dolares => Datos.Dolares;
	public static int DeudaHospitalUsd => Datos.DeudaHospitalUsd;
	public static bool TieneDeudaHospital => Datos.DeudaHospitalUsd > 0;
	public static float ObtenerSaludMaxima() => 100.0f + Mathf.Clamp(Datos.NivelSaludMax, 0, MaxNivelSalud) * 20.0f;
	public static float ObtenerEnergiaMaxima() => 100.0f + Mathf.Clamp(Datos.NivelEnergiaMax, 0, MaxNivelEnergia) * 25.0f;
	public static int ObtenerPrecioMejoraSalud() => 600 + Mathf.Clamp(Datos.NivelSaludMax, 0, MaxNivelSalud) * 250;
	public static int ObtenerPrecioMejoraEnergia() => 500 + Mathf.Clamp(Datos.NivelEnergiaMax, 0, MaxNivelEnergia) * 200;

	public static int ObtenerPrecioArma(int idx)
	{
		if (idx < 0 || idx >= PreciosArmasUsd.Length) return 500;
		return PreciosArmasUsd[idx];
	}

	private static string CalcularRangoPorGanado(int t)
	{
		if (t >= 25000) return "LEYENDA DE MARACAY";
		if (t >= 12000) return "JEFE DE LA COROMOTO";
		if (t >= 5500) return "VETERANO TÁCTICO";
		if (t >= 2200) return "MERCENARIO";
		if (t >= 600) return "CALLEJERO";
		return "NOVATO";
	}

	public static string ObtenerRangoActual()
	{
		if (EsModoAdmin) return "ADMINISTRADOR";
		return CalcularRangoPorGanado(Datos.TotalGanadoUsd);
	}

	public static void Cargar()
	{
		AsegurarPerfilCuentaCargado();
		if (FileAccess.FileExists(RutaSaveActual))
		{
			try
			{
				using var f = FileAccess.Open(RutaSaveActual, FileAccess.ModeFlags.Read);
				if (f != null)
				{
					var parsed = JsonSerializer.Deserialize<SaveData>(f.GetAsText());
					if (parsed != null)
					{
						parsed.Dolares = Math.Max(0, parsed.Dolares);
						parsed.TotalGanadoUsd = Math.Max(0, parsed.TotalGanadoUsd);
						parsed.NivelSaludMax = Mathf.Clamp(parsed.NivelSaludMax, 0, MaxNivelSalud);
						parsed.NivelEnergiaMax = Mathf.Clamp(parsed.NivelEnergiaMax, 0, MaxNivelEnergia);
						parsed.DeudaHospitalUsd = Math.Max(0, parsed.DeudaHospitalUsd);
						parsed.ArmasPoseidasOpen ??= new List<int>();
						parsed.MochilaGuardada ??= new List<ItemMochilaSave>();
						parsed.PuertasForzadas ??= new List<string>();
						parsed.ArmasCustom ??= new Dictionary<string, WeaponCustomData>();
						parsed.VehiculoPropioTipo ??= "";
						if (EsModoAdmin)
						{
							// Asegurar que Admin siempre mantenga saldo, 19 armas y stats al máximo preservando skins/accesorios elegidos!
							parsed.Dolares = Math.Max(parsed.Dolares, 999999);
							parsed.NivelSaludMax = MaxNivelSalud;
							parsed.NivelEnergiaMax = MaxNivelEnergia;
							parsed.DeudaHospitalUsd = 0;
							for (int i = 0; i < PreciosArmasUsd.Length; i++)
							{
								if (!parsed.ArmasPoseidasOpen.Contains(i)) parsed.ArmasPoseidasOpen.Add(i);
							}
						}
						_datos = parsed;
						return;
					}
				}
			}
			catch (Exception ex)
			{
				GD.PushWarning($"[SAVE] Error leyendo {RutaSaveActual}, creando partida limpia: {ex.Message}");
			}
		}
		_datos = EsModoAdmin ? CrearDatosAdminLiberados() : new SaveData();
		Guardar();
	}

	public static void Guardar()
	{
		AsegurarPerfilCuentaCargado();
		if (_datos == null) _datos = EsModoAdmin ? CrearDatosAdminLiberados() : new SaveData();
		try
		{
			using var f = FileAccess.Open(RutaSaveActual, FileAccess.ModeFlags.Write);
			if (f != null)
			{
				var json = JsonSerializer.Serialize(_datos, new JsonSerializerOptions { WriteIndented = true });
				f.StoreString(json);
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[SAVE] Error guardando {RutaSaveActual}: {ex.Message}");
		}
	}

	public static void GuardarEstadoEnPartida(Vector3 pos, float yawRad, float salud, float energia, string sector, IEnumerable<string> puertasForzadas = null)
	{
		var d = Datos;
		d.TienePartidaGuardada = true;
		d.NombreJugador = AvatarCatalog.ObtenerNombreVisibleLocal();
		d.FechaGuardadoUtc = DateTime.Now.ToString("dd/MM HH:mm");
		d.SectorGuardado = string.IsNullOrWhiteSpace(sector) ? "Residencias Coromoto" : sector;
		d.PosX = pos.X;
		d.PosY = pos.Y;
		d.PosZ = pos.Z;
		d.YawRad = yawRad;
		d.SaludActual = Mathf.Clamp(salud, 15.0f, ObtenerSaludMaxima());
		d.EnergiaActual = Mathf.Clamp(energia, 10.0f, ObtenerEnergiaMaxima());
		if (puertasForzadas != null)
		{
			var set = new HashSet<string>(d.PuertasForzadas);
			foreach (var p in puertasForzadas)
			{
				if (!string.IsNullOrWhiteSpace(p)) set.Add(p);
			}
			d.PuertasForzadas = new List<string>(set);
		}
		Guardar();
	}

	// =========================================================================
	// ARMERÍA: Accesorios 3D, Silenciadores, Expansiones, Skins y Estela Katana
	// =========================================================================
	public static bool ArmaAdmiteSilenciador(int idx) => idx == 0 || idx == 1 || idx == 2 || idx == 3 || idx == 4 || idx == 16;
	public static bool ArmaAdmiteCargadorExt(int idx) => idx == 0 || idx == 1 || idx == 2 || idx == 3 || idx == 4 || idx == 7 || idx == 16;
	public static bool ArmaAdmiteMiraLaser(int idx) => idx == 0 || idx == 1 || idx == 2 || idx == 3 || idx == 4 || idx == 5 || idx == 7 || idx == 8 || idx == 9 || idx == 10 || idx == 16;
	public static bool ArmaAdmiteCompensador(int idx) => idx == 0 || idx == 1 || idx == 2 || idx == 3 || idx == 4 || idx == 7 || idx == 16;

	public static WeaponCustomData ObtenerConfigArma(int idx)
	{
		string key = idx.ToString();
		Datos.ArmasCustom ??= new Dictionary<string, WeaponCustomData>();
		if (!Datos.ArmasCustom.TryGetValue(key, out var cfg) || cfg == null)
		{
			cfg = new WeaponCustomData();
			Datos.ArmasCustom[key] = cfg;
		}
		cfg.SkinsCompradas ??= new List<int> { 0 };
		if (!cfg.SkinsCompradas.Contains(0)) cfg.SkinsCompradas.Add(0);
		cfg.EstelasCompradas ??= new List<int> { 0 };
		if (!cfg.EstelasCompradas.Contains(0)) cfg.EstelasCompradas.Add(0);
		return cfg;
	}

	public static bool TieneSilenciadorActivo(int idx) => ArmaAdmiteSilenciador(idx) && ObtenerConfigArma(idx).SilenciadorEquipado;
	public static bool TieneCargadorExtActivo(int idx) => ArmaAdmiteCargadorExt(idx) && ObtenerConfigArma(idx).CargadorExtEquipado;
	public static bool TieneMiraLaserActiva(int idx) => ArmaAdmiteMiraLaser(idx) && ObtenerConfigArma(idx).MiraLaserEquipada;
	public static bool TieneCompensadorActivo(int idx) => ArmaAdmiteCompensador(idx) && ObtenerConfigArma(idx).CompensadorEquipado;

	public static Color ObtenerColorEstelaKatana()
	{
		int idx = Mathf.Clamp(ObtenerConfigArma(19).KatanaEstelaIdx, 0, EstelasKatana.Length - 1);
		return EstelasKatana[idx].Color;
	}

	public static bool ComprarOAlternarAccesorio(int armaIdx, TipoAccesorioArma tipo, out string msg)
	{
		if (armaIdx != 19 && !PoseeArmaEnOpen(armaIdx))
		{
			msg = "Primero desbloquea/compra esta arma";
			return false;
		}
		var cfg = ObtenerConfigArma(armaIdx);
		bool comprado = tipo switch
		{
			TipoAccesorioArma.Silenciador => cfg.SilenciadorComprado,
			TipoAccesorioArma.CargadorExt => cfg.CargadorExtComprado,
			TipoAccesorioArma.MiraLaser => cfg.MiraLaserComprada,
			_ => cfg.CompensadorComprado,
		};
		int precio = tipo switch
		{
			TipoAccesorioArma.Silenciador => PrecioSilenciadorUsd,
			TipoAccesorioArma.CargadorExt => PrecioCargadorExtUsd,
			TipoAccesorioArma.MiraLaser => PrecioMiraLaserUsd,
			_ => PrecioCompensadorUsd,
		};
		string nombre = tipo switch
		{
			TipoAccesorioArma.Silenciador => "Silenciador Táctico",
			TipoAccesorioArma.CargadorExt => "Cargador Extendido (+50%)",
			TipoAccesorioArma.MiraLaser => "Mira + Láser Táctico",
			_ => "Compensador de Cañón",
		};

		if (!comprado && !EsModoAdmin)
		{
			if (Datos.Dolares < precio)
			{
				msg = $"Necesitas ${precio:N0} para {nombre} (Saldo: ${Datos.Dolares:N0})";
				return false;
			}
			Datos.Dolares -= precio;
		}

		bool ahoraOn;
		switch (tipo)
		{
			case TipoAccesorioArma.Silenciador:
				ahoraOn = !comprado || !cfg.SilenciadorEquipado;
				cfg.SilenciadorComprado = true;
				cfg.SilenciadorEquipado = ahoraOn;
				break;
			case TipoAccesorioArma.CargadorExt:
				ahoraOn = !comprado || !cfg.CargadorExtEquipado;
				cfg.CargadorExtComprado = true;
				cfg.CargadorExtEquipado = ahoraOn;
				break;
			case TipoAccesorioArma.MiraLaser:
				ahoraOn = !comprado || !cfg.MiraLaserEquipada;
				cfg.MiraLaserComprada = true;
				cfg.MiraLaserEquipada = ahoraOn;
				break;
			default:
				ahoraOn = !comprado || !cfg.CompensadorEquipado;
				cfg.CompensadorComprado = true;
				cfg.CompensadorEquipado = ahoraOn;
				break;
		}
		Guardar();
		msg = !comprado && !EsModoAdmin
			? $"✔ COMPRADO Y EQUIPADO: {nombre} (-${precio:N0})"
			: (ahoraOn ? $"✔ EQUIPADO: {nombre}" : $"○ DESEQUIPADO: {nombre}");
		return true;
	}

	public static bool ComprarOEquiparSkinArma(int armaIdx, int skinIdx, out string msg)
	{
		skinIdx = Mathf.Clamp(skinIdx, 0, SkinsArma.Length - 1);
		if (armaIdx != 19 && !PoseeArmaEnOpen(armaIdx))
		{
			msg = "Primero desbloquea/compra esta arma";
			return false;
		}
		var cfg = ObtenerConfigArma(armaIdx);
		bool yaTiene = skinIdx == 0 || EsModoAdmin || cfg.SkinsCompradas.Contains(skinIdx);
		if (!yaTiene)
		{
			if (Datos.Dolares < PrecioSkinArmaUsd)
			{
				msg = $"Necesitas ${PrecioSkinArmaUsd:N0} para Skin {SkinsArma[skinIdx].Nombre}";
				return false;
			}
			Datos.Dolares -= PrecioSkinArmaUsd;
			cfg.SkinsCompradas.Add(skinIdx);
		}
		cfg.SkinIdx = skinIdx;
		Guardar();
		msg = !yaTiene
			? $"🎨 SKIN {SkinsArma[skinIdx].Nombre.ToUpperInvariant()} COMPRADA (-${PrecioSkinArmaUsd:N0})"
			: $"🎨 SKIN EQUIPADA: {SkinsArma[skinIdx].Nombre.ToUpperInvariant()}";
		return true;
	}

	public static bool ComprarOEquiparEstelaKatana(int estelaIdx, out string msg)
	{
		estelaIdx = Mathf.Clamp(estelaIdx, 0, EstelasKatana.Length - 1);
		var cfg = ObtenerConfigArma(19);
		bool yaTiene = estelaIdx == 0 || EsModoAdmin || cfg.EstelasCompradas.Contains(estelaIdx);
		if (!yaTiene)
		{
			if (Datos.Dolares < PrecioEstelaKatanaUsd)
			{
				msg = $"Necesitas ${PrecioEstelaKatanaUsd:N0} para Estela {EstelasKatana[estelaIdx].Nombre}";
				return false;
			}
			Datos.Dolares -= PrecioEstelaKatanaUsd;
			cfg.EstelasCompradas.Add(estelaIdx);
		}
		cfg.KatanaEstelaIdx = estelaIdx;
		Guardar();
		msg = !yaTiene
			? $"⚔ ESTELA {EstelasKatana[estelaIdx].Nombre.ToUpperInvariant()} COMPRADA (-${PrecioEstelaKatanaUsd:N0})"
			: $"⚔ ESTELA KATANA: {EstelasKatana[estelaIdx].Nombre.ToUpperInvariant()}";
		return true;
	}

	public static bool PoseeArmaEnOpen(int idx)
	{
		if (EsModoAdmin) return true;
		if (idx == 19) return true; // Katana Samurai siempre personalizable
		return Datos.ArmasPoseidasOpen.Contains(idx);
	}

	public static void DesbloquearArmaEnOpen(int idx, bool guardar = true)
	{
		if (idx < 0 || idx >= PreciosArmasUsd.Length) return;
		if (!Datos.ArmasPoseidasOpen.Contains(idx))
		{
			Datos.ArmasPoseidasOpen.Add(idx);
			if (guardar) Guardar();
		}
	}

	public static bool ComprarArmaEnOpen(int idx, out string msg)
	{
		if (idx < 0 || idx >= PreciosArmasUsd.Length) { msg = "Arma inválida"; return false; }
		if (PoseeArmaEnOpen(idx)) { msg = "Ya tienes esta arma"; return true; }
		int precio = ObtenerPrecioArma(idx);
		if (Datos.Dolares < precio)
		{
			msg = $"Te faltan ${precio - Datos.Dolares:N0} (cuesta ${precio:N0})";
			return false;
		}
		Datos.Dolares -= precio;
		Datos.ArmasPoseidasOpen.Add(idx);
		Guardar();
		MenuArmasHolografico.ObtenerResumenArma(idx, out string corto, out _, out _);
		msg = $"🔫 COMPRASTE {corto} por ${precio:N0} (Saldo: ${Datos.Dolares:N0})";
		return true;
	}

	public static bool GastarDolares(int monto)
	{
		if (monto <= 0) return true;
		if (EsModoAdmin) return true;
		if (Datos.Dolares < monto) return false;
		Datos.Dolares -= monto;
		Guardar();
		return true;
	}

	public static bool ComprarMejoraSalud(out string msg)
	{
		if (Datos.NivelSaludMax >= MaxNivelSalud) { msg = "HP Máximo al tope (200 HP)"; return false; }
		int precio = ObtenerPrecioMejoraSalud();
		if (Datos.Dolares < precio) { msg = $"Necesitas ${precio:N0} para mejorar HP Máx"; return false; }
		Datos.Dolares -= precio;
		Datos.NivelSaludMax++;
		Guardar();
		msg = $"❤ SALUD MÁXIMA MEJORADA A {ObtenerSaludMaxima():F0} HP (-${precio:N0})";
		return true;
	}

	public static bool ComprarMejoraEnergia(out string msg)
	{
		if (Datos.NivelEnergiaMax >= MaxNivelEnergia) { msg = "Energía Máxima al tope (200)"; return false; }
		int precio = ObtenerPrecioMejoraEnergia();
		if (Datos.Dolares < precio) { msg = $"Necesitas ${precio:N0} para mejorar Energía Máx"; return false; }
		Datos.Dolares -= precio;
		Datos.NivelEnergiaMax++;
		Guardar();
		msg = $"⚡ ENERGÍA MÁXIMA MEJORADA A {ObtenerEnergiaMaxima():F0} (-${precio:N0})";
		return true;
	}

	public static void RegistrarVehiculoPropio(string tipo, int valorUsd)
	{
		if (string.IsNullOrWhiteSpace(tipo) || valorUsd <= 0) return;
		if (valorUsd >= Datos.VehiculoPropioValorUsd || string.IsNullOrEmpty(Datos.VehiculoPropioTipo))
		{
			Datos.VehiculoPropioTipo = tipo;
			Datos.VehiculoPropioValorUsd = valorUsd;
			Guardar();
		}
	}

	public static void GanarDolares(int monto, bool guardar = true)
	{
		if (monto <= 0) return;
		Datos.Dolares += monto;
		Datos.TotalGanadoUsd += monto;

		// Pago automático de la factura del Hospital apenas alcanzas el saldo antes de las 24h!
		if (Datos.DeudaHospitalUsd > 0 && Datos.Dolares >= Datos.DeudaHospitalUsd)
		{
			int pagado = Datos.DeudaHospitalUsd;
			Datos.Dolares -= pagado;
			Datos.DeudaHospitalUsd = 0;
			Datos.DeudaVenceUnixUtc = 0;
			if (guardar) Guardar();
			AlPagarDeudaAutomatica?.Invoke(pagado);
			return;
		}
		if (guardar) Guardar();
	}

	public static void CobrarConsultaHospital(int costo, out int pagadoAlInstante, out int agregadoADeuda)
	{
		if (EsModoAdmin)
		{
			pagadoAlInstante = 0;
			agregadoADeuda = 0;
			return;
		}
		pagadoAlInstante = Math.Min(Datos.Dolares, costo);
		Datos.Dolares -= pagadoAlInstante;
		agregadoADeuda = Math.Max(0, costo - pagadoAlInstante);
		if (agregadoADeuda > 0)
		{
			Datos.DeudaHospitalUsd += agregadoADeuda;
			if (Datos.DeudaVenceUnixUtc <= 0)
			{
				Datos.DeudaVenceUnixUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400L;
			}
		}
		Guardar();
	}

	public static void RegistrarFacturaHospitalMuerte(int costoFactura, out int pagadoAlInstante, out int deudaNueva, out int deudaTotal)
	{
		if (EsModoAdmin)
		{
			pagadoAlInstante = 0;
			deudaNueva = 0;
			deudaTotal = 0;
			return;
		}
		Datos.MuertesOpen++;
		Datos.ArmasPoseidasOpen.Clear();

		pagadoAlInstante = Math.Min(Datos.Dolares, costoFactura);
		Datos.Dolares -= pagadoAlInstante;
		deudaNueva = Math.Max(0, costoFactura - pagadoAlInstante);
		if (deudaNueva > 0)
		{
			Datos.DeudaHospitalUsd += deudaNueva;
			if (Datos.DeudaVenceUnixUtc <= 0)
			{
				Datos.DeudaVenceUnixUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400L;
			}
		}
		deudaTotal = Datos.DeudaHospitalUsd;
		Guardar();
	}

	public static long SegundosRestantesDeuda24h()
	{
		if (Datos.DeudaHospitalUsd <= 0 || Datos.DeudaVenceUnixUtc <= 0) return 0;
		long ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		return Math.Max(0L, Datos.DeudaVenceUnixUtc - ahora);
	}

	public static string FormatearTiempoRestanteDeuda()
	{
		long seg = SegundosRestantesDeuda24h();
		long h = seg / 3600;
		long m = (seg % 3600) / 60;
		long s = seg % 60;
		return $"{h:D2}:{m:D2}:{s:D2}";
	}

	public static bool EvaluarVencimientoDeuda24h(out bool pagoAuto, out int montoAuto, out bool embargoEjecutado, out string mensaje)
	{
		pagoAuto = false;
		montoAuto = 0;
		embargoEjecutado = false;
		mensaje = "";

		if (EsModoAdmin || Datos.DeudaHospitalUsd <= 0) return false;

		if (Datos.Dolares >= Datos.DeudaHospitalUsd)
		{
			montoAuto = Datos.DeudaHospitalUsd;
			Datos.Dolares -= montoAuto;
			Datos.DeudaHospitalUsd = 0;
			Datos.DeudaVenceUnixUtc = 0;
			Guardar();
			pagoAuto = true;
			mensaje = $"🏥 FACTURA DEL HOSPITAL PAGADA AUTOMÁTICAMENTE (-${montoAuto:N0})";
			return true;
		}

		long ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		if (Datos.DeudaVenceUnixUtc <= 0)
		{
			Datos.DeudaVenceUnixUtc = ahora + 86400L;
			Guardar();
			return false;
		}
		if (ahora < Datos.DeudaVenceUnixUtc) return false;

		int deuda = Datos.DeudaHospitalUsd;
		int valVeh = Datos.VehiculoPropioValorUsd;
		string tipoVeh = Datos.VehiculoPropioTipo;

		Datos.DeudaHospitalUsd = 0;
		Datos.DeudaVenceUnixUtc = 0;
		Datos.ArmasPoseidasOpen.Clear();
		Datos.MochilaGuardada.Clear();
		Datos.VehiculoPropioTipo = "";
		Datos.VehiculoPropioValorUsd = 0;

		if (valVeh > deuda)
		{
			int diferencia = valVeh - deuda;
			Datos.Dolares = diferencia;
			mensaje = $"⚖️ EMBARGO 24H DEL HOSPITAL: Se cobraron ${deuda:N0} embargando tu {tipoVeh} (${valVeh:N0}). Te queda la diferencia: ${diferencia:N0} (manos desnudas)";
		}
		else
		{
			Datos.Dolares = 0;
			mensaje = $"⚖️ EMBARGO 24H DEL HOSPITAL: Venció tu factura de ${deuda:N0}. Perdiste todo lo acumulado en Mundo Abierto (manos desnudas)";
		}

		Guardar();
		embargoEjecutado = true;
		return true;
	}
}

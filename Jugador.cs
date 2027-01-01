using Godot;
using System;
using System.Collections.Generic;

public partial class Jugador : CharacterBody3D
{
	private const int TotalArmas = 19;

	public enum ArmaTipo
	{
		M16A2 = 0,
		DualDesertEagle = 1,
		DualSmgs = 2,
		Sniper50Cal = 3,
		Minigun = 4,
		Flamethrower = 5,
		Chainsaw = 6,
		TwinDshk = 7,
		GrappleGun = 8,
		Rpg = 9,
		Atgm = 10,
		C4 = 11,
		Granada = 12,
		GranadaAt = 13,
		Satelite = 14,
		GranadaHumo = 15,
		Revolver = 16,
		Cuchillo = 17,
		Palanca = 18
	}

	public enum ModoMarchaPie
	{
		Caminar = 0,
		Trote = 1,
		Correr = 2,
		Casual = 3
	}

	[Export] public float VelocidadCasual = 4.5f;  // Paseo relajado sin armas y sin cansancio
	[Export] public float VelocidadCaminar = 6.2f; // Caminata natural indefinida sin cansancio en plano
	[Export] public float VelocidadTrote = 9.8f;   // Trote atlético intermedio (cansancio moderado)
	[Export] public float VelocidadCorrer = 14.2f; // Sprint máximo (cansancio rápido)
	[Export] public float VelocidadProne = 2.1f;   // Avance cuerpo a tierra (Prone)
	[Export] public float VelocidadSalto = 5.2f; // Física de salto natural estilo D:\o_s_s (~1.38m altura, ~1.06s aire)
	[Export] public float VelocidadDron = 42.0f;
	[Export] public float VelocidadDronTurbo = 105.0f;
	[Export] public float SensibilidadMouse = 0.0025f;

	public float Salud { get; private set; } = 100.0f;
	public float SaludMax { get; private set; } = 100.0f;
	public bool EstaMuerto { get; private set; } = false;
	public bool RequiereEnfermeria { get; private set; } = false;
	public float TiempoEnfermeriaRestante => _tiempoEnfermeria;
	public float Estamina { get; private set; } = 100.0f;
	public float EstaminaMax { get; private set; } = 100.0f;
	public bool AgotadoEstamina { get; private set; } = false;
	public float EnergiaCorte { get; private set; } = 0.0f;
	public const float EnergiaCorteMax = 100.0f;
	public bool ComboCorteEspecialListo => EnergiaCorte >= 99.5f;
	public ModoMarchaPie MarchaActual { get; private set; } = ModoMarchaPie.Casual;
	public bool EnProne { get; private set; } = false;
	private bool _katanaCrouchLevantado = false;
	private float _timerRetornoKatanaCrouch = 0.0f;
	private bool AgachadoEfectivo => EnProne && !_katanaCrouchLevantado;

	// Reacción de voz ElevenLabs por avatar al quedarse viendo un carro con NPC adentro
	private AudioStreamPlayer _audioVozAvatar;
	private AudioStream[] _vocesNiceCar;
	private ulong _ultimoCheckVozAutoMs = 0;
	private VehiculoUrbano _vehiculoMiradoVoz;
	private float _tiempoMirandoVehiculoVoz = 0.0f;
	private float _cooldownVozNiceCarGlobal = 0.0f;
	private readonly Dictionary<ulong, float> _cooldownVozPorVehiculo = new();
	public bool ModoCasualActivo => _sinArmaCasual && !_modoFightActivo && !_kfKatanaActiva;
	public bool EnModoCasual => !EnVehiculo && !_modoDron && _sinArmaCasual && !_modoFightActivo && !_kfKatanaActiva;
	public bool EnModoKungFu => !EnVehiculo && !_modoDron && !EnAsiento && !CargandoObjeto && (_modoFightActivo || _kfKatanaActiva);
	public bool EnModoKatanaFight => !EnVehiculo && !_modoDron && !EnAsiento && !CargandoObjeto && _kfKatanaActiva;
	public bool ModoFightBanderaActiva => _modoFightActivo;
	public bool BloqueandoKungFu => EnModoKungFu && _kfBloqueando;
	public bool EnAgarreKungFu => EnModoKungFu && !EnModoKatanaFight && _kfGrabObjetivo != null && GodotObject.IsInstanceValid(_kfGrabObjetivo) && _kfGrabTimer > 0.0f;
	public bool DialogoMemeAbierto => DialogoMemeUi.EstaAbiertoGlobal;
	public bool EnModoDron => _modoDron;
	public bool EnModoGeneral => _mundo?.ModoGeneral?.EstaActivo ?? false;
	public bool VisionNocturnaActiva => _nvgActivo;
	public bool SonarListo => _mundo?.Tactico?.SonarListo ?? true;
	public float CooldownSonar => _mundo?.Tactico?.CooldownSonar ?? 0.0f;
	public bool EnTanque => _tanqueActual != null && GodotObject.IsInstanceValid(_tanqueActual);
	public TanqueT72 TanqueActual => _tanqueActual;
	public bool EnMoto => _motoActual != null && GodotObject.IsInstanceValid(_motoActual);
	public MotoUrbana MotoActual => _motoActual;
	public bool EnVehiculoUrbano => _vehiculoActual != null && GodotObject.IsInstanceValid(_vehiculoActual);
	public VehiculoUrbano VehiculoActual => _vehiculoActual;
	public bool EnMiniTanque => _miniTanqueActual != null && GodotObject.IsInstanceValid(_miniTanqueActual);
	public MiniTanquePuma MiniTanqueActual => _miniTanqueActual;
	public bool EnPickupTorreta => _pickupTorretaActual != null && GodotObject.IsInstanceValid(_pickupTorretaActual);
	public PickupTorretaM2 PickupTorretaActual => _pickupTorretaActual;
	public bool ArmasBloqueadasPorMision { get; set; } = false;
	public bool EnTolvaPickup => _anclaTolvaPickup != null && GodotObject.IsInstanceValid(_anclaTolvaPickup);
	public bool EnVehiculo => EnTanque || EnMoto || EnVehiculoUrbano || EnMiniTanque || EnPickupTorreta;
	public MiniMapaRadar RadarActual => _radar;
	public bool EnAsiento { get; private set; } = false;
	public AsientoInteractivo AsientoActual => _asientoActual;
	public bool EscondidoEnTanqueAgua { get; private set; } = false;
	public bool SelectorTransmisionAbierto => _selectorTransmision != null && _selectorTransmision.VisibleActivo;
	public bool PuntoEnSelectorTransmision(Vector2 pos) => _selectorTransmision != null && _selectorTransmision.PuntoEnSelector(pos);
	public bool EnTerceraPersona => _terceraPersona;
	public bool EnInspectorSandbox => _inspectorSandbox != null && _inspectorSandbox.EstaActivo;
	public bool ChatAbierto => _chatUi != null && _chatUi.EstaAbierto;
	public bool ControlTvAbierto => _controlTvUi != null && _controlTvUi.EstaAbierto;
	public AvatarRigController AvatarRig => _avatarRig;
	public Camera3D CamaraPrincipal => _camara;
	public bool ArmaActualEsC4 => !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && _armaActual == ArmaTipo.C4;
	public bool ArmaActualEsRpg => !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && _armaActual == ArmaTipo.Rpg;
	public bool ArmaActualEsAtgm => !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && _armaActual == ArmaTipo.Atgm;
	public bool TieneC4Plantados => (_gestor?.C4Plantados ?? 0) > 0;
	public int CantidadC4Plantados => _gestor?.C4Plantados ?? 0;
	public float ObtenerLuminanciaFondoAr(Rect2 rectVp) => _mundo?.ModoAr?.ObtenerLuminanciaFondoEn(rectVp) ?? 0.22f;
	public void RefrescarHudTactilAr() => _tactil?.QueueRedraw();
	public bool CercaDeTanque => !EnVehiculo && _mundo?.ObtenerTanqueCercano(GlobalPosition, 9.0f) != null;
	public bool CercaDeMiniTanque => !EnVehiculo && _mundo?.MiniTanqueActivo != null && GodotObject.IsInstanceValid(_mundo.MiniTanqueActivo) && !_mundo.MiniTanqueActivo.Volcado && !_mundo.MiniTanqueActivo.EnVolcadura && !_mundo.MiniTanqueActivo.Destruido && _mundo.MiniTanqueActivo.GlobalPosition.DistanceTo(GlobalPosition) <= 8.5f;
	public float EntradaLateralTolva { get; private set; } = 0.0f;
	public bool CercaDeMoto => !EnVehiculo && _mundo?.ObtenerMotoCercana(GlobalPosition, 7.5f) != null;
	public bool EsPartidaVps => RedMultijugador.Instancia != null && RedMultijugador.Instancia.ModoActual == RedMultijugador.ModoRed.ClienteVps;
	public bool EsMultijugador => RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo;
	public int TotalMotosFlota => EsMultijugador
		? _flotaMotosReserva.Count + (_motoPropiaActiva != null && GodotObject.IsInstanceValid(_motoPropiaActiva) && !_motoPropiaActiva.Destruida ? 1 : 0)
		: 1;
	public bool CercaDeMotoAjena
	{
		get
		{
			if (EnVehiculo || !EsMultijugador || _mundo == null) return false;
			var m = _mundo.ObtenerMotoCercana(GlobalPosition, 7.5f);
			return m != null && m.PuedeSubir && m != _motoPropiaActiva;
		}
	}
	public string EtiquetaInteraccionCercana { get; private set; } = "";
	public bool CargandoObjeto => _objetoCargado != null && GodotObject.IsInstanceValid(_objetoCargado) && !_objetoCargado.Destruido;
	public bool CargandoObjetoPesado => CargandoObjeto && _objetoCargado.CategoriaPeso == CategoriaPesoCoroto.Pesado;
	public bool CargandoBotiquin => CargandoObjeto && _objetoCargado.Tipo == TipoCoroto.Botiquin;
	public bool CargandoBebidaOComida => CargandoObjeto && _objetoCargado.Tipo == TipoCoroto.ObjetoLiviano && (_objetoCargado.SubTipoLiviano == 1 || _objetoCargado.SubTipoLiviano == 5 || (_objetoCargado.NombreDisplay ?? "").Contains("BEBIDA", StringComparison.OrdinalIgnoreCase));
	public bool PanelParkourAbierto => _mundo?.DirectorParkour != null && _mundo.DirectorParkour.PanelUiAbierto;
	public bool EnMundoAbiertoEconomia => !SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras && !EnModoAr;
	public string NombreObjetoCargado => CargandoObjeto ? _objetoCargado.NombreDisplay : "";
	public float MasaObjetoCargadoKg => CargandoObjeto ? _objetoCargado.Mass : 0.0f;
	public bool MenuMochilaAbierto => _menuMochila != null && _menuMochila.EstaAbierto;
	public float PitchCamaraActual => _pitchCamaraRad;
	public int ItemsMochilaCount => _mochila.Count;
	public float PesoActualMochilaKg
	{
		get
		{
			float total = 0.0f;
			for (int i = 0; i < _mochila.Count; i++) total += _mochila[i].MasaKg;
			return total;
		}
	}
	public IReadOnlyList<ItemMochila> ObtenerItemsMochila() => _mochila;
	public bool NecesitaUsar => EnVehiculo || EnAsiento || EscondidoEnTanqueAgua || CargandoObjeto || CercaDeMiniTanque || CercaDeTanque || CercaDeMoto || !string.IsNullOrEmpty(EtiquetaInteraccionCercana);
	public string NombreCortoArmaActual => _armaActual switch
	{
		ArmaTipo.M16A2 => "M16A2",
		ArmaTipo.DualDesertEagle => "DEAGLE x2",
		ArmaTipo.DualSmgs => "SMG x2",
		ArmaTipo.Sniper50Cal => "SNIPER .50",
		ArmaTipo.Minigun => "MINIGUN",
		ArmaTipo.Flamethrower => "LLAMAS",
		ArmaTipo.Chainsaw => "SIERRA",
		ArmaTipo.TwinDshk => "TWIN DShK",
		ArmaTipo.GrappleGun => "GANCHO",
		ArmaTipo.Rpg => "RPG-7",
		ArmaTipo.Atgm => "ATGM",
		ArmaTipo.C4 => "C-4",
		ArmaTipo.Granada => "M67",
		ArmaTipo.GranadaAt => "RKG-3",
		ArmaTipo.Satelite => "SAT",
		ArmaTipo.GranadaHumo => "M18 HUMO",
		ArmaTipo.Revolver => "REVÓLVER .44",
		ArmaTipo.Cuchillo => "CUCHILLO",
		ArmaTipo.Palanca => "PALANCA",
		_ => "ARMA"
	};
	public int ArmaActualIndex => (int)_armaActual;
	public ArmaTipo ArmaActual => _armaActual;
	public int BalasCargadorActual => _balasCargador;
	public int CapacidadCargadorActual => Sector5SaveManager.TieneCargadorExtActivo((int)_armaActual) ? Mathf.RoundToInt(CapCargador * 1.5f) : CapCargador;
	public int BalasCintaDshkActual => _balasCintaDshk;
	public int CapacidadCintaDshk => Sector5SaveManager.TieneCargadorExtActivo((int)ArmaTipo.TwinDshk) ? Mathf.RoundToInt(CapCintaDshk * 1.5f) : CapCintaDshk;
	public int CohetesRpgRestantes => _cohetesRpg;
	public int C4Restantes => _cargasC4Restantes;
	public bool EstaRecargando => _tiempoRecarga > 0.0f;
	public bool GrappleActivo => _grappleActivo;
	public bool MenuArmasAbierto => _menuArmas != null && _menuArmas.EstaAbierto;
	public bool ModoSandbox { get; private set; } = false;
	public bool MunicionInfinita { get; set; } = true; // Fase de prueba: munición infinita en todas las armas sin recarga

	private int _balasCargador = 30;
	private const int CapCargador = 30;
	private int _balasCintaDshk = 36;
	private const int CapCintaDshk = 36;
	private float _tiempoRecarga = 0.0f;
	private int _cohetesRpg = 8;
	private int _cargasC4Restantes = 10;
	private float _tiempoSinDano = 0.0f;
	private float _flashDano = 0.0f;
	private float _flashFuego = 0.0f;
	private float _tiempoEnFuego = 0.0f;
	private float _danoQuemaduraAcum = 0.0f;
	private float _tiempoEnfermeria = 0.0f;
	private string _motivoEnfermeria = "";
	private float _cooldownAlertaFuego = 0.0f;
	private float _cooldownTropiezo = 0.0f;
	private float _cooldownAudioQuemadura = 0.0f;
	private float _velCaidaMaxPie = 0.0f;
	private float _grappleGraceCaida = 0.0f;
	private Vector3 _ultimaPosSeguraPie = Vector3.Zero;
	private bool _tienePosSeguraPie = false;
	private PanelContainer _panelEnfermeria;
	private Label _lblEnfermeria;
	private Label _lblMuerte;
	private string _causaUltimaMuerte = "";
	private Panel _barraEstaminaContenedor;
	private ColorRect _barraEstaminaRelleno;
	private PanelContainer _panelEstadoFisico;
	private Label _lblEstadoFisico;
	private PanelContainer _panelEconomiaHud;
	private Label _lblEconomiaHud;
	private PanelContainer _panelMuerteMision;
	private Label _lblMuerteMision;
	private Vector3 _cpMisionPos = Vector3.Zero;
	private float _cpMisionYaw = 0.0f;
	private string _cpMisionEtiqueta = "Inicio de Misión";
	private bool _tieneCheckpointMision = false;
	private float _acumCheckDeuda24h = 0.0f;
	private int _pkAccionMovilPendiente = 0;
	private bool _pkEmpujeMovilActivo = false;
	private int _kfHitsSeguidosEnergia = 0;
	private float _kfHitsEnergiaTimer = 0.0f;
	// Barra Especial de Corte + Slow-Mo Cinematográfico + Forzado Automático con Palanca ([E])
	private Panel _barraCorteContenedor;
	private ColorRect _barraCorteRelleno;
	private Label _lblBarraCorte;
	private float _slowMoCorteTimer = 0.0f;
	private int _rachaCorteAereo = 0;
	private float _timerRachaCorteAereo = 0.0f;
	private float _timerForzadoPalanca = 0.0f;
	private bool _forzadoPrevCasual = true;
	private bool _forzadoPrevFight = false;
	private bool _forzadoPrevKatana = false;
	private ArmaTipo _forzadoPrevArma = ArmaTipo.M16A2;
	private Action _accionAlTerminarForzado = null;
	private bool _sinArmaCasual = true;
	private bool _modoFightActivo = false;
	private bool _sprintLatchPc = false;
	private CorotoReactivo _corotoCapturadoAlPresionarE = null;
	private ModoMarchaPie _modoMarchaPc = ModoMarchaPie.Caminar;

	public bool ModoMisionFranco { get; private set; } = false;
	public bool ModoMisionParkour { get; private set; } = false;
	public float MultiplicadorFlowParkour { get; set; } = 1.0f;
	public bool EnDeslizamientoORollParkour => _pkImpulsoTimer > 0.0f || EnProne || AgachadoEfectivo;
	public bool ModoColisionAr { get; private set; } = false;
	public bool ClimaBloqueadoPorMision { get; set; } = false;
	public event Action<string, int> AlEjecutarAcrobaciaParkour;
	private float _francoVentanaAereaGancho = 0.0f;
	private float _francoBulletTimeRestante = 0.0f;
	private float _francoBulletTimeCooldown = 0.0f;
	private double _ultimoTickRealFranco = 0.0;
	public bool FrancoBulletTimeActivo => _francoBulletTimeRestante > 0.0f;
	public float FrancoBulletTimeCooldown => _francoBulletTimeCooldown;

	public bool ArmaDisponibleParaEquipar(ArmaTipo tipo)
	{
		if (!EsArmaPermitidaEnMision(tipo)) return false;
		if (EnMundoAbiertoEconomia && !ModoSandbox)
		{
			return Sector5SaveManager.PoseeArmaEnOpen((int)tipo);
		}
		return true;
	}

	public void EjecutarParkourMovil(int accion)
	{
		if (EstaMuerto || EnVehiculo || _modoDron || EnAsiento) return;
		_pkAccionMovilPendiente = accion;
	}

	public void EstablecerEmpujeParkourMovil(bool activo)
	{
		_pkEmpujeMovilActivo = activo;
	}

	public void RegistrarCheckpointMision(Vector3 pos, float yawRad, string etiqueta = "Checkpoint")
	{
		_cpMisionPos = pos;
		_cpMisionYaw = yawRad;
		_cpMisionEtiqueta = string.IsNullOrWhiteSpace(etiqueta) ? "Checkpoint" : etiqueta;
		_tieneCheckpointMision = true;
	}

	public void AplicarMejorasEstadisticasGuardadas()
	{
		float nuevaSaludMax = Sector5SaveManager.ObtenerSaludMaxima();
		float nuevaEnergiaMax = Sector5SaveManager.ObtenerEnergiaMaxima();
		if (nuevaSaludMax > SaludMax)
		{
			Salud += (nuevaSaludMax - SaludMax);
		}
		if (nuevaEnergiaMax > EstaminaMax)
		{
			Estamina += (nuevaEnergiaMax - EstaminaMax);
		}
		SaludMax = nuevaSaludMax;
		EstaminaMax = nuevaEnergiaMax;
		Salud = Mathf.Min(Salud, SaludMax);
		Estamina = Mathf.Min(Estamina, EstaminaMax);
		ActualizarBarraSaludSuperior();
		ActualizarPanelEconomiaHud();
	}

	public void SincronizarMochilaEnSave()
	{
		if (!EnMundoAbiertoEconomia) return;
		var lista = Sector5SaveManager.Datos.MochilaGuardada;
		lista.Clear();
		for (int i = 0; i < _mochila.Count; i++)
		{
			var it = _mochila[i];
			lista.Add(new Sector5SaveManager.ItemMochilaSave
			{
				NombreDisplay = it.NombreDisplay ?? "",
				TipoInt = (int)it.Tipo,
				RutaGlb = it.RutaGlb ?? "",
				TamX = it.TamanoMetric.X,
				TamY = it.TamanoMetric.Y,
				TamZ = it.TamanoMetric.Z,
				Masa = it.MasaKg,
				Hp = it.HpMax,
				SubTipoLiviano = it.SubTipoLiviano,
			});
		}
		Sector5SaveManager.Guardar();
	}

	private void RestaurarMochilaDesdeSave()
	{
		if (!EnMundoAbiertoEconomia) return;
		_mochila.Clear();
		var guardados = Sector5SaveManager.Datos.MochilaGuardada;
		if (guardados == null) return;
		foreach (var s in guardados)
		{
			if (_mochila.Count >= MenuMochilaHolografico.MaxSlots) break;
			if (PesoActualMochilaKg + s.Masa > MenuMochilaHolografico.MaxPesoKg + 0.05f) continue;
			_mochila.Add(new ItemMochila
			{
				NombreDisplay = string.IsNullOrEmpty(s.NombreDisplay) ? "OBJETO" : s.NombreDisplay,
				Tipo = (TipoCoroto)s.TipoInt,
				RutaGlb = s.RutaGlb ?? "",
				SubTipoLiviano = s.SubTipoLiviano,
				TamanoMetric = new Vector3(Mathf.Max(0.08f, s.TamX), Mathf.Max(0.08f, s.TamY), Mathf.Max(0.08f, s.TamZ)),
				MasaKg = Mathf.Clamp(s.Masa, 0.2f, 2.5f),
				Hp = Mathf.Max(5.0f, s.Hp),
				HpMax = Mathf.Max(5.0f, s.Hp),
			});
		}
		_menuMochila?.Refrescar();
	}

	public bool ComprarBotiquinEnTienda(out string msg)
	{
		if (_mochila.Count >= MenuMochilaHolografico.MaxSlots)
		{
			msg = $"Mochila llena ({_mochila.Count}/{MenuMochilaHolografico.MaxSlots}) — usa o suelta algo en [Tab]";
			return false;
		}
		if (PesoActualMochilaKg + 1.1f > MenuMochilaHolografico.MaxPesoKg + 0.05f)
		{
			msg = $"Sin espacio de peso en mochila (máx. {MenuMochilaHolografico.MaxPesoKg:F0} kg)";
			return false;
		}
		if (!Sector5SaveManager.GastarDolares(Sector5SaveManager.PrecioBotiquinUsd))
		{
			msg = $"Necesitas ${Sector5SaveManager.PrecioBotiquinUsd:N0} para comprar Botiquín";
			return false;
		}
		_mochila.Add(new ItemMochila
		{
			NombreDisplay = "BOTIQUÍN 1ROS AUXILIOS",
			Tipo = TipoCoroto.Botiquin,
			RutaGlb = "",
			SubTipoLiviano = 4,
			TamanoMetric = new Vector3(0.28f, 0.15f, 0.22f),
			MasaKg = 1.1f,
			Hp = 12.0f,
			HpMax = 12.0f
		});
		SincronizarMochilaEnSave();
		_menuMochila?.Refrescar();
		_tactil?.QueueRedraw();
		ActualizarPanelEconomiaHud();
		msg = $"✚ BOTIQUÍN COMPRADO (-${Sector5SaveManager.PrecioBotiquinUsd:N0}) · Guardado en [Tab] Mochila";
		return true;
	}

	public bool ComprarBebidaEnergiaEnTienda(out string msg)
	{
		if (_mochila.Count >= MenuMochilaHolografico.MaxSlots)
		{
			// Si mochila llena pero le falta energía/salud, consumir al instante!
			if (Estamina < EstaminaMax - 5.0f || Salud < SaludMax - 5.0f)
			{
				if (!Sector5SaveManager.GastarDolares(Sector5SaveManager.PrecioBebidaEnergiaUsd))
				{
					msg = $"Necesitas ${Sector5SaveManager.PrecioBebidaEnergiaUsd:N0} para Bebida Energética";
					return false;
				}
				AplicarBebidaEnergia("CONSUMO DIRECTO");
				ActualizarPanelEconomiaHud();
				msg = $"⚡ BEBIDA ENERGÉTICA CONSUMIDA (-${Sector5SaveManager.PrecioBebidaEnergiaUsd:N0}) · +65 ⚡ +18 HP";
				return true;
			}
			msg = $"Mochila llena ({_mochila.Count}/{MenuMochilaHolografico.MaxSlots})";
			return false;
		}
		if (PesoActualMochilaKg + 0.6f > MenuMochilaHolografico.MaxPesoKg + 0.05f)
		{
			msg = $"Sin espacio de peso en mochila";
			return false;
		}
		if (!Sector5SaveManager.GastarDolares(Sector5SaveManager.PrecioBebidaEnergiaUsd))
		{
			msg = $"Necesitas ${Sector5SaveManager.PrecioBebidaEnergiaUsd:N0} para Bebida Energética";
			return false;
		}
		_mochila.Add(new ItemMochila
		{
			NombreDisplay = "BEBIDA ENERGÉTICA",
			Tipo = TipoCoroto.ObjetoLiviano,
			RutaGlb = "",
			SubTipoLiviano = 1,
			TamanoMetric = new Vector3(0.10f, 0.24f, 0.10f),
			MasaKg = 0.6f,
			Hp = 8.0f,
			HpMax = 8.0f
		});
		SincronizarMochilaEnSave();
		_menuMochila?.Refrescar();
		_tactil?.QueueRedraw();
		ActualizarPanelEconomiaHud();
		msg = $"⚡ BEBIDA ENERGÉTICA COMPRADA (-${Sector5SaveManager.PrecioBebidaEnergiaUsd:N0}) · Guardada en [Tab] Mochila";
		return true;
	}

	private void AplicarBebidaEnergia(string origen)
	{
		float hpAntes = Salud;
		float enAntes = Estamina;
		Estamina = Mathf.Min(EstaminaMax, Estamina + 65.0f);
		Salud = Mathf.Min(SaludMax, Salud + 18.0f);
		AgotadoEstamina = false;
		_fatigaProfunda = Mathf.Max(0.0f, _fatigaProfunda - 0.55f);
		_delayRecuperacion = 0.0f;
		ActualizarBarraSaludSuperior();
		_combate?.MostrarAlerta($"⚡ BEBIDA CONSUMIDA ({origen}): +{(Estamina - enAntes):F0} ⚡ · +{(Salud - hpAntes):F0} HP", 2.6f);
		_tactil?.QueueRedraw();
	}

	public void UsarBebidaEnMano()
	{
		if (!CargandoBebidaOComida) return;
		_objetoCargado.QueueFree();
		_objetoCargado = null;
		RestaurarArmaTrasCarga();
		AplicarBebidaEnergia("EN MANO");
	}

	public bool PoseePalancaParaForzar()
	{
		if (ModoSandbox || !EnMundoAbiertoEconomia || Sector5SaveManager.EsModoAdmin) return true;
		return Sector5SaveManager.PoseeArmaEnOpen((int)ArmaTipo.Palanca);
	}

	private bool IniciarForzadoConPalanca(Vector3 posObjetivo, string descripcion, Action alCompletar)
	{
		if (_timerForzadoPalanca > 0.0f) return true;
		if (!PoseePalancaParaForzar())
		{
			_combate?.MostrarAlerta("🔒 CERRADO — Necesitas la PALANCA (abate un enemigo y recoge su botín, o cómprala por $250 en [F6])", 3.4f);
			return false;
		}
		// Guardar estado exacto previo (manos desnudas, Fight, Samurai o arma equipada)
		_forzadoPrevCasual = _sinArmaCasual;
		_forzadoPrevFight = _modoFightActivo;
		_forzadoPrevKatana = _kfKatanaActiva;
		_forzadoPrevArma = _armaActual;

		// Mostrar la PALANCA inmediatamente en las manos del avatar (3ªP y 1ªP) y reproducir palanqueo!
		CancelarAgarreKungFu();
		_sinArmaCasual = false;
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		_kfBloqueando = false;
		_avatarRig?.EstablecerModoKatanaFight(false);
		_avatarRig?.EstablecerModoKungFu(false);
		_avatarRig?.EstablecerModoCasual(false);
		_avatarRig?.EquiparArma((int)ArmaTipo.Palanca);
		_avatarRig?.ReproducirAtaqueMelee(esPalanca: true, comboIdx: 0);
		for (int i = 0; i < TotalArmas; i++)
		{
			if (_modelosArmasFps[i] != null) _modelosArmasFps[i].Visible = (i == (int)ArmaTipo.Palanca);
		}
		AplicarModoPerspectiva();

		_gestor?.Audio?.ReproducirSwingMelee(true, posObjetivo);
		_gestor?.CrearPuffVfx(posObjetivo, Vector3.Up * 1.0f, 0.10f, 0.36f, 0.24f, new Color(1.0f, 0.86f, 0.28f, 0.94f), true);
		_accionAlTerminarForzado = alCompletar;
		_timerForzadoPalanca = 0.56f;
		_combate?.MostrarAlerta($"🔧 FORZANDO CON PALANCA ({descripcion})...", 0.75f);
		return true;
	}

	private void FinalizarForzadoPalanca()
	{
		var accion = _accionAlTerminarForzado;
		_accionAlTerminarForzado = null;
		_timerForzadoPalanca = 0.0f;

		// Restaurar automáticamente el estado exacto previo (manos desnudas -> desnudas, arma -> su arma, Fight/Samurai -> Fight/Samurai!)
		_sinArmaCasual = _forzadoPrevCasual;
		_modoFightActivo = _forzadoPrevFight;
		_kfKatanaActiva = _forzadoPrevKatana;
		_armaActual = _forzadoPrevArma;

		for (int i = 0; i < TotalArmas; i++)
		{
			if (_modelosArmasFps[i] != null) _modelosArmasFps[i].Visible = (!_sinArmaCasual && !_modoFightActivo && !_kfKatanaActiva && i == (int)_armaActual);
		}
		_avatarRig?.EstablecerModoKatanaFight(_kfKatanaActiva);
		_avatarRig?.EstablecerModoKungFu(_modoFightActivo || _kfKatanaActiva);
		if (!_sinArmaCasual && !_modoFightActivo && !_kfKatanaActiva)
		{
			_avatarRig?.EquiparArma((int)_armaActual);
		}
		AplicarEstadoModoCasual();
		AplicarModoPerspectiva();

		_gestor?.Audio?.ReproducirImpactoMelee(true, true, GlobalPosition);
		accion?.Invoke();
	}

	public void SumarEnergiaCorte(float cantidad)
	{
		if (EstaMuerto || cantidad <= 0.0f) return;
		bool estabaLista = ComboCorteEspecialListo;
		EnergiaCorte = Mathf.Min(EnergiaCorteMax, EnergiaCorte + cantidad);
		ActualizarBarraCorteHud();
		if (!estabaLista && ComboCorteEspecialListo)
		{
			_gestor?.Audio?.ReproducirPickup();
			_combate?.MostrarAlerta(_esMovil
				? "⚡⚔ ¡BARRA DE CORTE AL 100%! Toca ⚡ ESPECIAL para Combo Slow-Mo"
				: "⚡⚔ ¡BARRA DE CORTE AL 100%! Pulsa [U] para activar TORMENTA DE CORTES (SLOW-MO)!", 3.4f);
			_tactil?.QueueRedraw();
		}
	}

	public void NotificarAcrobaciaEscombroAereo(string etiqueta, int dolares)
	{
		if (EstaMuerto) return;
		_rachaCorteAereo++;
		_timerRachaCorteAereo = 4.2f;
		int bonoRacha = Math.Min(35, (_rachaCorteAereo - 1) * 5);
		int monto = Math.Max(5, dolares) + bonoRacha;
		Sector5SaveManager.Datos.CortesAereos++;
		Sector5SaveManager.GanarDolares(monto, guardar: true);
		Estamina = Mathf.Min(EstaminaMax, Estamina + 12.0f);
		if (AgotadoEstamina && Estamina >= 15.0f) AgotadoEstamina = false;

		// Llenar la Barra Especial de Corte según la dificultad/racha del combo aéreo!
		bool esCorte = (etiqueta ?? "").Contains("CORTE", StringComparison.OrdinalIgnoreCase) || (etiqueta ?? "").Contains("PULVERIZ", StringComparison.OrdinalIgnoreCase);
		float gananciaCorte = (esCorte ? 22.0f : 15.0f) + Math.Min(18.0f, (_rachaCorteAereo - 1) * 6.0f);
		SumarEnergiaCorte(gananciaCorte);
		_mundo?.Tactico?.NotificarCorteAereoEnConcurso(esCorte);

		ActualizarBarraSaludSuperior();
		ActualizarPanelEconomiaHud();
		MostrarConfirmacionImpacto(true);
		string rachaTxt = _rachaCorteAereo >= 2 ? $" (RACHA ×{_rachaCorteAereo})" : "";
		_combate?.MostrarAlerta($"{etiqueta}{rachaTxt}! +${monto:N0} · +12 ⚡ · +{gananciaCorte:F0}% Furia", 2.0f);
	}

	private bool ConsumirEnergiaAccion(float costo, bool obligatoria = false)
	{
		if (ModoSandbox || ModoColisionAr) return true;
		if (obligatoria && (AgotadoEstamina || Estamina < costo * 0.45f))
		{
			_combate?.MostrarAlerta("⚡ SIN ENERGÍA — Descansa, toma una Bebida [Tab] o conecta combos", 1.8f);
			return false;
		}
		Estamina = Mathf.Max(0.0f, Estamina - costo);
		_delayRecuperacion = Mathf.Max(_delayRecuperacion, 0.52f);
		if (Estamina <= 0.01f && !AgotadoEstamina)
		{
			AgotadoEstamina = true;
			_delayRecuperacion = 1.15f;
			_combate?.MostrarAlerta("😮‍💨 ¡SIN ENERGÍA! Descansa o toma una Bebida Energética", 2.0f);
			_tactil?.QueueRedraw();
		}
		ActualizarBarraSaludSuperior();
		return true;
	}

	private void AlPagarDeudaHospitalAutomatica(int pagado)
	{
		_combate?.MostrarAlerta($"🏥 ¡FACTURA DEL HOSPITAL PAGADA AUTOMÁTICAMENTE! (-${pagado:N0}) · Libre de deuda", 4.5f);
		ActualizarPanelEconomiaHud();
	}

	private void EjecutarEmbargoHospital24h(string mensaje)
	{
		// Quitar vehículo activo si estaba montado o desplegado
		if (EnMoto)
		{
			var mEmb = _motoActual;
			SalirDeMoto();
			if (mEmb != null && GodotObject.IsInstanceValid(mEmb)) mEmb.QueueFree();
		}
		else if (EnVehiculoUrbano)
		{
			SalirDeVehiculoUrbano();
		}
		else if (EnTanque)
		{
			SalirDelTanque();
		}
		if (CargandoObjeto)
		{
			_objetoCargado.QueueFree();
			_objetoCargado = null;
		}
		_mochila.Clear();
		_menuMochila?.Refrescar();
		CancelarAgarreKungFu();
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		_sinArmaCasual = true;
		_avatarRig?.EstablecerModoKatanaFight(false);
		_avatarRig?.EstablecerModoKungFu(false);
		AplicarEstadoModoCasual();
		ActualizarPanelEconomiaHud();
		_combate?.MostrarAlerta(mensaje, 6.5f);
	}

	public bool EsArmaPermitidaEnMision(ArmaTipo tipo)
	{
		if (ModoColisionAr)
		{
			return tipo == ArmaTipo.M16A2 || tipo == ArmaTipo.Chainsaw || tipo == ArmaTipo.Flamethrower;
		}
		if (!ModoMisionFranco) return true;
		return tipo == ArmaTipo.Sniper50Cal
			|| tipo == ArmaTipo.GrappleGun
			|| tipo == ArmaTipo.C4
			|| tipo == ArmaTipo.Granada
			|| tipo == ArmaTipo.GranadaHumo;
	}

	public void ConfigurarModoColisionAr(bool activo)
	{
		ModoColisionAr = activo;
		ClimaBloqueadoPorMision = activo;
		_radar?.EstablecerModoSinRadar(activo, ocultarBinoculares: activo);
		if (activo)
		{
			if (EnTanque) SalirDelTanque();
			if (EnMiniTanque) SalirDeMiniTanque();
			if (EnPickupTorreta) SalirDePickupTorreta();
			if (EnMoto) SalirDeMoto();
			if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
			if (EscondidoEnTanqueAgua) SalirDeTanqueAgua();
			if (_modoDron) _modoDron = false;
			if (EnProne) EstablecerProne(false, silencioso: true);
			if (BinocularesActivos) EstablecerBinoculares(false);
			if (_nvgActivo)
			{
				_nvgActivo = false;
				_nvgNivel = 0.0f;
				if (_capaNvg != null) _capaNvg.Visible = false;
			}
			if (_modoFightActivo || _kfKatanaActiva)
			{
				_modoFightActivo = false;
				_kfKatanaActiva = false;
				_kfBloqueando = false;
				_kfBloqueoMovil = false;
				_avatarRig?.EstablecerModoKatanaFight(false);
				_avatarRig?.EstablecerModoKungFu(false);
			}
			CancelarGrapple();
			_menuArmas?.EstablecerAbierto(false);
			_menuMochila?.EstablecerAbierto(false);
			_mundo?.ModoGeneral?.DesactivarInmediatoPorMuerte();
			ArmasBloqueadasPorMision = false;
			_sinArmaCasual = false;
			Estamina = EstaminaMax;
			AgotadoEstamina = false;
			_modoMarchaPc = ModoMarchaPie.Correr;
			MarchaActual = ModoMarchaPie.Correr;
			_tactil?.EstablecerModoMarcha(2);

			// 3ª persona cercana para que el avatar y la horda se vean grandes e imponentes en AR (nunca pequeños!)
			_terceraPersona = true;
			_camDist3PObjetivo = 2.15f;
			_camDist3PActual = 2.15f;
			SeleccionarArma(ArmaTipo.M16A2, salirDeCasual: true);
			AplicarModoPerspectiva();
			RestaurarSaludCompleta();
		}
		else
		{
			_modoMarchaPc = ModoMarchaPie.Caminar;
			_tactil?.EstablecerModoMarcha(0);
			_avatarRig?.ActualizarEvolucionColisionAr(activo: false, nivelArma: 1, factorDemencia: 0.0f, potencia: 1.0f, dt: 0.016f);
		}
		_menuArmas?.NotificarCambioArma();
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void ActualizarEvolucionVisualColisionAr(int nivelArma, float factorDemencia, float potencia, float dt)
	{
		_avatarRig?.ActualizarEvolucionColisionAr(ModoColisionAr, nivelArma, factorDemencia, potencia, dt);
	}

	public Vector3 ObtenerPuntaSierraColision()
	{
		if (_avatarRig != null && _avatarRig.Cargado) return _avatarRig.ObtenerPuntaSierraColision();
		return GlobalPosition + Vector3.Up * 1.15f - GlobalTransform.Basis.Z * 1.4f;
	}

	public void ConfigurarModoMisionFranco(bool activo)
	{
		ModoMisionFranco = activo;
		ClimaBloqueadoPorMision = activo;
		_francoVentanaAereaGancho = 0.0f;
		if (_francoBulletTimeRestante > 0.0f)
		{
			_francoBulletTimeRestante = 0.0f;
			Engine.TimeScale = 1.0;
		}
		_francoBulletTimeCooldown = 0.0f;
		_radar?.EstablecerModoSinRadar(activo);
		if (activo)
		{
			if (_modoDron) { _modoDron = false; }
			if (_modoFightActivo || _kfKatanaActiva)
			{
				_modoFightActivo = false;
				_kfKatanaActiva = false;
				_kfBloqueando = false;
				_kfBloqueoMovil = false;
				_avatarRig?.EstablecerModoKatanaFight(false);
				_avatarRig?.EstablecerModoKungFu(false);
			}
			_sinArmaCasual = false;
			ArmasBloqueadasPorMision = false;
			MunicionInfinita = false;
			_mundo?.ModoGeneral?.DesactivarInmediatoPorMuerte();
			SeleccionarArma(ArmaTipo.Sniper50Cal, salirDeCasual: true);
			AplicarModoPerspectiva();
		}
		_menuArmas?.NotificarCambioArma();
		_tactil?.QueueRedraw();
	}

	public void PosicionarAlRasDeCalleInicial()
	{
		if (_mundo == null) return;
		if (_mundo.EsBootLigeroAr)
		{
			GlobalPosition = new Vector3(0.0f, 0.04f, 0.0f);
			Velocity = Vector3.Zero;
			_airTime = 0.0f;
			_velCaidaMaxPie = 0.0f;
			_estaSaltando = false;
			_avatarRig?.EstablecerCaidaLibre(false);
			return;
		}
		Vector3 refPos = GlobalPosition;
		if (refPos.Y > 8.0f || refPos.LengthSquared() < 0.01f)
		{
			var calles = _mundo.ObtenerPuntosSpawnCalles();
			if (calles != null && calles.Count > 0) refPos = calles[0];
			else refPos = new Vector3(-74.0f, 0.0f, 152.0f);
		}
		Vector3 exacta = _mundo.AjustarPuntoASuperficieExacta(refPos, 4.5f, 24.0f, 0.02f);
		GlobalPosition = exacta;
		Velocity = Vector3.Zero;
		_airTime = 0.0f;
		_velCaidaMaxPie = 0.0f;
		_estaSaltando = false;
		_avatarRig?.EstablecerCaidaLibre(false);
	}

	public void ConfigurarModoMisionParkour(bool activo)
	{
		ModoMisionParkour = activo;
		ClimaBloqueadoPorMision = activo;
		ArmasBloqueadasPorMision = activo;
		_radar?.EstablecerModoSinRadar(activo, ocultarBinoculares: activo);
		if (activo)
		{
			if (_modoDron) _modoDron = false;
			if (BinocularesActivos) EstablecerBinoculares(false);
			if (_nvgActivo)
			{
				_nvgActivo = false;
				_nvgNivel = 0.0f;
				if (_capaNvg != null) _capaNvg.Visible = false;
			}
			CancelarGrapple();
			_menuArmas?.EstablecerAbierto(false);
			_menuMochila?.EstablecerAbierto(false);
			_mundo?.ModoGeneral?.DesactivarInmediatoPorMuerte();
			_sinArmaCasual = true;
			_terceraPersona = true;
			AplicarEstadoModoCasual();
			// Activar combate cuerpo a cuerpo SIN ARMAS desde el inicio (puños, patadas, bloqueo, esquive y empujón)
			_kfKatanaActiva = false;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_modoFightActivo = true;
			_avatarRig?.EstablecerModoCasual(false);
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(true);
			if (_pivoteArma != null) _pivoteArma.Visible = false;
			AplicarModoPerspectiva();
		}
		else
		{
			MultiplicadorFlowParkour = 1.0f;
			_modoFightActivo = false;
			_kfKatanaActiva = false;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(false);
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void ReposicionarEnParkour(Vector3 pos, float yawRad)
	{
		if (_mundo != null)
		{
			Vector3 ajustado = _mundo.AjustarPuntoASuperficieExacta(pos, 2.5f, 3.5f, 0.04f);
			// Jamás bajar al jugador al nivel de calle si la azotea/plataforma está recién montada
			if (ajustado.Y >= pos.Y - 1.4f && ajustado.Y <= pos.Y + 2.4f)
			{
				pos = ajustado;
			}
			else
			{
				pos.Y += 0.06f;
			}
		}
		_climbActivo = false;
		_pkImpulsoTimer = 0.0f;
		_pkCooldown = 0.0f;
		_pkEmpujandoActivo = false;
		_avatarRig?.DetenerAccionParkour();
		_avatarRig?.EstablecerCaidaLibre(false);
		_velCaidaMaxPie = 0.0f;
		_airTime = 0.0f;
		_tiempoVueloEyeccion = 0.0f;
		_estaSaltando = false;
		Salud = SaludMax;
		_flashDano = 0.0f;
		Estamina = EstaminaMax;
		AgotadoEstamina = false;
		Velocity = Vector3.Zero;
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		_pitchCamaraRad = Mathf.Clamp(_pitchCamaraRad, Mathf.DegToRad(-85.0f), Mathf.DegToRad(85.0f));
		SincronizarOrbitaCamara3P(0.0f);
		ActualizarBarraSaludSuperior();
	}

	private bool IntentarAutoEquiparSniperAereoFranco()
	{
		if (!ModoMisionFranco || EstaMuerto || EnVehiculo || BinocularesActivos) return false;
		if (IsOnFloor() && !_grappleActivo) return false;
		if (_armaActual != ArmaTipo.GrappleGun) return false;
		if (_grappleActivo)
		{
			if (_grappleTiempoActivo < 0.12f) return false;
			CancelarGrapple(porSaltoManual: true);
		}
		else if (_francoVentanaAereaGancho <= 0.0f)
		{
			return false;
		}
		SeleccionarArma(ArmaTipo.Sniper50Cal, salirDeCasual: true);
		return true;
	}

	public void RestaurarParaReinicioFranco(Vector3 posSpawn, float yawRad)
	{
		Engine.TimeScale = 1.0;
		_francoVentanaAereaGancho = 0.0f;
		_francoBulletTimeRestante = 0.0f;
		_francoBulletTimeCooldown = 0.0f;
		EstaMuerto = false;
		RequiereEnfermeria = false;
		Salud = SaludMax;
		_flashDano = 0.0f;
		_velCaidaMaxPie = 0.0f;
		_tiempoVueloEyeccion = 0.0f;
		Velocity = Vector3.Zero;
		CancelarGrapple();
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (_panelMuerte != null) _panelMuerte.Visible = false;
		if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
		if (_mundo != null) posSpawn = _mundo.AjustarPuntoASuperficieExacta(posSpawn, 2.5f, 6.0f, 0.02f);
		GlobalPosition = posSpawn;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		_airTime = 0.0f;
		_estaSaltando = false;
		_avatarRig?.EstablecerCaidaLibre(false);
		SeleccionarArma(ArmaTipo.Sniper50Cal, salirDeCasual: true);
		ActualizarBarraSaludSuperior();
	}

	public void AlternarModoFight()
	{
		if (ModoMisionFranco || ModoColisionAr) return;
		if (EstaMuerto || EnVehiculo || _modoDron || EnAsiento) return;

		// Si estabas en Fight + Modo Samurai (entraste con K y luego ',') y presionas K:
		// desactiva el modo pelea PERO mantiene la katana (Modo Samurai activo)!
		if (_kfKatanaActiva && _modoFightActivo)
		{
			_modoFightActivo = false;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_combate?.MostrarAlerta("MODO FIGHT DESACTIVADO — SIGUES EN MODO SAMURAI ⚔ ([,] volver a manos libres)", 2.6f);
			_tactil?.QueueRedraw();
			return;
		}

		// Si estabas SOLO en Modo Samurai (sin Fight) y presionas K: cambia a Modo Fight puro sin katana ni vaina
		if (_kfKatanaActiva && !_modoFightActivo)
		{
			_kfKatanaActiva = false;
			_modoFightActivo = true;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_kfComboPaso = 0;
			_kfKickComboPaso = 0;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoCasual(false);
			_avatarRig?.EstablecerModoKungFu(true);
			if (_pivoteArma != null) _pivoteArma.Visible = false;
			_combate?.MostrarAlerta(_esMovil
				? "FIGHT ACTIVO — ARTES MARCIALES SIN ARMAS"
				: "FIGHT ACTIVO [K] — [Clic Izq] Puños 6× · [H] Patadas 4× · [.] Agarre · [Clic Der] Guardia · [Ctrl] Quickstep/Dodge · [,] Samurai · [U] Taunt", 3.2f);
			_tactil?.QueueRedraw();
			return;
		}

		_modoFightActivo = !_modoFightActivo;
		if (_modoFightActivo)
		{
			if (EnProne) EstablecerProne(false, silencioso: true);
			CancelarGrapple();
			_tactil?.DesactivarAutoFire();
			if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			if (_fovObjetivo < FovNormal - 1.0f) _fovObjetivo = FovNormal;
			_kfKatanaActiva = false;
			_avatarRig?.EstablecerModoCasual(false);
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(true);
			if (_pivoteArma != null) _pivoteArma.Visible = false;
			_combate?.MostrarAlerta(ModoMisionParkour
				? "COMBATE SIN ARMAS [K] — [Clic Izq] Puños 6× · [H] Patadas 4× · [.] Agarre · [Clic Der] Guardia · [Ctrl] Quickstep/Dodge · [U] Taunt"
				: (_esMovil
					? "FIGHT ACTIVO — ARTES MARCIALES SIN ARMAS (Puños · Patadas · Agarre · Quickstep)"
					: "FIGHT ACTIVO [K] — [Clic Izq] Puños 6× · [H] Patadas 4× · [.] Agarre · [Clic Der] Guardia · [Ctrl] Quickstep/Dodge · [,] Samurai · [U] Taunt"), 3.4f);
		}
		else
		{
			CancelarAgarreKungFu();
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_kfKatanaActiva = false;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(false);
			if (ModoMisionParkour) _sinArmaCasual = true;
			AplicarEstadoModoCasual();
			if (!_sinArmaCasual && !ModoMisionParkour) _avatarRig?.EquiparArma((int)_armaActual);
			_combate?.MostrarAlerta("MODO FIGHT DESACTIVADO", 1.8f);
		}
		_tactil?.QueueRedraw();
	}

	public void AlternarKatanaFight()
	{
		if (ModoMisionParkour || ModoMisionFranco || ModoColisionAr || ArmasBloqueadasPorMision) return;
		if (EstaMuerto || EnVehiculo || _modoDron || EnAsiento) return;
		if (_kfCooldown > 0.12f) return;

		CancelarAgarreKungFu();
		_kfBloqueando = false;
		_kfComboPaso = 0;
		_kfKickComboPaso = 0;
		_kfComboVentana = 0.0f;
		_kfKickComboVentana = 0.0f;
		_kfHitPendienteTimer = 0.0f;
		_kfHitPendienteTimer2 = 0.0f;

		if (!_kfKatanaActiva)
		{
			// Activar MODO SAMURAI (desde Manos Libres, Arma o Modo Fight — conserva _modoFightActivo si venías de K!)
			if (EnProne) EstablecerProne(false, silencioso: true);
			CancelarGrapple();
			_tactil?.DesactivarAutoFire();
			if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			if (_fovObjetivo < FovNormal - 1.0f) _fovObjetivo = FovNormal;

			_kfKatanaActiva = true;
			_avatarRig?.EstablecerModoCasual(false);
			_avatarRig?.EstablecerModoKungFu(true);
			_avatarRig?.EstablecerModoKatanaFight(true);
			if (_pivoteArma != null) _pivoteArma.Visible = false;

			_kfDrawAlt = !_kfDrawAlt;
			string animDraw = _kfDrawAlt ? "kf_katana_draw" : "kf_katana_draw_2";
			float durDraw = _kfDrawAlt ? 0.50f : 0.62f;
			_kfCooldown = durDraw * 0.85f;
			_avatarRig?.ReproducirAccionKungFu(animDraw, durDraw, speedScale: _kfDrawAlt ? 1.0f : 1.25f);
			RedMultijugador.Instancia?.NotificarAccionKungFu(animDraw, durDraw);
			ReproducirSfxKatana("draw");
			_combate?.MostrarAlerta(_esMovil
				? "⚔ MODO SAMURAI — Combo 7× · Patadas 5× · Parry · Poder · [⚔ LIBRE] Manos desnudas"
				: "⚔ MODO SAMURAI [,] — [Clic Izq] Combo 7× · [H] Patadas 5× · [1-6] Parkour · [Clic Der] Parry · [U] Poder · [,] Manos libres", 3.0f);
		}
		else
		{
			// Desactivar MODO SAMURAI: enfunda y oculta katana+vaina y SIEMPRE vuelve a MANOS LIBRES (desnudas)!
			_kfKatanaActiva = false;
			_modoFightActivo = false;
			_sinArmaCasual = true;
			_kfBloqueoMovil = false;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(false);
			AplicarEstadoModoCasual();

			_kfSheathAlt = !_kfSheathAlt;
			string animSheath = _kfSheathAlt ? "kf_katana_sheath" : "kf_katana_sheath_2";
			float durSheath = _kfSheathAlt ? 0.80f : 0.64f;
			_kfCooldown = durSheath * 0.78f;
			_avatarRig?.ReproducirAccionKungFu(animSheath, durSheath, speedScale: _kfSheathAlt ? 1.45f : 1.28f);
			RedMultijugador.Instancia?.NotificarAccionKungFu(animSheath, durSheath);
			ReproducirSfxKatana("sheath");
			_combate?.MostrarAlerta("⚔ MODO SAMURAI DESACTIVADO — MANOS LIBRES", 2.0f);
		}
		_tactil?.QueueRedraw();
	}
	private bool _enfoqueDialogoActivo = false;
	private Vector3 _objetivoDialogoPos = Vector3.Zero;

	public void EnfocarObjetivoDialogo(Vector3 posObjetivo)
	{
		_enfoqueDialogoActivo = true;
		_objetivoDialogoPos = posObjetivo;
	}

	public void LimpiarEnfoqueDialogo()
	{
		_enfoqueDialogoActivo = false;
	}
	private float _fatigaProfunda = 0.0f;
	private float _delayRecuperacion = 0.0f;
	private float _metrosEscaleraAcum = 0.0f;
	private float _timerEscaleraReset = 0.0f;
	private int _ultimoAvisoPisos = 0;
	private bool _enEscalera = false;
	private float _pendienteActual = 0.0f;
	private AmbientacionMaracay.InfoSuperficie _superficieActual = new(AmbientacionMaracay.TipoSuperficiePeligro.Ninguna, 1.0f, 0.0f, 1.0f, "");
	private float _timerResbalon = 0.0f;
	private Vector3 _velResbalon = Vector3.Zero;
	private float _cooldownResbalon = 0.0f;
	private float _acumInestabilidadPiso = 0.0f;
	private Vector3 _ultDirHoriz = Vector3.Zero;
	private float _timerPasoPie = 0.0f;

	private Camera3D _camara;
	private const float FovNormal = 75.0f;
	private const float FovMinZoom = 16.0f;
	private const float FovMinZoomSniper = 8.0f;
	private float _fovObjetivo = FovNormal;
	private SpotLight3D _linternaAvatar;
	private int _linternaModo = 0; // 0 = AUTO con oscuridad/lluvia, 1 = ON fija, 2 = OFF
	private Mundo _mundo;
	private DirectionalLight3D _sol;
	private GestorDestruccion _gestor;
	private GestorCombate _combate;
	private float _gravedad = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private bool _modoDron = false;
	private TanqueT72 _tanqueActual;
	private MotoUrbana _motoActual;
	private VehiculoUrbano _vehiculoActual;
	private MiniTanquePuma _miniTanqueActual;
	private PickupTorretaM2 _pickupTorretaActual;
	private Node3D _anclaTolvaPickup;
	private bool _bloquearSalidaMision = false;
	private MotoUrbana _motoPropiaActiva;
	private int _tanqueAguaOcultoIdx = -1;
	private Vector3 _tanqueAguaBasePos = Vector3.Zero;
	private float _tanqueAguaEscala = 1.0f;
	private int _tanqueAguaEdificioId = -1;
	private SelectorTransmisionUi _selectorTransmision;
	private MotoUrbana _motoPreguntadaPreSubida;
	private bool _cajaElegidaAntesDeSubir = false;
	private RutaEnfermeria3D _rutaEnfermeria;
	private sealed class MotoGuardada
	{
		public int MotoNetId;
		public float Salud;
		public bool EnFuego;
		public string Origen;
	}
	private readonly List<MotoGuardada> _flotaMotosReserva = new();
	private readonly HashSet<int> _motosSuscritas = new();
	private float _tiempoVueloEyeccion = 0.0f;
	private float _velCaidaMaxEyeccion = 0.0f;
	private float _jumpDebounceTimer = 0.0f;
	private float _jumpBufferTimer = 0.0f;
	private float _cooldownPostSalidaVehiculo = 0.0f;
	private float _airTime = 0.0f;
	private bool _estaSaltando = false;
	private float _saltoGraciaDespegue = 0.0f;
	private bool _climbActivo = false;
	private float _climbTimer = 0.0f;
	private float _climbDur = 0.62f;
	private float _climbCooldown = 0.0f;
	private Vector3 _climbInicio = Vector3.Zero;
	private Vector3 _climbFin = Vector3.Zero;

	// Sistema de Parkour (animaciones retargeteadas pk_* + impulso físico + probador F10)
	private int _pkPreviewIdx = 0;
	private bool _pkRollAlternar = false;
	private bool _pkEmpujandoActivo = false;
	private float _pkCooldown = 0.0f;
	private float _pkImpulsoTimer = 0.0f;
	private float _pkRollSlideTimer = 0.0f;
	private Vector3 _pkImpulsoVel = Vector3.Zero;
	private float _blendAcelCarrera = 0.36f;
	private bool _eraCercaDeTanque = false;
	private bool _eraCercaDeMiniTanque = false;
	private bool _eraCercaDeMoto = false;
	private float _agitacionTolva = 0.0f;
	private float _golpeTolva = 0.0f;
	private float _faseAgitacionTolva = 0.0f;

	public void EstablecerAgitacionTolva(float intensidad01, float impulsoGolpe = 0.0f)
	{
		_agitacionTolva = Mathf.Clamp(intensidad01, 0.0f, 1.0f);
		if (impulsoGolpe > 0.0f) _golpeTolva = Mathf.Max(_golpeTolva, Mathf.Clamp(impulsoGolpe, 0.0f, 1.0f));
	}
	private CollisionShape3D _colisionJugador;
	private List<Mundo.WaypointInfo> _waypoints = new();
	private string _ultimoWaypoint = "Inicio";

	private ArmaTipo _armaActual = ArmaTipo.M16A2;
	private float _cooldownDisparo = 0.0f;
	private float _retroceso = 0.0f;
	private float _sacudida = 0.0f;
	private float _tiempoFlash = 0.0f;
	private float _tiempoHitmarker = 0.0f;
	private float _bobTiempo = 0.0f;

	private Node3D _pivoteArma;
	private readonly Node3D[] _modelosArmasFps = new Node3D[TotalArmas];
	private Node3D _modeloSmgDerFps;
	private Node3D _modeloSmgIzqFps;
	private Node3D _modeloDeDerFps;
	private Node3D _modeloDeIzqFps;
	private float _adsMecanicaPeso = 0.0f;
	private float _akimboAdsBlend = 0.0f;
	private Node3D _fpsMinigunBarrels;
	private float _fpsMinigunSpin = 0.0f;
	private MeshInstance3D _flashBoca;

	private AvatarRigController _avatarRig;
	private bool _terceraPersona = true;
	private float _pitchCamaraRad = 0.0f;
	private Vector3 _camaraPosActualLocal = new Vector3(0.48f, 1.54f, 2.35f);
	private float _camDist3PObjetivo = 2.35f;
	private float _camDist3PActual = 2.35f;
	private Vector3 _camPivote3PActual = new Vector3(0.48f, 1.54f, 0.0f);

	private bool _grappleActivo = false;
	private Vector3 _grappleDestino = Vector3.Zero;
	private Vector3 _grappleNormal = Vector3.Up;
	private float _grappleTimer = 0.0f;
	private float _grappleTiempoActivo = 0.0f;
	private float _grappleVaultTimer = 0.0f;
	private float _tiempoMotosierraActiva = 0.0f;
	private MeshInstance3D _grappleCable;

	private bool _c4Pendiente = false;
	private float _c4Timer = 0.0f;
	private Vector3 _c4HitPos;
	private Vector3 _c4HitNormal;
	private bool _c4EnSuelo = false;

	private bool _granadaPendiente = false;
	private float _granadaTimer = 0.0f;
	private bool _granadaPendienteEsAt = false;
	private bool _granadaPendienteEsHumo = false;
	private ColorRect _overlayHumoCamara;

	private readonly List<VueloC4Local> _vuelosC4 = new();
	private sealed class VueloC4Local
	{
		public Node3D Nodo;
		public Vector3 Inicio;
		public Vector3 Fin;
		public Vector3 Normal;
		public float Tiempo;
		public float Duracion;
	}

	private CanvasLayer _capaNvg;
	private ColorRect _overlayNvg;
	private ShaderMaterial _matNvg;
	private bool _nvgActivo = false;
	private float _nvgNivel = 0.0f;
	private float _nvgTiempo = 0.0f;

	// Letrero táctico persistente de despliegue inicial (no se quita hasta pulsar tecla o tocar pantalla)
	private CanvasLayer _capaCartelSpawn;
	private PanelContainer _panelCartelSpawn;
	private Label _lblCartelSpawnHeader;
	private Label _lblCartelSpawnTitulo;
	private Label _lblCartelSpawnUbicacion;
	private Label _lblCartelSpawnDetalle;
	private Label _lblCartelSpawnPrompt;
	private bool _cartelSpawnActivo = false;
	private float _cartelSpawnTiempo = 0.0f;

	private CanvasLayer _capaHud;
	private bool _esMovil = false;
	private PanelContainer _panelInfo;
	private VBoxContainer _contenedorEtiquetasPc;
	private Label _lblInfoPc;
	private Label _lblFpsPc;
	private Label _lblAtajosPc;
	private PanelContainer _panelSalud;
	private PanelContainer _panelArma;
	private Panel _barraSaludContenedor;
	private ColorRect _barraSaludRelleno;
	private Button _btnStartReaparecer;
	private int _modoHud = 0; // 0 = Completo, 1 = Sin paneles grandes, 2 = Todo oculto
	public int ModoHudActual => _modoHud;
	private readonly GestorGraficosMaracay _graficos = new();
	public string EtiquetaCalidadGrafica => _graficos.EtiquetaNivel;
	public string EtiquetaBackendGrafico => _graficos.EtiquetaBackend;
	private Label _hudLabel;
	private Label _saludLabel;
	private Label _armaLabel;
	private PanelContainer _panelAlerta;
	private Label _alertaLabel;
	private ReticulaTactica _reticula;
	private MiraBalisticaAvanzada _miraBalistica;
	private BinocularesUi _binocularesUi;
	public bool BinocularesActivos => _binocularesUi != null && _binocularesUi.Activo;
	public bool PuntoEnBarraBinoculares(Vector2 punto) => _binocularesUi != null && _binocularesUi.PuntoEnBarraBotones(punto);

	public float MultiplicadorZoomActual
	{
		get
		{
			if (EnTanque) return _tanqueActual.ObtenerMultiplicadorZoom();
			if (EnPickupTorreta) return _pickupTorretaActual.MultiplicadorZoom;
			if (EnMiniTanque) return _miniTanqueActual.MultiplicadorZoom;
			if (EnMoto) return _motoActual.ObtenerMultiplicadorZoom();
			if (EnVehiculoUrbano) return _vehiculoActual.ObtenerMultiplicadorZoom();
			float fovMinHud = ObtenerFovMinActual();
			if (MiraOjoDePezActiva && _miraOjoDePezUi != null)
			{
				return FovNormal / Mathf.Max(fovMinHud, _miraOjoDePezUi.FovActual);
			}
			return _camara != null ? FovNormal / Mathf.Max(fovMinHud, _camara.Fov) : 1.0f;
		}
	}

	public bool ZoomOpticoActivo => MultiplicadorZoomActual > 1.08f;

	// Registro oficial de armas que incluyen su propia mira óptica (ver .agents/rules/mira-ojo-de-pez.md).
	// Toda arma nueva con mira óptica integrada debe agregarse aquí para activar el efecto Ojo de Pez PiP automáticamente.
	private static readonly MiraOjoDePezUi.ConfigMiraOptica ConfigMiraSniper50 = new()
	{
		NombreOptica = "M82A1 .50 OPTICS",
		FovMin = FovMinZoomSniper,
		FovActivacion = 71.5f,
		FuerzaOjoDePez = 0.36f,
		AberracionCromatica = 0.010f,
		RadioRelativoAlto = 0.31f
	};

	private static MiraOjoDePezUi.ConfigMiraOptica ObtenerConfigMiraOptica(ArmaTipo arma)
	{
		return arma switch
		{
			ArmaTipo.Sniper50Cal => ConfigMiraSniper50,
			_ => null
		};
	}

	private bool PuedeUsarMiraOjoDePez(out MiraOjoDePezUi.ConfigMiraOptica cfg)
	{
		cfg = null;
		if (EstaMuerto || EnModoCasual || EnModoKungFu || _modoDron || EnVehiculo ||
			BinocularesActivos || EnModoGeneral || EnInspectorSandbox || ChatAbierto ||
			ControlTvAbierto || DialogoMemeAbierto || CargandoObjeto || EscondidoEnTanqueAgua)
		{
			return false;
		}
		cfg = ObtenerConfigMiraOptica(_armaActual);
		return cfg != null;
	}

	public bool MiraOjoDePezActiva =>
		PuedeUsarMiraOjoDePez(out var cfg) && _fovObjetivo <= cfg.FovActivacion;

	// Registro de armas con mira mecánica real (anillo / huequito / alza y guión) -> ADS 3D real SOLO en 1ª persona (0% ojo de pez)
	private sealed class ConfigMiraMecanica
	{
		public Vector3 PosPivoteAds { get; init; }
		public float FovMinAds { get; init; } = 42.0f;
		public float NearAds { get; init; } = 0.025f;
		public bool EsDoble { get; init; } = false;
	}

	private static readonly ConfigMiraMecanica ConfigAdsM16A2 = new()
	{
		PosPivoteAds = new Vector3(0.00370f, -0.09506f, -0.200f), // Huequito del asa de transporte alineado exacto con la punta del poste delantero (medido sobre m16a2_clean.glb)
		FovMinAds = 38.0f,
		NearAds = 0.022f
	};
	private static readonly ConfigMiraMecanica ConfigAdsSmg = new()
	{
		PosPivoteAds = new Vector3(0.000f, -0.171f, -0.226f), // Anillo metálico trasero ("huequito") centrado exacto con guión delantero
		FovMinAds = 42.0f,
		NearAds = 0.020f,
		EsDoble = true
	};
	private static readonly ConfigMiraMecanica ConfigAdsDesertEagle = new()
	{
		PosPivoteAds = new Vector3(-0.004f, -0.104f, -0.285f), // Alza trasera de muesca alineada con punto delantero
		FovMinAds = 46.0f,
		NearAds = 0.028f,
		EsDoble = true
	};
	private static readonly ConfigMiraMecanica ConfigAdsRevolver = new()
	{
		PosPivoteAds = new Vector3(0.020f, -0.068f, -0.226f), // Canal de mira trasera alineado con rampa delantera
		FovMinAds = 45.0f,
		NearAds = 0.028f
	};
	private static readonly ConfigMiraMecanica ConfigAdsTwinDshk = new()
	{
		PosPivoteAds = new Vector3(-0.020f, -0.094f, -0.336f), // Mira metálica de anillo antiaéreo
		FovMinAds = 42.0f,
		NearAds = 0.030f
	};

	private static ConfigMiraMecanica ObtenerConfigMiraMecanica(ArmaTipo arma) => arma switch
	{
		ArmaTipo.M16A2 => ConfigAdsM16A2,
		ArmaTipo.Revolver => ConfigAdsRevolver,
		// Dual Desert Eagle y Dual SMGs: zoom normal con ambas armas visibles + animación Akimbo estilo o_s_s (cero ADS de una sola pistola!)
		// Twin DShK: en 1ª persona solo amplía con el zoom FOV sin desplazar la culata/cajón sobre la cámara
		_ => null
	};

	private bool PuedeUsarMiraMecanica(out ConfigMiraMecanica cfg)
	{
		cfg = null;
		// Estricto: SOLO en 1ª persona (en 3ª persona se conserva el zoom normal de cámara)
		if (_terceraPersona || EstaMuerto || EnModoCasual || EnModoKungFu || _modoDron || EnVehiculo ||
			BinocularesActivos || EnModoGeneral || EnInspectorSandbox || ChatAbierto ||
			ControlTvAbierto || DialogoMemeAbierto || CargandoObjeto || EscondidoEnTanqueAgua)
		{
			return false;
		}
		cfg = ObtenerConfigMiraMecanica(_armaActual);
		return cfg != null;
	}

	public bool AdsMecanicaActiva =>
		PuedeUsarMiraMecanica(out _) && _fovObjetivo <= 71.5f;

	public void AvanzarZoomProgresivoMovil()
	{
		if (EstaMuerto || BinocularesActivos) return;
		if (EnTanque || EnPickupTorreta || EnMiniTanque || EnMoto || EnVehiculoUrbano)
		{
			AlternarZoomMaximoMovil();
			return;
		}
		IntentarAutoEquiparSniperAereoFranco();
		// Sniper y Revólver conservan salto rápido directo a su mira/zoom;
		// todas las demás armas avanzan en pasos progresivos suaves (1.0x -> 1.4x -> 2.1x -> 3.1x -> 4.7x -> 1.0x)!
		if (_armaActual == ArmaTipo.Sniper50Cal || _armaActual == ArmaTipo.Revolver)
		{
			float fovSnap = _armaActual == ArmaTipo.Sniper50Cal ? FovMinZoomSniper : ConfigAdsRevolver.FovMinAds;
			_fovObjetivo = _fovObjetivo < FovNormal - 2.0f ? FovNormal : fovSnap;
			_tactil?.QueueRedraw();
			return;
		}
		float[] pasosFov = { 52.0f, 36.0f, 24.0f, FovMinZoom };
		float siguiente = FovNormal;
		for (int i = 0; i < pasosFov.Length; i++)
		{
			if (_fovObjetivo > pasosFov[i] + 2.5f)
			{
				siguiente = pasosFov[i];
				break;
			}
		}
		_fovObjetivo = siguiente;
		_tactil?.QueueRedraw();
	}

	public void AlternarZoomMaximoMovil()
	{
		if (EstaMuerto || BinocularesActivos) return;
		if (EnTanque)
		{
			_tanqueActual.AjustarZoom(_tanqueActual.ObtenerMultiplicadorZoom() > 1.08f ? 120.0f : -120.0f);
			_tactil?.QueueRedraw();
			return;
		}
		if (EnPickupTorreta)
		{
			_pickupTorretaActual.AjustarZoomFov(_pickupTorretaActual.MultiplicadorZoom > 1.08f ? 120.0f : -120.0f);
			_tactil?.QueueRedraw();
			return;
		}
		if (EnMiniTanque)
		{
			_miniTanqueActual.AjustarZoom(_miniTanqueActual.MultiplicadorZoom > 1.08f ? -1.0f : 1.0f);
			_tactil?.QueueRedraw();
			return;
		}
		if (EnMoto)
		{
			_motoActual.AjustarZoom(_motoActual.ObtenerMultiplicadorZoom() > 1.08f ? 120.0f : -120.0f);
			_tactil?.QueueRedraw();
			return;
		}
		if (EnVehiculoUrbano)
		{
			_vehiculoActual.AjustarZoom(_vehiculoActual.ObtenerMultiplicadorZoom() > 1.08f ? 120.0f : -120.0f);
			_tactil?.QueueRedraw();
			return;
		}
		IntentarAutoEquiparSniperAereoFranco();
		float fovMin = ObtenerFovMinActual();
		_fovObjetivo = _fovObjetivo < FovNormal - 2.0f ? FovNormal : fovMin;
		_tactil?.QueueRedraw();
	}

	public void AlternarProne()
	{
		EstablecerProne(!EnProne);
	}

	private float MuestrearAlturaSuperficieProne(Vector3 punto, float yFallback)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(
				new Vector3(punto.X, yFallback + 1.05f, punto.Z),
				new Vector3(punto.X, yFallback - 1.15f, punto.Z));
			q.CollisionMask = 1;
			q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = space.IntersectRay(q);
			if (hit.Count > 0)
			{
				Vector3 hp = hit["position"].AsVector3();
				Vector3 hn = hit["normal"].AsVector3();
				if (hn.Y >= 0.45f)
				{
					return Mathf.Clamp(hp.Y, yFallback - 0.65f, yFallback + 0.65f);
				}
			}
		}
		if (_mundo != null)
		{
			float yM = _mundo.ObtenerAlturaSuelo(punto.X, punto.Z);
			return Mathf.Clamp(yM, yFallback - 0.65f, yFallback + 0.65f);
		}
		return yFallback;
	}

	private void ResolverEmpujeParedesProne()
	{
		if (!EnProne || EnModoKatanaFight || EnVehiculo || _modoDron) return;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 rgt = new Vector3(-fwd.Z, 0.0f, fwd.X);

		Vector3 origen = GlobalPosition + Vector3.Up * 0.28f;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };
		(Vector3 Dir, float Largo)[] sondas =
		{
			(fwd, 0.98f),
			(-fwd, 0.88f),
			(rgt, 0.44f),
			(-rgt, 0.44f),
			((fwd + rgt * 0.55f).Normalized(), 0.88f),
			((fwd - rgt * 0.55f).Normalized(), 0.88f),
		};

		Vector3 empujeTotal = Vector3.Zero;
		for (int i = 0; i < sondas.Length; i++)
		{
			var q = PhysicsRayQueryParameters3D.Create(origen, origen + sondas[i].Dir * sondas[i].Largo);
			q.CollisionMask = 1;
			q.Exclude = excl;
			var hit = space.IntersectRay(q);
			if (hit.Count == 0) continue;
			Vector3 n = hit["normal"].AsVector3();
			if (Mathf.Abs(n.Y) >= 0.48f) continue; // Ignorar rampas/pisos inclinados; solo muros/parapetos verticales!
			Vector3 hp = hit["position"].AsVector3();
			float dist = new Vector2(hp.X - origen.X, hp.Z - origen.Z).Length();
			float pen = sondas[i].Largo - dist;
			if (pen > 0.005f)
			{
				Vector3 nH = new Vector3(n.X, 0.0f, n.Z);
				if (nH.LengthSquared() > 0.001f)
				{
					empujeTotal += nH.Normalized() * (pen + 0.02f);
				}
			}
		}
		if (empujeTotal.LengthSquared() > 0.0001f)
		{
			// Limitar corrección por tick para nunca traspasar paredes opuestas en pasillos estrechos
			float mag = empujeTotal.Length();
			if (mag > 0.72f) empujeTotal = (empujeTotal / mag) * 0.72f;
			GlobalPosition += empujeTotal;
		}
	}

	public void EstablecerProne(bool activar, bool silencioso = false)
	{
		if (activar == EnProne) return;
		if (activar)
		{
			if (ModoColisionAr || EstaMuerto || EnVehiculo || _modoDron || EnAsiento || EscondidoEnTanqueAgua || EnModoGeneral) return;
			if (_modoFightActivo && !_kfKatanaActiva)
			{
				_modoFightActivo = false;
				_kfBloqueando = false;
				_kfBloqueoMovil = false;
				_avatarRig?.EstablecerModoKungFu(false);
				AplicarEstadoModoCasual();
			}
			EnProne = true;
			_katanaCrouchLevantado = false;
			_timerRetornoKatanaCrouch = 0.0f;
			CancelarGrapple();
			_avatarRig?.EstablecerProne(true);
			ResolverEmpujeParedesProne();
			if (_tactil != null && _tactil.ModoMarchaMovil != 3)
			{
				_tactil.EstablecerModoMarcha(3);
			}
			if (!silencioso)
			{
				if (EnModoKatanaFight)
				{
					_combate?.MostrarAlerta("⚔ GUARDIA AGACHADA SAMURAI — Mantén Parry para bloqueo bajo", 2.2f);
				}
				else
				{
					string detalleArma = _sinArmaCasual ? "Sin arma (Casual)" : "Armado";
					_combate?.MostrarAlerta($"PRONE (CUERPO A TIERRA) — {detalleArma}", 2.2f);
				}
			}
		}
		else
		{
			if (!silencioso)
			{
				var space = GetWorld3D()?.DirectSpaceState;
				if (space != null)
				{
					var q = PhysicsRayQueryParameters3D.Create(GlobalPosition + Vector3.Up * 0.45f, GlobalPosition + Vector3.Up * 1.75f);
					q.CollisionMask = 1;
					q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
					if (space.IntersectRay(q).Count > 0)
					{
						_combate?.MostrarAlerta("🚫 No hay altura libre para levantarse", 1.8f);
						return;
					}
				}
			}
			EnProne = false;
			_katanaCrouchLevantado = false;
			_timerRetornoKatanaCrouch = 0.0f;
			_avatarRig?.EstablecerProne(false);
			if (silencioso && _colisionJugador?.Shape is CapsuleShape3D capS)
			{
				capS.Height = 1.80f;
				_colisionJugador.Position = new Vector3(0.0f, 0.90f, 0.0f);
			}
			if (_tactil != null && _tactil.ModoMarchaMovil == 3)
			{
				_tactil.EstablecerModoMarcha(0);
			}
			if (!silencioso)
			{
				_combate?.MostrarAlerta("DE PIE", 1.5f);
			}
		}
		_tactil?.QueueRedraw();
	}

	public void EstablecerBinoculares(bool activo)
	{
		if (_binocularesUi == null) return;
		if (activo)
		{
			if (ModoMisionParkour || ModoColisionAr || EstaMuerto || EnVehiculo || _modoDron || EnAsiento || EnModoGeneral || EnInspectorSandbox || ChatAbierto || ControlTvAbierto || DialogoMemeAbierto) return;
			// Mantener postura Prone si el jugador estaba cuerpo a tierra al abrir binoculares!
			CancelarGrapple();
			_tactil?.DesactivarAutoFire();
			_menuArmas?.EstablecerAbierto(false);
			_menuMochila?.EstablecerAbierto(false);
			if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			if (_modoFightActivo || _kfKatanaActiva)
			{
				CancelarAgarreKungFu();
				_modoFightActivo = false;
				_kfKatanaActiva = false;
				_kfBloqueando = false;
				_kfBloqueoMovil = false;
				_avatarRig?.EstablecerModoKatanaFight(false);
				_avatarRig?.EstablecerModoKungFu(false);
			}
			_binocularesUi.EstablecerActivo(true);
			_miraOjoDePezUi?.DesactivarInmediato();
			LimpiarVehiculoEnfocadoOptica();
			ActualizarFarCamara();
			if (_avatarRig != null) _avatarRig.Visible = false;
			if (_pivoteArma != null) _pivoteArma.Visible = false;
			if (_reticula != null) _reticula.Visible = false;
		}
		else
		{
			if (!BinocularesActivos) return;
			_binocularesUi.EstablecerActivo(false);
			ActualizarFarCamara();
			_fovObjetivo = FovNormal;
			if (_reticula != null) _reticula.Visible = true;
			AplicarModoPerspectiva();
		}
		_tactil?.QueueRedraw();
	}

	public void AlternarBinocularesMovil()
	{
		EstablecerBinoculares(!BinocularesActivos);
	}
	private Label _zoomLabel;
	private Label _objetivoLabel;
	private ColorRect _vignetteDano;
	private PanelContainer _panelMuerte;
	private MiniMapaRadar _radar;
	private MiraOjoDePezUi _miraOjoDePezUi;
	private VehiculoUrbano _vehiculoEnfocadoOptica;
	private float _acumChequeoVehOptica = 0.0f;
	private float _ultimaDistanciaBlancoM = -1.0f;
	private MarcadoresHud _marcadores;
	private PanelMotoTactico _panelMotoTactico;
	private MenuArmasHolografico _menuArmas;
	private MenuMochilaHolografico _menuMochila;
	private readonly List<ItemMochila> _mochila = new();
	private CorotoReactivo _objetoCargado;
	private Node3D _pivoteCarga;
	private bool _manteniendoE = false;
	private float _tiempoManteniendoE = 0.0f;
	private bool _eHoldConsumido = false;
	private float _bobCargaTiempo = 0.0f;
	private Control _visorCambioArmaPc;
	private float _timerVisorArmaPc = 0.0f;
	private const float DuracionVisorArmaPc = 1.65f;
	private bool _hudArmasInicializado = false;
	private ControlesTactiles _tactil;
	private InspectorSandbox _inspectorSandbox;
	private ChatSocialUi _chatUi;
	private ControlRemotoTvUi _controlTvUi;
	private AsientoInteractivo _asientoActual;
	private Vector3 _posAnclaAsiento = Vector3.Zero;
	private Vector3 _posSalidaAsiento = Vector3.Zero;
	private float _yawBaseAsiento = 0.0f;
	private float _tiempoSentado = 0.0f;
	private double _acumHud = 0.0;
	private double _acumTelemetria = 0.0;
	private double _minFpsVentana = 999.0;

	public override void _Ready()
	{
		RegistrarControles();
		// Colisionar con mundo/edificios/vehículos (capa 1) Y con todos los NPCs urbanos/interiores (capa 4) -> cero atravesar personas!
		CollisionLayer = 1;
		CollisionMask = 1 | 4;
		// Permitir subir y bajar escaleras interiores empinadas suavemente sin resbalar ni vibrar
		FloorMaxAngle = Mathf.DegToRad(64.0f);
		FloorSnapLength = 0.28f;
		_camara = GetNode<Camera3D>("Camera3D");
		_colisionJugador = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				   OS.HasFeature("mobile") ||
				   DisplayServer.IsTouchscreenAvailable();

		// En Android: escalar solo el render 3D (0.66x por defecto) manteniendo el HUD 2D a resolución nativa nítida
		GetViewport().Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
		if (_esMovil)
		{
			GetViewport().Scaling3DScale = 0.66f;
		}
		ActualizarFarCamara();

		CrearModeloArmas();
		InicializarAvatarJugador();
		CrearLinternaCabecera();
		Sector5SaveManager.Cargar();
		SaludMax = Sector5SaveManager.ObtenerSaludMaxima();
		Salud = SaludMax;
		EstaminaMax = Sector5SaveManager.ObtenerEnergiaMaxima();
		Estamina = EstaminaMax;
		Sector5SaveManager.AlPagarDeudaAutomatica += AlPagarDeudaHospitalAutomatica;
		CrearHud();
		RestaurarMochilaDesdeSave();
		_chatUi = new ChatSocialUi();
		_chatUi.Inicializar(this, _esMovil);
		AddChild(_chatUi);
		_controlTvUi = new ControlRemotoTvUi();
		_controlTvUi.Inicializar(this, _esMovil);
		AddChild(_controlTvUi);
		_inspectorSandbox = new InspectorSandbox();
		_inspectorSandbox.Inicializar(this, _esMovil);
		AddChild(_inspectorSandbox);
		SeleccionarArma(ArmaTipo.M16A2, salirDeCasual: false);
		_sinArmaCasual = true;
		_modoMarchaPc = ModoMarchaPie.Caminar;
		_tactil?.EstablecerModoMarcha(0);
		MarchaActual = ModoMarchaPie.Caminar;
		AplicarEstadoModoCasual();
		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.DanoRecibidoParaJugadorLocal += AlRecibirDanoRed;
			RedMultijugador.Instancia.MotoRobadaPorOtro += AlSufrirRoboMotoRed;
			RedMultijugador.Instancia.DisparoRemotoDetectado += AlDetectarDisparoRemoto;
		}
		if (DisplayServer.GetName() != "headless" && ChatSocialManager.Instancia != null)
		{
			ChatSocialManager.Instancia.NombreOficialAsignado += AlAsignarNombreChat;
			ChatSocialManager.Instancia.ConectarSesion(AvatarCatalog.ObtenerNombreSolicitado(), AvatarCatalog.PerfilActual.AvatarId);
		}
	}

	public override void _ExitTree()
	{
		Engine.TimeScale = 1.0;
		VozLiveManager.Instancia?.EstablecerPttPresionado(false);
		Sector5SaveManager.AlPagarDeudaAutomatica -= AlPagarDeudaHospitalAutomatica;
		GuardarEstadoCompletoEnSave();
		if (ChatSocialManager.Instancia != null)
		{
			ChatSocialManager.Instancia.NombreOficialAsignado -= AlAsignarNombreChat;
		}
		if (RedMultijugador.Instancia != null)
		{
			RedMultijugador.Instancia.DanoRecibidoParaJugadorLocal -= AlRecibirDanoRed;
			RedMultijugador.Instancia.MotoRobadaPorOtro -= AlSufrirRoboMotoRed;
			RedMultijugador.Instancia.DisparoRemotoDetectado -= AlDetectarDisparoRemoto;
		}
	}

	private void AlSufrirRoboMotoRed(int motoNetId, long nuevoDuenoPeer, string nombreLadron)
	{
		long miPeer = RedMultijugador.Instancia?.Multiplayer?.MultiplayerPeer != null ? RedMultijugador.Instancia.Multiplayer.GetUniqueId() : 0;
		if (nuevoDuenoPeer == miPeer) return;
		if (_motoPropiaActiva != null && GodotObject.IsInstanceValid(_motoPropiaActiva) && _motoPropiaActiva.MotoNetId == motoNetId)
		{
			if (_motoActual == _motoPropiaActiva)
			{
				SalirDeMoto(porDerriboOChoque: true);
			}
			_motoPropiaActiva = null;
			_combate?.MostrarAlerta($"¡{nombreLadron} SE ROBÓ TU MOTO! (Flota: {TotalMotosFlota})", 3.2f);
			_tactil?.QueueRedraw();
		}
	}

	private void AlAsignarNombreChat(string nombreOficial)
	{
		RedMultijugador.Instancia?.SincronizarNombreOficialLocal(nombreOficial);
	}

	private void AlRecibirDanoRed(long senderPeer, float dano, long atacante)
	{
		Vector3 posAt = Vector3.Zero;
		string nomAt = "JUGADOR";
		if (RedMultijugador.Instancia != null && RedMultijugador.Instancia.IntentarObtenerPosicionPeer(atacante, out Vector3 pRes, out string nRes))
		{
			posAt = pRes;
			nomAt = nRes;
		}
		RecibirDano(dano, posAt);
		if (EnMoto && posAt != Vector3.Zero)
		{
			_panelMotoTactico?.RegistrarDisparoEntrante(posAt, nomAt, 1.5f);
		}
	}

	private void AlDetectarDisparoRemoto(Vector3 origen, Vector3 dir, string tipoArma, string tirador)
	{
		if (!EnMoto || EstaMuerto) return;
		Vector3 posJ = GlobalPosition + Vector3.Up * 1.1f;
		float lenSq = dir.LengthSquared();
		if (lenSq < 0.0001f) return;
		Vector3 dNorm = dir / Mathf.Sqrt(lenSq);
		Vector3 delta = posJ - origen;
		float t = delta.Dot(dNorm);
		if (t > 2.0f && t < 220.0f)
		{
			Vector3 cercano = origen + dNorm * t;
			if (cercano.DistanceSquaredTo(posJ) <= 15.0f * 15.0f)
			{
				_panelMotoTactico?.RegistrarDisparoEntrante(origen, $"{tipoArma} ({tirador})", 1.25f);
			}
		}
	}

	public void NotificarFuegoCercanoEnMoto(Vector3 origen, string etiqueta)
	{
		if (!EnMoto || EstaMuerto) return;
		_panelMotoTactico?.RegistrarDisparoEntrante(origen, etiqueta, 0.9f);
	}

	private void AlRecibirImpactoMoto(Vector3 origenAtacante, MotoUrbana.TipoDanoMoto tipo, float dano)
	{
		string tag = tipo switch
		{
			MotoUrbana.TipoDanoMoto.BalaLigera => "BALA",
			MotoUrbana.TipoDanoMoto.BalaCalibreMedio => "FUSIL",
			MotoUrbana.TipoDanoMoto.BalaPesada => "CALIBRE .50",
			MotoUrbana.TipoDanoMoto.Explosion => "EXPLOSION",
			MotoUrbana.TipoDanoMoto.Lanzallamas => "FUEGO",
			MotoUrbana.TipoDanoMoto.Motosierra => "SIERRA",
			_ => "IMPACTO"
		};
		_panelMotoTactico?.RegistrarDisparoEntrante(origenAtacante, tag, 1.4f);
	}

	private void InicializarAvatarJugador()
	{
		AvatarCatalog.CargarPerfil();
		_terceraPersona = AvatarCatalog.PerfilActual.VistaTerceraPersona;
		if (DisplayServer.GetName() == "headless") return;

		_avatarRig = new AvatarRigController { Name = "AvatarJugadorLocal" };
		AddChild(_avatarRig);
		_avatarRig.CargarAvatar(AvatarCatalog.PerfilActual.AvatarId, modoPreview: false);
		AplicarModoPerspectiva();
	}

	public void AlternarPerspectivaMovil()
	{
		if (EstaMuerto || EnVehiculo || _modoDron) return;
		_terceraPersona = !_terceraPersona;
		AvatarCatalog.PerfilActual.VistaTerceraPersona = _terceraPersona;
		AvatarCatalog.GuardarPerfil();
		AplicarModoPerspectiva();
		_combate?.MostrarAlerta(_terceraPersona
			? "VISTA: 3ª PERSONA (AVATAR COMPLETO) [V]"
			: "VISTA: 1ª PERSONA (BRAZOS AVATAR) [V]", 2.2f);
		_tactil?.QueueRedraw();
	}

	private void AplicarModoPerspectiva()
	{
		bool tieneRig = _avatarRig != null && _avatarRig.Cargado;
		if (_avatarRig != null)
		{
			_avatarRig.Visible = !EnVehiculo && !_modoDron && !BinocularesActivos;
			_avatarRig.EstablecerModoPrimeraPersona(!_terceraPersona);
			_avatarRig.EstablecerModoCasual(EnModoCasual || CargandoObjeto);
		}
		if (_pivoteArma != null)
		{
			_pivoteArma.Visible = !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && !BinocularesActivos && (_modoDron || !tieneRig);
		}
		if (_camara != null)
		{
			_camara.Near = (!_terceraPersona && !_modoDron && !EnVehiculo) ? 0.03f : 0.08f;
			if (!EnVehiculo && !_modoDron)
			{
				if (EnProne)
				{
					_camaraPosActualLocal = _terceraPersona
						? new Vector3(0.42f, 0.56f, 2.15f)
						: new Vector3(0.0f, 0.45f, -0.18f);
				}
				else
				{
					_camaraPosActualLocal = _terceraPersona
						? new Vector3(0.48f, 1.54f, 2.35f)
						: (tieneRig ? _avatarRig.ObtenerPosicionCamaraFpsLocal() : new Vector3(0.02f, 1.54f, -0.10f));
				}
				_camara.Position = _camaraPosActualLocal;
			}
		}
	}

	public bool PuntoEnMenuStartPausa(Vector2 pos) => _mundo?.MenuPausaStart != null && _mundo.MenuPausaStart.PuntoEnUi(pos);
	public bool PuntoEnHudAr(Vector2 pos) => _mundo?.ModoAr != null && _mundo.ModoAr.PuntoEnUi(pos);
	public bool EnPausaGlobal => _mundo?.MenuPausaStart != null && _mundo.MenuPausaStart.Pausado;

	public void VolverALobbyMovil()
	{
		GuardarEstadoCompletoEnSave();
		Engine.TimeScale = 1.0;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		VozLiveManager.Instancia?.EstablecerPttPresionado(false);
		ChatSocialManager.Instancia?.DesconectarSesionSync();
		RedMultijugador.Instancia?.Desconectar();
		GetTree().ChangeSceneToFile("res://lobby_avatar.tscn");
	}

	public void GuardarEstadoCompletoEnSave()
	{
		if (!EnMundoAbiertoEconomia) return;
		SincronizarMochilaEnSave();
		string sector = Mundo.ObtenerSectorEnPosicion(GlobalPosition);
		var puertas = _mundo?.Interiores?.ExportarPuertasDesbloqueadas();
		Sector5SaveManager.GuardarEstadoEnPartida(GlobalPosition, Rotation.Y, Salud, Estamina, sector, puertas);
	}

	public void RefrescarAccesoriosArmasEnVivo()
	{
		_avatarRig?.AplicarAccesoriosArmasGuardados();
		int capMag = CapacidadCargadorActual;
		if (_balasCargador > capMag) _balasCargador = capMag;
		else if (Sector5SaveManager.TieneCargadorExtActivo((int)_armaActual) && _balasCargador == CapCargador) _balasCargador = capMag;
		int capDshk = CapacidadCintaDshk;
		if (_balasCintaDshk > capDshk) _balasCintaDshk = capDshk;
		else if (Sector5SaveManager.TieneCargadorExtActivo((int)ArmaTipo.TwinDshk) && _balasCintaDshk == CapCintaDshk) _balasCintaDshk = capDshk;
	}

	public void ActivarModoSamuraiParaCompetencia()
	{
		_sinArmaCasual = false;
		_kfKatanaActiva = true;
		_avatarRig?.EstablecerModoCasual(false);
		_avatarRig?.EstablecerModoKungFu(true);
		_avatarRig?.EstablecerModoKatanaFight(true);
		_avatarRig?.AplicarAccesoriosArmasGuardados();
		if (_pivoteArma != null) _pivoteArma.Visible = false;
	}

	public void AlternarChatMovil()
	{
		_chatUi?.Alternar();
	}

	public void ConfigurarMundo(Mundo mundo, List<Mundo.WaypointInfo> waypoints, DirectionalLight3D sol, GestorDestruccion gestor, GestorCombate combate, SenalizacionMaracay senales)
	{
		_mundo = mundo;
		_waypoints = waypoints ?? new List<Mundo.WaypointInfo>();
		_sol = sol;
		_gestor = gestor;
		_combate = combate;

		if (_radar != null)
		{
			_radar.Inicializar(mundo, this, combate);
		}
		if (_marcadores != null)
		{
			_marcadores.Inicializar(_camara, mundo, senales);
		}
		if (_panelMotoTactico != null)
		{
			_panelMotoTactico.Inicializar(this, mundo, combate, gestor);
		}
		if (_rutaEnfermeria == null && DisplayServer.GetName() != "headless")
		{
			_rutaEnfermeria = new RutaEnfermeria3D();
			_rutaEnfermeria.Inicializar(mundo, this);
			mundo.AddChild(_rutaEnfermeria);
		}
		if (_miraBalistica != null)
		{
			_miraBalistica.Configurar(this, mundo, combate, gestor, _esMovil);
		}
		if (_binocularesUi == null && DisplayServer.GetName() != "headless")
		{
			_binocularesUi = new BinocularesUi();
			AddChild(_binocularesUi);
			_binocularesUi.Inicializar(this, mundo?.Iss, mundo?.CieloAstronomico, _esMovil);
		}
		if (_miraOjoDePezUi == null && DisplayServer.GetName() != "headless")
		{
			_miraOjoDePezUi = new MiraOjoDePezUi();
			AddChild(_miraOjoDePezUi);
			_miraOjoDePezUi.Inicializar(_esMovil);
		}

		// Aplicar perfil dual inteligente (auto-detecta GPU + backend Compatible/Forward+ y carga preferencia guardada)
		_graficos.Inicializar(_esMovil);
		AplicarCalidadGrafica(_graficos.NivelActual, mostrarAlerta: false, guardar: false);

		// En modo Misiones, Carreras Caóticas, Corte Aéreo o AR, el director respectivo posiciona al jugador
		if (!SistemaMisiones.EnModoMision && !SistemaMisiones.EnModoCarreras && !SistemaMisiones.EnCompetenciaCorteAereo && !SistemaMisiones.EnModoArMixta)
		{
			if (Sector5SaveManager.CargarDesdePartidaGuardada && !Sector5SaveManager.EsModoAdmin && Sector5SaveManager.Datos.TienePartidaGuardada)
			{
				Sector5SaveManager.CargarDesdePartidaGuardada = false;
				var sd = Sector5SaveManager.Datos;
				float ySueloG = _mundo != null ? _mundo.ObtenerAlturaSuelo(sd.PosX, sd.PosZ) : sd.PosY;
				float yRealG = Mathf.Max(ySueloG + 0.08f, sd.PosY);
				GlobalPosition = new Vector3(sd.PosX, yRealG, sd.PosZ);
				Rotation = new Vector3(0.0f, sd.YawRad, 0.0f);
				Salud = Mathf.Clamp(sd.SaludActual, 20.0f, SaludMax);
				Estamina = Mathf.Clamp(sd.EnergiaActual, 15.0f, EstaminaMax);
				_mundo?.Interiores?.ImportarPuertasDesbloqueadas(sd.PuertasForzadas);
				_combate?.MostrarAlerta($"💾 PARTIDA CARGADA (RANURA {Sector5SaveManager.RanuraActiva + 1}) · {sd.SectorGuardado} · ${sd.Dolares:N0}", 4.2f);
			}
			else
			{
				Sector5SaveManager.CargarDesdePartidaGuardada = false;
				SpawnAleatorioTotal(mostrarCartelInicial: true);
			}
			if (Sector5SaveManager.EvaluarVencimientoDeuda24h(out bool pagoAutoIni, out _, out bool embargoIni, out string msgDeudaIni))
			{
				if (embargoIni) EjecutarEmbargoHospital24h(msgDeudaIni);
				else if (pagoAutoIni) _combate?.MostrarAlerta(msgDeudaIni, 4.5f);
			}
			else if (Sector5SaveManager.TieneDeudaHospital)
			{
				_combate?.MostrarAlerta($"🏥 DEUDA HOSPITAL: -${Sector5SaveManager.DeudaHospitalUsd:N0} · Vence en {Sector5SaveManager.FormatearTiempoRestanteDeuda()} (reloj 24h)", 4.8f);
			}
		}
		else
		{
			Sector5SaveManager.CargarDesdePartidaGuardada = false;
			PosicionarAlRasDeCalleInicial();
			RegistrarCheckpointMision(GlobalPosition, Rotation.Y, "Inicio de Misión");
			if (SistemaMisiones.EnModoCarreras || SistemaMisiones.EnCompetenciaParkour)
			{
				if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
			}
			else
			{
				if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
			}
		}
		ActualizarPanelEconomiaHud();

		// Inicializar flota de motos en Multijugador (1 moto propia inicial; sin respawn si te la destruyen)
		_flotaMotosReserva.Clear();
		_motoPropiaActiva = null;
		if (EsMultijugador && RedMultijugador.Instancia != null)
		{
			_flotaMotosReserva.Add(new MotoGuardada
			{
				MotoNetId = RedMultijugador.Instancia.GenerarMotoNetId(),
				Salud = MotoUrbana.SaludMaxima,
				EnFuego = false,
				Origen = "Propia"
			});
			int jugadores = RedMultijugador.Instancia.TotalJugadoresConectados;
			if (EsPartidaVps)
			{
				_combate?.MostrarAlerta(
					$"SALA VPS: {jugadores}/12 jugadores (Óptimo 8–12) | 1 Moto en flota [Y] | T-72 oculto",
					4.2f);
			}
			else
			{
				_combate?.MostrarAlerta(
					$"SALA LAN: {jugadores}/12 jugadores | 1 Moto en flota [Y] (sin respawn si la destruyen)",
					3.6f);
			}
		}
	}

	public void AlternarCalidadGraficaMovil()
	{
		AplicarCalidadGrafica(_graficos.NivelActual + 1, mostrarAlerta: true, guardar: true);
	}

	private void ActualizarFarCamara()
	{
		if (_camara == null) return;
		if (BinocularesActivos || EnModoGeneral)
		{
			_camara.Far = 2200.0f;
			return;
		}
		if (_esMovil)
		{
			_camara.Far = _graficos.NivelActual == 0 ? 115.0f : (_graficos.NivelActual == 1 ? 135.0f : 160.0f);
		}
		else if (GestorGraficosMaracay.EsGpuIntegradaActual)
		{
			_camara.Far = _graficos.NivelActual == 0 ? 175.0f : 215.0f;
		}
		else
		{
			_camara.Far = 1600.0f;
		}
	}

	public void AplicarCalidadGrafica(int nivel, bool mostrarAlerta = false, bool guardar = true)
	{
		string desc = _graficos.AplicarNivel(nivel, GetViewport(), _sol, _mundo?.EntornoMundo, _mundo?.Clima, guardar);
		ActualizarFarCamara();
		if (mostrarAlerta)
		{
			_combate?.MostrarAlerta($"GRÁFICOS [J]: {desc}", 2.8f);
		}
	}

	private void CrearLinternaCabecera()
	{
		if (_camara == null) return;
		_linternaAvatar = new SpotLight3D
		{
			Name = "LinternaCabeceraAvatar",
			Position = new Vector3(0.0f, 0.08f, -0.15f),
			RotationDegrees = new Vector3(-2.0f, 0.0f, 0.0f),
			LightColor = new Color(0.96f, 0.98f, 1.0f),
			LightEnergy = 5.4f,
			SpotRange = _esMovil ? 22.0f : (GestorGraficosMaracay.EsGpuIntegradaActual ? 26.0f : 58.0f),
			SpotAngle = 45.0f,
			SpotAttenuation = 1.15f,
			ShadowEnabled = false,
			Visible = false
		};
		_camara.AddChild(_linternaAvatar);
	}

	private void ActualizarLinternaAvatar()
	{
		if (_linternaAvatar == null) return;
		if (EnVehiculo)
		{
			_linternaAvatar.Visible = false;
			return;
		}
		bool autoOn = !_esMovil && (_mundo?.Clima?.LucesAutomaticasActivas ?? false);
		bool debeEncender = _nvgActivo || _linternaModo switch
		{
			1 => true,
			2 => false,
			_ => autoOn
		};
		_linternaAvatar.Visible = debeEncender;
		_linternaAvatar.LightEnergy = _nvgActivo ? 7.8f : 5.4f;
	}

	public void AplicarSacudida(float intensidad)
	{
		_sacudida = Mathf.Clamp(_sacudida + intensidad, 0.0f, 1.3f);
	}

	public void MostrarConfirmacionImpacto(bool criticoODestruida)
	{
		_tiempoHitmarker = criticoODestruida ? 0.22f : 0.10f;
		_reticula?.ActivarHitmarker(criticoODestruida);
	}

	public void AlternarInspectorSandbox(bool porTactil = false)
	{
		_inspectorSandbox?.Alternar(porTactil);
	}

	public void EstablecerInspectorActivo(bool activo)
	{
		if (activo)
		{
			_miraOjoDePezUi?.DesactivarInmediato();
			Velocity = Vector3.Zero;
			CancelarGrapple();
			if (EnAsiento) LevantarseDeAsiento();
			_chatUi?.Cerrar();
			_controlTvUi?.Cerrar();
			VozLiveManager.Instancia?.EstablecerPttPresionado(false);
			_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			_tactil?.ResetearPorInspector();
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);

			if (EnMoto)
			{
				_motoActual.EstablecerModoInspector(true);
			}
			else if (!EnVehiculo && !_modoDron)
			{
				if (_avatarRig != null)
				{
					_avatarRig.Visible = true;
					_avatarRig.EstablecerModoPrimeraPersona(false);
				}
				if (_pivoteArma != null) _pivoteArma.Visible = false;
			}
		}
		else
		{
			_avatarRig?.EstablecerAnimacionCongelada(false);
			if (EnMoto)
			{
				_motoActual.EstablecerModoInspector(false);
			}
			AplicarModoPerspectiva();
		}
	}

	public void RecibirDano(float dano, Vector3 origenDisparo = default)
	{
		if (EstaMuerto || ModoSandbox || _modoDron || EnTanque || EnMiniTanque || EnInspectorSandbox || DialogoMemeAbierto) return;
		if (SistemaMisiones.EnModoCarreras || EnModoAr)
		{
			// Solo Carreras Caóticas y Modo AR conservan inmunidad; Misiones y Mundo Abierto tienen mortalidad real!
			_flashDano = Mathf.Clamp(_flashDano + 0.25f, 0.0f, 0.45f);
			AplicarSacudida(0.14f);
			return;
		}
		if (EnPickupTorreta)
		{
			// En la torreta M2 .50 de Misión 01 la carrocería blindada absorbe parte del fuego (38% pasa al artillero)
			dano *= 0.38f;
		}
		if (_kfIframesTimer > 0.0f) return;
		if (_kfBloqueando && EnModoKungFu)
		{
			if (EnModoKatanaFight)
			{
				dano *= 0.12f;
				AplicarSacudida(0.06f);
				ReproducirSfxKatana("clang");
				if (EnProne) _avatarRig?.ReproducirImpactoKatana(agachadoBloqueo: true);
				Vector3 posParry = GlobalPosition + Vector3.Up * (EnProne ? 0.85f : 1.25f) - GlobalTransform.Basis.Z * 0.65f;
				_gestor?.CrearPuffVfx(posParry, -GlobalTransform.Basis.Z * 2.5f + Vector3.Up * 0.6f, 0.10f, 0.36f, 0.20f, new Color(0.32f, 1.0f, 0.66f, 0.96f), true);
			}
			else
			{
				dano *= 0.25f;
				AplicarSacudida(0.08f);
			}
		}
		else if (EnModoKatanaFight && dano >= 6.0f && Salud - dano > 0.0f && _kfCooldown <= 0.10f)
		{
			_avatarRig?.ReproducirImpactoKatana(agachadoBloqueo: false);
		}
		else if (EnModoKungFu && !EnModoKatanaFight && !_kfBloqueando && Salud - dano > 0.0f)
		{
			if (dano >= 22.0f)
			{
				CancelarAgarreKungFu();
				_kfCooldown = 1.15f;
				_avatarRig?.ReproducirAccionKungFu("ma_knock_a", 1.08f, speedScale: 1.22f, interrumpible: false);
				_avatarRig?.EncadenarAccionKungFu("ma_getup_a", 1.28f, speedScale: 1.42f, interrumpible: true);
				RedMultijugador.Instancia?.NotificarAccionKungFu("ma_knock_a", 1.08f);
			}
			else if (dano >= 5.0f && _kfCooldown <= 0.10f && !EnAgarreKungFu)
			{
				_avatarRig?.ReproducirAccionKungFu("ma_hit_a", 0.34f, speedScale: 1.05f, interrumpible: true);
				RedMultijugador.Instancia?.NotificarAccionKungFu("ma_hit_a", 0.34f);
			}
		}

		if (EnMoto && origenDisparo != default)
		{
			_panelMotoTactico?.RegistrarDisparoEntrante(origenDisparo, "IMPACTO", 1.5f);
		}

		Salud = Mathf.Max(0.0f, Salud - dano);
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashDano = Mathf.Clamp(_flashDano + 0.55f, 0.0f, 0.85f);
		AplicarSacudida(0.24f);
		_gestor?.Audio?.ReproducirDanoJugador();

		// Si va en moto y recibe impacto fuerte (o muere), el piloto cae y la moto rueda por el suelo
		if (EnMoto && (dano >= 38.0f || Salud <= 0.0f))
		{
			var motoCaida = _motoActual;
			Vector3 velMoto = motoCaida.Velocity;
			SalirDeMoto(porDerriboOChoque: true);
			motoCaida.TumbarYRodarPorSuelo(velMoto + Vector3.Up * 1.4f, GD.Randf() > 0.5f ? 1.0f : -1.0f);
			if (Salud > 0.0f)
			{
				Velocity = velMoto * 0.55f + Vector3.Up * 4.2f;
				_tiempoVueloEyeccion = 0.75f;
				_combate?.MostrarAlerta("¡TE DERRIBARON DE LA MOTO!", 2.4f);
			}
		}

		if (Salud <= 0.0f)
		{
			Morir();
		}
	}

	/// <summary>
	/// Emergencia Médica activa en Mundo Abierto: cuando sufres quemaduras, trauma grave o quedas crítico (&lt; 32 HP),
	/// se activa cuenta regresiva (38–50s) y flechas verdes 3D por las calles hacia la Clínica más cercana.
	/// Se estabiliza al instante usando un Botiquín [Tab] o llegando a una Enfermería/Policlínica.
	/// </summary>
	public void ActivarEmergenciaEnfermeria(string motivo, float severidad)
	{
		if (EstaMuerto || ModoSandbox || !EnMundoAbiertoEconomia) return;
		if (Salud >= 32.0f && !RequiereEnfermeria) return;
		RequiereEnfermeria = true;
		_motivoEnfermeria = string.IsNullOrWhiteSpace(motivo) ? "EMERGENCIA MÉDICA" : motivo;
		float durNueva = Mathf.Lerp(50.0f, 38.0f, Mathf.Clamp(severidad, 0.0f, 1.0f));
		_tiempoEnfermeria = _tiempoEnfermeria > 0.5f ? Mathf.Min(_tiempoEnfermeria, durNueva) : durNueva;
		ActualizarBannerEnfermeria();
		_combate?.MostrarAlerta($"✚ {_motivoEnfermeria}: Usa Botiquín [Tab] o sigue las flechas verdes al Hospital ({_tiempoEnfermeria:F0}s)", 3.5f);
	}

	public void TratarEnEnfermeria(string nombreCentro)
	{
		if (EstaMuerto) return;
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
		_motivoEnfermeria = "";
		_danoQuemaduraAcum = 0.0f;
		_tiempoEnFuego = 0.0f;
		_flashFuego = 0.0f;
		Salud = SaludMax;
		Estamina = EstaminaMax;
		AgotadoEstamina = false;
		_fatigaProfunda = 0.0f;
		_delayRecuperacion = 0.0f;
		ActualizarBarraSaludSuperior();
		ActualizarPanelEconomiaHud();
		if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
		_combate?.MostrarAlerta($"✚ ESTABILIZADO EN {nombreCentro} — Salud y Energía al 100%", 3.2f);
	}

	/// <summary>
	/// Exposición térmica progresiva a llamas/incendios reales (a pie o cruzando en moto):
	/// el daño escala con la intensidad y el tiempo de permanencia; si te quedas mucho mueres,
	/// si escapas a tiempo con quemaduras graves se activa la cuenta regresiva hacia Enfermería.
	/// </summary>
	public void AplicarCalorFuego(float calor, float dt, Vector3 origenFuego, string fuente)
	{
		if (EstaMuerto || ModoSandbox || SistemaMisiones.EnModoCarreras || EnModoAr || _modoDron || EnTanque || EnMiniTanque || EnPickupTorreta || EnInspectorSandbox || DialogoMemeAbierto || calor <= 0.08f) return;

		_tiempoEnFuego += dt * Mathf.Clamp(calor, 0.45f, 1.90f);
		float tasaDano = (13.0f + 19.0f * calor + Mathf.Min(_tiempoEnFuego, 4.5f) * 7.5f);
		float danoFrame = tasaDano * dt;

		RecibirDanoQuemadura(danoFrame, origenFuego, string.IsNullOrEmpty(fuente) ? "incendio" : fuente, silencioso: true);

		if (!EstaMuerto && _cooldownAlertaFuego <= 0.0f)
		{
			_cooldownAlertaFuego = 1.55f;
			_combate?.MostrarAlerta($"🔥 ¡TE ESTÁS QUEMANDO ({fuente})! ¡SAL DEL FUEGO!", 1.5f);
		}

		if (!EstaMuerto && Salud < 32.0f && (_danoQuemaduraAcum >= 20.0f || _tiempoEnFuego >= 1.35f))
		{
			float sev = Mathf.Clamp(_danoQuemaduraAcum / 65.0f, 0.35f, 1.0f);
			ActivarEmergenciaEnfermeria("QUEMADURAS GRAVES", sev);
		}
	}

	public void RecibirDanoQuemadura(float dano, Vector3 origen, string motivo, bool silencioso = false)
	{
		if (EstaMuerto || ModoSandbox || SistemaMisiones.EnModoCarreras || EnModoAr || _modoDron || EnTanque || EnMiniTanque || EnPickupTorreta || EnInspectorSandbox || DialogoMemeAbierto || dano <= 0.0f) return;

		bool inmuneDesastre = _mundo?.Clima?.ClimaExtremoActivo ?? false;
		Salud = inmuneDesastre ? Mathf.Max(18.0f, Salud - dano * 0.35f) : Mathf.Max(0.0f, Salud - dano);
		_danoQuemaduraAcum += dano;
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashFuego = Mathf.Clamp(_flashFuego + Mathf.Clamp(dano * 0.045f, 0.14f, 0.65f), 0.0f, 0.92f);

		if (_cooldownAudioQuemadura <= 0.0f)
		{
			_cooldownAudioQuemadura = 0.65f;
			_gestor?.Audio?.ReproducirDanoJugador();
			AplicarSacudida(0.16f);
		}

		if (!silencioso && Salud > 0.0f && Salud < 32.0f && _danoQuemaduraAcum >= 22.0f)
		{
			ActivarEmergenciaEnfermeria("QUEMADURAS TÉRMICAS", Mathf.Clamp(_danoQuemaduraAcum / 65.0f, 0.30f, 0.92f));
		}

		if (Salud <= 0.0f)
		{
			Morir($"Calcinado por {motivo}");
		}
	}

	/// <summary>
	/// Consecuencias físicas reales de explosiones, esquirlas y bombardeos satelitales por sorpresa.
	/// </summary>
	public void RecibirImpactoExplosion(float dano, Vector3 origen, Vector3 impulso, bool soloEsquirlas, string etiqueta, bool esSatelite)
	{
		if (EstaMuerto || ModoSandbox || _modoDron || EnInspectorSandbox || dano <= 0.0f) return;
		if (SistemaMisiones.EnModoCarreras || EnModoAr)
		{
			AplicarSacudida(Mathf.Clamp(0.28f + dano * 0.006f, 0.25f, 0.65f));
			return;
		}
		if (EnPickupTorreta)
		{
			dano *= 0.35f;
			impulso = Vector3.Zero;
		}

		if (EnMoto && origen != default)
		{
			_panelMotoTactico?.RegistrarDisparoEntrante(origen, esSatelite ? "SATÉLITE" : "EXPLOSIÓN", 2.0f);
		}

		Salud = Mathf.Max(0.0f, Salud - dano);
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashDano = Mathf.Clamp(_flashDano + 0.72f, 0.0f, 0.95f);
		AplicarSacudida(Mathf.Clamp(0.35f + dano * 0.012f, 0.35f, 1.25f));
		_gestor?.Audio?.ReproducirDanoJugador();
		_avatarRig?.ReproducirImpacto();

		string msg = esSatelite
			? $"🛰 ¡BOMBARDEO SATELITAL POR SORPRESA! (-{dano:F0} HP)"
			: (soloEsquirlas ? $"💥 ¡ESQUIRLAS DE {etiqueta}! (-{dano:F0} HP)" : $"💥 ¡ONDA EXPANSIVA DE {etiqueta}! (-{dano:F0} HP)");
		_combate?.MostrarAlerta(msg, 3.0f);

		if (EnMoto && (dano >= 28.0f || esSatelite || Salud <= 0.0f))
		{
			var motoExp = _motoActual;
			Vector3 velM = motoExp.Velocity;
			SalirDeMoto(porDerriboOChoque: true);
			motoExp.TumbarYRodarPorSuelo(velM * 0.6f + impulso * 0.55f, GD.Randf() > 0.5f ? 1.0f : -1.0f);
			if (Salud > 0.0f)
			{
				Velocity = impulso;
				_tiempoVueloEyeccion = Mathf.Clamp(0.45f + impulso.Length() * 0.05f, 0.55f, 1.65f);
				_velCaidaMaxEyeccion = 0.0f;
			}
		}
		else if (!EnVehiculo && impulso.Length() > 3.5f && Salud > 0.0f)
		{
			Velocity += impulso;
			if (impulso.Length() > 7.5f)
			{
				_tiempoVueloEyeccion = Mathf.Clamp(0.35f + impulso.Length() * 0.045f, 0.45f, 1.40f);
				_velCaidaMaxEyeccion = 0.0f;
			}
		}

		if (Salud <= 0.0f)
		{
			Morir(esSatelite ? "Bombardeo satelital por sorpresa" : etiqueta);
			return;
		}

		if (dano >= 32.0f && Salud < 58.0f)
		{
			ActivarEmergenciaEnfermeria(soloEsquirlas ? "ESQUIRLAS Y HEMORRAGIA" : "TRAUMA POR EXPLOSIÓN", Mathf.Clamp((65.0f - Salud) / 55.0f, 0.35f, 1.0f));
		}
	}

	/// <summary>
	/// Impacto cinético real de escombros cayendo o de un edificio colapsando.
	/// </summary>
	public void RecibirImpactoEscombro(float dano, Vector3 origen, Vector3 impulso, string motivo)
	{
		if (EstaMuerto || ModoSandbox || SistemaMisiones.EnModoCarreras || EnModoAr || _modoDron || EnTanque || EnMiniTanque || EnPickupTorreta || EnInspectorSandbox || dano <= 0.0f) return;

		Salud = Mathf.Max(0.0f, Salud - dano);
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashDano = Mathf.Clamp(_flashDano + 0.58f, 0.0f, 0.90f);
		AplicarSacudida(Mathf.Clamp(0.28f + dano * 0.01f, 0.28f, 0.95f));
		_gestor?.Audio?.ReproducirDanoJugador();
		_avatarRig?.ReproducirImpacto();
		_combate?.MostrarAlerta($"🧱 {motivo} (-{dano:F0} HP)", 2.6f);

		if (!EnVehiculo && Salud > 0.0f && impulso.LengthSquared() > 1.0f)
		{
			Velocity += impulso;
		}

		if (Salud <= 0.0f)
		{
			Morir(motivo);
			return;
		}

		if (dano >= 32.0f && Salud < 55.0f)
		{
			ActivarEmergenciaEnfermeria("TRAUMATISMO POR ESCOMBROS", 0.55f);
		}
	}

	/// <summary>
	/// Atropello cinético real por vehículo en movimiento (tanque o moto sin control).
	/// </summary>
	public void RecibirAtropello(float dano, Vector3 origen, Vector3 impulso, string vehiculo)
	{
		if (EstaMuerto || ModoSandbox || SistemaMisiones.EnModoCarreras || EnModoAr || _modoDron || EnVehiculo || EnInspectorSandbox) return;

		Salud = Mathf.Max(0.0f, Salud - dano);
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashDano = Mathf.Clamp(_flashDano + 0.78f, 0.0f, 0.95f);
		AplicarSacudida(0.85f);
		_gestor?.Audio?.ReproducirDanoJugador();
		_avatarRig?.ReproducirImpacto();
		_combate?.MostrarAlerta($"🚨 ¡TE ATROPELLÓ {vehiculo}! (-{dano:F0} HP)", 3.0f);

		if (Salud > 0.0f)
		{
			Velocity = impulso;
			_tiempoVueloEyeccion = 0.75f;
			_velCaidaMaxEyeccion = 0.0f;
			if (dano >= 28.0f && Salud < 60.0f)
			{
				ActivarEmergenciaEnfermeria("ATROPELLO / FRACTURAS", 0.68f);
			}
		}
		else
		{
			Morir($"Atropellado por {vehiculo}");
		}
	}

	/// <summary>
	/// Realismo de colisión / aplastamiento: expulsa al piloto de la moto o blindado destruido con impulso y trauma cinético.
	/// </summary>
	public void EyectorPorChoque(Vector3 impulso, float dano, string alerta)
	{
		if (EstaMuerto) return;
		Velocity = impulso;
		float spd = impulso.Length();
		_tiempoVueloEyeccion = Mathf.Clamp(0.45f + spd * 0.06f, 0.55f, 1.85f);
		_velCaidaMaxEyeccion = 0.0f;
		AplicarSacudida(0.75f);
		_combate?.MostrarAlerta(alerta, 3.0f);
		_avatarRig?.ReproducirImpacto();
		if (!ModoSandbox)
		{
			Salud = Mathf.Max(0.0f, Salud - dano);
			ActualizarBarraSaludSuperior();
			_tiempoSinDano = 0.0f;
			_flashDano = Mathf.Clamp(_flashDano + 0.72f, 0.0f, 0.90f);
			_gestor?.Audio?.ReproducirDanoJugador();
			if (Salud <= 0.0f) Morir();
		}
	}

	/// <summary>
	/// Sacudida/lanzamiento físico cuando el jugador está subido en el techo de un vehículo o autobús
	/// y el conductor ejecuta una maniobra evasiva brusca (35% de los casos) para tumbarlo.
	/// </summary>
	public void EmpujarDesdeTechoVehiculo(Vector3 impulsoMundo, string motivoAlerta)
	{
		if (EstaMuerto || EnVehiculo || _modoDron || EnInspectorSandbox) return;
		Velocity = impulsoMundo;
		_tiempoVueloEyeccion = 0.58f;
		_velCaidaMaxEyeccion = 0.0f;
		_estaSaltando = true;
		AplicarSacudida(0.55f);
		_avatarRig?.ReproducirImpacto();
		if (!string.IsNullOrEmpty(motivoAlerta))
		{
			_combate?.MostrarAlerta(motivoAlerta, 2.6f);
		}
	}

	public void Curar(float cantidad)
	{
		if (EstaMuerto) return;
		Salud = Mathf.Min(SaludMax, Salud + cantidad);
	}

	public void AgregarMunicionPesada(int rpg, int c4)
	{
		_cohetesRpg = Math.Min(25, _cohetesRpg + rpg);
		_cargasC4Restantes = Math.Min(30, _cargasC4Restantes + c4);
	}

	public void RecargarSuministrosOleada()
	{
		AgregarMunicionPesada(3, 4);
		Curar(40.0f);
	}

	public void ReaparecerDesdeStart()
	{
		if (EstaMuerto && !SistemaMisiones.EnModoMision)
		{
			Reaparecer();
		}
	}

	private static int CalcularFacturaHospitalPorCausa(string causa)
	{
		string c = (causa ?? "").ToLowerInvariant();
		if (c.Contains("enfermería") || c.Contains("hospital")) return 1200;
		if (c.Contains("satelital") || c.Contains("explos") || c.Contains("calcin") || c.Contains("fuego")) return 1050;
		if (c.Contains("atropell") || c.Contains("caída") || c.Contains("escombro")) return 750;
		return 480;
	}

	private void ReiniciarDesdeCheckpointMision()
	{
		EstaMuerto = false;
		Salud = SaludMax;
		Estamina = EstaminaMax;
		AgotadoEstamina = false;
		_fatigaProfunda = 0.0f;
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
		_tiempoEnFuego = 0.0f;
		_danoQuemaduraAcum = 0.0f;
		_flashDano = 0.0f;
		_flashFuego = 0.0f;
		if (_panelMuerteMision != null) _panelMuerteMision.Visible = false;
		if (_panelMuerte != null) _panelMuerte.Visible = false;
		ActualizarBarraSaludSuperior();
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;

		if (_mundo?.DirectorMision != null && SistemaMisiones.MisionSeleccionadaId == SistemaMisiones.IdMision01)
		{
			_mundo.DirectorMision.ReintentarMisionDesdePausa();
		}
		else if (_mundo?.DirectorParkour != null && ModoMisionParkour)
		{
			_mundo.DirectorParkour.RecolocarJugadorEnCheckpoint();
		}
		else if (_tieneCheckpointMision)
		{
			AplicarPosicionPieSpawn(_cpMisionPos, _cpMisionYaw, _cpMisionEtiqueta);
			_combate?.ReiniciarOleadaActualTrasMuerte(mostrarAlerta: false);
		}
		else
		{
			PosicionarAlRasDeCalleInicial();
		}
		_combate?.MostrarAlerta($"↺ REINICIADO DESDE CHECKPOINT: {_cpMisionEtiqueta}", 2.8f);
		_tactil?.QueueRedraw();
	}

	private void AbortarMisionAMundoAbierto()
	{
		Engine.TimeScale = 1.0;
		SistemaMisiones.ModoSeleccionado = SistemaMisiones.ModoJuego.MundoAbierto;
		if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
		GetTree().ChangeSceneToFile("res://mundo.tscn");
	}

	private void Morir(string causa = "")
	{
		// En Misión 04 FRANCO el jugador SÍ puede morir (lo gestiona MisionFrancoDirector)
		if (ModoMisionFranco && _mundo?.DirectorFranco != null)
		{
			if (EstaMuerto) return;
			EstaMuerto = true;
			if (_francoBulletTimeRestante > 0.0f) { _francoBulletTimeRestante = 0.0f; Engine.TimeScale = 1.0; }
			if (BinocularesActivos) EstablecerBinoculares(false);
			_miraOjoDePezUi?.DesactivarInmediato();
			CancelarGrapple();
			_mundo.DirectorFranco.NotificarMuerteJugador(causa);
			return;
		}
		// Modo AR o Carreras Caóticas no usan muerte permanente
		if (EnModoAr || SistemaMisiones.EnModoCarreras)
		{
			Salud = SaludMax;
			EstaMuerto = false;
			RequiereEnfermeria = false;
			_tiempoEnfermeria = 0.0f;
			if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
			if (_panelMuerte != null) _panelMuerte.Visible = false;
			ActualizarBarraSaludSuperior();
			return;
		}
		if (EstaMuerto) return;
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		LimpiarVehiculoEnfocadoOptica();
		if (EnProne) EstablecerProne(false, silencioso: true);
		_mundo?.ModoGeneral?.DesactivarInmediatoPorMuerte();
		_selectorTransmision?.Ocultar();

		// 1 VIDA EN MISIONES + PANTALLA DE CHECKPOINT / ABORTAR MISIÓN
		if (SistemaMisiones.EnModoMision)
		{
			EstaMuerto = true;
			_causaUltimaMuerte = causa ?? "";
			RequiereEnfermeria = false;
			_tiempoEnfermeria = 0.0f;
			Velocity = Vector3.Zero;
			ActualizarBarraSaludSuperior();
			_menuArmas?.EstablecerAbierto(false);
			_menuMochila?.EstablecerAbierto(false);
			_tactil?.DesactivarAutoFire();
			if (_lblMuerteMision != null)
			{
				string det = string.IsNullOrWhiteSpace(_causaUltimaMuerte) ? "" : $"\n💀 {_causaUltimaMuerte}";
				_lblMuerteMision.Text = $"MISIÓN FALLIDA · CAÍSTE EN COMBATE{det}\nCheckpoint guardado: {_cpMisionEtiqueta}";
			}
			if (_capaHud != null) _capaHud.Visible = true;
			if (_panelMuerteMision != null)
			{
				_panelMuerteMision.ZIndex = 310;
				_panelMuerteMision.Visible = true;
			}
			if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Visible;
			_tactil?.QueueRedraw();
			return;
		}

		if (EnMoto)
		{
			var motoCaida = _motoActual;
			Vector3 velM = motoCaida.Velocity;
			SalirDeMoto(porDerriboOChoque: true);
			motoCaida.TumbarYRodarPorSuelo(velM + Vector3.Up * 1.2f, 1.0f);
		}
		else if (EnTanque)
		{
			SalirDelTanque();
		}
		else if (EnVehiculoUrbano)
		{
			SalirDeVehiculoUrbano();
		}
		else if (EscondidoEnTanqueAgua)
		{
			SalirDeTanqueAgua();
		}
		EstaMuerto = true;
		_causaUltimaMuerte = causa ?? "";
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
		_tiempoEnFuego = 0.0f;
		_danoQuemaduraAcum = 0.0f;
		if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
		Velocity = Vector3.Zero;
		ActualizarBarraSaludSuperior();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_tactil?.DesactivarAutoFire();

		// MUNDO ABIERTO: Factura del Hospital según gravedad + pérdida de armas de fuego + reloj real 24h si quedas debiendo!
		SincronizarMochilaEnSave();
		int costoFactura = CalcularFacturaHospitalPorCausa(_causaUltimaMuerte);
		Sector5SaveManager.RegistrarFacturaHospitalMuerte(costoFactura, out int pagadoAhora, out int deudaNueva, out int deudaTotal);
		CancelarAgarreKungFu();
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		_sinArmaCasual = true;
		_avatarRig?.EstablecerModoKatanaFight(false);
		_avatarRig?.EstablecerModoKungFu(false);
		AplicarEstadoModoCasual();
		ActualizarPanelEconomiaHud();

		if (_lblMuerte != null)
		{
			string detalle = string.IsNullOrWhiteSpace(_causaUltimaMuerte) ? "" : $"\n💀 {_causaUltimaMuerte}";
			string lineaFactura = deudaNueva > 0
				? $"\n🏥 FACTURA HOSPITAL: ${costoFactura:N0} · Pagaste ${pagadoAhora:N0} · DEUDA 24h: -${deudaTotal:N0}\n⏱ Tienes 24h reales para pagarla o te embargan todo en Open World"
				: $"\n🏥 FACTURA HOSPITAL PAGADA: -${pagadoAhora:N0} (Saldo: ${Sector5SaveManager.Dolares:N0})";
			string lineaPerdida = "\n✋ Perdiste tus armas de fuego · Conservas tu vehículo y mochila";
			_lblMuerte.Text = _esMovil
				? $"TRASLADADO AL HOSPITAL{detalle}{lineaFactura}{lineaPerdida}\nToca START para salir del Hospital"
				: $"TRASLADADO AL HOSPITAL{detalle}{lineaFactura}{lineaPerdida}\n\nPresiona [ESPACIO] para salir afuera del Hospital";
		}
		if (_capaHud != null) _capaHud.Visible = true;
		if (_panelMuerte != null)
		{
			_panelMuerte.ZIndex = 300;
			_panelMuerte.Visible = true;
		}
		_tactil?.QueueRedraw();
	}

	private void Reaparecer()
	{
		if (SistemaMisiones.EnModoMision)
		{
			ReiniciarDesdeCheckpointMision();
			return;
		}
		EstaMuerto = false;
		SaludMax = Sector5SaveManager.ObtenerSaludMaxima();
		EstaminaMax = Sector5SaveManager.ObtenerEnergiaMaxima();
		Salud = SaludMax;
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
		_motivoEnfermeria = "";
		_tiempoEnFuego = 0.0f;
		_danoQuemaduraAcum = 0.0f;
		_flashFuego = 0.0f;
		_velCaidaMaxPie = 0.0f;
		_causaUltimaMuerte = "";
		Estamina = EstaminaMax;
		AgotadoEstamina = false;
		_fatigaProfunda = 0.0f;
		_delayRecuperacion = 0.0f;
		_timerResbalon = 0.0f;
		_velResbalon = Vector3.Zero;
		_acumInestabilidadPiso = 0.0f;
		_metrosEscaleraAcum = 0.0f;
		_ultimoAvisoPisos = 0;
		_sinArmaCasual = true;
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		AplicarEstadoModoCasual();
		if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
		ActualizarBarraSaludSuperior();
		ActualizarPanelEconomiaHud();
		_balasCargador = CapCargador;
		_balasCintaDshk = CapCintaDshk;
		_avatarRig?.EstablecerMunicionTwinDshk(1.0f);
		_tiempoRecarga = 0.0f;
		_flashDano = 0.0f;
		if (_cohetesRpg < 4) _cohetesRpg = 4;
		if (_cargasC4Restantes < 4) _cargasC4Restantes = 4;
		if (_panelMuerte != null) _panelMuerte.Visible = false;
		_fovObjetivo = FovNormal;
		if (_camara != null) _camara.Fov = FovNormal;
		_tactil?.QueueRedraw();

		// Reaparecer justo afuera del Hospital / Enfermería más cercana con manos desnudas!
		var hosp = _mundo?.Tactico?.ObtenerEnfermeriaMasCercana(GlobalPosition);
		if (hosp != null)
		{
			Vector3 posAlta = hosp.Posicion + new Vector3(2.8f, 0.0f, 2.2f);
			AplicarPosicionPieSpawn(posAlta, 0.0f, hosp.NombreCorto);
			string avisoDeuda = Sector5SaveManager.TieneDeudaHospital
				? $" · 🏥 Deuda: -${Sector5SaveManager.DeudaHospitalUsd:N0} ({Sector5SaveManager.FormatearTiempoRestanteDeuda()})"
				: "";
			_combate?.MostrarAlerta($"🏥 ALTA EN {hosp.NombreCorto.ToUpperInvariant()} — Manos desnudas{avisoDeuda}", 4.2f);
		}
		else
		{
			SpawnAleatorioTotal();
		}
		_combate?.ReiniciarOleadaActualTrasMuerte(mostrarAlerta: false);
	}

	private void AplicarPosicionPieSpawn(Vector3 pos, float yawRad, string etiqueta)
	{
		_ultimoWaypoint = etiqueta;
		_modoDron = false;
		if (_mundo != null) pos = _mundo.AjustarPuntoASuperficieExacta(pos, 2.5f, 6.0f, 0.02f);
		GlobalPosition = pos;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_airTime = 0.0f;
		_estaSaltando = false;
		_avatarRig?.EstablecerCaidaLibre(false);
		Visible = true;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_pitchCamaraRad = 0.0f;
			_camara.Rotation = Vector3.Zero;
			_camaraPosActualLocal = _terceraPersona
				? new Vector3(0.48f, 1.54f, 2.35f)
				: (_avatarRig != null && _avatarRig.Cargado ? _avatarRig.ObtenerPosicionCamaraFpsLocal() : new Vector3(0.02f, 1.54f, -0.10f));
			_camara.Position = _camaraPosActualLocal;
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		AplicarModoPerspectiva();
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	/// <summary>
	/// Spawn / Respawn 100% aleatorio en cualquier parte del juego:
	/// interior de cualquier casa o edificio (cualquier piso o último piso), cualquier azotea,
	/// calle/parque aleatorio, dentro de cualquier auto (incluso tráfico NPC), dentro del Autobús SECTOR ZERO,
	/// dentro de un Tanque T-72, o montado en la Moto Urbana en un punto aleatorio del mapa.
	/// </summary>
	private void SpawnAleatorioTotal(bool mostrarCartelInicial = false)
	{
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
		if (EnPickupTorreta) SalirDePickupTorreta(GlobalPosition);
		if (EnMiniTanque) SalirDeMiniTanque();
		if (EnTolvaPickup) DesmontarDeTolvaPickup(GlobalPosition);
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnAsiento) LevantarseDeAsiento();
		if (EscondidoEnTanqueAgua) SalirDeTanqueAgua();
		CancelarGrapple();

		if (_mundo == null)
		{
			if (_waypoints.Count > 0) IrAWaypoint(0);
			return;
		}

		int seed = Guid.NewGuid().GetHashCode() ^ (int)(Time.GetTicksUsec() & 0x7FFFFFFF) ^ (int)GD.Randi();
		var rng = new Random(seed);

		// Pesos equilibrados entre las 7 categorías para variedad máxima en cada partida y reaparición
		double r = rng.NextDouble();
		int catPrincipal = r switch
		{
			< 0.20 => 0, // Interior de casa/edificio (cualquier piso o último piso)
			< 0.35 => 1, // Azotea de cualquier inmueble
			< 0.50 => 2, // Parado en calle / parque aleatorio
			< 0.65 => 3, // Dentro de cualquier carro (incluso tráfico NPC)
			< 0.76 => 4, // Dentro del Autobús SECTOR ZERO
			< 0.88 => 5, // Dentro de un Tanque T-72
			_ => 6       // Montado en la Moto Urbana en lugar aleatorio
		};

		// Construir orden de intento: primero la categoría sorteada, luego el resto barajado como respaldo garantizado
		var orden = new List<int> { 0, 1, 2, 3, 4, 5, 6 };
		orden.Remove(catPrincipal);
		for (int i = orden.Count - 1; i > 0; i--)
		{
			int j = rng.Next(i + 1);
			(orden[i], orden[j]) = (orden[j], orden[i]);
		}
		orden.Insert(0, catPrincipal);

		var space = GetWorld3D()?.DirectSpaceState;

		foreach (int cat in orden)
		{
			switch (cat)
			{
				case 0: // Interior de cualquier casa o edificio (cualquier piso, incluido el último piso)
				{
					if (_mundo.Interiores == null) break;
					var edificios = _mundo.ObtenerTodosEdificiosValidos(34.0f);
					if (edificios == null || edificios.Count == 0) break;

					// 55% dar protagonismo a edificios de 2+ pisos (pisos intermedios / último piso), 45% cualquier casa o edificio
					var multiPiso = edificios.FindAll(e => e.Pisos >= 2);
					var pool = (multiPiso.Count > 0 && rng.NextDouble() < 0.55) ? multiPiso : edificios;

					for (int intento = 0; intento < 14; intento++)
					{
						var ed = pool[rng.Next(pool.Count)];
						var planEd = _mundo.Interiores.ObtenerPlanAccesos(ed.Id);
						if (planEd == null || !planEd.TieneAccesoCalle) continue;
						if (!_mundo.Interiores.HidratarInmediato(ed.Id)) continue;
						var inter = _mundo.Interiores.ObtenerInteriorActivo(ed.Id);
						if (inter == null) continue;

						int piso = ed.Pisos <= 1
							? 0
							: (rng.NextDouble() < 0.42 ? (ed.Pisos - 1) : rng.Next(ed.Pisos));
						Vector3 posInt = inter.ObtenerPuntoSpawnSeguroEnPiso(piso, rng);
						float yaw = (float)(rng.NextDouble() * Math.PI * 2.0);

						string nomEd = string.IsNullOrWhiteSpace(ed.Nombre) ? $"Edificio #{ed.Id}" : ed.Nombre;
						string descPiso = piso == 0
							? "Planta Baja"
							: (piso == ed.Pisos - 1 ? $"Último Piso ({piso + 1}/{ed.Pisos})" : $"Piso {piso + 1}/{ed.Pisos}");

						AplicarPosicionPieSpawn(posInt, yaw, $"{nomEd} · {descPiso}");
						_combate?.MostrarAlerta($"🎲 SPAWN: Interior {nomEd} — {descPiso}", 3.6f);
						TelemetriaLive.Info("SPAWN_RANDOM", $"[INTERIOR] {nomEd} (Ed#{ed.Id}) {descPiso} en ({posInt.X:F1},{posInt.Y:F1},{posInt.Z:F1})");
						if (mostrarCartelInicial) MostrarCartelSpawnInicial($"INTERIOR · {nomEd.ToUpperInvariant()}", descPiso, posInt);
						return;
					}
					break;
				}
				case 1: // Azotea de cualquier inmueble
				{
					var edificios = _mundo.ObtenerTodosEdificiosValidos(36.0f);
					if (edificios == null || edificios.Count == 0) break;
					var planos = edificios.FindAll(e => e.RoofStyle == 0);
					var pool = planos.Count > 0 ? planos : edificios;
					var ed = pool[rng.Next(pool.Count)];

					float rx = ed.CentroXZ.X;
					float rz = ed.CentroXZ.Y;
					float radio = Mathf.Clamp(Mathf.Sqrt(ed.Area) * 0.22f, 0.0f, 3.2f);
					if (radio > 0.4f && ed.Footprint != null)
					{
						float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
						Vector2 cand = new Vector2(rx + Mathf.Cos(ang) * radio, rz + Mathf.Sin(ang) * radio);
						if (EdificioInterior.PuntoEnPoligono(cand, ed.Footprint))
						{
							rx = cand.X;
							rz = cand.Y;
						}
					}

					float yAzotea = ed.TopY + 0.02f;
					if (space != null)
					{
						var q = PhysicsRayQueryParameters3D.Create(new Vector3(rx, ed.TopY + 8.5f, rz), new Vector3(rx, ed.TopY - 2.0f, rz));
						q.CollisionMask = 1;
						var hit = space.IntersectRay(q);
						if (hit.Count > 0)
						{
							float hy = hit["position"].AsVector3().Y;
							if (hy >= ed.TopY - 0.5f && hy <= ed.TopY + 5.5f) yAzotea = hy + 0.02f;
						}
					}

					Vector3 posAz = new Vector3(rx, yAzotea, rz);
					float yaw = (float)(rng.NextDouble() * Math.PI * 2.0);
					string nomEd = string.IsNullOrWhiteSpace(ed.Nombre) ? $"Edificio #{ed.Id}" : ed.Nombre;
					AplicarPosicionPieSpawn(posAz, yaw, $"Azotea · {nomEd}");
					_combate?.MostrarAlerta($"🎲 SPAWN: Azotea de {nomEd} ({ed.Pisos} pisos)", 3.6f);
					TelemetriaLive.Info("SPAWN_RANDOM", $"[AZOTEA] {nomEd} (Ed#{ed.Id}, {ed.Pisos}p) en ({posAz.X:F1},{posAz.Y:F1},{posAz.Z:F1})");
					if (mostrarCartelInicial) MostrarCartelSpawnInicial($"AZOTEA · {nomEd.ToUpperInvariant()}", $"Edificio de {ed.Pisos} {(ed.Pisos == 1 ? "piso" : "pisos")} ({ed.Alto:F0} m)", posAz);
					return;
				}
				case 2: // Parado en cualquier calle, esquina o parque del mapa
				{
					var pts = _mundo.ObtenerPuntosSpawnCalles();
					if (pts == null || pts.Count == 0) break;
					// Incluir también áreas abiertas del Parque FETRARAGUA
					float syFet = _mundo.ObtenerAlturaSuelo(-74.0f, 152.0f);
					pts.Add(new Vector3(-74.0f, syFet + 0.02f, 152.0f));
					pts.Add(new Vector3(-92.0f, _mundo.ObtenerAlturaSuelo(-92.0f, 168.0f) + 0.02f, 168.0f));

					Vector3 posCalle = pts[rng.Next(pts.Count)];
					if (space != null)
					{
						var q = PhysicsRayQueryParameters3D.Create(new Vector3(posCalle.X, posCalle.Y + 6.0f, posCalle.Z), new Vector3(posCalle.X, posCalle.Y - 4.0f, posCalle.Z));
						q.CollisionMask = 1;
						var hit = space.IntersectRay(q);
						if (hit.Count > 0) posCalle.Y = hit["position"].AsVector3().Y + 0.02f;
					}
					float yaw = (float)(rng.NextDouble() * Math.PI * 2.0);
					AplicarPosicionPieSpawn(posCalle, yaw, "Calle Aleatoria · La Coromoto");
					_combate?.MostrarAlerta("🎲 SPAWN: En plena calle de La Coromoto", 3.4f);
					TelemetriaLive.Info("SPAWN_RANDOM", $"[CALLE] en ({posCalle.X:F1},{posCalle.Y:F1},{posCalle.Z:F1})");
					if (mostrarCartelInicial) MostrarCartelSpawnInicial("DESPLIEGUE A PIE · VÍA PÚBLICA", "En plena calle / área abierta del sector", posCalle);
					return;
				}
				case 3: // Dentro de cualquier auto (incluso tráfico NPC circulando)
				{
					bool eraNpc = false;
					var veh = _mundo.Vehiculos != null ? _mundo.Vehiculos.ObtenerOCrearVehiculoAleatorioParaSpawn(rng, out eraNpc) : null;
					if (veh != null && veh.MontarJugadorDirectoSpawn(this))
					{
						_ultimoWaypoint = $"Auto · {veh.Spec.Nombre}";
						_combate?.MostrarAlerta($"🎲 SPAWN: Dentro de {veh.Spec.Nombre}{(eraNpc ? " (tráfico NPC)" : "")} — [E] Bajar", 3.8f);
						TelemetriaLive.Info("SPAWN_RANDOM", $"[AUTO] {veh.Spec.Nombre} (npc={eraNpc}) en ({veh.GlobalPosition.X:F1},{veh.GlobalPosition.Y:F1},{veh.GlobalPosition.Z:F1})");
						if (mostrarCartelInicial) MostrarCartelSpawnInicial($"DENTRO DE {veh.Spec.Nombre.ToUpperInvariant()}", eraNpc ? "Vehículo en tráfico urbano · [E] Bajar" : "Vehículo estacionado · [E] Bajar", veh.GlobalPosition);
						return;
					}
					break;
				}
				case 4: // Dentro del Autobús SECTOR ZERO LA COROMOTO
				{
					var busSys = _mundo.Vehiculos?.Autobus;
					var bus = busSys?.Bus;
					if (bus != null && GodotObject.IsInstanceValid(bus) && !bus.Destruido && !bus.Ardiendo && !bus.OcupadoPorJugador)
					{
						busSys.NotificarSpawnJugadorABordo();
						if (bus.MontarJugadorDirectoSpawn(this))
						{
							_ultimoWaypoint = "Autobús SECTOR ZERO";
							_combate?.MostrarAlerta("🎲 SPAWN: Dentro del Autobús SECTOR ZERO LA COROMOTO — [E] Bajar", 3.8f);
							TelemetriaLive.Info("SPAWN_RANDOM", $"[AUTOBUS] SECTOR ZERO en ({bus.GlobalPosition.X:F1},{bus.GlobalPosition.Y:F1},{bus.GlobalPosition.Z:F1})");
							if (mostrarCartelInicial) MostrarCartelSpawnInicial("AUTOBÚS SECTOR ZERO · LA COROMOTO", "Al volante de la ruta urbana · [E] Bajar", bus.GlobalPosition);
							return;
						}
					}
					break;
				}
				case 5: // Dentro de un Tanque T-72 aliado (excluir siempre el MBT hostil para no romper la cámara!)
				{
					var tanques = _mundo.ObtenerTanques();
					if (tanques == null || tanques.Count == 0) break;
					var validos = new List<TanqueT72>();
					for (int i = 0; i < tanques.Count; i++)
					{
						var t = tanques[i];
						if (t != null && GodotObject.IsInstanceValid(t) && !t.EsHostil && !t.Destruido && !t.Ocupado) validos.Add(t);
					}
					if (validos.Count > 0)
					{
						var t = validos[rng.Next(validos.Count)];
						GlobalPosition = t.GlobalPosition + Vector3.Up * 2.2f;
						EntrarEnTanque(t);
						_ultimoWaypoint = "Tanque T-80BVM";
						_combate?.MostrarAlerta("🎲 SPAWN: Dentro del Tanque T-80BVM — [WASD] Conducir | [E] Salir", 3.8f);
						TelemetriaLive.Info("SPAWN_RANDOM", $"[TANQUE] T-80BVM en ({t.GlobalPosition.X:F1},{t.GlobalPosition.Y:F1},{t.GlobalPosition.Z:F1})");
						if (mostrarCartelInicial) MostrarCartelSpawnInicial("DENTRO DEL TANQUE T-80BVM", "Blindado operativo · [WASD] Conducir · [E] Salir", t.GlobalPosition);
						return;
					}
					break;
				}
				case 6: // Montado en la Moto Urbana en un lugar aleatorio del mapa
				{
					var motos = _mundo.ObtenerMotos();
					if (motos == null || motos.Count == 0) break;
					var validas = new List<MotoUrbana>();
					for (int i = 0; i < motos.Count; i++)
					{
						var m = motos[i];
						if (m != null && GodotObject.IsInstanceValid(m) && !m.Destruida && !m.Ocupada && !m.DemasiadoCalienteParaSubir) validas.Add(m);
					}
					if (validas.Count > 0)
					{
						var m = validas[rng.Next(validas.Count)];
						var pts = _mundo.ObtenerPuntosSpawnCalles();
						if (pts != null && pts.Count > 0)
						{
							Vector3 posMoto = pts[rng.Next(pts.Count)];
							if (space != null)
							{
								var q = PhysicsRayQueryParameters3D.Create(new Vector3(posMoto.X, posMoto.Y + 6.0f, posMoto.Z), new Vector3(posMoto.X, posMoto.Y - 4.0f, posMoto.Z));
								q.CollisionMask = 1;
								var hit = space.IntersectRay(q);
								if (hit.Count > 0) posMoto.Y = hit["position"].AsVector3().Y + 0.14f;
							}
							float yawMoto = (float)(rng.NextDouble() * Math.PI * 2.0);
							m.ReubicarParaSpawn(posMoto, yawMoto);
						}
						GlobalPosition = m.GlobalPosition + Vector3.Up * 1.45f;
						EntrarEnMoto(m);
						_ultimoWaypoint = "Moto Urbana · Lugar Aleatorio";
						_combate?.MostrarAlerta("🎲 SPAWN: Montado en la Moto Urbana (lugar aleatorio) — [E] Bajar", 3.8f);
						TelemetriaLive.Info("SPAWN_RANDOM", $"[MOTO] en ({m.GlobalPosition.X:F1},{m.GlobalPosition.Y:F1},{m.GlobalPosition.Z:F1})");
						if (mostrarCartelInicial) MostrarCartelSpawnInicial("MONTADO EN MOTO URBANA", "Despliegue motorizado · [E] Bajar", m.GlobalPosition);
						return;
					}
					break;
				}
			}
		}

		// Respaldo absoluto si todo fallase
		if (_waypoints.Count > 0)
		{
			IrAWaypoint(0);
			if (mostrarCartelInicial) MostrarCartelSpawnInicial("DESPLIEGUE INICIAL · CASA #70", "Calle Aragua & Calle Colón", GlobalPosition);
		}
	}

	private void MostrarCartelSpawnInicial(string tituloModo, string subtituloModo, Vector3 posMundo)
	{
		if (DisplayServer.GetName() == "headless") return;

		if (_capaCartelSpawn == null)
		{
			_capaCartelSpawn = new CanvasLayer { Name = "CapaCartelSpawnInicial", Layer = 95 };
			AddChild(_capaCartelSpawn);

			var raiz = new Control
			{
				AnchorLeft = 0.0f,
				AnchorTop = 0.0f,
				AnchorRight = 1.0f,
				AnchorBottom = 1.0f,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_capaCartelSpawn.AddChild(raiz);

			var centro = new CenterContainer
			{
				AnchorLeft = 0.0f,
				AnchorTop = 0.14f,
				AnchorRight = 1.0f,
				AnchorBottom = 0.56f,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			raiz.AddChild(centro);

			_panelCartelSpawn = new PanelContainer
			{
				CustomMinimumSize = new Vector2(_esMovil ? 520.0f : 650.0f, 0.0f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			var sb = new StyleBoxFlat
			{
				BgColor = new Color(0.04f, 0.07f, 0.12f, 0.90f),
				BorderColor = new Color(0.96f, 0.74f, 0.18f, 0.98f),
				BorderWidthTop = 4,
				BorderWidthBottom = 2,
				BorderWidthLeft = 2,
				BorderWidthRight = 2,
				CornerRadiusTopLeft = 10,
				CornerRadiusTopRight = 10,
				CornerRadiusBottomLeft = 10,
				CornerRadiusBottomRight = 10,
				ContentMarginLeft = 26,
				ContentMarginRight = 26,
				ContentMarginTop = 18,
				ContentMarginBottom = 18
			};
			_panelCartelSpawn.AddThemeStyleboxOverride("panel", sb);
			centro.AddChild(_panelCartelSpawn);

			var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			vbox.AddThemeConstantOverride("separation", 8);
			_panelCartelSpawn.AddChild(vbox);

			var lblHeader = new Label
			{
				Text = "ZONA DE DESPLIEGUE · MARACAY DESTRUCTIBLE",
				HorizontalAlignment = HorizontalAlignment.Center
			};
			lblHeader.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
			lblHeader.AddThemeColorOverride("font_color", new Color(0.96f, 0.76f, 0.22f));
			vbox.AddChild(lblHeader);
			_lblCartelSpawnHeader = lblHeader;

			_lblCartelSpawnTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_lblCartelSpawnTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 28 : 30);
			_lblCartelSpawnTitulo.AddThemeColorOverride("font_color", new Color(0.98f, 0.99f, 1.0f));
			vbox.AddChild(_lblCartelSpawnTitulo);

			_lblCartelSpawnUbicacion = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_lblCartelSpawnUbicacion.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 19);
			_lblCartelSpawnUbicacion.AddThemeColorOverride("font_color", new Color(0.48f, 0.92f, 1.0f));
			vbox.AddChild(_lblCartelSpawnUbicacion);

			_lblCartelSpawnDetalle = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_lblCartelSpawnDetalle.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
			_lblCartelSpawnDetalle.AddThemeColorOverride("font_color", new Color(0.78f, 0.84f, 0.90f));
			vbox.AddChild(_lblCartelSpawnDetalle);

			_lblCartelSpawnPrompt = new Label
			{
				Text = _esMovil
					? "[ TOCA LA PANTALLA PARA CONTINUAR ]"
					: "[ PULSA CUALQUIER TECLA O CLIC PARA CONTINUAR ]",
				HorizontalAlignment = HorizontalAlignment.Center
			};
			_lblCartelSpawnPrompt.AddThemeFontSizeOverride("font_size", _esMovil ? 17 : 15);
			_lblCartelSpawnPrompt.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.36f));
			vbox.AddChild(_lblCartelSpawnPrompt);
		}

		string calle = _mundo?.ObtenerCalleCercana(posMundo, 55.0f);
		string sector = DeterminarSectorSpawn(posMundo);
		string ubicTxt = !string.IsNullOrWhiteSpace(calle) ? $"{calle} · {sector}" : sector;
		var (lat, lon) = _mundo != null ? _mundo.LocalXZAGps(posMundo.X, posMundo.Z) : (10.2596, -67.6187);

		_lblCartelSpawnTitulo.Text = tituloModo;
		_lblCartelSpawnUbicacion.Text = $"📍 {ubicTxt}";
		_lblCartelSpawnDetalle.Text = $"{subtituloModo}  |  {lat:F5}°N, {Math.Abs(lon):F5}°W";
		if (!_esMovil && _panelCartelSpawn != null)
		{
			float esc = GestorGraficosMaracay.FactorEscalaUiPc;
			_panelCartelSpawn.CustomMinimumSize = new Vector2(Mathf.Round(650.0f * esc), 0.0f);
			if (_panelCartelSpawn.GetThemeStylebox("panel") is StyleBoxFlat sbSp)
			{
				sbSp.ContentMarginLeft = Mathf.Round(26.0f * esc);
				sbSp.ContentMarginRight = Mathf.Round(26.0f * esc);
				sbSp.ContentMarginTop = Mathf.Round(18.0f * esc);
				sbSp.ContentMarginBottom = Mathf.Round(18.0f * esc);
			}
			_lblCartelSpawnHeader?.AddThemeFontSizeOverride("font_size", Mathf.Max(8, Mathf.RoundToInt(14.0f * esc)));
			_lblCartelSpawnTitulo?.AddThemeFontSizeOverride("font_size", Mathf.Max(14, Mathf.RoundToInt(30.0f * esc)));
			_lblCartelSpawnUbicacion?.AddThemeFontSizeOverride("font_size", Mathf.Max(10, Mathf.RoundToInt(19.0f * esc)));
			_lblCartelSpawnDetalle?.AddThemeFontSizeOverride("font_size", Mathf.Max(8, Mathf.RoundToInt(14.0f * esc)));
			_lblCartelSpawnPrompt?.AddThemeFontSizeOverride("font_size", Mathf.Max(8, Mathf.RoundToInt(15.0f * esc)));
		}
		_capaCartelSpawn.Visible = true;
		_cartelSpawnActivo = true;
		_cartelSpawnTiempo = 0.0f;
	}

	private static string DeterminarSectorSpawn(Vector3 pos)
	{
		if (pos.X >= 275.0f && pos.Z >= 145.0f) return "Sector El Tiuna";
		if (pos.X >= 175.0f && pos.Z >= -315.0f) return "Parque Santos Michelena";
		return "Urb. La Coromoto";
	}

	public override void _Input(InputEvent @event)
	{
		if (!_cartelSpawnActivo) return;
		if (_cartelSpawnTiempo < 0.35f) return;

		bool esDescarte =
			(@event is InputEventKey ek && ek.Pressed && !ek.Echo) ||
			(@event is InputEventMouseButton emb && emb.Pressed) ||
			(@event is InputEventScreenTouch est && est.Pressed);

		if (esDescarte)
		{
			_cartelSpawnActivo = false;
			if (_capaCartelSpawn != null) _capaCartelSpawn.Visible = false;
			GetViewport()?.SetInputAsHandled();
		}
	}

	private void IrAWaypoint(int indice)
	{
		if (indice < 0 || indice >= _waypoints.Count) return;
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
		if (EnPickupTorreta) SalirDePickupTorreta(GlobalPosition);
		if (EnMiniTanque) SalirDeMiniTanque();
		if (EnTolvaPickup) DesmontarDeTolvaPickup(GlobalPosition);
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnAsiento) LevantarseDeAsiento();
		if (EscondidoEnTanqueAgua) SalirDeTanqueAgua();

		var wp = _waypoints[indice];
		_ultimoWaypoint = wp.Nombre;
		_modoDron = wp.ModoDron;

		Vector3 wpPos = (!wp.ModoDron && _mundo != null)
			? _mundo.AjustarPuntoASuperficieExacta(wp.Posicion, 2.5f, 6.0f, 0.02f)
			: wp.Posicion;
		GlobalPosition = wpPos;
		Velocity = Vector3.Zero;
		_airTime = 0.0f;
		_velCaidaMaxPie = 0.0f;
		_estaSaltando = false;
		_avatarRig?.EstablecerCaidaLibre(false);

		Vector3 dir = wp.MirarA - wp.Posicion;
		Vector3 dirPlano = new Vector3(dir.X, 0.0f, dir.Z);
		float yaw = dirPlano.LengthSquared() > 0.001f ? Mathf.Atan2(-dirPlano.X, -dirPlano.Z) : 0.0f;
		Rotation = new Vector3(0.0f, yaw, 0.0f);

		if (_camara != null)
		{
			_pitchCamaraRad = wp.ModoDron ? Mathf.DegToRad(-42.0f) : 0.0f;
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_camaraPosActualLocal = wp.ModoDron
				? new Vector3(0.0f, 1.65f, 0.0f)
				: (_terceraPersona ? new Vector3(0.48f, 1.54f, 2.35f) : (_avatarRig != null && _avatarRig.Cargado ? _avatarRig.ObtenerPosicionCamaraFpsLocal() : new Vector3(0.02f, 1.54f, -0.10f)));
			_camara.Position = _camaraPosActualLocal;
		}
		AplicarModoPerspectiva();
	}

	private static void RegistrarControles()
	{
		// Movimiento EXCLUSIVAMENTE en WASD (las flechas son para rotar la cámara)
		ReemplazarAccion("mover_adelante", Key.W);
		ReemplazarAccion("mover_atras", Key.S);
		ReemplazarAccion("mover_izquierda", Key.A);
		ReemplazarAccion("mover_derecha", Key.D);

		// Flechas dedicadas a mover/rotar la cámara (respaldo total si falla el ratón)
		ReemplazarAccion("cam_arriba", Key.Up);
		ReemplazarAccion("cam_abajo", Key.Down);
		ReemplazarAccion("cam_izquierda", Key.Left);
		ReemplazarAccion("cam_derecha", Key.Right);

		AsegurarAccion("saltar", Key.Space);
		ReemplazarAccion("correr", Key.Q); // Correr (Sprint) en Q; Shift dedicado a Voz Push-to-Talk
		AsegurarAccion("alternar_trote", Key.C);
		if (InputMap.HasAction("trotar_hold")) InputMap.EraseAction("trotar_hold");
		ReemplazarAccion("prone", Key.Alt); // Alt dedicado exclusivamente a Prone (cuerpo a tierra)
		ReemplazarAccion("hablar_voz", Key.Shift);
		ReemplazarAccion("canal_voz", Key.F7);
		ReemplazarAccion("dron_subir", Key.Key8, Key.Kp8);
		ReemplazarAccion("dron_bajar", Key.Key2, Key.Kp2);
		ReemplazarAccion("alternar_dron", Key.F); // Dron únicamente en F
		AsegurarAccion("recargar", Key.R);
		ReemplazarAccion("alternar_sombras", Key.J);
		ReemplazarAccion("alternar_fight", Key.K);
		ReemplazarAccion("alternar_marcadores", Key.L);
		AsegurarAccion("alternar_hud", Key.H);
		ReemplazarAccion("kf_patada", Key.H);
		ReemplazarAccion("kf_esquive", Key.Ctrl);
		ReemplazarAccion("kf_taunt", Key.U);
		ReemplazarAccion("kf_katana", Key.Comma); // Katana movida a ',' para combinarla libremente con Parkour [1-6]!
		ReemplazarAccion("kf_grab", Key.Period);  // Agarre / llave en Modo Fight (tecla '.' exclusiva, cero solapamientos)
		AsegurarAccion("interactuar_vehiculo", Key.E);
		ReemplazarAccion("bocina_vehiculo", Key.Z);
		ReemplazarAccion("camara_vehiculo", Key.V);
		ReemplazarAccion("freno_pie_vehiculo", Key.Ctrl);
		AsegurarAccion("alternar_linterna", Key.Z);
		AsegurarAccion("menu_sala", Key.P);
		AsegurarAccion("llamar_tanque", Key.T);
		AsegurarAccion("llamar_moto", Key.Y);
		AsegurarAccion("alternar_clima", Key.N);
		AsegurarAccion("alternar_escotilla", Key.O);
		AsegurarAccion("alternar_barreminas", Key.U);
		AsegurarAccion("pulso_sonar", Key.X);
		AsegurarAccion("vision_nocturna", Key.I);

		// Armas en teclado únicamente con G / [ y Menú Holográfico F6 (sin teclas numéricas 1..0)
		ReemplazarAccion("siguiente_arma", Key.G);
		ReemplazarAccion("anterior_arma", Key.Bracketleft);
		ReemplazarAccion("alternar_mapa", Key.M);
		ReemplazarAccion("alternar_mochila", Key.Tab);
		ReemplazarAccion("menu_armas", Key.F6);

		// Waypoints rápidos (F1..F3) y Radio Trance en Vivo (F4 siguiente canal, F5 apagar)
		AsegurarAccion("wp_1", Key.F1);
		AsegurarAccion("wp_2", Key.F2);
		AsegurarAccion("wp_3", Key.F3);
		ReemplazarAccion("radio_siguiente", Key.F4);
		ReemplazarAccion("radio_apagar", Key.F5);

		// Zoom óptico universal: (+) acerca, (-) aleja (1 sola tecla por función)
		ReemplazarAccion("zoom_acercar", Key.Plus);
		ReemplazarAccion("zoom_alejar", Key.Minus);

		// Binoculares astronómicos (F8) y simulador de paso ISS sobre Maracay (F9) — teclas exclusivas sin solapamiento
		ReemplazarAccion("alternar_binoculares", Key.F8);
		ReemplazarAccion("simular_paso_iss", Key.F9);

		// Parkour en teclas superiores 1..6 (1 sola tecla por función, sin conflicto con Katana en ',')
		ReemplazarAccion("parkour_1", Key.Key1);
		ReemplazarAccion("parkour_2", Key.Key2);
		ReemplazarAccion("parkour_3", Key.Key3);
		ReemplazarAccion("parkour_4", Key.Key4);
		ReemplazarAccion("parkour_5", Key.Key5);
		ReemplazarAccion("parkour_6", Key.Key6);
	}

	private static void ReemplazarAccion(string nombre, params Key[] teclas)
	{
		if (!InputMap.HasAction(nombre)) InputMap.AddAction(nombre);
		else InputMap.ActionEraseEvents(nombre);
		foreach (var tecla in teclas)
		{
			InputMap.ActionAddEvent(nombre, new InputEventKey { Keycode = tecla });
		}
	}

	private static void AsegurarAccion(string nombre, params Key[] teclas)
	{
		if (!InputMap.HasAction(nombre)) InputMap.AddAction(nombre);
		foreach (var tecla in teclas)
		{
			var ev = new InputEventKey { Keycode = tecla };
			if (!InputMap.ActionHasEvent(nombre, ev)) InputMap.ActionAddEvent(nombre, ev);
		}
	}

	private float ObtenerFovMinActual()
	{
		if (PuedeUsarMiraOjoDePez(out var cfg)) return cfg.FovMin;
		// En Revólver limitar al ADS clásico; las demás armas permiten zoom progresivo completo hasta FovMinZoom!
		if (_armaActual == ArmaTipo.Revolver && PuedeUsarMiraMecanica(out var cfgRev)) return cfgRev.FovMinAds;
		return FovMinZoom;
	}

	private void AjustarZoomUniversal(float deltaFov)
	{
		if (BinocularesActivos)
		{
			_binocularesUi?.AjustarZoom(deltaFov * 0.22f);
			return;
		}
		if (EnTanque)
		{
			_tanqueActual.AjustarZoom(deltaFov);
			return;
		}
		if (EnPickupTorreta)
		{
			_pickupTorretaActual.AjustarZoomFov(deltaFov);
			return;
		}
		if (EnMiniTanque)
		{
			_miniTanqueActual.AjustarZoomFov(deltaFov);
			return;
		}
		if (EnMoto)
		{
			_motoActual.AjustarZoom(deltaFov);
			return;
		}
		if (EnVehiculoUrbano)
		{
			_vehiculoActual.AjustarZoom(deltaFov);
			return;
		}
		if (deltaFov < -0.01f) IntentarAutoEquiparSniperAereoFranco();
		_fovObjetivo = Mathf.Clamp(_fovObjetivo + deltaFov, ObtenerFovMinActual(), FovNormal);
	}

	private static bool EsArmaContinua(ArmaTipo arma) => arma is
		ArmaTipo.M16A2 or ArmaTipo.DualSmgs or ArmaTipo.Minigun or
		ArmaTipo.Flamethrower or ArmaTipo.Chainsaw or ArmaTipo.TwinDshk or
		ArmaTipo.Cuchillo or ArmaTipo.Palanca;

	private void MontarModeloFps(int idx, string rutaGlb, string nombre, Vector3 pos, float escala)
	{
		var ps = AvatarCatalog.ObtenerEscenaArma(rutaGlb);
		if (ps == null) return;
		var nodo = ps.Instantiate<Node3D>();
		nodo.Name = nombre;
		nodo.Position = pos;
		nodo.Scale = Vector3.One * escala;
		_pivoteArma.AddChild(nodo);
		_modelosArmasFps[idx] = nodo;
	}

	private void CrearModeloArmas()
	{
		_pivoteArma = new Node3D { Name = "PivoteArma", Position = new Vector3(0.28f, -0.24f, -0.45f) };
		_camara.AddChild(_pivoteArma);

		_pivoteCarga = new Node3D { Name = "PivoteCarga", Position = new Vector3(0.28f, -0.22f, -0.68f) };
		_camara.AddChild(_pivoteCarga);

		var box = new BoxMesh { Size = Vector3.One };
		var matMetal = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.21f), Roughness = 0.45f, Metallic = 0.55f };
		var matMadera = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.27f, 0.14f), Roughness = 0.78f };
		var matRpgTubo = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.30f, 0.20f), Roughness = 0.65f };
		var matC4 = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.23f), Roughness = 0.72f };
		var matLed = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.15f, 0.10f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

		// 0: M16A2 (micro-corrección yaw -0.027° para alinear exacto el guión delantero con el centro del anillo trasero)
		MontarModeloFps(0, AvatarCatalog.RutaRifleM16, "FusilM16A2", new Vector3(0.0f, -0.02f, 0.06f), 0.88f);
		if (_modelosArmasFps[0] != null && _modelosArmasFps[0].Name == "FusilM16A2")
		{
			_modelosArmasFps[0].RotationDegrees = new Vector3(0.0f, -0.027f, 0.0f);
		}
		if (_modelosArmasFps[0] == null)
		{
			var fb = new Node3D { Name = "FusilFallback" };
			fb.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.065f, 0.085f, 0.44f), MaterialOverride = matMetal });
			fb.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.032f, 0.032f, 0.34f), Position = new Vector3(0, 0.015f, -0.34f), MaterialOverride = matMetal });
			_pivoteArma.AddChild(fb);
			_modelosArmasFps[0] = fb;
		}

		// 1: Dual Desert Eagle
		var dualDe = new Node3D { Name = "DualDesertEagleFps" };
		var psDe = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaDesertEagle);
		if (psDe != null)
		{
			var der = psDe.Instantiate<Node3D>(); der.Position = new Vector3(0.0f, -0.02f, 0.02f); dualDe.AddChild(der);
			var izq = psDe.Instantiate<Node3D>(); izq.Position = new Vector3(-0.56f, -0.02f, 0.02f); dualDe.AddChild(izq);
			_modeloDeDerFps = der;
			_modeloDeIzqFps = izq;
		}
		_pivoteArma.AddChild(dualDe);
		_modelosArmasFps[1] = dualDe;

		// 2: Dual SMGs
		var dualSmg = new Node3D { Name = "DualSmgsFps" };
		var psSmg = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaSmg);
		if (psSmg != null)
		{
			var der = psSmg.Instantiate<Node3D>(); der.Position = new Vector3(0.0f, -0.02f, 0.02f); dualSmg.AddChild(der);
			var izq = psSmg.Instantiate<Node3D>(); izq.Position = new Vector3(-0.56f, -0.02f, 0.02f); dualSmg.AddChild(izq);
			_modeloSmgDerFps = der;
			_modeloSmgIzqFps = izq;
		}
		_pivoteArma.AddChild(dualSmg);
		_modelosArmasFps[2] = dualSmg;

		// 3..8: Armas pesadas / especiales limpias de o_s_s_vr
		MontarModeloFps(3, AvatarCatalog.RutaSniper50Cal, "Sniper50CalFps", new Vector3(0.0f, -0.03f, 0.06f), 0.88f);
		if (_modelosArmasFps[3] != null)
		{
			AvatarRigController.AlargarCanonSniper50(_modelosArmasFps[3]);
		}
		MontarModeloFps(4, AvatarCatalog.RutaMinigun, "MinigunFps", new Vector3(0.02f, -0.06f, 0.04f), 0.85f);
		if (_modelosArmasFps[4] != null)
		{
			_fpsMinigunBarrels = _modelosArmasFps[4].FindChild("barrels_minigun_0", true, false) as Node3D;
		}
		MontarModeloFps(5, AvatarCatalog.RutaFlamethrower, "FlamethrowerFps", new Vector3(0.0f, -0.04f, 0.04f), 0.86f);
		MontarModeloFps(6, AvatarCatalog.RutaChainsaw, "ChainsawFps", new Vector3(0.05f, 0.04f, -0.03f), 1.45f);
		MontarModeloFps(7, AvatarCatalog.RutaTwinDshk, "TwinDshkFps", new Vector3(0.02f, -0.04f, 0.06f), 0.85f);
		MontarModeloFps(8, AvatarCatalog.RutaGrappleGun, "GrappleGunFps", new Vector3(0.0f, -0.02f, 0.02f), 0.95f);

		// 9: RPG-7
		var modRpg = new Node3D { Name = "RPG" };
		modRpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.095f, 0.095f, 0.92f), Position = new Vector3(0.03f, 0.04f, -0.05f), MaterialOverride = matRpgTubo });
		modRpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.145f, 0.145f, 0.24f), Position = new Vector3(0.03f, 0.04f, -0.58f), MaterialOverride = matMetal });
		modRpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.055f, 0.13f, 0.06f), Position = new Vector3(0.03f, -0.06f, -0.15f), MaterialOverride = matMadera });
		_pivoteArma.AddChild(modRpg);
		_modelosArmasFps[9] = modRpg;

		// 10: ATGM Javelin
		var modAtgm = new Node3D { Name = "ATGM_Javelin" };
		modAtgm.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.14f, 0.14f, 0.95f), Position = new Vector3(0.04f, 0.03f, -0.08f), MaterialOverride = matRpgTubo });
		modAtgm.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.18f, 0.18f, 0.22f), Position = new Vector3(0.04f, 0.03f, -0.58f), MaterialOverride = matMetal });
		_pivoteArma.AddChild(modAtgm);
		_modelosArmasFps[10] = modAtgm;

		// 11: C4
		var modC4 = new Node3D { Name = "C4" };
		modC4.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.18f, 0.12f, 0.08f), Position = new Vector3(-0.02f, -0.02f, -0.05f), RotationDegrees = new Vector3(-18, -14, 6), MaterialOverride = matC4 });
		modC4.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.035f, 0.035f, 0.035f), Position = new Vector3(0.02f, 0.01f, -0.01f), MaterialOverride = matLed });
		_pivoteArma.AddChild(modC4);
		_modelosArmasFps[11] = modC4;

		// 12: Granada M67
		var modGranada = new Node3D { Name = "Granada" };
		modGranada.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.065f, Height = 0.15f, RadialSegments = 8, Rings = 6 }, Position = new Vector3(-0.02f, -0.02f, -0.04f), MaterialOverride = matRpgTubo });
		modGranada.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.03f, 0.05f, 0.03f), Position = new Vector3(-0.02f, 0.065f, -0.04f), MaterialOverride = matMetal });
		modGranada.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.025f, 0.025f, 0.025f), Position = new Vector3(0.01f, 0.075f, -0.04f), MaterialOverride = matLed });
		_pivoteArma.AddChild(modGranada);
		_modelosArmasFps[12] = modGranada;

		// 13: Granada RKG-3 AT
		var modGranadaAt = new Node3D { Name = "GranadaRKG3" };
		modGranadaAt.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.075f, 0.20f, 0.075f), Position = new Vector3(-0.02f, -0.01f, -0.04f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.38f, 0.18f), Roughness = 0.6f } });
		modGranadaAt.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.095f, 0.06f, 0.095f), Position = new Vector3(-0.02f, 0.10f, -0.04f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.94f, 0.96f), Roughness = 0.85f } });
		_pivoteArma.AddChild(modGranadaAt);
		_modelosArmasFps[13] = modGranadaAt;

		// 14: Designador Satélite
		var modSat = new Node3D { Name = "DesignadorSatelite" };
		var matPantallaSat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.85f, 1.0f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		modSat.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.24f, 0.15f, 0.03f), Position = new Vector3(-0.02f, -0.02f, -0.05f), RotationDegrees = new Vector3(-24, -12, 0), MaterialOverride = matMetal });
		modSat.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.20f, 0.11f, 0.01f), Position = new Vector3(-0.02f, -0.02f, -0.033f), RotationDegrees = new Vector3(-24, -12, 0), MaterialOverride = matPantallaSat });
		modSat.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.015f, 0.14f, 0.015f), Position = new Vector3(0.08f, 0.08f, -0.06f), MaterialOverride = matMetal });
		_pivoteArma.AddChild(modSat);
		_modelosArmasFps[14] = modSat;

		// 15: Granada de Humo Táctico M18
		var modHumo = new Node3D { Name = "GranadaHumoM18" };
		modHumo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.048f, BottomRadius = 0.048f, Height = 0.17f, RadialSegments = 8 }, Position = new Vector3(-0.02f, -0.01f, -0.04f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.34f, 0.28f), Roughness = 0.55f } });
		modHumo.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.050f, BottomRadius = 0.050f, Height = 0.036f, RadialSegments = 8 }, Position = new Vector3(-0.02f, 0.025f, -0.04f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.92f, 0.88f), Roughness = 0.45f } });
		_pivoteArma.AddChild(modHumo);
		_modelosArmasFps[15] = modHumo;

		// 16: Revólver Magnum .44
		MontarModeloFps(16, AvatarCatalog.RutaRevolver, "RevolverFps", new Vector3(-0.02f, -0.02f, 0.02f), 1.0f);

		// 17: Cuchillo Táctico de Combate
		MontarModeloFps(17, AvatarCatalog.RutaCuchillo, "CuchilloFps", new Vector3(-0.04f, -0.06f, 0.04f), 1.0f);
		if (_modelosArmasFps[17] != null) _modelosArmasFps[17].RotationDegrees = new Vector3(-20.0f, 12.0f, 10.0f);

		// 18: Palanca Industrial Crowbar
		MontarModeloFps(18, AvatarCatalog.RutaPalanca, "PalancaFps", new Vector3(-0.04f, -0.10f, 0.04f), 1.0f);
		if (_modelosArmasFps[18] != null) _modelosArmasFps[18].RotationDegrees = new Vector3(-24.0f, 8.0f, 12.0f);

		_flashBoca = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 6, Rings = 4 },
			Position = new Vector3(0, 0.04f, -0.48f),
			Visible = false,
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.82f, 0.25f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }
		};
		_pivoteArma.AddChild(_flashBoca);
		DesactivarSombrasArmaRecursivo(_pivoteArma);
	}

	private static void DesactivarSombrasArmaRecursivo(Node nodo)
	{
		if (nodo is GeometryInstance3D gi) gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (Node h in nodo.GetChildren()) DesactivarSombrasArmaRecursivo(h);
	}

	private void AplicarEstadoModoCasual()
	{
		bool casual = EnModoCasual;
		if (casual)
		{
			CancelarGrapple();
			_tactil?.DesactivarAutoFire();
			if (_visorCambioArmaPc != null)
			{
				_timerVisorArmaPc = 0.0f;
				_visorCambioArmaPc.Visible = false;
			}
			if (_fovObjetivo < FovNormal - 1.0f) _fovObjetivo = FovNormal;
		}
		_avatarRig?.EstablecerModoCasual(casual || CargandoObjeto);
		if (_pivoteArma != null)
		{
			bool tieneRig = _avatarRig != null && _avatarRig.Cargado;
			_pivoteArma.Visible = !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && !BinocularesActivos && (_modoDron || !tieneRig);
		}
		_tactil?.QueueRedraw();
	}

	public void EntrarModoCasualMovil()
	{
		if (EstaMuerto || EnVehiculo || _modoDron) return;
		if (_modoFightActivo || _kfKatanaActiva)
		{
			CancelarAgarreKungFu();
			_modoFightActivo = false;
			_kfKatanaActiva = false;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(false);
		}
		_sinArmaCasual = true;
		_tactil?.DesactivarAutoFire();
		AplicarEstadoModoCasual();
		_combate?.MostrarAlerta("MODO CASUAL — Sin arma (caminar / trote / correr / prone)", 2.3f);
	}

	public void NotificarCambioMarchaMovil(int modo)
	{
		int m = Mathf.PosMod(modo, 4);
		if (m == 3)
		{
			// Prone en móvil: respeta Modo Casual (sin armas) o el arma equipada actualmente
			EstablecerProne(true);
			return;
		}
		if (EnProne)
		{
			// Al levantarse desde prone SIEMPRE conserva el arma equipada (nunca bota el arma al ciclar!)
			EstablecerProne(false, silencioso: true);
		}
		AplicarEstadoModoCasual();
		string sufijo = _sinArmaCasual ? " (Sin arma)" : "";
		string msg = m switch
		{
			2 => $"MODO CORRER{sufijo} — Velocidad máxima",
			1 => $"MODO TROTE{sufijo} — Ritmo intermedio",
			_ => $"MODO CAMINAR{sufijo}"
		};
		_combate?.MostrarAlerta(msg, 1.8f);
	}

	private void SeleccionarArma(ArmaTipo arma, bool salirDeCasual = true)
	{
		if (ModoColisionAr && !EsArmaPermitidaEnMision(arma))
		{
			arma = ArmaTipo.M16A2;
		}
		if (ModoMisionFranco && !EsArmaPermitidaEnMision(arma))
		{
			arma = ArmaTipo.Sniper50Cal;
		}
		if (salirDeCasual && EnMundoAbiertoEconomia && !ModoSandbox && !Sector5SaveManager.PoseeArmaEnOpen((int)arma))
		{
			int precio = Sector5SaveManager.ObtenerPrecioArma((int)arma);
			MenuArmasHolografico.ObtenerResumenArma((int)arma, out string corto, out _, out _);
			_combate?.MostrarAlerta($"🔒 {corto} bloqueada (${precio:N0}) — Gana $ y cómprala en [F6] Arsenal", 2.8f);
			return;
		}
		if (salirDeCasual && (_modoFightActivo || _kfKatanaActiva))
		{
			CancelarAgarreKungFu();
			_modoFightActivo = false;
			_kfKatanaActiva = false;
			_kfBloqueando = false;
			_kfBloqueoMovil = false;
			_avatarRig?.EstablecerModoKatanaFight(false);
			_avatarRig?.EstablecerModoKungFu(false);
		}
		if (salirDeCasual && _sinArmaCasual)
		{
			_sinArmaCasual = false;
			if (_modoMarchaPc == ModoMarchaPie.Casual) _modoMarchaPc = ModoMarchaPie.Caminar;
			AplicarEstadoModoCasual();
		}
		if (CargandoObjeto)
		{
			if (_objetoCargado.CabeEnMochila && IntentarGuardarObjetoCargadoEnMochila(mostrarAlerta: false))
			{
				// Guardado automáticamente en mochila al sacar el arma
			}
			else
			{
				SoltarObjetoSuave(silencioso: true);
			}
		}
		if (_armaActual != arma && arma != ArmaTipo.GrappleGun) CancelarGrapple();
		_armaActual = arma;
		for (int i = 0; i < TotalArmas; i++)
		{
			if (_modelosArmasFps[i] != null) _modelosArmasFps[i].Visible = (i == (int)arma);
		}
		if (ObtenerConfigMiraOptica(arma) == null)
		{
			if (_miraOjoDePezUi != null && _miraOjoDePezUi.Activa)
			{
				_fovObjetivo = FovNormal;
				_miraOjoDePezUi.DesactivarInmediato();
			}
			else if (_fovObjetivo < FovMinZoom)
			{
				_fovObjetivo = FovMinZoom;
			}
		}
		_avatarRig?.EquiparArma((int)arma);
		_retroceso = 0.08f;
		_menuArmas?.NotificarCambioArma();
		_tactil?.QueueRedraw();
		if (!_esMovil && _hudArmasInicializado && !EnVehiculo && !EnModoGeneral && _visorCambioArmaPc != null && !MenuArmasAbierto)
		{
			_timerVisorArmaPc = DuracionVisorArmaPc;
			_visorCambioArmaPc.Visible = true;
			_visorCambioArmaPc.Modulate = Colors.White;
			_visorCambioArmaPc.QueueRedraw();
		}
	}

	private void DibujarVisorCambioArmaPc()
	{
		if (_visorCambioArmaPc == null || _esMovil) return;
		var c = _visorCambioArmaPc;
		Vector2 sz = c.Size;
		if (sz.X < 40.0f || sz.Y < 40.0f) sz = new Vector2(476.0f, 174.0f);

		var font = ThemeDB.FallbackFont;
		int curIdx = (int)_armaActual;
		int prevIdx = curIdx;
		int nextIdx = curIdx;
		for (int step = 1; step <= TotalArmas; step++)
		{
			int cand = Mathf.PosMod(curIdx - step, TotalArmas);
			if (EsArmaPermitidaEnMision((ArmaTipo)cand)) { prevIdx = cand; break; }
		}
		for (int step = 1; step <= TotalArmas; step++)
		{
			int cand = (curIdx + step) % TotalArmas;
			if (EsArmaPermitidaEnMision((ArmaTipo)cand)) { nextIdx = cand; break; }
		}

		MenuArmasHolografico.ObtenerResumenArma(curIdx, out string curCorto, out string curTitulo, out string curTag);
		MenuArmasHolografico.ObtenerResumenArma(prevIdx, out string prevCorto, out _, out _);
		MenuArmasHolografico.ObtenerResumenArma(nextIdx, out string nextCorto, out _, out _);
		string curKey = MenuArmasHolografico.ObtenerTeclaArma(curIdx);

		// Fondo táctico semitransparente con borde dorado nítido (agrandado SOLO en PC para lectura instantánea)
		var rect = new Rect2(Vector2.Zero, sz);
		c.DrawRect(rect, new Color(0.03f, 0.04f, 0.07f, 0.86f), true);
		c.DrawRect(rect, new Color(1.00f, 0.84f, 0.24f, 0.56f), false, 1.8f);

		// Esquinas tácticas doradas
		Color colGold = new Color(1.00f, 0.86f, 0.20f, 0.98f);
		float bLen = 15.0f;
		c.DrawLine(new Vector2(0, 0), new Vector2(bLen, 0), colGold, 2.8f);
		c.DrawLine(new Vector2(0, 0), new Vector2(0, bLen), colGold, 2.8f);
		c.DrawLine(new Vector2(sz.X, 0), new Vector2(sz.X - bLen, 0), colGold, 2.8f);
		c.DrawLine(new Vector2(sz.X, 0), new Vector2(sz.X, bLen), colGold, 2.8f);
		c.DrawLine(new Vector2(0, sz.Y), new Vector2(bLen, sz.Y), colGold, 2.8f);
		c.DrawLine(new Vector2(0, sz.Y), new Vector2(0, sz.Y - bLen), colGold, 2.8f);
		c.DrawLine(new Vector2(sz.X, sz.Y), new Vector2(sz.X - bLen, sz.Y), colGold, 2.8f);
		c.DrawLine(new Vector2(sz.X, sz.Y), new Vector2(sz.X, sz.Y - bLen), colGold, 2.8f);

		// Encabezado: arma anterior (izq) y siguiente (der)
		Color colDim = new Color(0.80f, 0.84f, 0.92f, 0.82f);
		c.DrawString(font, new Vector2(14.0f, 25.0f), $"◄ {prevCorto}", HorizontalAlignment.Left, sz.X * 0.46f, 14, colDim);
		c.DrawString(font, new Vector2(sz.X * 0.50f, 25.0f), $"{nextCorto} ►", HorizontalAlignment.Right, sz.X * 0.46f - 6.0f, 14, colDim);
		c.DrawLine(new Vector2(14.0f, 34.0f), new Vector2(sz.X - 14.0f, 34.0f), new Color(1.0f, 0.86f, 0.24f, 0.28f), 1.2f);

		// Vitrina grande con silueta vectorial nítida del arma seleccionada a la izquierda
		var boxIcon = new Rect2(14.0f, 44.0f, 174.0f, 110.0f);
		c.DrawRect(boxIcon, new Color(0.08f, 0.10f, 0.15f, 0.78f), true);
		c.DrawRect(boxIcon, new Color(1.00f, 0.84f, 0.24f, 0.44f), false, 1.4f);
		MenuArmasHolografico.DibujarSiluetaArma(c, curIdx, boxIcon.Position + boxIcon.Size * 0.5f, 1.42f, Colors.White, colGold);

		// Datos del arma a la derecha (tecla, nombre y categoría)
		float tx = 202.0f;
		float tw = sz.X - tx - 14.0f;
		c.DrawString(font, new Vector2(tx, 74.0f), $"[{curKey}] {curCorto}", HorizontalAlignment.Left, tw, 24, colGold);
		c.DrawString(font, new Vector2(tx, 104.0f), curTitulo, HorizontalAlignment.Left, tw, 14, new Color(0.96f, 0.97f, 0.99f, 0.96f));
		c.DrawString(font, new Vector2(tx, 134.0f), $"TIPO: {curTag}  ·  {curIdx + 1}/{TotalArmas}", HorizontalAlignment.Left, tw, 14, new Color(0.98f, 0.44f, 0.38f, 0.96f));

		// Barra inferior de tiempo restante de selección
		float ratio = Mathf.Clamp(_timerVisorArmaPc / DuracionVisorArmaPc, 0.0f, 1.0f);
		c.DrawRect(new Rect2(14.0f, sz.Y - 10.0f, (sz.X - 28.0f) * ratio, 4.0f), colGold, true);
	}

	private void CrearHud()
	{
		// Capa de Visión Nocturna (NVG) por debajo del HUD (Layer 5) para iluminar el mundo 3D sin distorsionar textos ni mira
		_capaNvg = new CanvasLayer { Name = "CapaVisionNocturna", Layer = 5, Visible = false };
		AddChild(_capaNvg);
		_overlayNvg = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
		_overlayNvg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		var shNvg = ResourceLoader.Load<Shader>("res://shaders/vision_nocturna.gdshader");
		if (shNvg != null)
		{
			_matNvg = new ShaderMaterial { Shader = shNvg };
			_matNvg.SetShaderParameter("intensidad", 0.0f);
			_matNvg.SetShaderParameter("ganancia", 2.65f);
			_overlayNvg.Material = _matNvg;
		}
		else
		{
			_overlayNvg.Color = new Color(0.08f, 0.55f, 0.16f, 0.30f);
		}
		_capaNvg.AddChild(_overlayNvg);

		_capaHud = new CanvasLayer { Name = "HUD", Layer = 10 };
		AddChild(_capaHud);

		// Flash rojo en pantalla al recibir daño
		_vignetteDano = new ColorRect
		{
			Color = new Color(0.85f, 0.05f, 0.05f, 0.0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_vignetteDano.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaHud.AddChild(_vignetteDano);

		// Neblina densa en pantalla cuando el jugador/cámara entra dentro de una granada de humo M18
		_overlayHumoCamara = new ColorRect
		{
			Color = new Color(0.80f, 0.83f, 0.85f, 0.0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_overlayHumoCamara.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaHud.AddChild(_overlayHumoCamara);

		// Marcadores 2D proyectados sobre lugares clave y calles cercanas (tecla M)
		_marcadores = new MarcadoresHud();
		_capaHud.AddChild(_marcadores);

		// Visor VR radar central de moto desactivado: al subir a la moto se conserva el HUD normal en pantalla
		_panelMotoTactico = null;

		// Selector en vivo de caja de velocidades de la moto (aparece al montar / invocar / robar)
		_selectorTransmision = new SelectorTransmisionUi();
		_capaHud.AddChild(_selectorTransmision);

		// Menú holográfico flotante de armas (estilo o_s_s_vr), Mochila de 4 slots y controles táctiles en Android
		_menuArmas = new MenuArmasHolografico();
		_capaHud.AddChild(_menuArmas);
		_menuArmas.Inicializar(this);

		_menuMochila = new MenuMochilaHolografico();
		_capaHud.AddChild(_menuMochila);
		_menuMochila.Inicializar(this);

		_tactil = new ControlesTactiles();
		_capaHud.AddChild(_tactil);
		_tactil.Inicializar(this);
		_menuArmas.SincronizarModoMovil(_tactil.Activo);
		_menuMochila.SincronizarModoMovil(_tactil.Activo);

		// Contraste dinámico interactivo (texto_contraste_dinamico.gdshader) SIEMPRE activo en PC (incluida Intel HD 4600)
		// y también en Android/móvil mediante un único BackBufferCopy y un único ShaderMaterial compartido (1 solo tap bilineal).
		var shContraste = ResourceLoader.Load<Shader>("res://shaders/texto_contraste_dinamico.gdshader");
		var matContraste = shContraste != null ? new ShaderMaterial { Shader = shContraste } : null;

		if (matContraste != null)
		{
			var bbc = new BackBufferCopy
			{
				Name = "BackBufferHudContraste",
				CopyMode = BackBufferCopy.CopyModeEnum.Viewport
			};
			_capaHud.AddChild(bbc);
		}

		if (_esMovil)
		{
			// En teléfono sin fondo opaco detrás del texto para que el shader lea el color real del fondo y cambie dinámicamente
			_panelInfo = new PanelContainer { Position = new Vector2(14, 14), MouseFilter = Control.MouseFilterEnum.Ignore };
			_panelInfo.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
			_hudLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
			_hudLabel.AddThemeFontSizeOverride("font_size", 21);
			_hudLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.98f, 1.0f, 1.0f));
			_hudLabel.AddThemeConstantOverride("outline_size", 3);
			_hudLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
			if (matContraste != null) _hudLabel.Material = matContraste;
			_panelInfo.AddChild(_hudLabel);
			_capaHud.AddChild(_panelInfo);
		}
		else
		{
			// En PC: SIN frame/panel. Letras superiores izquierdas GRANDES, FPS a la izquierda del minimapa
			// y contraste dinámico real según el color de cada píxel del fondo.
			_contenedorEtiquetasPc = new VBoxContainer
			{
				Name = "EtiquetasSuperioresPC",
				Position = new Vector2(16, 10),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_contenedorEtiquetasPc.AddThemeConstantOverride("separation", 4);

			_lblInfoPc = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
			_lblInfoPc.AddThemeFontSizeOverride("font_size", 30);
			_lblInfoPc.AddThemeColorOverride("font_color", new Color(0.96f, 0.98f, 1.0f, 1.0f));
			_lblInfoPc.AddThemeConstantOverride("outline_size", 3);
			_lblInfoPc.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
			_lblInfoPc.Material = matContraste;
			_contenedorEtiquetasPc.AddChild(_lblInfoPc);

			_lblAtajosPc = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
			_lblAtajosPc.AddThemeFontSizeOverride("font_size", 24);
			_lblAtajosPc.AddThemeColorOverride("font_color", new Color(0.94f, 0.97f, 1.0f, 1.0f));
			_lblAtajosPc.AddThemeConstantOverride("outline_size", 3);
			_lblAtajosPc.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
			_lblAtajosPc.Material = matContraste;
			_contenedorEtiquetasPc.AddChild(_lblAtajosPc);

			_capaHud.AddChild(_contenedorEtiquetasPc);

			// FPS ubicado arriba-derecha justo a la izquierda del minimapa (libera todo el ancho superior izquierdo para texto grande!)
			_lblFpsPc = new Label
			{
				Name = "FpsSuperiorCentroPC",
				HorizontalAlignment = HorizontalAlignment.Right,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_lblFpsPc.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			_lblFpsPc.GrowHorizontal = Control.GrowDirection.Begin;
			_lblFpsPc.OffsetLeft = -310.0f;
			_lblFpsPc.OffsetRight = -182.0f;
			_lblFpsPc.OffsetTop = 10.0f;
			_lblFpsPc.OffsetBottom = 46.0f;
			_lblFpsPc.AddThemeFontSizeOverride("font_size", 26);
			_lblFpsPc.AddThemeColorOverride("font_color", new Color(1.0f, 0.96f, 0.22f, 1.0f));
			_lblFpsPc.AddThemeConstantOverride("outline_size", 3);
			_lblFpsPc.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
			_lblFpsPc.Material = matContraste;
			_capaHud.AddChild(_lblFpsPc);
		}

		// Panel de arsenal / estado inferior (sin caja opaca ni en PC ni en móvil para que el contraste dinámico lea el fondo real!)
		_panelArma = new PanelContainer { Position = Vector2.Zero, MouseFilter = Control.MouseFilterEnum.Ignore };
		_panelArma.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
		if (_esMovil)
		{
			_panelArma.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
			_panelArma.GrowHorizontal = Control.GrowDirection.Both;
			_panelArma.GrowVertical = Control.GrowDirection.Begin;
			// Ubicado limpiamente por encima del botón permanente START (altura 42px en -8..-50) para cero solapamiento
			_panelArma.OffsetBottom = -66;
		}
		else
		{
			_panelArma.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
			_panelArma.GrowHorizontal = Control.GrowDirection.Begin;
			_panelArma.GrowVertical = Control.GrowDirection.Begin;
			_panelArma.OffsetRight = -18;
			_panelArma.OffsetBottom = -14;
		}
		_armaLabel = new Label
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = _esMovil ? HorizontalAlignment.Center : HorizontalAlignment.Right
		};
		_armaLabel.AddThemeFontSizeOverride("font_size", 22);
		_armaLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.96f, 0.26f, 1.0f));
		_armaLabel.AddThemeConstantOverride("outline_size", _esMovil ? 3 : 3);
		_armaLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
		if (matContraste != null)
		{
			_armaLabel.Material = matContraste;
		}
		_panelArma.AddChild(_armaLabel);
		_capaHud.AddChild(_panelArma);

		// Indicador de Zoom óptico (solo visible cuando se hace zoom con la rueda del mouse)
		_zoomLabel = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_zoomLabel.SetAnchorsPreset(Control.LayoutPreset.Center);
		_zoomLabel.OffsetLeft = -90;
		_zoomLabel.OffsetRight = 90;
		_zoomLabel.OffsetTop = -50;
		_zoomLabel.OffsetBottom = -18;
		_zoomLabel.AddThemeFontSizeOverride("font_size", _esMovil ? 20 : 19);
		_zoomLabel.AddThemeColorOverride("font_color", new Color(0.42f, 0.95f, 1.0f, 1.0f));
		_zoomLabel.AddThemeConstantOverride("outline_size", 3);
		_zoomLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
		if (matContraste != null)
		{
			_zoomLabel.Material = matContraste;
		}
		_capaHud.AddChild(_zoomLabel);

		// Etiqueta del objetivo apuntado (letra grande con contraste dinámico según el fondo detrás)
		_objetivoLabel = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_objetivoLabel.SetAnchorsPreset(Control.LayoutPreset.Center);
		_objetivoLabel.OffsetLeft = -480;
		_objetivoLabel.OffsetRight = 480;
		_objetivoLabel.OffsetTop = 26;
		_objetivoLabel.OffsetBottom = 74;
		_objetivoLabel.AddThemeFontSizeOverride("font_size", _esMovil ? 28 : 24);
		_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.35f, 1.0f));
		_objetivoLabel.AddThemeConstantOverride("outline_size", 3);
		_objetivoLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.01f, 0.01f, 0.98f));
		if (matContraste != null)
		{
			_objetivoLabel.Material = matContraste;
		}
		_capaHud.AddChild(_objetivoLabel);

		// Mira Balística Avanzada (solo activa dentro del Tanque T-72 o equipando RPG-7 / Javelin ATGM)
		_miraBalistica = new MiraBalisticaAvanzada();
		_capaHud.AddChild(_miraBalistica);

		// Mini-radar táctico arriba a la derecha + botón de Binoculares debajo del mapa
		_radar = new MiniMapaRadar();
		_capaHud.AddChild(_radar);

		// Línea/Barra de salud arriba en el centro (debajo del bloque superior PC para no pisar FPS ni atajos)
		float anchoBarra = _esMovil ? 440.0f : 280.0f;
		float altoBarra = _esMovil ? 14.0f : 10.0f;
		_barraSaludContenedor = new Panel
		{
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_barraSaludContenedor.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_barraSaludContenedor.OffsetLeft = -anchoBarra * 0.5f;
		_barraSaludContenedor.OffsetRight = anchoBarra * 0.5f;
		_barraSaludContenedor.OffsetTop = _esMovil ? 18.0f : 60.0f;
		_barraSaludContenedor.OffsetBottom = _barraSaludContenedor.OffsetTop + altoBarra;
		var estiloBarraFondo = new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.05f, 0.09f, 0.34f),
			BorderColor = new Color(1.0f, 1.0f, 1.0f, 0.26f),
			BorderWidthLeft = 1,
			BorderWidthRight = 1,
			BorderWidthTop = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 6,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomLeft = 6,
			CornerRadiusBottomRight = 6
		};
		_barraSaludContenedor.AddThemeStyleboxOverride("panel", estiloBarraFondo);

		_barraSaludRelleno = new ColorRect
		{
			Color = new Color(0.18f, 0.96f, 0.42f, 0.92f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorLeft = 0.0f,
			AnchorTop = 0.0f,
			AnchorBottom = 1.0f,
			AnchorRight = 1.0f,
			OffsetLeft = 2,
			OffsetTop = 2,
			OffsetRight = -2,
			OffsetBottom = -2
		};
		_barraSaludContenedor.AddChild(_barraSaludRelleno);
		_barraSaludContenedor.Visible = _esMovil;
		_capaHud.AddChild(_barraSaludContenedor);

		// Barra de estamina / cansancio justo debajo de la barra de salud + estado de marcha/superficie
		float altoEst = _esMovil ? 8.0f : 6.0f;
		_barraEstaminaContenedor = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
		_barraEstaminaContenedor.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_barraEstaminaContenedor.OffsetLeft = -anchoBarra * 0.5f;
		_barraEstaminaContenedor.OffsetRight = anchoBarra * 0.5f;
		_barraEstaminaContenedor.OffsetTop = _barraSaludContenedor.OffsetBottom + 4.0f;
		_barraEstaminaContenedor.OffsetBottom = _barraEstaminaContenedor.OffsetTop + altoEst;
		_barraEstaminaContenedor.AddThemeStyleboxOverride("panel", estiloBarraFondo);

		_barraEstaminaRelleno = new ColorRect
		{
			Color = new Color(0.24f, 0.88f, 1.0f, 0.90f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorLeft = 0.0f,
			AnchorTop = 0.0f,
			AnchorBottom = 1.0f,
			AnchorRight = 1.0f,
			OffsetLeft = 1,
			OffsetTop = 1,
			OffsetRight = -1,
			OffsetBottom = -1
		};
		_barraEstaminaContenedor.AddChild(_barraEstaminaRelleno);
		_barraEstaminaContenedor.Visible = false;
		_capaHud.AddChild(_barraEstaminaContenedor);

		// Barra Especial de Corte / Furia Samurai (0..100%) + marcador en vivo del Concurso Corte Aéreo
		float altoCorte = _esMovil ? 9.0f : 7.0f;
		_barraCorteContenedor = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
		_barraCorteContenedor.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_barraCorteContenedor.OffsetLeft = -anchoBarra * 0.5f;
		_barraCorteContenedor.OffsetRight = anchoBarra * 0.5f;
		_barraCorteContenedor.OffsetTop = _barraEstaminaContenedor.OffsetBottom + 4.0f;
		_barraCorteContenedor.OffsetBottom = _barraCorteContenedor.OffsetTop + altoCorte;
		_barraCorteContenedor.AddThemeStyleboxOverride("panel", estiloBarraFondo);
		_barraCorteRelleno = new ColorRect
		{
			Color = new Color(1.0f, 0.84f, 0.16f, 0.94f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorLeft = 0.0f, AnchorTop = 0.0f, AnchorBottom = 1.0f, AnchorRight = 0.0f,
			OffsetLeft = 1, OffsetTop = 1, OffsetRight = -1, OffsetBottom = -1
		};
		_barraCorteContenedor.AddChild(_barraCorteRelleno);
		_barraCorteContenedor.Visible = false;
		_capaHud.AddChild(_barraCorteContenedor);

		_lblBarraCorte = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		_lblBarraCorte.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_lblBarraCorte.GrowHorizontal = Control.GrowDirection.Both;
		_lblBarraCorte.OffsetLeft = -280;
		_lblBarraCorte.OffsetRight = 280;
		_lblBarraCorte.OffsetTop = _barraCorteContenedor.OffsetBottom + 2.0f;
		_lblBarraCorte.OffsetBottom = _lblBarraCorte.OffsetTop + 22.0f;
		_lblBarraCorte.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 13);
		_lblBarraCorte.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.24f));
		_lblBarraCorte.AddThemeConstantOverride("outline_size", 2);
		_lblBarraCorte.AddThemeColorOverride("font_outline_color", Colors.Black);
		_capaHud.AddChild(_lblBarraCorte);

		_panelEstadoFisico = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_panelEstadoFisico.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
		_panelEstadoFisico.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_panelEstadoFisico.GrowHorizontal = Control.GrowDirection.Both;
		_panelEstadoFisico.OffsetTop = _barraEstaminaContenedor.OffsetBottom + 4.0f;
		_panelEstadoFisico.Visible = false;
		_lblEstadoFisico = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblEstadoFisico.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 13);
		_lblEstadoFisico.AddThemeColorOverride("font_color", new Color(0.84f, 0.96f, 1.0f, 0.92f));
		_lblEstadoFisico.AddThemeConstantOverride("outline_size", 1);
		_lblEstadoFisico.AddThemeColorOverride("font_outline_color", new Color(0.0f, 0.0f, 0.0f, 0.78f));
		_lblEstadoFisico.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.55f));
		_lblEstadoFisico.AddThemeConstantOverride("shadow_offset_x", 1);
		_lblEstadoFisico.AddThemeConstantOverride("shadow_offset_y", 1);
		_panelEstadoFisico.AddChild(_lblEstadoFisico);
		_capaHud.AddChild(_panelEstadoFisico);

		// Letras verdes inferiores eliminadas en PC (no estorban la pantalla)
		_panelSalud = null;
		_saludLabel = null;

		// Solo en PC: visor ampliado temporal del arma al presionar G / cambiar arma, despejado por encima del texto inferior derecho (_panelArma)
		if (!_esMovil)
		{
			_visorCambioArmaPc = new Control
			{
				Name = "VisorCambioArmaPc",
				MouseFilter = Control.MouseFilterEnum.Ignore,
				CustomMinimumSize = new Vector2(476.0f, 174.0f),
				Visible = false,
				ZIndex = 40
			};
			_visorCambioArmaPc.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
			_visorCambioArmaPc.OffsetLeft = -496.0f;
			_visorCambioArmaPc.OffsetRight = -20.0f;
			_visorCambioArmaPc.OffsetTop = -246.0f;
			_visorCambioArmaPc.OffsetBottom = -72.0f;
			_visorCambioArmaPc.Draw += DibujarVisorCambioArmaPc;
			_capaHud.AddChild(_visorCambioArmaPc);
		}
		_hudArmasInicializado = true;

		// Anuncios superiores limpios: SIN fondo ni marco, tipografía estilizada y limpia debajo del estado físico (cero amarillo feo!)
		_panelAlerta = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_panelAlerta.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
		_panelAlerta.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_panelAlerta.GrowHorizontal = Control.GrowDirection.Both;
		_panelAlerta.OffsetTop = _esMovil ? 148 : 146;
		_panelAlerta.Visible = false;
		_alertaLabel = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_alertaLabel.AddThemeFontSizeOverride("font_size", _esMovil ? 18 : 17);
		_alertaLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.98f, 1.00f));
		_alertaLabel.AddThemeConstantOverride("outline_size", 2);
		_alertaLabel.AddThemeColorOverride("font_outline_color", new Color(0.0f, 0.0f, 0.0f, 0.92f));
		_alertaLabel.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.68f));
		_alertaLabel.AddThemeConstantOverride("shadow_offset_x", 1);
		_alertaLabel.AddThemeConstantOverride("shadow_offset_y", 1);
		_alertaLabel.AddThemeConstantOverride("shadow_outline_size", 1);
		_panelAlerta.AddChild(_alertaLabel);
		_capaHud.AddChild(_panelAlerta);

		// Banner de emergencia médica (texto limpio de alto contraste, sin fondo ni marco)
		_panelEnfermeria = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_panelEnfermeria.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
		_panelEnfermeria.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_panelEnfermeria.GrowHorizontal = Control.GrowDirection.Both;
		_panelEnfermeria.OffsetTop = _esMovil ? 58.0f : 74.0f;
		_panelEnfermeria.Visible = false;
		_lblEnfermeria = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblEnfermeria.AddThemeFontSizeOverride("font_size", _esMovil ? 22 : 19);
		_lblEnfermeria.AddThemeColorOverride("font_color", new Color(1.0f, 0.34f, 0.28f));
		_lblEnfermeria.AddThemeConstantOverride("outline_size", 5);
		_lblEnfermeria.AddThemeColorOverride("font_outline_color", new Color(0.0f, 0.0f, 0.0f, 1.0f));
		_lblEnfermeria.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.92f));
		_lblEnfermeria.AddThemeConstantOverride("shadow_offset_x", 2);
		_lblEnfermeria.AddThemeConstantOverride("shadow_offset_y", 2);
		_panelEnfermeria.AddChild(_lblEnfermeria);
		_capaHud.AddChild(_panelEnfermeria);

		// Retícula Táctica Inteligente (cambia de color/forma según hostiles, explosivos, estructuras destructibles o interactuables)
		_reticula = new ReticulaTactica();
		_capaHud.AddChild(_reticula);

		// Overlay de caída / reaparición (en teléfono incluye botón táctil START exclusivo)
		_panelMuerte = CrearPanelHud(Vector2.Zero, new Color(0.22f, 0.10f, 0.34f, 0.58f));
		_panelMuerte.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelMuerte.GrowHorizontal = Control.GrowDirection.Both;
		_panelMuerte.GrowVertical = Control.GrowDirection.Both;
		_panelMuerte.MouseFilter = _esMovil ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
		_panelMuerte.Visible = false;

		var vboxMuerte = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		vboxMuerte.AddThemeConstantOverride("separation", 18);

		_lblMuerte = new Label
		{
			Text = _esMovil
				? "CAÍSTE EN LA COROMOTO\nToca START para reaparecer en un lugar aleatorio"
				: "CAÍSTE EN LA COROMOTO\n\nPresiona [ESPACIO] para reaparecer en un lugar aleatorio",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblMuerte.AddThemeFontSizeOverride("font_size", _esMovil ? 28 : 22);
		_lblMuerte.AddThemeColorOverride("font_color", new Color(1.0f, 0.42f, 0.34f));
		_lblMuerte.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f));
		_lblMuerte.AddThemeConstantOverride("shadow_offset_x", 2);
		_lblMuerte.AddThemeConstantOverride("shadow_offset_y", 2);
		vboxMuerte.AddChild(_lblMuerte);

		if (_esMovil)
		{
			_btnStartReaparecer = new Button
			{
				Text = "START",
				CustomMinimumSize = new Vector2(280, 84),
				SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
			};
			_btnStartReaparecer.AddThemeFontSizeOverride("font_size", 30);
			_btnStartReaparecer.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 1.0f, 0.96f));
			var sbStart = new StyleBoxFlat
			{
				BgColor = new Color(0.16f, 0.78f, 0.42f, 0.48f),
				BorderColor = new Color(0.55f, 1.0f, 0.72f, 0.88f),
				BorderWidthLeft = 2,
				BorderWidthRight = 2,
				BorderWidthTop = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomLeft = 14,
				CornerRadiusBottomRight = 14
			};
			var sbStartPress = new StyleBoxFlat
			{
				BgColor = new Color(0.22f, 0.92f, 0.50f, 0.75f),
				BorderColor = new Color(1, 1, 1, 0.95f),
				BorderWidthLeft = 2,
				BorderWidthRight = 2,
				BorderWidthTop = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomLeft = 14,
				CornerRadiusBottomRight = 14
			};
			_btnStartReaparecer.AddThemeStyleboxOverride("normal", sbStart);
			_btnStartReaparecer.AddThemeStyleboxOverride("hover", sbStart);
			_btnStartReaparecer.AddThemeStyleboxOverride("pressed", sbStartPress);
			_btnStartReaparecer.Pressed += Reaparecer;
			vboxMuerte.AddChild(_btnStartReaparecer);
		}

		_panelMuerte.AddChild(vboxMuerte);
		_capaHud.AddChild(_panelMuerte);

		// Panel compacto de Economía ($) + Rango + Deuda 24h (esquina superior izquierda debajo de la barra GPS/info)
		_panelEconomiaHud = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_panelEconomiaHud.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.09f, 0.56f),
			BorderColor = new Color(0.24f, 0.94f, 0.56f, 0.62f),
			BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
			CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4
		});
		_panelEconomiaHud.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
		_panelEconomiaHud.OffsetLeft = 14.0f;
		_panelEconomiaHud.OffsetTop = _esMovil ? 106.0f : 74.0f;
		_lblEconomiaHud = new Label
		{
			Text = "$0  ·  NOVATO",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblEconomiaHud.AddThemeFontSizeOverride("font_size", _esMovil ? 15 : 14);
		_lblEconomiaHud.AddThemeColorOverride("font_color", new Color(0.36f, 1.0f, 0.58f));
		_lblEconomiaHud.AddThemeConstantOverride("outline_size", 2);
		_lblEconomiaHud.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.90f));
		_panelEconomiaHud.AddChild(_lblEconomiaHud);
		_capaHud.AddChild(_panelEconomiaHud);

		// Overlay de Muerte en Misiones (1 Vida + Checkpoint / Abortar a Mundo Abierto)
		_panelMuerteMision = CrearPanelHud(Vector2.Zero, new Color(0.10f, 0.04f, 0.08f, 0.92f));
		_panelMuerteMision.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelMuerteMision.GrowHorizontal = Control.GrowDirection.Both;
		_panelMuerteMision.GrowVertical = Control.GrowDirection.Both;
		_panelMuerteMision.MouseFilter = Control.MouseFilterEnum.Stop;
		_panelMuerteMision.Visible = false;

		var vboxMisMuerte = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		vboxMisMuerte.AddThemeConstantOverride("separation", 14);

		_lblMuerteMision = new Label
		{
			Text = "MISIÓN FALLIDA · CAÍSTE EN COMBATE",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_lblMuerteMision.AddThemeFontSizeOverride("font_size", _esMovil ? 24 : 21);
		_lblMuerteMision.AddThemeColorOverride("font_color", new Color(1.0f, 0.36f, 0.30f));
		_lblMuerteMision.AddThemeConstantOverride("outline_size", 3);
		_lblMuerteMision.AddThemeColorOverride("font_outline_color", Colors.Black);
		vboxMisMuerte.AddChild(_lblMuerteMision);

		Button CrearBtnMuerteMis(string txt, Color bg, Color borde)
		{
			var b = new Button
			{
				Text = txt,
				CustomMinimumSize = new Vector2(_esMovil ? 320 : 300, _esMovil ? 62 : 48),
				SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand
			};
			b.AddThemeFontSizeOverride("font_size", _esMovil ? 19 : 16);
			b.AddThemeColorOverride("font_color", Colors.White);
			var sbN = new StyleBoxFlat
			{
				BgColor = bg, BorderColor = borde,
				BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
			};
			var sbH = new StyleBoxFlat
			{
				BgColor = bg.Lightened(0.14f), BorderColor = Colors.White,
				BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
			};
			b.AddThemeStyleboxOverride("normal", sbN);
			b.AddThemeStyleboxOverride("hover", sbH);
			b.AddThemeStyleboxOverride("pressed", sbH);
			return b;
		}

		var btnReintentarCp = CrearBtnMuerteMis("↺  REINICIAR DESDE CHECKPOINT", new Color(0.10f, 0.56f, 0.34f, 0.94f), new Color(0.38f, 1.0f, 0.66f));
		btnReintentarCp.Pressed += ReiniciarDesdeCheckpointMision;
		vboxMisMuerte.AddChild(btnReintentarCp);

		var btnAbortarOpen = CrearBtnMuerteMis("🏠  ABORTAR MISIÓN (MUNDO ABIERTO)", new Color(0.56f, 0.16f, 0.18f, 0.94f), new Color(1.0f, 0.48f, 0.44f));
		btnAbortarOpen.Pressed += AbortarMisionAMundoAbierto;
		vboxMisMuerte.AddChild(btnAbortarOpen);

		_panelMuerteMision.AddChild(vboxMisMuerte);
		_capaHud.AddChild(_panelMuerteMision);
	}

	private void ActualizarPanelEconomiaHud()
	{
		if (_panelEconomiaHud == null || _lblEconomiaHud == null) return;
		bool ocultar = (_modoHud == 2) || ModoColisionAr || BinocularesActivos || EnModoGeneral || EnInspectorSandbox;
		_panelEconomiaHud.Visible = !ocultar;
		if (ocultar) return;

		string nomJug = AvatarCatalog.ObtenerNombreVisibleLocal().ToUpperInvariant();
		string hpEn = $"❤ {Mathf.CeilToInt(Salud)}/{Mathf.RoundToInt(SaludMax)}  ·  ⚡ {Mathf.CeilToInt(Estamina)}/{Mathf.RoundToInt(EstaminaMax)}";
		if (Sector5SaveManager.EsModoAdmin)
		{
			_lblEconomiaHud.Text = $"👑 {nomJug} (ADMIN)  ·  $ {Sector5SaveManager.Dolares:N0}  |  {hpEn}";
			_lblEconomiaHud.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.24f));
		}
		else if (Sector5SaveManager.TieneDeudaHospital)
		{
			string reloj = Sector5SaveManager.FormatearTiempoRestanteDeuda();
			_lblEconomiaHud.Text = $"👤 {nomJug}  ·  $ {Sector5SaveManager.Dolares:N0}  ·  {Sector5SaveManager.ObtenerRangoActual()}  |  {hpEn}\n🏥 DEUDA HOSPITAL: -${Sector5SaveManager.DeudaHospitalUsd:N0} (Vence en {reloj})";
			_lblEconomiaHud.AddThemeColorOverride("font_color", new Color(1.0f, 0.68f, 0.30f));
		}
		else
		{
			_lblEconomiaHud.Text = $"👤 {nomJug}  ·  $ {Sector5SaveManager.Dolares:N0}  ·  {Sector5SaveManager.ObtenerRangoActual()}  |  {hpEn}";
			_lblEconomiaHud.AddThemeColorOverride("font_color", new Color(0.36f, 1.0f, 0.60f));
		}
		ActualizarBarraCorteHud();
	}

	private void ActualizarBarraCorteHud()
	{
		if (_barraCorteContenedor == null || _barraCorteRelleno == null) return;
		bool concurso = _mundo?.Tactico?.ConcursoCorteActivo ?? false;
		bool ocultar = (_modoHud == 2) || EnVehiculo || _modoDron || EstaMuerto || ModoColisionAr;
		bool mostrar = !ocultar && (EnergiaCorte > 0.5f || EnModoKatanaFight || concurso);
		_barraCorteContenedor.Visible = mostrar;
		if (!mostrar)
		{
			if (_lblBarraCorte != null) _lblBarraCorte.Visible = false;
			return;
		}
		float r = Mathf.Clamp(EnergiaCorte / EnergiaCorteMax, 0.0f, 1.0f);
		_barraCorteRelleno.AnchorRight = r;
		_barraCorteRelleno.Visible = r > 0.005f;
		bool pulsoMax = ComboCorteEspecialListo && (((int)(Time.GetTicksMsec() / 180UL) % 2) == 0);
		_barraCorteRelleno.Color = ComboCorteEspecialListo
			? (pulsoMax ? new Color(1.0f, 0.96f, 0.42f, 0.98f) : new Color(0.24f, 1.0f, 0.72f, 0.98f))
			: new Color(0.22f, 0.88f, 1.0f, 0.92f).Lerp(new Color(1.0f, 0.84f, 0.16f, 0.95f), r);

		if (_lblBarraCorte != null)
		{
			if (concurso && _mundo?.Tactico != null)
			{
				string spTag = ComboCorteEspecialListo ? " · ⚡ [U] SLOW-MO LISTO!" : $" · FURIA {EnergiaCorte:F0}%";
				_lblBarraCorte.Text = $"✂ CONCURSO CORTE · {_mundo.Tactico.TiempoConcursoRestante:F1}s · CORTES: {_mundo.Tactico.CortesConcurso} (×{_mundo.Tactico.RachaConcurso}){spTag}";
				_lblBarraCorte.Visible = true;
			}
			else if (ComboCorteEspecialListo)
			{
				_lblBarraCorte.Text = _esMovil ? "⚡⚔ FURIA CORTE 100% — TOCA [⚡ ESPECIAL] (SLOW-MO!)" : "⚡⚔ FURIA CORTE 100% — PULSA [U] PARA COMBO SLOW-MO!";
				_lblBarraCorte.Visible = true;
			}
			else if (EnergiaCorte > 1.0f)
			{
				_lblBarraCorte.Text = $"✂ ENERGÍA DE CORTE: {EnergiaCorte:F0}%";
				_lblBarraCorte.Visible = true;
			}
			else
			{
				_lblBarraCorte.Visible = false;
			}
		}
	}

	private static PanelContainer CrearPanelHud(Vector2 pos, Color? bgColor = null)
	{
		var panel = new PanelContainer { Position = pos, MouseFilter = Control.MouseFilterEnum.Ignore };
		var estilo = new StyleBoxFlat
		{
			BgColor = bgColor ?? new Color(0.04f, 0.06f, 0.09f, 0.36f),
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 9,
			ContentMarginBottom = 9
		};
		panel.AddThemeStyleboxOverride("panel", estilo);
		return panel;
	}

	private void ActualizarBarraSaludSuperior()
	{
		if (_barraSaludRelleno == null) return;
		if (!_esMovil && _barraSaludContenedor != null)
		{
			_barraSaludContenedor.Visible = !ModoSandbox && !ModoColisionAr && (_modoHud != 2);
		}
		float ratio = Mathf.Clamp(Salud / Mathf.Max(1.0f, SaludMax), 0.0f, 1.0f);
		_barraSaludRelleno.AnchorRight = ratio;
		_barraSaludRelleno.Visible = ratio > 0.005f;

		if (ModoSandbox)
		{
			_barraSaludRelleno.Color = new Color(0.35f, 0.88f, 1.0f, 0.90f);
			return;
		}

		// Transición continua: Verde brillante (100%) -> Amarillo (50%) -> Rojo vivo (0%)
		Color verde = new Color(0.16f, 0.95f, 0.42f, 0.92f);
		Color amarillo = new Color(1.0f, 0.84f, 0.14f, 0.92f);
		Color rojo = new Color(1.0f, 0.16f, 0.14f, 0.95f);
		_barraSaludRelleno.Color = ratio >= 0.5f
			? amarillo.Lerp(verde, (ratio - 0.5f) * 2.0f)
			: rojo.Lerp(amarillo, ratio * 2.0f);

		ActualizarBarraEstaminaHud();
	}

	private void ActualizarBarraEstaminaHud()
	{
		if (_barraEstaminaContenedor == null || _barraEstaminaRelleno == null) return;
		bool ocultarPorModo = (_modoHud == 2) || EnVehiculo || _modoDron || EstaMuerto || ModoColisionAr;
		bool esMarchaDescanso = MarchaActual == ModoMarchaPie.Caminar || MarchaActual == ModoMarchaPie.Casual;
		bool mostrarEst = !ocultarPorModo && (Estamina < EstaminaMax - 0.8f || AgotadoEstamina || !esMarchaDescanso || _enEscalera);
		_barraEstaminaContenedor.Visible = mostrarEst;
		if (mostrarEst)
		{
			float rE = Mathf.Clamp(Estamina / Mathf.Max(1.0f, EstaminaMax), 0.0f, 1.0f);
			_barraEstaminaRelleno.AnchorRight = rE;
			_barraEstaminaRelleno.Visible = rE > 0.005f;
			_barraEstaminaRelleno.Color = AgotadoEstamina
				? new Color(1.0f, 0.24f, 0.18f, 0.94f)
				: (rE < 0.30f
					? new Color(1.0f, 0.68f, 0.16f, 0.92f)
					: (MarchaActual == ModoMarchaPie.Trote ? new Color(0.32f, 0.96f, 0.66f, 0.92f) : new Color(0.24f, 0.88f, 1.0f, 0.92f)));
		}

		if (_lblEstadoFisico != null)
		{
			if (ocultarPorModo || RequiereEnfermeria || (_mundo?.DirectorApocalipsis?.Activa ?? false))
			{
				_lblEstadoFisico.Text = "";
				if (_panelEstadoFisico != null) _panelEstadoFisico.Visible = false;
				return;
			}
			var partes = new List<string>(2);
			if (EnProne) partes.Add(_sinArmaCasual ? "PRONE" : "PRONE ARMADO");
			if (AgotadoEstamina) partes.Add("AGOTADO");
			if (_superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite)
				partes.Add("ACEITE");
			else if (_superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo)
				partes.Add("LODO");
			// Cero cartel permanente de "ASFALTO MOJADO" ni "MODO CASUAL" estorbando arriba-centro!
			_lblEstadoFisico.Text = partes.Count > 0 ? string.Join(" · ", partes) : "";
			if (_panelEstadoFisico != null) _panelEstadoFisico.Visible = !string.IsNullOrEmpty(_lblEstadoFisico.Text);
		}
	}

	private float ObtenerFactorSensibilidadZoom()
	{
		if (BinocularesActivos) return _camara != null ? Mathf.Clamp(_camara.Fov / FovNormal, 0.035f, 0.35f) : 0.14f;
		if (EnTanque) return _tanqueActual.ObtenerFactorZoom();
		if (EnMiniTanque) return 1.0f / Mathf.Max(1.0f, _miniTanqueActual.MultiplicadorZoom);
		if (EnMoto) return _motoActual.ObtenerFactorZoom();
		if (MiraOjoDePezActiva && _miraOjoDePezUi != null)
		{
			return Mathf.Clamp(_miraOjoDePezUi.FovActual / FovNormal, 0.10f, 1.0f);
		}
		return _camara != null ? Mathf.Clamp(_camara.Fov / FovNormal, 0.22f, 1.0f) : 1.0f;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (EstaMuerto || EnPausaGlobal || EnModoGeneral || EnInspectorSandbox || ChatAbierto || ControlTvAbierto) return;

		// Zoom con teclado (+ y -) universal: funciona a pie, francotirador, dron, moto, tanque y autos
		if (@event is InputEventKey ekZoom && ekZoom.Pressed && !ekZoom.Echo)
		{
			if (Input.IsActionJustPressed("zoom_acercar"))
			{
				AjustarZoomUniversal(-8.0f);
				GetViewport()?.SetInputAsHandled();
				return;
			}
			if (Input.IsActionJustPressed("zoom_alejar"))
			{
				AjustarZoomUniversal(8.0f);
				GetViewport()?.SetInputAsHandled();
				return;
			}
		}

		// Si el selector de caja de velocidades está abierto (al acercarse/invocar la moto o ya montado),
		// [1]/[2]/[3] eligen Automática / Sincrónica / 3 Modos directamente sin cambiar de arma
		if (!EnTanque && _selectorTransmision != null && _selectorTransmision.VisibleActivo)
		{
			if (@event is InputEventKey ekCaja && ekCaja.Pressed && !ekCaja.Echo && _selectorTransmision.ProcesarTeclaDirecta(ekCaja.Keycode))
			{
				GetViewport()?.SetInputAsHandled();
				return;
			}
		}

		if (EnPickupTorreta)
		{
			if (@event is InputEventMouseMotion mousePickup && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_pickupTorretaActual.RotarTorreta(mousePickup.Relative, SensibilidadMouse);
			}
			else if (@event is InputEventMouseButton mbPickup && mbPickup.Pressed)
			{
				if (mbPickup.ButtonIndex == MouseButton.WheelUp) _pickupTorretaActual.AjustarZoomFov(-8.0f);
				else if (mbPickup.ButtonIndex == MouseButton.WheelDown) _pickupTorretaActual.AjustarZoomFov(8.0f);
				else if (mbPickup.ButtonIndex == MouseButton.Middle) _pickupTorretaActual.ResetearZoom();
				else if (Input.MouseMode != Input.MouseModeEnum.Captured && mbPickup.ButtonIndex == MouseButton.Left)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
			}
			return;
		}
		if (EnTanque)
		{
			if (@event is InputEventMouseMotion mouseTanque && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_tanqueActual.RotarCamara(mouseTanque.Relative, SensibilidadMouse * _tanqueActual.ObtenerFactorZoom());
			}
			else if (@event is InputEventMouseButton mbTanque && mbTanque.Pressed)
			{
				if (mbTanque.ButtonIndex == MouseButton.WheelUp) _tanqueActual.AjustarZoom(-8.0f);
				else if (mbTanque.ButtonIndex == MouseButton.WheelDown) _tanqueActual.AjustarZoom(8.0f);
				else if (mbTanque.ButtonIndex == MouseButton.Middle) _tanqueActual.ResetearZoom();
				else if (Input.MouseMode != Input.MouseModeEnum.Captured && mbTanque.ButtonIndex == MouseButton.Left)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
			}
			return;
		}
		if (EnMiniTanque)
		{
			if (@event is InputEventMouseMotion mousePuma && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_miniTanqueActual.RotarCamara(mousePuma.Relative, SensibilidadMouse * _miniTanqueActual.ObtenerFactorZoom());
			}
			else if (@event is InputEventMouseButton mbPuma && mbPuma.Pressed)
			{
				if (mbPuma.ButtonIndex == MouseButton.WheelUp) _miniTanqueActual.AjustarZoomFov(-8.0f);
				else if (mbPuma.ButtonIndex == MouseButton.WheelDown) _miniTanqueActual.AjustarZoomFov(8.0f);
				else if (mbPuma.ButtonIndex == MouseButton.Middle) _miniTanqueActual.ResetearZoom();
				else if (Input.MouseMode != Input.MouseModeEnum.Captured && mbPuma.ButtonIndex == MouseButton.Left)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
			}
			return;
		}
		if (EnMoto)
		{
			if (@event is InputEventKey ekMoto && ekMoto.Pressed && !ekMoto.Echo && _selectorTransmision != null && _selectorTransmision.ProcesarTeclaDirecta(ekMoto.Keycode))
			{
				return;
			}
			if (@event is InputEventMouseMotion mouseMoto && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_motoActual.RotarCamara(mouseMoto.Relative, SensibilidadMouse * _motoActual.ObtenerFactorZoom());
			}
			else if (@event is InputEventMouseButton mbMoto && mbMoto.Pressed)
			{
				if (_selectorTransmision != null && _selectorTransmision.PuntoEnSelector(mbMoto.Position)) return;
				if (mbMoto.ButtonIndex == MouseButton.WheelUp) _motoActual.AjustarZoom(-8.0f);
				else if (mbMoto.ButtonIndex == MouseButton.WheelDown) _motoActual.AjustarZoom(8.0f);
				else if (mbMoto.ButtonIndex == MouseButton.Middle) _motoActual.ResetearZoom();
				else if (Input.MouseMode != Input.MouseModeEnum.Captured && mbMoto.ButtonIndex == MouseButton.Left)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
			}
			return;
		}
		if (EnVehiculoUrbano)
		{
			if (@event is InputEventMouseMotion mouseVeh && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_vehiculoActual.RotarCamara(mouseVeh.Relative, SensibilidadMouse * _vehiculoActual.ObtenerFactorZoom());
			}
			else if (@event is InputEventMouseButton mbVeh && mbVeh.Pressed)
			{
				if (mbVeh.ButtonIndex == MouseButton.WheelUp) _vehiculoActual.AjustarZoom(-8.0f);
				else if (mbVeh.ButtonIndex == MouseButton.WheelDown) _vehiculoActual.AjustarZoom(8.0f);
				else if (mbVeh.ButtonIndex == MouseButton.Middle) _vehiculoActual.ResetearZoom();
				else if (Input.MouseMode != Input.MouseModeEnum.Captured && mbVeh.ButtonIndex == MouseButton.Left)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
			}
			return;
		}

		if (@event is InputEventMouseMotion mouseMotion && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			float sensZoom = SensibilidadMouse * ObtenerFactorSensibilidadZoom();
			RotateY(-mouseMotion.Relative.X * sensZoom);

			_pitchCamaraRad = Mathf.Clamp(_pitchCamaraRad - mouseMotion.Relative.Y * sensZoom, Mathf.DegToRad(-85.0f), Mathf.DegToRad(85.0f));
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_avatarRig?.ActualizarPitchEnVivo(_pitchCamaraRad);
			SincronizarOrbitaCamara3P(0.0f);
		}
		else if (@event is InputEventMouseButton mouseBtn && mouseBtn.Pressed)
		{
			if (BinocularesActivos)
			{
				if (mouseBtn.ButtonIndex == MouseButton.WheelUp)
				{
					_binocularesUi?.AjustarZoom(-1.6f);
					return;
				}
				if (mouseBtn.ButtonIndex == MouseButton.WheelDown)
				{
					_binocularesUi?.AjustarZoom(+1.6f);
					return;
				}
				if (mouseBtn.ButtonIndex == MouseButton.Middle)
				{
					_binocularesUi?.AjustarZoom(10.0f - _binocularesUi.FovBinocular);
					return;
				}
				if (Input.MouseMode != Input.MouseModeEnum.Captured && mouseBtn.ButtonIndex == MouseButton.Left && !PuntoEnBarraBinoculares(mouseBtn.Position))
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
				return;
			}
			// Rueda del mouse exclusiva para Zoom óptico suave (armas quedan en teclado 1-0 / G / [ / ])
			if (mouseBtn.ButtonIndex == MouseButton.WheelUp)
			{
				IntentarAutoEquiparSniperAereoFranco();
			}
			float fovMin = ObtenerFovMinActual();
			bool armaConMiraPiP = PuedeUsarMiraOjoDePez(out var cfgMiraRueda);
			if (mouseBtn.ButtonIndex == MouseButton.WheelUp)
			{
				if (armaConMiraPiP && _fovObjetivo >= FovNormal - 0.5f)
				{
					// Primer toque de rueda con mira óptica incluida entra directo a ~1.6x ojo de pez
					_fovObjetivo = Mathf.Max(fovMin, Mathf.Min(cfgMiraRueda.FovActivacion - 16.0f, 48.0f));
				}
				else
				{
					_fovObjetivo = Mathf.Clamp(_fovObjetivo - (armaConMiraPiP ? 7.5f : 9.0f), fovMin, FovNormal);
				}
				return;
			}
			if (mouseBtn.ButtonIndex == MouseButton.WheelDown)
			{
				float nuevoFov = _fovObjetivo + (armaConMiraPiP ? 7.5f : 9.0f);
				if (armaConMiraPiP && nuevoFov > 54.0f)
				{
					_fovObjetivo = FovNormal;
				}
				else
				{
					_fovObjetivo = Mathf.Clamp(nuevoFov, fovMin, FovNormal);
				}
				return;
			}
			if (mouseBtn.ButtonIndex == MouseButton.Middle)
			{
				_fovObjetivo = FovNormal;
				return;
			}

			if (EscondidoEnTanqueAgua || EnAsiento || DialogoMemeAbierto) return;
			// En Android/móvil el minimapa se maneja exclusivamente por InputEventScreenTouch en ControlesTactiles
			// (evita que el evento MouseButton emulado por Godot vuelva a cerrar el mapa en el mismo frame al estar a pie).
			if (!_esMovil && mouseBtn.ButtonIndex == MouseButton.Left && Input.MouseMode != Input.MouseModeEnum.Captured)
			{
				if (PuntoEnBotonBinocularesHud(mouseBtn.Position))
				{
					_menuArmas?.EstablecerAbierto(false);
					_menuMochila?.EstablecerAbierto(false);
					InvocarBinocularesDesdeIconoHud();
					return;
				}
				if (PuntoEnMinimapa(mouseBtn.Position))
				{
					_menuArmas?.EstablecerAbierto(false);
					_menuMochila?.EstablecerAbierto(false);
					_radar?.AlternarMapaGrande(mouseBtn.Position);
					ActualizarVisibilidadHudGeneral();
					return;
				}
			}
			if (MenuArmasAbierto)
			{
				if (mouseBtn.ButtonIndex == MouseButton.Left)
				{
					if (_menuArmas.PuntoEnPanel(mouseBtn.Position))
					{
						_menuArmas.IntentarPulsarEnPunto(mouseBtn.Position);
					}
					else
					{
						_menuArmas.EstablecerAbierto(false);
					}
				}
				return;
			}
			if (MenuMochilaAbierto)
			{
				if (mouseBtn.ButtonIndex == MouseButton.Left && !_menuMochila.PuntoEnPanel(mouseBtn.Position))
				{
					_menuMochila.EstablecerAbierto(false);
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
				return;
			}
			if (Input.MouseMode != Input.MouseModeEnum.Captured)
			{
				bool enStart = (_mundo?.EfectosMision != null && _mundo.EfectosMision.PuntoEnBotonStartBriefing(mouseBtn.Position))
					|| (_mundo?.MenuPausaStart != null && _mundo.MenuPausaStart.PuntoEnUi(mouseBtn.Position))
					|| (_mundo?.ModoAr != null && _mundo.ModoAr.PuntoEnUi(mouseBtn.Position));
				if (mouseBtn.ButtonIndex == MouseButton.Left && !enStart)
				{
					Input.MouseMode = Input.MouseModeEnum.Captured;
				}
				return;
			}

			if (CargandoObjeto)
			{
				if (mouseBtn.ButtonIndex == MouseButton.Left)
				{
					LanzarObjetoCargado();
				}
				else if (mouseBtn.ButtonIndex == MouseButton.Right)
				{
					if (CargandoBotiquin) UsarBotiquinEnMano();
					else if (CargandoBebidaOComida) UsarBebidaEnMano();
					else SoltarObjetoSuave();
				}
				return;
			}

			if (mouseBtn.ButtonIndex == MouseButton.Right)
			{
				if (EnModoKungFu && (_gestor?.C4Plantados ?? 0) == 0)
				{
					// En modo Kung Fu, Clic Derecho sostenido es Bloqueo/Guardia (se actualiza en _PhysicsProcess)
					return;
				}
				_avatarRig?.ReproducirDetonarC4();
				_gestor?.DetonarTodosC4();
				RedMultijugador.Instancia?.NotificarDetonarC4();
			}
			else if (mouseBtn.ButtonIndex == MouseButton.Left)
			{
				if (EnModoKungFu)
				{
					if (!(_mundo?.DirectorParkour != null && _mundo.DirectorParkour.BloqueaMovimiento))
					{
						EjecutarPunoKungFu();
					}
					return;
				}
				if (EnModoCasual || (_modoDron && _sinArmaCasual)) return;
				if (_armaActual == ArmaTipo.DualDesertEagle || _armaActual == ArmaTipo.Sniper50Cal || _armaActual == ArmaTipo.GrappleGun || _armaActual == ArmaTipo.Revolver)
				{
					if (_cooldownDisparo <= 0.0f && _tiempoRecarga <= 0.0f) DispararArmaActual();
				}
				else if (_armaActual == ArmaTipo.Rpg) IntentarDispararRpg();
				else if (_armaActual == ArmaTipo.C4) IntentarPlantarC4();
				else if (_armaActual == ArmaTipo.Granada) IntentarLanzarGranada(esAntitanque: false);
				else if (_armaActual == ArmaTipo.GranadaAt) IntentarLanzarGranada(esAntitanque: true);
				else if (_armaActual == ArmaTipo.GranadaHumo) IntentarLanzarGranada(esAntitanque: false, esHumo: true);
				else if (_armaActual == ArmaTipo.Atgm) IntentarDispararAtgm();
				else if (_armaActual == ArmaTipo.Satelite) _mundo?.ModoGeneral?.Activar();
			}
		}
	}

	private void ActualizarAudioArmasContinuasJugador(float dt)
	{
		if (_tiempoMotosierraActiva > 0.0f) _tiempoMotosierraActiva = Mathf.Max(0.0f, _tiempoMotosierraActiva - dt);
		if (_grappleActivo) _grappleTiempoActivo += dt;
		else _grappleTiempoActivo = 0.0f;

		bool armaLista = !EstaMuerto && !EnInspectorSandbox && !ChatAbierto && !ControlTvAbierto && !DialogoMemeAbierto
			&& !EnModoGeneral && !BinocularesActivos && !EnAsiento && !EscondidoEnTanqueAgua
			&& !EnVehiculo && !_modoDron && !EnModoCasual && !EnModoKungFu;
		bool flamerEq = armaLista && _armaActual == ArmaTipo.Flamethrower;
		bool sawEq = armaLista && _armaActual == ArmaTipo.Chainsaw;
		bool sawActiva = sawEq && _tiempoMotosierraActiva > 0.0f;
		bool grappleJalando = armaLista && _grappleActivo;
		_gestor?.Audio?.ActualizarAudioArmasContinuas(dt, flamerEq, sawEq, sawActiva, grappleJalando, _grappleTiempoActivo);
	}

	public override void _Process(double delta)
	{
		float dtProc = (float)delta;
		if (EnTolvaPickup)
		{
			GlobalPosition = _anclaTolvaPickup.GlobalPosition;
			Velocity = Vector3.Zero;
		}
		SincronizarOrbitaCamara3P(dtProc);

		// Agitación cinematográfica y sensación de velocidad/impactos en la tolva de la Pickup
		if (EnTolvaPickup && _camara != null && (_agitacionTolva > 0.01f || _golpeTolva > 0.01f))
		{
			_golpeTolva = Mathf.MoveToward(_golpeTolva, 0.0f, dtProc * 2.2f);
			_faseAgitacionTolva += dtProc * (18.0f + _agitacionTolva * 16.0f);
			float amp = _agitacionTolva * 0.042f + _golpeTolva * 0.145f;
			Vector3 jolt = new Vector3(
				Mathf.Sin(_faseAgitacionTolva * 1.13f) * amp,
				Mathf.Cos(_faseAgitacionTolva * 1.87f) * amp * 0.85f,
				Mathf.Sin(_faseAgitacionTolva * 0.71f) * amp * 0.35f
			);
			_camara.Position += jolt;
			float roll = Mathf.Sin(_faseAgitacionTolva * 0.94f) * (_agitacionTolva * 0.011f + _golpeTolva * 0.038f);
			_camara.Rotation = new Vector3(_pitchCamaraRad + Mathf.Cos(_faseAgitacionTolva * 1.31f) * _golpeTolva * 0.022f, 0.0f, roll);
			if (!ZoomOpticoActivo)
			{
				_camara.Fov = Mathf.Lerp(_camara.Fov, FovNormal + _agitacionTolva * 6.2f + _golpeTolva * 3.8f, Mathf.Clamp(dtProc * 8.0f, 0.0f, 1.0f));
			}
		}
	}

	/// <summary>
	/// Sincroniza posición y rotación orbital de la cámara 3ª persona a velocidad de renderizado (60+ FPS),
	/// evitando cualquier desfase 30 Hz / 60 Hz y eliminando el temblor vertical del avatar al subir/bajar el ratón.
	/// </summary>
	private void SincronizarOrbitaCamara3P(float dt)
	{
		if (_camara == null || !_terceraPersona || _modoDron || EnVehiculo || BinocularesActivos || EnInspectorSandbox || EnModoGeneral || EscondidoEnTanqueAgua || EstaMuerto)
			return;

		Vector3 pivObj;
		float pitchEff;
		if (EnAsiento)
		{
			pivObj = new Vector3(0.42f, 1.15f, 0.25f);
			pitchEff = _pitchCamaraRad;
		}
		else if (AgachadoEfectivo)
		{
			pivObj = new Vector3(0.42f, 0.56f, 0.05f);
			pitchEff = _pitchCamaraRad;
		}
		else
		{
			pivObj = new Vector3(0.48f, 1.54f, 0.0f);
			pitchEff = _pitchCamaraRad;
		}

		if (dt > 0.0f)
		{
			_camPivote3PActual = _camPivote3PActual.Lerp(pivObj, Mathf.Clamp(dt * 18.0f, 0.0f, 1.0f));
			float velDist = (_camDist3PObjetivo < _camDist3PActual) ? 26.0f : 12.0f;
			_camDist3PActual = Mathf.Lerp(_camDist3PActual, _camDist3PObjetivo, Mathf.Clamp(dt * velDist, 0.0f, 1.0f));
		}

		Basis pitchBasis = Basis.FromEuler(new Vector3(pitchEff, 0.0f, 0.0f));
		_camaraPosActualLocal = _camPivote3PActual + pitchBasis.Z * _camDist3PActual;
		_camara.Position = _camaraPosActualLocal;
		_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		ActualizarAudioArmasContinuasJugador(dt);

		if (_cartelSpawnActivo)
		{
			_cartelSpawnTiempo += dt;
			if (_lblCartelSpawnPrompt != null)
			{
				float pulso = 0.58f + 0.42f * Mathf.Abs(Mathf.Sin(_cartelSpawnTiempo * 3.4f));
				_lblCartelSpawnPrompt.Modulate = new Color(1.0f, 1.0f, 1.0f, pulso);
			}
		}

		if (_overlayHumoCamara != null && _gestor != null)
		{
			var camAct = GetViewport()?.GetCamera3D();
			Vector3 pCam = camAct != null ? camAct.GlobalPosition : (GlobalPosition + Vector3.Up * 1.4f);
			float densHumo = _gestor.ObtenerDensidadHumoEnPunto(pCam);
			Color cH = _overlayHumoCamara.Color;
			cH.A = Mathf.Lerp(cH.A, densHumo * 0.88f, Mathf.Clamp(dt * 7.0f, 0.0f, 1.0f));
			_overlayHumoCamara.Color = cH;
		}

		ChatSocialManager.Instancia?.ActualizarPosicionJugador(GlobalPosition);

		if (_visorCambioArmaPc != null && _visorCambioArmaPc.Visible)
		{
			if (EnVehiculo || EnModoGeneral || MenuArmasAbierto || EstaMuerto || _modoDron ||
				AdsMecanicaActiva || MiraOjoDePezActiva ||
				(Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left)))
			{
				_timerVisorArmaPc = 0.0f;
				_visorCambioArmaPc.Visible = false;
			}
			else
			{
				_timerVisorArmaPc -= dt;
				if (_timerVisorArmaPc <= 0.0f)
				{
					_timerVisorArmaPc = 0.0f;
					_visorCambioArmaPc.Visible = false;
				}
				else
				{
					float alpha = _timerVisorArmaPc < 0.42f ? Mathf.Clamp(_timerVisorArmaPc / 0.42f, 0.0f, 1.0f) : 1.0f;
					_visorCambioArmaPc.Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
					_visorCambioArmaPc.QueueRedraw();
				}
			}
		}

		if (EnInspectorSandbox)
		{
			Velocity = Vector3.Zero;
			VozLiveManager.Instancia?.EstablecerPttPresionado(false);
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			return;
		}

		if (ChatAbierto || ControlTvAbierto || DialogoMemeAbierto)
		{
			Velocity = Vector3.Zero;
			VozLiveManager.Instancia?.EstablecerPttPresionado(false);
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (DialogoMemeAbierto && _enfoqueDialogoActivo)
			{
				Vector3 dObj = _objetivoDialogoPos - (GlobalPosition + Vector3.Up * 1.50f);
				float distH = new Vector2(dObj.X, dObj.Z).Length();
				if (distH > 0.15f)
				{
					float targetYaw = Mathf.Atan2(-dObj.X, -dObj.Z);
					Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, targetYaw, Mathf.Clamp(dt * 9.0f, 0.0f, 1.0f)), 0.0f);
					float targetPitch = Mathf.Clamp(Mathf.Atan2(dObj.Y, distH), Mathf.DegToRad(-40.0f), Mathf.DegToRad(40.0f));
					_pitchCamaraRad = Mathf.Lerp(_pitchCamaraRad, targetPitch, Mathf.Clamp(dt * 9.0f, 0.0f, 1.0f));
					if (_camara != null) _camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
				}
				_avatarRig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, _pitchCamaraRad, EstaMuerto);
			}
			return;
		}

		// Voz en vivo Push-to-Talk: [SHIFT] en PC o botón [MIC] en teléfono; [F7] cambia Proximidad 3D <-> Radio Global
		if (!EstaMuerto)
		{
			bool ptt = (!_esMovil && Input.IsActionPressed("hablar_voz")) ||
					   (_tactil != null && _tactil.Activo && _tactil.HablandoMic);
			VozLiveManager.Instancia?.EstablecerPttPresionado(ptt);
			if (!_esMovil && Input.IsActionJustPressed("canal_voz") && VozLiveManager.Instancia != null)
			{
				VozLiveManager.Instancia.AlternarCanalVoz();
				_combate?.MostrarAlerta(VozLiveManager.Instancia.CanalGlobal
					? "VOZ: RADIO GLOBAL [F7] (Mantén SHIFT para hablar)"
					: "VOZ: PROXIMIDAD 3D [F7] (Mantén SHIFT para hablar)", 2.2f);
			}
		}
		else
		{
			VozLiveManager.Instancia?.EstablecerPttPresionado(false);
		}

		if (Input.IsActionJustPressed("ui_cancel"))
		{
			if (BinocularesActivos) EstablecerBinoculares(false);
			else if (EnModoGeneral) _mundo?.ModoGeneral?.Desactivar();
			else if (MenuArmasAbierto) _menuArmas?.EstablecerAbierto(false);
			else Input.MouseMode = Input.MouseModeEnum.Visible;
		}

		if (EstaMuerto)
		{
			if (_slowMoCorteTimer > 0.0f) { _slowMoCorteTimer = 0.0f; Engine.TimeScale = 1.0; }
			if (_mundo?.ModoGeneral != null && _mundo.ModoGeneral.EstaActivo)
				_mundo.ModoGeneral.DesactivarInmediatoPorMuerte();
			if (_capaHud != null && !_capaHud.Visible)
				_capaHud.Visible = true;
			if (!SistemaMisiones.EnModoMision && _panelMuerte != null && !_panelMuerte.Visible)
			{
				_panelMuerte.ZIndex = 300;
				_panelMuerte.Visible = true;
			}
			CancelarGrapple();
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (!SistemaMisiones.EnModoMision && Input.IsActionJustPressed("saltar")) Reaparecer();
			return;
		}

		// Temporizador Slow-Mo del Combo Especial "TORMENTA DE CORTES" (en tiempo real independiente de TimeScale)
		if (_slowMoCorteTimer > 0.0f)
		{
			float dtReal = dt / Mathf.Max(0.15f, (float)Engine.TimeScale);
			_slowMoCorteTimer -= dtReal;
			if (_slowMoCorteTimer <= 0.0f)
			{
				_slowMoCorteTimer = 0.0f;
				if (_francoBulletTimeRestante <= 0.0f) Engine.TimeScale = 1.0;
			}
		}
		if (_timerRachaCorteAereo > 0.0f)
		{
			_timerRachaCorteAereo -= dt;
			if (_timerRachaCorteAereo <= 0.0f) _rachaCorteAereo = 0;
		}
		if (_timerForzadoPalanca > 0.0f)
		{
			_timerForzadoPalanca -= dt;
			if (_timerForzadoPalanca <= 0.0f)
			{
				FinalizarForzadoPalanca();
			}
		}

		// Controles tácticos globales: [X] Pulso de Sonar, [I] Visión Nocturna (NVG). (Satélite ahora es arma [7] en PC y botón SAT en móvil)
		if (Input.IsActionJustPressed("pulso_sonar")) ActivarSonarMovil();
		if (Input.IsActionJustPressed("vision_nocturna")) AlternarVisionNocturnaMovil();

		ActualizarVisionNocturna(dt);

		// Mientras el Modo General Satélite o los Binoculares están activos, oculta el HUD táctico de calle
		bool satActivo = EnModoGeneral;
		bool ocultarHudPorOptica = satActivo || BinocularesActivos;
		if (_capaHud != null && _capaHud.Visible == ocultarHudPorOptica)
		{
			_capaHud.Visible = !ocultarHudPorOptica;
		}
		if (!_esMovil && !satActivo && !ModoMisionParkour)
		{
			if (Input.IsActionJustPressed("alternar_binoculares"))
			{
				EstablecerBinoculares(!BinocularesActivos);
			}
			if (Input.IsActionJustPressed("simular_paso_iss"))
			{
				_mundo?.Iss?.ActivarPasoSimulado();
			}
		}
		if (satActivo)
		{
			if (!_esMovil)
			{
				if (Input.IsActionJustPressed("siguiente_arma")) { _mundo?.ModoGeneral?.Desactivar(); SeleccionarArma(ArmaTipo.M16A2); }
			}
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			return;
		}

		// Regeneración táctica de salud tras 5s cubierto (bloqueada si requiere atención en Enfermería)
		if (_cooldownAlertaFuego > 0.0f) _cooldownAlertaFuego -= dt;
		if (_cooldownTropiezo > 0.0f) _cooldownTropiezo -= dt;
		if (_cooldownAudioQuemadura > 0.0f) _cooldownAudioQuemadura -= dt;

		// Exposición térmica real a incendios al caminar/pararse cerca o dentro de llamas
		if (!EnVehiculo && !_modoDron && _gestor != null)
		{
			float calorPie = _gestor.EvaluarCalorEnPunto(GlobalPosition + Vector3.Up * 0.85f, out Vector3 oriFuego, out string fuenteFuego);
			if (calorPie > 0.08f)
			{
				AplicarCalorFuego(calorPie, dt, oriFuego, fuenteFuego);
				if (EstaMuerto) return;
			}
			else
			{
				_tiempoEnFuego = Mathf.MoveToward(_tiempoEnFuego, 0.0f, dt * 0.85f);
				if (!RequiereEnfermeria) _danoQuemaduraAcum = Mathf.MoveToward(_danoQuemaduraAcum, 0.0f, dt * 2.5f);
			}
		}

		// Cuenta regresiva activa de Enfermería (corre a pie o en vehículo — si llega a 0.0s mueres)
		if (RequiereEnfermeria && !ModoSandbox)
		{
			_tiempoEnfermeria -= dt;
			if (_tiempoEnfermeria <= 0.0f)
			{
				Morir($"No llegaste a Enfermería a tiempo ({_motivoEnfermeria})");
				return;
			}
			ActualizarBannerEnfermeria();
		}
		else if (_panelEnfermeria != null && _panelEnfermeria.Visible)
		{
			_panelEnfermeria.Visible = false;
		}

		_tiempoSinDano += dt;
		// Regeneración natural MUY lenta y con tope estricto en 35 HP (arriba de 35 HP toca usar Botiquín, Bebida o Hospital!)
		if (!RequiereEnfermeria && _tiempoSinDano > 6.0f && Salud > 0.0f && Salud < 35.0f)
		{
			Salud = Mathf.Min(35.0f, Salud + 3.5f * dt);
		}

		if (_kfHitsEnergiaTimer > 0.0f)
		{
			_kfHitsEnergiaTimer -= dt;
			if (_kfHitsEnergiaTimer <= 0.0f) _kfHitsSeguidosEnergia = 0;
		}

		// Verificación cada 1.0s del reloj real UTC de 24 horas de la factura del Hospital (corre incluso con el juego cerrado!)
		if (EnMundoAbiertoEconomia)
		{
			_acumCheckDeuda24h += dt;
			if (_acumCheckDeuda24h >= 1.0f)
			{
				_acumCheckDeuda24h = 0.0f;
				if (Sector5SaveManager.EvaluarVencimientoDeuda24h(out bool pagoAutoTick, out _, out bool embargoTick, out string msgTick))
				{
					if (embargoTick) EjecutarEmbargoHospital24h(msgTick);
					else if (pagoAutoTick) _combate?.MostrarAlerta(msgTick, 4.5f);
				}
				ActualizarPanelEconomiaHud();
			}
		}

		// Desvanecer vignette de daño y quemadura térmica
		if (_flashDano > 0.0f)
		{
			_flashDano = Mathf.MoveToward(_flashDano, 0.0f, dt * 1.6f);
		}
		if (_flashFuego > 0.0f)
		{
			_flashFuego = Mathf.MoveToward(_flashFuego, 0.0f, dt * 1.35f);
		}
		if (_vignetteDano != null)
		{
			float pulsoBajo = Salud < 30.0f ? (0.18f + 0.08f * Mathf.Sin((float)Time.GetTicksMsec() * 0.01f)) : 0.0f;
			float pulsoEnf = RequiereEnfermeria
				? (0.12f + 0.10f * Mathf.Abs(Mathf.Sin((float)Time.GetTicksMsec() * (_tiempoEnfermeria < 12.0f ? 0.012f : 0.005f))))
				: 0.0f;
			float alphaRojo = Mathf.Max(_flashDano * 0.45f, Mathf.Max(pulsoBajo, pulsoEnf));
			float alphaFuego = _flashFuego * 0.42f;
			if (alphaFuego >= alphaRojo && alphaFuego > 0.01f)
			{
				_vignetteDano.Color = new Color(1.0f, 0.34f, 0.04f, alphaFuego);
			}
			else
			{
				_vignetteDano.Color = new Color(0.85f, 0.04f, 0.04f, alphaRojo);
			}
		}

		if (_esMovil && Input.IsActionJustPressed("alternar_hud"))
		{
			AlternarHud();
		}
		if (Input.IsActionJustPressed("interactuar_vehiculo"))
		{
			_corotoCapturadoAlPresionarE = null;
			if (!EnVehiculo && !EscondidoEnTanqueAgua && !CargandoObjeto)
			{
				var corMira = BuscarCorotoLivianoEnMira();
				if (corMira != null)
				{
					_corotoCapturadoAlPresionarE = corMira;
					_manteniendoE = true;
					_tiempoManteniendoE = 0.0f;
					_eHoldConsumido = false;
				}
				else
				{
					_manteniendoE = false;
					InteractuarMovil();
				}
			}
			else
			{
				_manteniendoE = false;
				InteractuarMovil();
			}
		}
		if (_manteniendoE)
		{
			if (Input.IsActionPressed("interactuar_vehiculo"))
			{
				_tiempoManteniendoE += dt;
				if (!_eHoldConsumido && _tiempoManteniendoE >= 0.35f)
				{
					_eHoldConsumido = true;
					_manteniendoE = false;
					var corLiv = BuscarCorotoLivianoEnMira() ?? _corotoCapturadoAlPresionarE;
					_corotoCapturadoAlPresionarE = null;
					if (corLiv != null && GodotObject.IsInstanceValid(corLiv) && !corLiv.Destruido)
					{
						IntentarGuardarCorotoEnMochila(corLiv);
					}
				}
			}
			else
			{
				_manteniendoE = false;
				if (!_eHoldConsumido)
				{
					InteractuarMovil();
				}
				_corotoCapturadoAlPresionarE = null;
			}
		}
		if (_cooldownPostSalidaVehiculo > 0.0f)
		{
			_cooldownPostSalidaVehiculo = Mathf.Max(0.0f, _cooldownPostSalidaVehiculo - dt);
			Velocity = Vector3.Zero;
			ActualizarAnimacionArmaYCamara(dt, Vector2.Zero);
			ActualizarAvatarYRed(dt, delta, Vector2.Zero, false);
			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}
		if (Input.IsActionJustPressed("llamar_tanque") && !EnVehiculo && !ModoMisionFranco && !ModoMisionParkour && !ModoColisionAr)
		{
			LlamarTanqueMovil();
		}
		if (Input.IsActionJustPressed("llamar_moto") && !EnVehiculo && !ModoMisionFranco && !ModoMisionParkour && !ModoColisionAr)
		{
			LlamarMotoMovil();
		}
		if (Input.IsActionJustPressed("alternar_clima") && _mundo?.Clima != null && !ClimaBloqueadoPorMision && !ModoColisionAr)
		{
			AlternarClimaMovil();
		}
		if (Input.IsActionJustPressed("alternar_mapa") && !ModoMisionFranco && !ModoMisionParkour && !ModoColisionAr)
		{
			if (_radar != null && !_radar.MapaGrandeAbierto)
			{
				_menuArmas?.EstablecerAbierto(false);
				_menuMochila?.EstablecerAbierto(false);
			}
			_radar?.AlternarMapaGrande();
			ActualizarVisibilidadHudGeneral();
		}
		if (!EnVehiculo && !EscondidoEnTanqueAgua && !ModoMisionFranco && !ModoMisionParkour && !ModoColisionAr && Input.IsActionJustPressed("alternar_mochila")) AlternarMochilaMovil();
		if (!_esMovil && !EnVehiculo && !ArmasBloqueadasPorMision && !ModoMisionParkour && Input.IsActionJustPressed("menu_armas")) AlternarMenuArmasMovil();
		if (Input.IsActionJustPressed("alternar_marcadores") && _marcadores != null)
		{
			bool nuevoEstado = !_marcadores.MostrarMarcadores;
			_marcadores.EstablecerVisibilidad(nuevoEstado);
			ActualizarVisibilidadHudGeneral();
			_combate?.MostrarAlerta(nuevoEstado ? "ETIQUETAS ACTIVADAS [L]" : "ETIQUETAS OCULTAS [L]", 1.8f);
		}
		if (Input.IsActionJustPressed("alternar_sombras"))
		{
			AplicarCalidadGrafica(_graficos.NivelActual + 1, mostrarAlerta: true, guardar: true);
		}
		if (!EnVehiculo && Input.IsActionJustPressed("alternar_linterna"))
		{
			_linternaModo = (_linternaModo + 1) % 3;
			string lblL = _linternaModo == 0 ? "AUTO" : (_linternaModo == 1 ? "ENCENDIDA" : "APAGADA");
			_combate?.MostrarAlerta($"LINTERNA DE CABECERA: {lblL} [Z]", 1.8f);
		}
		if (!EnVehiculo && !_modoDron && Input.IsActionJustPressed("camara_vehiculo"))
		{
			AlternarPerspectivaMovil();
		}
		if (Input.IsActionJustPressed("menu_sala"))
		{
			VolverALobbyMovil();
			return;
		}
		ActualizarLinternaAvatar();

		// Mantener presionado (-) / (+) expande o contrae el zoom suavemente en cualquier modo
		if (!_esMovil)
		{
			float zIn = Input.IsActionPressed("zoom_acercar") ? -1.0f : 0.0f;
			float zOut = Input.IsActionPressed("zoom_alejar") ? 1.0f : 0.0f;
			float zDir = zIn + zOut;
			if (Mathf.Abs(zDir) > 0.01f)
			{
				AjustarZoomUniversal(zDir * 48.0f * dt);
			}
		}

		// Flechas del teclado rotan la cámara suavemente (respaldo completo por si falla el ratón, en pie/dron/tanque/moto)
		float camX = Input.GetAxis("cam_izquierda", "cam_derecha");
		float camY = Input.GetAxis("cam_arriba", "cam_abajo");
		if (Mathf.Abs(camX) > 0.01f || Mathf.Abs(camY) > 0.01f)
		{
			float fZoom = ObtenerFactorSensibilidadZoom();
			float dYaw = camX * 2.05f * fZoom * dt;
			float dPitch = camY * 1.65f * fZoom * dt;
			if (EnTanque)
			{
				_tanqueActual.RotarCamara(new Vector2(dYaw, dPitch), 1.0f);
			}
			else if (EnPickupTorreta)
			{
				_pickupTorretaActual.RotarTorreta(new Vector2(dYaw, dPitch), 1.0f);
			}
			else if (EnMoto)
			{
				_motoActual.RotarCamara(new Vector2(dYaw, dPitch), 1.0f);
			}
			else if (EnVehiculoUrbano)
			{
				_vehiculoActual.RotarCamara(new Vector2(dYaw, dPitch), 1.0f);
			}
			else if (EnMiniTanque)
			{
				_miniTanqueActual.RotarCamara(new Vector2(dYaw, dPitch), 1.0f);
			}
			else if (_camara != null)
			{
				RotateY(-dYaw);
				_pitchCamaraRad = Mathf.Clamp(_pitchCamaraRad - dPitch, Mathf.DegToRad(-85.0f), Mathf.DegToRad(85.0f));
				_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			}
		}

		Vector2 inputDir = Input.GetVector("mover_izquierda", "mover_derecha", "mover_adelante", "mover_atras");
		if (_tactil != null && _tactil.Activo && _tactil.Movimiento.LengthSquared() > 0.01f)
		{
			inputDir = _tactil.Movimiento;
		}
		EntradaLateralTolva = EnTolvaPickup ? Mathf.Clamp(inputDir.X, -1.0f, 1.0f) : 0.0f;
		bool corriendo = Input.IsActionPressed("correr") || (_tactil != null && _tactil.TurboTanque);

		// En vehículo, asiento, tanque de agua o dron el avatar descansa físicamente y recupera estamina
		if (EnVehiculo || EnAsiento || _modoDron || EscondidoEnTanqueAgua)
		{
			RecuperarEstaminaDescanso(dt, caminando: false);
		}
		else if (!_esMovil && !ModoColisionAr && Input.IsActionJustPressed("prone"))
		{
			AlternarProne();
		}
		else if (!_esMovil && !ModoColisionAr && Input.IsActionJustPressed("alternar_trote"))
		{
			if (EnProne) EstablecerProne(false, silencioso: true);
			if (_sinArmaCasual)
			{
				_modoMarchaPc = _modoMarchaPc switch
				{
					ModoMarchaPie.Caminar => ModoMarchaPie.Trote,
					ModoMarchaPie.Trote => ModoMarchaPie.Correr,
					_ => ModoMarchaPie.Caminar
				};
				AplicarEstadoModoCasual();
				string msgCasual = _modoMarchaPc switch
				{
					ModoMarchaPie.Trote => "MODO CASUAL [C] — Trotando sin armas",
					ModoMarchaPie.Correr => "MODO CASUAL [C] — Corriendo sin armas",
					_ => "MODO CASUAL [C] — Caminando sin armas"
				};
				_combate?.MostrarAlerta(msgCasual, 2.2f);
			}
			else
			{
				if (_modoMarchaPc == ModoMarchaPie.Correr)
				{
					_sinArmaCasual = true;
					_modoMarchaPc = ModoMarchaPie.Caminar;
					AplicarEstadoModoCasual();
					_combate?.MostrarAlerta("MODO CASUAL [C] — Arma guardada (camina, trota o corre libre)", 2.2f);
				}
				else
				{
					_modoMarchaPc = _modoMarchaPc switch
					{
						ModoMarchaPie.Caminar => ModoMarchaPie.Trote,
						_ => ModoMarchaPie.Correr
					};
					AplicarEstadoModoCasual();
					string msgMarcha = _modoMarchaPc switch
					{
						ModoMarchaPie.Trote => "MODO TROTE [C] — Ritmo intermedio",
						_ => "MODO CORRER [C] — Velocidad máxima"
					};
					_combate?.MostrarAlerta(msgMarcha, 2.2f);
				}
			}
		}

		bool frenandoVeh = (_tactil != null && _tactil.Activo && _tactil.FrenandoVehiculo) ||
						   (!_esMovil && Input.IsActionPressed("saltar"));

		if (EnAsiento)
		{
			_tiempoSentado += dt;
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (_asientoActual == null || !GodotObject.IsInstanceValid(_asientoActual) || !_asientoActual.IsInsideTree())
			{
				LevantarseDeAsiento();
				return;
			}
			if (Input.IsActionJustPressed("saltar") || (_tiempoSentado > 0.42f && inputDir.LengthSquared() > 0.35f))
			{
				LevantarseDeAsiento();
				return;
			}
			GlobalPosition = _posAnclaAsiento;
			Velocity = Vector3.Zero;
			// Permitir girar vista libremente ±105° respecto al sofá para mirar el TV o a los amigos al lado
			float deltaYaw = Mathf.Wrap(Rotation.Y - _yawBaseAsiento, -Mathf.Pi, Mathf.Pi);
			float clampedDelta = Mathf.Clamp(deltaYaw, -1.85f, 1.85f);
			if (Mathf.Abs(clampedDelta - deltaYaw) > 0.001f)
			{
				Rotation = new Vector3(0.0f, _yawBaseAsiento + clampedDelta, 0.0f);
			}
			ActualizarAnimacionArmaYCamara(dt, Vector2.Zero);
			ActualizarAvatarYRed(dt, delta, Vector2.Zero, false);
			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EscondidoEnTanqueAgua)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (_mundo?.Ambientacion == null || !_mundo.Ambientacion.TanqueTechoSigueIntacto(_tanqueAguaOcultoIdx, out _tanqueAguaBasePos, out _tanqueAguaEscala, out _tanqueAguaEdificioId))
			{
				SalirDeTanqueAgua(porDestruccion: true);
				return;
			}
			if (Input.IsActionJustPressed("saltar"))
			{
				SalirDeTanqueAgua();
				return;
			}
			GlobalPosition = _tanqueAguaBasePos + Vector3.Up * (0.25f * _tanqueAguaEscala);
			Velocity = Vector3.Zero;
			if (_camara != null)
			{
				_camara.TopLevel = false;
				_camara.Position = new Vector3(0.0f, 1.32f * _tanqueAguaEscala, 0.0f);
			}
			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EnTanque)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (Input.IsActionJustPressed("alternar_escotilla")) _tanqueActual.AlternarEscotilla();
			if (Input.IsActionJustPressed("alternar_barreminas")) _tanqueActual.AlternarBarreminas();
			if (Input.IsActionJustPressed("camara_vehiculo"))
			{
				_tanqueActual.AlternarCamara();
			}
			bool dispCanon = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left)) ||
							 (_tactil != null && _tactil.Activo && (_tactil.Disparando || _tactil.ConsumirDisparoCanonPendiente()));
			bool dispMg = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Right)) ||
						  (_tactil != null && _tactil.Activo && (_tactil.DisparandoSecundario || _tactil.ConsumirDisparoMgPendiente()));

			_tanqueActual.ProcesarEntradaConductor(inputDir, corriendo, dispCanon, dispMg, dt, frenandoVeh);
			if (!EnTanque) return;
			GlobalPosition = _tanqueActual.GlobalPosition + Vector3.Up * 2.2f;
			ActualizarSacudidaCamaraTanque(dt);

			_acumHud += delta;
			if (_acumHud >= 0.08)
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EnMoto)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (Input.IsActionJustPressed("camara_vehiculo"))
			{
				_motoActual.AlternarCamara();
			}
			bool dispMoto = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left)) ||
							(_tactil != null && _tactil.Activo && (_tactil.Disparando || _tactil.ConsumirDisparoCanonPendiente()));
			bool granMoto = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Right)) ||
							(_tactil != null && _tactil.Activo && (_tactil.DisparandoSecundario || _tactil.ConsumirDisparoMgPendiente()));

			_motoActual.ProcesarEntradaConductor(inputDir, corriendo, dispMoto, granMoto, dt, frenandoVeh);
			if (!EnMoto) return;
			GlobalPosition = _motoActual.GlobalPosition + Vector3.Up * 1.45f;
			ActualizarSacudidaCamaraTanque(dt);

			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EnPickupTorreta)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			bool dispM2 = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left)) ||
						  (_tactil != null && _tactil.Activo && (_tactil.Disparando || _tactil.ConsumirDisparoCanonPendiente()));
			_pickupTorretaActual.ProcesarEntradaConductor(inputDir, corriendo, dispM2, dt, frenandoVeh);
			if (!EnPickupTorreta) return;
			GlobalPosition = _pickupTorretaActual.GlobalPosition + Vector3.Up * 1.4f;
			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EnMiniTanque)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (Input.IsActionJustPressed("camara_vehiculo"))
			{
				_miniTanqueActual.AlternarCamara();
			}
			bool dispPuma = (Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left)) ||
							(_tactil != null && _tactil.Activo && (_tactil.Disparando || _tactil.ConsumirDisparoCanonPendiente()));
			_miniTanqueActual.ProcesarEntradaConductor(inputDir, corriendo, dispPuma, dt, frenandoVeh);
			if (!EnMiniTanque) return;
			GlobalPosition = _miniTanqueActual.GlobalPosition + Vector3.Up * 1.65f;
			ActualizarSacudidaCamaraTanque(dt);
			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (EnVehiculoUrbano)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			if (Input.IsActionJustPressed("camara_vehiculo"))
			{
				_vehiculoActual.AlternarCamara();
			}
			if (SistemaMisiones.EnModoCarreras && Input.IsActionJustPressed("recargar"))
			{
				_mundo?.DirectorCarrera?.RecolocarJugadorEnPista();
			}
			bool clicBocina = !SistemaMisiones.EnModoCarreras && Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left);
			if (Input.IsActionJustPressed("bocina_vehiculo") || clicBocina)
			{
				_vehiculoActual.TocarBocina();
			}
			if (_vehiculoActual.EsSuperdeportivo)
			{
				bool frenoPieVeh = (!_esMovil && Input.IsActionPressed("freno_pie_vehiculo")) ||
								   (_tactil != null && _tactil.Activo && _tactil.FrenandoVehiculo);
				bool driftManoVeh = (!_esMovil && Input.IsActionPressed("saltar")) ||
									(_tactil != null && _tactil.Activo && _tactil.DrifteandoVehiculo);
				_vehiculoActual.ProcesarEntradaConductor(inputDir, corriendo, driftManoVeh, dt, frenoPie: frenoPieVeh);
			}
			else
			{
				_vehiculoActual.ProcesarEntradaConductor(inputDir, corriendo, frenandoVeh, dt);
			}
			if (!EnVehiculoUrbano) return;
			GlobalPosition = _vehiculoActual.GlobalPosition + Vector3.Up * (_vehiculoActual.EsAutobus ? 2.1f : 1.35f);

			_acumHud += delta;
			if (_acumHud >= (_esMovil ? 0.16 : 0.08))
			{
				_acumHud = 0.0;
				ActualizarHud();
			}
			ActualizarTelemetria(delta);
			return;
		}

		if (!BinocularesActivos && !ModoMisionFranco && !ModoMisionParkour && !ModoColisionAr && Input.IsActionJustPressed("alternar_dron"))
		{
			if (EnProne) EstablecerProne(false, silencioso: true);
			_modoDron = !_modoDron;
			Velocity = Vector3.Zero;
			AplicarModoPerspectiva();
			if (_modoDron)
			{
				_combate?.MostrarAlerta("DRON FPV ACTIVO — [8] Subir | [2] Bajar | [Q] Turbo | [F] Salir", 2.8f);
			}
		}

		if (!_esMovil && !_modoDron && !BinocularesActivos && (!ArmasBloqueadasPorMision || ModoMisionParkour) && !ModoMisionFranco && Input.IsActionJustPressed("alternar_fight"))
		{
			AlternarModoFight();
		}
		if (!_esMovil && !_modoDron && !BinocularesActivos && !ArmasBloqueadasPorMision && !ModoMisionFranco && !ModoMisionParkour && Input.IsActionJustPressed("kf_katana"))
		{
			AlternarKatanaFight();
		}

		if (ModoMisionParkour && Input.IsActionJustPressed("recargar"))
		{
			_mundo?.DirectorParkour?.RecolocarJugadorEnCheckpoint();
		}

		if (!BinocularesActivos && !ArmasBloqueadasPorMision && Input.IsActionJustPressed("siguiente_arma")) SiguienteArmaMovil();
		if (!BinocularesActivos && !ArmasBloqueadasPorMision && Input.IsActionJustPressed("anterior_arma")) AnteriorArmaMovil();

		// Recarga manual (R)
		if (!EnModoCasual && !EnModoKungFu && !BinocularesActivos && Input.IsActionJustPressed("recargar") && _tiempoRecarga <= 0.0f)
		{
			if ((_armaActual == ArmaTipo.M16A2 || _armaActual == ArmaTipo.DualSmgs) && _balasCargador < CapacidadCargadorActual)
			{
				IniciarRecarga();
			}
			else if (_armaActual == ArmaTipo.DualDesertEagle || _armaActual == ArmaTipo.Sniper50Cal ||
					 _armaActual == ArmaTipo.Minigun || _armaActual == ArmaTipo.Flamethrower || _armaActual == ArmaTipo.TwinDshk)
			{
				IniciarRecarga();
			}
			else if (_armaActual == ArmaTipo.Revolver)
			{
				_tiempoRecarga = Sector5SaveManager.TieneCargadorExtActivo((int)ArmaTipo.Revolver) ? 1.05f : 1.35f;
				_gestor?.Audio?.ReproducirRecargaArma((int)_armaActual);
				_avatarRig?.ReproducirRecarga();
				_combate?.MostrarAlerta("RECARGANDO TAMBOR .44 MAGNUM...", 1.3f);
			}
		}
		if (_tiempoRecarga > 0.0f)
		{
			_tiempoRecarga -= dt;
			if (_tiempoRecarga <= 0.0f)
			{
				_balasCargador = CapacidadCargadorActual;
				_balasCintaDshk = CapacidadCintaDshk;
				_avatarRig?.EstablecerMunicionTwinDshk(1.0f);
			}
		}

		// Waypoints F1..F3 y Radio Trance F4..F5
		if (!ModoMisionParkour && Input.IsActionJustPressed("wp_1")) IrAWaypoint(0);
		if (!ModoMisionParkour && Input.IsActionJustPressed("wp_2")) IrAWaypoint(1);
		if (!ModoMisionParkour && Input.IsActionJustPressed("wp_3")) IrAWaypoint(2);
		if (Input.IsActionJustPressed("radio_siguiente")) CiclarRadioTranceMovil();
		if (Input.IsActionJustPressed("radio_apagar"))
		{
			RadioTranceManager.Instancia?.DetenerRadio();
			_combate?.MostrarAlerta("RADIO TRANCE: APAGADA", 1.8f);
			_tactil?.QueueRedraw();
		}

		_cooldownDisparo = Mathf.Max(0.0f, _cooldownDisparo - dt);
		if (_meleeComboVentana > 0.0f)
		{
			_meleeComboVentana = Mathf.Max(0.0f, _meleeComboVentana - dt);
			if (_meleeComboVentana <= 0.0f) _meleeComboPaso = 0;
		}
		ActualizarKungFu(dt);
		bool bloqueadoPorCargaOMochila = CargandoObjeto || MenuMochilaAbierto || EnModoCasual || ArmasBloqueadasPorMision || (_modoDron && _sinArmaCasual) || EnModoKungFu || BinocularesActivos;
		bool disparandoPc = !bloqueadoPorCargaOMochila && Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left);
		bool disparandoMovil = !bloqueadoPorCargaOMochila && _tactil != null && _tactil.Activo && _tactil.Disparando;
		if (disparandoPc && EsArmaContinua(_armaActual) &&
			_cooldownDisparo <= 0.0f &&
			_tiempoRecarga <= 0.0f)
		{
			DispararArmaActual();
		}
		else if (disparandoMovil && !_modoDron && _cooldownDisparo <= 0.0f)
		{
			if (_armaActual == ArmaTipo.Satelite)
			{
				// Designador orbital: solo se abre con toque simple, nunca en bucle auto
			}
			else if (_armaActual == ArmaTipo.GrappleGun)
			{
				if (!_grappleActivo && _tiempoRecarga <= 0.0f) DispararArmaActual();
			}
			else if (_armaActual == ArmaTipo.Rpg)
			{
				IntentarDispararRpg();
			}
			else if (_armaActual == ArmaTipo.Atgm)
			{
				IntentarDispararAtgm();
			}
			else if (_armaActual == ArmaTipo.C4)
			{
				IntentarPlantarC4();
			}
			else if (_armaActual == ArmaTipo.Granada)
			{
				IntentarLanzarGranada(esAntitanque: false);
			}
			else if (_armaActual == ArmaTipo.GranadaAt)
			{
				IntentarLanzarGranada(esAntitanque: true);
			}
			else if (_armaActual == ArmaTipo.GranadaHumo)
			{
				IntentarLanzarGranada(esAntitanque: false, esHumo: true);
			}
			else if (_tiempoRecarga <= 0.0f)
			{
				DispararArmaActual();
			}
		}
		else if (disparandoMovil && _modoDron && _cooldownDisparo <= 0.0f)
		{
			DispararUnTiroMovil();
		}

		if (EnTolvaPickup)
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			GlobalPosition = _anclaTolvaPickup.GlobalPosition;
			Velocity = Vector3.Zero;
		}
		else if (_modoDron) ProcesarModoDron(inputDir, corriendo, dt);
		else
		{
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
			ProcesarModoCaminar(inputDir, corriendo, dt);
		}

		if (!_modoDron && !EnTolvaPickup && !EnVehiculo)
		{
			Vector3 pg = GlobalPosition;
			bool posInvalida = !float.IsFinite(pg.X) || !float.IsFinite(pg.Y) || !float.IsFinite(pg.Z)
				|| GlobalPosition.Y < -36.0f
				|| pg.Y > 210.0f
				|| Mathf.Abs(pg.X) > 2200.0f
				|| Mathf.Abs(pg.Z) > 2200.0f;
			if (posInvalida)
			{
				RecuperarDeFueraDeLimites();
			}
			else if (IsOnFloor() && pg.Y > -28.0f && pg.Y < 160.0f && Mathf.Abs(pg.X) < 1800.0f && Mathf.Abs(pg.Z) < 1800.0f)
			{
				_ultimaPosSeguraPie = pg;
				_tienePosSeguraPie = true;
			}
		}

		ActualizarAnimacionArmaYCamara(dt, inputDir);
		ActualizarObjetoCargado(dt, inputDir);
		ProcesarAccionesAnimadasPendientes(dt);
		ActualizarAvatarYRed(dt, delta, inputDir, corriendo);
		ActualizarSelectorMotoCercana();

		_acumHud += delta;
		if (_acumHud >= (_esMovil ? 0.16 : 0.08))
		{
			_acumHud = 0.0;
			ActualizarHud();
		}

		ActualizarTelemetria(delta);
	}

	private void RecuperarDeFueraDeLimites()
	{
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_tiempoVueloEyeccion = 0.0f;
		CancelarGrapple();
		if (_tienePosSeguraPie && _mundo != null && !_mundo.EstaDentroDeAberturaSuelo(_ultimaPosSeguraPie.X, _ultimaPosSeguraPie.Z, 0.5f))
		{
			GlobalPosition = _ultimaPosSeguraPie + Vector3.Up * 0.45f;
			_combate?.MostrarAlerta("⚠ REUBICADO EN ZONA SEGURA (FUERA DE LÍMITES)", 2.6f);
			return;
		}
		Vector3? calleSeg = _mundo?.BuscarPuntoCalleDespejado(_tienePosSeguraPie ? _ultimaPosSeguraPie : Vector3.Zero, 0.0f, 140.0f, 3.5f);
		if (calleSeg.HasValue)
		{
			Vector3 p = calleSeg.Value;
			p.Y = _mundo.ObtenerAlturaSuelo(p.X, p.Z) + 0.35f;
			GlobalPosition = p;
			_combate?.MostrarAlerta("⚠ REUBICADO EN CALLE SEGURA", 2.6f);
			return;
		}
		SpawnAleatorioTotal();
	}

	private void ActualizarSacudidaCamaraTanque(float dt)
	{
		var camTanque = GetViewport()?.GetCamera3D();
		if (camTanque != null && camTanque != _camara)
		{
			if (_sacudida > 0.001f)
			{
				camTanque.HOffset = (float)GD.RandRange(-1.0, 1.0) * _sacudida * 0.14f;
				camTanque.VOffset = (float)GD.RandRange(-1.0, 1.0) * _sacudida * 0.14f;
				_sacudida = Mathf.MoveToward(_sacudida, 0.0f, dt * 1.9f);
			}
			else
			{
				camTanque.HOffset = 0.0f;
				camTanque.VOffset = 0.0f;
			}
		}
	}

	private ulong _ultimoTelemetriaWallMs = 0;
	private int _tickMira3pMovil = 0;
	private Vector3 _ultimoPuntoMira3p = Vector3.Zero;

	private void ActualizarTelemetria(double delta)
	{
		// Telemetría en vivo al servidor local (cada 4s)
		double fpsNow = Engine.GetFramesPerSecond();
		if (fpsNow > 0 && fpsNow < _minFpsVentana) _minFpsVentana = fpsNow;
		_acumTelemetria += delta;
		if (_acumTelemetria >= 4.0 && _mundo != null)
		{
			ulong nowWallMs = Time.GetTicksMsec();
			double wallDt = _ultimoTelemetriaWallMs > 0 ? (nowWallMs - _ultimoTelemetriaWallMs) / 1000.0 : 4.0;
			_ultimoTelemetriaWallMs = nowWallMs;
			_acumTelemetria = 0.0;
			string calle = _mundo.ObtenerCalleCercana(GlobalPosition, 30.0f);
			string extra = EnTanque ? " | Veh=T-72" : (EnPickupTorreta ? " | Veh=PICKUP_M2" : (EnMiniTanque ? " | Veh=PUMA" : (EnMoto ? " | Veh=MOTO" : (EnVehiculoUrbano ? (_vehiculoActual.EsAutobus ? " | Veh=BUS" : " | Veh=AUTO") : ""))));
			double dc = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
			double prims = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
			double objs = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
			double procMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
			double physMs = Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0;
			double physAct = Performance.GetMonitor(Performance.Monitor.Physics3DActiveObjects);
			int actInt = _mundo.Interiores?.InterioresActivosCount ?? 0;
			TelemetriaLive.Info("TELEMETRIA",
				$"FPS={fpsNow:F0} (min={_minFpsVentana:F0}) | WallDt={wallDt:F1}s | DC={dc:F0} Obj={objs:F0} Int={actInt} Prim={prims / 1000.0:F0}k Proc={procMs:F1}ms Phys={physMs:F1}ms PAct={physAct:F0} | " +
				$"Pos=({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1}) | " +
				$"Calle='{(string.IsNullOrEmpty(calle) ? _ultimoWaypoint : calle)}' | Salud={Salud:F0} | " +
				$"Oleada={_combate?.OleadaActual ?? 0} | Hostiles={_combate?.EnemigosVivosCount ?? 0} | " +
				$"Bajas={_combate?.BajasTotales ?? 0} | Derrumbados={_mundo.EdificiosDerrumbados} | Escombros={_gestor?.EscombrosActivos ?? 0}{extra}");
			_minFpsVentana = 999.0;
		}
	}

	public void RotarCamaraTactil(Vector2 rel)
	{
		if (EstaMuerto) return;
		float sensZoom = SensibilidadMouse * 1.4f * ObtenerFactorSensibilidadZoom();
		if (EnTanque)
		{
			_tanqueActual.RotarCamara(rel, sensZoom);
			return;
		}
		if (EnPickupTorreta)
		{
			_pickupTorretaActual.RotarTorreta(rel, sensZoom);
			return;
		}
		if (EnMiniTanque)
		{
			_miniTanqueActual.RotarCamara(rel, sensZoom);
			return;
		}
		if (EnMoto)
		{
			_motoActual.RotarCamara(rel, sensZoom);
			return;
		}
		if (EnVehiculoUrbano)
		{
			_vehiculoActual.RotarCamara(rel, sensZoom);
			return;
		}
		if (_camara == null) return;
		if (EnModoAr)
		{
			// Modo AR híbrido (sentado o de pie): deslizar el dedo suma offset libre sobre el giroscopio (360° sin pelear con el IMU!)
			_arTouchYawOffsetRad = Mathf.Wrap(_arTouchYawOffsetRad - rel.X * sensZoom, -Mathf.Pi, Mathf.Pi);
			_arTouchPitchOffsetRad = Mathf.Clamp(_arTouchPitchOffsetRad - rel.Y * sensZoom, Mathf.DegToRad(-72.0f), Mathf.DegToRad(72.0f));
			RotateY(-rel.X * sensZoom);
			_pitchCamaraRad = Mathf.Clamp(_pitchCamaraRad - rel.Y * sensZoom, Mathf.DegToRad(-78.0f), Mathf.DegToRad(78.0f));
			if (!_terceraPersona) _camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_avatarRig?.ActualizarPitchEnVivo(_pitchCamaraRad);
			SincronizarOrbitaCamara3P(0.0f);
			return;
		}
		RotateY(-rel.X * sensZoom);
		_pitchCamaraRad = Mathf.Clamp(_pitchCamaraRad - rel.Y * sensZoom, Mathf.DegToRad(-85.0f), Mathf.DegToRad(85.0f));
		_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
		_avatarRig?.ActualizarPitchEnVivo(_pitchCamaraRad);
		SincronizarOrbitaCamara3P(0.0f);
	}

	public void AjustarZoomTactil(float deltaDistPx, float viewportHeight)
	{
		if (EstaMuerto) return;
		float deltaFov = -(deltaDistPx / Mathf.Max(300.0f, viewportHeight)) * 115.0f;
		AjustarZoomUniversal(deltaFov);
	}

	public void EntrarEnTanque(TanqueT72 t)
	{
		if (ModoMisionFranco) return;
		if (t == null || t.EsHostil || EnVehiculo) return;
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_modoDron = false;
		_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		if (_camara != null) _camara.Current = false;

		_tanqueActual = t;
		t.Entrar(this);
		_combate?.MostrarAlerta(_esMovil
			? "T-80BVM ACTIVO — Joystick: Conducir | 125mm / MG 12.7 / MIRA"
			: "T-80BVM ACTIVO — [WASD] Conducir | [Clic Izq] 125mm | [Clic Der] 12.7mm | [V] Mira | [E] Salir", 3.8f);
		_tactil?.QueueRedraw();
	}

	public void SalirDelTanque()
	{
		if (!EnTanque) return;
		Vector3 posSalida = _tanqueActual.ObtenerPuntoDesembarque();
		_tanqueActual.Salir();
		_tanqueActual = null;

		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.16f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		_tactil?.QueueRedraw();
	}

	public void EntrarEnMoto(MotoUrbana m)
	{
		if (ModoMisionFranco) return;
		if (m == null || EnVehiculo) return;
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (EnProne) EstablecerProne(false, silencioso: true);
		if (m.Destruida)
		{
			_combate?.MostrarAlerta("ESTA MOTO ESTÁ DESTRUIDA", 2.2f);
			return;
		}
		if (m.Ocupada)
		{
			_combate?.MostrarAlerta("MOTO OCUPADA — Derriba al piloto primero para quitársela", 2.4f);
			return;
		}
		// Termodinámica real: si la moto estuvo en un incendio, el metal hirviendo quema al agarrarla hasta que enfríe
		if (m.DemasiadoCalienteParaSubir)
		{
			float danoQuem = Mathf.Clamp((m.TemperaturaChasis - 110.0f) * 0.14f, 12.0f, 34.0f);
			RecibirDanoQuemadura(danoQuem, m.GlobalPosition, $"agarrar moto hirviendo ({m.TemperaturaChasis:F0}°C)");
			_combate?.MostrarAlerta($"🔥 ¡TE QUEMASTE AL AGARRAR LA MOTO ({m.TemperaturaChasis:F0}°C)! Espera ~{m.SegundosParaEnfriar:F0}s a que enfríe", 3.4f);
			return;
		}
		bool motoAunCaliente = m.EstaSobrecalentada;
		if (motoAunCaliente)
		{
			float danoQuem = Mathf.Clamp((m.TemperaturaChasis - 75.0f) * 0.16f, 5.0f, 16.0f);
			RecibirDanoQuemadura(danoQuem, m.GlobalPosition, $"chasis caliente de la moto ({m.TemperaturaChasis:F0}°C)", silencioso: true);
			if (EstaMuerto) return;
		}

		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_modoDron = false;
		_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		if (_camara != null) _camara.Current = false;

		if (EsMultijugador && RedMultijugador.Instancia != null)
		{
			long miPeer = RedMultijugador.Instancia.Multiplayer?.MultiplayerPeer != null
				? RedMultijugador.Instancia.Multiplayer.GetUniqueId() : 1;
			if (m.MotoNetId <= 0) m.MotoNetId = RedMultijugador.Instancia.GenerarMotoNetId();
			SuscribirEventosMoto(m);

			bool esRobada = m != _motoPropiaActiva;
			if (esRobada)
			{
				// Si teníamos otra moto propia viva estacionada en la calle, guardarla en nuestra flota heredando su salud
				if (_motoPropiaActiva != null && GodotObject.IsInstanceValid(_motoPropiaActiva) && !_motoPropiaActiva.Destruida)
				{
					_flotaMotosReserva.Add(new MotoGuardada
					{
						MotoNetId = _motoPropiaActiva.MotoNetId,
						Salud = _motoPropiaActiva.Salud,
						EnFuego = _motoPropiaActiva.EnFuego,
						Origen = "Propia/Guardada"
					});
					int oldId = _motoPropiaActiva.MotoNetId;
					_mundo?.EliminarMotoDeMundo(_motoPropiaActiva);
					RedMultijugador.Instancia.NotificarRemoverMoto(oldId);
					_motoPropiaActiva = null;
				}
				m.DuenoPeerId = miPeer;
				m.NombreDueno = AvatarCatalog.ObtenerNombreVisibleLocal();
				_motoPropiaActiva = m;
				RedMultijugador.Instancia.NotificarRoboMoto(m.MotoNetId, m.Salud);
			}
			else
			{
				m.DuenoPeerId = miPeer;
			}
		}
		else
		{
			SuscribirEventosMoto(m);
		}

		_motoActual = m;
		_motoActual.MotoImpactada += AlRecibirImpactoMoto;
		m.Entrar(this);
		ActualizarVisibilidadHudGeneral();
		int hpPct = Mathf.RoundToInt(m.SaludPorcentaje * 100.0f);
		string infoFlota = EsMultijugador ? $" | Flota: {TotalMotosFlota}" : "";
		if (motoAunCaliente)
		{
			_combate?.MostrarAlerta($"🔥 ¡MOTO TODAVÍA CALIENTE ({m.TemperaturaChasis:F0}°C)! Te quema hasta enfriar (~{m.SegundosParaEnfriar:F0}s)", 3.5f);
		}
		else
		{
			_combate?.MostrarAlerta(_esMovil
				? $"MOTO AUTOMÁTICA ({hpPct}% HP{infoFlota}) — Conduce directo"
				: $"MOTO AUTOMÁTICA ({hpPct}% HP{infoFlota}) — [WASD] Conducir | [Q] Turbo | [Esp] Freno | [E] Bajar", 3.2f);
		}
		_cajaElegidaAntesDeSubir = false;
		_selectorTransmision?.Ocultar();
		_tactil?.QueueRedraw();
	}

	private void MostrarSelectorTransmisionMoto(MotoUrbana m, string contexto, bool preSubida = false)
	{
		// Transmisión siempre automática: no mostrar selector de caja
		_selectorTransmision?.Ocultar();
	}

	private void ActualizarSelectorMotoCercana()
	{
		// Transmisión siempre automática: sin ventana emergente de caja de cambios
		if (_selectorTransmision != null && _selectorTransmision.VisibleActivo)
		{
			_selectorTransmision.Ocultar();
		}
	}

	public void SubirMarchaMotoMovil()
	{
		if (EnMoto) _motoActual.SubirMarchaOModo();
	}

	public void BajarMarchaMotoMovil()
	{
		if (EnMoto) _motoActual.BajarMarchaOModo();
	}

	private void SuscribirEventosMoto(MotoUrbana m)
	{
		if (m == null) return;
		int key = m.MotoNetId > 0 ? m.MotoNetId : m.GetHashCode();
		if (!_motosSuscritas.Add(key)) return;
		m.MotoDestruida += motoDest =>
		{
			if (_motoPropiaActiva == motoDest)
			{
				_motoPropiaActiva = null;
			}
			_tactil?.QueueRedraw();
		};
	}

	public void SalirDeMoto(bool porDerriboOChoque = false)
	{
		if (!EnMoto) return;
		_selectorTransmision?.Ocultar();
		_motoActual.MotoImpactada -= AlRecibirImpactoMoto;
		Vector3 posSalida = porDerriboOChoque
			? _motoActual.GlobalPosition + Vector3.Up * 1.15f
			: _motoActual.ObtenerPuntoDesembarque();
		_motoActual.Salir();
		_motoPreguntadaPreSubida = _motoActual; // Evita reabrir el selector justo en el instante en que te bajas
		_motoActual = null;

		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.16f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void AlternarCamaraMotoMovil()
	{
		if (EnMoto) _motoActual.AlternarCamara();
	}

	public void EntrarEnVehiculoUrbano(VehiculoUrbano v)
	{
		if (ModoMisionFranco) return;
		if (v == null || EnVehiculo) return;
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_modoDron = false;
		_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);

		_vehiculoActual = v;
		if (_camara != null)
		{
			_camara.TopLevel = true;
			_camara.Current = true;
			v.EstablecerCamara(_camara);
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void SalirDeVehiculoUrbano(bool porDestruccion = false, Vector3? posSalidaForzada = null)
	{
		if (!EnVehiculoUrbano) return;
		if (SistemaMisiones.EnModoCarreras && !porDestruccion)
		{
			_mundo?.DirectorCarrera?.RecolocarJugadorEnPista();
			return;
		}
		var v = _vehiculoActual;
		Vector3 posSalida = posSalidaForzada ?? v.CalcularPuntoSalidaSeguro();
		v.DesmontarJugador();
		_vehiculoActual = null;

		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.16f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Position = new Vector3(0.0f, 1.65f, 0.0f);
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void AlternarCamaraVehiculoUrbanoMovil()
	{
		if (EnVehiculoUrbano) _vehiculoActual.AlternarCamara();
	}

	public void RecolocarAutoCarreraMovil()
	{
		if (SistemaMisiones.EnModoCarreras) _mundo?.DirectorCarrera?.RecolocarJugadorEnPista();
	}

	/// <summary>
	/// [E] / botón USAR: abre-cierra puertas, portones y santamarías, pulsa botones de ascensor,
	/// empuja corotos; si no hay nada interactuable al frente, sube/baja de vehículos.
	/// </summary>
	public void InteractuarMovil()
	{
		if (EstaMuerto || _mundo == null) return;
		if (EscondidoEnTanqueAgua) { SalirDeTanqueAgua(); return; }
		if (EnAsiento)
		{
			// Si está sentado en la sala de Casa #70 y mira hacia el TV (o el asiento tiene Smart TV asociado), abre el Control Remoto; si no, se levanta
			if (_asientoActual != null && GodotObject.IsInstanceValid(_asientoActual) && _asientoActual.TvAsociado != null && _asientoActual.TvAsociado.PermiteControlRemoto)
			{
				var cam = _camara;
				if (cam != null)
				{
					Vector3 toTv = (_asientoActual.TvAsociado.GlobalPosition - cam.GlobalPosition).Normalized();
					float align = (-cam.GlobalTransform.Basis.Z).Dot(toTv);
					if (align > 0.35f)
					{
						_controlTvUi?.Abrir();
						return;
					}
				}
			}
			LevantarseDeAsiento();
			return;
		}
		if (!EnVehiculo && CargandoObjeto)
		{
			if (_objetoCargado.CabeEnMochila && IntentarGuardarObjetoCargadoEnMochila(mostrarAlerta: true))
				return;
			SoltarObjetoSuave();
			return;
		}
		if (!EnVehiculo && _mundo.DirectorApocalipsis != null && _mundo.DirectorApocalipsis.IntentarInteractuarCercano(GlobalPosition)) return;
		if (!EnVehiculo && _mundo.Tactico != null && _mundo.Tactico.IntentarInteractuarPoiCercano(GlobalPosition)) return;
		if (!EnVehiculo && IntentarInteractuarConEntorno()) return;
		AlternarVehiculoMovil();
	}

	private void EntrarEnTanqueAgua(int indiceTanque, Vector3 basePos, float escala, int edificioId)
	{
		if (EnVehiculo || EscondidoEnTanqueAgua || EstaMuerto) return;
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		if (_modoDron)
		{
			_modoDron = false;
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		}

		EscondidoEnTanqueAgua = true;
		_tanqueAguaOcultoIdx = indiceTanque;
		_tanqueAguaBasePos = basePos;
		_tanqueAguaEscala = Mathf.Max(0.75f, escala);
		_tanqueAguaEdificioId = edificioId;

		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);

		GlobalPosition = basePos + Vector3.Up * (0.25f * _tanqueAguaEscala);
		Velocity = Vector3.Zero;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Position = new Vector3(0.0f, 1.32f * _tanqueAguaEscala, 0.0f);
			_camara.Near = 0.08f;
			_camara.Current = true;
		}
		ActualizarVisibilidadHudGeneral();
		// Revisar si este pipote azul de azotea escondía un Botiquín de 1ros Auxilios (carga automática a Mochila!)
		if (_mundo?.Ambientacion != null && _mundo.Ambientacion.TanqueTieneBotiquinOculto(indiceTanque))
		{
			if (AgregarBotiquinDirectoAMochila("PIPOTE AZUL DE AZOTEA"))
			{
				_mundo.Ambientacion.ConsumirBotiquinDeTanque(indiceTanque);
			}
		}
		else
		{
			_combate?.MostrarAlerta("💧 ESCONDIDO EN TANQUE DE AGUA (INVISIBLE A FRANCOTIRADORES) — [E / Espacio] Salir", 3.4f);
		}
		_tactil?.QueueRedraw();
	}

	public void SalirDeTanqueAgua(bool porDestruccion = false)
	{
		if (!EscondidoEnTanqueAgua) return;
		Vector3 basePos = _tanqueAguaBasePos;
		float esc = Mathf.Max(0.75f, _tanqueAguaEscala);
		int edId = _tanqueAguaEdificioId;

		EscondidoEnTanqueAgua = false;
		_tanqueAguaOcultoIdx = -1;

		Vector3 posSalida = basePos + Vector3.Up * (1.42f * esc + 0.15f);
		var ed = edId >= 0 ? _mundo?.ObtenerEdificioPorId(edId) : null;
		var space = GetWorld3D()?.DirectSpaceState;
		float radioSalida = 0.65f * esc + 0.62f;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };

		for (int i = 0; i < 8; i++)
		{
			float ang = i * (Mathf.Tau / 8.0f);
			Vector2 off2 = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radioSalida;
			Vector3 cand = new Vector3(basePos.X + off2.X, basePos.Y + 0.9f, basePos.Z + off2.Y);
			if (ed != null && ed.Footprint != null && ed.Footprint.Length >= 3)
			{
				if (!EdificioInterior.PuntoEnPoligono(new Vector2(cand.X, cand.Z), ed.Footprint)) continue;
			}
			if (space != null)
			{
				var qH = PhysicsRayQueryParameters3D.Create(basePos + Vector3.Up * 0.85f, cand);
				qH.CollisionMask = 1;
				qH.Exclude = excl;
				if (space.IntersectRay(qH).Count > 0) continue;

				var qV = PhysicsRayQueryParameters3D.Create(cand + Vector3.Up * 0.6f, cand - Vector3.Up * 2.2f);
				qV.CollisionMask = 1;
				qV.Exclude = excl;
				var hitV = space.IntersectRay(qV);
				if (hitV.Count > 0)
				{
					posSalida = hitV["position"].AsVector3() + Vector3.Up * 0.08f;
					break;
				}
			}
			else
			{
				posSalida = new Vector3(cand.X, basePos.Y + 0.10f, cand.Z);
				break;
			}
		}

		GlobalPosition = posSalida;
		Velocity = porDestruccion ? Vector3.Up * 2.5f : Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.14f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Position = new Vector3(0.0f, 1.65f, 0.0f);
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		if (porDestruccion)
		{
			_combate?.MostrarAlerta("💦 ¡DESTRUYERON EL TANQUE DE AGUA! Saliste expulsado", 2.8f);
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	private void SentarseEnAsiento(AsientoInteractivo asiento)
	{
		if (asiento == null || !GodotObject.IsInstanceValid(asiento) || EnVehiculo || EnAsiento || EscondidoEnTanqueAgua || EstaMuerto) return;
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		if (_modoDron)
		{
			_modoDron = false;
			_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		}

		asiento.ObtenerPlazaMasCercana(GlobalPosition, out Vector3 ancla, out float yawMirar, out Vector3 salida);
		_asientoActual = asiento;
		_posAnclaAsiento = ancla;
		_posSalidaAsiento = salida;
		_yawBaseAsiento = yawMirar;
		_tiempoSentado = 0.0f;
		EnAsiento = true;

		GlobalPosition = ancla;
		Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		_pitchCamaraRad = 0.0f;
		Velocity = Vector3.Zero;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);

		_avatarRig?.EstablecerSentado(true, VozLiveManager.Instancia?.PttActivo ?? false);
		string tipTv = asiento.TvAsociado != null && asiento.TvAsociado.PermiteControlRemoto
			? " — Mira al TV + [E] Control Remoto | [Espacio / WASD] Levantarse"
			: " — [Espacio / WASD / E] Levantarse";
		_combate?.MostrarAlerta($"🛋 SENTADO EN {asiento.NombreDisplay}{tipTv}", 3.6f);
		_tactil?.QueueRedraw();
	}

	public void LevantarseDeAsiento()
	{
		if (!EnAsiento) return;
		EnAsiento = false;
		_asientoActual = null;
		_tiempoSentado = 0.0f;

		GlobalPosition = _posSalidaAsiento + Vector3.Up * 0.06f;
		Velocity = Vector3.Zero;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_avatarRig?.EstablecerSentado(false, false);
		AplicarModoPerspectiva();
		_tactil?.QueueRedraw();
	}

	private float AlcanceRayoInteraccion => _terceraPersona ? 6.4f : 4.4f;

	private bool EstaEnAlcanceInteraccion(Vector3 hitPos, float distCam)
	{
		if (distCam <= 4.3f) return true;
		if (_terceraPersona && distCam <= 6.2f)
		{
			return (GlobalPosition + Vector3.Up * 0.95f).DistanceTo(hitPos) <= 3.15f;
		}
		return false;
	}

	private CorotoReactivo BuscarCorotoAsistidoEnMira(bool soloMochila)
	{
		if (_camara == null || EnVehiculo || EscondidoEnTanqueAgua) return null;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return null;
		Vector3 o = _camara.GlobalPosition;
		Vector3 d = -_camara.GlobalTransform.Basis.Z;
		var excl = new Godot.Collections.Array<Rid> { GetRid() };

		// 1. Rayo central directo (alcance 6.4m en 3ªP, cubre SIEMPRE el aviso del HUD)
		var q = PhysicsRayQueryParameters3D.Create(o, o + d * AlcanceRayoInteraccion);
		q.Exclude = excl;
		var hit = space.IntersectRay(q);
		if (hit.Count > 0 && hit["collider"].Obj is CorotoReactivo corDirecto && !corDirecto.Destruido)
		{
			if (!soloMochila || corDirecto.CabeEnMochila)
			{
				Vector3 hp = hit["position"].AsVector3();
				if (EstaEnAlcanceInteraccion(hp, o.DistanceTo(hp))) return corDirecto;
			}
		}

		// 2. Asistencia de cono/proximidad para objetos diminutos (ej. botellas de vidrio en aceras/suelo en 3ªP)
		Vector3 centroAvatar = GlobalPosition + Vector3.Up * 0.85f;
		var qs = new PhysicsShapeQueryParameters3D
		{
			Shape = new SphereShape3D { Radius = 3.15f },
			Transform = new Transform3D(Basis.Identity, centroAvatar),
			CollideWithBodies = true,
			CollideWithAreas = false,
			CollisionMask = uint.MaxValue,
			Exclude = excl
		};
		var cercanos = space.IntersectShape(qs, 24);
		CorotoReactivo mejor = null;
		float mejorPuntaje = float.MaxValue;
		foreach (var dict in cercanos)
		{
			if (!dict.ContainsKey("collider") || dict["collider"].Obj is not CorotoReactivo c || c.Destruido) continue;
			if (soloMochila && !c.CabeEnMochila) continue;
			if (!soloMochila && !c.EsCargable) continue;
			Vector3 posC = c.GlobalPosition;
			Vector3 aC = posC - o;
			float proj = aC.Dot(d);
			if (proj <= 0.3f || proj > AlcanceRayoInteraccion) continue;
			float distPerp = (aC - d * proj).Length();
			if (distPerp > 0.42f) continue;
			float distJug = centroAvatar.DistanceTo(posC);
			if (distJug > 3.15f) continue;
			float puntaje = distPerp * 2.5f + distJug * 0.35f;
			if (puntaje < mejorPuntaje)
			{
				mejorPuntaje = puntaje;
				mejor = c;
			}
		}
		return mejor;
	}

	private bool IntentarInteractuarConEntorno()
	{
		if (_camara == null) return false;
		var space = GetWorld3D().DirectSpaceState;
		Vector3 o = _camara.GlobalPosition;
		Vector3 d = -_camara.GlobalTransform.Basis.Z;
		var q = PhysicsRayQueryParameters3D.Create(o, o + d * AlcanceRayoInteraccion);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0 && hit["collider"].Obj is Node col && EstaEnAlcanceInteraccion(hit["position"].AsVector3(), o.DistanceTo(hit["position"].AsVector3())))
		{
			if (VehiculoUrbano.ResolverDesdeCollider(col, out int ladoPuertaVeh, out _) is VehiculoUrbano vehInt)
			{
				if (EnMundoAbiertoEconomia && !ModoSandbox && !vehInt.EsAutobus && !vehInt.HasMeta("auto_forzado_jugador"))
				{
					IniciarForzadoConPalanca(vehInt.GlobalPosition + Vector3.Up * 0.9f, vehInt.NombreDisplay, () =>
					{
						if (GodotObject.IsInstanceValid(vehInt) && !vehInt.Destruido)
						{
							vehInt.SetMeta("auto_forzado_jugador", true);
							vehInt.IntentarAbrirPuertaYSubir(this, ladoPuertaVeh);
						}
					});
					return true;
				}
				vehInt.IntentarAbrirPuertaYSubir(this, ladoPuertaVeh);
				return true;
			}

			if (AscensorInteractivo.IntentarResolverBoton(col, out var asc, out var acc, out int piso, out _))
			{
				_combate?.MostrarAlerta(asc.EjecutarAccion(acc, piso), 2.4f);
				return true;
			}

			var tvHit = TvPantallaLive.ResolverDesdeCollider(col);
			if (tvHit != null && tvHit.PermiteControlRemoto)
			{
				_controlTvUi?.Abrir();
				return true;
			}

			var asientoHit = AsientoInteractivo.ResolverDesdeCollider(col);
			if (asientoHit != null)
			{
				SentarseEnAsiento(asientoHit);
				return true;
			}

			var puerta = PuertaInteractiva.ResolverDesdeCollider(col);
			if (puerta != null)
			{
				if (puerta.CerradaConLlave && !puerta.Abierta && EnMundoAbiertoEconomia && !ModoSandbox)
				{
					IniciarForzadoConPalanca(puerta.CentroVanoWorld, puerta.Tipo == TipoPuertaInteractiva.PortonGarajeDoble ? "PORTÓN PRIVADO" : "PUERTA PRIVADA", () =>
					{
						if (GodotObject.IsInstanceValid(puerta))
						{
							puerta.ForzarConPalanca(GlobalPosition, _gestor?.Audio);
							_combate?.MostrarAlerta("🔓 FORZADA CON PALANCA — ACCESO ABIERTO", 1.8f);
						}
					});
					return true;
				}
				puerta.Alternar(GlobalPosition, _gestor?.Audio);
				_combate?.MostrarAlerta(puerta.Abierta ? "ABIERTA" : "CERRADA", 1.1f);
				return true;
			}

			if (_mundo?.HitosCoromoto != null)
			{
				if (_mundo.HitosCoromoto.AccesoRequierePalanca(col) && EnMundoAbiertoEconomia && !ModoSandbox)
				{
					Vector3 hpHito = hit["position"].AsVector3();
					IniciarForzadoConPalanca(hpHito, "ACCESO PRIVADO", () =>
					{
						if (_mundo?.HitosCoromoto != null && _mundo.HitosCoromoto.ForzarAccesoConPalanca(col, out string msgF))
						{
							if (!string.IsNullOrEmpty(msgF)) _combate?.MostrarAlerta(msgF, 1.8f);
						}
					});
					return true;
				}
				if (_mundo.HitosCoromoto.IntentarInteractuarCollider(col, out string msgHito))
				{
					if (!string.IsNullOrEmpty(msgHito)) _combate?.MostrarAlerta(msgHito, 1.4f);
					return true;
				}
			}

			if (col is CorotoReactivo coroto && !coroto.Destruido)
			{
				if (coroto.EsCargable)
				{
					AgarrarCorotoEnMano(coroto);
				}
				else
				{
					coroto.DespertarYEmpujar(d * 7.5f * Mathf.Clamp(coroto.Mass, 4.0f, 30.0f) * 0.25f, hit["position"].AsVector3(), _gestor);
					_combate?.MostrarAlerta($"{coroto.NombreDisplay} ({coroto.Mass:F0} kg) demasiado pesado — empujado", 1.8f);
				}
				return true;
			}

			if (col.HasMeta("is_tanques_techo_ambient") && _mundo?.Ambientacion != null)
			{
				Vector3 hpTanque = hit["position"].AsVector3();
				if (o.DistanceTo(hpTanque) <= 3.8f && _mundo.Ambientacion.BuscarTanqueTechoCercano(hpTanque, 2.2f, out int tIdx, out Vector3 tBase, out float tEsc, out int tEdId))
				{
					EntrarEnTanqueAgua(tIdx, tBase, tEsc, tEdId);
					return true;
				}
			}

			// Si apunta a una fachada estática cercana que aún no se hidrató, hidratarla AL INSTANTE para poder entrar
			if (col.HasMeta("is_building_chunk") && _mundo?.Interiores != null)
			{
				var edHit = _mundo.BuscarEdificioEnPunto(hit["position"].AsVector3(), hit["normal"].AsVector3());
				if (edHit != null && !edHit.Destruido && !edHit.InteriorActivo)
				{
					_mundo.Interiores.HidratarInmediato(edHit.Id);
					var pNueva = _mundo.Interiores.BuscarPuertaCercana(hit["position"].AsVector3(), 4.5f);
					if (pNueva != null)
					{
						if (pNueva.CerradaConLlave && !pNueva.Abierta && EnMundoAbiertoEconomia && !ModoSandbox)
						{
							IniciarForzadoConPalanca(pNueva.CentroVanoWorld, "PUERTA PRIVADA", () =>
							{
								if (GodotObject.IsInstanceValid(pNueva))
								{
									pNueva.ForzarConPalanca(GlobalPosition, _gestor?.Audio);
									_combate?.MostrarAlerta("🔓 FORZADA CON PALANCA — ACCESO ABIERTO", 1.8f);
								}
							});
							return true;
						}
						pNueva.Alternar(GlobalPosition, _gestor?.Audio);
						_combate?.MostrarAlerta(pNueva.Abierta ? "ABIERTA" : "CERRADA", 1.1f);
						return true;
					}
				}
			}
		}

		// Respaldo inteligente para objetos pequeños en mira (botellas de vidrio, botiquines, etc.) aunque la mira se mueva 1px al soltar [E]
		if (!CargandoObjeto)
		{
			CorotoReactivo corRespaldo = (_corotoCapturadoAlPresionarE != null && GodotObject.IsInstanceValid(_corotoCapturadoAlPresionarE) && !_corotoCapturadoAlPresionarE.Destruido && _corotoCapturadoAlPresionarE.EsCargable && (GlobalPosition + Vector3.Up * 0.95f).DistanceTo(_corotoCapturadoAlPresionarE.GlobalPosition) <= 3.30f)
				? _corotoCapturadoAlPresionarE
				: BuscarCorotoAsistidoEnMira(soloMochila: false);
			if (corRespaldo != null)
			{
				AgarrarCorotoEnMano(corRespaldo);
				return true;
			}
		}

		// Respaldo inteligente para móvil y puertas ya abiertas: puerta justo a tu lado (< 2.25m) o dentro de cabina de ascensor
		var puertaCerca = _mundo?.Interiores?.BuscarPuertaCercana(GlobalPosition + Vector3.Up * 1.1f, 2.25f);
		if (puertaCerca != null)
		{
			if (puertaCerca.CerradaConLlave && !puertaCerca.Abierta && EnMundoAbiertoEconomia && !ModoSandbox)
			{
				IniciarForzadoConPalanca(puertaCerca.CentroVanoWorld, "PUERTA PRIVADA", () =>
				{
					if (GodotObject.IsInstanceValid(puertaCerca))
					{
						puertaCerca.ForzarConPalanca(GlobalPosition, _gestor?.Audio);
						_combate?.MostrarAlerta("🔓 FORZADA CON PALANCA — ACCESO ABIERTO", 1.8f);
					}
				});
				return true;
			}
			puertaCerca.Alternar(GlobalPosition, _gestor?.Audio);
			_combate?.MostrarAlerta(puertaCerca.Abierta ? "ABIERTA" : "CERRADA", 1.1f);
			return true;
		}

		var ascDentro = _mundo?.Interiores?.BuscarAscensorConJugadorDentro(GlobalPosition);
		if (ascDentro != null)
		{
			_combate?.MostrarAlerta(ascDentro.EjecutarAccion(AscensorInteractivo.AccionBotonAscensor.ExpresoAzoteaOPb, -1), 2.4f);
			return true;
		}

		// Respaldo de proximidad para meterse en tanque de agua cercano
		if (_mundo?.Ambientacion != null && _mundo.Ambientacion.BuscarTanqueTechoCercano(GlobalPosition + Vector3.Up * 0.8f, 2.35f, out int tIdxProx, out Vector3 tBaseProx, out float tEscProx, out int tEdProx))
		{
			EntrarEnTanqueAgua(tIdxProx, tBaseProx, tEscProx, tEdProx);
			return true;
		}

		return false;
	}

	public void AlternarVehiculoMovil()
	{
		if (EstaMuerto || _mundo == null) return;
		if (EnTolvaPickup || EnPickupTorreta) return;
		if (EnMiniTanque)
		{
			if (!_bloquearSalidaMision && !_miniTanqueActual.EnVolcadura) SalirDeMiniTanque();
			return;
		}
		if (EnTanque) { SalirDelTanque(); return; }
		if (EnMoto) { SalirDeMoto(); return; }
		if (EnVehiculoUrbano) { SalirDeVehiculoUrbano(); return; }

		var puma = _mundo.MiniTanqueActivo;
		if (puma != null && GodotObject.IsInstanceValid(puma) && !puma.Volcado && !puma.EnVolcadura && !puma.Destruido && puma.GlobalPosition.DistanceTo(GlobalPosition) <= 8.5f)
		{
			EntrarEnMiniTanque(puma);
			return;
		}

		var v = _mundo.Vehiculos?.ObtenerVehiculoCercanoParaSubir(GlobalPosition, 4.2f);
		var t = _mundo.ObtenerTanqueCercano(GlobalPosition, 9.0f);
		var m = _mundo.ObtenerMotoCercana(GlobalPosition, 7.5f);

		float dV = v != null ? v.GlobalPosition.DistanceSquaredTo(GlobalPosition) : float.MaxValue;
		float dT = t != null ? t.GlobalPosition.DistanceSquaredTo(GlobalPosition) : float.MaxValue;
		float dM = m != null ? m.GlobalPosition.DistanceSquaredTo(GlobalPosition) : float.MaxValue;

		if (v != null && dV <= dM && dV <= dT) { v.IntentarAbrirPuertaYSubir(this, -1); return; }
		if (dM <= dT && m != null) { EntrarEnMoto(m); return; }
		if (t != null) { EntrarEnTanque(t); }
	}

	public void PosicionarParaMision(Vector3 pos, float yawRad)
	{
		if (EnPickupTorreta) SalirDePickupTorreta(pos);
		if (EnMiniTanque) SalirDeMiniTanque(pos);
		if (EnTolvaPickup) DesmontarDeTolvaPickup(pos);
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto(porDerriboOChoque: true);
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano(porDestruccion: false, posSalidaForzada: pos);
		if (_mundo != null) pos = _mundo.AjustarPuntoASuperficieExacta(pos, 2.5f, 6.0f, 0.02f);
		GlobalPosition = pos;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);
		Velocity = Vector3.Zero;
		_pitchCamaraRad = 0.0f;
		_velCaidaMaxPie = 0.0f;
		_airTime = 0.0f;
		_estaSaltando = false;
		_avatarRig?.EstablecerCaidaLibre(false);
		_sinArmaCasual = ArmasBloqueadasPorMision;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Rotation = Vector3.Zero;
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		ActualizarVisibilidadHudGeneral();
	}

	public bool EnModoAr { get; private set; } = false;
	private float _arTouchYawOffsetRad = 0.0f;
	private float _arTouchPitchOffsetRad = 0.0f;

	public void ResetearOffsetTactilAr()
	{
		_arTouchYawOffsetRad = 0.0f;
		_arTouchPitchOffsetRad = 0.0f;
	}

	public void EstablecerModoArActivo(bool activo)
	{
		EnModoAr = activo;
		_arTouchYawOffsetRad = 0.0f;
		_arTouchPitchOffsetRad = 0.0f;
		_graficos.EstablecerEscalaAr(GetViewport(), activo);
		if (activo)
		{
			if (EnTanque) SalirDelTanque();
			if (EnMiniTanque) SalirDeMiniTanque();
			if (EnPickupTorreta) SalirDePickupTorreta();
			if (EnMoto) SalirDeMoto();
			if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
			if (EscondidoEnTanqueAgua) SalirDeTanqueAgua();
			if (_modoDron) _modoDron = false;
			if (_panelMuerte != null) _panelMuerte.Visible = false;
			if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
			Visible = true;
			ArmasBloqueadasPorMision = false;
			_sinArmaCasual = false;
			_terceraPersona = false;
			if (_camara != null)
			{
				_camara.TopLevel = false;
				_camara.Current = true;
			}
			AplicarModoPerspectiva();
			RestaurarSaludCompleta();
			ActualizarBarraSaludSuperior();
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void AlternarVistaAr()
	{
		if (!EnModoAr || EstaMuerto || EnVehiculo || _modoDron) return;
		_terceraPersona = !_terceraPersona;
		AplicarModoPerspectiva();
		if (_terceraPersona)
		{
			_camDist3PObjetivo = 2.45f;
			_camDist3PActual = 2.45f;
			SincronizarOrbitaCamara3P(0.0f);
		}
		ActualizarVisibilidadHudGeneral();
		_combate?.MostrarAlerta(_terceraPersona ? "👁 VISTA AR: 3ª PERSONA" : "👁 VISTA AR: 1ª PERSONA", 1.6f);
		_tactil?.QueueRedraw();
	}

	public void AplicarOrientacionArImu(float yawRad, float pitchRad, float dt)
	{
		if (!EnModoAr || EnVehiculo) return;
		float f = Mathf.Clamp(dt * 18.0f, 0.0f, 1.0f);
		float yawComb = yawRad + _arTouchYawOffsetRad;
		float pitchComb = Mathf.Clamp(pitchRad + _arTouchPitchOffsetRad, Mathf.DegToRad(-78.0f), Mathf.DegToRad(78.0f));
		Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yawComb, f), 0.0f);
		_pitchCamaraRad = Mathf.Lerp(_pitchCamaraRad, pitchComb, f);
		if (_camara != null && !_terceraPersona)
		{
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
		}
		_avatarRig?.ActualizarPitchEnVivo(_pitchCamaraRad);
	}

	public void RestaurarSaludCompleta()
	{
		Salud = SaludMax;
		EstaMuerto = false;
		_tiempoSinDano = 0.0f;
		_flashDano = 0.0f;
		_flashFuego = 0.0f;
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
	}

	public void AsegurarRpgMision(int minCohetes = 8, bool equiparAhora = false)
	{
		if (_cohetesRpg < minCohetes) _cohetesRpg = minCohetes;
		if (equiparAhora) SeleccionarArma(ArmaTipo.Rpg, salirDeCasual: true);
	}

	public void EquiparArmaPesadaAr(bool usarTwinDshk)
	{
		if (_cohetesRpg < 8) _cohetesRpg = 8;
		SeleccionarArma(usarTwinDshk ? ArmaTipo.TwinDshk : ArmaTipo.Rpg, salirDeCasual: true);
	}

	public void MontarEnTolvaPickup(Node3D anclaTolva, bool equiparM16 = true)
	{
		if (anclaTolva == null || !GodotObject.IsInstanceValid(anclaTolva)) return;
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
		if (EnMiniTanque) SalirDeMiniTanque();
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_anclaTolvaPickup = anclaTolva;
		_modoDron = false;
		_sinArmaCasual = false;
		GlobalPosition = anclaTolva.GlobalPosition;
		Rotation = new Vector3(0.0f, anclaTolva.GlobalRotation.Y, 0.0f);
		Velocity = Vector3.Zero;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		if (equiparM16) SeleccionarArma(ArmaTipo.M16A2, salirDeCasual: true);
		AplicarModoPerspectiva();
		ActualizarVisibilidadHudGeneral();
	}

	public float ObtenerEntradaLateralTolvaInmediata()
	{
		if (!EnTolvaPickup) return 0.0f;
		if (_tactil != null && _tactil.Activo && Mathf.Abs(_tactil.Movimiento.X) > 0.02f)
		{
			return Mathf.Clamp(_tactil.Movimiento.X, -1.0f, 1.0f);
		}
		return Mathf.Clamp(Input.GetAxis("mover_izquierda", "mover_derecha"), -1.0f, 1.0f);
	}

	public void SincronizarDesdeTolvaPickup(Vector3 posAncla, float deltaYawRuta)
	{
		GlobalPosition = posAncla;
		Velocity = Vector3.Zero;
		if (Mathf.Abs(deltaYawRuta) > 0.00001f)
		{
			RotateY(deltaYawRuta);
		}
	}

	public void DesmontarDeTolvaPickup(Vector3 posSalida)
	{
		_anclaTolvaPickup = null;
		_agitacionTolva = 0.0f;
		_golpeTolva = 0.0f;
		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		Visible = true;
		AplicarModoPerspectiva();
		ActualizarVisibilidadHudGeneral();
	}

	public void EstablecerManosDesnudasMision()
	{
		CancelarAgarreKungFu();
		_sinArmaCasual = true;
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		_avatarRig?.EstablecerModoKatanaFight(false);
		_avatarRig?.EstablecerModoKungFu(false);
		_menuArmas?.EstablecerAbierto(false);
		AplicarEstadoModoCasual();
		AplicarModoPerspectiva();
		_tactil?.QueueRedraw();
	}

	/// <summary>
	/// Inicia al avatar en Modo Correr Casual (de pie, sin armas y con carrera rápida activa por defecto en PC y móvil).
	/// </summary>
	public void EstablecerModoCorrerCasualMision()
	{
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarAgarreKungFu();
		_sinArmaCasual = true;
		_modoFightActivo = false;
		_kfKatanaActiva = false;
		_avatarRig?.EstablecerModoKatanaFight(false);
		_avatarRig?.EstablecerModoKungFu(false);
		_modoMarchaPc = ModoMarchaPie.Correr;
		MarchaActual = ModoMarchaPie.Correr;
		_menuArmas?.EstablecerAbierto(false);
		AplicarEstadoModoCasual();
		AplicarModoPerspectiva();
		_tactil?.EstablecerModoMarcha(2); // 2 = CORRER en móvil
		_tactil?.QueueRedraw();
	}

	/// <summary>
	/// Equipa SOLO el Rifle M16A2 para la emboscada a pie del tiroteo final de Misión 01.
	/// </summary>
	public string EquiparArmaEmboscadaAleatoria()
	{
		ArmasBloqueadasPorMision = false;
		_balasCargador = CapCargador;
		SeleccionarArma(ArmaTipo.M16A2, salirDeCasual: true);
		AplicarModoPerspectiva();
		_tactil?.QueueRedraw();
		return "RIFLE M16A2 5.56mm";
	}

	public void EntrarEnPickupTorreta(PickupTorretaM2 pickup)
	{
		if (ModoMisionFranco) return;
		if (pickup == null || !GodotObject.IsInstanceValid(pickup) || pickup.Volcado || pickup.EnVolcadura) return;
		if (EnTolvaPickup) DesmontarDeTolvaPickup(pickup.GlobalPosition);
		if (EnMiniTanque) SalirDeMiniTanque();
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_modoDron = false;
		_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		if (_camara != null) _camara.Current = false;

		_pickupTorretaActual = pickup;
		_bloquearSalidaMision = true;
		pickup.Entrar(this);
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void SalirDePickupTorreta(Vector3? posSalidaForzada = null)
	{
		if (!EnPickupTorreta) return;
		Vector3 posSalida = posSalidaForzada ?? (_pickupTorretaActual.GlobalPosition + Vector3.Up * 0.5f);
		_pickupTorretaActual.Salir();
		_pickupTorretaActual = null;
		_bloquearSalidaMision = false;

		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.14f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void EntrarEnMiniTanque(MiniTanquePuma puma, bool bloquearSalida = false)
	{
		if (puma == null || !GodotObject.IsInstanceValid(puma) || puma.Volcado || puma.EnVolcadura || puma.Destruido) return;
		if (EnPickupTorreta) SalirDePickupTorreta(puma.GlobalPosition);
		if (EnTolvaPickup) DesmontarDeTolvaPickup(puma.GlobalPosition);
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
		if (BinocularesActivos) EstablecerBinoculares(false);
		_miraOjoDePezUi?.DesactivarInmediato();
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
		_modoDron = false;
		_gestor?.Audio?.ActualizarAudioDron(false, 0.0f);
		Visible = false;
		if (_pivoteArma != null) _pivoteArma.Visible = false;
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		if (_camara != null) _camara.Current = false;

		_miniTanqueActual = puma;
		_bloquearSalidaMision = bloquearSalida;
		_tactil?.DesactivarAutoFire();
		puma.Entrar(this);
		_combate?.MostrarAlerta(_esMovil
			? "TANQUE ARAÑA ACTIVO — 6 Patas · 9 Cañones · AUTOFIRE activo · VISTA cámara"
			: "TANQUE ARAÑA HEXÁPODO — [WASD] Caminar | [Clic Izq] 9 Cañones | [Q] Turbo | [V] Cámara", 3.6f);
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void SalirDeMiniTanque(Vector3? posSalidaForzada = null)
	{
		if (!EnMiniTanque) return;
		Vector3 posSalida = posSalidaForzada ?? _miniTanqueActual.ObtenerPuntoDesembarque();
		_miniTanqueActual.Salir();
		_miniTanqueActual = null;
		_bloquearSalidaMision = false;

		GlobalPosition = posSalida;
		Velocity = Vector3.Zero;
		_velCaidaMaxPie = 0.0f;
		_cooldownPostSalidaVehiculo = 0.14f;
		Visible = true;
		AplicarModoPerspectiva();
		if (_colisionJugador != null) _colisionJugador.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
		_fovObjetivo = FovNormal;
		if (_camara != null)
		{
			_camara.TopLevel = false;
			_camara.Fov = FovNormal;
			_camara.Current = true;
		}
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	public void AlternarCamaraTanqueMovil()
	{
		if (EnTanque) _tanqueActual.AlternarCamara();
	}

	public void AlternarCamaraMiniTanqueMovil()
	{
		if (EnMiniTanque) _miniTanqueActual.AlternarCamara();
	}

	public void AlternarBarreminasTanqueMovil()
	{
		if (EnTanque) _tanqueActual.AlternarBarreminas();
	}

	public void SubirOTeleportarTanqueMovil()
	{
		if (EstaMuerto || _mundo == null) return;
		if (EnTanque) { SalirDelTanque(); return; }
		if (EnMoto) SalirDeMoto();
		var t = _mundo.ObtenerTanqueCercano(GlobalPosition, 9.0f);
		if (t != null) EntrarEnTanque(t);
		else LlamarTanqueMovil();
	}

	public void SubirOTeleportarMotoMovil()
	{
		if (EstaMuerto || _mundo == null) return;
		if (EnMoto) { SalirDeMoto(); return; }
		if (EnTanque) SalirDelTanque();
		var m = _mundo.ObtenerMotoCercana(GlobalPosition, 7.5f);
		if (m != null && m.PuedeSubir) EntrarEnMoto(m);
		else LlamarMotoMovil();
	}

	public void LlamarTanqueMovil()
	{
		if (SistemaMisiones.EnModoMision) return;
		if (EstaMuerto || EnVehiculo || _mundo == null) return;
		if (EsPartidaVps)
		{
			var tCerca = _mundo.ObtenerTanqueCercano(GlobalPosition, 9.0f);
			if (tCerca != null)
			{
				EntrarEnTanque(tCerca);
			}
			else
			{
				_combate?.MostrarAlerta("T-80BVM OCULTO EN PARTIDA VPS — Encuéntralo escondido en La Coromoto", 2.8f);
			}
			return;
		}
		var t = _mundo.LlamarTanqueCercanoA(GlobalPosition, -GlobalTransform.Basis.Z);
		if (t != null)
		{
			_combate?.MostrarAlerta("TANQUE T-80BVM DESPLEGADO EN TU CALLE — Pulsa [E] / SUBIR", 2.6f);
			_tactil?.QueueRedraw();
		}
	}

	public void LlamarMotoMovil()
	{
		if (EstaMuerto || EnVehiculo || _mundo == null) return;

		if (!EsMultijugador)
		{
			var mSolo = _mundo.LlamarMotoCercanaA(GlobalPosition, -GlobalTransform.Basis.Z, restaurarSalud: true);
			if (mSolo != null)
			{
				mSolo.SetMeta("moto_propia_jugador", true);
				if (EnMundoAbiertoEconomia)
				{
					Sector5SaveManager.RegistrarVehiculoPropio("Moto Urbana Propia", 1200);
				}
				_motoPreguntadaPreSubida = mSolo;
				_combate?.MostrarAlerta("MOTO DESPLEGADA FRENTE A TI — Elige caja [1/2/3] o pulsa [E]", 3.0f);
				MostrarSelectorTransmisionMoto(mSolo, "TU MOTO", preSubida: true);
				_tactil?.QueueRedraw();
			}
			return;
		}

		// Multijugador (VPS / LAN / Wi-Fi):
		// 1. Si ya hay una moto cercana libre en la calle, subir a ella (o robarla si es ajena!)
		var cercana = _mundo.ObtenerMotoCercana(GlobalPosition, 7.5f);
		if (cercana != null && cercana.PuedeSubir)
		{
			EntrarEnMoto(cercana);
			return;
		}

		// 2. Si nuestra moto activa sigue viva, llamarla sin restaurar su daño
		if (_motoPropiaActiva != null && GodotObject.IsInstanceValid(_motoPropiaActiva) && !_motoPropiaActiva.Destruida)
		{
			if (_motoPropiaActiva.Ocupada)
			{
				_combate?.MostrarAlerta("¡ALGUIEN VA EN TU MOTO! Bájalo o quítale otra a otro jugador", 2.8f);
				return;
			}
			_mundo.BuscarPuntoDespejadoParaMoto(GlobalPosition, -GlobalTransform.Basis.Z, out Vector3 posF, out float yawF);
			_motoPropiaActiva.GlobalPosition = posF;
			_motoPropiaActiva.Rotation = new Vector3(0.0f, yawF, 0.0f);
			_motoPropiaActiva.Velocity = Vector3.Zero;
			RedMultijugador.Instancia?.NotificarMotoEstado(
				_motoPropiaActiva.MotoNetId, _motoPropiaActiva.DuenoPeerId, posF, yawF,
				_motoPropiaActiva.Salud, false, false, _motoPropiaActiva.TumbadaEnSuelo, _motoPropiaActiva.EnFuego, true);
			_motoPreguntadaPreSubida = _motoPropiaActiva;
			_combate?.MostrarAlerta($"TU MOTO ({Mathf.RoundToInt(_motoPropiaActiva.SaludPorcentaje * 100f)}% HP) — Elige caja [1/2/3] o [E]", 2.8f);
			MostrarSelectorTransmisionMoto(_motoPropiaActiva, "TU MOTO", preSubida: true);
			_tactil?.QueueRedraw();
			return;
		}

		// 3. Si tenemos motos acumuladas en nuestra flota (propia inicial o robadas), desplegar la mejor heredando su salud
		if (_flotaMotosReserva.Count > 0)
		{
			int bestIdx = 0;
			for (int i = 1; i < _flotaMotosReserva.Count; i++)
			{
				if (_flotaMotosReserva[i].Salud > _flotaMotosReserva[bestIdx].Salud) bestIdx = i;
			}
			var res = _flotaMotosReserva[bestIdx];
			_flotaMotosReserva.RemoveAt(bestIdx);

			_mundo.BuscarPuntoDespejadoParaMoto(GlobalPosition, -GlobalTransform.Basis.Z, out Vector3 posF, out float yawF);
			long miPeer = RedMultijugador.Instancia?.Multiplayer?.MultiplayerPeer != null
				? RedMultijugador.Instancia.Multiplayer.GetUniqueId() : 1;
			var nuevaMoto = _mundo.CrearMotoDinamicaEn(posF, yawF, res.MotoNetId, miPeer, res.Salud, res.EnFuego);
			nuevaMoto.NombreDueno = AvatarCatalog.ObtenerNombreVisibleLocal();
			_motoPropiaActiva = nuevaMoto;
			SuscribirEventosMoto(nuevaMoto);
			RedMultijugador.Instancia?.NotificarMotoEstado(
				nuevaMoto.MotoNetId, miPeer, posF, yawF, nuevaMoto.Salud, false, false, false, nuevaMoto.EnFuego, true);
			_motoPreguntadaPreSubida = nuevaMoto;
			_combate?.MostrarAlerta(
				$"MOTO DESPLEGADA ({Mathf.RoundToInt(nuevaMoto.SaludPorcentaje * 100f)}% HP) | Flota: {TotalMotosFlota} — Elige caja [1/2/3]",
				3.0f);
			MostrarSelectorTransmisionMoto(nuevaMoto, "TU MOTO", preSubida: true);
			_tactil?.QueueRedraw();
			return;
		}

		// 4. Sin motos disponibles en VPS/LAN -> NO hay respawn gratis; hay que quitarle una a otro jugador
		_combate?.MostrarAlerta("SIN MOTOS EN TU FLOTA — ¡Quítale una moto a otro jugador!", 3.2f);
		_tactil?.QueueRedraw();
	}

	public void DispararUnTiroMovil()
	{
		if (EstaMuerto) return;
		if (CargandoObjeto)
		{
			LanzarObjetoCargado();
			return;
		}
		if (EnModoCasual || (_modoDron && _sinArmaCasual)) return;
		if (_armaActual == ArmaTipo.Satelite)
		{
			_tactil?.DesactivarAutoFire();
			_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			_mundo?.ModoGeneral?.Activar();
			return;
		}
		if (EsArmaContinua(_armaActual) || _armaActual == ArmaTipo.DualDesertEagle ||
			_armaActual == ArmaTipo.Sniper50Cal || _armaActual == ArmaTipo.GrappleGun || _armaActual == ArmaTipo.Revolver)
		{
			if (_cooldownDisparo <= 0.0f && _tiempoRecarga <= 0.0f) DispararArmaActual();
			return;
		}
		if (_modoDron)
		{
			if (_armaActual == ArmaTipo.Atgm) IntentarDispararAtgm();
			else if (_armaActual == ArmaTipo.Rpg) IntentarDispararRpg();
			else if (_armaActual == ArmaTipo.C4) IntentarPlantarC4();
			else if (_armaActual == ArmaTipo.Granada) IntentarLanzarGranada(esAntitanque: false);
			else if (_armaActual == ArmaTipo.GranadaHumo) IntentarLanzarGranada(esAntitanque: false, esHumo: true);
			else IntentarLanzarGranada(esAntitanque: true);
			return;
		}
		if (_armaActual == ArmaTipo.Rpg) IntentarDispararRpg();
		else if (_armaActual == ArmaTipo.C4) IntentarPlantarC4();
		else if (_armaActual == ArmaTipo.Granada) IntentarLanzarGranada(esAntitanque: false);
		else if (_armaActual == ArmaTipo.GranadaAt) IntentarLanzarGranada(esAntitanque: true);
		else if (_armaActual == ArmaTipo.GranadaHumo) IntentarLanzarGranada(esAntitanque: false, esHumo: true);
		else if (_armaActual == ArmaTipo.Atgm) IntentarDispararAtgm();
	}

	public void SaltarMovil()
	{
		if (EstaMuerto) { Reaparecer(); return; }
		if (EnAsiento) { LevantarseDeAsiento(); return; }
		if (_grappleActivo) { CancelarGrapple(); return; }
		if (EnProne) { EstablecerProne(false); return; }
		if (!_modoDron && !EnVehiculo)
		{
			_jumpBufferTimer = 0.16f;
		}
	}

	public void SeleccionarArmaPorIndiceMovil(int idx)
	{
		if (EstaMuerto || EnVehiculo || ArmasBloqueadasPorMision) return;
		_tiempoRecarga = 0.0f;
		SeleccionarArma((ArmaTipo)Mathf.PosMod(idx, TotalArmas));
		_menuArmas?.NotificarCambioArma();
		_tactil?.QueueRedraw();
	}

	public bool PuntoEnMenuArmas(Vector2 pos) => _menuArmas != null && _menuArmas.EstaAbierto && _menuArmas.PuntoEnPanel(pos);
	public bool ProcesarToqueMenuArmas(Vector2 pos) => _menuArmas != null && _menuArmas.IntentarPulsarEnPunto(pos);

	public void SeleccionarArmaColisionAr(ArmaTipo arma)
	{
		if (!ModoColisionAr || EstaMuerto || EnVehiculo || ArmasBloqueadasPorMision) return;
		if (!EsArmaPermitidaEnMision(arma)) return;
		_tiempoRecarga = 0.0f;
		SeleccionarArma(arma, salirDeCasual: true);
		_tactil?.QueueRedraw();
	}

	public void AlternarMenuArmasMovil()
	{
		if (ModoColisionAr)
		{
			// En COLISIÓN AR no existe menú genérico de armas: ciclar directo Rifle -> Motosierra -> Lanzallamas
			ArmaTipo siguiente = _armaActual switch
			{
				ArmaTipo.M16A2 => ArmaTipo.Chainsaw,
				ArmaTipo.Chainsaw => ArmaTipo.Flamethrower,
				_ => ArmaTipo.M16A2,
			};
			SeleccionarArma(siguiente, salirDeCasual: true);
			_tactil?.QueueRedraw();
			return;
		}
		if (EstaMuerto || EnVehiculo || ArmasBloqueadasPorMision)
		{
			_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);
			_tactil?.QueueRedraw();
			return;
		}
		if (_radar != null && _radar.MapaGrandeAbierto)
		{
			_radar.EstablecerMapaGrande(false);
		}
		_menuMochila?.EstablecerAbierto(false);
		_menuArmas?.AlternarMenu();
		_tactil?.QueueRedraw();
	}

	public void CerrarMenuArmas()
	{
		_menuArmas?.EstablecerAbierto(false);
		_tactil?.QueueRedraw();
	}

	public bool PuntoEnMenuMochila(Vector2 pos) => _menuMochila != null && _menuMochila.EstaAbierto && _menuMochila.PuntoEnPanel(pos);
	public bool ProcesarToqueMenuMochila(Vector2 pos) => _menuMochila != null && _menuMochila.IntentarPulsarEnPunto(pos);

	public void AlternarMochilaMovil()
	{
		if (EstaMuerto || EnVehiculo || EscondidoEnTanqueAgua)
		{
			_menuMochila?.EstablecerAbierto(false);
			_tactil?.QueueRedraw();
			return;
		}
		if (_menuMochila == null) return;
		bool abrir = !_menuMochila.EstaAbierto;
		if (abrir)
		{
			_menuArmas?.EstablecerAbierto(false);
			if (_radar != null && _radar.MapaGrandeAbierto) _radar.EstablecerMapaGrande(false);
		}
		_menuMochila.EstablecerAbierto(abrir);
		_tactil?.QueueRedraw();
	}

	private CorotoReactivo BuscarCorotoLivianoEnMira()
	{
		return BuscarCorotoAsistidoEnMira(soloMochila: true);
	}

	public void AgarrarCorotoEnMano(CorotoReactivo coroto)
	{
		if (coroto == null || !GodotObject.IsInstanceValid(coroto) || coroto.Destruido || !coroto.EsCargable) return;
		if (CargandoObjeto) SoltarObjetoSuave(silencioso: true);

		CancelarGrapple();
		_menuArmas?.EstablecerAbierto(false);
		_menuMochila?.EstablecerAbierto(false);
		_tactil?.DesactivarAutoFire();

		_objetoCargado = coroto;
		coroto.TomarEnMano();
		if (coroto.GetParent() != _pivoteCarga && _pivoteCarga != null)
		{
			coroto.Reparent(_pivoteCarga, keepGlobalTransform: false);
		}

		bool esPesado = coroto.CategoriaPeso == CategoriaPesoCoroto.Pesado;
		coroto.Position = Vector3.Zero;
		coroto.Rotation = Vector3.Zero;

		// Ocultar arma actual tanto en 1ª como en 3ª persona mientras cargas el objeto
		AplicarModoPerspectiva();

		string modoTxt = esPesado
			? $"🤲 CARGANDO A 2 MANOS: {coroto.NombreDisplay} ({coroto.Mass:F0} kg) — [Izq] Lanzar · [Der] Soltar suave"
			: (coroto.Tipo == TipoCoroto.Botiquin
				? $"✚ EN MANO: {coroto.NombreDisplay} ({coroto.Mass:F1} kg) — [Der] Curar +45 HP · [Izq] Lanzar · [E] Mochila"
				: $"✋ EN MANO: {coroto.NombreDisplay} ({coroto.Mass:F1} kg) — [Izq] Lanzar · [Der] Soltar · [E] Mochila");
		_combate?.MostrarAlerta(modoTxt, 2.8f);
		_tactil?.QueueRedraw();
	}

	public bool IntentarGuardarCorotoEnMochila(CorotoReactivo coroto, bool mostrarAlerta = true)
	{
		if (coroto == null || !GodotObject.IsInstanceValid(coroto) || coroto.Destruido) return false;
		if (!coroto.CabeEnMochila)
		{
			if (mostrarAlerta)
				_combate?.MostrarAlerta($"⛔ {coroto.NombreDisplay} ({coroto.Mass:F0} kg) NO cabe en la mochila (solo ≤ 2.5 kg)", 2.4f);
			return false;
		}
		if (_mochila.Count >= MenuMochilaHolografico.MaxSlots)
		{
			if (mostrarAlerta)
				_combate?.MostrarAlerta($"🎒 MOCHILA LLENA ({_mochila.Count}/{MenuMochilaHolografico.MaxSlots} slots) — Abre [Tab] para liberar espacio", 2.4f);
			return false;
		}
		if (PesoActualMochilaKg + coroto.Mass > MenuMochilaHolografico.MaxPesoKg + 0.05f)
		{
			if (mostrarAlerta)
				_combate?.MostrarAlerta($"⚖️ EXCESO DE PESO ({PesoActualMochilaKg:F1} + {coroto.Mass:F1} > {MenuMochilaHolografico.MaxPesoKg:F1} kg)", 2.4f);
			return false;
		}

		_mochila.Add(new ItemMochila
		{
			NombreDisplay = coroto.NombreDisplay,
			Tipo = coroto.Tipo,
			RutaGlb = coroto.RutaGlb,
			SubTipoLiviano = coroto.SubTipoLiviano,
			TamanoMetric = coroto.TamanoMetric,
			MasaKg = coroto.Mass,
			Hp = coroto.Hp,
			HpMax = coroto.HpMax
		});
		if (_objetoCargado == coroto)
		{
			_objetoCargado = null;
			RestaurarArmaTrasCarga();
		}
		coroto.QueueFree();
		SincronizarMochilaEnSave();
		_menuMochila?.Refrescar();
		if (mostrarAlerta)
			_combate?.MostrarAlerta($"🎒 GUARDADO EN MOCHILA ({_mochila.Count}/{MenuMochilaHolografico.MaxSlots} · {PesoActualMochilaKg:F1}/{MenuMochilaHolografico.MaxPesoKg:F0} kg)", 2.2f);
		_tactil?.QueueRedraw();
		return true;
	}

	public bool IntentarGuardarObjetoCargadoEnMochila(bool mostrarAlerta = true)
	{
		if (!CargandoObjeto) return false;
		return IntentarGuardarCorotoEnMochila(_objetoCargado, mostrarAlerta);
	}

	public bool TieneBotiquinEnMochila()
	{
		for (int i = 0; i < _mochila.Count; i++)
		{
			if (_mochila[i].Tipo == TipoCoroto.Botiquin) return true;
		}
		return false;
	}

	public bool AgregarBotiquinDirectoAMochila(string origen)
	{
		if (_mochila.Count >= MenuMochilaHolografico.MaxSlots)
		{
			_combate?.MostrarAlerta($"✚ ¡HAY UN BOTIQUÍN ESCONDIDO AQUÍ, PERO TU MOCHILA ESTÁ LLENA ({_mochila.Count}/{MenuMochilaHolografico.MaxSlots})!", 3.6f);
			return false;
		}
		if (PesoActualMochilaKg + 1.1f > MenuMochilaHolografico.MaxPesoKg + 0.05f)
		{
			_combate?.MostrarAlerta($"✚ ¡HAY UN BOTIQUÍN AQUÍ, PERO SUPERAS LOS {MenuMochilaHolografico.MaxPesoKg:F0} KG! Libera espacio en [Tab] Mochila", 3.6f);
			return false;
		}
		_mochila.Add(new ItemMochila
		{
			NombreDisplay = "BOTIQUÍN 1ROS AUXILIOS",
			Tipo = TipoCoroto.Botiquin,
			RutaGlb = "",
			SubTipoLiviano = 4,
			TamanoMetric = new Vector3(0.28f, 0.15f, 0.22f),
			MasaKg = 1.1f,
			Hp = 12.0f,
			HpMax = 12.0f
		});
		_menuMochila?.Refrescar();
		_tactil?.QueueRedraw();
		_combate?.MostrarAlerta($"✚ ¡ENCONTRASTE UN BOTIQUÍN 1ROS AUXILIOS ({origen})! Cargado automáticamente en tu Mochila", 4.0f);
		return true;
	}

	private void AplicarCuracionBotiquin(string origen)
	{
		bool eraEmergencia = RequiereEnfermeria;
		float antes = Salud;
		Salud = eraEmergencia ? SaludMax : Mathf.Min(SaludMax, Salud + 75.0f);
		RequiereEnfermeria = false;
		_tiempoEnfermeria = 0.0f;
		_motivoEnfermeria = "";
		_danoQuemaduraAcum = 0.0f;
		_tiempoEnFuego = 0.0f;
		_flashFuego = 0.0f;
		Estamina = Mathf.Max(Estamina, EstaminaMax * 0.65f);
		AgotadoEstamina = false;
		_fatigaProfunda = 0.0f;
		if (_panelEnfermeria != null) _panelEnfermeria.Visible = false;
		ActualizarBarraSaludSuperior();
		string msg = eraEmergencia
			? $"✚ BOTIQUÍN APLICADO ({origen}) — ¡EMERGENCIA DE ENFERMERÍA CURADA! ({Salud:F0}/{SaludMax:F0} HP)"
			: $"✚ BOTIQUÍN APLICADO ({origen}): +{(Salud - antes):F0} HP ({Salud:F0}/{SaludMax:F0})";
		_combate?.MostrarAlerta(msg, 3.2f);
		_tactil?.QueueRedraw();
	}

	public void SacarDeMochila(int slotIdx)
	{
		if (slotIdx < 0 || slotIdx >= _mochila.Count || _mundo == null) return;
		var it = _mochila[slotIdx];
		_mochila.RemoveAt(slotIdx);

		// Si elige un Botiquín 1ros Auxilios estando herido o con emergencia de Enfermería -> cura AL INSTANTE directo desde la mochila!
		if (it.Tipo == TipoCoroto.Botiquin && (RequiereEnfermeria || Salud < SaludMax - 1.0f))
		{
			_menuMochila?.EstablecerAbierto(false);
			if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
			SincronizarMochilaEnSave();
			_menuMochila?.Refrescar();
			AplicarCuracionBotiquin("MOCHILA");
			return;
		}
		// Si elige una Bebida / Botella y le falta Energía o Salud -> consume AL INSTANTE directo desde la mochila!
		bool esBebidaMoch = it.Tipo == TipoCoroto.ObjetoLiviano && (it.SubTipoLiviano == 1 || it.SubTipoLiviano == 5 || (it.NombreDisplay ?? "").Contains("BEBIDA", StringComparison.OrdinalIgnoreCase));
		if (esBebidaMoch && (Estamina < EstaminaMax - 8.0f || Salud < SaludMax - 5.0f))
		{
			_menuMochila?.EstablecerAbierto(false);
			if (!_esMovil) Input.MouseMode = Input.MouseModeEnum.Captured;
			SincronizarMochilaEnSave();
			_menuMochila?.Refrescar();
			AplicarBebidaEnergia("MOCHILA");
			return;
		}

		var cor = new CorotoReactivo();
		_mundo.AddChild(cor);
		cor.Inicializar(0, 0, it.Tipo, it.NombreDisplay, it.RutaGlb, GlobalPosition + Vector3.Up * 1.2f, Rotation.Y, it.TamanoMetric, it.MasaKg, it.HpMax, _gestor, it.SubTipoLiviano);
		_menuMochila?.EstablecerAbierto(false);
		AgarrarCorotoEnMano(cor);
		SincronizarMochilaEnSave();
		_menuMochila?.Refrescar();
	}

	public void SoltarDesdeMochila(int slotIdx)
	{
		if (slotIdx < 0 || slotIdx >= _mochila.Count || _mundo == null || _camara == null) return;
		var it = _mochila[slotIdx];
		_mochila.RemoveAt(slotIdx);

		Vector3 fwd = -_camara.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.01f) fwd = -GlobalTransform.Basis.Z;
		fwd = fwd.Normalized();
		Vector3 posSuelo = GlobalPosition + fwd * 1.15f + Vector3.Up * (it.TamanoMetric.Y * 0.5f + 0.15f);

		var cor = new CorotoReactivo();
		_mundo.AddChild(cor);
		cor.Inicializar(0, 0, it.Tipo, it.NombreDisplay, it.RutaGlb, posSuelo, Rotation.Y, it.TamanoMetric, it.MasaKg, it.HpMax, _gestor, it.SubTipoLiviano);
		cor.SoltarSuave(posSuelo, Rotation.Y, this, _gestor);
		SincronizarMochilaEnSave();
		_menuMochila?.Refrescar();
		_combate?.MostrarAlerta($"📦 Soltaste {it.NombreDisplay} ({it.MasaKg:F1} kg)", 1.8f);
		_tactil?.QueueRedraw();
	}

	public void UsarBotiquinEnMano()
	{
		if (!CargandoBotiquin) return;
		_objetoCargado.QueueFree();
		_objetoCargado = null;
		RestaurarArmaTrasCarga();
		AplicarCuracionBotiquin("EN MANO");
	}

	public void LanzarObjetoCargado()
	{
		if (!CargandoObjeto || _camara == null || _mundo == null) return;
		var cor = _objetoCargado;
		_objetoCargado = null;

		Vector3 dir = -_camara.GlobalTransform.Basis.Z;
		if (dir.LengthSquared() < 0.001f) dir = -GlobalTransform.Basis.Z;
		dir = dir.Normalized();

		// Velocidad realista según masa: liviano (18–22 m/s), silla/caja (11–14 m/s), bombona 18 kg (8.5–11 m/s)
		float velLanz = cor.CategoriaPeso == CategoriaPesoCoroto.Liviano
			? Mathf.Lerp(22.0f, 18.0f, Mathf.Clamp(cor.Mass / 2.5f, 0.0f, 1.0f))
			: Mathf.Lerp(13.5f, 8.8f, Mathf.Clamp((cor.Mass - 3.0f) / 18.0f, 0.0f, 1.0f));

		Vector3 posSalida = _camara.GlobalPosition + dir * (cor.CategoriaPeso == CategoriaPesoCoroto.Pesado ? 1.18f : 0.75f);
		if (_terceraPersona)
		{
			posSalida = GlobalPosition + Vector3.Up * 1.42f + dir * (cor.CategoriaPeso == CategoriaPesoCoroto.Pesado ? 1.10f : 0.72f);
		}
		Vector3 velFinal = (dir + Vector3.Up * (cor.CategoriaPeso == CategoriaPesoCoroto.Pesado ? 0.22f : 0.14f)).Normalized() * velLanz + Velocity * 0.35f;
		Vector3 giro = new Vector3((float)GD.RandRange(-4.5, 4.5), (float)GD.RandRange(-3.5, 3.5), (float)GD.RandRange(-4.5, 4.5));

		cor.Reparent(_mundo, keepGlobalTransform: true);
		cor.LanzarFisicamente(posSalida, velFinal, giro, this, _gestor);
		_gestor?.Audio?.ReproducirImpacto();
		RestaurarArmaTrasCarga();

		if (cor.Tipo == TipoCoroto.BombonaGas)
			_combate?.MostrarAlerta("💥 ¡BOMBONA LANZADA! (Dispárale en el aire para detonar al instante)", 2.2f);
		_tactil?.QueueRedraw();
	}

	public void SoltarObjetoSuave(bool silencioso = false)
	{
		if (!CargandoObjeto || _mundo == null) return;
		var cor = _objetoCargado;
		_objetoCargado = null;

		Vector3 fwd = _camara != null ? -_camara.GlobalTransform.Basis.Z : -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.01f) fwd = -GlobalTransform.Basis.Z;
		fwd = fwd.Normalized();

		float distDelante = cor.CategoriaPeso == CategoriaPesoCoroto.Pesado ? 1.18f : 0.85f;
		Vector3 posSoltar = GlobalPosition + fwd * distDelante + Vector3.Up * (cor.TamanoMetric.Y * 0.5f + 0.14f);
		cor.Reparent(_mundo, keepGlobalTransform: true);
		cor.SoltarSuave(posSoltar, Rotation.Y, this, _gestor);
		RestaurarArmaTrasCarga();

		if (!silencioso)
			_combate?.MostrarAlerta($"⬇ Colocaste {cor.NombreDisplay} en el suelo", 1.6f);
		_tactil?.QueueRedraw();
	}

	private void RestaurarArmaTrasCarga()
	{
		AplicarEstadoModoCasual();
		AplicarModoPerspectiva();
	}

	private void ActualizarObjetoCargado(float dt, Vector2 inputDir)
	{
		if (!CargandoObjeto || _pivoteCarga == null) return;
		bool esPesado = _objetoCargado.CategoriaPeso == CategoriaPesoCoroto.Pesado;
		_bobCargaTiempo += dt * (inputDir.LengthSquared() > 0.05f ? (esPesado ? 6.2f : 9.0f) : 1.6f);
		float bobX = Mathf.Cos(_bobCargaTiempo * 0.5f) * (esPesado ? 0.018f : 0.012f);
		float bobY = Mathf.Abs(Mathf.Sin(_bobCargaTiempo)) * (esPesado ? 0.026f : 0.016f);

		if (_terceraPersona)
		{
			// En 3ª persona, mantener el objeto justo frente al pecho/mano del avatar
			Vector3 fwd = -GlobalTransform.Basis.Z;
			Vector3 right = GlobalTransform.Basis.X;
			Vector3 baseWorld = esPesado
				? GlobalPosition + Vector3.Up * (1.02f + bobY) + fwd * 0.72f
				: GlobalPosition + Vector3.Up * (1.16f + bobY) + fwd * 0.52f + right * 0.28f;
			_objetoCargado.GlobalPosition = baseWorld;
			_objetoCargado.GlobalRotation = new Vector3(0.0f, Rotation.Y, 0.0f);
		}
		else
		{
			// En 1ª persona, montado en _pivoteCarga delante de la cámara
			Vector3 sz = _objetoCargado.TamanoMetric;
			float radioMax = Mathf.Max(sz.X, Mathf.Max(sz.Y, sz.Z)) * 0.5f;
			_pivoteCarga.Position = esPesado
				? new Vector3(bobX, -0.34f - bobY, -(0.72f + Mathf.Clamp(radioMax, 0.22f, 0.58f)))
				: new Vector3(0.28f + bobX, -0.22f - bobY, -0.58f);
			_objetoCargado.Position = Vector3.Zero;
			_objetoCargado.Rotation = esPesado ? new Vector3(0.08f, 0.0f, 0.0f) : new Vector3(0.0f, 0.35f, 0.0f);
		}

		if (_pivoteArma != null && _pivoteArma.Visible) _pivoteArma.Visible = false;
	}

	public void AlternarLinternaMovil()
	{
		if (EstaMuerto || EnVehiculo) return;
		_linternaModo = (_linternaModo + 1) % 3;
		string lblL = _linternaModo == 0 ? "AUTO" : (_linternaModo == 1 ? "ENCENDIDA" : "APAGADA");
		_combate?.MostrarAlerta($"LINTERNA DE CABECERA: {lblL} [Z]", 1.8f);
		ActualizarLinternaAvatar();
		_tactil?.QueueRedraw();
	}

	public void SiguienteArmaMovil()
	{
		if (ArmasBloqueadasPorMision) return;
		// Si no tienes arma de fuego en mano (inicio en Casual, tras soltarla a Casual, Fight, Samurai o cargando objeto):
		// [G] vuelve a empuñar esa misma última arma si la posees (o la primera disponible; en Open World sin armas avisa comprar en [F6]).
		if (EnModoCasual || EnModoKungFu || CargandoObjeto)
		{
			if (ArmaDisponibleParaEquipar(_armaActual))
			{
				SeleccionarArma(_armaActual, salirDeCasual: true);
				return;
			}
			for (int i = 0; i < TotalArmas; i++)
			{
				var cand0 = (ArmaTipo)i;
				if (ArmaDisponibleParaEquipar(cand0)) { SeleccionarArma(cand0, salirDeCasual: true); return; }
			}
			_combate?.MostrarAlerta("✋ SIN ARMAS COMPRADAS — Gana $ (combate, cortes aéreos o vendiendo autos robados) y compra en [F6]", 3.2f);
			return;
		}
		for (int i = 1; i <= TotalArmas; i++)
		{
			var cand = (ArmaTipo)(((int)_armaActual + i) % TotalArmas);
			if (ArmaDisponibleParaEquipar(cand)) { SeleccionarArma(cand); return; }
		}
		_combate?.MostrarAlerta("✋ SIN OTRAS ARMAS COMPRADAS — Abre [F6] Arsenal para adquirir más", 2.4f);
	}

	public void AnteriorArmaMovil()
	{
		if (ArmasBloqueadasPorMision) return;
		for (int i = 1; i <= TotalArmas; i++)
		{
			var cand = (ArmaTipo)Mathf.PosMod((int)_armaActual - i, TotalArmas);
			if (ArmaDisponibleParaEquipar(cand)) { SeleccionarArma(cand); return; }
		}
		_combate?.MostrarAlerta("✋ SIN ARMAS COMPRADAS — Abre [F6] Arsenal para comprar con $", 2.4f);
	}

	public void CiclarRadioTranceMovil()
	{
		var rm = RadioTranceManager.Instancia;
		if (rm == null) return;
		if (!rm.EstaSonando)
		{
			rm.ReproducirCanal(RadioTranceManager.Canales[0].Id, 0);
			_combate?.MostrarAlerta($"RADIO TRANCE: {RadioTranceManager.Canales[0].Nombre}", 2.2f);
		}
		else
		{
			int idx = -1;
			for (int i = 0; i < RadioTranceManager.Canales.Count; i++)
			{
				if (RadioTranceManager.Canales[i].Id == rm.CanalActual) { idx = i; break; }
			}
			if (idx >= RadioTranceManager.Canales.Count - 1)
			{
				rm.DetenerRadio();
				_combate?.MostrarAlerta("RADIO TRANCE: APAGADA", 1.8f);
			}
			else
			{
				var sig = RadioTranceManager.Canales[idx + 1];
				rm.ReproducirCanal(sig.Id, 0);
				_combate?.MostrarAlerta($"RADIO TRANCE: {sig.Nombre}", 2.2f);
			}
		}
		_tactil?.QueueRedraw();
	}

	public void DetonarC4Movil()
	{
		_avatarRig?.ReproducirDetonarC4();
		_gestor?.DetonarTodosC4();
		RedMultijugador.Instancia?.NotificarDetonarC4();
	}
	public void AlternarDronMovil()
	{
		if (EnProne) EstablecerProne(false, silencioso: true);
		CancelarGrapple();
		_modoDron = !_modoDron;
		Velocity = Vector3.Zero;
		AplicarModoPerspectiva();
		if (_modoDron)
		{
			_combate?.MostrarAlerta("DRON FPV ACTIVO — ▲ SUBIR / ▼ BAJAR altura | FUEGO atacar", 3.0f);
		}
		_tactil?.QueueRedraw();
	}
	public void AlternarHudMovil() => AlternarHud();

	public void ShowcaseSetView(bool terceraPersona, float pitchRad, float fovObj)
	{
		_terceraPersona = terceraPersona;
		_pitchCamaraRad = Mathf.Clamp(pitchRad, Mathf.DegToRad(-85.0f), Mathf.DegToRad(85.0f));
		_fovObjetivo = fovObj;
		_avatarRig?.EstablecerModoPrimeraPersona(!_terceraPersona);
		_avatarRig?.ActualizarPitchEnVivo(_pitchCamaraRad);
		if (_camara != null)
		{
			_camara.Rotation = new Vector3(_pitchCamaraRad, 0.0f, 0.0f);
			_camara.Fov = fovObj;
			if (!terceraPersona && _avatarRig != null && _avatarRig.Cargado)
			{
				Vector3 eyeBase = _avatarRig.ObtenerPosicionCamaraFpsLocal();
				_camaraPosActualLocal = eyeBase;
				_camara.Position = eyeBase;
			}
		}
		if (PuedeUsarMiraMecanica(out _) && fovObj <= 71.5f)
		{
			_adsMecanicaPeso = 1.0f;
		}
		else
		{
			_adsMecanicaPeso = 0.0f;
		}
	}

	public void ShowcaseDismissAndExit()
	{
		_cartelSpawnActivo = false;
		if (_capaCartelSpawn != null) _capaCartelSpawn.Visible = false;
		if (EnTanque) SalirDelTanque();
		if (EnMoto) SalirDeMoto();
		if (EnVehiculoUrbano) SalirDeVehiculoUrbano();
	}

	public void ShowcaseDismissOverlayOnly()
	{
		_cartelSpawnActivo = false;
		if (_capaCartelSpawn != null) _capaCartelSpawn.Visible = false;
	}

	public void ShowcaseSetHudMode(int modo)
	{
		_modoHud = Mathf.Clamp(modo, 0, 2);
		ActualizarVisibilidadHudGeneral();
	}

	public Camera3D ObtenerCamaraShowcase() => _camara;
	public void ShowcaseDispararUnaVez() => DispararArmaActual();
	public string EtiquetaClimaCortaMovil => _mundo?.Clima?.EtiquetaCortaMovil ?? "REAL";
	public bool ClimaExtremoActivo => _mundo?.Clima?.ClimaExtremoActivo ?? false;
	public void AlternarClimaMovil()
	{
		if (ClimaBloqueadoPorMision || _mundo?.Clima == null) return;
		_mundo.Clima.AlternarModoPreview();
		string msg = _mundo.Clima.EtiquetaModoPreview switch
		{
			"TORMENTA ELÉCTRICA" => "[CLIMA EXTREMO 1/11] TORMENTA ELÉCTRICA INTENSA (Rayos destructivos sobre líneas eléctricas)",
			"HURACÁN + INUNDACIÓN" => "[CLIMA EXTREMO 2/11] HURACÁN + GRANIZO + INUNDACIÓN URBANA",
			"TORNADO EF-4" => "[CLIMA EXTREMO 3/11] TORNADO EF-4 — ¡Mira al frente!",
			"TERREMOTO M 8.6" => "[CLIMA EXTREMO 4/11] TERREMOTO M 8.6 — ¡LA TIERRA SE ABRE Y TRAGA EDIFICIOS, CARROS Y PARQUE!",
			"INCENDIOS URBANOS" => "[CLIMA EXTREMO 5/11] INCENDIOS URBANOS AL AZAR — Múltiples focos en toda la ciudad",
			"IMPACTO DE METEORITO" => "[CLIMA EXTREMO 6/11] ¡ALERTA ROJA METEORITO! — Mira el visor holográfico y el cielo",
			"ECLIPSE SOLAR TOTAL" => "[CLIMA EXTREMO 7/11] ECLIPSE SOLAR TOTAL — ¡Mira al Sol! Oscurecimiento 360° y estrellas de día",
			"APOCALIPSIS TOTAL" => "[CLIMA EXTREMO 8/11] APOCALIPSIS TOTAL (Terremoto + Meteorito + Incendios + Tornado + Rayos + Huracán)",
			"NEVADA" => "[CLIMA EXTREMO 9/11] NEVADA — Nieve suave cayendo y huellas visibles de todos",
			"TORMENTA DE NIEVE" => "[CLIMA EXTREMO 10/11] TORMENTA DE NIEVE — Viento fuerte, desvío de balas y huellas",
			"NEBLINA DENSA" => "[CLIMA EXTREMO 11/11] NEBLINA DENSA — Visibilidad reducida",
			_ => $"CLIMA / HORARIO: {_mundo.Clima.EtiquetaModoPreview} ({_mundo.Clima.HoraTexto} VET)"
		};
		_combate?.MostrarAlerta(msg, 3.4f);
		_tactil?.QueueRedraw();
	}

	public void ActivarSonarMovil()
	{
		if (ModoMisionFranco || ModoMisionParkour || ModoColisionAr) return;
		if (EstaMuerto || _mundo?.Tactico == null) return;
		_mundo.Tactico.ActivarPulsoSonar(GlobalPosition, esSuperRadar: false);
		_mundo.DirectorApocalipsis?.NotificarPulsoSonar();
		_tactil?.QueueRedraw();
	}

	public void AlternarModoGeneralMovil()
	{
		if (ModoMisionFranco || ModoMisionParkour || ModoColisionAr) return;
		if (EstaMuerto || _mundo?.ModoGeneral == null) return;
		if (BinocularesActivos) EstablecerBinoculares(false);
		_mundo.ModoGeneral.Alternar();
		_tactil?.QueueRedraw();
	}

	public void AlternarVisionNocturnaMovil()
	{
		if (ModoMisionParkour || ModoColisionAr) return;
		if (EstaMuerto) return;
		_nvgActivo = !_nvgActivo;
		_gestor?.Audio?.ReproducirNvg(_nvgActivo);
		_combate?.MostrarAlerta(_nvgActivo
			? "VISIÓN NOCTURNA (NVG) ACTIVADA [I]"
			: "VISIÓN NOCTURNA DESACTIVADA [I]", 2.0f);
		_tactil?.QueueRedraw();
	}

	private void ActualizarVisionNocturna(float dt)
	{
		float obj = _nvgActivo ? 1.0f : 0.0f;
		_nvgNivel = Mathf.MoveToward(_nvgNivel, obj, dt * 4.2f);
		if (_capaNvg != null) _capaNvg.Visible = _nvgNivel > 0.005f;
		if (_nvgNivel > 0.005f && _matNvg != null)
		{
			_nvgTiempo += dt;
			float osc = _mundo?.Clima?.FactorOscuridad ?? 0.0f;
			float ganancia = Mathf.Lerp(2.15f, 4.10f, osc);
			_matNvg.SetShaderParameter("intensidad", _nvgNivel);
			_matNvg.SetShaderParameter("ganancia", ganancia);
			_matNvg.SetShaderParameter("tiempo", _nvgTiempo);
		}
	}
	public int CopiarLogsMovil()
	{
		string resumen = $"Estado: Pos=({GlobalPosition.X:F1},{GlobalPosition.Y:F1},{GlobalPosition.Z:F1}) | Salud={Salud:F0} | Tanque={EnTanque} | Moto={EnMoto} | Dron={_modoDron}";
		int lineas = TelemetriaLive.CopiarLogsAlPortapapeles(resumen);
		_combate?.MostrarAlerta($"LOGS COPIADOS ({lineas} líneas) — Pega en WhatsApp", 3.0f);
		return lineas;
	}
	public bool PuntoEnMinimapa(Vector2 pos) => _radar != null && _radar.Visible &&
		(_esMovil ? _radar.ObtenerRectMinimapa().Grow(10.0f) : _radar.ObtenerRectMinimapa()).HasPoint(pos);
	public bool PuntoEnBotonBinocularesHud(Vector2 pos) => _radar != null && _radar.Visible && _radar.PuntoEnBotonBinoculares(pos);
	public void InvocarBinocularesDesdeIconoHud()
	{
		if (EstaMuerto || EnModoGeneral) return;
		if (EnVehiculo || _modoDron || EnAsiento || EscondidoEnTanqueAgua)
		{
			_combate?.MostrarAlerta("Sal del vehículo/dron [E / F] para usar los Binoculares [F8]", 2.2f);
			return;
		}
		EstablecerBinoculares(true);
		if (!_esMovil && BinocularesActivos)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}
	public void AlternarMapaMovil(Vector2 pos)
	{
		if (_radar != null && !_radar.MapaGrandeAbierto)
		{
			_menuArmas?.EstablecerAbierto(false);
			_menuMochila?.EstablecerAbierto(false);
		}
		_radar?.AlternarMapaGrande(pos);
		ActualizarVisibilidadHudGeneral();
		_tactil?.QueueRedraw();
	}

	private void ActualizarVisibilidadHudGeneral()
	{
		// Conservar el HUD normal en pantalla también al montar la moto (sin visor VR central)
		bool etiquetasOn = _marcadores == null || _marcadores.MostrarMarcadores;

		if (_panelInfo != null) _panelInfo.Visible = (_modoHud == 0) && !EnModoAr;
		if (_contenedorEtiquetasPc != null) _contenedorEtiquetasPc.Visible = (_modoHud != 2) && etiquetasOn && !EnModoAr;
		if (_lblFpsPc != null) _lblFpsPc.Visible = (_modoHud != 2) && etiquetasOn;
		if (_panelSalud != null) _panelSalud.Visible = (!_esMovil && _modoHud == 0);
		if (_panelArma != null) _panelArma.Visible = (_modoHud != 2) && !ModoMisionParkour && !ModoColisionAr;
		if (_zoomLabel != null) _zoomLabel.Visible = (_modoHud != 2);
		if (_objetivoLabel != null) _objetivoLabel.Visible = !EnModoAr;
		if (_marcadores != null) _marcadores.Visible = !EnModoAr && !ModoMisionParkour;
		if (_reticula != null) _reticula.Visible = (_modoHud != 2) && !ModoMisionParkour && !BinocularesActivos && !(_miraOjoDePezUi != null && _miraOjoDePezUi.OpacidadActual > 0.15f);
		if (_radar != null) _radar.Visible = !EnModoAr && !ModoMisionParkour && ((_modoHud != 2) || _radar.MapaGrandeAbierto);
		if (_barraSaludContenedor != null)
		{
			_barraSaludContenedor.Visible = _esMovil ? (_modoHud != 2) : (!ModoSandbox && Salud < SaludMax - 0.5f);
		}
		ActualizarBarraEstaminaHud();
	}

	private void AlternarHud()
	{
		_modoHud = (_modoHud + 1) % 3;
		ActualizarVisibilidadHudGeneral();
		string msgHud = _modoHud switch
		{
			1 => _esMovil ? "HUD DESPEJADO (toca HUD para ocultar todo)" : "HUD LIMPIO: Paneles grandes ocultos ([H] siguiente / restaurar)",
			2 => _esMovil ? "HUD OCULTO (toca HUD para restaurar)" : "HUD OCULTO ([H] restaurar todo)",
			_ => "HUD COMPLETO"
		};
		_combate?.MostrarAlerta(msgHud, 1.8f);
	}

	private void IniciarRecarga()
	{
		float multVel = Sector5SaveManager.TieneCargadorExtActivo((int)_armaActual) ? 0.80f : 1.0f;
		if (_armaActual == ArmaTipo.TwinDshk)
		{
			_tiempoRecarga = 1.35f * multVel;
			_gestor?.Audio?.ReproducirRecargaArma((int)_armaActual);
			_avatarRig?.IniciarRecargaVisualTwinDshk(_tiempoRecarga);
			_avatarRig?.ReproducirRecarga();
			_combate?.MostrarAlerta("RECARGANDO CINTAS 12.7mm TWIN DShK...", 1.35f);
			RedMultijugador.Instancia?.NotificarRecarga();
			return;
		}
		if (_armaActual == ArmaTipo.DualDesertEagle || _armaActual == ArmaTipo.DualSmgs)
		{
			_tiempoRecarga = (_armaActual == ArmaTipo.DualDesertEagle ? 1.65f : 1.50f) * multVel;
			_gestor?.Audio?.ReproducirRecargaArma((int)_armaActual);
			_avatarRig?.IniciarRecargaAkimbo(_tiempoRecarga);
			_avatarRig?.ReproducirRecarga();
			RedMultijugador.Instancia?.NotificarRecarga();
			return;
		}
		_tiempoRecarga = 0.95f * multVel;
		_gestor?.Audio?.ReproducirRecargaArma((int)_armaActual);
		_avatarRig?.ReproducirRecarga();
		RedMultijugador.Instancia?.NotificarRecarga();
	}

	private void ObtenerRayoMira(out Vector3 origenRayo, out Vector3 dirRayo)
	{
		dirRayo = -_camara.GlobalTransform.Basis.Z;
		if (_terceraPersona && !_modoDron && !EnVehiculo)
		{
			float adelanto = Mathf.Max(0.0f, (GlobalPosition - _camara.GlobalPosition).Dot(dirRayo) + 0.40f);
			origenRayo = _camara.GlobalPosition + dirRayo * adelanto;
		}
		else
		{
			origenRayo = _camara.GlobalPosition;
		}
	}

	private Vector3 CalcularPuntoMiraMundo(float distanciaMax = 160.0f)
	{
		ObtenerRayoMira(out Vector3 origen, out Vector3 dir);
		var dss = GetWorld3D()?.DirectSpaceState;
		if (dss != null)
		{
			var query = PhysicsRayQueryParameters3D.Create(origen, origen + dir * distanciaMax);
			query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = dss.IntersectRay(query);
			if (hit.Count > 0)
			{
				return (Vector3)hit["position"];
			}
		}
		return origen + dir * distanciaMax;
	}

	private void DispararArmaActual()
	{
		if (_gestor == null || _camara == null) return;

		if ((_armaActual == ArmaTipo.M16A2 || _armaActual == ArmaTipo.DualSmgs) && !ModoSandbox && !MunicionInfinita)
		{
			if (_balasCargador <= 0)
			{
				IniciarRecarga();
				return;
			}
			_balasCargador--;
			if (_balasCargador == 0) IniciarRecarga();
		}

		if (EnModoAr) _mundo?.ModoAr?.OperacionAr?.RegistrarDisparoJugador();
		ObtenerRayoMira(out Vector3 origen, out Vector3 dir);
		Vector3? origenVisual = (_adsMecanicaPeso > 0.25f && _camara != null)
			? (_camara.GlobalPosition + dir * 0.55f - _camara.GlobalTransform.Basis.Y * 0.04f)
			: ((!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
				? _avatarRig.ObtenerPosicionBocaCanon()
				: null);

		switch (_armaActual)
		{
			case ArmaTipo.M16A2:
				// 5.56x45mm NATO: ~1,750 J, 922-990 m/s, alcance efectivo real 550m (en concreto sólido solo descascara y deja agujero pequeño)
				if (ModoColisionAr && _mundo?.ModoAr?.ColisionAr != null)
				{
					float facCad = _mundo.ModoAr.ColisionAr.FactorCadenciaArma();
					DispararBala(origen, dir, origenVisual, 0.085f / facCad, 0.042f, 0.0f, 34.0f, 550.0f, false, 0.002f);
				}
				else
				{
					DispararBala(origen, dir, origenVisual, 0.085f, 0.050f, 0.0f, 30.0f, 550.0f, false, 0.002f);
				}
				break;
			case ArmaTipo.DualDesertEagle:
				// .50 Action Express: ~2,000-2,300 J, pistola pesada de corto-medio alcance (110m), cráter ancho en concreto
				DispararBala(origen, dir, origenVisual, 0.24f, 0.14f, 0.10f, 56.0f, 110.0f, true, 0.006f);
				break;
			case ArmaTipo.DualSmgs:
				// 9x19mm Parabellum: ~550-745 J, alcance efectivo corto (100m), en concreto apenas astilla la superficie
				DispararBala(origen, dir, origenVisual, 0.065f, 0.04f, 0.0f, 18.0f, 100.0f, false, 0.014f);
				break;
			case ArmaTipo.Sniper50Cal:
				// 12.7x99mm .50 BMG (Barrett M82): ~18,000-20,000 J, alcance antimaterial 1800m, boquete severo con spalling
				DispararBala(origen, dir, origenVisual, 0.95f, 0.26f, 0.24f, 195.0f, 1800.0f, true, 0.0f);
				break;
			case ArmaTipo.Minigun:
				// Minigun M134: SIN CAMBIOS por orden expresa del usuario
				_fpsMinigunSpin = 48.0f;
				DispararBala(origen, dir, origenVisual, 0.05f, 0.045f, 0.04f, 26.0f, 220.0f, true, 0.02f);
				break;
			case ArmaTipo.TwinDshk:
			{
				if (_balasCintaDshk <= 0)
				{
					IniciarRecarga();
					return;
				}
				_balasCintaDshk--;
				_avatarRig?.EstablecerMunicionTwinDshk((float)_balasCintaDshk / CapCintaDshk, disparando: true);
				Vector3 lado = _camara.GlobalTransform.Basis.X * 0.012f;
				Vector3? visIzq = origenVisual;
				Vector3? visDer = origenVisual;
				if (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
				{
					_avatarRig.ObtenerPosicionesBocasTwinDshk(out Vector3 bIzq, out Vector3 bDer);
					visIzq = bIzq;
					visDer = bDer;
				}
				// 12.7x108mm DShK doble cañón: ~17,000-20,000 J, alcance efectivo terrestre 1500m
				DispararBala(origen, (dir - lado).Normalized(), visIzq, 0.095f, 0.12f, 0.13f, 72.0f, 1500.0f, true, 0.007f);
				Vector3 d2 = (dir + lado).Normalized();
				_gestor.ProcesarDisparoFusil(origen, d2, GetRid(), visDer, 72.0f, 1500.0f, true, (int)_armaActual, silenciarAudio: true);
				RedMultijugador.Instancia?.NotificarDisparoFusil(origen, d2, 72.0f, 1500.0f, true);
				if (_balasCintaDshk <= 0) IniciarRecarga();
				break;
			}
			case ArmaTipo.Flamethrower:
				_cooldownDisparo = ModoColisionAr && _mundo?.ModoAr?.ColisionAr != null
					? (0.085f / _mundo.ModoAr.ColisionAr.FactorCadenciaArma())
					: 0.08f;
				_retroceso = Mathf.Min(0.08f, _retroceso + 0.02f);
				_avatarRig?.ReproducirDisparo();
				if (ModoColisionAr && _mundo?.ModoAr?.ColisionAr != null)
				{
					var colDir = _mundo.ModoAr.ColisionAr;
					if (colDir.ProcesarLlamaradaHorda(origen, dir))
					{
						MostrarConfirmacionImpacto(false);
					}
					_gestor.ProcesarLlamarada(origen, dir, GetRid(), origenVisual, null, colDir.NivelArma, colDir.FactorDemencia, colDir.PotenciaArma);
				}
				else
				{
					_gestor.ProcesarLlamarada(origen, dir, GetRid(), origenVisual);
				}
				RedMultijugador.Instancia?.NotificarLlamarada(origen, dir);
				break;
			case ArmaTipo.Chainsaw:
				_cooldownDisparo = ModoColisionAr && _mundo?.ModoAr?.ColisionAr != null
					? (0.12f / _mundo.ModoAr.ColisionAr.FactorCadenciaArma())
					: 0.12f;
				_tiempoMotosierraActiva = 0.22f;
				_retroceso = Mathf.Min(0.10f, _retroceso + 0.04f);
				AplicarSacudida(0.05f);
				_avatarRig?.ReproducirDisparo();
				if (ModoColisionAr && _mundo?.ModoAr?.ColisionAr != null)
				{
					_mundo.ModoAr.ColisionAr.VerificarChispasMotosierraEnTanques(origen, dir);
					if (_mundo.ModoAr.ColisionAr.ProcesarBarridoMotosierraHorda(origen, dir))
					{
						_gestor.Audio?.NotificarCorteMotosierra(null);
						MostrarConfirmacionImpacto(false);
					}
					else
					{
						_gestor.ProcesarCorteMotosierra(origen, dir, GetRid(), origenVisual);
					}
				}
				else
				{
					_gestor.ProcesarCorteMotosierra(origen, dir, GetRid(), origenVisual);
				}
				RedMultijugador.Instancia?.NotificarMotosierra(origen, dir);
				break;
			case ArmaTipo.GrappleGun:
				ActivarGrapple(origen, dir);
				break;
			case ArmaTipo.Revolver:
				// .44 Remington Magnum: ~1,200-1,750 J, alcance efectivo corto (95m), desportilla concreto con cráter mediano
				DispararBala(origen, dir, origenVisual, 0.36f, 0.18f, 0.13f, 50.0f, 95.0f, true, 0.004f);
				break;
			case ArmaTipo.Cuchillo:
			{
				int paso = _meleeComboPaso % 3;
				_meleeComboPaso = (paso + 1) % 3;
				_meleeComboVentana = 1.15f;
				_cooldownDisparo = paso == 2 ? 0.34f : 0.28f;
				_retroceso = Mathf.Min(0.14f, _retroceso + 0.06f);
				AplicarSacudida(0.045f);
				_avatarRig?.ReproducirAtaqueMelee(esPalanca: false, comboIdx: paso);
				_gestor.ProcesarAtaqueMelee(origen, dir, GetRid(), esPalanca: false, comboIdx: paso, origenVisual);
				RedMultijugador.Instancia?.NotificarAtaqueMelee(origen, dir, esPalanca: false, comboIdx: paso);
				break;
			}
			case ArmaTipo.Palanca:
			{
				int paso = _meleeComboPaso % 2;
				_meleeComboPaso = (paso + 1) % 2;
				_meleeComboVentana = 1.25f;
				_cooldownDisparo = paso == 0 ? 0.46f : 0.48f;
				_retroceso = Mathf.Min(0.22f, _retroceso + 0.12f);
				AplicarSacudida(0.095f);
				_avatarRig?.ReproducirAtaqueMelee(esPalanca: true, comboIdx: paso);
				_gestor.ProcesarAtaqueMelee(origen, dir, GetRid(), esPalanca: true, comboIdx: paso, origenVisual);
				RedMultijugador.Instancia?.NotificarAtaqueMelee(origen, dir, esPalanca: true, comboIdx: paso);
				break;
			}
		}
	}

	private int _meleeComboPaso = 0;
	private float _meleeComboVentana = 0.0f;

	private void DispararBala(Vector3 origen, Vector3 dirBase, Vector3? origenVisual, float cooldown, float recoil, float shake, float dano, float alcance, bool esPesado, float spread)
	{
		int wSlot = (int)_armaActual;
		bool conSilenciador = Sector5SaveManager.TieneSilenciadorActivo(wSlot);
		bool conLaser = Sector5SaveManager.TieneMiraLaserActiva(wSlot);
		bool conComp = Sector5SaveManager.TieneCompensadorActivo(wSlot);

		if (conComp)
		{
			recoil *= 0.60f;
			shake *= 0.60f;
			dano *= 1.12f;
		}
		if (conLaser)
		{
			spread *= 0.55f;
		}

		_cooldownDisparo = cooldown;
		float factorAds = _adsMecanicaPeso > 0.35f ? 0.58f : 1.0f;
		_retroceso = Mathf.Min(0.28f, _retroceso + recoil * factorAds);
		if (shake > 0.001f) AplicarSacudida(shake * factorAds);
		if (!conSilenciador)
		{
			_tiempoFlash = 0.045f;
			if (_flashBoca != null) _flashBoca.Visible = true;
		}
		_avatarRig?.ReproducirDisparo();

		Vector3 dir = dirBase;
		float spreadReal = _adsMecanicaPeso > 0.35f ? spread * 0.35f : spread;
		if (spreadReal > 0.0001f)
		{
			dir = (dirBase + new Vector3(
				(float)GD.RandRange(-spreadReal, spreadReal),
				(float)GD.RandRange(-spreadReal * 0.7f, spreadReal * 0.7f),
				(float)GD.RandRange(-spreadReal, spreadReal))).Normalized();
		}
		float boostDem = 0.0f;
		int nivDem = 1;
		if (ModoColisionAr && _armaActual == ArmaTipo.M16A2 && _mundo?.ModoAr?.ColisionAr != null)
		{
			var colDir = _mundo.ModoAr.ColisionAr;
			nivDem = colDir.NivelArma;
			boostDem = colDir.PotenciaArma < 0.75f
				? Mathf.Lerp(-0.65f, 0.0f, (colDir.PotenciaArma - 0.30f) / 0.45f)
				: colDir.FactorDemencia;
		}
		_gestor.ProcesarDisparoFusil(origen, dir, GetRid(), origenVisual, dano, alcance, esPesado, wSlot, false, null, boostDem, nivDem, disparoSilenciado: conSilenciador);
		RedMultijugador.Instancia?.NotificarDisparoFusil(origen, dir, dano, alcance, esPesado);
		if (ModoMisionFranco && _armaActual == ArmaTipo.Sniper50Cal)
		{
			if (_francoBulletTimeRestante > 0.0f)
			{
				_francoBulletTimeRestante = 0.0f;
				_francoBulletTimeCooldown = 10.0f;
				Engine.TimeScale = 1.0;
			}
			_mundo?.DirectorFranco?.NotificarDisparoJugador(origen, dir);
		}
	}

	private void ActivarGrapple(Vector3 origen, Vector3 dir)
	{
		_cooldownDisparo = 0.25f;
		if (_grappleActivo)
		{
			CancelarGrapple(porSaltoManual: true);
			return;
		}
		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(origen, origen + dir * 95.0f);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		_gestor?.Audio?.ReproducirGrappleDisparo();
		if (hit.Count == 0)
		{
			_gestor?.Audio?.ReproducirGrappleRetraer(0.18f);
			_combate?.MostrarAlerta("GANCHO: Sin superficie a alcance (95m)", 1.3f);
			return;
		}
		_grappleActivo = true;
		_grappleTiempoActivo = 0.0f;
		_grappleDestino = hit["position"].AsVector3();
		_grappleNormal = hit.ContainsKey("normal") ? hit["normal"].AsVector3().Normalized() : Vector3.Up;
		_grappleTimer = 4.5f;
		_grappleVaultTimer = 0.0f;
		_gestor?.Audio?.ReproducirGrappleEnganche(0.06f);
		_avatarRig?.ReproducirDisparo();
		ActualizarCableGrapple();
		_combate?.MostrarAlerta("GANCHO ENGANCHADO — [ESPACIO] Soltar", 1.5f);
	}

	private void CancelarGrapple(bool porLlegadaOParapeto = false, bool porSaltoManual = false)
	{
		if (!_grappleActivo)
		{
			_velCaidaMaxPie = 0.0f;
			if (_grappleCable != null && GodotObject.IsInstanceValid(_grappleCable))
			{
				_grappleCable.Visible = false;
			}
			return;
		}
		// Apagar _grappleActivo ANTES de cualquier lógica lateral para impedir cualquier recursión reentrante!
		_grappleActivo = false;
		_grappleTiempoActivo = 0.0f;

		// Arco de superación calibrado por cinemática (h = vY^2 / 2g):
		// - Al llegar al anclaje o a un muro/borde, eleva los pies ~1.15m POR ENCIMA del punto de anclaje
		//   (altura controlada 1.85m..3.85m, vY = 6.0..8.7 m/s) y lleva impulso horizontal suave para caer
		//   encima de la azotea/cornisa SIN estrellarse de frente contra la pared ni catapultar al cielo!
		Vector3 v = Velocity;
		Vector3 vHActual = new Vector3(v.X, 0.0f, v.Z);
		Vector3 deltaAncla = _grappleDestino - GlobalPosition;
		Vector3 horizAncla = new Vector3(deltaAncla.X, 0.0f, deltaAncla.Z);
		float distHoriz = horizAncla.Length();
		float dist3D = deltaAncla.Length();
		bool esParedOBorde = _grappleNormal.Y < 0.55f;
		bool anclaArribaONivel = _grappleDestino.Y >= GlobalPosition.Y - 0.65f;
		bool cercaDelAnclaje = porLlegadaOParapeto || dist3D <= 5.8f;

		if (cercaDelAnclaje && (esParedOBorde || anclaArribaONivel))
		{
			float g = Mathf.Max(6.0f, _gravedad);
			float alturaObj = Mathf.Clamp((_grappleDestino.Y + 1.15f) - GlobalPosition.Y, 1.85f, 3.85f);
			float vY = Mathf.Sqrt(2.0f * g * alturaObj);

			Vector3 dirH;
			if (distHoriz > 0.25f)
			{
				dirH = horizAncla / distHoriz;
			}
			else if (esParedOBorde)
			{
				Vector3 haciaBorde = new Vector3(-_grappleNormal.X, 0.0f, -_grappleNormal.Z);
				dirH = haciaBorde.LengthSquared() > 0.01f ? haciaBorde.Normalized() : (-GlobalTransform.Basis.Z);
				dirH.Y = 0.0f;
				if (dirH.LengthSquared() > 0.01f) dirH = dirH.Normalized();
			}
			else if (vHActual.LengthSquared() > 0.25f)
			{
				dirH = vHActual.Normalized();
			}
			else
			{
				dirH = -GlobalTransform.Basis.Z;
				dirH.Y = 0.0f;
				if (dirH.LengthSquared() > 0.01f) dirH = dirH.Normalized();
			}

			float velH = Mathf.Clamp(distHoriz * 1.65f + 3.6f, 5.0f, 7.4f);
			Velocity = new Vector3(dirH.X * velH, vY, dirH.Z * velH);
			_grappleVaultTimer = 0.48f;
		}
		else if (cercaDelAnclaje)
		{
			// Descenso con gancho hacia suelo/azotea inferior: frenado limpio sin rebote excesivo
			if (vHActual.Length() > 7.5f) vHActual = vHActual.Normalized() * 7.5f;
			float vY = porSaltoManual ? 5.6f : Mathf.Clamp(v.Y * 0.25f, -3.5f, 3.5f);
			Velocity = new Vector3(vHActual.X, vY, vHActual.Z);
			_grappleVaultTimer = 0.0f;
		}
		else
		{
			// Soltado manual o por tiempo lejos del anclaje: impulso en arco moderado sin catapulta
			if (vHActual.Length() > 10.5f) vHActual = vHActual.Normalized() * 10.5f;
			float vY = porSaltoManual
				? Mathf.Clamp(Mathf.Max(v.Y * 0.42f, 0.0f) + 4.4f, 5.8f, 8.4f)
				: Mathf.Clamp(v.Y * 0.35f, -4.0f, 7.2f);
			Velocity = new Vector3(vHActual.X, vY, vHActual.Z);
			_grappleVaultTimer = porSaltoManual ? 0.32f : 0.0f;
		}

		_grappleGraceCaida = 1.35f;
		_gestor?.Audio?.ReproducirGrappleRetraer();
		if (ModoMisionFranco)
		{
			// Conservar el Gancho equipado para encadenar azoteas fluidamente; si el jugador hace Zoom en el aire,
			// IntentarAutoEquiparSniperAereoFranco() saca el .50 CAL y activa Bullet-Time (en Solo).
			_francoVentanaAereaGancho = 1.85f;
		}
		_velCaidaMaxPie = 0.0f;
		if (_grappleCable != null && GodotObject.IsInstanceValid(_grappleCable))
		{
			_grappleCable.Visible = false;
		}
	}

	private void ActualizarCableGrapple()
	{
		if (!_grappleActivo) return;
		if (_grappleCable == null || !GodotObject.IsInstanceValid(_grappleCable))
		{
			_grappleCable = new MeshInstance3D
			{
				Name = "CableGrapple",
				Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.018f, Height = 1.0f, RadialSegments = 6 },
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(0.25f, 0.92f, 1.0f),
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
				}
			};
			Node parent = _mundo != null ? _mundo : GetParent();
			parent?.AddChild(_grappleCable);
		}
		Vector3 ini = (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
			? _avatarRig.ObtenerPosicionBocaCanon()
			: (_camara.GlobalPosition - Vector3.Up * 0.16f + (-_camara.GlobalTransform.Basis.Z) * 0.45f);
		Vector3 delta = _grappleDestino - ini;
		float dist = delta.Length();
		if (dist < 0.15f)
		{
			_grappleCable.Visible = false;
			return;
		}
		_grappleCable.Visible = true;
		_grappleCable.GlobalPosition = (ini + _grappleDestino) * 0.5f;
		Vector3 upRef = Mathf.Abs(delta.Normalized().Dot(Vector3.Up)) > 0.96f ? Vector3.Forward : Vector3.Up;
		_grappleCable.LookAt(_grappleDestino, upRef);
		_grappleCable.RotateObjectLocal(Vector3.Right, Mathf.Pi * 0.5f);
		_grappleCable.Scale = new Vector3(1.0f, dist, 1.0f);
	}

	private void IntentarDispararRpg()
	{
		if (_gestor == null || _camara == null || _cooldownDisparo > 0.0f) return;
		if (!ModoSandbox && !MunicionInfinita && _cohetesRpg <= 0)
		{
			_combate?.MostrarAlerta("Sin cohetes RPG", 2.0f);
			return;
		}
		if (!ModoSandbox && !MunicionInfinita) _cohetesRpg--;

		_cooldownDisparo = 0.65f;
		_retroceso = 0.24f;
		AplicarSacudida(0.28f);
		_avatarRig?.ReproducirDisparo();

		ObtenerRayoMira(out Vector3 oriRay, out Vector3 dir);
		Vector3 origen = (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
			? _avatarRig.ObtenerPosicionManoDerecha() + dir * 0.45f
			: oriRay + dir * 1.0f + _camara.GlobalTransform.Basis.X * 0.20f - Vector3.Up * 0.12f;
		_gestor.LanzarCoheteRpg(origen, dir);
		RedMultijugador.Instancia?.NotificarDisparoRpg(origen, dir);
	}

	private void IntentarPlantarC4()
	{
		if (_gestor == null || _camara == null || _cooldownDisparo > 0.0f || _c4Pendiente) return;
		if (!ModoSandbox && !MunicionInfinita && _cargasC4Restantes <= 0)
		{
			_combate?.MostrarAlerta("Sin C4", 2.0f);
			return;
		}

		ObtenerRayoMira(out Vector3 origen, out Vector3 dir);
		if (!_gestor.CalcularPuntoC4(origen, dir, GetRid(), out Vector3 hitPos, out Vector3 hitNormal))
		{
			return;
		}

		if (!ModoSandbox && !MunicionInfinita) _cargasC4Restantes--;
		_cooldownDisparo = 0.42f;
		_retroceso = 0.12f;

		if (_modoDron)
		{
			_gestor.PlantarC4EnPunto(hitPos, hitNormal);
			RedMultijugador.Instancia?.NotificarPlantarC4(hitPos, hitNormal, false);
			return;
		}

		bool enSuelo = hitNormal.Y > 0.65f && Velocity.LengthSquared() < 1.5f;
		_avatarRig?.ReproducirPlantarC4(enSuelo);
		_c4Pendiente = true;
		_c4Timer = 0.20f;
		_c4HitPos = hitPos;
		_c4HitNormal = hitNormal;
		_c4EnSuelo = enSuelo;
	}

	private void IntentarLanzarGranada(bool esAntitanque = false, bool esHumo = false)
	{
		if (_gestor == null || _camara == null || _cooldownDisparo > 0.0f || _granadaPendiente) return;
		_retroceso = 0.18f;
		if (_modoDron)
		{
			_cooldownDisparo = 0.55f;
			Vector3 posDrop = GlobalPosition + Vector3.Down * 0.65f;
			Vector3 dirFwd = -_camara.GlobalTransform.Basis.Z;
			dirFwd.Y = 0.0f;
			if (esHumo)
			{
				_gestor.LanzarGranadaHumo(posDrop, dirFwd, soltarVerticalDesdeDron: true);
			}
			else
			{
				_gestor.LanzarGranada(posDrop, dirFwd, esAntitanqueRkg3: esAntitanque, soltarVerticalDesdeDron: true);
				RedMultijugador.Instancia?.NotificarLanzarGranada(posDrop, dirFwd, esAntitanque);
			}
			return;
		}

		_cooldownDisparo = 0.90f;
		_avatarRig?.ReproducirLanzarGranada();
		_granadaPendiente = true;
		_granadaTimer = 0.33f;
		_granadaPendienteEsAt = esAntitanque;
		_granadaPendienteEsHumo = esHumo;
	}

	private void IntentarDispararAtgm()
	{
		if (_gestor == null || _camara == null || _cooldownDisparo > 0.0f) return;
		_cooldownDisparo = 1.15f;
		_retroceso = 0.30f;
		AplicarSacudida(0.32f);
		_avatarRig?.ReproducirDisparo();

		ObtenerRayoMira(out Vector3 oriRay, out Vector3 dir);
		Vector3 obj = oriRay + dir * 120.0f;
		var space = GetWorld3D().DirectSpaceState;
		var q = PhysicsRayQueryParameters3D.Create(oriRay, oriRay + dir * 380.0f);
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count > 0)
		{
			if (hit["collider"].Obj is TanqueT72 tanq)
			{
				// Bloquear centro superior de la torreta del tanque para Top-Attack preciso
				obj = tanq.GlobalPosition + Vector3.Up * 2.25f;
			}
			else
			{
				obj = hit["position"].AsVector3();
			}
		}

		Vector3 origen = (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
			? _avatarRig.ObtenerPosicionManoDerecha() + dir * 0.45f
			: oriRay + dir * 1.1f + _camara.GlobalTransform.Basis.X * 0.22f;
		_gestor.LanzarMisilAtgm(origen, dir, obj);
		RedMultijugador.Instancia?.NotificarDisparoAtgm(origen, dir, obj);
	}

	private void ProcesarAccionesAnimadasPendientes(float dt)
	{
		if (_c4Pendiente)
		{
			_c4Timer -= dt;
			if (_c4Timer <= 0.0f)
			{
				_c4Pendiente = false;
				_avatarRig?.OcultarPropManoTemporalmente(0.24f);
				Vector3 mano = (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
					? _avatarRig.ObtenerPosicionManoDerecha()
					: (_camara.GlobalPosition + (-_camara.GlobalTransform.Basis.Z) * 0.6f);

				if (mano.DistanceTo(_c4HitPos) > 2.2f && _gestor != null)
				{
					var bloque = new MeshInstance3D
					{
						Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.16f, 0.09f) },
						MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.23f) },
						CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
					};
					_gestor.AddChild(bloque);
					bloque.GlobalPosition = mano;
					_vuelosC4.Add(new VueloC4Local
					{
						Nodo = bloque,
						Inicio = mano,
						Fin = _c4HitPos,
						Normal = _c4HitNormal,
						Tiempo = 0.0f,
						Duracion = 0.15f
					});
				}
				else
				{
					_gestor?.PlantarC4EnPunto(_c4HitPos, _c4HitNormal);
				}
				RedMultijugador.Instancia?.NotificarPlantarC4(_c4HitPos, _c4HitNormal, _c4EnSuelo);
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
				_gestor?.PlantarC4EnPunto(v.Fin, v.Normal);
				_vuelosC4.RemoveAt(i);
			}
		}

		if (_granadaPendiente)
		{
			_granadaTimer -= dt;
			if (_granadaTimer <= 0.0f)
			{
				_granadaPendiente = false;
				_avatarRig?.OcultarPropManoTemporalmente(0.35f);
				Vector3 dir = -_camara.GlobalTransform.Basis.Z;
				Vector3 origen = (!_modoDron && !EnVehiculo && _avatarRig != null && _avatarRig.Cargado)
					? _avatarRig.ObtenerPosicionManoDerecha()
					: (_camara.GlobalPosition + dir * 0.85f + _camara.GlobalTransform.Basis.X * 0.16f - Vector3.Up * 0.08f);
				if (_granadaPendienteEsHumo)
				{
					_gestor?.LanzarGranadaHumo(origen, dir, soltarVerticalDesdeDron: false);
				}
				else
				{
					_gestor?.LanzarGranada(origen, dir, esAntitanqueRkg3: _granadaPendienteEsAt, soltarVerticalDesdeDron: false);
					RedMultijugador.Instancia?.NotificarLanzarGranada(origen, dir, _granadaPendienteEsAt);
				}
			}
		}
	}

	private void ActualizarAvatarYRed(float dt, double delta, Vector2 inputDir, bool corriendo)
	{
		Vector2 velBlend = Vector2.Zero;
		// Locomoción real Mixamo con aceleración progresiva:
		// - Casual / Caminar: 0.36 -> Walking.fbx
		// - Trote:            0.62 -> Running.fbx
		// - Correr:           0.62 -> 0.82 (Medium Run.fbx) -> 1.00 (Fast Run.fbx)
		Vector3 localVel3Check = GlobalTransform.Basis.Inverse() * Velocity;
		float spdHoriz = new Vector2(localVel3Check.X, localVel3Check.Z).Length();
		bool movActivo = !_modoDron && !EnVehiculo && !EnTolvaPickup && !AgachadoEfectivo && (inputDir.LengthSquared() > 0.01f || spdHoriz > 0.45f);
		float targetMagBlend = MarchaActual switch
		{
			ModoMarchaPie.Correr => 1.00f,
			ModoMarchaPie.Trote => 0.62f,
			_ => 0.36f
		};
		if (!movActivo)
		{
			_blendAcelCarrera = Mathf.MoveToward(_blendAcelCarrera, 0.36f, dt * 4.0f);
		}
		else if (MarchaActual == ModoMarchaPie.Correr && _blendAcelCarrera < targetMagBlend)
		{
			// Transición progresiva Running -> Medium Run (0.82) -> Fast Run (1.00) en ~0.58s
			_blendAcelCarrera = Mathf.MoveToward(_blendAcelCarrera, targetMagBlend, dt * 0.68f);
		}
		else
		{
			_blendAcelCarrera = Mathf.MoveToward(_blendAcelCarrera, targetMagBlend, dt * 2.6f);
		}

		float magBlend = _blendAcelCarrera;
		float moveTimeScale = AgachadoEfectivo
			? 1.06f
			: (MarchaActual switch
			{
				ModoMarchaPie.Correr => Mathf.Lerp(1.00f, 1.12f, Mathf.Clamp((_blendAcelCarrera - 0.62f) / 0.38f, 0.0f, 1.0f)),
				ModoMarchaPie.Trote => 1.00f,
				ModoMarchaPie.Casual => 0.90f,
				_ => 1.12f
			});
		if (!_modoDron && !EnVehiculo && !EnTolvaPickup)
		{
			Vector2 nDir = Vector2.Zero;
			if (inputDir.LengthSquared() > 0.01f)
			{
				nDir = new Vector2(inputDir.X, -inputDir.Y).Normalized();
			}
			else
			{
				if (spdHoriz > 0.55f)
				{
					nDir = new Vector2(localVel3Check.X, -localVel3Check.Z).Normalized();
				}
			}

			if (nDir.LengthSquared() > 0.01f)
			{
				// Solo activar strafe lateral cuando el jugador se mueve claramente de lado (evita piernas abiertas al caminar en diagonal)
				if (Mathf.Abs(nDir.X) > 0.72f && Mathf.Abs(nDir.Y) < 0.35f)
				{
					velBlend = new Vector2(Mathf.Sign(nDir.X) * 0.85f, 0.0f);
				}
				else
				{
					float dirFwd = nDir.Y >= -0.15f ? 1.0f : -1.0f;
					velBlend = new Vector2(0.0f, dirFwd * magBlend);
				}
			}
		}
		bool saltandoVisual = !_modoDron && !EnVehiculo && !AgachadoEfectivo && !_climbActivo && (_saltoGraciaDespegue > 0.0f || ((_estaSaltando || _airTime > 0.14f) && !IsOnFloor()));
		bool enSuelo = _modoDron || !saltandoVisual;
		bool modoSat = !EnModoCasual && !EnModoKungFu && !EnAsiento && !EnProne && (_modoDron || _armaActual == ArmaTipo.Satelite || EnModoGeneral);
		_avatarRig?.EstablecerProne(EnProne);
		_avatarRig?.EstablecerSentado(EnAsiento, VozLiveManager.Instancia?.PttActivo ?? false);
		if (_avatarRig != null && _avatarRig.Cargado)
		{
			if (_terceraPersona && !_modoDron && !EnVehiculo && !EnModoCasual && !EnModoKungFu && _armaActual != ArmaTipo.Satelite)
			{
				if (!_esMovil || (++_tickMira3pMovil % 3) == 0 || _ultimoPuntoMira3p == Vector3.Zero)
				{
					_ultimoPuntoMira3p = CalcularPuntoMiraMundo(160.0f);
				}
				_avatarRig.EstablecerObjetivoMiraMundo(true, _ultimoPuntoMira3p);
			}
			else
			{
				_avatarRig.EstablecerObjetivoMiraMundo(false, Vector3.Zero);
			}
		}
		_avatarRig?.ActualizarMovimiento(velBlend, enSuelo, EnVehiculo, modoSat, _pitchCamaraRad, EstaMuerto, moveTimeScale);

		if (RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
		{
			ushort flags = 0;
			if (MarchaActual == ModoMarchaPie.Correr) flags |= RedMultijugador.FlagCorriendo;
			if (enSuelo) flags |= RedMultijugador.FlagEnSuelo;
			if (EstaMuerto) flags |= RedMultijugador.FlagMuerto;
			if (_modoDron) flags |= RedMultijugador.FlagEnDron;
			if (EnMoto) flags |= RedMultijugador.FlagEnMoto;
			if (EnTanque) flags |= RedMultijugador.FlagEnTanque;
			if (modoSat) flags |= RedMultijugador.FlagSatelite;
			if (EnAsiento) flags |= RedMultijugador.FlagSentado;
			if (EnProne) flags |= RedMultijugador.FlagProne;

			RedMultijugador.Instancia.EnviarEstadoJugadorLocal(
				delta,
				GlobalPosition,
				Rotation.Y,
				_pitchCamaraRad,
				velBlend,
				EnModoKatanaFight ? (byte)253 : (EnModoKungFu ? (byte)254 : (EnModoCasual ? (byte)255 : (byte)_armaActual)),
				flags
			);
		}
	}

	private void ActualizarAnimacionArmaYCamara(float dt, Vector2 inputDir)
	{
		if (_tiempoFlash > 0.0f)
		{
			_tiempoFlash -= dt;
			if (_tiempoFlash <= 0.0f && _flashBoca != null) _flashBoca.Visible = false;
		}
		if (_tiempoHitmarker > 0.0f)
		{
			_tiempoHitmarker -= dt;
		}
		float dispMira = Mathf.Clamp(_retroceso * 4.5f + (!EnTolvaPickup && inputDir.LengthSquared() > 0.04f ? 0.35f : 0.0f), 0.0f, 1.0f);
		_reticula?.EstablecerEstadoVisual(dispMira, _nvgActivo);

		bool usarMiraPiP = PuedeUsarMiraOjoDePez(out var cfgMiraPiP) && _fovObjetivo <= cfgMiraPiP.FovActivacion;
		ConfigMiraMecanica cfgAdsMec = null;
		bool usarAdsMecanica = !usarMiraPiP && PuedeUsarMiraMecanica(out cfgAdsMec) && _fovObjetivo <= 71.5f;
		_adsMecanicaPeso = Mathf.MoveToward(_adsMecanicaPeso, usarAdsMecanica ? 1.0f : 0.0f, dt * (usarAdsMecanica ? 8.5f : 10.5f));

		// Zoom Akimbo suave estilo o_s_s para Dual Desert Eagle y Dual SMGs (1ª y 3ª persona: ambas armas convergen e inclinan juntas!)
		bool esArmaDual = _armaActual == ArmaTipo.DualDesertEagle || _armaActual == ArmaTipo.DualSmgs;
		bool dualEnZoom = esArmaDual && !EstaMuerto && !EnModoCasual && !EnModoKungFu && !_modoDron && !EnVehiculo && !BinocularesActivos && _fovObjetivo <= FovNormal - 2.0f;
		_akimboAdsBlend = Mathf.MoveToward(_akimboAdsBlend, dualEnZoom ? 1.0f : 0.0f, dt * 12.0f);
		_avatarRig?.EstablecerZoomAkimbo(_akimboAdsBlend);

		if (_camara != null)
		{
			// Con Mira Óptica Ojo de Pez (PiP) activa, la cámara principal conserva visión normal 1x (FovNormal)
			// para que todo el fondo periférico permanezca intacto mientras solo el lente hace zoom real.
			// Con Mira Mecánica 1ªP (huequito / alza y guión), el acercamiento es natural sin ojo de pez.
			float fovObjSeguro = (usarAdsMecanica && cfgAdsMec != null && _armaActual == ArmaTipo.Revolver)
				? Mathf.Max(_fovObjetivo, cfgAdsMec.FovMinAds)
				: _fovObjetivo;
			float fovDest = BinocularesActivos
				? _binocularesUi.FovBinocular
				: (usarMiraPiP ? FovNormal : fovObjSeguro);
			_camara.Fov = Mathf.Lerp(_camara.Fov, fovDest, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
			float nearDest = (usarAdsMecanica && cfgAdsMec != null) ? Mathf.Lerp(0.08f, cfgAdsMec.NearAds, _adsMecanicaPeso) : 0.08f;
			if (Mathf.Abs(_camara.Near - nearDest) > 0.001f) _camara.Near = nearDest;
			Vector3 posObjLocal = new Vector3(0.0f, 1.65f, 0.0f);
			if (!_modoDron && !EnVehiculo)
			{
				if (BinocularesActivos)
				{
					posObjLocal = EnProne ? new Vector3(0.0f, 0.50f, -0.22f) : new Vector3(0.0f, 1.62f, -0.18f);
				}
				else if (EnAsiento)
				{
					if (_terceraPersona)
					{
						Vector3 pivLocalSit = new Vector3(0.42f, 1.15f, 0.25f);
						Basis pbSit = Basis.FromEuler(new Vector3(_pitchCamaraRad, 0.0f, 0.0f));
						Vector3 desLocalSit = pivLocalSit + pbSit.Z * 1.95f;
						Vector3 pivW = GlobalTransform * pivLocalSit;
						Vector3 desW = GlobalTransform * desLocalSit;
						var spSit = GetWorld3D().DirectSpaceState;
						var qSit = PhysicsRayQueryParameters3D.Create(pivW, desW);
						qSit.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
						var hitSit = spSit.IntersectRay(qSit);
						_camDist3PObjetivo = hitSit.Count > 0
							? Mathf.Max(0.40f, pivW.DistanceTo(hitSit["position"].AsVector3()) - 0.16f)
							: 1.95f;
					}
					else
					{
						// Altura de ojos real de sit_idle (cabeza en Y=0.94..1.06, Z=+0.22 atrás sobre el cojín)
						posObjLocal = new Vector3(0.0f, 1.08f, 0.22f);
					}
				}
				else if (AgachadoEfectivo)
				{
					if (_terceraPersona)
					{
						Vector3 pivLocalProne = new Vector3(0.42f, 0.56f, 0.05f);
						Basis pbProne = Basis.FromEuler(new Vector3(_pitchCamaraRad, 0.0f, 0.0f));
						Vector3 desLocalProne = pivLocalProne + pbProne.Z * 2.15f;
						Vector3 pivW = GlobalTransform * pivLocalProne;
						Vector3 desW = GlobalTransform * desLocalProne;
						var spP = GetWorld3D().DirectSpaceState;
						var qP = PhysicsRayQueryParameters3D.Create(pivW, desW);
						qP.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
						var hitP = spP.IntersectRay(qP);
						_camDist3PObjetivo = hitP.Count > 0
							? Mathf.Max(0.42f, pivW.DistanceTo(hitP["position"].AsVector3()) - 0.16f)
							: 2.15f;
					}
					else
					{
						posObjLocal = new Vector3(0.0f, 0.45f, -0.18f);
					}
				}
				else if (_terceraPersona)
				{
					if (EnModoAr)
					{
						_camDist3PObjetivo = 2.45f;
					}
					else
					{
						Vector3 pivoteLocal = new Vector3(0.48f, 1.54f, 0.0f);
						Basis pitchBasis = Basis.FromEuler(new Vector3(_pitchCamaraRad, 0.0f, 0.0f));
						Vector3 deseadaLocal = pivoteLocal + pitchBasis.Z * 2.35f;
						Vector3 pivWorld = GlobalTransform * pivoteLocal;
						Vector3 desWorld = GlobalTransform * deseadaLocal;

						var space = GetWorld3D().DirectSpaceState;
						var qCam = PhysicsRayQueryParameters3D.Create(pivWorld, desWorld);
						qCam.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
						var hitCam = space.IntersectRay(qCam);
						_camDist3PObjetivo = hitCam.Count > 0
							? Mathf.Max(0.45f, pivWorld.DistanceTo(hitCam["position"].AsVector3()) - 0.18f)
							: 2.35f;
					}
				}
				else
				{
					Vector3 eyeBase = (_avatarRig != null && _avatarRig.Cargado)
						? _avatarRig.ObtenerPosicionCamaraFpsLocal()
						: new Vector3(0.02f, 1.54f, -0.10f);
					float bobFps = inputDir.LengthSquared() > 0.01f && IsOnFloor() ? Mathf.Sin(_bobTiempo) * 0.012f : 0.0f;
					posObjLocal = eyeBase + new Vector3(0.0f, bobFps, _retroceso * 0.07f);
				}
			}
			// En 3ª persona a pie la órbita se aplica exclusivamente en _Process / _Input a 60+ FPS (0 temblor vertical!)
			bool usarOrbitaRender3P = !_modoDron && !EnVehiculo && !BinocularesActivos && _terceraPersona;
			if (!usarOrbitaRender3P)
			{
				_camaraPosActualLocal = _camaraPosActualLocal.Lerp(posObjLocal, Mathf.Clamp(dt * 20.0f, 0.0f, 1.0f));
				_camara.Position = _camaraPosActualLocal;
			}
		}

		if (_sacudida > 0.001f)
		{
			_camara.HOffset = (float)GD.RandRange(-1.0, 1.0) * _sacudida * 0.16f;
			_camara.VOffset = (float)GD.RandRange(-1.0, 1.0) * _sacudida * 0.16f;
			_sacudida = Mathf.MoveToward(_sacudida, 0.0f, dt * 1.9f);
		}
		else
		{
			_camara.HOffset = 0.0f;
			_camara.VOffset = 0.0f;
		}

		_retroceso = Mathf.MoveToward(_retroceso, 0.0f, dt * 0.75f);
		if (!_modoDron && IsOnFloor() && inputDir.LengthSquared() > 0.01f)
		{
			float bobFreq = MarchaActual == ModoMarchaPie.Correr ? 13.0f : (MarchaActual == ModoMarchaPie.Trote ? 10.4f : 7.8f);
			_bobTiempo += dt * bobFreq;
		}

		if (_miraOjoDePezUi != null && _camara != null)
		{
			ObtenerRayoMira(out Vector3 origenOptica, out Vector3 dirOptica);
			if (!_terceraPersona)
			{
				// Adelantar levemente el punto de lente en 1ª persona para no recortar el tubo/arma frente a la cámara secundaria
				origenOptica += dirOptica * 0.28f;
			}
			if (_mundo?.Clima != null)
			{
				_miraOjoDePezUi.ActualizarInfoViento(
					_mundo.Clima.ObtenerVectorVientoMundo(),
					-_camara.GlobalTransform.Basis.Z,
					_camara.GlobalTransform.Basis.X
				);
			}
			_miraOjoDePezUi.Actualizar(
				dt,
				usarMiraPiP,
				cfgMiraPiP,
				_camara,
				origenOptica,
				_fovObjetivo,
				FovNormal,
				_sacudida,
				_nvgNivel,
				_ultimaDistanciaBlancoM
			);
			if (_reticula != null)
			{
				_reticula.Visible = (_modoHud != 2) && !BinocularesActivos && _miraOjoDePezUi.OpacidadActual <= 0.15f && _adsMecanicaPeso < 0.62f;
			}
			bool zoomAltoNormal = _camara != null && (FovNormal / Mathf.Max(1.0f, _camara.Fov)) > 1.18f;
			bool opticaVehiculoActiva = BinocularesActivos || (usarMiraPiP && _miraOjoDePezUi.OpacidadActual > 0.15f) || zoomAltoNormal;
			ActualizarVehiculoEnfocadoOptica(dt, opticaVehiculoActiva, origenOptica, dirOptica);
			ActualizarReaccionVozAutoNpc(dt, origenOptica, dirOptica, opticaVehiculoActiva);
		}
		else
		{
			LimpiarVehiculoEnfocadoOptica();
		}

		bool mostrarArmaAds = _adsMecanicaPeso > 0.04f && !_terceraPersona && !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && !BinocularesActivos;
		_avatarRig?.EstablecerOcultarArmaPorAds(mostrarArmaAds);
		if (mostrarArmaAds)
		{
			Node3D anclaDer = _armaActual switch
			{
				ArmaTipo.DualDesertEagle => _modeloDeDerFps,
				ArmaTipo.DualSmgs => _modeloSmgDerFps,
				_ => ((int)_armaActual >= 0 && (int)_armaActual < _modelosArmasFps.Length) ? _modelosArmasFps[(int)_armaActual] : null
			};
			Node3D anclaIzq = _armaActual switch
			{
				ArmaTipo.DualDesertEagle => _modeloDeIzqFps,
				ArmaTipo.DualSmgs => _modeloSmgIzqFps,
				_ => null
			};
			_avatarRig?.EstablecerAnclaArmaAds(anclaDer, anclaIzq);
		}
		else
		{
			_avatarRig?.EstablecerAnclaArmaAds(null, null);
		}

		if (_pivoteArma != null)
		{
			bool tieneRig = _avatarRig != null && _avatarRig.Cargado;
			bool visBase = !EnVehiculo && !_sinArmaCasual && !CargandoObjeto && !EnModoKungFu && !BinocularesActivos && (_modoDron || !tieneRig);
			_pivoteArma.Visible = visBase || mostrarArmaAds;

			if (mostrarArmaAds && cfgAdsMec != null)
			{
				// Curva suave S-curve desde cadera hasta alineación exacta ojo -> huequito/alza -> guión delantero (0% ojo de pez)
				float t = _adsMecanicaPeso * _adsMecanicaPeso * (3.0f - 2.0f * _adsMecanicaPeso);
				Vector3 posCadera = new Vector3(0.14f, -0.18f, -0.32f);
				float swayX = Mathf.Sin(_bobTiempo) * 0.0020f * (1.0f - t);
				float swayY = Mathf.Abs(Mathf.Cos(_bobTiempo)) * 0.0020f * (1.0f - t) + (_tiempoRecarga > 0.0f ? 0.10f : 0.0f);
				Vector3 posAds = cfgAdsMec.PosPivoteAds + new Vector3(swayX, -swayY, _retroceso * 0.34f);
				_pivoteArma.Position = posCadera.Lerp(posAds, t);
				_pivoteArma.Rotation = new Vector3(_retroceso * 0.48f - (_tiempoRecarga > 0.0f ? 0.32f : 0.0f), 0.0f, 0.0f);

				// En armas dobles (SMG x2 / Dual Desert Eagle), bajar el arma izquierda suavemente para despejar el campo visual
				if (_modeloSmgIzqFps != null)
				{
					_modeloSmgIzqFps.Position = new Vector3(-0.56f, -0.02f, 0.02f).Lerp(new Vector3(-0.74f, -0.34f, 0.08f), t);
				}
				if (_modeloDeIzqFps != null)
				{
					_modeloDeIzqFps.Position = new Vector3(-0.56f, -0.02f, 0.02f).Lerp(new Vector3(-0.74f, -0.34f, 0.08f), t);
				}
			}
			else
			{
				if (_modeloSmgIzqFps != null) _modeloSmgIzqFps.Position = new Vector3(-0.56f, -0.02f, 0.02f);
				if (_modeloDeIzqFps != null) _modeloDeIzqFps.Position = new Vector3(-0.56f, -0.02f, 0.02f);
				// Si estamos haciendo zoom fuerte (< 38° FOV) o mirando por la óptica PiP, bajar sutilmente el arma para visión despejada
				float zoomHide = (usarMiraPiP && _miraOjoDePezUi != null)
					? _miraOjoDePezUi.OpacidadActual
					: (_camara != null ? Mathf.Clamp((42.0f - _camara.Fov) / 20.0f, 0.0f, 1.0f) : 0.0f);
				float bobX = Mathf.Sin(_bobTiempo) * 0.012f * (1.0f - zoomHide * 0.7f);
				float bobY = Mathf.Abs(Mathf.Cos(_bobTiempo)) * 0.012f * (1.0f - zoomHide * 0.7f) + (_tiempoRecarga > 0.0f ? 0.12f : 0.0f) + zoomHide * 0.24f;
				_pivoteArma.Position = new Vector3(0.28f + bobX, -0.24f - bobY, -0.45f + _retroceso);
				_pivoteArma.Rotation = new Vector3(_retroceso * 1.4f - (_tiempoRecarga > 0.0f ? 0.35f : 0.0f), 0.0f, 0.0f);
			}
		}
		if (_fpsMinigunSpin > 0.05f)
		{
			if (_fpsMinigunBarrels != null && GodotObject.IsInstanceValid(_fpsMinigunBarrels))
			{
				_fpsMinigunBarrels.RotateZ(-_fpsMinigunSpin * dt);
			}
			_fpsMinigunSpin = Mathf.MoveToward(_fpsMinigunSpin, 0.0f, dt * 42.0f);
		}
	}

	private void ProcesarModoCaminar(Vector2 inputDir, bool corriendo, float dt)
	{
		_grappleGraceCaida = Mathf.Max(0.0f, _grappleGraceCaida - dt);
		_grappleVaultTimer = Mathf.Max(0.0f, _grappleVaultTimer - dt);
		_saltoGraciaDespegue = Mathf.Max(0.0f, _saltoGraciaDespegue - dt);
		if (_pkRollSlideTimer > 0.0f) _pkRollSlideTimer = Mathf.Max(0.0f, _pkRollSlideTimer - dt);
		if (_colisionJugador?.Shape is CapsuleShape3D capJ)
		{
			bool bajaAltura = AgachadoEfectivo || _pkRollSlideTimer > 0.0f;
			float targetCapH = bajaAltura ? 0.72f : 1.80f;
			float targetCapY = bajaAltura ? 0.36f : 0.90f;
			if (Mathf.Abs(capJ.Height - targetCapH) > 0.002f)
			{
				float tCap = Mathf.Clamp(dt * (bajaAltura ? 24.0f : 12.0f), 0.0f, 1.0f);
				capJ.Height = Mathf.Lerp(capJ.Height, targetCapH, tCap);
				Vector3 cp = _colisionJugador.Position;
				cp.Y = Mathf.Lerp(cp.Y, targetCapY, tCap);
				_colisionJugador.Position = cp;
			}
		}

		// Alinear el cuerpo en Prone a la pendiente real de rampas y bordes de acera (evita que la rampa/acera se trague al avatar!)
		if (_avatarRig != null)
		{
			if (EnProne && !EnModoKatanaFight)
			{
				Vector3 fwdP = -GlobalTransform.Basis.Z;
				fwdP.Y = 0.0f;
				fwdP = fwdP.LengthSquared() > 0.001f ? fwdP.Normalized() : Vector3.Forward;
				float yCen = GlobalPosition.Y;
				float yAdel = MuestrearAlturaSuperficieProne(GlobalPosition + fwdP * 0.68f, yCen);
				float yAtras = MuestrearAlturaSuperficieProne(GlobalPosition - fwdP * 0.76f, yCen);
				float pitchRamp = Mathf.Atan2(yAdel - yAtras, 1.44f);
				float yBordeMax = Mathf.Max(yAdel, yAtras);
				float yLift = 0.06f + Mathf.Max(0.0f, yBordeMax - yCen) * 0.58f;
				_avatarRig.EstablecerAlineacionProne(pitchRamp, yLift, dt);
			}
			else
			{
				_avatarRig.EstablecerAlineacionProne(0.0f, 0.0f, dt);
			}
		}
		Vector3 vel = Velocity;
		bool soltoGrappleEsteFrame = false;
		if (_grappleActivo)
		{
			_grappleTimer -= dt;
			Vector3 deltaPies = _grappleDestino - GlobalPosition;
			float distHoriz = new Vector2(deltaPies.X, deltaPies.Z).Length();
			Vector3 deltaG = _grappleDestino - (GlobalPosition + Vector3.Up * 1.15f);
			float distG = deltaG.Length();
			bool saltoSuelta = Input.IsActionJustPressed("saltar");
			bool llegoAnclaje = distG < 2.45f || (distHoriz < 1.55f && deltaPies.Y <= 2.35f && deltaPies.Y >= -1.6f);
			if (_grappleTimer <= 0.0f || llegoAnclaje || saltoSuelta)
			{
				CancelarGrapple(porLlegadaOParapeto: llegoAnclaje && !saltoSuelta, porSaltoManual: saltoSuelta);
				vel = Velocity;
				soltoGrappleEsteFrame = true;
			}
			else
			{
				// Trayectoria en arco suave al acercarse al anclaje: apunta por encima del borde para superar
				// la cornisa/parapeto en lugar de estrellar al jugador en línea recta contra la pared
				bool subirAlAncla = _grappleNormal.Y < 0.55f || deltaPies.Y >= -0.35f;
				float factorArco = subirAlAncla ? Mathf.Clamp(1.0f - (distG - 2.4f) / 7.5f, 0.0f, 1.0f) : 0.0f;
				Vector3 objetivoPull = _grappleDestino + Vector3.Up * (subirAlAncla ? Mathf.Lerp(0.45f, 1.35f, factorArco) : 0.15f);
				Vector3 deltaPull = objetivoPull - (GlobalPosition + Vector3.Up * 0.95f);
				float distPull = Mathf.Max(0.01f, deltaPull.Length());
				float factorCerca = Mathf.Clamp((distG - 2.2f) / 7.0f, 0.42f, 1.0f);
				float velPull = Mathf.Lerp(17.5f, 32.0f, factorCerca);
				Vector3 vPull = (deltaPull / distPull) * velPull + Vector3.Up * (subirAlAncla ? Mathf.Lerp(2.4f, 3.8f, 1.0f - factorCerca) : 0.6f);
				if (IsOnWall() && subirAlAncla && deltaPies.Y > 0.2f)
				{
					// Si roza la fachada subiendo, deslizar verticalmente hacia el borde en lugar de trabarse contra el muro
					vPull.Y = Mathf.Max(vPull.Y, 15.0f);
				}
				if (vPull.Y > 21.0f) vPull.Y = 21.0f;
				Velocity = vPull;
				MoveAndSlide();
		if (EnProne && !EnModoKatanaFight)
		{
			ResolverEmpujeParedesProne();
		}
				if (IsOnWall() && subirAlAncla && distHoriz < 2.85f && deltaPies.Y <= 3.4f)
				{
					// Contacto con muro justo debajo del anclaje: ejecutar impulso de superación sobre el borde
					CancelarGrapple(porLlegadaOParapeto: true);
					ActualizarCableGrapple();
					return;
				}
				ActualizarCableGrapple();
				return;
			}
		}
		if (_climbCooldown > 0.0f) _climbCooldown = Mathf.Max(0.0f, _climbCooldown - dt);
		if (_pkCooldown > 0.0f) _pkCooldown = Mathf.Max(0.0f, _pkCooldown - dt);
		if (_pkImpulsoTimer > 0.0f) _pkImpulsoTimer = Mathf.Max(0.0f, _pkImpulsoTimer - dt);

		// Controles directos de Parkour en teclas superiores 1..6 (PC) y botones táctiles PK_* (Android)
		bool enSueloParkour = IsOnFloor() || _airTime < 0.12f;
		bool bloqueoModalParkour = DialogoMemeAbierto || SelectorTransmisionAbierto
			|| (_mundo?.DirectorParkour != null && _mundo.DirectorParkour.BloqueaMovimiento);
		int accMov = _pkAccionMovilPendiente;
		_pkAccionMovilPendiente = 0;
		if (!_climbActivo && !EnProne && !CargandoObjeto && _tiempoVueloEyeccion <= 0.0f
			&& !EnModoGeneral && !BinocularesActivos && !EnVehiculo && !_modoDron && !EnAsiento && !bloqueoModalParkour)
		{
			bool pk1 = (!_esMovil && Input.IsActionJustPressed("parkour_1")) || accMov == 1;
			bool pk2 = (!_esMovil && Input.IsActionJustPressed("parkour_2")) || accMov == 2;
			bool pk3 = (!_esMovil && Input.IsActionJustPressed("parkour_3")) || accMov == 3;
			bool pk4 = (!_esMovil && Input.IsActionJustPressed("parkour_4")) || accMov == 4;
			bool pk5 = (!_esMovil && Input.IsActionJustPressed("parkour_5")) || accMov == 5;

			if (pk1 && _pkCooldown <= 0.0f)
			{
				EjecutarParkourFrontFlipRun(ref vel, enSueloParkour);
			}
			else if (pk2 && enSueloParkour && _pkCooldown <= 0.0f)
			{
				EjecutarParkourFrontFlipParado(ref vel);
			}
			else if (pk3 && _pkCooldown <= 0.0f)
			{
				EjecutarParkourBackflip(ref vel, enSueloParkour);
			}
			else if (pk4 && enSueloParkour && _pkCooldown <= 0.0f)
			{
				EjecutarParkourRoll(ref vel, esAmortiguado: false, forzarClip: "pk_roll_acro");
			}
			else if (pk5 && enSueloParkour && _pkCooldown <= 0.0f)
			{
				EjecutarParkourRoll(ref vel, esAmortiguado: false, forzarClip: "pk_dive_roll");
			}

			bool quierePush = ((!_esMovil && Input.IsActionPressed("parkour_6")) || _pkEmpujeMovilActivo) && IsOnFloor();
			if (quierePush)
			{
				if (!_pkEmpujandoActivo)
				{
					_pkEmpujandoActivo = true;
					_avatarRig?.ReproducirAccionParkour("pk_push", 99.0f, speedScale: 1.15f, interrumpible: false);
					RedMultijugador.Instancia?.NotificarAccionKungFu("pk_push", 2.0f);
				}
				ProcesarEmpujeFisicoParkour(ref vel, dt);
			}
			else if (_pkEmpujandoActivo)
			{
				_pkEmpujandoActivo = false;
				_avatarRig?.DetenerAccionParkour();
			}
		}
		else if (_pkEmpujandoActivo)
		{
			_pkEmpujandoActivo = false;
			_avatarRig?.DetenerAccionParkour();
		}
		if (_climbActivo)
		{
			if (EstaMuerto || EnVehiculo || _modoDron || EnProne)
			{
				_climbActivo = false;
			}
			else
			{
				_climbTimer += dt;
				float u = Mathf.Clamp(_climbTimer / Mathf.Max(0.15f, _climbDur), 0.0f, 1.0f);
				// Primero asciende limpiamente por encima del borde (0..72%), luego avanza sobre la superficie (25..100%)
				float uY = Mathf.SmoothStep(0.0f, 1.0f, Mathf.Clamp(u / 0.72f, 0.0f, 1.0f));
				float uXZ = Mathf.SmoothStep(0.0f, 1.0f, Mathf.Clamp((u - 0.24f) / 0.76f, 0.0f, 1.0f));
				GlobalPosition = new Vector3(
					Mathf.Lerp(_climbInicio.X, _climbFin.X, uXZ),
					Mathf.Lerp(_climbInicio.Y, _climbFin.Y, uY),
					Mathf.Lerp(_climbInicio.Z, _climbFin.Z, uXZ)
				);
				Velocity = Vector3.Zero;
				if (u >= 1.0f)
				{
					_climbActivo = false;
					_climbCooldown = 0.30f;
					_estaSaltando = false;
					_airTime = 0.0f;
					_velCaidaMaxPie = 0.0f;
				}
				return;
			}
		}

		_jumpDebounceTimer = Mathf.Max(0.0f, _jumpDebounceTimer - dt);
		_jumpBufferTimer = Mathf.Max(0.0f, _jumpBufferTimer - dt);
		if (!soltoGrappleEsteFrame && _tiempoVueloEyeccion <= 0.0f && Input.IsActionJustPressed("saltar"))
		{
			if (EnProne)
			{
				EstablecerProne(false);
			}
			else
			{
				_jumpBufferTimer = 0.16f;
			}
		}

		bool enSueloAhora = IsOnFloor();
		if (!enSueloAhora)
		{
			vel.Y -= _gravedad * dt;
			_airTime += dt;
			_velCaidaMaxPie = Mathf.Max(_velCaidaMaxPie, -vel.Y);
			bool cayendoLibre = (_airTime > 0.30f && vel.Y < -1.8f) || vel.Y < -4.4f;
			_avatarRig?.EstablecerCaidaLibre(cayendoLibre);

			// Auto-trepado (ClimbUp_1m) al saltar hacia adelante contra un muro/auto/repisa de ~0.5..1.45m
			if (_tiempoVueloEyeccion <= 0.0f && !EnProne && !CargandoObjeto && _airTime > 0.04f && _airTime < 0.48f &&
				(inputDir.Y < -0.25f || _jumpBufferTimer > 0.0f) && IntentarIniciarClimb1m())
			{
				return;
			}
		}
		else
		{
			_avatarRig?.EstablecerCaidaLibre(false);
			// Parkour Roll amortiguado al caer desde altura si el jugador mantiene avance (W) o tecla [4]/[5]
			bool rollAmortiguado = !EnProne && !CargandoObjeto && _tiempoVueloEyeccion <= 0.0f
				&& _velCaidaMaxPie >= 7.2f
				&& (inputDir.Y < -0.35f || Input.IsActionPressed("parkour_4") || Input.IsActionPressed("parkour_5"));
			if (rollAmortiguado)
			{
				EjecutarParkourRoll(ref vel, esAmortiguado: true);
			}

			// Física real de caída libre a pie: desde techos altos (> ~5.5m, v >= 10.8 m/s) produce daño y posibles fracturas
			bool enGraciaGancho = _grappleGraceCaida > 0.0f && _velCaidaMaxPie < 15.0f;
			if (!ModoMisionParkour && _velCaidaMaxPie >= 10.8f && !enGraciaGancho && _tiempoVueloEyeccion <= 0.0f && !ModoSandbox)
			{
				float danoCaidaPie = Mathf.Clamp((_velCaidaMaxPie - 10.0f) * 7.4f, 8.0f, 98.0f);
				if (rollAmortiguado) danoCaidaPie *= 0.35f; // El Parkour Roll absorbe 65% del impacto!
				AplicarSacudida(Mathf.Clamp(danoCaidaPie * 0.015f, 0.16f, 0.95f));
				Salud = Mathf.Max(0.0f, Salud - danoCaidaPie);
				ActualizarBarraSaludSuperior();
				_tiempoSinDano = 0.0f;
				_flashDano = Mathf.Clamp(_flashDano + (rollAmortiguado ? 0.25f : 0.55f), 0.0f, 0.90f);
				_gestor?.Audio?.ReproducirDanoJugador();
				if (!rollAmortiguado) _avatarRig?.ReproducirImpacto();
				_combate?.MostrarAlerta(rollAmortiguado
					? $"🤸 PARKOUR ROLL AMORTIGUADO (-{danoCaidaPie:F0} HP)"
					: $"⚠ ¡CAÍDA FUERTE! (-{danoCaidaPie:F0} HP)", 2.2f);
				if (Salud <= 0.0f)
				{
					_velCaidaMaxPie = 0.0f;
					Morir("Caída de gran altura");
					return;
				}
				if (!rollAmortiguado && danoCaidaPie >= 34.0f && Salud < 60.0f)
				{
					ActivarEmergenciaEnfermeria("FRACTURAS POR CAÍDA", 0.52f);
				}
				else if (!EnProne && !rollAmortiguado)
				{
					// Tras sobrevivir a una caída muy fuerte: animación real de levantarse del suelo (LayToIdle)
					_avatarRig?.ReproducirLevantarseDelSuelo();
				}
			}
			if (_airTime > 0.22f && _velCaidaMaxPie > 2.4f && !rollAmortiguado)
			{
				_gestor?.Audio?.ReproducirAterrizajePie(_velCaidaMaxPie);
			}
			if (!EnProne && _tiempoVueloEyeccion <= 0.0f && !rollAmortiguado)
			{
				if (_velCaidaMaxPie >= 9.0f)
				{
					_avatarRig?.NotificarAterrizaje(fuerte: true);
					AplicarSacudida(0.18f);
					_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.08f, Vector3.Up * 1.1f, 0.24f, 0.85f, 0.42f, new Color(0.76f, 0.72f, 0.64f, 0.72f), false);
				}
				else if (_velCaidaMaxPie >= 4.4f || _airTime >= 0.44f)
				{
					_avatarRig?.NotificarAterrizaje(fuerte: false);
				}
			}
			_velCaidaMaxPie = 0.0f;
			_airTime = 0.0f;
			if (_saltoGraciaDespegue <= 0.0f && vel.Y <= 0.0f)
			{
				_estaSaltando = false;
			}
			if (vel.Y <= 0.0f) vel.Y = -0.50f; // Firmeza al suelo en aceras/escaleras idéntica a D:\o_s_s
		}

		if (_tiempoVueloEyeccion <= 0.0f && _jumpBufferTimer > 0.0f && enSueloAhora && _jumpDebounceTimer <= 0.0f && !EnProne)
		{
			// Si hay una repisa/muro/auto de ~0.5..1.45m justo enfrente al pulsar Saltar, treparlo directamente con ClimbUp_1m!
			if (!CargandoObjeto && IntentarIniciarClimb1m())
			{
				return;
			}
			vel.Y = VelocidadSalto * (ModoMisionParkour ? Mathf.Clamp(1.0f + (MultiplicadorFlowParkour - 1.0f) * 0.45f, 1.0f, 1.24f) : 1.0f);
			_estaSaltando = true;
			_saltoGraciaDespegue = 0.16f;
			_airTime = 0.0f;
			_jumpBufferTimer = 0.0f;
			_jumpDebounceTimer = 0.22f;
			_timerPasoPie = 0.0f;
			float velHorizMag = new Vector2(vel.X, vel.Z).Length();
			bool corriendoSalto = velHorizMag > 4.2f;
			bool esSprintFrontFlip = !CargandoObjeto && inputDir.Y < -0.35f
				&& (Input.IsActionPressed("correr") || velHorizMag > 5.4f) && _pkCooldown <= 0.0f;
			bool esBackflip = !CargandoObjeto && inputDir.Y > 0.35f && _pkCooldown <= 0.0f;
			if (esSprintFrontFlip)
			{
				EjecutarParkourFrontFlipRun(ref vel, enSuelo: true);
			}
			else if (esBackflip)
			{
				EjecutarParkourBackflip(ref vel, enSuelo: true);
			}
			else
			{
				_avatarRig?.IniciarSaltoInmediato(corriendoSalto);
				_gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: false);
			}
		}

		if (_tiempoVueloEyeccion > 0.0f)
		{
			_tiempoVueloEyeccion -= dt;
			_velCaidaMaxEyeccion = Mathf.Max(_velCaidaMaxEyeccion, -vel.Y);
			float dragAire = IsOnFloor() ? 14.0f : 0.45f;
			vel.X = Mathf.MoveToward(vel.X, 0.0f, dragAire * dt);
			vel.Z = Mathf.MoveToward(vel.Z, 0.0f, dragAire * dt);
			Velocity = vel;
			MoveAndSlide();
		if (EnProne && !EnModoKatanaFight)
		{
			ResolverEmpujeParedesProne();
		}
			if (IsOnFloor())
			{
				if (_velCaidaMaxEyeccion > 9.5f)
				{
					float danoCaida = Mathf.Clamp((_velCaidaMaxEyeccion - 8.5f) * 2.2f, 5.0f, 34.0f);
					AplicarSacudida(0.45f);
					RecibirDano(danoCaida);
				}
				_tiempoVueloEyeccion = 0.0f;
				_velCaidaMaxEyeccion = 0.0f;
			}
			return;
		}

		if (_cooldownResbalon > 0.0f) _cooldownResbalon -= dt;

		// Evaluar superficie real bajo los pies (asfalto mojado, charco de agua, grasa/aceite, lodo)
		float humedad = _mundo?.Clima?.HumedadSuperficie ?? 0.0f;
		_superficieActual = (enSueloAhora && _mundo?.Ambientacion != null)
			? _mundo.Ambientacion.EvaluarSuperficieEn(GlobalPosition, humedad)
			: new AmbientacionMaracay.InfoSuperficie(AmbientacionMaracay.TipoSuperficiePeligro.Ninguna, 1.0f, 0.0f, 1.0f, "");

		// Si estamos en medio de un resbalón físico real: inercia deslizando sobre el piso mojado/grasa/lodo
		if (_timerResbalon > 0.0f)
		{
			_timerResbalon -= dt;
			float fricResbalon = Mathf.Lerp(2.4f, 6.8f, _superficieActual.CoefAgarre);
			_velResbalon = _velResbalon.MoveToward(Vector3.Zero, fricResbalon * dt);
			vel.X = _velResbalon.X;
			vel.Z = _velResbalon.Z;
			Velocity = vel;
			MoveAndSlide();
		if (EnProne && !EnModoKatanaFight)
		{
			ResolverEmpujeParedesProne();
		}
			return;
		}

		Vector3 dir = (Transform.Basis * new Vector3(inputDir.X, 0.0f, inputDir.Y));
		float magInput = Mathf.Clamp(inputDir.Length(), 0.0f, 1.0f);
		bool moviendo = magInput > 0.05f;
		dir = moviendo ? dir.Normalized() : Vector3.Zero;

		// Guardia agachada samurai: si presiona movimiento (W/A/S/D o joystick móvil) y no bloquea, se levanta y camina/trota/corre;
		// al soltar el movimiento vuelve a agacharse automáticamente.
		if (EnProne && EnModoKatanaFight)
		{
			bool bloqueandoKat = _kfBloqueando || _kfBloqueoMovil;
			if (moviendo && !bloqueandoKat)
			{
				_katanaCrouchLevantado = true;
				_timerRetornoKatanaCrouch = 0.14f;
			}
			else if (_katanaCrouchLevantado)
			{
				_timerRetornoKatanaCrouch -= dt;
				if (_timerRetornoKatanaCrouch <= 0.0f)
				{
					_katanaCrouchLevantado = false;
				}
			}
		}
		else
		{
			_katanaCrouchLevantado = false;
			_timerRetornoKatanaCrouch = 0.0f;
		}

		// Determinar marcha solicitada (Caminar / Trote / Correr — en Prone cuerpo a tierra se limita a gateo sin gastar estamina)
		ModoMarchaPie marchaDeseada = AgachadoEfectivo
			? (_sinArmaCasual ? ModoMarchaPie.Casual : ModoMarchaPie.Caminar)
			: ModoMarchaPie.Caminar;
		if (moviendo && !AgachadoEfectivo)
		{
			if (ModoColisionAr)
			{
				// En COLISIÓN AR solo se corre (sin cambiar a caminar/trote/prone y sin cansancio!)
				marchaDeseada = ModoMarchaPie.Correr;
			}
			else if (_tactil != null && _tactil.Activo)
			{
				int mm = _tactil.ModoMarchaMovil;
				if (mm == 2 && magInput > 0.65f) marchaDeseada = ModoMarchaPie.Correr;
				else if ((mm == 1 || mm == 2) && magInput > 0.45f) marchaDeseada = ModoMarchaPie.Trote;
				else marchaDeseada = ModoMarchaPie.Caminar;
			}
			else
			{
				// Sprint inteligente en [Q]: puedes mantener Q O darle un toque mientras avanzas con W
				// (evita el ghosting físico de teclado W+Q+1 / W+Q+2 para ejecutar Parkour [1] y [2] corriendo!)
				if (Input.IsActionJustPressed("correr")) _sprintLatchPc = true;
				if (Input.IsActionPressed("correr") || _sprintLatchPc) marchaDeseada = ModoMarchaPie.Correr;
				else marchaDeseada = _modoMarchaPc == ModoMarchaPie.Casual ? ModoMarchaPie.Caminar : _modoMarchaPc;
			}
		}
		else
		{
			_sprintLatchPc = false;
		}

		if (AgotadoEstamina && (marchaDeseada == ModoMarchaPie.Correr || marchaDeseada == ModoMarchaPie.Trote))
		{
			marchaDeseada = ModoMarchaPie.Caminar;
		}
		// Con objeto pesado (>= 7.5 kg, ej. bombona de 18 kg) no se puede esprintar
		if (CargandoObjeto && _objetoCargado.Mass >= 7.5f && marchaDeseada == ModoMarchaPie.Correr)
		{
			marchaDeseada = ModoMarchaPie.Caminar;
		}
		MarchaActual = AgachadoEfectivo ? (_sinArmaCasual ? ModoMarchaPie.Casual : ModoMarchaPie.Caminar) : (moviendo ? marchaDeseada : ModoMarchaPie.Caminar);

		// Calcular pendiente real del terreno/escalera en la dirección de avance
		Vector3 floorN = enSueloAhora ? GetFloorNormal() : Vector3.Up;
		float sinPendiente = (enSueloAhora && moviendo)
			? Mathf.Clamp(-dir.Dot(new Vector3(floorN.X, 0.0f, floorN.Z)), -0.85f, 0.85f)
			: 0.0f;
		_pendienteActual = Mathf.Lerp(_pendienteActual, sinPendiente, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));

		// Rendimiento físico real según pendiente y tipo de superficie (cuestas empinadas y lodo reducen velocidad)
		float factorPendienteVel = 1.0f;
		if (_pendienteActual > 0.07f)
		{
			factorPendienteVel = Mathf.Clamp(1.0f - (_pendienteActual - 0.06f) * (_enEscalera ? 0.85f : 0.72f), 0.46f, 1.0f);
		}
		else if (_pendienteActual < -0.09f)
		{
			factorPendienteVel = Mathf.Clamp(1.0f + (-_pendienteActual - 0.08f) * 0.25f, 1.0f, 1.12f);
		}
		float factorFatigaVel = AgotadoEstamina ? 0.90f : 1.0f;
		float factorPesoCarga = CargandoObjetoPesado
			? Mathf.Clamp(1.0f - (_objetoCargado.Mass / 36.0f), 0.48f, 0.90f)
			: 1.0f;

		float velocidadBase = AgachadoEfectivo
			? VelocidadProne
			: (MarchaActual switch
			{
				ModoMarchaPie.Correr => VelocidadCorrer,
				ModoMarchaPie.Trote => VelocidadTrote,
				ModoMarchaPie.Casual => VelocidadCasual,
				_ => VelocidadCaminar
			});
		float factorFlowParkour = ModoMisionParkour ? Mathf.Clamp(MultiplicadorFlowParkour, 1.0f, 1.38f) : 1.0f;
		float velocidadObj = velocidadBase * factorPendienteVel * _superficieActual.ResistenciaRodadura * factorFatigaVel * factorPesoCarga * factorFlowParkour;

		// Tracción / inercia horizontal según agarre del piso (seco = respuesta instantánea; mojado/lodo/grasa = deslizamiento inercial)
		float agarre = enSueloAhora ? _superficieActual.CoefAgarre : 0.45f;
		bool enArcoGancho = !enSueloAhora && _grappleVaultTimer > 0.0f;
		if (dir != Vector3.Zero)
		{
			if (agarre >= 0.92f)
			{
				vel.X = dir.X * velocidadObj;
				vel.Z = dir.Z * velocidadObj;
			}
			else
			{
				float tasaAcel = enArcoGancho ? 9.5f : Mathf.Lerp(4.2f, 24.0f, agarre);
				vel.X = Mathf.MoveToward(vel.X, dir.X * velocidadObj, tasaAcel * dt);
				vel.Z = Mathf.MoveToward(vel.Z, dir.Z * velocidadObj, tasaAcel * dt);
			}
		}
		else
		{
			// Durante el arco de superación del gancho conservar la inercia horizontal suave para aterrizar sobre la cornisa/azotea
			float tasaFreno = enArcoGancho ? 2.2f : velocidadObj * Mathf.Lerp(2.4f, 10.0f, agarre);
			vel.X = Mathf.MoveToward(vel.X, 0.0f, tasaFreno * dt);
			vel.Z = Mathf.MoveToward(vel.Z, 0.0f, tasaFreno * dt);
		}

		// Fuerzas reales de Extreme Weather (ráfagas huracanadas y succión/elevación del Tornado EF-4 al aire libre)
		// + resistencia aerodinámica al caminar/saltar contra viento fuerte (lluvia, tormenta, ventisca, huracán)
		if (_mundo?.Clima != null && !_mundo.Clima.PuntoBajoTechoEdificio(GlobalPosition + Vector3.Up * 0.9f))
		{
			Vector3 vientoM = _mundo.Clima.ObtenerVectorVientoMundo();
			float vSpd = vientoM.Length();
			if (vSpd >= 3.2f)
			{
				float fuerza01 = Mathf.Clamp(vSpd / 28.0f, 0.0f, 1.0f);
				Vector3 dirV = vientoM / vSpd;
				if (enSueloAhora && dir != Vector3.Zero)
				{
					float dotV = dir.Dot(dirV);
					if (dotV < 0.0f)
					{
						float frenado = 1.0f - (-dotV) * fuerza01 * 0.36f;
						vel.X *= frenado;
						vel.Z *= frenado;
					}
					else if (dotV > 0.0f)
					{
						float boost = 1.0f + dotV * fuerza01 * 0.08f;
						vel.X *= boost;
						vel.Z *= boost;
					}
				}
				else if (!enSueloAhora)
				{
					vel.X += vientoM.X * 0.14f * dt;
					vel.Z += vientoM.Z * 0.14f * dt;
				}
			}
		}

		if (_mundo?.Clima?.Extremo != null)
		{
			Vector3 empClima = _mundo.Clima.Extremo.CalcularEmpujeJugadorPie(GlobalPosition, out bool enNucleoTor);
			if (empClima.LengthSquared() > 0.001f)
			{
				vel.X += empClima.X * (enNucleoTor ? dt * 2.2f : dt * 1.15f);
				vel.Z += empClima.Z * (enNucleoTor ? dt * 2.2f : dt * 1.15f);
				if (enNucleoTor && empClima.Y > 0.1f)
				{
					vel.Y = Mathf.Clamp(vel.Y + empClima.Y * dt, -18.0f, 12.5f);
					_grappleGraceCaida = Mathf.Max(_grappleGraceCaida, 0.35f);
				}
			}
		}

		// Bullet-Time Aéreo de Misión FRANCO (EXCLUSIVO en modo Solo — nunca en Online!)
		if (ModoMisionFranco && !EsMultijugador)
		{
			double nowSec = Time.GetTicksUsec() * 1e-6;
			float dtReal = _ultimoTickRealFranco > 0.0 ? Mathf.Clamp((float)(nowSec - _ultimoTickRealFranco), 0.0f, 0.10f) : 0.016f;
			_ultimoTickRealFranco = nowSec;
			if (_francoBulletTimeCooldown > 0.0f) _francoBulletTimeCooldown = Mathf.Max(0.0f, _francoBulletTimeCooldown - dtReal);
			if (_francoVentanaAereaGancho > 0.0f)
			{
				_francoVentanaAereaGancho = enSueloAhora ? 0.0f : Mathf.Max(0.0f, _francoVentanaAereaGancho - dtReal);
			}
			bool apuntandoAire = (!enSueloAhora) && _armaActual == ArmaTipo.Sniper50Cal && (_fovObjetivo < FovNormal - 3.5f);
			if (_francoBulletTimeRestante > 0.0f)
			{
				_francoBulletTimeRestante -= dtReal;
				if (enSueloAhora || !apuntandoAire || _francoBulletTimeRestante <= 0.0f)
				{
					_francoBulletTimeRestante = 0.0f;
					_francoBulletTimeCooldown = 10.0f;
					Engine.TimeScale = 1.0;
				}
			}
			else if (_francoVentanaAereaGancho > 0.0f && apuntandoAire && _francoBulletTimeCooldown <= 0.0f)
			{
				_francoBulletTimeRestante = 1.5f;
				Engine.TimeScale = 0.30;
				_combate?.MostrarAlerta("⏱ BULLET-TIME AÉREO (1.5s)", 1.1f);
			}
		}

		if (EnAgarreKungFu)
		{
			vel.X = 0.0f;
			vel.Z = 0.0f;
		}
		else if (_pkImpulsoTimer > 0.0f)
		{
			vel.X = _pkImpulsoVel.X;
			vel.Z = _pkImpulsoVel.Z;
		}
		else if (_pkEmpujandoActivo)
		{
			Vector3 fwdP = -GlobalTransform.Basis.Z;
			fwdP.Y = 0.0f;
			fwdP = fwdP.LengthSquared() > 0.001f ? fwdP.Normalized() : Vector3.Forward;
			float velPush = inputDir.Y < -0.1f ? 2.15f : 1.35f;
			vel.X = fwdP.X * velPush;
			vel.Z = fwdP.Z * velPush;
		}

		Velocity = vel;
		Vector3 posAntes = GlobalPosition;
		Vector3 velHorizPre = new Vector3(vel.X, 0.0f, vel.Z);
		MoveAndSlide();
		if (EnProne && !EnModoKatanaFight)
		{
			ResolverEmpujeParedesProne();
		}

		if (IsOnFloor() && !EstaMuerto && !EnVehiculo && !EnAsiento && (Velocity.X * Velocity.X + Velocity.Z * Velocity.Z) > 0.25f)
		{
			_mundo?.Clima?.Nieve?.RegistrarPasoNieve(GetInstanceId(), GlobalPosition, -GlobalTransform.Basis.Z, EnProne);
		}

		// Protección anti-catapulta Jolt (evita salir disparado a km de altura al rozar edificios hundiéndose o escombros dinámicos)
		if (!float.IsFinite(Velocity.X) || !float.IsFinite(Velocity.Y) || !float.IsFinite(Velocity.Z))
		{
			Velocity = Vector3.Zero;
		}
		else if (Velocity.LengthSquared() > 48.0f * 48.0f)
		{
			Vector3 vClamp = Velocity;
			Vector2 vH = new Vector2(vClamp.X, vClamp.Z);
			if (vH.Length() > 36.0f) vH = vH.Normalized() * 36.0f;
			Velocity = new Vector3(vH.X, Mathf.Clamp(vClamp.Y, -46.0f, 24.0f), vH.Y);
		}
		if (!float.IsFinite(GlobalPosition.X) || !float.IsFinite(GlobalPosition.Y) || !float.IsFinite(GlobalPosition.Z) ||
			GlobalPosition.DistanceSquaredTo(posAntes) > 45.0f * 45.0f)
		{
			GlobalPosition = posAntes + Vector3.Up * 0.35f;
			Velocity = Vector3.Zero;
		}

		// Arrastre físico sobre techo de vehículo o autobús en movimiento (roof-surfing):
		// Si el jugador está parado sobre un VehiculoUrbano en marcha, viaja sobre su techo con su velocidad y giro!
		if (IsOnFloor() && _tiempoVueloEyeccion <= 0.0f && !_estaSaltando)
		{
			VehiculoUrbano vehSoporte = null;
			for (int ci = 0; ci < GetSlideCollisionCount(); ci++)
			{
				var kc = GetSlideCollision(ci);
				if (kc.GetNormal().Y > 0.55f && kc.GetCollider() is Node colNode)
				{
					vehSoporte = VehiculoUrbano.ResolverDesdeCollider(colNode, out _, out _);
					if (vehSoporte != null) break;
				}
			}
			if (vehSoporte != null && !vehSoporte.Freeze && !vehSoporte.Destruido && vehSoporte.LinearVelocity.LengthSquared() > 0.09f)
			{
				Vector3 vVeh = vehSoporte.LinearVelocity.LimitLength(36.0f);
				Vector3 rel = (GlobalPosition - vehSoporte.GlobalPosition).LimitLength(6.0f);
				Vector3 tangRot = vehSoporte.AngularVelocity.LimitLength(6.0f).Cross(rel);
				Vector3 dRoof = new Vector3((vVeh.X + tangRot.X) * dt, 0.0f, (vVeh.Z + tangRot.Z) * dt).LimitLength(1.6f);
				GlobalPosition += dRoof;
			}
		}

		// Salpicaduras visuales sutiles al trotar/correr sobre calles inundadas (Extreme Weather)
		if (enSueloAhora && moviendo && (_mundo?.Clima?.NivelInundacion ?? 0.0f) > 0.24f && _superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.CharcoAgua && GD.Randf() < dt * 7.5f)
		{
			_gestor?.CrearPuffVfx(
				GlobalPosition + new Vector3((float)GD.RandRange(-0.22, 0.22), 0.12f, (float)GD.RandRange(-0.22, 0.22)),
				Vector3.Up * (float)GD.RandRange(1.2, 2.4) - dir * 0.8f,
				0.08f,
				0.42f,
				0.26f,
				new Color(0.76f, 0.90f, 1.0f, 0.62f),
				false
			);
		}

		Vector3 deltaReal = GlobalPosition - posAntes;
		float avanceHorizReal = new Vector2(deltaReal.X, deltaReal.Z).Length();
		float subidaVerticalReal = deltaReal.Y;

		// Detectar si estamos pisando escaleras de concreto dentro de un edificio
		bool tocoEscaleraAhora = false;
		for (int ci = 0; ci < GetSlideCollisionCount(); ci++)
		{
			var colSlide = GetSlideCollision(ci);
			var colObj = colSlide.GetCollider();
			Vector3 nCol = colSlide.GetNormal();
			if (colObj is PiezaEstructural pzCol && pzCol.Tipo == TipoPiezaEstructural.Escalera && nCol.Y > 0.35f)
			{
				tocoEscaleraAhora = true;
			}
			if (colObj is CorotoReactivo corotoEmpuje)
			{
				Vector3 empuje = -nCol;
				empuje.Y = 0.0f;
				corotoEmpuje.DespertarYEmpujar(empuje * Mathf.Clamp(corotoEmpuje.Mass, 4.0f, 30.0f) * 0.9f, colSlide.GetPosition(), _gestor);
			}

			// Física de tropiezo / impacto al correr (Sprint) contra obstáculos, escombros, muebles o muros
			if (!ModoColisionAr && MarchaActual == ModoMarchaPie.Correr && _cooldownTropiezo <= 0.0f && !ModoSandbox && Mathf.Abs(nCol.Y) < 0.45f)
			{
				float vChoque = -velHorizPre.Dot(nCol);
				bool esObstaculoFisico = colObj is CorotoReactivo || colObj is RigidBody3D || (colObj is Node nc && nc.HasMeta("is_carros_ambient"));
				float umbral = esObstaculoFisico ? 7.6f : 11.4f;
				if (vChoque >= umbral)
				{
					float danoTrop = Mathf.Clamp((vChoque - (umbral - 2.2f)) * 1.65f, 5.0f, 19.0f);
					_cooldownTropiezo = 1.45f;
					Velocity = new Vector3(nCol.X, 0.0f, nCol.Z).Normalized() * 4.2f + Vector3.Up * 1.4f;
					AplicarSacudida(0.32f);
					_avatarRig?.ReproducirImpacto();
					Salud = Mathf.Max(0.0f, Salud - danoTrop);
					ActualizarBarraSaludSuperior();
					_tiempoSinDano = 0.0f;
					_flashDano = Mathf.Clamp(_flashDano + 0.38f, 0.0f, 0.85f);
					_gestor?.Audio?.ReproducirDanoJugador();
					_combate?.MostrarAlerta(esObstaculoFisico
						? $"⚠ ¡TROPEZASTE CORRIENDO! (-{danoTrop:F0} HP)"
						: $"⚠ ¡IMPACTO CONTRA OBSTÁCULO CORRIENDO! (-{danoTrop:F0} HP)", 2.0f);
					if (Salud <= 0.0f)
					{
						Morir("Traumatismo por golpe al correr");
						return;
					}
					break;
				}
			}
		}
		_enEscalera = tocoEscaleraAhora;

		// Actualizar consumo y recuperación fisiológica de estamina (Caminar/Trote/Correr + Cuestas + Escaleras)
		float gradoSubidaEfectivo = Mathf.Max(_pendienteActual, avanceHorizReal > 0.005f ? Mathf.Clamp(subidaVerticalReal / avanceHorizReal, 0.0f, 1.0f) : 0.0f);
		ActualizarEstaminaYEscaleras(dt, moviendo, gradoSubidaEfectivo, subidaVerticalReal);

		// Actualizar sonido realista de pasos al caminar, trotar, correr o subir escaleras
		float velHorizPie = new Vector2(Velocity.X, Velocity.Z).Length();
		ActualizarSonidoPasos(dt, enSueloAhora, moviendo, velHorizPie);

		// Evaluar resbalones físicos reales sobre mojado / charcos / grasa / lodo (mayor riesgo corriendo, girando o bajando cuesta)
		if (enSueloAhora && moviendo && _superficieActual.RiesgoResbalon > 0.05f)
		{
			float velHorizActual = velHorizPie;
			if (_cooldownResbalon <= 0.0f && velHorizActual >= 4.4f)
			{
				float giroBrusco = _ultDirHoriz.LengthSquared() > 0.1f ? Mathf.Clamp(1.0f - dir.Dot(_ultDirHoriz), 0.0f, 2.0f) : 0.0f;
				float factorBajada = _pendienteActual < -0.07f ? 1.45f : 1.0f;
				float factorVel = Mathf.Clamp((velHorizActual - 3.8f) / 8.0f, 0.25f, 1.85f);
				// En grasa/aceite casi cualquiera que trote/corra resbala; en agua/mojado depende de velocidad y giro brusco
				float tasaInest = _superficieActual.RiesgoResbalon * factorVel * factorBajada * (0.65f + giroBrusco * 3.2f);
				_acumInestabilidadPiso += tasaInest * dt;

				float umbralResb = _superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite
					? 0.24f
					: (_superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.Lodo ? 0.58f : 0.85f);
				if (_acumInestabilidadPiso >= umbralResb)
				{
					_acumInestabilidadPiso = 0.0f;
					_cooldownResbalon = 3.2f;
					_timerResbalon = Mathf.Clamp(0.48f + (1.0f - _superficieActual.CoefAgarre) * 0.52f, 0.48f, 0.92f);
					Vector3 lateral = new Vector3(-dir.Z, 0.0f, dir.X) * (GD.Randf() > 0.5f ? 1.0f : -1.0f);
					_velResbalon = (dir * 0.85f + lateral * 0.45f).Normalized() * Mathf.Clamp(velHorizActual * 0.88f, 4.5f, 11.5f);
					AplicarSacudida(0.36f);
					_avatarRig?.ReproducirImpacto();

					// Si resbalaste corriendo rápido en grasa/aceite o bajando en mojado -> raspón real
					if (!ModoSandbox && (velHorizActual >= 9.5f || _superficieActual.Tipo == AmbientacionMaracay.TipoSuperficiePeligro.GrasaAceite && velHorizActual >= 6.8f))
					{
						float danoResb = Mathf.Clamp((velHorizActual - 5.5f) * 1.15f, 4.0f, 12.0f);
						Salud = Mathf.Max(0.0f, Salud - danoResb);
						ActualizarBarraSaludSuperior();
						_tiempoSinDano = 0.0f;
						_flashDano = Mathf.Clamp(_flashDano + 0.30f, 0.0f, 0.80f);
						_gestor?.Audio?.ReproducirDanoJugador();
						_combate?.MostrarAlerta($"⚠ ¡RESBALASTE EN {_superficieActual.Etiqueta}! (-{danoResb:F0} HP)", 2.4f);
						if (Salud <= 0.0f)
						{
							Morir($"Caída por resbalón en {_superficieActual.Etiqueta}");
							return;
						}
					}
					else
					{
						_combate?.MostrarAlerta($"⚠ ¡RESBALÓN EN {_superficieActual.Etiqueta}!", 2.0f);
					}
				}
			}
		}
		else
		{
			_acumInestabilidadPiso = Mathf.MoveToward(_acumInestabilidadPiso, 0.0f, dt * 1.2f);
		}
		if (moviendo) _ultDirHoriz = dir;

		// Subida automática de brocales, bordes elevados de asfalto y escombros bajos (sin tener que saltar ni quedar encerrado)
		if (dir != Vector3.Zero && IsOnFloor())
		{
			Vector3 avance = GlobalPosition - posAntes;
			avance.Y = 0.0f;
			float esperado = velocidadObj * dt;
			if (esperado > 0.005f && avance.Length() < esperado * 0.70f)
			{
				bool tocoEscalon = false;
				for (int i = 0; i < GetSlideCollisionCount(); i++)
				{
					var col = GetSlideCollision(i);
					var colNode = col.GetCollider();
					if (colNode is VehiculoUrbano) continue;
					if (colNode is Node n && n.HasMeta("is_road_surface"))
					{
						tocoEscalon = true;
						break;
					}
					if (Mathf.Abs(col.GetNormal().Y) < 0.65f) tocoEscalon = true;
				}

				if (tocoEscalon)
				{
					Vector3 paso = dir * Mathf.Max(esperado, 0.28f);
					foreach (float h in new[] { 0.38f, 0.72f, 0.96f })
					{
						Transform3D tUp = GlobalTransform;
						tUp.Origin = posAntes + Vector3.Up * h;
						if (!TestMove(tUp, paso))
						{
							Vector3 sobre = tUp.Origin + paso;
							var space = GetWorld3D().DirectSpaceState;
							var q = PhysicsRayQueryParameters3D.Create(sobre + Vector3.Up * 0.25f, sobre + Vector3.Down * (h + 0.55f));
							q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
							var hit = space.IntersectRay(q);
							if (hit.Count > 0)
							{
								Vector3 hp = hit["position"].AsVector3();
								if (hp.Y - posAntes.Y <= 1.02f)
								{
									GlobalPosition = new Vector3(sobre.X, hp.Y + 0.03f, sobre.Z);
									break;
								}
							}
						}
					}
				}
			}
		}
	}

	/// <summary>
	/// Fisiología real de resistencia y recuperación:
	/// - Caminar en plano = 0 gasto (puede caminar sin cansarse e incluso recuperar aire).
	/// - Trote = gasto aeróbico moderado (~19s en plano); Correr = gasto anaeróbico rápido (~7s en plano).
	/// - Subir pendientes pronunciadas o escaleras en edificios altos multiplica fuertemente el desgaste (incluso caminando en escaleras).
	/// - El tiempo de recuperación depende de cuánta fatiga/deuda de oxígeno acumulaste y si estás quieto o caminando.
	/// </summary>
	private void ActualizarEstaminaYEscaleras(float dt, bool moviendo, float gradoSubida, float subidaVerticalReal)
	{
		if (ModoSandbox || ModoColisionAr)
		{
			Estamina = EstaminaMax;
			AgotadoEstamina = false;
			_fatigaProfunda = 0.0f;
			return;
		}

		bool subiendoEscalera = _enEscalera && moviendo && (gradoSubida > 0.12f || subidaVerticalReal > 0.008f);
		bool subiendoCuestaFuerte = moviendo && gradoSubida > 0.14f;

		if (subiendoEscalera && subidaVerticalReal > 0.0f)
		{
			_metrosEscaleraAcum += subidaVerticalReal;
			_timerEscaleraReset = 4.0f;
			int pisosSubidos = Mathf.FloorToInt(_metrosEscaleraAcum / 3.12f);
			if (pisosSubidos >= 3 && pisosSubidos >= _ultimoAvisoPisos + 3)
			{
				_ultimoAvisoPisos = pisosSubidos;
				_combate?.MostrarAlerta($"🪜 Has subido ~{pisosSubidos} pisos por escaleras — fatiga acumulada", 2.2f);
			}
		}
		else if (_timerEscaleraReset > 0.0f)
		{
			_timerEscaleraReset -= dt;
			if (_timerEscaleraReset <= 0.0f)
			{
				_metrosEscaleraAcum = 0.0f;
				_ultimoAvisoPisos = 0;
			}
		}

		float gasto = 0.0f;
		if (moviendo)
		{
			float multPend = 1.0f + Mathf.Max(0.0f, gradoSubida - 0.09f) * (_enEscalera ? 2.2f : 1.45f);
			float bonusPisos = subiendoEscalera ? Mathf.Clamp(_metrosEscaleraAcum * 0.022f, 0.0f, 0.55f) : 0.0f;

			if (MarchaActual == ModoMarchaPie.Correr)
			{
				// Sprint atlético real: ~20-21s continuos en plano antes de agotarse
				gasto = 4.8f * (multPend + bonusPisos);
			}
			else if (MarchaActual == ModoMarchaPie.Trote)
			{
				// Trote aeróbico sostenido: ~48s continuos en plano
				gasto = 2.1f * (multPend + bonusPisos * 0.6f);
			}
			else if (subiendoEscalera && _metrosEscaleraAcum >= 6.0f)
			{
				// Caminar en plano o colinas normales NO cansa; solo tras subir >=2 pisos seguidos por escaleras hay fatiga suave
				gasto = 1.4f * (1.0f + bonusPisos);
			}
		}

		if (gasto > 0.01f)
		{
			Estamina = Mathf.Max(0.0f, Estamina - gasto * dt);
			float intensidadEsfuerzo = Mathf.Clamp(gasto / 14.0f, 0.12f, 1.15f);
			_fatigaProfunda = Mathf.Clamp(_fatigaProfunda + intensidadEsfuerzo * 0.045f * dt, 0.0f, 0.85f);
			// Pausa breve antes de recuperar proporcional al cansancio acumulado
			float deficit = 1.0f - (Estamina / EstaminaMax);
			_delayRecuperacion = Mathf.Max(_delayRecuperacion, 0.28f + deficit * 0.62f + _fatigaProfunda * 0.40f);

			if (Estamina <= 0.01f && !AgotadoEstamina)
			{
				AgotadoEstamina = true;
				_fatigaProfunda = Mathf.Min(0.90f, _fatigaProfunda + 0.25f);
				_delayRecuperacion = 1.4f + _fatigaProfunda * 0.8f;
				_combate?.MostrarAlerta("😮‍💨 ¡SIN ALIENTO! Camina o detente un momento para recuperar energía", 2.6f);
				_tactil?.QueueRedraw();
			}
		}
		else
		{
			RecuperarEstaminaDescanso(dt, caminando: moviendo);
		}
	}

	private void RecuperarEstaminaDescanso(float dt, bool caminando)
	{
		if (_delayRecuperacion > 0.0f)
		{
			_delayRecuperacion = Mathf.Max(0.0f, _delayRecuperacion - dt * (caminando ? 0.95f : 1.35f));
			return;
		}
		if (Estamina < EstaminaMax)
		{
			// Recuperación fluida al caminar o detenerse
			float tasaBase = caminando ? 14.5f : 24.5f;
			float factorFatiga = Mathf.Lerp(1.0f, 0.58f, _fatigaProfunda);
			Estamina = Mathf.Min(EstaminaMax, Estamina + tasaBase * factorFatiga * dt);
			if (AgotadoEstamina && Estamina >= 15.0f)
			{
				AgotadoEstamina = false;
				_tactil?.QueueRedraw();
			}
		}
		if (Estamina >= 80.0f)
		{
			_fatigaProfunda = Mathf.MoveToward(_fatigaProfunda, 0.0f, dt * (caminando ? 0.22f : 0.40f));
		}
		else
		{
			_fatigaProfunda = Mathf.MoveToward(_fatigaProfunda, 0.0f, dt * 0.08f);
		}
	}

	private void ActualizarSonidoPasos(float dt, bool enSuelo, bool moviendo, float velHoriz)
	{
		if (!enSuelo || !moviendo || velHoriz < 1.15f)
		{
			_timerPasoPie = -1.0f;
			return;
		}
		// Sincronizado exactamente con el ciclo real de humanoid_combat.res:
		// walk = 1.333s @ 0.96x -> 0.694s por pisada | rifle_run = 0.733s @ 0.80x -> 0.458s | @ 1.15x -> 0.319s
		float intervalo = MarchaActual switch
		{
			ModoMarchaPie.Correr => 0.319f,
			ModoMarchaPie.Trote => 0.458f,
			ModoMarchaPie.Casual => 0.694f,
			_ => 0.694f
		};
		if (_timerPasoPie < 0.0f)
		{
			// Alinear primera pisada al apoyar el primer pie tras empezar a caminar
			_timerPasoPie = intervalo * 0.52f;
		}
		// En cuestas o lodo donde baja la velocidad real, espaciar proporcionalmente las pisadas
		float velRef = MarchaActual switch
		{
			ModoMarchaPie.Correr => VelocidadCorrer,
			ModoMarchaPie.Trote => VelocidadTrote,
			ModoMarchaPie.Casual => VelocidadCaminar,
			_ => VelocidadCaminar
		};
		float ratioVel = Mathf.Clamp(velHoriz / Mathf.Max(1.0f, velRef), 0.55f, 1.25f);
		_timerPasoPie += dt * ratioVel;
		if (_timerPasoPie >= intervalo)
		{
			_timerPasoPie -= intervalo;
			int ritmoAudio = MarchaActual == ModoMarchaPie.Casual ? 0 : (int)MarchaActual;
			_gestor?.Audio?.ReproducirPasoPie(ritmoAudio, (int)_superficieActual.Tipo, _enEscalera);
		}
	}

	private void ActualizarBannerEnfermeria()
	{
		if (_panelEnfermeria == null || _lblEnfermeria == null) return;
		_panelEnfermeria.Visible = true;
		Vector3 posRef = EnMoto && _motoActual != null ? _motoActual.GlobalPosition : GlobalPosition;
		var clinica = _mundo?.Tactico?.ObtenerEnfermeriaMasCercana(posRef);
		string infoClinica = "Sigue las flechas verdes";
		if (clinica != null)
		{
			Vector3 targetRuta = (_rutaEnfermeria != null && _rutaEnfermeria.RutaActiva)
				? _rutaEnfermeria.SiguientePuntoRuta
				: clinica.Posicion;
			Vector3 delta = targetRuta - posRef;
			float dist = (_rutaEnfermeria != null && _rutaEnfermeria.RutaActiva)
				? _rutaEnfermeria.DistanciaRutaMetros
				: new Vector2(clinica.Posicion.X - posRef.X, clinica.Posicion.Z - posRef.Z).Length();

			var cam = GetViewport()?.GetCamera3D();
			Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -GlobalTransform.Basis.Z;
			fwd.Y = 0.0f;
			if (fwd.LengthSquared() < 0.001f) fwd = Vector3.Forward;
			else fwd = fwd.Normalized();
			Vector3 right = new Vector3(-fwd.Z, 0.0f, fwd.X);
			Vector2 d2 = new Vector2(delta.X, delta.Z);
			string flechaDir = "⬆ SIGUE FLECHAS";
			if (d2.LengthSquared() > 1.0f)
			{
				Vector3 dir3 = new Vector3(d2.X, 0.0f, d2.Y).Normalized();
				float dotF = dir3.Dot(fwd);
				float dotR = dir3.Dot(right);
				if (dotF >= 0.65f) flechaDir = "⬆ SIGUE FLECHAS";
				else if (dotF <= -0.55f) flechaDir = "⬇ MEDIA VUELTA";
				else flechaDir = dotR >= 0.0f ? "➡ GIRA DER" : "⬅ GIRA IZQ";
			}
			infoClinica = $"{flechaDir} · {clinica.NombreCorto} ({dist:F0}m)";
		}
		_lblEnfermeria.Text = $"✚ {_motivoEnfermeria} ({_tiempoEnfermeria:F1}s)  |  {infoClinica}";
		bool pulso = ((int)(Time.GetTicksMsec() / (_tiempoEnfermeria < 12.0f ? 180UL : 420UL)) % 2) == 0;
		_lblEnfermeria.AddThemeColorOverride("font_color", pulso ? new Color(0.55f, 1.0f, 0.72f) : new Color(1.0f, 0.36f, 0.28f));
	}

	private static string ObtenerRumboCardinal(float dx, float dz)
	{
		// En Godot -Z es Norte, +Z Sur, +X Este, -X Oeste
		float ang = Mathf.RadToDeg(Mathf.Atan2(dx, -dz));
		if (ang < 0.0f) ang += 360.0f;
		if (ang < 22.5f || ang >= 337.5f) return "N";
		if (ang < 67.5f) return "NE";
		if (ang < 112.5f) return "E";
		if (ang < 157.5f) return "SE";
		if (ang < 202.5f) return "S";
		if (ang < 247.5f) return "SO";
		if (ang < 292.5f) return "O";
		return "NO";
	}

	private void ProcesarModoDron(Vector2 inputDir, bool turbo, float dt)
	{
		float velDron = turbo ? VelocidadDronTurbo : VelocidadDron;
		Basis camBasis = _camara.GlobalTransform.Basis;
		Vector3 movimiento = (camBasis.X * inputDir.X) + (camBasis.Z * inputDir.Y);
		bool subir = Input.IsActionPressed("dron_subir") || (_tactil != null && _tactil.Activo && _tactil.DronSubiendo);
		bool bajar = Input.IsActionPressed("dron_bajar") || (_tactil != null && _tactil.Activo && _tactil.DronBajando);
		if (subir) movimiento += Vector3.Up;
		if (bajar) movimiento += Vector3.Down;
		if (movimiento.LengthSquared() > 1.0f) movimiento = movimiento.Normalized();
		GlobalPosition += movimiento * velDron * dt;

		float intensidad = (subir || bajar || inputDir.LengthSquared() > 0.04f) ? (turbo ? 1.0f : 0.65f) : 0.15f;
		_gestor?.Audio?.ActualizarAudioDron(true, intensidad);
	}

	private ulong _ultimoHudMs = 0;
	private float _ultimoAnchoHudPc = -1.0f;
	private float _ultimaEscalaHudPc = -1.0f;

	private void LimpiarVehiculoEnfocadoOptica()
	{
		if (_vehiculoEnfocadoOptica != null)
		{
			if (IsInstanceValid(_vehiculoEnfocadoOptica))
				_vehiculoEnfocadoOptica.EstablecerEnfoqueOptico(false);
			_vehiculoEnfocadoOptica = null;
		}
	}

	private void ActualizarVehiculoEnfocadoOptica(float dt, bool opticaActiva, Vector3 origenOptica, Vector3 dirOptica)
	{
		if (!opticaActiva)
		{
			LimpiarVehiculoEnfocadoOptica();
			_acumChequeoVehOptica = 0.0f;
			return;
		}

		_acumChequeoVehOptica += dt;
		if (_acumChequeoVehOptica < 0.09f) return;
		_acumChequeoVehOptica = 0.0f;

		VehiculoUrbano detectado = null;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(origenOptica, origenOptica + dirOptica * 235.0f);
			q.CollisionMask = 1 | 8;
			q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = space.IntersectRay(q);
			if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node colNode)
			{
				Node cur = colNode;
				for (int hop = 0; hop < 4 && cur != null; hop++)
				{
					if (cur is VehiculoUrbano vu)
					{
						if (!vu.Destruido && vu.TieneConductorNpc && !vu.OcupadoPorJugador) detectado = vu;
						break;
					}
					cur = cur.GetParent();
				}
			}
		}

		// Respaldo angular fino (~4.5°): si miras hacia el parabrisas/cabina de un auto en la calle dentro del lente ojo de pez
		if (detectado == null && _mundo?.Vehiculos != null)
		{
			var lista = _mundo.Vehiculos.ObtenerVehiculosActivos();
			float mejorDot = 0.9968f; // ~4.6° del eje central del lente
			VehiculoUrbano cand = null;
			for (int i = 0; i < lista.Count; i++)
			{
				var v = lista[i];
				if (v == null || !IsInstanceValid(v) || v.Destruido || !v.TieneConductorNpc || v.OcupadoPorJugador) continue;
				Vector3 centroCab = v.GlobalPosition + Vector3.Up * (v.EsAutobus ? 1.8f : 1.05f);
				Vector3 delta = centroCab - origenOptica;
				float distSq = delta.LengthSquared();
				if (distSq < 4.0f || distSq > 235.0f * 235.0f) continue;
				float d = Mathf.Sqrt(distSq);
				float dot = (delta / d).Dot(dirOptica);
				if (dot > mejorDot)
				{
					mejorDot = dot;
					cand = v;
				}
			}
			if (cand != null && space != null)
			{
				Vector3 centroCab = cand.GlobalPosition + Vector3.Up * (cand.EsAutobus ? 1.8f : 1.05f);
				var qLos = PhysicsRayQueryParameters3D.Create(origenOptica, centroCab);
				qLos.CollisionMask = 1;
				qLos.Exclude = new Godot.Collections.Array<Rid> { GetRid(), cand.GetRid() };
				var hitLos = space.IntersectRay(qLos);
				if (hitLos.Count == 0) detectado = cand;
			}
		}

		if (detectado != _vehiculoEnfocadoOptica)
		{
			if (_vehiculoEnfocadoOptica != null && IsInstanceValid(_vehiculoEnfocadoOptica))
				_vehiculoEnfocadoOptica.EstablecerEnfoqueOptico(false);
			_vehiculoEnfocadoOptica = detectado;
			if (_vehiculoEnfocadoOptica != null && IsInstanceValid(_vehiculoEnfocadoOptica))
				_vehiculoEnfocadoOptica.EstablecerEnfoqueOptico(true);
		}
	}

	private void ActualizarReaccionVozAutoNpc(float dt, Vector3 origenVista, Vector3 dirVista, bool zoomActivo)
	{
		if (_cooldownVozNiceCarGlobal > 0.0f) _cooldownVozNiceCarGlobal = Mathf.Max(0.0f, _cooldownVozNiceCarGlobal - dt);
		if (EstaMuerto || EnVehiculo || _modoDron || EnModoGeneral || EnInspectorSandbox || _mundo?.Vehiculos == null)
		{
			_vehiculoMiradoVoz = null;
			_tiempoMirandoVehiculoVoz = 0.0f;
			return;
		}

		ulong nowMs = Time.GetTicksMsec();
		if (nowMs - _ultimoCheckVozAutoMs < 120UL) return;
		float dtCheck = (_ultimoCheckVozAutoMs == 0) ? dt : Mathf.Clamp((nowMs - _ultimoCheckVozAutoMs) / 1000.0f, 0.05f, 0.4f);
		_ultimoCheckVozAutoMs = nowMs;

		// Purgar cooldowns expirados
		if (_cooldownVozPorVehiculo.Count > 0)
		{
			float nowSec = nowMs / 1000.0f;
			List<ulong> quitar = null;
			foreach (var kv in _cooldownVozPorVehiculo)
			{
				if (nowSec >= kv.Value)
				{
					quitar ??= new List<ulong>();
					quitar.Add(kv.Key);
				}
			}
			if (quitar != null)
			{
				foreach (var k in quitar) _cooldownVozPorVehiculo.Remove(k);
			}
		}

		// Solo se ejecuta cuando el avatar está justo frente/junto al carro ocupado por NPC antes de robárselo (cero activación por zoom lejano)
		const float maxDist = 4.6f;
		const float minDot = 0.72f;
		VehiculoUrbano vehVisto = null;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space != null)
		{
			var q = PhysicsRayQueryParameters3D.Create(origenVista, origenVista + dirVista * maxDist);
			q.CollisionMask = 1 | 8;
			q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = space.IntersectRay(q);
			if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node colNode)
			{
				var vu = VehiculoUrbano.ResolverDesdeCollider(colNode, out _, out _);
				if (vu != null && !vu.Destruido && !vu.OcupadoPorJugador && vu.TieneConductorNpc)
				{
					vehVisto = vu;
				}
			}
		}
		if (vehVisto == null)
		{
			var lista = _mundo.Vehiculos.ObtenerVehiculosActivos();
			float bestDot = minDot;
			for (int i = 0; i < lista.Count; i++)
			{
				var v = lista[i];
				if (v == null || !IsInstanceValid(v) || v.Destruido || v.OcupadoPorJugador || !v.TieneConductorNpc) continue;
				if (GlobalPosition.DistanceSquaredTo(v.GlobalPosition) > maxDist * maxDist) continue;
				Vector3 centroCab = v.GlobalPosition + Vector3.Up * (v.EsAutobus ? 1.8f : 1.05f);
				Vector3 delta = centroCab - origenVista;
				float dSq = delta.LengthSquared();
				if (dSq < 0.6f || dSq > (maxDist + 1.5f) * (maxDist + 1.5f)) continue;
				float dot = (delta / Mathf.Sqrt(dSq)).Dot(dirVista);
				if (dot > bestDot)
				{
					bestDot = dot;
					vehVisto = v;
				}
			}
		}

		if (vehVisto != null && vehVisto == _vehiculoMiradoVoz)
		{
			_tiempoMirandoVehiculoVoz += dtCheck;
			if (_tiempoMirandoVehiculoVoz >= 0.90f && _cooldownVozNiceCarGlobal <= 0.0f)
			{
				ulong vid = vehVisto.GetInstanceId();
				float nowSec = nowMs / 1000.0f;
				if (!_cooldownVozPorVehiculo.TryGetValue(vid, out float expireSec) || nowSec >= expireSec)
				{
					ReproducirVozNiceCarAvatarActual();
					_cooldownVozNiceCarGlobal = 8.0f;
					_cooldownVozPorVehiculo[vid] = nowSec + 28.0f;
					_tiempoMirandoVehiculoVoz = 0.0f;
				}
			}
		}
		else
		{
			_vehiculoMiradoVoz = vehVisto;
			_tiempoMirandoVehiculoVoz = 0.0f;
		}
	}

	private void ReproducirVozNiceCarAvatarActual()
	{
		if (DisplayServer.GetName() == "headless") return;
		if (_vocesNiceCar == null)
		{
			_vocesNiceCar = new AudioStream[7];
			for (int i = 0; i < 7; i++)
			{
				string path = $"res://assets/audio/voices/nice_car_avatar_{i + 1:00}.wav";
				if (ResourceLoader.Exists(path))
				{
					_vocesNiceCar[i] = ResourceLoader.Load<AudioStream>(path);
				}
			}
		}
		if (_audioVozAvatar == null || !IsInstanceValid(_audioVozAvatar))
		{
			_audioVozAvatar = new AudioStreamPlayer
			{
				Name = "VozAvatarNiceCar",
				VolumeDb = 2.0f
			};
			AddChild(_audioVozAvatar);
		}
		int avatarId = Mathf.Clamp(AvatarCatalog.PerfilActual?.AvatarId ?? 0, 0, AvatarCatalog.Avatares.Count - 1);
		var clip = _vocesNiceCar[Mathf.Clamp(avatarId, 0, 6)];
		if (clip != null)
		{
			_audioVozAvatar.Stream = clip;
			_audioVozAvatar.Play();
		}
		bool esMujer = avatarId == 0 || avatarId == 4 || avatarId == 5;
		string frase = esMujer ? "\"Nice car, baby.\"" : "\"Nice car, you idiot.\"";
		_combate?.MostrarAlerta(frase, 2.2f);
	}

	private void ActualizarEscalaHudPc()
	{
		if (_esMovil) return;
		Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280.0f, 720.0f);
		float esc = GestorGraficosMaracay.FactorEscalaUiPc;
		if (Mathf.Abs(vp.X - _ultimoAnchoHudPc) < 4.0f && Mathf.Abs(esc - _ultimaEscalaHudPc) < 0.005f) return;
		_ultimoAnchoHudPc = vp.X;
		_ultimaEscalaHudPc = esc;

		int outSz = esc < 0.65f ? 2 : (esc < 0.90f ? 3 : 4);
		float physY = vp.Y / Mathf.Max(0.42f, esc);
		float sMini = Mathf.Clamp(physY / 720.0f, 0.72f, 1.55f) * esc;
		float anchoMiniReservado = Mathf.Round(176.0f * sMini);

		if (_contenedorEtiquetasPc != null)
		{
			_contenedorEtiquetasPc.Position = new Vector2(Mathf.Round(16.0f * esc), Mathf.Round(10.0f * esc));
		}
		if (_lblInfoPc != null)
		{
			int fsInfoBase = Mathf.Max(15, Mathf.RoundToInt(30.0f * esc));
			_lblInfoPc.AddThemeFontSizeOverride("font_size", fsInfoBase);
			_lblInfoPc.AddThemeConstantOverride("outline_size", fsInfoBase <= 16 ? 2 : 3);
		}
		if (_lblAtajosPc != null)
		{
			int fsAtjBase = Mathf.Max(13, Mathf.RoundToInt(24.0f * esc));
			_lblAtajosPc.AddThemeFontSizeOverride("font_size", fsAtjBase);
			_lblAtajosPc.AddThemeConstantOverride("outline_size", fsAtjBase <= 16 ? 2 : 3);
		}
		if (_lblFpsPc != null)
		{
			int fsFps = Mathf.Max(14, Mathf.RoundToInt(26.0f * esc));
			_lblFpsPc.AddThemeFontSizeOverride("font_size", fsFps);
			_lblFpsPc.AddThemeConstantOverride("outline_size", fsFps <= 16 ? 2 : 3);
			_lblFpsPc.OffsetRight = -(anchoMiniReservado + Mathf.Round(10.0f * esc));
			_lblFpsPc.OffsetLeft = _lblFpsPc.OffsetRight - Mathf.Round(130.0f * esc);
			_lblFpsPc.OffsetTop = Mathf.Round(10.0f * esc);
			_lblFpsPc.OffsetBottom = Mathf.Round(46.0f * esc);
		}
		if (_panelArma != null)
		{
			_panelArma.OffsetRight = -Mathf.Round(18.0f * esc);
			_panelArma.OffsetBottom = -Mathf.Round(14.0f * esc);
		}
		if (_armaLabel != null)
		{
			_armaLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(12, Mathf.RoundToInt(22.0f * esc)));
			_armaLabel.AddThemeConstantOverride("outline_size", outSz);
		}
		if (_objetivoLabel != null)
		{
			_objetivoLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(13, Mathf.RoundToInt(24.0f * esc)));
			_objetivoLabel.AddThemeConstantOverride("outline_size", outSz);
			_objetivoLabel.OffsetTop = Mathf.Round(26.0f * esc);
			_objetivoLabel.OffsetBottom = Mathf.Round(74.0f * esc);
		}
		if (_zoomLabel != null)
		{
			_zoomLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(11, Mathf.RoundToInt(19.0f * esc)));
			_zoomLabel.AddThemeConstantOverride("outline_size", outSz);
			_zoomLabel.OffsetTop = -Mathf.Round(50.0f * esc);
			_zoomLabel.OffsetBottom = -Mathf.Round(18.0f * esc);
		}
		if (_visorCambioArmaPc != null)
		{
			_visorCambioArmaPc.PivotOffset = new Vector2(476.0f, 174.0f);
			_visorCambioArmaPc.Scale = Vector2.One * esc;
			_visorCambioArmaPc.OffsetRight = -Mathf.Round(20.0f * esc);
			_visorCambioArmaPc.OffsetLeft = _visorCambioArmaPc.OffsetRight - 476.0f;
			_visorCambioArmaPc.OffsetBottom = -Mathf.Round(72.0f * esc);
			_visorCambioArmaPc.OffsetTop = _visorCambioArmaPc.OffsetBottom - 174.0f;
		}
		if (_barraSaludContenedor != null)
		{
			float anchoB = Mathf.Round(280.0f * esc);
			float altoB = Mathf.Max(6.0f, Mathf.Round(10.0f * esc));
			_barraSaludContenedor.OffsetLeft = -anchoB * 0.5f;
			_barraSaludContenedor.OffsetRight = anchoB * 0.5f;
			_barraSaludContenedor.OffsetTop = Mathf.Max(54.0f, Mathf.Round(78.0f * esc));
			_barraSaludContenedor.OffsetBottom = _barraSaludContenedor.OffsetTop + altoB;
			if (_barraEstaminaContenedor != null)
			{
				float altoE = Mathf.Max(4.0f, Mathf.Round(6.0f * esc));
				_barraEstaminaContenedor.OffsetLeft = -anchoB * 0.5f;
				_barraEstaminaContenedor.OffsetRight = anchoB * 0.5f;
				_barraEstaminaContenedor.OffsetTop = _barraSaludContenedor.OffsetBottom + Mathf.Max(2.0f, Mathf.Round(4.0f * esc));
				_barraEstaminaContenedor.OffsetBottom = _barraEstaminaContenedor.OffsetTop + altoE;
			}
		}
		if (_panelEstadoFisico != null && _lblEstadoFisico != null)
		{
			float topRef = _barraEstaminaContenedor != null ? _barraEstaminaContenedor.OffsetBottom : Mathf.Round(74.0f * esc);
			_panelEstadoFisico.OffsetTop = topRef + Mathf.Max(2.0f, Mathf.Round(4.0f * esc));
			_lblEstadoFisico.AddThemeFontSizeOverride("font_size", Mathf.Max(11, Mathf.RoundToInt(13.0f * esc)));
			_lblEstadoFisico.AddThemeConstantOverride("outline_size", 1);
		}
		if (_panelAlerta != null && _alertaLabel != null)
		{
			_panelAlerta.OffsetTop = Mathf.Round(146.0f * esc);
			_alertaLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(14, Mathf.RoundToInt(17.0f * esc)));
			_alertaLabel.AddThemeConstantOverride("outline_size", 2);
		}
		if (_panelEnfermeria != null && _lblEnfermeria != null)
		{
			_panelEnfermeria.OffsetTop = Mathf.Round(74.0f * esc);
			_lblEnfermeria.AddThemeFontSizeOverride("font_size", Mathf.Max(11, Mathf.RoundToInt(19.0f * esc)));
			_lblEnfermeria.AddThemeConstantOverride("outline_size", Mathf.Max(4, outSz));
		}
		if (_panelMuerte != null && _lblMuerte != null)
		{
			_lblMuerte.AddThemeFontSizeOverride("font_size", Mathf.Max(11, Mathf.RoundToInt(22.0f * esc)));
			if (_panelMuerte.GetThemeStylebox("panel") is StyleBoxFlat sbMu)
			{
				sbMu.ContentMarginLeft = Mathf.Round(14.0f * esc);
				sbMu.ContentMarginRight = Mathf.Round(14.0f * esc);
				sbMu.ContentMarginTop = Mathf.Round(10.0f * esc);
				sbMu.ContentMarginBottom = Mathf.Round(10.0f * esc);
			}
		}
	}

	private void ActualizarHud()
	{
		if (_mundo == null) return;
		if (_esMovil && _hudLabel == null) return;
		ActualizarEscalaHudPc();

		// Limitar refresco del HUD + raycast de identificación (~7-12 Hz) para ahorrar HarfBuzz + Jolt CPU en móvil e integrada
		ulong nowHudMs = Time.GetTicksMsec();
		ulong minIntervaloHud = (_esMovil || GestorGraficosMaracay.EsGpuIntegradaActual) ? 135UL : 75UL;
		if (nowHudMs - _ultimoHudMs < minIntervaloHud) return;
		_ultimoHudMs = nowHudMs;

		double fps = Engine.GetFramesPerSecond();
		string modo = EnTanque ? "TANQUE T-80BVM" : (EnMoto ? "MOTO URBANA" : (_modoDron ? "DRON" : (ModoSandbox ? "SANDBOX" : "COMBATE")));
		Vector3 pos = GlobalPosition;
		float msnm = _mundo.AltitudBaseMsnm + pos.Y;

		string calle = _mundo.ObtenerCalleCercana(pos, (_modoDron || EnVehiculo) ? 45.0f : 24.0f);
		string textoCalle = string.IsNullOrEmpty(calle) ? _ultimoWaypoint : calle;
		string infoClima = "";
		if (_mundo.Clima != null)
		{
			if (_mundo.Clima.ClimaExtremoActivo)
			{
				string extraTor = "";
				if (_mundo.Clima.TornadoActivo && _mundo.Clima.Extremo != null)
				{
					Vector3 dT = _mundo.Clima.Extremo.PosicionTornado - pos;
					float distT = new Vector2(dT.X, dT.Z).Length();
					string rumboT = (Mathf.Abs(dT.Z) >= Mathf.Abs(dT.X))
						? (dT.Z < 0.0f ? "N" : "S")
						: (dT.X > 0.0f ? "E" : "O");
					extraTor = $" ({distT:F0}m {rumboT})";
				}
				infoClima = $"{_mundo.Clima.HoraTexto} VET · {_mundo.Clima.DescripcionClima}{extraTor} · {_mundo.Clima.VientoKmh:F0} km/h";
			}
			else
			{
				infoClima = $"{_mundo.Clima.HoraTexto} VET · {_mundo.Clima.TemperaturaC:F0}°C · {_mundo.Clima.DescripcionClima}";
			}
		}

		int oleada = _combate?.OleadaActual ?? 0;
		int hostiles = (_combate?.EnemigosVivosCount ?? 0) + (_combate?.EnemigosPendientesSpawn ?? 0);
		int bajas = _combate?.BajasTotales ?? 0;

		ActualizarBarraSaludSuperior();
		ActualizarPanelEconomiaHud();

		int kmh = EnTanque ? Mathf.RoundToInt(_tanqueActual.VelocidadActual * 3.6f)
				: (EnMoto ? Mathf.RoundToInt(_motoActual.VelocidadActual * 3.6f) : 0);

		string sectorActual = Mundo.ObtenerSectorEnPosicion(pos);
		if (_esMovil && _hudLabel != null)
		{
			_hudLabel.Text = EnVehiculo
				? $"{sectorActual}  |  {modo} ({kmh} km/h)\nCalle: {textoCalle}  |  {infoClima}  |  FPS: {fps:F0}  |  GFX: {EtiquetaCalidadGrafica}"
				: $"{sectorActual}  |  {infoClima}\n" +
				  $"Calle: {textoCalle}  |  FPS: {fps:F0}  |  GFX: {EtiquetaCalidadGrafica}  |  {modo}\n" +
				  $"Oleada {oleada}  |  Hostiles: {hostiles}  |  Bajas: {bajas}  |  Derrumbados: {_mundo.EdificiosDerrumbados}";
		}
		else if (!_esMovil)
		{
			var (latGps, lonGps) = _mundo.LocalXZAGps(pos.X, pos.Z);
			string latStr = $"{Math.Abs(latGps):F5}°{(latGps >= 0 ? "N" : "S")}";
			string lonStr = $"{Math.Abs(lonGps):F5}°{(lonGps >= 0 ? "E" : "W")}";
			Font fHud = ThemeDB.FallbackFont;
			float vpW = GetViewport()?.GetVisibleRect().Size.X ?? 1280.0f;
			if (vpW < 300.0f) vpW = 1280.0f;
			string fpsTxt = $"FPS: {fps:F0}";
			if (_lblFpsPc != null)
			{
				_lblFpsPc.Text = fpsTxt;
			}
			if (_lblInfoPc != null)
			{
				string infoLineaUnica = $"{infoClima} · {sectorActual} · {textoCalle} · {latStr}, {lonStr} ({msnm:F0} m)";
				_lblInfoPc.Text = infoLineaUnica;
				if (fHud != null)
				{
					float escHudPc = GestorGraficosMaracay.FactorEscalaUiPc;
					float physY = (GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f) / Mathf.Max(0.42f, escHudPc);
					float sMini = Mathf.Clamp(physY / 720.0f, 0.72f, 1.55f) * escHudPc;
					int baseInfo = Mathf.Max(15, Mathf.RoundToInt(30.0f * escHudPc));
					int baseFps = Mathf.Max(14, Mathf.RoundToInt(26.0f * escHudPc));
					float fpsW = fHud.GetStringSize(fpsTxt, HorizontalAlignment.Left, -1, baseFps).X;
					float miniReservado = Mathf.Round(182.0f * sMini);
					float maxInfoW = Mathf.Max(260.0f, vpW - miniReservado - fpsW - Mathf.Round(46.0f * escHudPc));
					float wBase = fHud.GetStringSize(infoLineaUnica, HorizontalAlignment.Left, -1, baseInfo).X;
					int fsInfo = wBase > maxInfoW && wBase > 1.0f
						? Mathf.Clamp(Mathf.FloorToInt(baseInfo * (maxInfoW / wBase)), 11, baseInfo)
						: baseInfo;
					_lblInfoPc.AddThemeFontSizeOverride("font_size", fsInfo);
					_lblInfoPc.AddThemeConstantOverride("outline_size", fsInfo <= 16 ? 2 : 3);
				}
			}
		}

		if (_zoomLabel != null)
		{
			if (MiraOjoDePezActiva || AdsMecanicaActiva)
			{
				_zoomLabel.Text = "";
			}
			else
			{
				float fovMinHud = ObtenerFovMinActual();
				float multZoom = EnTanque
					? _tanqueActual.ObtenerMultiplicadorZoom()
					: (EnPickupTorreta
						? _pickupTorretaActual.MultiplicadorZoom
						: (EnMiniTanque
							? _miniTanqueActual.MultiplicadorZoom
							: (EnMoto
								? _motoActual.ObtenerMultiplicadorZoom()
								: (EnVehiculoUrbano
									? _vehiculoActual.ObtenerMultiplicadorZoom()
									: (_camara != null ? FovNormal / Mathf.Max(fovMinHud, _camara.Fov) : 1.0f)))));
				_zoomLabel.Text = multZoom > 1.08f ? $"ZOOM {multZoom:F1}x" : "";
			}
		}

		if (_armaLabel != null)
		{
			if (EnTanque)
			{
				string estadoCanon = _tanqueActual.CooldownCanon <= 0.01f
					? "LISTO"
					: $"CARGANDO {_tanqueActual.CooldownCanon:F1}s";
				string estTact = _tanqueActual.OrugasRotas ? " | ORUGAS K.O."
							   : (_tanqueActual.OpticasCegadas ? " | ÓPTICAS K.O." : "");
				string barTxt = _tanqueActual.TieneBarreminas && _tanqueActual.CargasBarreminas > 0
					? $" | [U] BARREM:{_tanqueActual.CargasBarreminas}"
					: " | [U] BARREM:OFF";
				string luzTxt = (_mundo.Clima?.LucesAutomaticasActivas ?? false) ? " | FAROS: ON" : "";
				_armaLabel.Text = _esMovil
					? $"T-80BVM | 125mm: {estadoCanon}{estTact}{barTxt}"
					: $"[IZQ] 125mm: {estadoCanon} | [DER] 12.7mm{estTact}{barTxt}{luzTxt}";
			}
			else if (EnPickupTorreta)
			{
				int kmhP = Mathf.RoundToInt(Mathf.Abs(_pickupTorretaActual.VelocidadActual) * 3.6f);
				_armaLabel.Text = _esMovil
					? $"BROWNING M2 .50 CAL  |  {kmhP} km/h  |  PILOTO AUTO"
					: $"BROWNING M2 .50 CAL  |  {kmhP} km/h  |  PILOTO AUTO  |  [Clic Izq] Fuego · [Rueda] Zoom";
			}
			else if (EnMiniTanque)
			{
				int kmhM = Mathf.RoundToInt(_miniTanqueActual.Velocity.Length() * 3.6f);
				string afTag = _miniTanqueActual.AutoFireEnganchado
					? $"AUTOFIRE ×9: {_miniTanqueActual.NombreObjetivoAutoFire}"
					: "9 CAÑONES AUTOFIRE";
				_armaLabel.Text = _esMovil
					? $"TANQUE ARAÑA | {kmhM} km/h | {afTag} | HP {Mathf.RoundToInt(_miniTanqueActual.Salud)}/{Mathf.RoundToInt(_miniTanqueActual.SaludMax)}"
					: $"TANQUE ARAÑA | {kmhM} km/h | {afTag} | HP {Mathf.RoundToInt(_miniTanqueActual.Salud)}/{Mathf.RoundToInt(_miniTanqueActual.SaludMax)} | [V] Cámara";
			}
			else if (EnMoto)
			{
				string luzTxt = _motoActual.LucesEncendidas ? "FAROS AUTO: ON" : "FAROS AUTO: DÍA";
				int hpMotoPct = Mathf.RoundToInt(_motoActual.SaludPorcentaje * 100.0f);
				int combPct = Mathf.RoundToInt(_motoActual.Combustible);
				string combTxt = combPct <= 15 ? $"RESERVA {combPct}%" : $"COMB {combPct}%";
				string fuegoTxt = _motoActual.EnFuego ? " | 🔥 EN LLAMAS" : (_motoActual.EstaSobrecalentada ? $" | 🔥 {_motoActual.TemperaturaChasis:F0}°C" : "");
				string flotaTxt = EsMultijugador ? $" | Flota:{TotalMotosFlota}" : "";
				_armaLabel.Text = _esMovil
					? $"MOTO AUTO  |  {kmh} km/h  |  {combTxt}  |  HP {hpMotoPct}%{fuegoTxt}{flotaTxt}"
					: $"MOTO AUTO  |  {kmh} km/h  |  {combTxt}  |  HP {hpMotoPct}%{fuegoTxt}{flotaTxt}  |  {luzTxt}";
			}
			else if (EnVehiculoUrbano)
			{
				int kmhV = Mathf.RoundToInt(_vehiculoActual.VelocidadKmh);
				if (_vehiculoActual.EsSuperdeportivo)
				{
					string gStr = _vehiculoActual.MarchaActual == 0 ? "R" : $"G{_vehiculoActual.MarchaActual}";
					string nStr = $"NITRO {Mathf.RoundToInt(_vehiculoActual.NitroEnergia)}%";
					_armaLabel.Text = _esMovil
						? $"{_vehiculoActual.NombreDisplay}  |  {kmhV} km/h ({gStr})  |  {nStr}"
						: $"{_vehiculoActual.NombreDisplay}  |  {kmhV} km/h ({gStr})  |  {nStr}  |  [W/S] Gas/Rev · [A/D] Girar · [Q] Nitro · [Esp] Drift/Donuts · [Ctrl] Freno · [R] Pista · [V] Cám.";
				}
				else
				{
					int hpVPct = Mathf.RoundToInt(_vehiculoActual.SaludPorcentaje * 100.0f);
					string fuegoV = _vehiculoActual.Ardiendo ? " | 🔥 EN LLAMAS" : "";
					string luzV = _vehiculoActual.LucesEncendidas ? " | FAROS: ON" : "";
					_armaLabel.Text = _esMovil
						? $"{_vehiculoActual.NombreDisplay}  |  {kmhV} km/h  |  HP {hpVPct}%{fuegoV}"
						: $"{_vehiculoActual.NombreDisplay}  |  {kmhV} km/h  |  HP {hpVPct}%{fuegoV}{luzV}  |  [WASD] Conducir · [Esp] Freno · [Z] Bocina · [V] Cámara · [E] Bajar";
				}
			}
			else if (CargandoObjeto)
			{
				string modoMano = CargandoObjetoPesado ? "2 MANOS" : "MANO DER.";
				string derTxt = CargandoBotiquin ? "[Der] Curar +75 HP" : (CargandoBebidaOComida ? "[Der] Beber +65 ⚡ +18 HP" : "[Der] Soltar suave");
				string mochTxt = $"Mochila: {_mochila.Count}/{MenuMochilaHolografico.MaxSlots} ({PesoActualMochilaKg:F1}/{MenuMochilaHolografico.MaxPesoKg:F0} kg)";
				_armaLabel.Text = _esMovil
					? $"{modoMano}: {_objetoCargado.NombreDisplay} ({_objetoCargado.Mass:F1} kg)  |  {mochTxt}"
					: $"{modoMano}: {_objetoCargado.NombreDisplay} ({_objetoCargado.Mass:F1} kg)  |  [Izq] Lanzar  |  {derTxt}  |  [Tab] {mochTxt}";
			}
			else
			{
				int c4Plantados = _gestor?.C4Plantados ?? 0;
				bool inf = ModoSandbox || MunicionInfinita;
				string munFusil = inf ? "∞" : (_tiempoRecarga > 0.0f ? "RECARGANDO..." : $"{_balasCargador}/{CapacidadCargadorActual}");
				string munRpg = inf ? "∞" : _cohetesRpg.ToString();
				string munC4 = inf ? "∞" : _cargasC4Restantes.ToString();

				string radioTxt = (RadioTranceManager.Instancia != null && RadioTranceManager.Instancia.EstaSonando)
					? $"  |  ♪ TRANCE: {RadioTranceManager.Instancia.CanalActual.ToUpperInvariant()}"
					: "";

				if (EnModoKatanaFight)
				{
					string vistaTxt = (!_esMovil && !_modoDron) ? (_terceraPersona ? "  |  [V] VISTA: 3ªP" : "  |  [V] VISTA: 1ªP") : "";
					string tagFight = _modoFightActivo ? " + FIGHT [K]" : "";
					_armaLabel.Text = _esMovil
						? $"⚔ MODO SAMURAI · KATANA SCI-FI{radioTxt}"
						: $"⚔ MODO SAMURAI [,]{tagFight}  |  [Clic Izq] Combo 7× · [H] Patadas 5× · [1-6] Parkour · [Clic Der] Parry · [U] Poder · [,] Manos libres{radioTxt}{vistaTxt}";
				}
				else if (EnModoKungFu)
				{
					string vistaTxt = (!_esMovil && !_modoDron) ? (_terceraPersona ? "  |  [V] VISTA: 3ªP" : "  |  [V] VISTA: 1ªP") : "";
					_armaLabel.Text = _esMovil
						? $"FIGHT · ARTES MARCIALES{radioTxt}"
						: $"FIGHT [K] · ARTES MARCIALES  |  [Clic Izq] Puños 6× · [H] Patadas 4× · [.] Agarre · [Clic Der] Guardia · [Ctrl] Quickstep/Dodge · [,] Samurai · [U] Taunt{radioTxt}{vistaTxt}";
				}
				else if (_modoDron && _sinArmaCasual)
				{
					_armaLabel.Text = _esMovil
						? $"DRON FPV (SIN ARMA){radioTxt}"
						: $"DRON FPV (SIN ARMA)  |  [8] Subir · [2] Bajar · [Q] Turbo · [F] Salir  |  [G/F6] Equipar Arma{radioTxt}";
				}
				else if (ArmasBloqueadasPorMision)
				{
					string vistaTxt = (!_esMovil && !_modoDron) ? (_terceraPersona ? "  |  [V] VISTA: 3ªP" : "  |  [V] VISTA: 1ªP") : "";
					_armaLabel.Text = $"MANOS DESNUDAS · MISIÓN 01{radioTxt}{vistaTxt}";
				}
				else if (EnModoCasual)
				{
					string vistaTxt = (!_esMovil && !_modoDron) ? (_terceraPersona ? "  |  [V] VISTA: 3ªP" : "  |  [V] VISTA: 1ªP") : "";
					string c4Extra = c4Plantados > 0 ? (_esMovil ? $"  |  C4: {c4Plantados}" : $"\nC4 plantadas: {c4Plantados} (Clic Der para detonar)") : "";
					string marchaStr = EnProne ? "PRONE" : (MarchaActual == ModoMarchaPie.Correr ? "CORRIENDO" : (MarchaActual == ModoMarchaPie.Trote ? "TROTANDO" : "CAMINANDO"));
					_armaLabel.Text = _esMovil
						? $"MODO CASUAL ({marchaStr} · Sin arma){radioTxt}{c4Extra}"
						: $"MODO CASUAL ({marchaStr} · Sin arma)  |  [K] Fight · [,] Samurai  |  [C] Marcha · [Alt] Prone · [Q] Correr{radioTxt}{vistaTxt}{c4Extra}";
				}
				else
				{
				string descArma = _esMovil
					? _armaActual switch
					{
						ArmaTipo.M16A2 => $"M16A2  |  ∞",
						ArmaTipo.DualDesertEagle => $"DESERT EAGLE x2  |  65 DMG",
						ArmaTipo.DualSmgs => $"SUBFUSILES x2  |  ∞",
						ArmaTipo.Sniper50Cal => $"BARRETT .50 CAL  |  160 DMG",
						ArmaTipo.Minigun => $"MINIGUN M134  |  20 RPS",
						ArmaTipo.Flamethrower => $"LANZALLAMAS  |  14.5m",
						ArmaTipo.Chainsaw => $"MOTOSIERRA  |  CORTE MELEE",
						ArmaTipo.TwinDshk => _tiempoRecarga > 0.0f ? "TWIN DShK 12.7mm  |  RECARGANDO CINTAS..." : $"TWIN DShK 12.7mm  |  Cintas: {_balasCintaDshk}/{CapCintaDshk}",
						ArmaTipo.GrappleGun => _grappleActivo ? "GANCHO ACTIVO (SALTAR=Soltar)" : "PISTOLA GANCHO (95m)",
						ArmaTipo.Rpg => $"RPG-7 HEAT  |  ∞",
						ArmaTipo.Atgm => $"JAVELIN ATGM  |  TOP-ATTACK TÁNDEM",
						ArmaTipo.C4 => $"MINA C-4 (8kg)  |  Plantadas: {c4Plantados}",
						ArmaTipo.Granada => $"M67 FRAG  |  {( _modoDron ? "SUELTA FPV" : "∞" )}",
						ArmaTipo.GranadaAt => $"RKG-3 AT (Paracaídas)  |  {( _modoDron ? "SUELTA FPV" : "HEAT TECHO" )}",
						ArmaTipo.Satelite => $"SATÉLITE TÁCTICO",
						ArmaTipo.GranadaHumo => $"M18 HUMO (15m · 26s)  |  ∞",
						ArmaTipo.Revolver => $"REVÓLVER .44 MAGNUM  |  88 DMG",
						ArmaTipo.Cuchillo => $"CUCHILLO TÁCTICO  |  3 TAJOS RÁPIDOS",
						ArmaTipo.Palanca => $"PALANCA CROWBAR  |  PUERTAS/VIDRIOS",
						_ => ""
					}
					: _armaActual switch
					{
						ArmaTipo.M16A2 => $"[G/F6] M16A2 5.56mm  |  Balas: {munFusil}",
						ArmaTipo.DualDesertEagle => $"[G/F6] DUAL DESERT EAGLE .50  |  Alto Impacto",
						ArmaTipo.DualSmgs => $"[G/F6] DUAL SMGs  |  Cadencia Alta: {munFusil}",
						ArmaTipo.Sniper50Cal => $"[G/F6] SNIPER .50 CAL (Zoom=Mira Ojo de Pez 9x)  |  ∞",
						ArmaTipo.Minigun => $"[G/F6] MINIGUN M134 ROTATIVA  |  ∞",
						ArmaTipo.Flamethrower => $"[G/F6] LANZALLAMAS TÁCTICO  |  ∞",
						ArmaTipo.Chainsaw => $"[G/F6] MOTOSIERRA INDUSTRIAL  |  Corte/Melee",
						ArmaTipo.TwinDshk => _tiempoRecarga > 0.0f ? "[G/F6] TWIN DShK 12.7mm  |  RECARGANDO CINTAS..." : $"[G/F6] TWIN DShK 12.7mm PESADA  |  Cintas: {_balasCintaDshk}/{CapCintaDshk} ([R] Recargar)",
						ArmaTipo.GrappleGun => _grappleActivo ? "[G/F6] GANCHO ENGANCHADO — [Espacio] Soltar" : "[G/F6] PISTOLA GANCHO TÁCTICA (95m)",
						ArmaTipo.Rpg => $"[G/F6] RPG-7 HEAT  |  Cohetes: {munRpg}",
						ArmaTipo.Atgm => $"[G/F6] MISIL JAVELIN ATGM (Top-Attack Tándem)  |  ∞",
						ArmaTipo.C4 => $"[G/F6] MINA C-4 (8kg)  |  Disp: {munC4}  |  Plantadas: {c4Plantados} (Clic Der)",
						ArmaTipo.Granada => $"[G/F6] M67 FRAG (Orugas/Escotilla/Motor)  |  ∞",
						ArmaTipo.GranadaAt => $"[G/F6] RKG-3 ANTITANQUE (HEAT + Paracaídas)  |  ∞",
						ArmaTipo.Satelite => $"[G/F6] SATÉLITE TÁCTICO  |  [Clic Izq] Vista Orbital",
						ArmaTipo.GranadaHumo => $"[G/F6] M18 HUMO TÁCTICO (15m · 26s · Bloquea IA)  |  ∞",
						ArmaTipo.Revolver => $"[G/F6] REVÓLVER MAGNUM .44 (2 Manos · 88 DMG)  |  ∞",
						ArmaTipo.Cuchillo => $"[G/F6] CUCHILLO TÁCTICO (Vidrios/Cauchos/NPCs · 62-82 DMG)  |  MELEE",
						ArmaTipo.Palanca => $"[G/F6] PALANCA CROWBAR (Puertas/Vidrios/Corotos/Autos · 78 DMG)  |  MELEE",
						_ => ""
					};
				descArma += radioTxt;
				if (!_esMovil && !_modoDron)
				{
					descArma += _terceraPersona ? "  |  [V] VISTA: 3ªP" : "  |  [V] VISTA: 1ªP";
				}
				if (c4Plantados > 0 && _armaActual != ArmaTipo.C4)
				{
					descArma += _esMovil ? $"  |  C4: {c4Plantados}" : $"\nC4 plantadas: {c4Plantados} (Clic Der para detonar)";
				}
				_armaLabel.Text = descArma;
				}
			}

			if (!_esMovil && !string.IsNullOrEmpty(_armaLabel.Text))
			{
				Font fArma = ThemeDB.FallbackFont;
				if (fArma != null)
				{
					float vpW = GetViewport()?.GetVisibleRect().Size.X ?? 1280.0f;
					float escHudPc = GestorGraficosMaracay.FactorEscalaUiPc;
					int baseArma = Mathf.Max(11, Mathf.RoundToInt(22.0f * escHudPc));
					float maxW = Mathf.Max(240.0f, vpW - Mathf.Round(36.0f * escHudPc));
					float maxLineW = 0.0f;
					foreach (string ln in _armaLabel.Text.Split('\n'))
					{
						float lw = fArma.GetStringSize(ln, HorizontalAlignment.Left, -1, baseArma).X;
						if (lw > maxLineW) maxLineW = lw;
					}
					int fsArma = maxLineW > maxW && maxLineW > 1.0f
						? Mathf.Clamp(Mathf.FloorToInt(baseArma * (maxW / maxLineW)), 9, baseArma)
						: baseArma;
					_armaLabel.AddThemeFontSizeOverride("font_size", fsArma);
				}
			}
		}

		if (_alertaLabel != null)
		{
			string alTxt = (_combate != null && _combate.TiempoMensajeAlerta > 0.0f) ? _combate.MensajeAlerta : "";
			if (_alertaLabel.Text != alTxt)
			{
				_alertaLabel.Text = alTxt;
				if (!string.IsNullOrEmpty(alTxt))
				{
					string up = alTxt.ToUpperInvariant();
					Color colTexto;
					if (up.Contains("ALERTA ROJA") || up.Contains("METEORITO") || up.Contains("TERREMOTO") || up.Contains("TORNADO") || up.Contains("INCENDIO") || up.Contains("ATROPELL") || up.Contains("QUEMANDO") || up.Contains("DETONACIÓN"))
						colTexto = new Color(1.0f, 0.38f, 0.34f); // Coral vibrante alerta máxima
					else if (up.Contains("RADIO") || up.Contains("DEFENSA CIVIL") || up.Contains("PROTECCIÓN CIVIL") || up.Contains("EVACU") || up.Contains("ECLIPSE") || up.Contains("ANILLO"))
						colTexto = new Color(0.38f, 0.94f, 1.0f); // Cian limpio
					else if (up.Contains("+") || up.Contains("SALUD") || up.Contains("BOTIQUÍN") || up.Contains("ESTABILIZADO") || up.Contains("GUARDADO") || up.Contains("✅"))
						colTexto = new Color(0.34f, 1.0f, 0.62f); // Verde menta limpio
					else
						colTexto = new Color(0.94f, 0.98f, 1.00f); // Blanco hielo limpio (cero amarillo feo!)
					_alertaLabel.AddThemeColorOverride("font_color", colTexto);
				}
			}
			if (_panelAlerta != null) _panelAlerta.Visible = !string.IsNullOrEmpty(alTxt);
		}

		// Raycast de identificación de objetivo + actualización de Retícula Inteligente
		string prevInter = EtiquetaInteraccionCercana;
		EtiquetaInteraccionCercana = EscondidoEnTanqueAgua ? "SALIR" : (EnAsiento ? "LEVANTAR" : "");
		ReticulaTactica.TipoObjetivoMira tipoMira = ReticulaTactica.TipoObjetivoMira.Neutro;
		Camera3D camObj = GetViewport()?.GetCamera3D() ?? _camara;
		if (_objetivoLabel != null && camObj != null)
		{
			// Si la Mira Balística (T-72 / RPG / Javelin) está activa en el centro, ocultar la etiqueta simple sin abortar el resto del HUD
			if (_miraBalistica != null && _miraBalistica.EstaActiva)
			{
				_objetivoLabel.Text = "";
			}
			else
			{
			var spaceState = GetWorld3D().DirectSpaceState;
			bool miraPiPActivaHud = MiraOjoDePezActiva;
			Vector3 origen;
			Vector3 dirRayoObj;
			if (miraPiPActivaHud && !EnVehiculo)
			{
				ObtenerRayoMira(out origen, out dirRayoObj);
			}
			else
			{
				origen = camObj.GlobalPosition;
				dirRayoObj = -camObj.GlobalTransform.Basis.Z;
			}
			float distMaxObj = miraPiPActivaHud ? 950.0f : 240.0f;
			Vector3 destino = origen + dirRayoObj * distMaxObj;
			var query = PhysicsRayQueryParameters3D.Create(origen, destino);
			var exclObj = new Godot.Collections.Array<Rid> { GetRid() };
			if (EnTanque) exclObj.Add(_tanqueActual.GetRid());
			if (EnMoto) exclObj.Add(_motoActual.GetRid());
			query.Exclude = exclObj;

			// Desplazar etiqueta de objetivo por debajo del lente circular cuando la mira ojo de pez está activa
			if (miraPiPActivaHud)
			{
				float vpH = GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f;
				float offBajoLente = Mathf.Clamp(vpH * 0.335f + 12.0f, 150.0f, vpH * 0.405f);
				_objetivoLabel.OffsetTop = offBajoLente;
				_objetivoLabel.OffsetBottom = offBajoLente + 44.0f;
			}
			else
			{
				_objetivoLabel.OffsetTop = 26.0f;
				_objetivoLabel.OffsetBottom = 74.0f;
			}

			// Atravesar cercas de malla ciclón / alambre con la mira y telémetro (ej. Fetraragua)
			Godot.Collections.Dictionary hit = new();
			for (int pm = 0; pm < 4; pm++)
			{
				hit = spaceState.IntersectRay(query);
				if (hit.Count == 0) break;
				if (hit["collider"].Obj is Node colM && colM.HasMeta("es_malla_permeable_balas"))
				{
					if (colM is CollisionObject3D coM) exclObj.Add(coM.GetRid());
					query.Exclude = exclObj;
					query.From = hit["position"].AsVector3() + dirRayoObj * 0.08f;
					continue;
				}
				break;
			}
			_ultimaDistanciaBlancoM = hit.Count > 0 ? origen.DistanceTo(hit["position"].AsVector3()) : -1.0f;
			if (hit.Count > 0 && hit["collider"].Obj is Node colNodo)
			{
				Vector3 hitPos = hit["position"].AsVector3();
				float dist = origen.DistanceTo(hitPos);

				if (colNodo is TanqueT72 tanq)
				{
					tipoMira = tanq.EsHostil ? ReticulaTactica.TipoObjetivoMira.Hostil : ReticulaTactica.TipoObjetivoMira.Interactuable;
					string nombreT = tanq.EsHostil ? "T-80BVM BLINDADO HOSTIL" : "TANQUE T-80BVM";
					_objetivoLabel.AddThemeColorOverride("font_color", tanq.EsHostil ? new Color(1.0f, 0.34f, 0.24f) : new Color(0.95f, 0.88f, 0.38f));
					_objetivoLabel.Text = $"{nombreT}  |  {tanq.ObtenerResumenEstado()}  |  HP: {tanq.Salud:F0}/{tanq.SaludMax:F0}  |  {dist:F1} m";
				}
				else if (colNodo is EnemigoIA en && !en.Muerto)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Hostil;
					string rango = en.EsSniper ? "SNIPER DE AZOTEA" : (en.EsPesado ? "HOSTIL PESADO" : "HOSTIL ASALTO");
					_objetivoLabel.AddThemeColorOverride("font_color", en.EsSniper ? new Color(1.0f, 0.34f, 0.88f) : new Color(1.0f, 0.32f, 0.25f));
					_objetivoLabel.Text = $"{rango}  |  HP: {en.Hp:F0}/{en.HpMax:F0}  |  {dist:F1} m";
				}
				else if (colNodo is MinasGrillNpc mgNpc && !mgNpc.Muerto)
				{
					tipoMira = mgNpc.Rol == RolMinasGrill.VigilanteNocturno
						? ReticulaTactica.TipoObjetivoMira.Interactuable
						: ReticulaTactica.TipoObjetivoMira.Destructible;
					Color colMg = mgNpc.Rol == RolMinasGrill.VigilanteNocturno
						? new Color(0.45f, 0.82f, 1.0f)
						: new Color(1.0f, 0.76f, 0.30f);
					_objetivoLabel.AddThemeColorOverride("font_color", colMg);
					_objetivoLabel.Text = $"{mgNpc.NombreRolHud}  |  {mgNpc.ActividadActual}  |  HP: {mgNpc.Hp:F0}/{mgNpc.HpMax:F0}  |  {dist:F1} m";
				}
				else if (colNodo is NpcHitoInteractivo npcH && !npcH.Muerto)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.34f));
					string rolH = npcH.EsTrabajador ? "TRABAJADOR LOCAL" : "CLIENTE LOCAL";
					_objetivoLabel.Text = $"{rolH}  |  HP: {npcH.Hp:F0}/{npcH.HpMax:F0}  |  {dist:F1} m";
				}
				else if (colNodo is CivilPanico cv && !cv.Muerto)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.72f, 0.28f));
					string estadoCv = cv.Modo == CivilPanico.ModoComportamientoCivil.CaminandoCalmado ? "TRANSEÚNTE" : "CIVIL EN PÁNICO";
					_objetivoLabel.Text = $"{estadoCv}  |  HP: {cv.Hp:F0}/{cv.HpMax:F0}  |  {dist:F1} m";
				}
				else if (VehiculoUrbano.ResolverDesdeCollider(colNodo, out _, out bool esPuertaVeh) is VehiculoUrbano vehObj)
				{
					bool puedeSubir = !EnVehiculo && !vehObj.Destruido && !vehObj.Ardiendo && dist <= 4.2f;
					tipoMira = puedeSubir
						? ReticulaTactica.TipoObjetivoMira.Interactuable
						: (vehObj.Destruido ? ReticulaTactica.TipoObjetivoMira.Neutro : ReticulaTactica.TipoObjetivoMira.Explosivo);
					_objetivoLabel.AddThemeColorOverride("font_color", puedeSubir ? new Color(0.45f, 0.96f, 1.0f) : new Color(1.0f, 0.64f, 0.22f));
					if (vehObj.Destruido)
					{
						_objetivoLabel.Text = $"{vehObj.NombreDisplay} (DESTRUIDO)  |  {dist:F1} m";
					}
					else if (vehObj.Ardiendo)
					{
						_objetivoLabel.Text = $"🔥 {vehObj.NombreDisplay} EN LLAMAS (¡ALÉJATE!)  |  {dist:F1} m";
					}
					else if (puedeSubir)
					{
						bool requierePalVeh = EnMundoAbiertoEconomia && !ModoSandbox && !vehObj.EsAutobus && !vehObj.HasMeta("auto_forzado_jugador");
						string accionP = requierePalVeh
							? $"[E / USAR] 🔒 Forzar con Palanca y robar ({vehObj.NombreDisplay})"
							: (vehObj.TieneConductorNpc
								? $"[E / USAR] Abrir puerta y sacar conductor ({vehObj.NombreDisplay})"
								: $"[E / USAR] Abrir puerta y subir ({vehObj.NombreDisplay})");
						_objetivoLabel.Text = $"{accionP}  |  HP: {vehObj.Salud:F0}/{vehObj.SaludMax:F0}  |  {dist:F1} m";
						EtiquetaInteraccionCercana = requierePalVeh ? "FORZAR" : (vehObj.TieneConductorNpc ? "ROBAR" : "SUBIR");
					}
					else
					{
						string prefijoP = esPuertaVeh ? "PUERTA · " : "";
						_objetivoLabel.Text = $"{prefijoP}{vehObj.NombreDisplay}  |  HP: {vehObj.Salud:F0}/{vehObj.SaludMax:F0}  |  {dist:F1} m";
					}
				}
				else if (TvPantallaLive.ResolverDesdeCollider(colNodo) is TvPantallaLive tvObj && tvObj.PermiteControlRemoto)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Interactuable;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.38f, 0.94f, 1.0f));
					string titTv = TvStreamingManager.Instancia?.TituloActual ?? "En vivo";
					_objetivoLabel.Text = dist <= 5.5f
						? $"[E / USAR] CONTROL REMOTO {tvObj.NombreDisplay} · {titTv}  |  {dist:F1} m"
						: $"{tvObj.NombreDisplay} · {titTv}  |  {dist:F1} m";
					if (!EnVehiculo && dist <= 5.5f) EtiquetaInteraccionCercana = "TV 55\"";
				}
				else if (AsientoInteractivo.ResolverDesdeCollider(colNodo) is AsientoInteractivo asObj && !EnAsiento)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Interactuable;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.48f, 0.98f, 0.72f));
					_objetivoLabel.Text = dist <= 3.8f
						? $"[E / USAR] SENTARSE EN {asObj.NombreDisplay}  |  {dist:F1} m"
						: $"{asObj.NombreDisplay}  |  {dist:F1} m";
					if (!EnVehiculo && dist <= 3.8f) EtiquetaInteraccionCercana = "SENTARSE";
				}
				else if (PuertaInteractiva.ResolverDesdeCollider(colNodo) is PuertaInteractiva puertaObj)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Interactuable;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.55f, 0.95f, 1.0f));
					_objetivoLabel.Text = dist <= 4.2f
						? $"[E / USAR] {puertaObj.ObtenerEtiquetaAccion()}  |  {dist:F1} m"
						: $"{puertaObj.ObtenerEtiquetaAccion()}  |  {dist:F1} m";
					if (!EnVehiculo && dist <= 4.2f) EtiquetaInteraccionCercana = (puertaObj.CerradaConLlave && !puertaObj.Abierta) ? "FORZAR" : (puertaObj.Abierta ? "CERRAR" : "ABRIR");
				}
				else if (_mundo?.HitosCoromoto != null && _mundo.HitosCoromoto.IntentarObtenerEtiquetaCollider(colNodo, out string lblHito, out string btnCortoHito))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Interactuable;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.78f));
					_objetivoLabel.Text = dist <= 4.4f
						? $"[E / USAR] {lblHito}  |  {dist:F1} m"
						: $"{lblHito}  |  {dist:F1} m";
					if (!EnVehiculo && dist <= 4.4f) EtiquetaInteraccionCercana = btnCortoHito;
				}
				else if (colNodo is CorotoReactivo corotoObj && !corotoObj.Destruido)
				{
					bool enAlcanceCoroto = EstaEnAlcanceInteraccion(hitPos, dist);
					tipoMira = corotoObj.Tipo == TipoCoroto.BombonaGas
						? ReticulaTactica.TipoObjetivoMira.Explosivo
						: (corotoObj.EsCargable && enAlcanceCoroto ? ReticulaTactica.TipoObjetivoMira.Interactuable : ReticulaTactica.TipoObjetivoMira.Destructible);
					_objetivoLabel.AddThemeColorOverride("font_color", corotoObj.Tipo == TipoCoroto.BombonaGas
						? new Color(1.0f, 0.55f, 0.20f)
						: (corotoObj.CabeEnMochila ? new Color(0.45f, 0.96f, 0.78f) : new Color(1.0f, 0.92f, 0.55f)));

					if (!EnVehiculo && !CargandoObjeto && enAlcanceCoroto)
					{
						if (corotoObj.CabeEnMochila)
						{
							_objetivoLabel.Text = $"[E] Agarrar  |  [Mantener E] Mochila  |  {corotoObj.NombreDisplay} ({corotoObj.Mass:F1} kg)  |  {dist:F1} m";
							EtiquetaInteraccionCercana = "AGARRAR";
						}
						else if (corotoObj.EsCargable)
						{
							_objetivoLabel.Text = $"[E] Cargar (2 manos)  |  {corotoObj.NombreDisplay} ({corotoObj.Mass:F0} kg · NO mochila)  |  {dist:F1} m";
							EtiquetaInteraccionCercana = "CARGAR";
						}
						else
						{
							_objetivoLabel.Text = $"[E] Empujar  |  {corotoObj.NombreDisplay} ({corotoObj.Mass:F0} kg)  |  HP: {corotoObj.Hp:F0}  |  {dist:F1} m";
							EtiquetaInteraccionCercana = "EMPUJAR";
						}
					}
					else
					{
						_objetivoLabel.Text = $"{corotoObj.NombreDisplay} ({corotoObj.Mass:F1} kg)  |  HP: {corotoObj.Hp:F0}  |  {dist:F1} m";
					}
				}
				else if (colNodo is VidrioRompible)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.90f, 1.0f));
					_objetivoLabel.Text = $"VENTANA DE VIDRIO  |  {dist:F1} m";
				}
				else if (AscensorInteractivo.IntentarResolverBoton(colNodo, out var ascObj, out _, out _, out string txtBtn))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Interactuable;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.65f));
					_objetivoLabel.Text = ascObj.Averiado ? "ASCENSOR FUERA DE SERVICIO" : $"[E / USAR] {txtBtn}  |  {dist:F1} m";
					if (!EnVehiculo && !ascObj.Averiado && dist <= 4.2f) EtiquetaInteraccionCercana = "ASCENS";
				}
				else if (colNodo is PiezaEstructural pz && !pz.Destruida)
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.92f, 0.55f));
					string tipoTxt = pz.Tipo switch
					{
						TipoPiezaEstructural.Columna => "Columna Concreto",
						TipoPiezaEstructural.Losa => "Losa / Platabanda",
						TipoPiezaEstructural.Escalera => "Escalera de Concreto",
						TipoPiezaEstructural.CasetaAzotea => "Caseta de Azotea",
						TipoPiezaEstructural.Baranda => "Baranda Metálica",
						TipoPiezaEstructural.FosoAscensor => "Foso de Ascensor",
						_ => "Pared de Bloque"
					};
					var edReg = pz.EdificioPadre?.Registro
						?? (colNodo.HasMeta("interior_building_id") ? _mundo.ObtenerEdificioPorId((int)colNodo.GetMeta("interior_building_id")) : null);
					string edNombre = (edReg != null && !string.IsNullOrEmpty(edReg.Nombre))
						? edReg.Nombre
						: $"Estructura #{edReg?.Id ?? 0:D4}";
					string pisoStr = pz.Tipo == TipoPiezaEstructural.CasetaAzotea ? "Azotea" : $"Piso {pz.Piso + 1}";
					_objetivoLabel.Text = $"{edNombre} — {tipoTxt} ({pisoStr})  |  HP: {pz.Hp:F0}/{pz.HpMax:F0}  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_tanques_techo_ambient") || colNodo.HasMeta("tanque_agua_dinamico_id"))
				{
					bool puedeEsconder = !EnVehiculo && !EscondidoEnTanqueAgua && colNodo.HasMeta("is_tanques_techo_ambient") && dist <= 3.6f;
					tipoMira = puedeEsconder ? ReticulaTactica.TipoObjetivoMira.Interactuable : ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.45f, 0.86f, 1.0f));
					if (puedeEsconder)
					{
						_objetivoLabel.Text = $"[E / USAR] METERSE EN TANQUE DE AGUA (ESCONDITE)  |  {dist:F1} m";
						EtiquetaInteraccionCercana = "ESCONDER";
					}
					else
					{
						_objetivoLabel.Text = $"TANQUE DE AGUA (DESTRUCTIBLE)  |  {dist:F1} m";
					}
				}
				else if (colNodo.HasMeta("is_casetas_techo_ambient"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.58f));
					_objetivoLabel.Text = $"CASETA TÉCNICA DE AZOTEA (DESTRUCTIBLE)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_surtidor_gasolina"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Explosivo;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.36f, 0.14f));
					_objetivoLabel.Text = $"SURTIDOR DE GASOLINA — TANQUES SUBTERRÁNEOS (¡EXPLOSIVO COLOSAL!)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_estructura_gasolinera"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Explosivo;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.52f, 0.18f));
					_objetivoLabel.Text = $"ESTACIÓN DE SERVICIO (ESTRUCTURA + CISTERNAS SUBTERRÁNEAS)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_semaforos_ambient"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.62f));
					_objetivoLabel.Text = $"SEMÁFORO VIAL (DESTRUCTIBLE)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_postes_ambient"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.55f));
					_objetivoLabel.Text = $"POSTE DE ALUMBRADO (DESTRUCTIBLE)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_reja_parque"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					bool esMuroEst = colNodo.HasMeta("is_muro_estadio");
					_objetivoLabel.AddThemeColorOverride("font_color", esMuroEst ? new Color(0.98f, 0.86f, 0.45f) : new Color(0.55f, 0.96f, 0.62f));
					string secReja = colNodo.HasMeta("reja_sector") ? (string)colNodo.GetMeta("reja_sector") : "Parque Santos Michelena";
					string prefijo = esMuroEst ? "MURO DEL ESTADIO" : "REJA DEL PARQUE";
					_objetivoLabel.Text = $"{prefijo} · {secReja.ToUpperInvariant()} (DESTRUCTIBLE)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_estadio_destructible"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.84f, 0.36f));
					string nomEst = colNodo.HasMeta("estadio_nombre") ? (string)colNodo.GetMeta("estadio_nombre") : "ESTADIO DE MARACAY";
					_objetivoLabel.Text = $"{nomEst.ToUpperInvariant()} (DESTRUCTIBLE)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_carros_ambient"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Explosivo;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.58f, 0.22f));
					_objetivoLabel.Text = $"VEHÍCULO ESTACIONADO (¡EXPLOSIVO!)  |  {dist:F1} m";
				}
				else if (colNodo.HasMeta("is_building_chunk") || colNodo.HasMeta("interior_building_id"))
				{
					tipoMira = ReticulaTactica.TipoObjetivoMira.Destructible;
					_objetivoLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.92f, 0.55f));
					var ed = colNodo.HasMeta("interior_building_id")
						? _mundo.ObtenerEdificioPorId((int)colNodo.GetMeta("interior_building_id"))
						: _mundo.BuscarEdificioEnPunto(hitPos, hit["normal"].AsVector3());
					if (ed != null)
					{
						if (ed.Clase == "muro_perimetral")
						{
							_objetivoLabel.Text = $"Muro Perimetral / Medianera  |  {ed.Alto:F1} m  |  {dist:F1} m";
						}
						else
						{
							string titulo = !string.IsNullOrEmpty(ed.Nombre) ? ed.Nombre : $"Estructura #{ed.Id:D4}";
							string pisosTxt = ed.Pisos == 1 ? "1 piso" : $"{ed.Pisos} pisos";
							_objetivoLabel.Text = $"{titulo}  |  {pisosTxt} ({ed.Alto:F1} m)  |  {ed.Area:F0} m²  |  {dist:F1} m";
						}
					}
					else _objetivoLabel.Text = "";
				}
				else _objetivoLabel.Text = "";
			}
			else _objetivoLabel.Text = "";
			}
		}
		_reticula?.EstablecerObjetivo(tipoMira);

		if (!EnVehiculo && string.IsNullOrEmpty(EtiquetaInteraccionCercana))
		{
			string etqApo = _mundo?.DirectorApocalipsis?.ObtenerEtiquetaInteraccionCercana(GlobalPosition) ?? "";
			if (!string.IsNullOrEmpty(etqApo)) EtiquetaInteraccionCercana = etqApo;
			else
			{
				string etqPoi = _mundo?.Tactico?.ObtenerEtiquetaPoiCercano(GlobalPosition) ?? "";
				if (!string.IsNullOrEmpty(etqPoi)) EtiquetaInteraccionCercana = etqPoi;
				else
				{
					var pProx = _mundo?.Interiores?.BuscarPuertaCercana(GlobalPosition + Vector3.Up * 1.1f, 2.25f);
					if (pProx != null) EtiquetaInteraccionCercana = pProx.Abierta ? "CERRAR" : "ABRIR";
					else if (_mundo?.Interiores?.BuscarAscensorConJugadorDentro(GlobalPosition) != null) EtiquetaInteraccionCercana = "AZOTEA";
				}
			}
		}
		if (prevInter != EtiquetaInteraccionCercana)
		{
			_tactil?.QueueRedraw();
		}

		bool cercaTanqueAhora = CercaDeTanque;
		bool cercaMiniTanqueAhora = CercaDeMiniTanque;
		bool cercaMotoAhora = CercaDeMoto;
		if (cercaTanqueAhora != _eraCercaDeTanque || cercaMiniTanqueAhora != _eraCercaDeMiniTanque || cercaMotoAhora != _eraCercaDeMoto)
		{
			_eraCercaDeTanque = cercaTanqueAhora;
			_eraCercaDeMiniTanque = cercaMiniTanqueAhora;
			_eraCercaDeMoto = cercaMotoAhora;
			_tactil?.QueueRedraw();
		}
		string promptApo = !EnVehiculo ? (_mundo?.DirectorApocalipsis?.ObtenerPromptAccionCercana(GlobalPosition) ?? "") : "";
		if (_objetivoLabel != null && !string.IsNullOrEmpty(promptApo))
		{
			_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.36f, 1.0f, 0.68f));
			_objetivoLabel.Text = _esMovil ? promptApo.Replace("[E]", "[USAR]") : promptApo;
		}
		else if (_objetivoLabel != null && string.IsNullOrEmpty(_objetivoLabel.Text) && !_esMovil)
		{
			if (cercaMiniTanqueAhora)
			{
				_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.56f));
				_objetivoLabel.Text = "[E] SUBIR AL TANQUE ARAÑA";
			}
			else if (cercaMotoAhora)
			{
				_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.35f, 0.94f, 1.0f));
				_objetivoLabel.Text = "[E] SUBIR A LA MOTO URBANA";
			}
			else if (cercaTanqueAhora)
			{
				_objetivoLabel.AddThemeColorOverride("font_color", new Color(0.45f, 1.0f, 0.62f));
				_objetivoLabel.Text = "[E] SUBIR AL TANQUE T-80BVM";
			}
		}

		// Actualizar la barra de atajos en PC DESPUÉS de evaluar si hace falta mostrar [E] Usar
		if (!_esMovil && _lblAtajosPc != null)
		{
			string txtAtajos;
			if (EnPickupTorreta)
			{
				txtAtajos = "PILOTO AUTOMÁTICO | [Ratón] Apuntar M2 .50 [Clic Izq] Disparar [Rueda] Zoom [Clic Med] Reset Zoom";
			}
			else if (EnTanque)
			{
				string barAtj = (_tanqueActual.TieneBarreminas && _tanqueActual.CargasBarreminas > 0) ? "[U] Barreminas:ON" : "[U] Barreminas";
				string nvgT = _nvgActivo ? "[I] NVG:ON" : "[I] NVG";
				txtAtajos = $"[WASD] Conducir [Q] Turbo [Esp] Freno [Izq] 125mm [Der] 12.7mm {barAtj} [O] Escotilla [V] Vista [X] Sonar {nvgT} [J] Gráf [L] Etiq [E] Salir";
			}
			else if (EnMiniTanque)
			{
				string nvgM = _nvgActivo ? "[I] NVG:ON" : "[I] NVG";
				txtAtajos = $"[WASD] Conducir [Q] Turbo [Esp] Freno | AUTOFIRE 30mm ([Izq] Manual) [Rueda] Zoom [V] Vista {nvgM} [E] Salir";
			}
			else if (EnMoto)
			{
				string nvgMo = _nvgActivo ? "[I] NVG:ON" : "[I] NVG";
				txtAtajos = $"[WASD] Conducir [Q] Turbo [Esp] Freno [Izq] Subfusil [Der] Granada [V] Vista {nvgMo} [E] Bajar";
			}
			else if (EnVehiculoUrbano)
			{
				string nvgV = _nvgActivo ? "[I] NVG:ON" : "[I] NVG";
				txtAtajos = $"[WASD] Conducir [Esp] Freno [Z] Bocina [V] Vista {nvgV} [M] Mapa [N] Clima [E] Bajar";
			}
			else if (EnAsiento)
			{
				txtAtajos = "[E] Control Remoto Smart TV 55\" | [Espacio / WASD] Levantarse | [V] 1ª/3ª Persona | [Enter] Chat | [Shift] Voz";
			}
			else if (_modoDron)
			{
				string nvgD = _nvgActivo ? "[I] NVG:ON" : "[I] NVG";
				txtAtajos = $"[G/F6] 19 Armas [Num8] Subir [Num2] Bajar [Q] Turbo [+/-] Zoom [Izq] Atacar [N] Clima {nvgD} [F] Salir";
			}
			else if (ModoMisionParkour)
			{
				txtAtajos = "PARKOUR PC | [Clic Izq] Golpes [H] Patada [Clic Der] Bloq [Ctrl] Esquive [K] Combate | [1-5] Acrobacias [6] Empujar [R] CP [V] Vista [P] Pausa";
			}
			else if (ModoMisionFranco)
			{
				string usarStr = NecesitaUsar ? " [E] Usar" : "";
				string nvgStr = _nvgActivo ? " [I] NVG:ON" : " [I] NVG";
				string luzStr = _linternaModo == 1 ? " [Z] Luz:ON" : (_linternaModo == 2 ? " [Z] Luz:OFF" : " [Z] Luz");
				string redStr = (RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
					? $" | Sala:{RedMultijugador.Instancia.TotalJugadoresConectados}"
					: "";
				txtAtajos = $"[G/F6] 5 Armas FRANCO{usarStr} [Rueda/+/-] Zoom [Alt] Prone [F8] Binoculares{nvgStr}{luzStr} [V] 1ª/3ª [Shift] Voz{redStr}";
			}
			else
			{
				string usarStr = NecesitaUsar ? " [E] Usar" : "";
				string tanqueStr = (!EsPartidaVps && !SistemaMisiones.EnModoMision) ? " [T] Tanque" : "";
				string nvgStr = _nvgActivo ? " [I] NVG:ON" : " [I] NVG";
				string luzStr = _linternaModo == 1 ? " [Z] Luz:ON" : (_linternaModo == 2 ? " [Z] Luz:OFF" : " [Z] Luz");
				string redStr = (RedMultijugador.Instancia != null && RedMultijugador.Instancia.EsMultijugadorActivo)
					? $" | Sala:{RedMultijugador.Instancia.TotalJugadoresConectados}"
					: "";
				txtAtajos = $"[G/F6] 19 Armas{usarStr} [Tab] Mochila [M] Mapa [N] Clima{nvgStr}{luzStr}{tanqueStr} [Y] Moto [V] 1ª/3ª [Shift] Voz [F] Dron{redStr}";
			}
			_lblAtajosPc.Text = txtAtajos;
			Font fAtj = ThemeDB.FallbackFont;
			if (fAtj != null)
			{
				float vpW = GetViewport()?.GetVisibleRect().Size.X ?? 1280.0f;
				float escHudPc = GestorGraficosMaracay.FactorEscalaUiPc;
				float physY = (GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f) / Mathf.Max(0.42f, escHudPc);
				float sMini = Mathf.Clamp(physY / 720.0f, 0.72f, 1.55f) * escHudPc;
				int baseAtj = Mathf.Max(13, Mathf.RoundToInt(24.0f * escHudPc));
				float maxAtjW = Mathf.Max(260.0f, vpW - Mathf.Round(198.0f * sMini));
				float wAtj = fAtj.GetStringSize(txtAtajos, HorizontalAlignment.Left, -1, baseAtj).X;
				int fsAtj = wAtj > maxAtjW && wAtj > 1.0f
					? Mathf.Clamp(Mathf.FloorToInt(baseAtj * (maxAtjW / wAtj)), 10, baseAtj)
					: baseAtj;
				_lblAtajosPc.AddThemeFontSizeOverride("font_size", fsAtj);
				_lblAtajosPc.AddThemeConstantOverride("outline_size", fsAtj <= 16 ? 2 : 3);
			}
		}
	}

	// =========================================================================
	// LA HORA DEL KUNG FU — Sistema de Combate Mano a Mano (PC, Android y Red)
	// =========================================================================
	private int _kfComboPaso = 0;
	private float _kfComboVentana = 0.0f;
	private float _kfCooldown = 0.0f;
	private bool _kfBloqueando = false;
	private bool _kfBloqueoMovil = false;
	private float _kfIframesTimer = 0.0f;
	private float _kfImpulsoTimer = 0.0f;
	private Vector3 _kfImpulsoVel = Vector3.Zero;
	private float _kfHitPendienteTimer = 0.0f;
	private float _kfHitDano = 0.0f;
	private float _kfHitAlcance = 1.9f;
	private float _kfHitEmpuje = 3.0f;
	private bool _kfHitPesado = false;
	private bool _kfHitCabeza = false;
	private bool _kfKatanaActiva = false;
	private bool _kfDrawAlt = false;
	private bool _kfSheathAlt = false;
	private int _kfKatanaCycle = 0;
	private int _kfSpecialCycle = 0;
	private float _kfPowerUpTimer = 0.0f;
	private float _kfPrevYaw = 0.0f;
	private float _kfYawAcum = 0.0f;
	private float _kfYawVentana = 0.0f;
	private bool _kfHitConKatana = false;
	private float _kfHitPendienteTimer2 = 0.0f;
	private float _kfHitDano2 = 0.0f;
	private float _kfHitAlcance2 = 2.8f;
	private float _kfHitEmpuje2 = 6.0f;
	private float _kfHitstopTimer = 0.0f;
	private AudioStreamPlayer _kfSfxPlayer;
	private int _kfKickComboPaso = 0;
	private float _kfKickComboVentana = 0.0f;
	private bool _kfTauntAlt = false;
	private Node3D _kfGrabObjetivo = null;
	private float _kfGrabTimer = 0.0f;
	private int _kfGrabGolpes = 0;
	private float _kfGrabStartCheckTimer = 0.0f;
	private float _kfGrabHitPendingTimer = 0.0f;
	private float _kfGrabBreakPendingTimer = 0.0f;
	private bool _kfGrabBreakEsRemate = false;

	public void EstablecerBloqueoKungFuMovil(bool activo)
	{
		_kfBloqueoMovil = activo;
	}

	private void ActualizarKungFu(float dt)
	{
		bool activo = EnModoKungFu && !EstaMuerto && !ChatAbierto && !ControlTvAbierto && !DialogoMemeAbierto;
		_avatarRig?.EstablecerModoKungFu(activo);
		if (!activo && _kfKatanaActiva)
		{
			_kfKatanaActiva = false;
		}
		_avatarRig?.EstablecerModoKatanaFight(activo && _kfKatanaActiva);

		if (_kfPowerUpTimer > 0.0f) _kfPowerUpTimer = Mathf.Max(0.0f, _kfPowerUpTimer - dt);
		if (_kfHitstopTimer > 0.0f)
		{
			_kfHitstopTimer = Mathf.Max(0.0f, _kfHitstopTimer - dt);
		}
		if (_kfCooldown > 0.0f) _kfCooldown = Mathf.Max(0.0f, _kfCooldown - dt);
		if (_kfComboVentana > 0.0f)
		{
			_kfComboVentana = Mathf.Max(0.0f, _kfComboVentana - dt);
			if (_kfComboVentana <= 0.0f) _kfComboPaso = 0;
		}
		if (_kfKickComboVentana > 0.0f)
		{
			_kfKickComboVentana = Mathf.Max(0.0f, _kfKickComboVentana - dt);
			if (_kfKickComboVentana <= 0.0f) _kfKickComboPaso = 0;
		}
		if (_kfIframesTimer > 0.0f) _kfIframesTimer = Mathf.Max(0.0f, _kfIframesTimer - dt);

		if (_kfImpulsoTimer > 0.0f)
		{
			_kfImpulsoTimer = Mathf.Max(0.0f, _kfImpulsoTimer - dt);
			Velocity = new Vector3(_kfImpulsoVel.X, Velocity.Y, _kfImpulsoVel.Z);
		}

		if (_kfHitPendienteTimer > 0.0f)
		{
			_kfHitPendienteTimer -= dt;
			if (_kfHitPendienteTimer <= 0.0f)
			{
				EjecutarHitboxKungFu(_kfHitDano, _kfHitAlcance, _kfHitEmpuje, _kfHitPesado, _kfHitCabeza, _kfHitConKatana);
			}
		}
		if (_kfHitPendienteTimer2 > 0.0f)
		{
			_kfHitPendienteTimer2 -= dt;
			if (_kfHitPendienteTimer2 <= 0.0f)
			{
				ReproducirSfxKatana("slash_heavy");
				_avatarRig?.ActivarEstelaKatana(0.28f);
				EjecutarHitboxKungFu(_kfHitDano2, _kfHitAlcance2, _kfHitEmpuje2, esPesado: true, esCabeza: true, conKatana: true);
			}
		}

		// Timers del sistema de Agarre / Llave (Grab_Start -> Grab_Idle_A/B -> Grab_Hit_A/B -> Grab_Break_A/B)
		if (_kfGrabStartCheckTimer > 0.0f)
		{
			_kfGrabStartCheckTimer -= dt;
			if (_kfGrabStartCheckTimer <= 0.0f)
			{
				IntentarCapturarObjetivoAgarre();
			}
		}
		if (_kfGrabHitPendingTimer > 0.0f)
		{
			_kfGrabHitPendingTimer -= dt;
			if (_kfGrabHitPendingTimer <= 0.0f)
			{
				AplicarImpactoGolpeEnAgarre();
			}
		}
		if (_kfGrabBreakPendingTimer > 0.0f)
		{
			_kfGrabBreakPendingTimer -= dt;
			if (_kfGrabBreakPendingTimer <= 0.0f)
			{
				AplicarLanzamientoRomperAgarre();
			}
		}
		if (_kfGrabObjetivo != null)
		{
			if (!activo || _kfKatanaActiva || !GodotObject.IsInstanceValid(_kfGrabObjetivo) || ObjetivoAgarreEstaMuerto(_kfGrabObjetivo))
			{
				CancelarAgarreKungFu();
			}
			else
			{
				_kfGrabTimer -= dt;
				AnclarObjetivoAgarre();
				if (_kfGrabTimer <= 0.0f && _kfGrabBreakPendingTimer <= 0.0f)
				{
					EjecutarRomperAgarre(esRemate: false);
				}
			}
		}

		// Detección de giros en el sitio con Katana (kat_turn_l/r y kat_turn_180_l/r)
		float yawNow = Rotation.Y;
		float dYaw = Mathf.Wrap(yawNow - _kfPrevYaw, -Mathf.Pi, Mathf.Pi);
		_kfPrevYaw = yawNow;
		if (activo && _kfKatanaActiva && IsOnFloor() && !EnProne && new Vector2(Velocity.X, Velocity.Z).LengthSquared() < 0.14f)
		{
			_kfYawAcum += dYaw;
			_kfYawVentana += dt;
			if (Mathf.Abs(_kfYawAcum) >= Mathf.DegToRad(48.0f))
			{
				_avatarRig?.NotificarGiroEnSitioKatana(_kfYawAcum);
				_kfYawAcum = 0.0f;
				_kfYawVentana = 0.0f;
			}
			else if (_kfYawVentana > 0.28f)
			{
				_kfYawAcum = 0.0f;
				_kfYawVentana = 0.0f;
			}
		}
		else
		{
			_kfYawAcum = 0.0f;
			_kfYawVentana = 0.0f;
		}

		if (!activo)
		{
			CancelarAgarreKungFu();
			_kfBloqueando = false;
			if (_avatarRig != null) _avatarRig.BloqueandoKungFu = false;
			return;
		}

		bool bloqPc = !_esMovil && Input.MouseMode == Input.MouseModeEnum.Captured &&
			Input.IsMouseButtonPressed(MouseButton.Right) && (_gestor?.C4Plantados ?? 0) == 0;
		_kfBloqueando = (bloqPc || _kfBloqueoMovil) && _kfCooldown <= 0.08f && !EnAgarreKungFu;
		if (_avatarRig != null) _avatarRig.BloqueandoKungFu = _kfBloqueando;

		if (!_esMovil && Input.MouseMode == Input.MouseModeEnum.Captured && !(_mundo?.DirectorParkour != null && _mundo.DirectorParkour.BloqueaMovimiento))
		{
			if (Input.IsActionJustPressed("kf_grab")) EjecutarAgarreKungFu();
			else if (Input.IsActionJustPressed("kf_patada")) EjecutarPatadaKungFu();
			else if (Input.IsActionJustPressed("kf_esquive")) EjecutarEsquiveKungFu();
			else if (Input.IsActionJustPressed("kf_taunt")) EjecutarTauntKungFu();
		}
	}

	public void EjecutarPunoKungFu()
	{
		if (!EnModoKungFu || EstaMuerto || _kfCooldown > 0.0f) return;
		_kfBloqueando = false;

		if (EnModoKatanaFight)
		{
			EjecutarCorteKatanaFight();
			return;
		}

		if (EnAgarreKungFu)
		{
			EjecutarGolpeEnAgarre();
			return;
		}

		string anim;
		float dur;
		float speedScale = 1.0f;
		float delayHit;
		float dano;
		float empuje;
		bool pesado;
		bool cabeza;

		// Cadena completa de 6 puños: los 3 golpes nuevos de Artes Marciales (Atk_P_1..3) + los 3 clásicos (Jab/Cross/Hook)
		switch (_kfComboPaso)
		{
			case 0:
				anim = "ma_atk_p_1"; dur = 0.42f; speedScale = 1.18f; delayHit = 0.14f;
				dano = 19.0f; empuje = 2.8f; pesado = false; cabeza = true;
				_kfComboPaso = 1;
				break;
			case 1:
				anim = "ma_atk_p_2"; dur = 0.52f; speedScale = 1.22f; delayHit = 0.24f;
				dano = 25.0f; empuje = 4.2f; pesado = false; cabeza = false;
				_kfComboPaso = 2;
				break;
			case 2:
				anim = "ma_atk_p_3"; dur = 0.60f; speedScale = 1.22f; delayHit = 0.27f;
				dano = 35.0f; empuje = 7.4f; pesado = true; cabeza = true;
				_kfComboPaso = 3;
				break;
			case 3:
				anim = "kf_jab"; dur = 0.42f; speedScale = 1.0f; delayHit = 0.14f;
				dano = 20.0f; empuje = 2.8f; pesado = false; cabeza = true;
				_kfComboPaso = 4;
				break;
			case 4:
				anim = "kf_cross"; dur = 0.48f; speedScale = 1.0f; delayHit = 0.17f;
				dano = 26.0f; empuje = 4.0f; pesado = false; cabeza = false;
				_kfComboPaso = 5;
				break;
			default:
				anim = (GD.Randf() > 0.4f) ? "kf_hook" : "kf_boxing"; dur = 0.56f; speedScale = 1.0f; delayHit = 0.20f;
				dano = 38.0f; empuje = 8.0f; pesado = true; cabeza = true;
				_kfComboPaso = 0;
				break;
		}

		_kfCooldown = dur * 0.76f;
		_kfComboVentana = 0.85f;
		ConsumirEnergiaAccion(pesado ? 9.0f : 5.0f, obligatoria: false);
		_kfHitPendienteTimer = delayHit;
		_kfHitDano = dano;
		_kfHitAlcance = 2.05f;
		_kfHitEmpuje = empuje;
		_kfHitPesado = pesado;
		_kfHitCabeza = cabeza;
		_kfHitConKatana = false;

		// Pequeño paso al frente para dar sensación real de impacto
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() > 0.001f)
		{
			_kfImpulsoVel = fwd.Normalized() * (pesado ? 3.8f : 2.3f);
			_kfImpulsoTimer = 0.11f;
		}

		_avatarRig?.ReproducirAccionKungFu(anim, dur, speedScale);
		if (anim == "kf_hook") _avatarRig?.EncadenarAccionKungFu("kf_hook_rec", 0.34f, speedScale: 1.5f, interrumpible: true);
		RedMultijugador.Instancia?.NotificarAccionKungFu(anim, dur);
		ReproducirSfxKungFu(esImpacto: false, pesado: pesado);
	}

	private void EjecutarCorteKatanaFight()
	{
		string anim;
		string animRec = "";
		float dur;
		float speedScale = 1.0f;
		float delayHit;
		float dano;
		float alcance;
		float empuje;
		bool pesado;
		bool cabeza;
		float impulsoFwd;
		float multBoost = _kfPowerUpTimer > 0.0f ? 1.35f : 1.0f;
		int varIdx = _kfKatanaCycle;

		// Cadena samurai extendida de 7 pasos rotando TODOS los 15 clips de corte/ataque (UAL1/UAL2 + Pro Sword Pack)
		switch (_kfComboPaso)
		{
			case 0:
			{
				int v = varIdx % 3;
				anim = v == 0 ? "kf_katana_a" : (v == 1 ? "kat_slash_1" : "kat_attack_4");
				animRec = v == 0 ? "kat_reg_a_rec" : "";
				dur = v == 0 ? 0.43f : (v == 1 ? 0.64f : 0.56f);
				speedScale = v == 0 ? 1.0f : (v == 1 ? 2.15f : 1.72f);
				delayHit = 0.16f; dano = 38.0f; alcance = 2.75f; empuje = 4.2f;
				pesado = false; cabeza = false; impulsoFwd = 3.0f;
				_kfComboPaso = 1;
				break;
			}
			case 1:
			{
				int v = varIdx % 3;
				anim = v == 0 ? "kf_katana_b" : (v == 1 ? "kat_slash_3" : "kat_ual_attack");
				animRec = v == 0 ? "kat_reg_b_rec" : "";
				dur = v == 0 ? 0.52f : (v == 1 ? 0.68f : 0.66f);
				speedScale = v == 0 ? 1.0f : 2.10f;
				delayHit = 0.18f; dano = 44.0f; alcance = 2.85f; empuje = 5.0f;
				pesado = false; cabeza = true; impulsoFwd = 3.5f;
				_kfComboPaso = 2;
				break;
			}
			case 2:
			{
				int v = varIdx % 3;
				anim = v == 0 ? "kat_slash_5" : (v == 1 ? "kat_attack_2" : "kf_katana_c");
				dur = v == 0 ? 0.64f : (v == 1 ? 0.72f : 0.78f);
				speedScale = v == 0 ? 1.95f : (v == 1 ? 1.75f : 1.45f);
				delayHit = 0.21f; dano = 50.0f; alcance = 2.95f; empuje = 6.4f;
				pesado = true; cabeza = false; impulsoFwd = 4.2f;
				_kfComboPaso = 3;
				break;
			}
			case 3:
			{
				bool alt = (varIdx % 2) == 0;
				anim = alt ? "kat_attack_3" : "kat_slash_4";
				dur = alt ? 0.78f : 0.86f;
				speedScale = alt ? 2.05f : 2.35f;
				delayHit = 0.24f; dano = 54.0f; alcance = 3.00f; empuje = 7.4f;
				pesado = true; cabeza = true; impulsoFwd = 4.6f;
				_kfComboPaso = 4;
				break;
			}
			case 4:
			{
				bool alt = (varIdx % 2) == 0;
				anim = alt ? "kat_attack_1" : "kat_slash_2";
				dur = 0.96f;
				speedScale = alt ? 2.25f : 2.60f;
				delayHit = 0.22f; dano = 42.0f; alcance = 3.05f; empuje = 5.8f;
				pesado = true; cabeza = true; impulsoFwd = 4.8f;
				_kfHitPendienteTimer2 = 0.52f;
				_kfHitDano2 = 56.0f * multBoost;
				_kfHitAlcance2 = 3.15f;
				_kfHitEmpuje2 = 8.4f;
				_kfComboPaso = 5;
				break;
			}
			case 5:
			{
				anim = "kat_ual_reg_combo";
				dur = 1.05f;
				speedScale = 2.35f;
				delayHit = 0.20f; dano = 46.0f; alcance = 3.10f; empuje = 6.2f;
				pesado = true; cabeza = true; impulsoFwd = 5.0f;
				_kfHitPendienteTimer2 = 0.56f;
				_kfHitDano2 = 62.0f * multBoost;
				_kfHitAlcance2 = 3.20f;
				_kfHitEmpuje2 = 9.2f;
				_kfComboPaso = 6;
				break;
			}
			default:
			{
				// Paso 7: Remate pesado final samurai de doble corte letal
				anim = "kf_katana_heavy";
				dur = 1.12f;
				speedScale = 1.55f;
				delayHit = 0.24f; dano = 52.0f; alcance = 3.15f; empuje = 6.8f;
				pesado = true; cabeza = true; impulsoFwd = 5.6f;
				_kfHitPendienteTimer2 = 0.58f;
				_kfHitDano2 = 76.0f * multBoost;
				_kfHitAlcance2 = 3.30f;
				_kfHitEmpuje2 = 11.2f;
				_kfComboPaso = 0;
				_kfKatanaCycle++;
				break;
			}
		}

		_kfCooldown = dur * 0.68f;
		_kfComboVentana = 1.05f;
		ConsumirEnergiaAccion(pesado ? 12.0f : 7.0f, obligatoria: false);
		_kfHitPendienteTimer = delayHit;
		_kfHitDano = dano * multBoost;
		_kfHitAlcance = alcance;
		_kfHitEmpuje = empuje;
		_kfHitPesado = pesado;
		_kfHitCabeza = cabeza;
		_kfHitConKatana = true;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() > 0.001f)
		{
			_kfImpulsoVel = fwd.Normalized() * impulsoFwd;
			_kfImpulsoTimer = pesado ? 0.18f : 0.12f;
		}

		_avatarRig?.ReproducirAccionKungFu(anim, dur, speedScale);
		if (!string.IsNullOrEmpty(animRec))
		{
			_avatarRig?.EncadenarAccionKungFu(animRec, 0.36f, speedScale: 1.5f, interrumpible: true);
		}
		RedMultijugador.Instancia?.NotificarAccionKungFu(anim, dur);
		ReproducirSfxKatana(pesado ? "slash_heavy" : "slash");
	}

	public void EjecutarPatadaKungFu()
	{
		if (!EnModoKungFu || EstaMuerto || _kfCooldown > 0.0f) return;
		_kfBloqueando = false;
		_kfComboPaso = 0;

		// PATADA BAJA LANZADORA: si hay pilas de madera o escombros/troncos frente a tus pies,
		// los patea limpiamente hacia arriba al aire para que puedas cortarlos en pleno vuelo!
		Vector3 fwdPatLow = -GlobalTransform.Basis.Z;
		fwdPatLow.Y = 0.0f;
		fwdPatLow = fwdPatLow.LengthSquared() > 0.001f ? fwdPatLow.Normalized() : Vector3.Forward;
		int lanzadosAire = _gestor?.LanzarEscombrosAlAireDesdePatada(GlobalPosition, fwdPatLow, 3.8f) ?? 0;
		if (lanzadosAire > 0)
		{
			_kfCooldown = 0.44f;
			ConsumirEnergiaAccion(8.0f, obligatoria: false);
			SumarEnergiaCorte(12.0f);
			_avatarRig?.ReproducirAccionKungFu("ma_atk_k_1", 0.56f, speedScale: 1.48f);
			RedMultijugador.Instancia?.NotificarAccionKungFu("ma_atk_k_1", 0.56f);
			ReproducirSfxKungFu(esImpacto: true, pesado: false);
			_combate?.MostrarAlerta($"🦵 ¡PATADA BAJA LANZADORA! {lanzadosAire} piezas al aire — ¡CÓRTALAS YA!", 1.8f);
			return;
		}

		// Catálogo unificado de TODAS las patadas disponibles (extensible para futuras patadas: se comparten en Fight y Modo Samurai!)
		if (EnModoKatanaFight)
		{
			bool sprintExpl = (Input.IsActionPressed("correr") || _sprintLatchPc) && new Vector2(Velocity.X, Velocity.Z).Length() > 5.8f;
			if (sprintExpl)
			{
				// Embestida Samurai (Sword_Dash) solo cuando vas esprintando a máxima velocidad!
				_kfCooldown = 0.84f;
				_kfHitPendienteTimer = 0.22f;
				_kfHitDano = 68.0f * (_kfPowerUpTimer > 0.0f ? 1.35f : 1.0f);
				_kfHitAlcance = 3.35f;
				_kfHitEmpuje = 10.8f;
				_kfHitPesado = true;
				_kfHitCabeza = true;
				_kfHitConKatana = true;

				Vector3 fwdD = -GlobalTransform.Basis.Z;
				fwdD.Y = 0.0f;
				if (fwdD.LengthSquared() > 0.001f)
				{
					_kfImpulsoVel = fwdD.Normalized() * 11.6f;
					_kfImpulsoTimer = 0.28f;
				}
				_kfIframesTimer = 0.24f;
				_avatarRig?.ReproducirAccionKungFu("kf_katana_dash", 0.88f);
				RedMultijugador.Instancia?.NotificarAccionKungFu("kf_katana_dash", 0.88f);
				ReproducirSfxKatana("slash_heavy");
				return;
			}

			// En Modo Samurai, [H] cicla TODAS las patadas del juego: kat_kick + ma_atk_k_1 + ma_atk_k_2 + ma_atk_k_3 + kf_kick!
			(string anim, float dur, float spd, float delay, float dano, float alc, float emp, bool pes, float imp)[] patadasSamurai =
			{
				("kat_kick",   0.78f, 1.50f, 0.22f, 46.0f, 2.40f, 11.5f, true,  4.5f),
				("ma_atk_k_1", 0.70f, 1.28f, 0.26f, 36.0f, 2.40f,  7.4f, false, 4.2f),
				("ma_atk_k_2", 0.71f, 1.26f, 0.31f, 44.0f, 2.50f,  9.2f, true,  4.8f),
				("ma_atk_k_3", 1.01f, 1.45f, 0.43f, 58.0f, 2.70f, 12.4f, true,  6.2f),
				("kf_kick",    0.96f, 1.00f, 0.28f, 50.0f, 2.45f,  9.8f, true,  5.6f),
			};
			var pk = patadasSamurai[_kfKickComboPaso % patadasSamurai.Length];
			_kfKickComboPaso = (_kfKickComboPaso + 1) % patadasSamurai.Length;
			_kfCooldown = pk.dur * 0.76f;
			_kfKickComboVentana = 1.25f;
			ConsumirEnergiaAccion(11.0f, obligatoria: false);
			_kfHitPendienteTimer = pk.delay;
			_kfHitDano = pk.dano * (_kfPowerUpTimer > 0.0f ? 1.35f : 1.0f);
			_kfHitAlcance = pk.alc;
			_kfHitEmpuje = pk.emp;
			_kfHitPesado = pk.pes;
			_kfHitCabeza = true;
			_kfHitConKatana = false;

			Vector3 fwdK = -GlobalTransform.Basis.Z;
			fwdK.Y = 0.0f;
			if (fwdK.LengthSquared() > 0.001f)
			{
				_kfImpulsoVel = fwdK.Normalized() * pk.imp;
				_kfImpulsoTimer = 0.22f;
			}
			_avatarRig?.ReproducirAccionKungFu(pk.anim, pk.dur, speedScale: pk.spd);
			RedMultijugador.Instancia?.NotificarAccionKungFu(pk.anim, pk.dur);
			ReproducirSfxKungFu(esImpacto: false, pesado: pk.pes);
			return;
		}

		if (EnAgarreKungFu)
		{
			EjecutarRomperAgarre(esRemate: true);
			return;
		}

		// Cadena completa de 4 patadas: Atk_K_1 -> Atk_K_2 -> Atk_K_3 (giratoria pesada) -> kf_kick
		string animK;
		float durK;
		float spdK;
		float delayK;
		float danoK;
		float alcK;
		float empK;
		bool pesK;
		float impK;
		switch (_kfKickComboPaso)
		{
			case 0:
				animK = "ma_atk_k_1"; durK = 0.70f; spdK = 1.28f; delayK = 0.26f;
				danoK = 34.0f; alcK = 2.40f; empK = 7.2f; pesK = false; impK = 4.2f;
				_kfKickComboPaso = 1;
				break;
			case 1:
				animK = "ma_atk_k_2"; durK = 0.71f; spdK = 1.26f; delayK = 0.31f;
				danoK = 42.0f; alcK = 2.50f; empK = 9.0f; pesK = true; impK = 4.8f;
				_kfKickComboPaso = 2;
				break;
			case 2:
				animK = "ma_atk_k_3"; durK = 1.01f; spdK = 1.45f; delayK = 0.43f;
				danoK = 56.0f; alcK = 2.70f; empK = 12.2f; pesK = true; impK = 6.2f;
				_kfKickComboPaso = 3;
				break;
			default:
				animK = "kf_kick"; durK = 0.96f; spdK = 1.0f; delayK = 0.28f;
				danoK = 48.0f; alcK = 2.45f; empK = 9.5f; pesK = true; impK = 5.6f;
				_kfKickComboPaso = 0;
				break;
		}

		_kfCooldown = durK * 0.78f;
		_kfKickComboVentana = 1.15f;
		ConsumirEnergiaAccion(11.0f, obligatoria: false);
		_kfHitPendienteTimer = delayK;
		_kfHitDano = danoK;
		_kfHitAlcance = alcK;
		_kfHitEmpuje = empK;
		_kfHitPesado = pesK;
		_kfHitCabeza = true;
		_kfHitConKatana = false;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() > 0.001f)
		{
			_kfImpulsoVel = fwd.Normalized() * impK;
			_kfImpulsoTimer = 0.22f;
		}

		_avatarRig?.ReproducirAccionKungFu(animK, durK, spdK);
		RedMultijugador.Instancia?.NotificarAccionKungFu(animK, durK);
		ReproducirSfxKungFu(esImpacto: false, pesado: pesK);
	}

	public void EjecutarEsquiveKungFu()
	{
		if (!EnModoKungFu || EstaMuerto || _kfCooldown > 0.0f) return;
		_kfBloqueando = false;

		if (EnAgarreKungFu)
		{
			EjecutarRomperAgarre(esRemate: false);
			return;
		}

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;

		bool corriendo = Input.IsActionPressed("correr") || new Vector2(Velocity.X, Velocity.Z).Length() > 4.4f;
		bool retrocediendo = Input.IsActionPressed("mover_atras")
			|| (_esMovil && _tactil != null && _tactil.Activo && _tactil.Movimiento.Y > 0.35f)
			|| (new Vector3(Velocity.X, 0.0f, Velocity.Z).Dot(fwd) < -0.45f);

		// En Modo Fight sin armas: Quickstep direccional (Quickstep_F / Quickstep_B) al caminar/quieto y Dodge acrobático (Dodge_F / Dodge_B) al correr!
		if (!EnModoKatanaFight)
		{
			Vector3 dirEv = retrocediendo ? -fwd : fwd;
			if (!ConsumirEnergiaAccion(corriendo ? 18.0f : 12.0f, obligatoria: true)) return;
			if (corriendo)
			{
				string animD = retrocediendo ? "ma_dodge_b" : "ma_dodge_f";
				_kfCooldown = 0.78f;
				_kfImpulsoVel = dirEv * (retrocediendo ? 9.4f : 9.8f);
				_kfImpulsoTimer = 0.42f;
				_kfIframesTimer = 0.64f;
				if (!retrocediendo)
				{
					_kfHitPendienteTimer = 0.24f;
					_kfHitDano = 26.0f;
					_kfHitAlcance = 2.15f;
					_kfHitEmpuje = 7.8f;
					_kfHitPesado = true;
					_kfHitCabeza = false;
					_kfHitConKatana = false;
				}
				_avatarRig?.ReproducirAccionKungFu(animD, 0.92f, speedScale: 1.78f);
				RedMultijugador.Instancia?.NotificarAccionKungFu(animD, 0.92f);
			}
			else
			{
				string animQ = retrocediendo ? "ma_quickstep_b" : "ma_quickstep_f";
				_kfCooldown = 0.36f;
				_kfImpulsoVel = dirEv * 8.6f;
				_kfImpulsoTimer = 0.24f;
				_kfIframesTimer = 0.44f;
				_avatarRig?.ReproducirAccionKungFu(animQ, 0.36f, speedScale: 1.12f);
				RedMultijugador.Instancia?.NotificarAccionKungFu(animQ, 0.36f);
			}
			ReproducirSfxKungFu(esImpacto: false, pesado: corriendo);
			return;
		}

		Vector3 dir = new Vector3(Velocity.X, 0.0f, Velocity.Z);
		if (dir.LengthSquared() < 0.25f) dir = fwd;
		dir = dir.LengthSquared() > 0.001f ? dir.Normalized() : Vector3.Forward;

		_kfImpulsoVel = dir * (corriendo ? 10.6f : 8.2f);
		_kfImpulsoTimer = corriendo ? 0.40f : 0.32f;
		_kfIframesTimer = 0.48f;

		if (corriendo)
		{
			// Secuencia completa de barrida táctica: kf_slide_start -> kf_slide_exit (con daño de derribo)
			_kfCooldown = 0.62f;
			_kfHitPendienteTimer = 0.16f;
			_kfHitDano = 24.0f;
			_kfHitAlcance = 2.1f;
			_kfHitEmpuje = 7.2f;
			_kfHitPesado = true;
			_kfHitCabeza = false;
			_kfHitConKatana = false;
			_avatarRig?.ReproducirAccionKungFu("kf_slide_start", 0.38f, speedScale: 1.85f);
			_avatarRig?.EncadenarAccionKungFu("kf_slide_exit", 0.34f, speedScale: 1.45f, interrumpible: true);
			RedMultijugador.Instancia?.NotificarAccionKungFu("kf_slide_start", 0.38f);
		}
		else
		{
			_kfCooldown = 0.59f;
			_avatarRig?.ReproducirAccionKungFu("kf_roll", 0.72f);
			RedMultijugador.Instancia?.NotificarAccionKungFu("kf_roll", 0.72f);
		}
	}

	public void EjecutarAgarreKungFu()
	{
		if (!EnModoKungFu || EnModoKatanaFight || EstaMuerto) return;
		if (EnAgarreKungFu)
		{
			if (_kfGrabBreakPendingTimer <= 0.0f) EjecutarRomperAgarre(esRemate: true);
			return;
		}
		if (_kfCooldown > 0.0f) return;

		_kfBloqueando = false;
		if (!ConsumirEnergiaAccion(12.0f, obligatoria: true)) return;
		_kfComboPaso = 0;
		_kfKickComboPaso = 0;
		_kfCooldown = 0.60f;
		_kfGrabStartCheckTimer = 0.19f;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() > 0.001f)
		{
			_kfImpulsoVel = fwd.Normalized() * 3.4f;
			_kfImpulsoTimer = 0.14f;
		}

		_avatarRig?.ReproducirAccionKungFu("ma_grab_start", 0.58f, speedScale: 1.30f);
		RedMultijugador.Instancia?.NotificarAccionKungFu("ma_grab_start", 0.58f);
		ReproducirSfxKungFu(esImpacto: false, pesado: false);
	}

	private void IntentarCapturarObjetivoAgarre()
	{
		if (!EnModoKungFu || EnModoKatanaFight || EstaMuerto) return;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 centro = GlobalPosition + Vector3.Up * 1.05f + fwd * 1.05f;

		var q = new PhysicsShapeQueryParameters3D
		{
			Shape = new SphereShape3D { Radius = 1.25f },
			Transform = new Transform3D(Basis.Identity, centro),
			CollideWithBodies = true,
			CollideWithAreas = false,
			CollisionMask = uint.MaxValue,
			Exclude = new Godot.Collections.Array<Rid> { GetRid() }
		};

		var hits = space.IntersectShape(q, 16);
		Node3D mejor = null;
		float mejorDist = float.MaxValue;
		foreach (var d in hits)
		{
			if (!d.ContainsKey("collider")) continue;
			if (d["collider"].AsGodotObject() is not Node3D n3) continue;
			bool valido = (n3 is TonyMemeNpc t && !t.Noqueado)
				|| (n3 is EnemigoIA en && !en.Muerto)
				|| (n3 is ParkourRivalNpc)
				|| (n3 is JugadorRemoto jr && !jr.EstaMuerto)
				|| (n3 is CivilPanico cp && !cp.Muerto)
				|| (n3 is MinasGrillNpc mg && !mg.Muerto)
				|| (n3 is NpcHitoInteractivo nh && !nh.Muerto);
			if (!valido) continue;
			float dist = GlobalPosition.DistanceTo(n3.GlobalPosition);
			if (dist < mejorDist && dist <= 2.35f)
			{
				mejorDist = dist;
				mejor = n3;
			}
		}

		if (mejor == null)
		{
			_combate?.MostrarAlerta("AGARRE AL AIRE — ACÉRCATE AL RIVAL", 1.1f);
			return;
		}

		_kfGrabObjetivo = mejor;
		_kfGrabTimer = 2.65f;
		_kfGrabGolpes = 0;
		_kfCooldown = 0.22f;
		_kfImpulsoTimer = 0.0f;

		Vector3 posObj = GlobalPosition + fwd * 0.88f;
		posObj.Y = mejor.GlobalPosition.Y;
		float yawMirar = Mathf.Atan2(fwd.X, fwd.Z); // Mirando cara a cara hacia el jugador (-fwd)

		if (mejor is TonyMemeNpc tony) tony.IniciarAgarreRecibido(posObj, yawMirar, 2.75f);
		else if (mejor is ParkourRivalNpc rival) rival.IniciarAgarreRecibido(posObj, yawMirar, 2.75f);
		else if (mejor is EnemigoIA en) en.InmovilizarPorAgarre(2.75f, posObj, yawMirar);
		else if (mejor is JugadorRemoto jr) jr.EjecutarAccionKungFu("ma_grab_idle_b", 2.65f);
		else
		{
			mejor.GlobalPosition = posObj;
			mejor.Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		}

		_avatarRig?.ReproducirAccionKungFu("ma_grab_idle_a", 2.65f, speedScale: 1.0f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("ma_grab_idle_a", 2.65f);
		ReproducirSfxKungFu(esImpacto: true, pesado: false);
		_combate?.MostrarAlerta(_esMovil
			? "¡AGARRE! — Toca PUÑO (golpear) · PATADA/AGARRE (lanzar)"
			: "¡AGARRE ENGANCHADO! — [Clic Izq] Rodillazo (×2) · [.] o [H] Lanzar", 2.2f);
		_tactil?.QueueRedraw();
	}

	private void AnclarObjetivoAgarre()
	{
		if (_kfGrabObjetivo == null || !GodotObject.IsInstanceValid(_kfGrabObjetivo)) return;
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 posObj = GlobalPosition + fwd * 0.88f;
		posObj.Y = _kfGrabObjetivo.GlobalPosition.Y;
		float yawMirar = Mathf.Atan2(fwd.X, fwd.Z);

		if (_kfGrabObjetivo is TonyMemeNpc tony) tony.MantenerAgarreRecibido(posObj, yawMirar);
		else if (_kfGrabObjetivo is ParkourRivalNpc rival) rival.MantenerAgarreRecibido(posObj, yawMirar);
		else if (_kfGrabObjetivo is EnemigoIA en) en.InmovilizarPorAgarre(Mathf.Max(0.35f, _kfGrabTimer), posObj, yawMirar);
		else if (!(_kfGrabObjetivo is JugadorRemoto))
		{
			_kfGrabObjetivo.GlobalPosition = _kfGrabObjetivo.GlobalPosition.Lerp(posObj, 0.45f);
			_kfGrabObjetivo.Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		}
	}

	private void EjecutarGolpeEnAgarre()
	{
		if (!EnAgarreKungFu || _kfGrabBreakPendingTimer > 0.0f) return;
		if (_kfGrabGolpes >= 2)
		{
			EjecutarRomperAgarre(esRemate: true);
			return;
		}
		_kfGrabGolpes++;
		_kfGrabTimer = Mathf.Max(_kfGrabTimer, 1.35f);
		_kfCooldown = 0.48f;
		_kfGrabHitPendingTimer = 0.22f;

		_avatarRig?.ReproducirAccionKungFu("ma_grab_hit_a", 0.54f, speedScale: 1.22f, interrumpible: false);
		_avatarRig?.EncadenarAccionKungFu("ma_grab_idle_a", 2.0f, speedScale: 1.0f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("ma_grab_hit_a", 0.54f);
		if (_kfGrabObjetivo is JugadorRemoto jr) jr.EjecutarAccionKungFu("ma_grab_hit_b", 0.54f);
		ReproducirSfxKungFu(esImpacto: false, pesado: true);
	}

	private void AplicarImpactoGolpeEnAgarre()
	{
		if (_kfGrabObjetivo == null || !GodotObject.IsInstanceValid(_kfGrabObjetivo)) return;
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 pObj = _kfGrabObjetivo.GlobalPosition + Vector3.Up * 1.05f;
		bool elimino = false;

		if (_kfGrabObjetivo is TonyMemeNpc tony) elimino = tony.RecibirGolpeEnAgarre(28.0f);
		else if (_kfGrabObjetivo is ParkourRivalNpc rival) rival.RecibirGolpeEnAgarre();
		else if (_kfGrabObjetivo is EnemigoIA en) elimino = en.RecibirDano(34.0f, pObj, fwd * 1.8f, esExplosion: false);
		else if (_kfGrabObjetivo is CivilPanico cp) elimino = cp.RecibirDano(32.0f, pObj, fwd * 1.8f, esExplosion: false);
		else if (_kfGrabObjetivo is MinasGrillNpc mg) elimino = mg.RecibirDano(32.0f, pObj, fwd * 1.8f, esExplosion: false);
		else if (_kfGrabObjetivo is NpcHitoInteractivo nh) elimino = nh.RecibirDano(32.0f, pObj, fwd * 1.8f, esExplosion: false);
		else if (_kfGrabObjetivo is JugadorRemoto jr) RedMultijugador.Instancia?.NotificarDanoAPeer(jr.PeerId, 28.0f);

		MostrarConfirmacionImpacto(elimino);
		ReproducirSfxKungFu(esImpacto: true, pesado: true);
		AplicarSacudida(0.16f);
		_gestor?.CrearPuffVfx(pObj, -fwd * 1.2f + Vector3.Up * 0.4f, 0.14f, 0.42f, 0.22f, new Color(1.0f, 0.85f, 0.45f, 0.85f), true);

		if (elimino) CancelarAgarreKungFu();
	}

	private void EjecutarRomperAgarre(bool esRemate)
	{
		if (_kfGrabObjetivo == null || !GodotObject.IsInstanceValid(_kfGrabObjetivo))
		{
			CancelarAgarreKungFu();
			return;
		}
		_kfCooldown = 0.68f;
		_kfGrabHitPendingTimer = 0.0f;
		_kfGrabBreakEsRemate = esRemate;
		_kfGrabBreakPendingTimer = 0.20f;
		_kfGrabTimer = 0.24f;

		_avatarRig?.ReproducirAccionKungFu("ma_grab_break_a", 0.68f, speedScale: 1.22f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("ma_grab_break_a", 0.68f);
		ReproducirSfxKungFu(esImpacto: false, pesado: true);
	}

	private void AplicarLanzamientoRomperAgarre()
	{
		var obj = _kfGrabObjetivo;
		bool esRemate = _kfGrabBreakEsRemate;
		_kfGrabObjetivo = null;
		_kfGrabTimer = 0.0f;
		_kfGrabGolpes = 0;
		_kfGrabBreakEsRemate = false;
		_tactil?.QueueRedraw();

		if (obj == null || !GodotObject.IsInstanceValid(obj)) return;
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 pObj = obj.GlobalPosition + Vector3.Up * 1.05f;
		Vector3 imp = fwd * (esRemate ? 12.2f : 8.4f) + Vector3.Up * (esRemate ? 3.2f : 1.5f);
		float dano = esRemate ? 42.0f : 18.0f;

		if (obj is TonyMemeNpc tony) tony.RomperAgarreRecibido(dano, imp, derribo: esRemate);
		else if (obj is ParkourRivalNpc rival) rival.RomperAgarreRecibido(fwd, esRemate ? 11.2f : 7.8f, derribo: esRemate);
		else if (obj is EnemigoIA en)
		{
			en.LiberarDeAgarre();
			bool elim = en.RecibirDano(dano, pObj, imp, esExplosion: esRemate);
			MostrarConfirmacionImpacto(elim);
		}
		else if (obj is CivilPanico cp) { bool elim = cp.RecibirDano(dano, pObj, imp, esExplosion: esRemate); MostrarConfirmacionImpacto(elim); }
		else if (obj is MinasGrillNpc mg) { bool elim = mg.RecibirDano(dano, pObj, imp, esExplosion: esRemate); MostrarConfirmacionImpacto(elim); }
		else if (obj is NpcHitoInteractivo nh) { bool elim = nh.RecibirDano(dano, pObj, imp, esExplosion: esRemate); MostrarConfirmacionImpacto(elim); }
		else if (obj is JugadorRemoto jr)
		{
			RedMultijugador.Instancia?.NotificarDanoAPeer(jr.PeerId, dano);
			jr.EjecutarAccionKungFu(esRemate ? "ma_knock_a" : "ma_grab_break_b", esRemate ? 1.08f : 0.72f);
		}

		ReproducirSfxKungFu(esImpacto: true, pesado: true);
		AplicarSacudida(esRemate ? 0.22f : 0.12f);
		_gestor?.CrearPuffVfx(pObj, fwd * 2.2f + Vector3.Up * 0.5f, 0.18f, 0.58f, 0.26f, new Color(0.95f, 0.90f, 0.78f, 0.85f), false);
	}

	private void CancelarAgarreKungFu()
	{
		if (_kfGrabObjetivo != null && GodotObject.IsInstanceValid(_kfGrabObjetivo))
		{
			if (_kfGrabObjetivo is EnemigoIA en) en.LiberarDeAgarre();
			else if (_kfGrabObjetivo is TonyMemeNpc tony) tony.RomperAgarreRecibido(0.0f, Vector3.Zero, derribo: false);
			else if (_kfGrabObjetivo is ParkourRivalNpc rival) rival.RomperAgarreRecibido(Vector3.Zero, 0.0f, derribo: false);
		}
		_kfGrabObjetivo = null;
		_kfGrabTimer = 0.0f;
		_kfGrabGolpes = 0;
		_kfGrabStartCheckTimer = 0.0f;
		_kfGrabHitPendingTimer = 0.0f;
		_kfGrabBreakPendingTimer = 0.0f;
		_kfGrabBreakEsRemate = false;
	}

	private static bool ObjetivoAgarreEstaMuerto(Node3D n3)
	{
		if (n3 is TonyMemeNpc t) return t.Noqueado;
		if (n3 is EnemigoIA en) return en.Muerto;
		if (n3 is CivilPanico cp) return cp.Muerto;
		if (n3 is MinasGrillNpc mg) return mg.Muerto;
		if (n3 is NpcHitoInteractivo nh) return nh.Muerto;
		if (n3 is JugadorRemoto jr) return jr.EstaMuerto;
		return false;
	}

	public void EjecutarTauntKungFu()
	{
		if (!EnModoKungFu || EstaMuerto || _kfCooldown > 0.0f || EnAgarreKungFu) return;
		_kfBloqueando = false;

		// COMBO ESPECIAL SLOW-MO "TORMENTA DE CORTES" cuando la Barra Especial de Corte está al 100%!
		if (ComboCorteEspecialListo)
		{
			EnergiaCorte = 0.0f;
			ActualizarBarraCorteHud();
			if (!_kfKatanaActiva && !ModoMisionParkour && !ModoMisionFranco && !ArmasBloqueadasPorMision)
			{
				_kfKatanaActiva = true;
				_avatarRig?.EstablecerModoKatanaFight(true);
			}
			_kfCooldown = 0.85f;
			_kfPowerUpTimer = 8.0f;
			_kfIframesTimer = 1.6f;
			_slowMoCorteTimer = 2.0f;
			Engine.TimeScale = 0.28;

			_avatarRig?.ReproducirAccionKungFu("kat_casting_1", 1.25f, speedScale: 1.65f, interrumpible: false);
			_avatarRig?.ActivarEstelaKatana(2.1f);
			RedMultijugador.Instancia?.NotificarAccionKungFu("kat_casting_1", 1.25f);
			ReproducirSfxKatana("slash_heavy");
			AplicarSacudida(0.38f);

			Vector3 fwdSp = -GlobalTransform.Basis.Z;
			fwdSp.Y = 0.0f;
			fwdSp = fwdSp.LengthSquared() > 0.001f ? fwdSp.Normalized() : Vector3.Forward;
			int cortadosSp = _gestor?.EjecutarTormentaDeCortesAereos(GlobalPosition, fwdSp, 8.0f) ?? 0;
			int premioSp = 120 + cortadosSp * 35;
			Sector5SaveManager.GanarDolares(premioSp, guardar: true);
			if (cortadosSp > 0)
			{
				for (int c = 0; c < cortadosSp; c++) _mundo?.Tactico?.NotificarCorteAereoEnConcurso(true);
			}
			ActualizarPanelEconomiaHud();
			_tactil?.QueueRedraw();
			_combate?.MostrarAlerta($"⚡⚔ ¡TORMENTA DE CORTES (SLOW-MO)! {cortadosSp} piezas rebanadas · +${premioSp:N0}", 3.6f);
			return;
		}

		if (EnModoKatanaFight)
		{
			int modo = _kfSpecialCycle % 3;
			_kfSpecialCycle++;
			if (modo == 0)
			{
				// Power-Up Samurai: recarga estamina + boost +35% daño por 8 segundos + aura verde neón
				_kfCooldown = 1.10f;
				_kfPowerUpTimer = 8.0f;
				Estamina = Mathf.Min(EstaminaMax, Estamina + EstaminaMax * 0.45f);
				AgotadoEstamina = false;
				_avatarRig?.ReproducirAccionKungFu("kat_power_up", 1.35f, speedScale: 1.65f, interrumpible: true);
				_avatarRig?.ActivarEstelaKatana(0.95f);
				RedMultijugador.Instancia?.NotificarAccionKungFu("kat_power_up", 1.35f);
				ReproducirSfxKatana("draw");
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 1.1f, Vector3.Up * 1.8f, 0.38f, 1.45f, 0.55f, new Color(0.22f, 1.0f, 0.58f, 0.85f), true);
				_combate?.MostrarAlerta("⚡ POWER-UP SAMURAI — +35% DAÑO DE KATANA (8s) + ESTAMINA", 2.4f);
			}
			else
			{
				// Casting 1 / Casting 2: Onda cortante de plasma verde neón a 5.5m frente al jugador
				string animCast = modo == 1 ? "kat_casting_2" : "kat_casting_1";
				float durCast = modo == 1 ? 0.82f : 1.25f;
				float spdCast = modo == 1 ? 1.25f : 2.15f;
				_kfCooldown = durCast * 0.85f;
				_kfHitPendienteTimer = modo == 1 ? 0.32f : 0.45f;
				_kfHitDano = (modo == 1 ? 72.0f : 92.0f) * (_kfPowerUpTimer > 0.0f ? 1.35f : 1.0f);
				_kfHitAlcance = 5.40f;
				_kfHitEmpuje = 13.5f;
				_kfHitPesado = true;
				_kfHitCabeza = true;
				_kfHitConKatana = true;
				_avatarRig?.ReproducirAccionKungFu(animCast, durCast, speedScale: spdCast);
				RedMultijugador.Instancia?.NotificarAccionKungFu(animCast, durCast);
				ReproducirSfxKatana("slash_heavy");
				Vector3 fwdC = -GlobalTransform.Basis.Z;
				fwdC.Y = 0.0f;
				fwdC = fwdC.LengthSquared() > 0.001f ? fwdC.Normalized() : Vector3.Forward;
				_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 1.15f + fwdC * 1.6f, fwdC * 6.5f, 0.30f, 1.35f, 0.45f, new Color(0.24f, 1.0f, 0.58f, 0.92f), true);
				_combate?.MostrarAlerta(modo == 1 ? "⚡ ONDA CORTANTE SCI-FI (5.4m)" : "⚡ TORMENTA NEÓN SAMURAI (5.4m)", 2.0f);
			}
			return;
		}

		bool usarMa = !_kfTauntAlt;
		_kfTauntAlt = !_kfTauntAlt;
		string animTaunt = usarMa ? "ma_taunt" : "kf_taunt";
		float durTaunt = usarMa ? 1.42f : 2.10f;
		_kfCooldown = usarMa ? 1.15f : 1.45f;
		_avatarRig?.ReproducirAccionKungFu(animTaunt, durTaunt, speedScale: usarMa ? 1.06f : 1.0f, interrumpible: true);
		RedMultijugador.Instancia?.NotificarAccionKungFu(animTaunt, durTaunt);
		_combate?.MostrarAlerta(usarMa ? "¡A VER QUÉ TRAES! — ARTES MARCIALES" : "¡VEN PUES! — LA HORA DEL KUNG FU", 1.8f);
	}

	private void EjecutarHitboxKungFu(float dano, float alcance, float empuje, bool esPesado, bool esCabeza, bool conKatana = false)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;
		Vector3 centroHit = GlobalPosition + Vector3.Up * 1.15f + fwd * (alcance * 0.56f);

		var excl = new Godot.Collections.Array<Rid> { GetRid() };
		var q = new PhysicsShapeQueryParameters3D
		{
			Shape = new SphereShape3D { Radius = alcance * 0.60f },
			Transform = new Transform3D(Basis.Identity, centroHit),
			CollideWithBodies = true,
			CollideWithAreas = false,
			CollisionMask = uint.MaxValue,
			Exclude = excl
		};

		var hits = space.IntersectShape(q, 20);
		int golpeadosBlandos = 0;
		bool golpeoAlgo = false;
		bool chispasMetal = false;
		var yaProcesados = new HashSet<ulong>();

		// 1. Evaluar objetivos dinámicos, NPCs, vidrios, puertas, tanques de agua y corotos dentro del volumen de impacto
		Vector3 oriPecho = GlobalPosition + Vector3.Up * 1.12f;
		// Comprobar si hay un vidrio intacto JUSTO delante (si el vidrio está más cerca que cualquier NPC, solo rompe el vidrio)
		VidrioRompible vidrioFrente = null;
		float distVidrioFrente = float.MaxValue;
		{
			var rqFrente = PhysicsRayQueryParameters3D.Create(oriPecho, oriPecho + fwd * (alcance + 0.15f));
			rqFrente.CollisionMask = uint.MaxValue;
			rqFrente.Exclude = excl;
			var hitFrente = space.IntersectRay(rqFrente);
			if (hitFrente.Count > 0 && hitFrente["collider"].Obj is VidrioRompible vf && !vf.Roto)
			{
				vidrioFrente = vf;
				distVidrioFrente = oriPecho.DistanceTo(hitFrente["position"].AsVector3());
			}
		}

		// NOTA: jamás cancelar toda la hitbox por una pared detrás de un NPC — el chequeo de línea de vista
		// individual por objetivo (rqLos) ya garantiza que nunca se golpea a través de paredes/ventanas!
		if (vidrioFrente != null && distVidrioFrente < 1.35f)
		{
			vidrioFrente.RecibirDano(conKatana ? 80.0f : (esPesado ? 45.0f : 28.0f), centroHit, fwd, _gestor);
			if (!conKatana && !esPesado) RecibirDanoAutoImpactoFisico(2.0f, "¡ROMPISTE EL VIDRIO A PUÑO LIMPIO! (-2 HP)", leve: true);
			golpeadosBlandos++;
			golpeoAlgo = true;
		}
		else
		foreach (var dict in hits)
		{
			if (!dict.ContainsKey("collider")) continue;
			var colObj = dict["collider"].AsGodotObject();
			if (colObj is not Node nodo) continue;
			ulong idObj = nodo.GetInstanceId();
			if (!yaProcesados.Add(idObj)) continue;

			Vector3 pObj = nodo is Node3D n3
				? (nodo is CorotoReactivo ? n3.GlobalPosition : n3.GlobalPosition + Vector3.Up * 1.0f)
				: centroHit;
			Vector3 imp = (fwd * empuje) + Vector3.Up * (esPesado ? 3.2f : 1.1f);

			// Verificar línea de vista real desde el pecho hasta el objetivo para que un golpe nunca atraviese paredes ni ventanas cerradas
			if (nodo is CorotoReactivo || nodo is EnemigoIA || nodo is CivilPanico || nodo is MinasGrillNpc || nodo is NpcHitoInteractivo || nodo is TonyMemeNpc || nodo is ParkourRivalNpc)
			{
				var rqLos = PhysicsRayQueryParameters3D.Create(oriPecho, pObj);
				rqLos.CollisionMask = uint.MaxValue;
				rqLos.Exclude = excl;
				var hitLos = space.IntersectRay(rqLos);
				if (hitLos.Count > 0 && hitLos["collider"].Obj is Node colLos && colLos != nodo)
				{
					float dBloq = oriPecho.DistanceTo(hitLos["position"].AsVector3());
					float dObj = oriPecho.DistanceTo(pObj);
					if (dBloq + 0.12f < dObj && (colLos is VidrioRompible || colLos is PiezaEstructural || (colLos is StaticBody3D && !colLos.HasMeta("is_road_surface") && !colLos.HasMeta("es_malla_permeable_balas"))))
					{
						continue;
					}
				}
			}

			if (nodo is EnemigoIA enemigo)
			{
				bool elimino = enemigo.RecibirDano(dano, pObj, imp, esExplosion: esPesado);
				if (conKatana) _gestor?.CrearPuffVfx(pObj, -fwd * 1.8f + Vector3.Up * 0.5f, 0.11f, 0.38f, 0.22f, new Color(0.24f, 1.0f, 0.56f, 0.92f), true);
				MostrarConfirmacionImpacto(elimino);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is CivilPanico civil && !civil.Muerto)
			{
				bool elimino = civil.RecibirDano(dano, pObj, imp, esExplosion: esPesado);
				MostrarConfirmacionImpacto(elimino);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is MinasGrillNpc mgNpc && !mgNpc.Muerto)
			{
				bool elimino = mgNpc.RecibirDano(dano, pObj, imp, esExplosion: esPesado);
				MostrarConfirmacionImpacto(elimino);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is NpcHitoInteractivo npcHito && !npcHito.Muerto)
			{
				bool elimino = npcHito.RecibirDano(dano, pObj, imp, esExplosion: esPesado);
				if (conKatana) _gestor?.CrearPuffVfx(pObj, -fwd * 1.8f + Vector3.Up * 0.5f, 0.12f, 0.42f, 0.22f, new Color(0.24f, 1.0f, 0.56f, 0.92f), true);
				MostrarConfirmacionImpacto(elimino);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is TonyMemeNpc tony)
			{
				tony.RecibirGolpeKungFu(dano, imp, esPesado, esCabeza);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is ParkourRivalNpc rivalParkour)
			{
				rivalParkour.RecibirGolpeKungFu(fwd, empuje * (esPesado ? 1.65f : 1.15f), esPesado, esCabeza);
				_gestor?.CrearPuffVfx(pObj, -fwd * 1.4f + Vector3.Up * 0.4f, 0.14f, 0.45f, 0.24f, new Color(0.95f, 0.92f, 0.85f, 0.78f), false);
				MostrarConfirmacionImpacto(false);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is JugadorRemoto remoto && !remoto.EstaMuerto)
			{
				RedMultijugador.Instancia?.NotificarDanoAPeer(remoto.PeerId, dano);
				string animRem = esPesado ? "ma_knock_a" : (esCabeza ? "ma_hit_a" : "kf_hit_chest");
				remoto.EjecutarAccionKungFu(animRem, esPesado ? 1.08f : 0.38f);
				MostrarConfirmacionImpacto(false);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is VidrioRompible vidrio && !vidrio.Roto)
			{
				vidrio.RecibirDano(conKatana ? 80.0f : (esPesado ? 45.0f : 28.0f), centroHit, fwd, _gestor);
				if (!conKatana && !esPesado) RecibirDanoAutoImpactoFisico(2.0f, "¡ROMPISTE EL VIDRIO A PUÑO LIMPIO! (-2 HP)", leve: true);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is CorotoReactivo coroto && !coroto.Destruido)
			{
				float masa = Mathf.Max(1.2f, coroto.Mass);
				float factorImp = esPesado ? 3.4f : 2.1f;
				coroto.DespertarYEmpujar(imp * factorImp, centroHit, _gestor);
				bool rompio = coroto.RecibirImpacto(dano * (conKatana ? 1.55f : (esPesado ? 1.25f : 0.85f)), pObj, fwd, _gestor, esExplosion: false, esGolpeMano: !conKatana, esKatana: conKatana);
				MostrarConfirmacionImpacto(rompio);
				if (!conKatana && (masa >= 42.0f && coroto.Tipo == TipoCoroto.Electrodomestico || coroto.Tipo == TipoCoroto.BombonaGas || coroto.Tipo == TipoCoroto.Cocina) && !esPesado)
				{
					RecibirDanoAutoImpactoFisico(3.0f, "¡GOLPEASTE ACERO PESADO! (-3 HP)", leve: true);
				}
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else if (nodo is RigidBody3D rbEscombro && rbEscombro.HasMeta("es_escombro_interactivo") && _gestor != null)
			{
				if (_gestor.ProcesarImpactoEnEscombro(rbEscombro, pObj, fwd, esCorte: conKatana, esPesado: esPesado, esDisparo: false, out bool fueAereo, out bool partido))
				{
					MostrarConfirmacionImpacto(partido || fueAereo);
					golpeadosBlandos++;
					golpeoAlgo = true;
				}
			}
			else if (nodo.HasMeta("tanque_agua_dinamico_id") && _gestor != null)
			{
				int tid = (int)nodo.GetMeta("tanque_agua_dinamico_id");
				bool rompio = _gestor.DanarTanqueAguaDinamico(tid, conKatana ? 72.0f : (esPesado ? 52.0f : 30.0f), centroHit, fwd);
				if (nodo is RigidBody3D rbTq) rbTq.ApplyCentralImpulse(imp * 3.8f);
				MostrarConfirmacionImpacto(rompio);
				golpeadosBlandos++;
				golpeoAlgo = true;
			}
			else
			{
				var puerta = PuertaInteractiva.ResolverDesdeCollider(nodo);
				if (puerta != null)
				{
					bool arranco = puerta.RecibirDano(conKatana ? 65.0f : (esPesado ? 42.0f : 22.0f), centroHit, fwd * (esPesado ? 7.0f : 3.5f), _gestor);
					_gestor?.CrearPuffVfx(centroHit, -fwd * 1.2f + Vector3.Up * 0.4f, 0.16f, 0.55f, 0.28f, new Color(0.82f, 0.68f, 0.48f, 0.82f), false);
					MostrarConfirmacionImpacto(arranco);
					golpeadosBlandos++;
					golpeoAlgo = true;
				}
			}
		}

		// 2. Raycast frontal preciso (pecho y cintura) para tanques de agua estáticos de azotea, vehículos, blindados y paredes duras
		float[] alturasRay = { 1.12f, 0.72f };
		bool procesoDuro = false;
		foreach (float hRay in alturasRay)
		{
			if (procesoDuro) break;
			Vector3 ori = GlobalPosition + Vector3.Up * hRay;
			Vector3 fin = ori + fwd * (alcance + 0.15f);
			var rq = PhysicsRayQueryParameters3D.Create(ori, fin);
			rq.CollisionMask = uint.MaxValue;
			rq.Exclude = excl;
			var rhit = space.IntersectRay(rq);
			if (rhit.Count == 0 || rhit["collider"].Obj is not Node col) continue;

			Vector3 hitPos = rhit["position"].AsVector3();
			Vector3 hitNorm = rhit["normal"].AsVector3();
			Vector3 imp = (fwd * empuje) + Vector3.Up * (esPesado ? 2.4f : 0.9f);

			if (col.HasMeta("is_road_surface") || hitNorm.Y > 0.75f) continue;

			if (col.HasMeta("is_tanques_techo_ambient") && _mundo?.Ambientacion != null)
			{
				bool rompio = _mundo.Ambientacion.DanarTanqueTechoEnPunto(hitPos, conKatana ? 78.0f : (esPesado ? 58.0f : 34.0f), fwd, _gestor);
				MostrarConfirmacionImpacto(rompio);
				golpeadosBlandos++;
				golpeoAlgo = true;
				procesoDuro = true;
				break;
			}
			if (col.HasMeta("is_arboles_ambient") && _mundo?.Ambientacion != null)
			{
				// Talar/cortar troncos de madera con la Katana (o astillarlos a golpes fuertes!)
				float dmgArbol = conKatana ? (esPesado ? 95.0f : 64.0f) : (esPesado ? 28.0f : 12.0f);
				bool cayo = _mundo.Ambientacion.DanarArbolEnPunto(hitPos, dmgArbol, _gestor);
				_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.06f, hitNorm * 2.0f + Vector3.Up * 0.8f, 0.14f, 0.56f, 0.30f, new Color(0.68f, 0.48f, 0.24f, 0.88f), false);
				MostrarConfirmacionImpacto(cayo);
				golpeadosBlandos++;
				golpeoAlgo = true;
				procesoDuro = true;
				break;
			}
			if (col.HasMeta("is_mobiliario_parque") && _mundo?.ParqueSantos != null)
			{
				bool cayoM = _mundo.ParqueSantos.DanarMobiliarioPorCollider(col, conKatana ? 75.0f : (esPesado ? 45.0f : 24.0f), imp, _gestor);
				_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.06f, hitNorm * 1.8f + Vector3.Up * 0.6f, 0.14f, 0.52f, 0.28f, new Color(0.72f, 0.52f, 0.28f, 0.85f), false);
				MostrarConfirmacionImpacto(cayoM);
				golpeadosBlandos++;
				golpeoAlgo = true;
				procesoDuro = true;
				break;
			}
			if (col is VidrioRompible vidRay && !vidRay.Roto)
			{
				vidRay.RecibirDano(conKatana ? 80.0f : (esPesado ? 45.0f : 28.0f), hitPos, fwd, _gestor);
				if (!conKatana && !esPesado) RecibirDanoAutoImpactoFisico(2.0f, "¡ROMPISTE EL VIDRIO A PUÑO LIMPIO! (-2 HP)", leve: true);
				golpeadosBlandos++;
				golpeoAlgo = true;
				procesoDuro = true;
				break;
			}
			if (golpeadosBlandos > 0) continue;

			if (col is TanqueT72)
			{
				_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.05f, hitNorm * 2.6f, 0.14f, 0.48f, 0.24f, conKatana ? new Color(0.35f, 1.0f, 0.65f, 0.95f) : new Color(1.0f, 0.84f, 0.32f, 0.92f), true);
				if (!conKatana)
				{
					float autoDmg = esPesado ? 14.0f : 9.0f;
					RecibirDanoAutoImpactoFisico(autoDmg, $"¡GOLPEASTE BLINDAJE DE ACERO T-72! (-{(int)autoDmg} HP)", leve: false);
				}
				chispasMetal = true;
				golpeoAlgo = true;
				procesoDuro = true;
			}
			else if (col is VehiculoUrbano veh)
			{
				veh.ApplyImpulse(imp * (esPesado ? 36.0f : 18.0f), hitPos - veh.GlobalPosition);
				veh.RecibirDano(conKatana ? (esPesado ? 34.0f : 22.0f) : (esPesado ? 16.0f : 8.0f), hitPos, imp, VehiculoUrbano.TipoDanoVehiculo.Choque, _gestor);
				_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.05f, hitNorm * 2.2f, 0.14f, 0.48f, 0.25f, conKatana ? new Color(0.35f, 1.0f, 0.65f, 0.95f) : new Color(1.0f, 0.78f, 0.35f, 0.85f), true);
				if (!conKatana)
				{
					float autoDmg = esPesado ? 7.0f : 4.0f;
					RecibirDanoAutoImpactoFisico(autoDmg, $"¡GOLPEASTE CARROCERÍA METÁLICA! (-{(int)autoDmg} HP)", leve: true);
				}
				chispasMetal = true;
				golpeoAlgo = true;
				procesoDuro = true;
			}
			else if (col is MotoUrbana moto)
			{
				moto.RecibirDano(conKatana ? (esPesado ? 40.0f : 26.0f) : (esPesado ? 24.0f : 12.0f), hitPos, imp * 1.6f, MotoUrbana.TipoDanoMoto.Choque, desdeRed: false);
				if (!conKatana)
				{
					float autoDmg = esPesado ? 3.0f : 2.0f;
					RecibirDanoAutoImpactoFisico(autoDmg, $"¡GOLPEASTE METAL DE MOTO! (-{(int)autoDmg} HP)", leve: true);
				}
				chispasMetal = true;
				golpeoAlgo = true;
				procesoDuro = true;
			}
			else if (col is PiezaEstructural || col is StaticBody3D)
			{
				if (conKatana)
				{
					_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.06f, hitNorm * 2.2f + Vector3.Up * 0.5f, 0.12f, 0.42f, 0.24f, new Color(0.35f, 1.0f, 0.65f, 0.92f), true);
					chispasMetal = true;
				}
				else
				{
					_gestor?.CrearPuffVfx(hitPos + hitNorm * 0.06f, hitNorm * 1.6f + Vector3.Up * 0.4f, 0.16f, 0.55f, 0.30f, new Color(0.76f, 0.70f, 0.62f, 0.78f), false);
					float autoDmg = esPesado ? 9.0f : 5.0f;
					RecibirDanoAutoImpactoFisico(autoDmg, col is PiezaEstructural ? $"¡GOLPEASTE CONCRETO PURO! (-{(int)autoDmg} HP)" : $"¡GOLPEASTE UNA SUPERFICIE MUY DURA! (-{(int)autoDmg} HP)", leve: false);
				}
				golpeoAlgo = true;
				procesoDuro = true;
			}
		}

		if (golpeoAlgo)
		{
			AplicarSacudida(esPesado ? 0.22f : 0.11f);
			if (golpeadosBlandos > 0)
			{
				SumarEnergiaCorte(conKatana ? 8.0f : 5.0f);
				_kfHitsSeguidosEnergia++;
				_kfHitsEnergiaTimer = 2.6f;
				if (_kfHitsSeguidosEnergia >= 3)
				{
					_kfHitsSeguidosEnergia = 0;
					Estamina = Mathf.Min(EstaminaMax, Estamina + 14.0f);
					if (AgotadoEstamina && Estamina >= 15.0f) AgotadoEstamina = false;
					Sector5SaveManager.GanarDolares(15, guardar: false);
					ActualizarBarraSaludSuperior();
					ActualizarPanelEconomiaHud();
					_combate?.MostrarAlerta("🔥 COMBO LIMPIO ×3 · +$15 · +14 ⚡", 1.5f);
				}
			}
			if (esPesado && golpeadosBlandos > 0) _kfHitstopTimer = 0.045f;
			if (conKatana)
			{
				ReproducirSfxKatana(chispasMetal && golpeadosBlandos == 0 ? "clang" : "hit");
			}
			else
			{
				ReproducirSfxKungFu(esImpacto: true, pesado: esPesado);
			}
		}
	}

	private void RecibirDanoAutoImpactoFisico(float dano, string mensaje, bool leve)
	{
		if (EstaMuerto || ModoSandbox) return;
		Salud = Mathf.Max(1.0f, Salud - dano); // Un golpe contra la pared te lastima fuerte sin matarte instantáneamente si estás a 1 HP
		ActualizarBarraSaludSuperior();
		_tiempoSinDano = 0.0f;
		_flashDano = Mathf.Clamp(_flashDano + (leve ? 0.22f : 0.45f), 0.0f, 0.75f);
		AplicarSacudida(leve ? 0.12f : 0.24f);
		_gestor?.Audio?.ReproducirDanoJugador();
		// NO reproducir kf_hit_chest al golpear paredes: interrumpía el puño y parecía un cabezazo!
		_combate?.MostrarAlerta(mensaje, 2.0f);
	}

	private void ReproducirSfxKungFu(bool esImpacto, bool pesado)
	{
		if (_kfSfxPlayer == null || !IsInstanceValid(_kfSfxPlayer))
		{
			_kfSfxPlayer = new AudioStreamPlayer { Name = "SfxKungFu", VolumeDb = -3.0f };
			AddChild(_kfSfxPlayer);
		}
		int sr = 22050;
		float dur = esImpacto ? (pesado ? 0.22f : 0.14f) : 0.12f;
		int n = (int)(sr * dur);
		byte[] pcm = new byte[n * 2];
		var rng = new Random((int)(Time.GetTicksMsec() & 0x7FFFFFFF));
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)sr;
			float env = Mathf.Exp(-t * (esImpacto ? (pesado ? 14.0f : 24.0f) : 18.0f));
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float tone = esImpacto
				? Mathf.Sin(Mathf.Tau * (pesado ? 92.0f : 145.0f) * t * Mathf.Exp(-t * 6.0f)) * 0.72f + noise * 0.45f
				: noise * 0.32f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(t / dur, 0.0f, 1.0f));
			short s = (short)Mathf.Clamp((int)(tone * env * 28000.0f), -32767, 32767);
			pcm[i * 2] = (byte)(s & 0xFF);
			pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
		}
		var wav = new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = sr,
			Stereo = false,
			Data = pcm
		};
		_kfSfxPlayer.Stream = wav;
		_kfSfxPlayer.Play();
	}

	private void ReproducirSfxKatana(string tipo)
	{
		if (_kfSfxPlayer == null || !IsInstanceValid(_kfSfxPlayer))
		{
			_kfSfxPlayer = new AudioStreamPlayer { Name = "SfxKungFu", VolumeDb = -2.5f };
			AddChild(_kfSfxPlayer);
		}
		int sr = 22050;
		float dur = tipo switch
		{
			"draw" => 0.44f,
			"sheath" => 0.36f,
			"slash_heavy" => 0.28f,
			"clang" => 0.34f,
			"hit" => 0.20f,
			_ => 0.19f
		};
		int n = (int)(sr * dur);
		byte[] pcm = new byte[n * 2];
		var rng = new Random((int)(Time.GetTicksMsec() & 0x7FFFFFFF));
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)sr;
			float u = t / MathF.Max(0.001f, dur);
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float sVal = 0.0f;
			if (tipo == "draw")
			{
				// Shing metálico ascendente (deslizamiento de acero saliendo de la vaina)
				float f1 = Mathf.Lerp(1450.0f, 3650.0f, u);
				float f2 = Mathf.Lerp(2800.0f, 5400.0f, u);
				float env = Mathf.Sin(Mathf.Pi * Mathf.Clamp(u, 0.0f, 1.0f)) * Mathf.Exp(-t * 3.2f);
				sVal = (Mathf.Sin(Mathf.Tau * f1 * t) * 0.45f + Mathf.Sin(Mathf.Tau * f2 * t) * 0.28f + noise * 0.24f) * env;
			}
			else if (tipo == "sheath")
			{
				// Deslizamiento descendente + clic seco de bloqueo de tsuba al final
				float f1 = Mathf.Lerp(2800.0f, 1100.0f, u);
				float env = Mathf.Exp(-t * 5.5f) * 0.48f;
				float clic = (u > 0.72f) ? Mathf.Exp(-(u - 0.72f) * 48.0f) * (Mathf.Sin(Mathf.Tau * 680.0f * t) * 0.65f + noise * 0.45f) : 0.0f;
				sVal = (Mathf.Sin(Mathf.Tau * f1 * t) * 0.35f + noise * 0.22f) * env + clic;
			}
			else if (tipo == "clang")
			{
				// Choque metálico agudo resonante (parry o blindaje)
				float env = Mathf.Exp(-t * 9.5f);
				sVal = (Mathf.Sin(Mathf.Tau * 2380.0f * t) * 0.44f + Mathf.Sin(Mathf.Tau * 3710.0f * t) * 0.34f + Mathf.Sin(Mathf.Tau * 5120.0f * t) * 0.20f + noise * 0.25f * Mathf.Exp(-t * 32.0f)) * env;
			}
			else if (tipo == "hit")
			{
				// Corte seco de hoja + brillo metálico
				float env = Mathf.Exp(-t * 15.0f);
				sVal = (Mathf.Sin(Mathf.Tau * 1920.0f * t) * 0.34f + Mathf.Sin(Mathf.Tau * 220.0f * t * Mathf.Exp(-t * 8.0f)) * 0.42f + noise * 0.48f) * env;
			}
			else
			{
				// Silbido afilado de katana cortando el aire
				bool heavy = (tipo == "slash_heavy");
				float fSw = Mathf.Lerp(heavy ? 1850.0f : 2300.0f, heavy ? 620.0f : 980.0f, u);
				float env = Mathf.Sin(Mathf.Pi * Mathf.Clamp(u, 0.0f, 1.0f)) * Mathf.Exp(-t * (heavy ? 5.2f : 7.8f));
				sVal = (Mathf.Sin(Mathf.Tau * fSw * t) * 0.34f + noise * (heavy ? 0.56f : 0.42f)) * env;
			}
			short s = (short)Mathf.Clamp((int)(sVal * 27000.0f), -32767, 32767);
			pcm[i * 2] = (byte)(s & 0xFF);
			pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
		}
		var wav = new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = sr,
			Stereo = false,
			Data = pcm
		};
		_kfSfxPlayer.Stream = wav;
		_kfSfxPlayer.Play();
	}

	/// <summary>
	/// Detecta muros bajos, cajas, barandas, aceras altas o capós de 0.48m a 1.48m frente al jugador
	/// y dispara la animación retargeteada ClimbUp_1m (loco_climb_1m.res) con ascenso suave sin trabarse.
	/// </summary>
	private bool IntentarIniciarClimb1m()
	{
		if (_climbActivo || _climbCooldown > 0.0f || EstaMuerto || EnVehiculo || _modoDron || EnAsiento || EnProne || _grappleActivo)
			return false;
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return false;

		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.001f) return false;
		fwd = fwd.Normalized();

		var excl = new Godot.Collections.Array<Rid> { GetRid() };

		// 1. Detectar cara frontal del obstáculo a altura de rodilla/cintura (0.62m) o pecho (0.98m)
		Godot.Collections.Dictionary hitWall = null;
		float[] alturasPared = { 0.62f, 0.98f };
		foreach (float h in alturasPared)
		{
			Vector3 pOri = GlobalPosition + Vector3.Up * h;
			var rq = PhysicsRayQueryParameters3D.Create(pOri, pOri + fwd * 0.82f);
			rq.CollisionMask = uint.MaxValue;
			rq.Exclude = excl;
			var r = space.IntersectRay(rq);
			if (r.Count == 0) continue;
			if (r["collider"].Obj is not Node col) continue;
			// Nunca trepar personas vivas, vidrios intactos ni autos circulando rápido
			if (col is EnemigoIA || col is CivilPanico || col is MinasGrillNpc || col is TonyMemeNpc || col is JugadorRemoto || col is ParkourRivalNpc || col is ColisionArNpc || col is VidrioRompible)
				continue;
			if (col is VehiculoUrbano vu && vu.LinearVelocity.LengthSquared() > 2.25f) continue;
			if (col is MotoUrbana mu && mu.Velocity.LengthSquared() > 2.25f) continue;
			Vector3 wNorm = r["normal"].AsVector3();
			if (wNorm.Y >= 0.48f) continue; // Es una rampa caminable, no un escalón/muro vertical
			hitWall = r;
			break;
		}
		if (hitWall == null) return false;

		// 2. Comprobar que arriba del borde (~1.62m) está despejado hacia adelante
		Vector3 pLibreOri = GlobalPosition + Vector3.Up * 1.62f;
		var rqLibre = PhysicsRayQueryParameters3D.Create(pLibreOri, pLibreOri + fwd * 0.96f);
		rqLibre.CollisionMask = uint.MaxValue;
		rqLibre.Exclude = excl;
		if (space.IntersectRay(rqLibre).Count > 0) return false;

		// 3. Medir la superficie superior pisable justo detrás del borde
		Vector3 wallPos = hitWall["position"].AsVector3();
		Vector3 pTopStart = new Vector3(wallPos.X, GlobalPosition.Y + 1.68f, wallPos.Z) + fwd * 0.36f;
		Vector3 pTopEnd = new Vector3(pTopStart.X, GlobalPosition.Y + 0.36f, pTopStart.Z);
		var rqTop = PhysicsRayQueryParameters3D.Create(pTopStart, pTopEnd);
		rqTop.CollisionMask = uint.MaxValue;
		rqTop.Exclude = excl;
		var hitTop = space.IntersectRay(rqTop);
		if (hitTop.Count == 0) return false;

		Vector3 topPos = hitTop["position"].AsVector3();
		Vector3 topNorm = hitTop["normal"].AsVector3();
		float dy = topPos.Y - GlobalPosition.Y;
		if (topNorm.Y < 0.68f || dy < 0.48f || dy > 1.48f) return false;

		// 4. Verificar espacio vertical libre encima del punto de llegada (evita atascarse bajo techos bajos)
		var rqHead = PhysicsRayQueryParameters3D.Create(topPos + Vector3.Up * 0.18f, topPos + Vector3.Up * 1.72f);
		rqHead.CollisionMask = uint.MaxValue;
		rqHead.Exclude = excl;
		if (space.IntersectRay(rqHead).Count > 0) return false;

		// ¡Trepado válido! Iniciar ClimbUp_1m sincronizado con animación retargeteada
		_climbActivo = true;
		_climbTimer = 0.0f;
		_climbDur = Mathf.Clamp(0.54f + (dy - 0.50f) * 0.14f, 0.52f, 0.68f);
		_climbInicio = GlobalPosition;
		_climbFin = topPos + Vector3.Up * 0.04f;
		_jumpBufferTimer = 0.0f;
		_jumpDebounceTimer = 0.35f;
		_estaSaltando = false;
		_airTime = 0.0f;
		_velCaidaMaxPie = 0.0f;
		Velocity = Vector3.Zero;

		_avatarRig?.IniciarClimbUp1m(_climbDur);
		RedMultijugador.Instancia?.NotificarAccionKungFu("climb_1m", _climbDur);
		_gestor?.Audio?.ReproducirClimbParkour();
		AlEjecutarAcrobaciaParkour?.Invoke("TREPADO", 75);
		return true;
	}

	private void EjecutarParkourFrontFlipRun(ref Vector3 vel, bool enSuelo)
	{
		Vector3 fwdF = -GlobalTransform.Basis.Z;
		fwdF.Y = 0.0f;
		fwdF = fwdF.LengthSquared() > 0.001f ? fwdF.Normalized() : Vector3.Forward;
		float velHorizMag = new Vector2(vel.X, vel.Z).Length();
		if (enSuelo)
		{
			vel.Y = VelocidadSalto * 1.14f;
			_estaSaltando = true;
			_saltoGraciaDespegue = 0.16f;
			_airTime = 0.0f;
		}
		_pkImpulsoVel = fwdF * Mathf.Max(velHorizMag + 1.6f, 7.8f);
		_pkImpulsoTimer = 0.48f;
		_pkCooldown = 0.95f;
		ConsumirEnergiaAccion(10.0f, obligatoria: false);
		_avatarRig?.ReproducirAccionParkour("pk_front_flip_run", 0.96f, speedScale: 1.25f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("pk_front_flip_run", 0.96f);
		_gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: true);
		AlEjecutarAcrobaciaParkour?.Invoke("FRONT FLIP", 150);
	}

	private void EjecutarParkourBackflip(ref Vector3 vel, bool enSuelo)
	{
		Vector3 backF = GlobalTransform.Basis.Z;
		backF.Y = 0.0f;
		backF = backF.LengthSquared() > 0.001f ? backF.Normalized() : Vector3.Back;
		if (enSuelo)
		{
			vel.Y = VelocidadSalto * 1.12f;
			_estaSaltando = true;
			_saltoGraciaDespegue = 0.16f;
			_airTime = 0.0f;
		}
		_pkImpulsoVel = backF * 5.2f;
		_pkImpulsoTimer = 0.45f;
		_pkCooldown = 1.10f;
		ConsumirEnergiaAccion(10.0f, obligatoria: false);
		_avatarRig?.ReproducirAccionParkour("pk_backflip", 1.15f, speedScale: 1.62f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("pk_backflip", 1.15f);
		_gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: true);
		AlEjecutarAcrobaciaParkour?.Invoke("BACKFLIP", 160);
	}

	private void EjecutarParkourRoll(ref Vector3 vel, bool esAmortiguado, string forzarClip = "")
	{
		Vector3 fwd = new Vector3(vel.X, 0.0f, vel.Z);
		if (fwd.LengthSquared() < 0.25f)
		{
			fwd = -GlobalTransform.Basis.Z;
			fwd.Y = 0.0f;
		}
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;

		string clip;
		if (!string.IsNullOrEmpty(forzarClip))
		{
			clip = forzarClip;
		}
		else
		{
			_pkRollAlternar = !_pkRollAlternar;
			clip = _pkRollAlternar ? "pk_roll_acro" : "pk_dive_roll";
		}
		bool esAcro = clip == "pk_roll_acro";
		float dur = esAcro ? 1.16f : 1.42f;
		float spd = esAcro ? 1.48f : 2.02f;

		_pkImpulsoVel = fwd * (esAmortiguado ? 7.4f : 7.8f);
		_pkImpulsoTimer = 0.54f;
		_pkRollSlideTimer = 0.72f;
		_pkCooldown = dur * 0.72f;
		vel.X = _pkImpulsoVel.X;
		vel.Z = _pkImpulsoVel.Z;

		_avatarRig?.ReproducirAccionParkour(clip, dur, speedScale: spd, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu(clip, dur);
		_gestor?.Audio?.ReproducirRollParkour();
		_gestor?.CrearPuffVfx(GlobalPosition + Vector3.Up * 0.12f, Vector3.Up * 0.8f - fwd * 0.8f, 0.22f, 0.72f, 0.36f, new Color(0.76f, 0.74f, 0.68f, 0.62f), false);
		AlEjecutarAcrobaciaParkour?.Invoke(esAmortiguado ? "ROLL AMORTIGUADO" : (esAcro ? "ROLL ACROBÁTICO" : "DIVE ROLL"), esAmortiguado ? 180 : 120);
	}

	private void EjecutarParkourFrontFlipParado(ref Vector3 vel)
	{
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		fwd = fwd.LengthSquared() > 0.001f ? fwd.Normalized() : Vector3.Forward;

		vel.Y = VelocidadSalto * 1.12f;
		_estaSaltando = true;
		_saltoGraciaDespegue = 0.16f;
		_airTime = 0.0f;
		_pkImpulsoVel = fwd * 4.4f;
		_pkImpulsoTimer = 0.44f;
		_pkCooldown = 1.05f;

		_avatarRig?.ReproducirAccionParkour("pk_front_flip_stand", 1.02f, speedScale: 1.20f, interrumpible: false);
		RedMultijugador.Instancia?.NotificarAccionKungFu("pk_front_flip_stand", 1.02f);
		_gestor?.Audio?.ReproducirSaltoParkour(esAcrobatico: true);
		AlEjecutarAcrobaciaParkour?.Invoke("FRONT FLIP PARADO", 140);
	}

	private void ProcesarEmpujeFisicoParkour(ref Vector3 vel, float dt)
	{
		Vector3 fwd = -GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.001f) return;
		fwd = fwd.Normalized();

		// 1. Empujón directo a rivales NPC de Parkour PC (silencioso en el aire; golpe seco solo al hacer contacto!)
		if (_mundo?.DirectorParkour != null && _mundo.DirectorParkour.IntentarEmpujarRival(GlobalPosition, fwd))
		{
			_gestor?.Audio?.ReproducirGolpeEmpujeParkour();
			return;
		}

		// 2. Raycast frontal: solo reproduce golpe seco si las palmas tocan a otra persona, RigidBody3D o superficie <= 0.95m
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;
		Vector3 ori = GlobalPosition + Vector3.Up * 0.90f;
		var rq = PhysicsRayQueryParameters3D.Create(ori, ori + fwd * 1.25f);
		rq.CollisionMask = uint.MaxValue;
		rq.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(rq);
		if (hit.Count == 0) return;

		float dist = ori.DistanceTo(hit["position"].AsVector3());
		Node colNode = hit["collider"].Obj as Node;
		if (colNode is RigidBody3D rb && !rb.Freeze)
		{
			float masa = Mathf.Clamp(rb.Mass, 1.0f, 180.0f);
			rb.ApplyCentralImpulse(fwd * Mathf.Clamp(masa * 3.8f, 14.0f, 220.0f) * dt * 8.0f);
			if (dist <= 1.15f) _gestor?.Audio?.ReproducirGolpeEmpujeParkour();
		}
		else if (colNode is ParkourRivalNpc rp)
		{
			if (rp.AplicarEmpujon(fwd, 6.4f))
			{
				_gestor?.Audio?.ReproducirGolpeEmpujeParkour();
			}
		}
		else if (colNode is EnemigoIA || colNode is CivilPanico || colNode is MinasGrillNpc || colNode is TonyMemeNpc)
		{
			_gestor?.Audio?.ReproducirGolpeEmpujeParkour();
			if (colNode is EnemigoIA en) en.RecibirDano(8.0f, en.GlobalPosition + Vector3.Up * 1.0f, fwd * 7.5f, esExplosion: false, deJugador: true);
		}
		else if (dist <= 0.95f)
		{
			_gestor?.Audio?.ReproducirGolpeEmpujeParkour();
		}
	}

	public void AplicarImpulsoAereoParkour(Vector3 velDestino)
	{
		if (EstaMuerto || EnVehiculo || _modoDron) return;
		_climbActivo = false;
		_estaSaltando = true;
		_saltoGraciaDespegue = 0.18f;
		_airTime = 0.0f;
		_velCaidaMaxPie = 0.0f;
		Velocity = velDestino;
	}

	public void RecibirEmpujonParkour(Vector3 dirHorizontal, float fuerza = 5.4f)
	{
		if (EstaMuerto || EnVehiculo || _modoDron || EnAsiento) return;
		Vector3 d = new Vector3(dirHorizontal.X, 0.0f, dirHorizontal.Z);
		if (d.LengthSquared() < 0.001f) d = GlobalTransform.Basis.Z;
		d = d.Normalized();
		if (BloqueandoKungFu)
		{
			ReproducirSfxKungFu(esImpacto: true, pesado: false);
			_kfImpulsoVel = d * (fuerza * 0.25f);
			_kfImpulsoTimer = 0.14f;
			return;
		}
		ReproducirSfxKungFu(esImpacto: true, pesado: false);
		AplicarSacudida(0.14f);
		_kfImpulsoVel = d * fuerza;
		_kfImpulsoTimer = 0.22f;
		string animEmp = (EnModoKungFu && !EnModoKatanaFight) ? "ma_hit_a" : "kf_hit_chest";
		_avatarRig?.ReproducirAccionKungFu(animEmp, 0.34f, speedScale: 1.15f, interrumpible: true);
	}
}

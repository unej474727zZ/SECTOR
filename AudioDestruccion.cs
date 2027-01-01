using Godot;
using System;

/// <summary>
/// Gestor de audio híbrido: carga los efectos reales (tiroAtiro.wav, s_c_r.mp3, s_m_r.mp3, helicopter_drone.mp3)
/// y sintetiza en memoria los sonidos tácticos complementarios (impactos, derrumbes, C4, alertas).
/// </summary>
public partial class AudioDestruccion : Node
{
	private const int SampleRate = 22050;

	private AudioStream _sfxRifle;
	private AudioStream _sfxDeagle;
	private AudioStream _sfxSmg;
	private AudioStream _sfxSniper50;
	private AudioStream _sfxLanzallamasLoop;
	private AudioStream _sfxLanzallamasIgnite;
	private AudioStream _sfxLanzallamasRecarga;
	private AudioStream _sfxMotosierraMotor;
	private AudioStream _sfxMotosierraCorte;
	private AudioStream _sfxGrappleFire;
	private AudioStream _sfxGrappleLatch;
	private AudioStream _sfxGrappleReel;
	private AudioStream _sfxGrappleRetract;
	private AudioStream _sfxRpgLanzar;
	private AudioStream _sfxGranada;
	private AudioStream _sfxDron;
	private AudioStreamWav _sfxExplosion;
	private AudioStream _sfxExplosionColosal;
	private AudioStream _sfxSateliteProyectilCaida;
	private AudioStream _sfxSateliteExplosion;
	private AudioStream _sfxPanicoMultitud;
	private System.Collections.Generic.List<AudioStream> _sfxPanicoVariantes = new();
	private AudioStreamWav _sfxImpacto;
	private AudioStreamWav _sfxDerrumbe;
	private AudioStreamWav _sfxC4Beep;
	private AudioStreamWav _sfxLanzarGranada;
	private AudioStreamWav _sfxEnemigoDisparo;
	private AudioStreamWav _sfxDanoJugador;
	private AudioStreamWav _sfxBaja;
	private AudioStream _sfxRecarga;
	private AudioStreamWav _sfxPickup;
	private AudioStreamWav _sfxOleada;
	private AudioStream _sfxCanonTanque;
	private AudioStream _sfxChoqueTanque;
	private AudioStreamWav _sfxMgTanque;
	private AudioStream _sfxMotorTanque;
	private AudioStream _sfxMotorMoto;
	private AudioStreamWav _sfxMotorMotoFuerte;
	private AudioStreamWav _sfxArranqueMoto;
	private AudioStreamWav _sfxLluvia;
	private AudioStreamWav _sfxVidrioRoto;
	private AudioStreamWav _sfxPuertaMadera;
	private AudioStreamWav _sfxPuertaMetal;
	private AudioStreamWav _sfxAscensorDing;
	private AudioStreamWav _sfxChispa;
	private AudioStreamWav _sfxSonarPulso;
	private AudioStreamWav _sfxSonarPing;
	private AudioStreamWav _sfxNvgOn;
	private AudioStreamWav _sfxSateliteZoom;
	private AudioStream _sfxAtaqueAereo;
	private AudioStreamWav _sfxSuperRadar;
	private AudioStream _sfxPasoPie;
	private AudioStreamWav _sfxChapoteoPie;
	private AudioStream _sfxChoqueVehiculo;
	private AudioStreamWav _sfxReventonCaucho;
	private AudioStream _sfxPuertaCarro;
	private AudioStream _sfxGolpeNpcSuelo;
	private AudioStream _sfxMotorAuto;
	private AudioStream _sfxMotorBus;
	private AudioStream _sfxCarroCalle;
	private AudioStream _sfxArranqueCarro;
	private AudioStream _sfxBocinaCarro;
	private AudioStream _sfxChirridoCauchos;
	private AudioStream _sfxTrueno;
	private AudioStream _sfxCiudadTrafico;
	private AudioStream _sfxAvesAmanecer;
	private AudioStreamWav _sfxNocheGrillos;
	private AudioStream _sfxLluviaFuerte;
	private AudioStreamWav _sfxVientoHuracan;
	private AudioStreamWav _sfxTornado;
	private AudioStreamWav _sfxGranizo;
	private AudioStreamWav _sfxRayoImpacto;
	private AudioStreamWav _sfxSwingCuchillo;
	private AudioStreamWav _sfxSwingPalanca;
	private AudioStreamWav _sfxImpactoCuchillo;
	private AudioStreamWav _sfxImpactoPalancaMetal;

	// SFX dedicados de impacto/explosión en Modo AR (ElevenLabs)
	private AudioStream _sfxArImpactDshkHe;
	private AudioStream _sfxArImpactSniper50;
	private AudioStream _sfxArImpactRifle;
	private AudioStream _sfxArImpactPistolSmg;
	private AudioStream _sfxArImpactExplosion;
	private AudioStream _sfxArImpactChainsaw;
	private AudioStream _sfxArImpactMelee;
	private double _ultImpactoArSeg = -10.0;
	private double _ultSierraArSeg = -10.0;

	// SFX dedicados de tablas podridas y andamios defectuosos en Misión 04 FRANCO (ElevenLabs)
	private AudioStream _sfxFrancoTablaCruje;
	private AudioStream _sfxFrancoTablaRompe;
	private AudioStream _sfxFrancoAndamioCruje;
	private AudioStream _sfxFrancoAndamioColapsa;

	// SFX dedicados de Parkour: saltos, flips, volteretas, aterrizajes, trepado y empuje (ElevenLabs)
	private AudioStream _sfxParkourSalto;
	private AudioStream _sfxParkourFlip;
	private AudioStream _sfxParkourRoll;
	private AudioStream _sfxParkourLandSoft;
	private AudioStream _sfxParkourLandHeavy;
	private AudioStream _sfxParkourClimb;
	private AudioStream _sfxParkourEmpujeGolpe;
	private double _ultEmpujeParkourSeg = -10.0;

	// Audios de Desastres Extremos generados con ElevenLabs API (SFX + Voces TTS + Radio Emergencia Continua)
	public enum TipoVozDesastre
	{
		Meteorito,
		ImpactoInminente,
		Terremoto,
		Incendios,
		Eclipse,
		RadioMeteoritoImpacto,
		RadioMeteoritoOleada,
		RadioBajas1,
		RadioBajas2,
		RadioRutas1,
		RadioRutas2,
		RadioSituacion1,
		RadioSituacion2,
		RadioTornado,
		RadioTerremotoReplicas,
		RadioIncendiosHumo,
		RadioHuracan,
		RadioHumano1,
		RadioHumano2,
		RadioHumano3,
		RadioHumano4
	}
	private AudioStream _sfxDesastreSirena;
	private AudioStream _sfxDesastreTerremoto;
	private AudioStream _sfxDesastreGrieta;
	private AudioStream _sfxDesastreMeteoritoCaida;
	private AudioStream _sfxDesastreMeteoritoImpacto;
	private AudioStream _sfxDesastreIncendio;
	private AudioStream _sfxDesastreEclipse;
	private AudioStream _sfxDesastreTransformador;
	private AudioStream _sfxDesastreCaos1;
	private AudioStream _sfxDesastreCaos2;
	private AudioStream _sfxVozMeteorito;
	private AudioStream _sfxVozImpactoInminente;
	private AudioStream _sfxVozTerremoto;
	private AudioStream _sfxVozIncendios;
	private AudioStream _sfxVozEclipse;
	private AudioStream _sfxRadioMeteoritoImpacto;
	private AudioStream _sfxRadioMeteoritoOleada;
	private AudioStream _sfxRadioBajas1;
	private AudioStream _sfxRadioBajas2;
	private AudioStream _sfxRadioRutas1;
	private AudioStream _sfxRadioRutas2;
	private AudioStream _sfxRadioSituacion1;
	private AudioStream _sfxRadioSituacion2;
	private AudioStream _sfxRadioTornado;
	private AudioStream _sfxRadioTerremotoReplicas;
	private AudioStream _sfxRadioIncendiosHumo;
	private AudioStream _sfxRadioHuracan;
	private AudioStream _sfxRadioHumano1;
	private AudioStream _sfxRadioHumano2;
	private AudioStream _sfxRadioHumano3;
	private AudioStream _sfxRadioHumano4;
	private AudioStreamPlayer _canalSirenaDesastre;
	private AudioStreamPlayer _canalTerremotoDesastre;
	private AudioStreamPlayer _canalIncendioDesastre;
	private AudioStreamPlayer _canalEclipseDesastre;
	private AudioStreamPlayer _canalVozDesastre;

	public bool EstaHablandoVozDesastre => _canalVozDesastre != null && _canalVozDesastre.Playing;

	private struct SfxDiferido
	{
		public float Retraso;
		public AudioStream Stream;
		public float VolDb;
		public float Pitch;
		public Vector3? Pos3D;
		public float UnitSize;
		public float MaxDist;
	}

	private readonly System.Collections.Generic.List<SfxDiferido> _colaDiferida = new();
	private double _ultChirridoSeg = -10.0;

	private AudioStreamPlayer[] _canales;
	private AudioStreamPlayer3D[] _canales3D;
	private AudioStreamPlayer3D[] _canalesTrafico3D;
	private AudioStreamPlayer3D _canalBus3D;
	private int _canal3DActual = 0;
	private AudioStreamPlayer _canalDron;
	private AudioStreamPlayer _canalMotorTanque;
	private AudioStreamPlayer _canalMotorMoto;
	private AudioStreamPlayer _canalMotorMotoFuerte;
	private AudioStreamPlayer _canalMotorAuto;
	private AudioStreamPlayer _canalMotorBus;
	private AudioStreamPlayer _canalCiudadTrafico;
	private AudioStreamPlayer _canalAvesAmanecer;
	private AudioStreamPlayer _canalNocheGrillos;
	private AudioStreamPlayer _canalLluvia;
	private AudioStreamPlayer _canalLluviaFuerte;
	private AudioStreamPlayer _canalVientoHuracan;
	private AudioStreamPlayer _canalTornado;
	private AudioStreamPlayer _canalGranizo;
	private AudioStreamPlayer _canalLanzallamas;
	private AudioStreamPlayer _canalMotosierraMotor;
	private AudioStreamPlayer _canalMotosierraCorte;
	private AudioStreamPlayer _canalGrappleReel;
	private float _timerLlamaradaHold = 0.0f;
	private float _timerMotosierraCorteHold = 0.0f;
	private bool _llamaradaSonando = false;
	private double _ultLlamaradaRemotaSeg = -10.0;
	private double _ultCorteRemotoSeg = -10.0;
	private int _canalActual = 0;

	public override void _Ready()
	{
		_sfxRifle = CargarAudio("res://assets/audio/tiroAtiro.wav") ?? GenerarRifle();
		_sfxDeagle = CargarAudio("res://assets/audio/desert-eagle-90136.mp3") ?? _sfxRifle;
		_sfxSmg = CargarAudio("res://assets/audio/smg_9mm_shot.wav") ?? _sfxRifle;
		_sfxSniper50 = CargarAudio("res://assets/audio/m2_50cal_shot.wav") ?? _sfxRifle;
		_sfxLanzallamasLoop = CargarAudio("res://assets/audio/freesound_community-gas-torch-burn-74271.mp3");
		if (_sfxLanzallamasLoop is AudioStreamMP3 mp3Flame) mp3Flame.Loop = true;
		_sfxLanzallamasIgnite = CargarAudio("res://assets/audio/flamethrower_ignite.wav");
		_sfxLanzallamasRecarga = CargarAudio("res://assets/audio/flamethrower_reload.wav");
		_sfxMotosierraMotor = CargarAudio("res://assets/audio/saw_motor_loop.mp3");
		if (_sfxMotosierraMotor is AudioStreamMP3 mp3Saw) mp3Saw.Loop = true;
		_sfxMotosierraCorte = CargarLoopWav("res://assets/audio/saw_grind_sparks.wav");
		_sfxGrappleFire = CargarAudio("res://assets/audio/grapple_fire.wav");
		_sfxGrappleLatch = CargarAudio("res://assets/audio/grapple_latch.wav");
		_sfxGrappleReel = CargarLoopWav("res://assets/audio/grapple_reel_loop.wav");
		_sfxGrappleRetract = CargarAudio("res://assets/audio/grapple_retract.wav");
		_sfxRpgLanzar = CargarAudio("res://assets/audio/s_m_r.mp3") ?? GenerarRpgLanzar();
		_sfxExplosion = GenerarExplosion();
		_sfxExplosionColosal = CargarAudio("res://assets/audio/explosion_gasolinera.wav") ?? GenerarExplosionColosal();
		_sfxSateliteProyectilCaida = CargarAudio("res://assets/audio/satelite_proyectil_caida.wav");
		_sfxSateliteExplosion = CargarAudio("res://assets/audio/satelite_explosion.wav") ?? _sfxExplosion;
		_sfxPanicoMultitud = CargarAudio("res://assets/audio/panico_multitud.wav");
		_sfxPanicoVariantes.Clear();
		if (_sfxPanicoMultitud != null) _sfxPanicoVariantes.Add(_sfxPanicoMultitud);
		foreach (string rutaVar in new[] { "res://assets/audio/panico_multitud_2.wav", "res://assets/audio/panico_multitud_3.wav" })
		{
			if (ResourceLoader.Exists(rutaVar))
			{
				var stVar = ResourceLoader.Load<AudioStream>(rutaVar);
				if (stVar != null) _sfxPanicoVariantes.Add(stVar);
			}
		}
		_sfxGranada = CargarAudio("res://assets/audio/s_c_r.mp3") ?? _sfxExplosion;
		_sfxDron = CargarAudio("res://assets/audio/helicopter_drone.mp3");
		if (_sfxDron is AudioStreamMP3 mp3Dron)
		{
			mp3Dron.Loop = true;
		}

		_sfxImpacto = GenerarImpactoLadrillo();
		_sfxDerrumbe = GenerarDerrumbe();
		_sfxC4Beep = GenerarBeepC4();
		_sfxLanzarGranada = GenerarLanzarGranada();
		_sfxEnemigoDisparo = GenerarDisparoEnemigo();
		_sfxDanoJugador = GenerarDanoJugador();
		_sfxBaja = GenerarConfirmacionBaja();
		_sfxRecarga = CargarAudio("res://assets/audio/reload.mp3") ?? GenerarRecarga();
		_sfxPickup = GenerarPickup();
		_sfxOleada = GenerarOleada();
		_sfxCanonTanque = CargarAudio("res://assets/audio/tank-shots.mp3") ?? GenerarDisparoTanque();
		_sfxChoqueTanque = CargarAudio("res://assets/audio/tank-crush.mp3") ?? _sfxDerrumbe;
		_sfxMgTanque = GenerarAmetralladoraTanque();
		_sfxMotorTanque = CargarAudio("res://assets/audio/tank-moving.mp3") ?? GenerarMotorTanque();
		if (_sfxMotorTanque is AudioStreamMP3 mp3Tank) mp3Tank.Loop = true;
		_sfxMotorMoto = CargarAudio("res://assets/audio/motorcycle.mp3") ?? GenerarMotorMotoFuerte();
		if (_sfxMotorMoto is AudioStreamMP3 mp3Moto) mp3Moto.Loop = true;
		_sfxMotorMotoFuerte = GenerarMotorMotoFuerte();
		_sfxArranqueMoto = GenerarArranqueMoto();
		_sfxLluvia = CargarLoopWav("res://assets/audio/rain_light_loop.wav") ?? GenerarLluvia();
		_sfxLluviaFuerte = CargarLoopWav("res://assets/audio/rain_heavy_loop.wav") ?? _sfxLluvia;
		_sfxVientoHuracan = GenerarVientoHuracan();
		_sfxTornado = GenerarRugidoTornado();
		_sfxGranizo = GenerarGranizoLoop();
		_sfxRayoImpacto = GenerarImpactoRayo();
		_sfxMotorAuto = CargarLoopWav("res://assets/audio/car_engine_loop.wav");
		_sfxMotorBus = CargarLoopWav("res://assets/audio/bus_engine_loop.wav") ?? _sfxMotorAuto;
		_sfxCarroCalle = CargarLoopWav("res://assets/audio/car_passby_street.wav") ?? _sfxMotorAuto;
		_sfxCiudadTrafico = CargarLoopWav("res://assets/audio/city_traffic_ambient.wav");
		_sfxAvesAmanecer = CargarLoopWav("res://assets/audio/dawn_birds_maracay.wav");
		_sfxNocheGrillos = GenerarAmbienteNocturnoMaracay();
		_sfxPuertaCarro = CargarAudio("res://assets/audio/car_door_open.wav");
		_sfxGolpeNpcSuelo = CargarAudio("res://assets/audio/npc_body_thud.wav");
		_sfxArranqueCarro = CargarAudio("res://assets/audio/car_engine_start.wav");
		_sfxBocinaCarro = CargarAudio("res://assets/audio/car_horn.wav");
		_sfxChirridoCauchos = CargarAudio("res://assets/audio/tire_screech.wav");
		_sfxTrueno = CargarAudio("res://assets/audio/thunder_storm.wav");
		_sfxVidrioRoto = GenerarVidrioRoto();
		_sfxPuertaMadera = GenerarPuerta(esMetal: false);
		_sfxPuertaMetal = GenerarPuerta(esMetal: true);
		_sfxAscensorDing = GenerarAscensorDing();
		_sfxChispa = GenerarChispaElectrica();
		_sfxSonarPulso = GenerarSonarPulso();
		_sfxSonarPing = GenerarSonarPing();
		_sfxNvgOn = GenerarNvgEncendido();
		_sfxSateliteZoom = GenerarSateliteZoom();
		_sfxAtaqueAereo = CargarAudio("res://assets/audio/satelite_lanzamiento.wav") ?? GenerarAtaqueAereo();
		_sfxSateliteProyectilCaida ??= _sfxAtaqueAereo;
		_sfxSuperRadar = GenerarSuperRadar();
		_sfxPasoPie = CargarAudio("res://assets/audio/step.mp3") ?? GenerarPasoPieFallback();
		_sfxChapoteoPie = GenerarChapoteoPie();
		_sfxChoqueVehiculo = CargarAudio("res://assets/audio/car_crash_heavy.wav") ?? GenerarChoqueVehiculo();
		_sfxReventonCaucho = GenerarReventonCaucho();
		_sfxSwingCuchillo = GenerarSwingMelee(esPalanca: false);
		_sfxSwingPalanca = GenerarSwingMelee(esPalanca: true);
		_sfxImpactoCuchillo = GenerarImpactoMelee(esPalancaMetal: false);
		_sfxImpactoPalancaMetal = GenerarImpactoMelee(esPalancaMetal: true);

		// SFX dedicados de impacto/explosión para Modo AR (ElevenLabs)
		_sfxArImpactDshkHe = CargarAudio("res://assets/audio/ar_impacts/ar_impact_dshk_he.wav") ?? _sfxExplosion;
		_sfxArImpactSniper50 = CargarAudio("res://assets/audio/ar_impacts/ar_impact_sniper50.wav") ?? _sfxExplosion;
		_sfxArImpactRifle = CargarAudio("res://assets/audio/ar_impacts/ar_impact_rifle_heavy.wav") ?? _sfxImpacto;
		_sfxArImpactPistolSmg = CargarAudio("res://assets/audio/ar_impacts/ar_impact_pistol_smg.wav") ?? _sfxImpacto;
		_sfxArImpactExplosion = CargarAudio("res://assets/audio/ar_impacts/ar_impact_explosion_blast.wav") ?? _sfxExplosion;
		_sfxArImpactChainsaw = CargarAudio("res://assets/audio/ar_impacts/ar_impact_chainsaw_rip.wav") ?? _sfxMotosierraCorte;
		_sfxArImpactMelee = CargarAudio("res://assets/audio/ar_impacts/ar_impact_melee_slash.wav") ?? _sfxImpactoPalancaMetal;

		// Desastres Extremos (ElevenLabs SFX + Voces de Defensa Civil)
		_sfxDesastreSirena = CargarLoopWav("res://assets/audio/desastres/desastre_sirena_alerta.wav");
		_sfxDesastreTerremoto = CargarLoopWav("res://assets/audio/desastres/desastre_terremoto_loop.wav") ?? _sfxTornado;
		_sfxDesastreGrieta = CargarAudio("res://assets/audio/desastres/desastre_grieta_tierra.wav") ?? _sfxDerrumbe;
		_sfxDesastreMeteoritoCaida = CargarAudio("res://assets/audio/desastres/desastre_meteorito_caida.wav") ?? _sfxSateliteProyectilCaida;
		_sfxDesastreMeteoritoImpacto = CargarAudio("res://assets/audio/desastres/desastre_meteorito_impacto.wav") ?? _sfxExplosionColosal;
		_sfxDesastreIncendio = CargarLoopWav("res://assets/audio/desastres/desastre_incendio_loop.wav");
		_sfxDesastreEclipse = CargarLoopWav("res://assets/audio/desastres/desastre_eclipse_ambiente.wav") ?? _sfxNocheGrillos;
		_sfxDesastreTransformador = CargarAudio("res://assets/audio/desastres/desastre_transformador_arco.wav") ?? _sfxRayoImpacto;
		_sfxDesastreCaos1 = CargarAudio("res://assets/audio/desastres/desastre_caos_multitud_1.wav") ?? _sfxPanicoMultitud;
		_sfxDesastreCaos2 = CargarAudio("res://assets/audio/desastres/desastre_caos_multitud_2.wav") ?? _sfxPanicoMultitud;
		_sfxVozMeteorito = CargarAudio("res://assets/audio/desastres/desastre_voz_meteorito.wav");
		_sfxVozImpactoInminente = CargarAudio("res://assets/audio/desastres/desastre_voz_impacto_inminente.wav");
		_sfxVozTerremoto = CargarAudio("res://assets/audio/desastres/desastre_voz_terremoto.wav");
		_sfxVozIncendios = CargarAudio("res://assets/audio/desastres/desastre_voz_incendios.wav");
		_sfxVozEclipse = CargarAudio("res://assets/audio/desastres/desastre_voz_eclipse.wav");
		_sfxRadioMeteoritoImpacto = CargarAudio("res://assets/audio/desastres/desastre_radio_meteorito_impacto.wav") ?? _sfxVozMeteorito;
		_sfxRadioMeteoritoOleada = CargarAudio("res://assets/audio/desastres/desastre_radio_meteorito_oleada.wav") ?? _sfxVozMeteorito;
		_sfxRadioBajas1 = CargarAudio("res://assets/audio/desastres/desastre_radio_bajas_1.wav");
		_sfxRadioBajas2 = CargarAudio("res://assets/audio/desastres/desastre_radio_bajas_2.wav");
		_sfxRadioRutas1 = CargarAudio("res://assets/audio/desastres/desastre_radio_rutas_1.wav");
		_sfxRadioRutas2 = CargarAudio("res://assets/audio/desastres/desastre_radio_rutas_2.wav");
		_sfxRadioSituacion1 = CargarAudio("res://assets/audio/desastres/desastre_radio_situacion_1.wav");
		_sfxRadioSituacion2 = CargarAudio("res://assets/audio/desastres/desastre_radio_situacion_2.wav");
		_sfxRadioTornado = CargarAudio("res://assets/audio/desastres/desastre_radio_tornado.wav");
		_sfxRadioTerremotoReplicas = CargarAudio("res://assets/audio/desastres/desastre_radio_terremoto_replicas.wav") ?? _sfxVozTerremoto;
		_sfxRadioIncendiosHumo = CargarAudio("res://assets/audio/desastres/desastre_radio_incendios_humo.wav") ?? _sfxVozIncendios;
		_sfxRadioHuracan = CargarAudio("res://assets/audio/desastres/desastre_radio_huracan.wav");
		_sfxRadioHumano1 = CargarAudio("res://assets/audio/desastres/desastre_radio_humano_1.wav");
		_sfxRadioHumano2 = CargarAudio("res://assets/audio/desastres/desastre_radio_humano_2.wav");
		_sfxRadioHumano3 = CargarAudio("res://assets/audio/desastres/desastre_radio_humano_3.wav");
		_sfxRadioHumano4 = CargarAudio("res://assets/audio/desastres/desastre_radio_humano_4.wav");

		// SFX reales de tablas podridas y andamios colapsando en Misión 04 FRANCO (ElevenLabs)
		_sfxFrancoTablaCruje = CargarAudio("res://assets/audio/franco_tabla_cruje.wav") ?? _sfxImpactoCuchillo;
		_sfxFrancoTablaRompe = CargarAudio("res://assets/audio/franco_tabla_rompe.wav") ?? _sfxDerrumbe;
		_sfxFrancoAndamioCruje = CargarAudio("res://assets/audio/franco_andamio_cruje.wav") ?? _sfxImpactoPalancaMetal;
		_sfxFrancoAndamioColapsa = CargarAudio("res://assets/audio/franco_andamio_colapsa.wav") ?? _sfxDerrumbe;

		// SFX reales de Parkour (ElevenLabs)
		_sfxParkourSalto = CargarAudio("res://assets/audio/parkour_salto_despegue.wav") ?? _sfxPasoPie;
		_sfxParkourFlip = CargarAudio("res://assets/audio/parkour_flip_whoosh.wav") ?? _sfxParkourSalto;
		_sfxParkourRoll = CargarAudio("res://assets/audio/parkour_roll_concreto.wav") ?? _sfxPasoPie;
		_sfxParkourLandSoft = CargarAudio("res://assets/audio/parkour_aterrizaje_suave.wav") ?? _sfxPasoPie;
		_sfxParkourLandHeavy = CargarAudio("res://assets/audio/parkour_aterrizaje_fuerte.wav") ?? _sfxParkourLandSoft;
		_sfxParkourClimb = CargarAudio("res://assets/audio/parkour_trepar_borde.wav") ?? _sfxParkourLandSoft;
		_sfxParkourEmpujeGolpe = CargarAudio("res://assets/audio/parkour_empuje_golpe.wav");

		_canales = new AudioStreamPlayer[24];
		for (int i = 0; i < _canales.Length; i++)
		{
			var p = new AudioStreamPlayer { Name = $"CanalSfx_{i}" };
			AddChild(p);
			_canales[i] = p;
		}

		// Pool 3D espacial para pings de Sonar, pánico, bocinas y tránsito callejero real
		var cont3D = new Node3D { Name = "CanalesAudio3D" };
		AddChild(cont3D);
		_canales3D = new AudioStreamPlayer3D[8];
		for (int i = 0; i < _canales3D.Length; i++)
		{
			var p3 = new AudioStreamPlayer3D
			{
				Name = $"CanalSfx3D_{i}",
				UnitSize = 24.0f,
				MaxDistance = 260.0f,
				AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance
			};
			cont3D.AddChild(p3);
			_canales3D[i] = p3;
		}

		// Pool 3D continuo para autos circulando en la calle (se escuchan rodar/pasar en 3D al lado del jugador!)
		_canalesTrafico3D = new AudioStreamPlayer3D[3];
		for (int i = 0; i < _canalesTrafico3D.Length; i++)
		{
			var pt = new AudioStreamPlayer3D
			{
				Name = $"CanalTraficoCalle3D_{i}",
				Stream = _sfxCarroCalle,
				UnitSize = 9.5f,
				MaxDistance = 62.0f,
				AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
				VolumeDb = -12.0f
			};
			cont3D.AddChild(pt);
			_canalesTrafico3D[i] = pt;
		}

		_canalBus3D = new AudioStreamPlayer3D
		{
			Name = "CanalBusCalle3D",
			Stream = _sfxMotorBus,
			UnitSize = 14.5f,
			MaxDistance = 88.0f,
			AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
			VolumeDb = -9.5f
		};
		cont3D.AddChild(_canalBus3D);

		_canalDron = new AudioStreamPlayer
		{
			Name = "CanalDronHelicoptero",
			Stream = _sfxDron,
			VolumeDb = -10.0f
		};
		AddChild(_canalDron);

		_canalMotorTanque = new AudioStreamPlayer
		{
			Name = "CanalMotorTanque",
			Stream = _sfxMotorTanque,
			VolumeDb = -12.0f
		};
		AddChild(_canalMotorTanque);

		_canalMotorMoto = new AudioStreamPlayer
		{
			Name = "CanalMotorMoto",
			Stream = _sfxMotorMoto,
			VolumeDb = -6.0f
		};
		AddChild(_canalMotorMoto);

		_canalMotorMotoFuerte = new AudioStreamPlayer
		{
			Name = "CanalMotorMotoFuerte",
			Stream = _sfxMotorMotoFuerte,
			VolumeDb = -8.5f
		};
		AddChild(_canalMotorMotoFuerte);

		_canalLluvia = new AudioStreamPlayer
		{
			Name = "CanalLluviaAmbiente",
			Stream = _sfxLluvia,
			VolumeDb = -20.0f
		};
		AddChild(_canalLluvia);

		_canalSirenaDesastre = new AudioStreamPlayer { Name = "CanalSirenaDesastre", Stream = _sfxDesastreSirena, VolumeDb = -18.0f };
		AddChild(_canalSirenaDesastre);
		_canalTerremotoDesastre = new AudioStreamPlayer { Name = "CanalTerremotoDesastre", Stream = _sfxDesastreTerremoto, VolumeDb = -18.0f };
		AddChild(_canalTerremotoDesastre);
		_canalIncendioDesastre = new AudioStreamPlayer { Name = "CanalIncendioDesastre", Stream = _sfxDesastreIncendio, VolumeDb = -18.0f };
		AddChild(_canalIncendioDesastre);
		_canalEclipseDesastre = new AudioStreamPlayer { Name = "CanalEclipseDesastre", Stream = _sfxDesastreEclipse, VolumeDb = -18.0f };
		AddChild(_canalEclipseDesastre);
		_canalVozDesastre = new AudioStreamPlayer { Name = "CanalVozDesastre", VolumeDb = -1.5f };
		AddChild(_canalVozDesastre);

		_canalLluviaFuerte = new AudioStreamPlayer
		{
			Name = "CanalLluviaFuerte",
			Stream = _sfxLluviaFuerte,
			VolumeDb = -24.0f
		};
		AddChild(_canalLluviaFuerte);

		_canalVientoHuracan = new AudioStreamPlayer
		{
			Name = "CanalVientoHuracan",
			Stream = _sfxVientoHuracan,
			VolumeDb = -28.0f
		};
		AddChild(_canalVientoHuracan);

		_canalTornado = new AudioStreamPlayer
		{
			Name = "CanalTornadoEF4",
			Stream = _sfxTornado,
			VolumeDb = -28.0f
		};
		AddChild(_canalTornado);

		_canalGranizo = new AudioStreamPlayer
		{
			Name = "CanalGranizoExtremo",
			Stream = _sfxGranizo,
			VolumeDb = -28.0f
		};
		AddChild(_canalGranizo);

		_canalMotorAuto = new AudioStreamPlayer
		{
			Name = "CanalMotorAuto",
			Stream = _sfxMotorAuto,
			VolumeDb = -10.0f
		};
		AddChild(_canalMotorAuto);

		_canalMotorBus = new AudioStreamPlayer
		{
			Name = "CanalMotorBus",
			Stream = _sfxMotorBus,
			VolumeDb = -9.0f
		};
		AddChild(_canalMotorBus);

		_canalCiudadTrafico = new AudioStreamPlayer
		{
			Name = "CanalCiudadTrafico",
			Stream = _sfxCiudadTrafico,
			VolumeDb = -18.0f
		};
		AddChild(_canalCiudadTrafico);

		_canalAvesAmanecer = new AudioStreamPlayer
		{
			Name = "CanalAvesAmanecer",
			Stream = _sfxAvesAmanecer,
			VolumeDb = -20.0f
		};
		AddChild(_canalAvesAmanecer);

		_canalNocheGrillos = new AudioStreamPlayer
		{
			Name = "CanalNocheGrillos",
			Stream = _sfxNocheGrillos,
			VolumeDb = -24.0f
		};
		AddChild(_canalNocheGrillos);

		_canalLanzallamas = new AudioStreamPlayer
		{
			Name = "CanalLanzallamasLoop",
			Stream = _sfxLanzallamasLoop,
			VolumeDb = -40.0f
		};
		AddChild(_canalLanzallamas);

		_canalMotosierraMotor = new AudioStreamPlayer
		{
			Name = "CanalMotosierraMotor",
			Stream = _sfxMotosierraMotor,
			VolumeDb = -40.0f,
			PitchScale = 0.84f
		};
		AddChild(_canalMotosierraMotor);

		_canalMotosierraCorte = new AudioStreamPlayer
		{
			Name = "CanalMotosierraCorte",
			Stream = _sfxMotosierraCorte,
			VolumeDb = -40.0f
		};
		AddChild(_canalMotosierraCorte);

		_canalGrappleReel = new AudioStreamPlayer
		{
			Name = "CanalGrappleReel",
			Stream = _sfxGrappleReel,
			VolumeDb = -40.0f
		};
		AddChild(_canalGrappleReel);
	}

	private static AudioStreamWav CargarLoopWav(string ruta)
	{
		if (!ResourceLoader.Exists(ruta)) return null;
		var stream = ResourceLoader.Load<AudioStream>(ruta);
		if (stream is AudioStreamWav wav)
		{
			wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
			wav.LoopBegin = 0;
			int frames = Mathf.RoundToInt((float)(wav.GetLength() * wav.MixRate));
			if (frames <= 0)
			{
				int bytesPerSample = wav.Format == AudioStreamWav.FormatEnum.Format16Bits ? 2 : 1;
				int ch = wav.Stereo ? 2 : 1;
				frames = wav.Data.Length / Math.Max(1, bytesPerSample * ch);
			}
			if (frames > 0) wav.LoopEnd = frames;
			return wav;
		}
		return null;
	}

	private static AudioStream CargarAudio(string ruta)
	{
		if (!ResourceLoader.Exists(ruta))
		{
			TelemetriaLive.Warn("AUDIO", $"No existe recurso de audio: {ruta} (usando fallback procedural)");
			return null;
		}
		var stream = ResourceLoader.Load<AudioStream>(ruta);
		if (stream == null)
		{
			TelemetriaLive.Warn("AUDIO", $"No se pudo cargar recurso de audio: {ruta}");
		}
		return stream;
	}

	public void ReproducirRifle() => Reproducir(_sfxRifle, -2.5f, (float)GD.RandRange(0.96, 1.05));

	/// <summary>
	/// Reproduce el disparo exacto correspondiente al arma del catálogo (port fiel de D:\o_s_s_vr):
	/// [0] M16A2, [1] Dual Deagle, [2] Dual SMGs, [3] Sniper .50 Cal, [4] Minigun, [7] Twin DShK, [16] Revólver .44.
	/// Si posMundo viene definido (jugador remoto), aplica atenuación realista por distancia.
	/// </summary>
	public void ReproducirDisparoArma(int armaSlot, Vector3? posMundo = null, float boostDemencia = 0.0f, int nivelDemencia = 1, bool silenciado = false)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: silenciado ? 42.0f : 165.0f, distRef: silenciado ? 8.0f : 18.0f);
		if (d <= 0.01f) return;

		AudioStream clip;
		float volMaxDb;
		float pitch;
		switch (armaSlot)
		{
			case 0: // M16A2 (tiroAtiro.wav) — en COLISIÓN AR escala volumen + peso grave con la racha de demencia (y baja si merma!)
				clip = _sfxRifle;
				volMaxDb = Mathf.Clamp(-2.5f + boostDemencia * 5.6f, -6.5f, 3.4f);
				pitch = Mathf.Clamp((float)GD.RandRange(0.97, 1.03) - boostDemencia * 0.22f, 0.72f, 1.16f);
				break;
			case 1: // Dual Desert Eagle (desert-eagle-90136.mp3)
				clip = _sfxDeagle ?? _sfxRifle;
				volMaxDb = -1.2f;
				pitch = (float)GD.RandRange(0.96, 1.04);
				break;
			case 2: // Dual SMGs (smg_9mm_shot.wav - 9x19mm MP5 táctica real, ElevenLabs)
				clip = _sfxSmg ?? _sfxRifle;
				volMaxDb = -1.6f;
				pitch = (float)GD.RandRange(0.96, 1.05);
				break;
			case 3: // Sniper .50 Cal (m2_50cal_shot.wav - estampido antimaterial .50)
				clip = _sfxSniper50 ?? _sfxCanonTanque ?? _sfxRifle;
				volMaxDb = 0.5f;
				pitch = (float)GD.RandRange(0.88, 0.96);
				break;
			case 4: // Minigun M134 (desert-eagle-90136.mp3 tono grave 0.82..0.93 igual que wireframe_arms_minigun.gd)
				clip = _sfxDeagle ?? _sfxRifle;
				volMaxDb = -0.8f;
				pitch = (float)GD.RandRange(0.82, 0.93);
				break;
			case 7: // Twin DShK 12.7mm (tank-shots.mp3 igual que twin_dshk_bazooka_weapon.gd)
				clip = _sfxCanonTanque ?? _sfxRifle;
				volMaxDb = 0.5f;
				pitch = (float)GD.RandRange(0.92, 1.06);
				break;
			case 16: // Revólver Magnum .44 (desert-eagle-90136.mp3 agudo contundente)
				clip = _sfxDeagle ?? _sfxRifle;
				volMaxDb = -0.8f;
				pitch = (float)GD.RandRange(1.08, 1.15);
				break;
			default:
				clip = _sfxRifle;
				volMaxDb = -2.5f;
				pitch = (float)GD.RandRange(0.96, 1.05);
				break;
		}
		if (silenciado)
		{
			volMaxDb -= 10.5f;
			pitch = Mathf.Clamp(pitch * 1.48f, 1.32f, 1.74f);
		}
		float vol = posMundo.HasValue ? Mathf.Lerp(-26.0f, volMaxDb, d) : volMaxDb;
		Reproducir(clip, vol, pitch);
		// En MK-3 / MK-4 de COLISIÓN AR: añadir capa pesada .50 cal / DShK al rifle para un rugido brutal!
		if (armaSlot == 0 && !posMundo.HasValue && nivelDemencia >= 3)
		{
			AudioStream capaPesada = _sfxSniper50 ?? _sfxCanonTanque ?? _sfxDeagle;
			if (capaPesada != null)
			{
				float volCapa = nivelDemencia >= 4 ? -0.4f : -3.4f;
				float pitCapa = nivelDemencia >= 4 ? (float)GD.RandRange(0.84, 0.94) : (float)GD.RandRange(0.96, 1.06);
				Reproducir(capaPesada, volCapa, pitCapa);
			}
		}
	}

	/// <summary>
	/// Reproduce el sonido de impacto/explosión realista exclusivo del Modo AR según el arma disparada.
	/// </summary>
	public void ReproducirImpactoArArma(int armaSlot, float retrasoSeg = 0.03f)
	{
		double ahora = Time.GetTicksMsec() * 0.001;
		if (armaSlot == 6)
		{
			if (ahora - _ultSierraArSeg < 0.24) return;
			_ultSierraArSeg = ahora;
			Reproducir(_sfxArImpactChainsaw, -2.0f, (float)GD.RandRange(0.94, 1.08));
			return;
		}

		double minGap = armaSlot == 4 ? 0.11 : (armaSlot == 7 ? 0.085 : 0.065);
		if (ahora - _ultImpactoArSeg < minGap) return;
		_ultImpactoArSeg = ahora;

		AudioStream clip;
		float volDb;
		float pitch;
		switch (armaSlot)
		{
			case 7: // Twin DShK 12.7mm -> explosión HE contundente al impactar
				clip = _sfxArImpactDshkHe ?? _sfxExplosion;
				volDb = 1.2f;
				pitch = (float)GD.RandRange(0.90, 1.09);
				break;
			case 3: // Sniper .50 Cal -> impacto antimaterial demoledor
				clip = _sfxArImpactSniper50 ?? _sfxExplosion;
				volDb = 0.8f;
				pitch = (float)GD.RandRange(0.92, 1.06);
				break;
			case 0: // M16A2
			case 4: // Minigun M134
				clip = _sfxArImpactRifle ?? _sfxImpacto;
				volDb = armaSlot == 4 ? -1.8f : -0.8f;
				pitch = (float)GD.RandRange(0.92, 1.12);
				break;
			case 1: // Dual Desert Eagle
			case 2: // Dual SMGs
			case 16: // Revólver .44 Magnum
				clip = _sfxArImpactPistolSmg ?? _sfxImpacto;
				volDb = -0.6f;
				pitch = (float)GD.RandRange(0.92, 1.12);
				break;
			case 17: // Cuchillo
			case 18: // Palanca
				clip = _sfxArImpactMelee ?? _sfxImpactoPalancaMetal;
				volDb = -0.8f;
				pitch = (float)GD.RandRange(0.94, 1.08);
				break;
			default:
				clip = _sfxArImpactRifle ?? _sfxImpacto;
				volDb = -1.5f;
				pitch = (float)GD.RandRange(0.94, 1.08);
				break;
		}
		if (clip == null) return;
		if (retrasoSeg > 0.005f) EncolarDiferido(retrasoSeg, clip, volDb, pitch);
		else Reproducir(clip, volDb, pitch);
	}

	public void ReproducirExplosionAr(float escala = 1.0f)
	{
		if (_sfxArImpactExplosion == null) return;
		float vol = Mathf.Clamp(Mathf.Lerp(-1.5f, 2.5f, Mathf.Clamp((escala - 0.8f) / 2.2f, 0.0f, 1.0f)), -2.0f, 3.0f);
		float pitch = Mathf.Clamp((float)GD.RandRange(0.88, 1.06) - (escala - 1.0f) * 0.06f, 0.72f, 1.10f);
		Reproducir(_sfxArImpactExplosion, vol, pitch);
	}

	public void ReproducirRecargaArma(int armaSlot)
	{
		switch (armaSlot)
		{
			case 5: // Lanzallamas (flamethrower_reload.wav)
				Reproducir(_sfxLanzallamasRecarga ?? _sfxRecarga, -1.5f, (float)GD.RandRange(0.96, 1.04));
				break;
			case 7: // Twin DShK (tank-crush.mp3 igual que twin_dshk_bazooka_weapon.gd)
				Reproducir(_sfxChoqueTanque ?? _sfxRecarga, -1.5f, (float)GD.RandRange(0.95, 1.05));
				break;
			default: // reload.mp3 real de o_s_s_vr
				Reproducir(_sfxRecarga, -3.0f, (float)GD.RandRange(0.97, 1.03));
				break;
		}
	}

	public void ReproducirGrappleDisparo()
	{
		if (_sfxGrappleFire != null) Reproducir(_sfxGrappleFire, -1.5f, (float)GD.RandRange(0.96, 1.05));
	}

	public void ReproducirGrappleEnganche(float retrasoSeg = 0.0f)
	{
		if (_sfxGrappleLatch != null) EncolarDiferido(retrasoSeg, _sfxGrappleLatch, -1.0f, (float)GD.RandRange(0.94, 1.06));
	}

	public void ReproducirGrappleRetraer(float retrasoSeg = 0.0f)
	{
		if (_sfxGrappleRetract != null) EncolarDiferido(retrasoSeg, _sfxGrappleRetract, -2.5f, (float)GD.RandRange(0.98, 1.06));
	}

	public void NotificarLlamaradaActiva(Vector3? posMundo = null)
	{
		if (posMundo.HasValue)
		{
			double ahora = Time.GetTicksMsec() * 0.001;
			if (ahora - _ultLlamaradaRemotaSeg < 0.24) return;
			_ultLlamaradaRemotaSeg = ahora;
			float d = CalcularFactorDistancia(posMundo, distMax: 65.0f, distRef: 10.0f);
			if (d <= 0.02f) return;
			var clipRem = _sfxLanzallamasIgnite ?? _sfxLanzallamasLoop;
			if (clipRem != null) Reproducir(clipRem, Mathf.Lerp(-24.0f, -3.0f, d), (float)GD.RandRange(0.94, 1.06));
			return;
		}

		if (!_llamaradaSonando)
		{
			_llamaradaSonando = true;
			if (_sfxLanzallamasIgnite != null)
			{
				Reproducir(_sfxLanzallamasIgnite, -1.5f, (float)GD.RandRange(0.96, 1.04));
			}
		}
		_timerLlamaradaHold = 0.20f;
		if (_canalLanzallamas != null && _sfxLanzallamasLoop != null)
		{
			if (!_canalLanzallamas.Playing)
			{
				_canalLanzallamas.VolumeDb = -1.5f;
				_canalLanzallamas.Play();
			}
			_canalLanzallamas.PitchScale = (float)GD.RandRange(0.97, 1.03);
		}
	}

	public void NotificarCorteMotosierra(Vector3? posMundo = null)
	{
		if (posMundo.HasValue)
		{
			double ahora = Time.GetTicksMsec() * 0.001;
			if (ahora - _ultCorteRemotoSeg < 0.28) return;
			_ultCorteRemotoSeg = ahora;
			float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
			if (d <= 0.02f || _sfxMotosierraCorte == null) return;
			Reproducir(_sfxMotosierraCorte, Mathf.Lerp(-24.0f, -4.0f, d), (float)GD.RandRange(0.95, 1.08));
			return;
		}
		_timerMotosierraCorteHold = 0.24f;
	}

	public void ActualizarAudioArmasContinuas(
		float dt,
		bool lanzallamasEquipado,
		bool motosierraEquipada,
		bool motosierraActiva,
		bool grappleJalando,
		float grappleElapsed)
	{
		// 1. Loop continuo del Lanzallamas (gas-torch-burn con fade-out limpio al soltar gatillo, igual que wireframe_arms_flamethrower.gd)
		if (_canalLanzallamas != null && _sfxLanzallamasLoop != null)
		{
			if (!lanzallamasEquipado)
			{
				_timerLlamaradaHold = 0.0f;
				_llamaradaSonando = false;
				if (_canalLanzallamas.Playing) _canalLanzallamas.Stop();
			}
			else if (_timerLlamaradaHold > 0.0f)
			{
				_timerLlamaradaHold = Mathf.Max(0.0f, _timerLlamaradaHold - dt);
				if (!_canalLanzallamas.Playing) _canalLanzallamas.Play();
				_canalLanzallamas.VolumeDb = Mathf.MoveToward(_canalLanzallamas.VolumeDb, -1.5f, dt * 90.0f);
			}
			else
			{
				_llamaradaSonando = false;
				if (_canalLanzallamas.Playing)
				{
					_canalLanzallamas.VolumeDb = Mathf.MoveToward(_canalLanzallamas.VolumeDb, -45.0f, dt * 140.0f);
					if (_canalLanzallamas.VolumeDb <= -35.0f) _canalLanzallamas.Stop();
				}
			}
		}

		// 2. Motor de Motosierra en ralentí / acelerada (saw_motor_loop.mp3, igual que chainsaw_weapon.gd)
		if (_canalMotosierraMotor != null && _sfxMotosierraMotor != null)
		{
			if (!motosierraEquipada)
			{
				if (_canalMotosierraMotor.Playing)
				{
					_canalMotosierraMotor.VolumeDb = Mathf.MoveToward(_canalMotosierraMotor.VolumeDb, -42.0f, dt * 120.0f);
					if (_canalMotosierraMotor.VolumeDb <= -34.0f) _canalMotosierraMotor.Stop();
				}
			}
			else
			{
				if (!_canalMotosierraMotor.Playing)
				{
					_canalMotosierraMotor.VolumeDb = -20.0f;
					_canalMotosierraMotor.PitchScale = 0.84f;
					_canalMotosierraMotor.Play();
				}
				float tLerp = Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f);
				float targetPitch = motosierraActiva ? 1.42f : 0.84f;
				float targetDb = motosierraActiva ? -1.5f : -11.5f;
				_canalMotosierraMotor.PitchScale = Mathf.Lerp(_canalMotosierraMotor.PitchScale, targetPitch, tLerp);
				_canalMotosierraMotor.VolumeDb = Mathf.Lerp(_canalMotosierraMotor.VolumeDb, targetDb, tLerp);
			}
		}

		// 3. Chirrido metálico/chispas al cortar con Motosierra (saw_grind_sparks.wav)
		if (_canalMotosierraCorte != null && _sfxMotosierraCorte != null)
		{
			if (!motosierraEquipada)
			{
				_timerMotosierraCorteHold = 0.0f;
				if (_canalMotosierraCorte.Playing) _canalMotosierraCorte.Stop();
			}
			else if (_timerMotosierraCorteHold > 0.0f)
			{
				_timerMotosierraCorteHold = Mathf.Max(0.0f, _timerMotosierraCorteHold - dt);
				if (!_canalMotosierraCorte.Playing)
				{
					_canalMotosierraCorte.VolumeDb = -10.0f;
					_canalMotosierraCorte.Play();
				}
				_canalMotosierraCorte.VolumeDb = Mathf.Lerp(_canalMotosierraCorte.VolumeDb, -1.0f, Mathf.Clamp(dt * 22.0f, 0.0f, 1.0f));
				_canalMotosierraCorte.PitchScale = Mathf.Lerp(_canalMotosierraCorte.PitchScale, 1.04f, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));
			}
			else if (_canalMotosierraCorte.Playing)
			{
				_canalMotosierraCorte.VolumeDb = Mathf.Lerp(_canalMotosierraCorte.VolumeDb, -32.0f, Mathf.Clamp(dt * 22.0f, 0.0f, 1.0f));
				if (_canalMotosierraCorte.VolumeDb <= -26.0f) _canalMotosierraCorte.Stop();
			}
		}

		// 4. Carrete tensándose durante el jalón aéreo del Grapple Gun (grapple_reel_loop.wav, igual que grapple_gun_weapon.gd)
		if (_canalGrappleReel != null && _sfxGrappleReel != null)
		{
			if (grappleJalando)
			{
				if (!_canalGrappleReel.Playing)
				{
					_canalGrappleReel.VolumeDb = -3.5f;
					_canalGrappleReel.PitchScale = 0.95f;
					_canalGrappleReel.Play();
				}
				_canalGrappleReel.PitchScale = Mathf.Lerp(0.95f, 1.32f, Mathf.Clamp(grappleElapsed * 2.0f, 0.0f, 1.0f));
			}
			else if (_canalGrappleReel.Playing)
			{
				_canalGrappleReel.Stop();
			}
		}
	}
	public void ReproducirRpgLanzar() => Reproducir(_sfxRpgLanzar, -1.5f, (float)GD.RandRange(0.95, 1.05));
	public void ReproducirLanzarGranada() => Reproducir(_sfxLanzarGranada, -6.5f, (float)GD.RandRange(0.94, 1.06));
	public void ReproducirGranada(float escalaDist = 1.0f, float escalaPotencia = 1.0f)
	{
		float boostDb = Mathf.Clamp((escalaPotencia - 1.0f) * 2.5f, 0.0f, 3.5f);
		float vol = Mathf.Lerp(-14.0f, -0.5f, Mathf.Clamp(escalaDist, 0.0f, 1.0f)) + boostDb;
		float pitch = Mathf.Clamp((float)GD.RandRange(0.92, 1.06) / Mathf.Pow(Mathf.Max(1.0f, escalaPotencia), 0.14f), 0.65f, 1.12f);
		Reproducir(_sfxGranada, vol, pitch);
	}
	public void ReproducirExplosion(float escalaDist = 1.0f, float escalaPotencia = 1.0f)
	{
		float boostDb = Mathf.Clamp((escalaPotencia - 1.0f) * 2.6f, 0.0f, 4.0f);
		float vol = Mathf.Lerp(-15.5f, -1.0f, Mathf.Clamp(escalaDist, 0.0f, 1.0f)) + boostDb;
		float pitch = Mathf.Clamp((float)GD.RandRange(0.86, 1.05) / Mathf.Pow(Mathf.Max(1.0f, escalaPotencia), 0.16f), 0.58f, 1.10f);
		Reproducir(_sfxExplosion, vol, pitch);
	}
	public void ReproducirExplosionColosal(float escalaDist = 1.0f, float desdeSeg = 0.0f)
	{
		float d = Mathf.Clamp(escalaDist, 0.0f, 1.0f);
		float vol = Mathf.Lerp(-7.0f, 1.5f, d);
		Reproducir(_sfxExplosionColosal, vol, 1.0f, desdeSeg);
	}
	private ulong _ultimoGritoPanicoMs = 0;

	public void ReproducirPanicoMultitud(float escalaDist = 1.0f, Vector3? posMundo = null)
	{
		AudioStream clip = _sfxPanicoVariantes.Count > 0
			? _sfxPanicoVariantes[(int)(GD.Randi() % (uint)_sfxPanicoVariantes.Count)]
			: _sfxPanicoMultitud;
		if (clip == null) return;
		ulong ahoraMs = Time.GetTicksMsec();
		if (ahoraMs - _ultimoGritoPanicoMs < 2100) return;
		_ultimoGritoPanicoMs = ahoraMs;
		float d = Mathf.Clamp(escalaDist, 0.0f, 1.0f);
		if (d <= 0.05f) return;
		// Reproducir UNA sola vez con volumen nítido y audible (espacializado en 3D si hay posición)
		if (posMundo.HasValue && _canales3D != null && _canales3D.Length > 0)
		{
			Reproducir3D(clip, posMundo.Value, Mathf.Lerp(-9.5f, 0.5f, d), (float)GD.RandRange(0.96, 1.04), unitSize: 28.0f, maxDist: 260.0f);
		}
		else
		{
			Reproducir(clip, Mathf.Lerp(-10.0f, -0.5f, d), (float)GD.RandRange(0.96, 1.04));
		}
	}
	public void ReproducirImpacto() => Reproducir(_sfxImpacto, -10.5f, (float)GD.RandRange(0.85, 1.25));
	public void ReproducirSwingMelee(bool esPalanca, Vector3? posMundo = null)
	{
		var clip = esPalanca ? _sfxSwingPalanca : _sfxSwingCuchillo;
		if (clip == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 35.0f, distRef: 6.0f);
		if (d <= 0.01f) return;
		Reproducir(clip, Mathf.Lerp(-24.0f, esPalanca ? -3.8f : -5.2f, d), (float)GD.RandRange(0.92, 1.10));
	}
	public void ReproducirImpactoMelee(bool esPalanca, bool esMetal, Vector3? posMundo = null)
	{
		var clip = (esPalanca || esMetal) ? _sfxImpactoPalancaMetal : _sfxImpactoCuchillo;
		if (clip == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		float pitch = esPalanca
			? (esMetal ? (float)GD.RandRange(0.94, 1.08) : (float)GD.RandRange(0.70, 0.84))
			: (esMetal ? (float)GD.RandRange(1.38, 1.62) : (float)GD.RandRange(0.92, 1.12));
		Reproducir(clip, Mathf.Lerp(-24.0f, esPalanca ? -2.2f : -4.2f, d), pitch);
	}
	public void ReproducirDerrumbe(float escalaDist = 1.0f)
	{
		float d = Mathf.Clamp(escalaDist, 0.0f, 1.0f);
		if (d <= 0.08f) return;
		float vol = d < 0.30f
			? Mathf.Lerp(-30.0f, -13.0f, (d - 0.08f) / 0.22f)
			: Mathf.Lerp(-13.0f, -2.5f, (d - 0.30f) / 0.70f);
		Reproducir(_sfxDerrumbe, vol, (float)GD.RandRange(0.85, 1.02));
	}
	public void ReproducirPuenteCruje(bool esMadera, Vector3? posMundo = null)
	{
		var clip = esMadera ? _sfxFrancoTablaCruje : _sfxFrancoAndamioCruje;
		if (clip == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 50.0f, distRef: 10.0f);
		if (d <= 0.01f) return;
		Reproducir(clip, Mathf.Lerp(-22.0f, -1.5f, d), (float)GD.RandRange(0.94, 1.08));
	}
	public void ReproducirPuenteColapsa(bool esMadera, Vector3? posMundo = null)
	{
		var clip = esMadera ? _sfxFrancoTablaRompe : _sfxFrancoAndamioColapsa;
		if (clip == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 75.0f, distRef: 14.0f);
		if (d <= 0.01f) return;
		Reproducir(clip, Mathf.Lerp(-22.0f, -0.5f, d), (float)GD.RandRange(0.92, 1.06));
	}
	public void ReproducirC4Beep() => Reproducir(_sfxC4Beep, -8.0f, 1.0f);
	public void ReproducirDisparoEnemigo(float escalaDist = 1.0f) =>
		Reproducir(_sfxEnemigoDisparo, Mathf.Lerp(-22.0f, -8.0f, Mathf.Clamp(escalaDist, 0.0f, 1.0f)), (float)GD.RandRange(0.88, 1.12));
	public void ReproducirDanoJugador() => Reproducir(_sfxDanoJugador, -4.0f, (float)GD.RandRange(0.92, 1.08));
	public void ReproducirBaja(bool headshot) => Reproducir(_sfxBaja, -5.5f, headshot ? 1.35f : 1.0f);
	public void ReproducirRecarga() => ReproducirRecargaArma(0);
	public void ReproducirPickup() => Reproducir(_sfxPickup, -6.0f, 1.0f);
	public void ReproducirOleada() => Reproducir(_sfxOleada, -5.0f, 1.0f);

	public void ActualizarAudioDron(bool enDron, float intensidadMovimiento)
	{
		if (_canalDron == null || _sfxDron == null) return;
		if (!enDron)
		{
			if (_canalDron.Playing) _canalDron.Stop();
			return;
		}
		if (!_canalDron.Playing)
		{
			_canalDron.Play();
		}
		float t = Mathf.Clamp(intensidadMovimiento, 0.0f, 1.0f);
		_canalDron.VolumeDb = Mathf.Lerp(-10.5f, -5.5f, t);
		_canalDron.PitchScale = Mathf.Lerp(0.96f, 1.12f, t);
	}

	private float CalcularFactorDistancia(Vector3? posMundo, float distMax, float distRef = 12.0f)
	{
		if (!posMundo.HasValue) return 1.0f;
		var cam = GetViewport()?.GetCamera3D();
		if (cam == null || !IsInstanceValid(cam)) return 1.0f;
		float dist = cam.GlobalPosition.DistanceTo(posMundo.Value);
		if (dist >= distMax) return 0.0f;
		if (dist <= distRef) return 1.0f;
		float t = 1.0f - (dist - distRef) / Mathf.Max(1.0f, distMax - distRef);
		return t * t;
	}

	public void ReproducirDisparoTanque(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 185.0f, distRef: 22.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxCanonTanque, Mathf.Lerp(-26.0f, -0.5f, d), (float)GD.RandRange(0.94, 1.04));
	}
	public void ReproducirAplastamientoTanque(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 85.0f, distRef: 12.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxChoqueTanque, Mathf.Lerp(-26.0f, -3.5f, d), (float)GD.RandRange(0.90, 1.08));
	}
	public void ReproducirChoqueVehiculo(float intensidad, Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 78.0f, distRef: 10.0f);
		if (d <= 0.01f) return;
		float inten = Mathf.Clamp(intensidad, 0.15f, 1.0f);
		float vol = Mathf.Lerp(-24.0f, Mathf.Lerp(-8.0f, -1.2f, inten), d);
		float pitch = Mathf.Lerp(1.16f, 0.78f, inten) * (float)GD.RandRange(0.94, 1.06);
		Reproducir(_sfxChoqueVehiculo, vol, pitch);
		if (inten >= 0.62f && _sfxVidrioRoto != null)
		{
			Reproducir(_sfxVidrioRoto, Mathf.Lerp(-22.0f, -6.5f, d * inten), (float)GD.RandRange(0.92, 1.12));
		}
	}
	public void ReproducirReventonCaucho(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 65.0f, distRef: 10.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxReventonCaucho, Mathf.Lerp(-22.0f, -2.5f, d), (float)GD.RandRange(0.92, 1.08));
	}
	public void ReproducirSalpicaduraAgua(float intensidad, Vector3? posMundo = null)
	{
		if (_sfxChapoteoPie == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 52.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		float inten = Mathf.Clamp(intensidad, 0.2f, 1.0f);
		float vol = Mathf.Lerp(-24.0f, Mathf.Lerp(-12.5f, -4.5f, inten), d);
		float pitch = Mathf.Lerp(0.88f, 1.24f, inten) * (float)GD.RandRange(0.92, 1.08);
		Reproducir(_sfxChapoteoPie, vol, pitch);
	}
	public override void _Process(double delta)
	{
		if (_colaDiferida.Count == 0) return;
		float dt = (float)delta;
		for (int i = _colaDiferida.Count - 1; i >= 0; i--)
		{
			var item = _colaDiferida[i];
			item.Retraso -= dt;
			if (item.Retraso <= 0.0f)
			{
				_colaDiferida.RemoveAt(i);
				if (item.Pos3D.HasValue)
					Reproducir3D(item.Stream, item.Pos3D.Value, item.VolDb, item.Pitch, item.UnitSize, item.MaxDist);
				else
					Reproducir(item.Stream, item.VolDb, item.Pitch);
			}
			else
			{
				_colaDiferida[i] = item;
			}
		}
	}

	private void Reproducir3D(AudioStream stream, Vector3 posMundo, float volDb, float pitch, float unitSize = 16.0f, float maxDist = 110.0f)
	{
		if (stream == null || _canales3D == null || _canales3D.Length == 0) return;
		var p = _canales3D[_canal3DActual];
		_canal3DActual = (_canal3DActual + 1) % _canales3D.Length;
		p.UnitSize = unitSize;
		p.MaxDistance = maxDist;
		p.GlobalPosition = posMundo;
		p.Stream = stream;
		p.VolumeDb = volDb;
		p.PitchScale = pitch;
		p.Play();
	}

	private void EncolarDiferido(float retrasoSeg, AudioStream stream, float volDb, float pitch, Vector3? pos3D = null, float unitSize = 14.0f, float maxDist = 80.0f)
	{
		if (stream == null) return;
		if (retrasoSeg <= 0.005f)
		{
			if (pos3D.HasValue) Reproducir3D(stream, pos3D.Value, volDb, pitch, unitSize, maxDist);
			else Reproducir(stream, volDb, pitch);
			return;
		}
		if (_colaDiferida.Count >= 24) _colaDiferida.RemoveAt(0);
		_colaDiferida.Add(new SfxDiferido
		{
			Retraso = retrasoSeg,
			Stream = stream,
			VolDb = volDb,
			Pitch = pitch,
			Pos3D = pos3D,
			UnitSize = unitSize,
			MaxDist = maxDist
		});
	}

	public void ReproducirPuertaCarro(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxPuertaCarro ?? _sfxPuertaMetal, Mathf.Lerp(-22.0f, -2.5f, d), (float)GD.RandRange(0.95, 1.05));
	}

	public void ReproducirGolpeNpcSuelo(Vector3? posMundo = null, float retrasoSeg = 0.0f)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		float vol = Mathf.Lerp(-22.0f, -2.0f, d);
		float pitch = (float)GD.RandRange(0.92, 1.08);
		EncolarDiferido(retrasoSeg, _sfxGolpeNpcSuelo ?? _sfxDanoJugador, vol, pitch);
	}

	public void ReproducirArranqueCarro(Vector3? posMundo = null, bool esBus = false, float retrasoSeg = 0.34f)
	{
		if (_sfxArranqueCarro == null) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 52.0f, distRef: 10.0f);
		if (d <= 0.01f) return;
		float vol = Mathf.Lerp(-22.0f, esBus ? -3.0f : -4.2f, d);
		float pitch = (esBus ? 0.72f : 1.0f) * (float)GD.RandRange(0.95, 1.05);
		EncolarDiferido(retrasoSeg, _sfxArranqueCarro, vol, pitch);
	}

	public void ReproducirBocinaCarro(Vector3? posMundo = null, bool esBus = false)
	{
		if (_sfxBocinaCarro == null) return;
		float pitch = (esBus ? 0.66f : 1.0f) * (float)GD.RandRange(0.94, 1.07);
		if (posMundo.HasValue)
		{
			float d = CalcularFactorDistancia(posMundo, distMax: 95.0f, distRef: 12.0f);
			if (d <= 0.02f) return;
			Reproducir3D(_sfxBocinaCarro, posMundo.Value, esBus ? -3.0f : -5.0f, pitch, unitSize: esBus ? 18.0f : 12.0f, maxDist: 95.0f);
		}
		else
		{
			Reproducir(_sfxBocinaCarro, esBus ? -4.0f : -5.5f, pitch);
		}
	}

	public void ReproducirChirridoCauchos(float intensidad = 0.75f, Vector3? posMundo = null)
	{
		if (_sfxChirridoCauchos == null) return;
		double ahora = Time.GetTicksMsec() * 0.001;
		if (ahora - _ultChirridoSeg < 0.90) return;
		float d = CalcularFactorDistancia(posMundo, distMax: 65.0f, distRef: 10.0f);
		if (d <= 0.02f) return;
		_ultChirridoSeg = ahora;
		float inten = Mathf.Clamp(intensidad, 0.25f, 1.0f);
		float vol = Mathf.Lerp(-22.0f, Mathf.Lerp(-11.0f, -4.5f, inten), d);
		Reproducir(_sfxChirridoCauchos, vol, (float)GD.RandRange(0.92, 1.09));
	}

	public void ReproducirTrueno(float intensidad = 0.85f, float retrasoSeg = 0.45f)
	{
		AudioStream clip = _sfxTrueno ?? _sfxDerrumbe;
		if (clip == null) return;
		float inten = Mathf.Clamp(intensidad, 0.35f, 1.0f);
		float vol = Mathf.Lerp(-11.0f, -2.2f, inten);
		EncolarDiferido(retrasoSeg, clip, vol, (float)GD.RandRange(0.92, 1.06));
	}

	public void ReproducirImpactoRayo(float distMetros)
	{
		float factorDist = Mathf.Clamp(1.0f - distMetros / 135.0f, 0.18f, 1.0f);
		if (_sfxRayoImpacto != null)
		{
			float volCrack = Mathf.Lerp(-16.0f, -1.5f, factorDist);
			Reproducir(_sfxRayoImpacto, volCrack, (float)GD.RandRange(0.88, 1.14));
		}
		float retraso = Mathf.Clamp(distMetros / 340.0f, 0.06f, 0.72f);
		ReproducirTrueno(Mathf.Clamp(0.48f + factorDist * 0.52f, 0.48f, 1.0f), retraso);
	}

	public void ActualizarAudioClimaExtremo(float viento01, float granizo01, float tornadoCercania01)
	{
		float v = Mathf.Clamp(viento01, 0.0f, 1.0f);
		if (_canalVientoHuracan != null && _sfxVientoHuracan != null)
		{
			if (v <= 0.06f)
			{
				if (_canalVientoHuracan.Playing) _canalVientoHuracan.Stop();
			}
			else
			{
				if (!_canalVientoHuracan.Playing) _canalVientoHuracan.Play();
				_canalVientoHuracan.VolumeDb = Mathf.Lerp(-26.0f, -5.5f, v);
				_canalVientoHuracan.PitchScale = Mathf.Lerp(0.82f, 1.24f, v);
			}
		}

		float g = Mathf.Clamp(granizo01, 0.0f, 1.0f);
		if (_canalGranizo != null && _sfxGranizo != null)
		{
			if (g <= 0.05f)
			{
				if (_canalGranizo.Playing) _canalGranizo.Stop();
			}
			else
			{
				if (!_canalGranizo.Playing) _canalGranizo.Play();
				_canalGranizo.VolumeDb = Mathf.Lerp(-24.0f, -7.0f, g);
			}
		}

		float t = Mathf.Clamp(tornadoCercania01, 0.0f, 1.0f);
		if (_canalTornado != null && _sfxTornado != null)
		{
			if (t <= 0.04f)
			{
				if (_canalTornado.Playing) _canalTornado.Stop();
			}
			else
			{
				if (!_canalTornado.Playing) _canalTornado.Play();
				_canalTornado.VolumeDb = Mathf.Lerp(-24.0f, -2.5f, t);
				_canalTornado.PitchScale = Mathf.Lerp(0.86f, 1.16f, t);
			}
		}
	}

	public void ActualizarAudioDesastres(float sirena01, float sismo01, float fuego01, float eclipse01)
	{
		void SetLoop(AudioStreamPlayer canal, AudioStream st, float val, float minDb, float maxDb)
		{
			if (canal == null || st == null) return;
			float v = Mathf.Clamp(val, 0.0f, 1.0f);
			if (v <= 0.04f)
			{
				if (canal.Playing) canal.Stop();
			}
			else
			{
				if (!canal.Playing) canal.Play();
				canal.VolumeDb = Mathf.Lerp(minDb, maxDb, v);
			}
		}
		SetLoop(_canalSirenaDesastre, _sfxDesastreSirena, sirena01, -20.0f, -3.5f);
		SetLoop(_canalTerremotoDesastre, _sfxDesastreTerremoto, sismo01, -22.0f, -1.5f);
		SetLoop(_canalIncendioDesastre, _sfxDesastreIncendio, fuego01, -22.0f, -5.5f);
		SetLoop(_canalEclipseDesastre, _sfxDesastreEclipse, eclipse01, -24.0f, -5.0f);
	}

	/// <summary>
	/// Candado exclusivo de radio: impide al 100% que dos voces hablen a la vez cuando la radio de misión tiene prioridad.
	/// </summary>
	public bool BloquearVozDesastrePorMision { get; set; } = false;

	public void DetenerVozDesastre()
	{
		if (_canalVozDesastre != null && _canalVozDesastre.Playing)
		{
			_canalVozDesastre.Stop();
		}
	}

	public float ReproducirVozDesastre(TipoVozDesastre tipo)
	{
		if (_canalVozDesastre == null || BloquearVozDesastrePorMision) return 0.0f;
		AudioStream clip = tipo switch
		{
			TipoVozDesastre.Meteorito => _sfxVozMeteorito,
			TipoVozDesastre.ImpactoInminente => _sfxVozImpactoInminente,
			TipoVozDesastre.Terremoto => _sfxVozTerremoto,
			TipoVozDesastre.Incendios => _sfxVozIncendios,
			TipoVozDesastre.Eclipse => _sfxVozEclipse,
			TipoVozDesastre.RadioMeteoritoImpacto => _sfxRadioMeteoritoImpacto,
			TipoVozDesastre.RadioMeteoritoOleada => _sfxRadioMeteoritoOleada,
			TipoVozDesastre.RadioBajas1 => _sfxRadioBajas1,
			TipoVozDesastre.RadioBajas2 => _sfxRadioBajas2,
			TipoVozDesastre.RadioRutas1 => _sfxRadioRutas1,
			TipoVozDesastre.RadioRutas2 => _sfxRadioRutas2,
			TipoVozDesastre.RadioSituacion1 => _sfxRadioSituacion1,
			TipoVozDesastre.RadioSituacion2 => _sfxRadioSituacion2,
			TipoVozDesastre.RadioTornado => _sfxRadioTornado,
			TipoVozDesastre.RadioTerremotoReplicas => _sfxRadioTerremotoReplicas,
			TipoVozDesastre.RadioIncendiosHumo => _sfxRadioIncendiosHumo,
			TipoVozDesastre.RadioHuracan => _sfxRadioHuracan,
			TipoVozDesastre.RadioHumano1 => _sfxRadioHumano1,
			TipoVozDesastre.RadioHumano2 => _sfxRadioHumano2,
			TipoVozDesastre.RadioHumano3 => _sfxRadioHumano3,
			TipoVozDesastre.RadioHumano4 => _sfxRadioHumano4,
			_ => null
		};
		if (clip == null) return 0.0f;
		_canalVozDesastre.Stop();
		_canalVozDesastre.Stream = clip;
		_canalVozDesastre.VolumeDb = 0.5f;
		_canalVozDesastre.Play();
		return (float)clip.GetLength();
	}

	public void ReproducirGrietaTierra() => Reproducir(_sfxDesastreGrieta, -1.0f, (float)GD.RandRange(0.92, 1.06));
	public void ReproducirMeteoritoCaida() => Reproducir(_sfxDesastreMeteoritoCaida, -0.5f, 1.0f);
	public void ReproducirMeteoritoImpacto() => Reproducir(_sfxDesastreMeteoritoImpacto, 1.8f, 1.0f);

	public void ReproducirTransformadorArco(float distMetros)
	{
		float f = Mathf.Clamp(1.0f - distMetros / 140.0f, 0.15f, 1.0f);
		Reproducir(_sfxDesastreTransformador, Mathf.Lerp(-16.0f, -0.5f, f), (float)GD.RandRange(0.90, 1.12));
	}

	public void ReproducirCaosMultitudDesastre(Vector3 posMundo)
	{
		var clip = GD.Randf() < 0.5f ? _sfxDesastreCaos1 : _sfxDesastreCaos2;
		if (clip == null) return;
		if (_canales3D != null && _canales3D.Length > 0)
		{
			Reproducir3D(clip, posMundo, -2.5f, (float)GD.RandRange(0.94, 1.06), unitSize: 32.0f, maxDist: 240.0f);
		}
		else
		{
			Reproducir(clip, -4.5f, (float)GD.RandRange(0.94, 1.06));
		}
	}

	public void ActualizarAudioTraficoCalle3D(
		System.Collections.Generic.IReadOnlyList<(Vector3 Pos, float VelNorm)> autosCercanos,
		bool busActivoEnCalle,
		Vector3 posBus,
		float velNormBus)
	{
		if (_canalesTrafico3D != null && _sfxCarroCalle != null)
		{
			int count = autosCercanos != null ? Math.Min(autosCercanos.Count, _canalesTrafico3D.Length) : 0;
			for (int i = 0; i < _canalesTrafico3D.Length; i++)
			{
				var p = _canalesTrafico3D[i];
				if (p == null) continue;
				if (i < count)
				{
					var (pos, vNorm) = autosCercanos[i];
					float v = Mathf.Clamp(vNorm, 0.0f, 1.0f);
					p.GlobalPosition = pos;
					p.VolumeDb = Mathf.Lerp(-18.5f, -4.5f, Mathf.Clamp(v * 0.85f + 0.18f, 0.0f, 1.0f));
					p.PitchScale = Mathf.Lerp(0.84f, 1.26f, v);
					if (!p.Playing) p.Play((float)GD.RandRange(0.0, 4.2));
				}
				else if (p.Playing)
				{
					p.Stop();
				}
			}
		}

		if (_canalBus3D != null && _sfxMotorBus != null)
		{
			if (busActivoEnCalle)
			{
				float vb = Mathf.Clamp(velNormBus, 0.0f, 1.0f);
				_canalBus3D.GlobalPosition = posBus;
				_canalBus3D.VolumeDb = Mathf.Lerp(-12.5f, -3.5f, Mathf.Clamp(vb * 0.80f + 0.25f, 0.0f, 1.0f));
				_canalBus3D.PitchScale = Mathf.Lerp(0.86f, 1.24f, vb);
				if (!_canalBus3D.Playing) _canalBus3D.Play();
			}
			else if (_canalBus3D.Playing)
			{
				_canalBus3D.Stop();
			}
		}
	}

	public void ActualizarAudioVehiculoUrbano(bool conduciendo, bool esBus, float velNorm, bool acelerando)
	{
		var activo = esBus ? _canalMotorBus : _canalMotorAuto;
		var inactivo = esBus ? _canalMotorAuto : _canalMotorBus;
		if (inactivo != null && inactivo.Playing) inactivo.Stop();
		if (activo == null || activo.Stream == null) return;
		if (!conduciendo)
		{
			if (activo.Playing) activo.Stop();
			return;
		}
		if (!activo.Playing) activo.Play();
		float v = Mathf.Clamp(velNorm, 0.0f, 1.0f);
		float carga = acelerando ? Mathf.Clamp(v * 0.80f + 0.28f, 0.0f, 1.0f) : v * 0.62f;
		activo.VolumeDb = Mathf.Lerp(esBus ? -13.5f : -15.0f, esBus ? -3.5f : -4.8f, carga);
		activo.PitchScale = Mathf.Lerp(esBus ? 0.86f : 0.88f, esBus ? 1.32f : 1.52f, v);
	}

	public void ActualizarAudioAmbienteCiudad(float horaDecimal, float intensidadLluvia, bool silenciarGrillosMision = false)
	{
		float h = Mathf.PosMod(horaDecimal, 24.0f);

		// 1. Ambiente urbano distante de Maracay (solo tráfico lejano y brisa, SIN aves):
		//    activo de día (07:00-19:00), baja al anochecer (19:00-22:30) y queda muy suave de madrugada.
		if (_canalCiudadTrafico != null && _canalCiudadTrafico.Stream != null)
		{
			if (!_canalCiudadTrafico.Playing) _canalCiudadTrafico.Play();
			float actividadCiudad;
			if (h >= 7.0f && h <= 19.0f)
			{
				actividadCiudad = 1.0f;
			}
			else if (h > 19.0f && h < 22.5f)
			{
				actividadCiudad = Mathf.Lerp(1.0f, 0.28f, (h - 19.0f) / 3.5f);
			}
			else if (h >= 5.5f && h < 7.0f)
			{
				actividadCiudad = Mathf.Lerp(0.22f, 1.0f, (h - 5.5f) / 1.5f);
			}
			else
			{
				actividadCiudad = 0.22f;
			}
			float atenLluvia = Mathf.Clamp(1.0f - intensidadLluvia * 0.55f, 0.30f, 1.0f);
			_canalCiudadTrafico.VolumeDb = Mathf.Lerp(-23.5f, -11.5f, actividadCiudad * atenLluvia);
		}

		// 2. Aves de la mañana ESTRICTAMENTE solo al amanecer (5:20 AM - 8:30 AM VET, curva en campana, callan si llueve)
		if (_canalAvesAmanecer != null && _canalAvesAmanecer.Stream != null)
		{
			float factorAmanecer = 0.0f;
			if (h >= 5.33f && h <= 8.50f)
			{
				float t = (h - 5.33f) / 3.17f; // 0 -> 1
				factorAmanecer = Mathf.Sin(t * Mathf.Pi);
			}
			factorAmanecer *= Mathf.Clamp(1.0f - intensidadLluvia * 1.50f, 0.0f, 1.0f);
			if (factorAmanecer <= 0.02f)
			{
				if (_canalAvesAmanecer.Playing) _canalAvesAmanecer.Stop();
			}
			else
			{
				if (!_canalAvesAmanecer.Playing) _canalAvesAmanecer.Play();
				_canalAvesAmanecer.VolumeDb = Mathf.Lerp(-25.0f, -9.5f, factorAmanecer);
			}
		}

		// 3. Ambiente nocturno tropical de Maracay (grillos/brisa nocturna suave: solo de 6:18 PM a 5:24 AM VET;
		// silenciado durante la tarde/atardecer cinemático de Misión 01 salvo que el jugador cambie el clima/hora manualmente!)
		if (_canalNocheGrillos != null && _canalNocheGrillos.Stream != null)
		{
			float factorNoche = 0.0f;
			if (!silenciarGrillosMision)
			{
				if (h >= 18.30f && h < 19.20f)
				{
					factorNoche = (h - 18.30f) / 0.90f;
				}
				else if (h >= 19.20f || h <= 4.85f)
				{
					factorNoche = 1.0f;
				}
				else if (h > 4.85f && h <= 5.40f)
				{
					factorNoche = 1.0f - (h - 4.85f) / 0.55f;
				}
			}
			factorNoche *= Mathf.Clamp(1.0f - intensidadLluvia * 1.40f, 0.0f, 1.0f);
			if (factorNoche <= 0.02f)
			{
				if (_canalNocheGrillos.Playing) _canalNocheGrillos.Stop();
			}
			else
			{
				if (!_canalNocheGrillos.Playing) _canalNocheGrillos.Play();
				_canalNocheGrillos.VolumeDb = Mathf.Lerp(-27.0f, -15.5f, factorNoche);
			}
		}
	}
	public void ReproducirAmetralladoraTanque(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 120.0f, distRef: 16.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxMgTanque, Mathf.Lerp(-26.0f, -4.2f, d), (float)GD.RandRange(0.95, 1.06));
	}
	public void ReproducirApsInterceptar() => Reproducir(_sfxImpacto, 1.5f, 1.65f);
	public void ReproducirJavelinLanzar() => Reproducir(_sfxRpgLanzar, -0.5f, 1.24f);
	public void ReproducirVidrioRoto(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 55.0f, distRef: 10.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxVidrioRoto, Mathf.Lerp(-26.0f, -5.5f, d), (float)GD.RandRange(0.90, 1.15));
	}
	public void ReproducirPuerta(bool abrir, bool esMetal, Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		Reproducir(esMetal ? _sfxPuertaMetal : _sfxPuertaMadera, Mathf.Lerp(-26.0f, -6.0f, d), abrir ? 1.06f : 0.88f);
	}
	public void ReproducirAscensorDing() => Reproducir(_sfxAscensorDing, -5.0f, 1.0f);

	/// <summary>
	/// Sonido realista de pasos a pie (step.mp3 de D:\o_s_s) adaptado al ritmo (0=Caminar, 1=Trote, 2=Correr),
	/// superficie (mojado/charco/lodo) y escaleras de concreto.
	/// </summary>
	public void ReproducirPasoPie(int nivelMarcha, int tipoSuperficie, bool enEscalera)
	{
		if (_sfxPasoPie == null) return;
		float volBase = nivelMarcha switch
		{
			2 => -6.5f,
			1 => -8.8f,
			_ => -11.0f
		};
		float pitchBase = nivelMarcha switch
		{
			2 => 1.08f,
			1 => 1.01f,
			_ => 0.94f
		};
		if (enEscalera)
		{
			pitchBase += 0.10f;
			volBase += 1.2f;
		}
		float pitchRand = pitchBase * (float)GD.RandRange(0.93, 1.07);
		Reproducir(_sfxPasoPie, volBase, pitchRand);

		// Capa sutil de chapoteo solo si pisa charco de agua, lodo o asfalto mojado (sin nubes de polvo raras)
		if (_sfxChapoteoPie != null && (tipoSuperficie == 1 || tipoSuperficie == 2 || tipoSuperficie == 4))
		{
			float volAgua = tipoSuperficie == 2 ? (volBase - 3.0f) : (tipoSuperficie == 4 ? (volBase - 5.0f) : (volBase - 9.5f));
			float pitchAgua = tipoSuperficie == 4 ? (float)GD.RandRange(0.72, 0.88) : (float)GD.RandRange(0.95, 1.18);
			Reproducir(_sfxChapoteoPie, volAgua, pitchAgua);
		}
	}

	public void ReproducirAterrizajePie(float velCaida)
	{
		float intensidad = Mathf.Clamp((velCaida - 2.0f) / 8.0f, 0.15f, 1.0f);
		bool fuerte = velCaida >= 7.6f;
		AudioStream clip = fuerte ? (_sfxParkourLandHeavy ?? _sfxPasoPie) : (_sfxParkourLandSoft ?? _sfxPasoPie);
		if (clip == null) return;
		float vol = fuerte ? Mathf.Lerp(-6.0f, -1.5f, intensidad) : Mathf.Lerp(-9.5f, -4.5f, intensidad);
		float pitch = fuerte ? (float)GD.RandRange(0.92, 1.04) : (float)GD.RandRange(0.95, 1.08);
		Reproducir(clip, vol, pitch);
	}

	public void ReproducirSaltoParkour(bool esAcrobatico = false)
	{
		if (_sfxParkourSalto != null)
		{
			Reproducir(_sfxParkourSalto, esAcrobatico ? -5.5f : -8.5f, (float)GD.RandRange(0.95, 1.08));
		}
		if (esAcrobatico && _sfxParkourFlip != null)
		{
			EncolarDiferido(0.08f, _sfxParkourFlip, -4.2f, (float)GD.RandRange(0.94, 1.08));
		}
	}

	public void ReproducirRollParkour()
	{
		if (_sfxParkourRoll != null)
		{
			Reproducir(_sfxParkourRoll, -4.8f, (float)GD.RandRange(0.94, 1.06));
		}
	}

	public void ReproducirClimbParkour()
	{
		if (_sfxParkourClimb != null)
		{
			Reproducir(_sfxParkourClimb, -5.5f, (float)GD.RandRange(0.95, 1.06));
		}
	}

	public void ReproducirGolpeEmpujeParkour()
	{
		if (_sfxParkourEmpujeGolpe == null) return;
		double ahora = Time.GetTicksMsec() * 0.001;
		if (ahora - _ultEmpujeParkourSeg < 0.55) return;
		_ultEmpujeParkourSeg = ahora;
		Reproducir(_sfxParkourEmpujeGolpe, -3.5f, (float)GD.RandRange(0.94, 1.08));
	}
	public void ReproducirChispaElectrica(Vector3? posMundo = null)
	{
		float d = CalcularFactorDistancia(posMundo, distMax: 45.0f, distRef: 8.0f);
		if (d <= 0.01f) return;
		Reproducir(_sfxChispa, Mathf.Lerp(-26.0f, -7.0f, d), (float)GD.RandRange(0.92, 1.18));
	}
	public void ReproducirSonarPulso(bool superRadar = false) => Reproducir(superRadar ? _sfxSuperRadar : _sfxSonarPulso, superRadar ? -2.0f : -4.0f, 1.0f);
	public void ReproducirSonarPing3D(Vector3 posMundo, bool esSniper = false)
	{
		if (_sfxSonarPing == null || _canales3D == null || _canales3D.Length == 0) return;
		Reproducir3D(_sfxSonarPing, posMundo, esSniper ? -1.5f : -4.0f, esSniper ? 1.38f : (float)GD.RandRange(0.96, 1.08), unitSize: 24.0f, maxDist: 260.0f);
	}
	public void ReproducirNvg(bool encender) => Reproducir(_sfxNvgOn, -5.5f, encender ? 1.0f : 0.62f);
	public void ReproducirSateliteZoom(bool subir) => Reproducir(_sfxSateliteZoom, -4.5f, subir ? 1.05f : 0.78f);
	public void ReproducirAtaqueAereo() => Reproducir(_sfxAtaqueAereo, -1.0f, (float)GD.RandRange(0.97, 1.03));
	public void ReproducirLanzamientoProyectilSatelite() => Reproducir(_sfxSateliteProyectilCaida, -2.0f, (float)GD.RandRange(0.93, 1.08));
	public void ReproducirExplosionSatelite(float escalaDist = 1.0f, float escalaPotencia = 1.0f)
	{
		float d = Mathf.Clamp(escalaDist, 0.0f, 1.0f);
		float boostDb = Mathf.Clamp((escalaPotencia - 1.0f) * 1.4f, 0.0f, 2.2f);
		float vol = Mathf.Lerp(-9.5f, 1.2f, d) + boostDb;
		float pitch = (float)GD.RandRange(0.92, 1.05);
		Reproducir(_sfxSateliteExplosion, vol, pitch);
	}

	public void ActualizarAudioTanque(bool enTanque, float velocidadNorm)
	{
		if (_canalMotorTanque == null || _sfxMotorTanque == null) return;
		if (!enTanque)
		{
			if (_canalMotorTanque.Playing) _canalMotorTanque.Stop();
			return;
		}
		if (!_canalMotorTanque.Playing)
		{
			_canalMotorTanque.Play();
		}
		float t = Mathf.Clamp(velocidadNorm, 0.0f, 1.0f);
		_canalMotorTanque.VolumeDb = Mathf.Lerp(-13.5f, -6.5f, t);
		_canalMotorTanque.PitchScale = Mathf.Lerp(0.84f, 1.48f, t);
	}

	public void ReproducirArranqueMoto(bool turbo)
	{
		Reproducir(_sfxArranqueMoto, turbo ? -0.5f : -2.2f, turbo ? 1.12f : 0.98f);
	}

	public void ActualizarAudioMoto(bool enMoto, float velocidadNorm, float esfuerzoTorque = 0.0f)
	{
		if (_canalMotorMoto == null || _sfxMotorMoto == null) return;
		if (!enMoto)
		{
			if (_canalMotorMoto.Playing) _canalMotorMoto.Stop();
			if (_canalMotorMotoFuerte != null && _canalMotorMotoFuerte.Playing) _canalMotorMotoFuerte.Stop();
			return;
		}
		if (!_canalMotorMoto.Playing)
		{
			_canalMotorMoto.Play();
		}
		if (_canalMotorMotoFuerte != null && !_canalMotorMotoFuerte.Playing)
		{
			_canalMotorMotoFuerte.Play();
		}
		float v = Mathf.Clamp(velocidadNorm, 0.0f, 1.0f);
		float t = Mathf.Clamp(Mathf.Max(v, v * 0.72f + Mathf.Clamp(esfuerzoTorque, 0.0f, 1.0f) * 0.42f), 0.0f, 1.0f);
		_canalMotorMoto.VolumeDb = Mathf.Lerp(-8.0f, 1.0f, t);
		_canalMotorMoto.PitchScale = Mathf.Lerp(0.88f, 2.22f, t);

		if (_canalMotorMotoFuerte != null)
		{
			_canalMotorMotoFuerte.VolumeDb = Mathf.Lerp(-11.0f, -0.5f, t);
			_canalMotorMotoFuerte.PitchScale = Mathf.Lerp(0.76f, 2.08f, t);
		}
	}

	public void ActualizarAudioLluvia(float intensidad)
	{
		float i = Mathf.Clamp(intensidad, 0.0f, 1.0f);
		if (_canalLluvia != null && _sfxLluvia != null)
		{
			if (i <= 0.03f)
			{
				if (_canalLluvia.Playing) _canalLluvia.Stop();
			}
			else
			{
				if (!_canalLluvia.Playing) _canalLluvia.Play();
				// Llovizna ligera domina entre 0.03 y 0.60 y cede paso suave al aguacero fuerte
				float pesoSuave = Mathf.Clamp(i / 0.50f, 0.0f, 1.0f) * Mathf.Clamp(1.22f - i * 0.62f, 0.35f, 1.0f);
				_canalLluvia.VolumeDb = Mathf.Lerp(-23.0f, -7.5f, pesoSuave);
			}
		}
		if (_canalLluviaFuerte != null && _sfxLluviaFuerte != null && _sfxLluviaFuerte != _sfxLluvia)
		{
			if (i <= 0.30f)
			{
				if (_canalLluviaFuerte.Playing) _canalLluviaFuerte.Stop();
			}
			else
			{
				if (!_canalLluviaFuerte.Playing) _canalLluviaFuerte.Play();
				float pesoFuerte = Mathf.Clamp((i - 0.30f) / 0.70f, 0.0f, 1.0f);
				_canalLluviaFuerte.VolumeDb = Mathf.Lerp(-23.0f, -4.5f, pesoFuerte);
			}
		}
	}

	private void Reproducir(AudioStream stream, float volumenDb, float pitch, float desdeSeg = 0.0f)
	{
		if (stream == null || _canales == null || _canales.Length == 0) return;
		var p = _canales[_canalActual];
		_canalActual = (_canalActual + 1) % _canales.Length;
		p.Stream = stream;
		p.VolumeDb = volumenDb;
		p.PitchScale = pitch;
		p.Play(desdeSeg);
	}

	private static AudioStreamWav CrearWav(float[] muestras)
	{
		byte[] pcm = new byte[muestras.Length * 2];
		for (int i = 0; i < muestras.Length; i++)
		{
			float s = Mathf.Clamp(muestras[i], -1.0f, 1.0f);
			short val = (short)(s * 32760.0f);
			pcm[i * 2] = (byte)(val & 0xFF);
			pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
		}
		return new AudioStreamWav
		{
			Data = pcm,
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = SampleRate,
			Stereo = false
		};
	}

	private static AudioStreamWav GenerarRifle()
	{
		int n = (int)(SampleRate * 0.14f);
		float[] s = new float[n];
		var rng = new Random(101);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.45f + noise * 0.55f;
			float env = MathF.Exp(-t * 32.0f);
			float punch = MathF.Sin(2.0f * MathF.PI * (150.0f * MathF.Exp(-t * 25.0f)) * t) * MathF.Exp(-t * 45.0f);
			s[i] = (lp * 0.85f + punch * 0.9f) * env;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarDisparoEnemigo()
	{
		int n = (int)(SampleRate * 0.12f);
		float[] s = new float[n];
		var rng = new Random(606);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.62f + noise * 0.38f;
			float env = MathF.Exp(-t * 36.0f);
			float body = MathF.Sin(2.0f * MathF.PI * 115.0f * t) * MathF.Exp(-t * 40.0f);
			s[i] = (lp * 0.75f + body * 0.65f) * env;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarRpgLanzar()
	{
		int n = (int)(SampleRate * 0.42f);
		float[] s = new float[n];
		var rng = new Random(202);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.72f + noise * 0.28f;
			float pop = MathF.Sin(2.0f * MathF.PI * 95.0f * t) * MathF.Exp(-t * 22.0f);
			float whooshEnv = MathF.Min(1.0f, t * 25.0f) * MathF.Exp(-t * 5.2f);
			s[i] = pop * 0.95f + lp * whooshEnv * 0.75f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarExplosion()
	{
		int n = (int)(SampleRate * 1.15f);
		float[] s = new float[n];
		var rng = new Random(303);
		float lp1 = 0.0f, lp2 = 0.0f;
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp1 = lp1 * 0.82f + noise * 0.18f;
			lp2 = lp2 * 0.93f + lp1 * 0.07f;

			float freq = 26.0f + 78.0f * MathF.Exp(-t * 7.5f);
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float sub = MathF.Sin(phase) * MathF.Exp(-t * 3.6f);
			float crack = noise * MathF.Exp(-t * 38.0f);
			float roar = lp2 * MathF.Exp(-t * 2.5f);

			s[i] = MathF.Tanh((sub * 1.3f + roar * 2.2f + crack * 0.8f) * 0.95f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarExplosionColosal()
	{
		// Detonación catastrófica de tanques subterráneos de combustible (3.8 s):
		// 1) Estallido supersónico + chasquido metálico de la estructura arrancada
		// 2) Sub-bajo sísmico 92 Hz -> 20 Hz que retumba en todo el sector
		// 3) Ruptura secundaria de cisternas + rugido prolongado de bola de fuego y eco urbano
		int n = (int)(SampleRate * 3.80f);
		float[] s = new float[n];
		var rng = new Random(30399);
		float lp1 = 0.0f, lp2 = 0.0f, lp3 = 0.0f;
		float phaseSub = 0.0f;
		float phaseSub2 = 0.0f;
		float phaseMetal = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp1 = lp1 * 0.78f + noise * 0.22f;
			lp2 = lp2 * 0.92f + lp1 * 0.08f;
			lp3 = lp3 * 0.975f + lp2 * 0.025f;

			// 1. Sub-bajo sísmico principal (golpe inicial + barrido profundo 92->20 Hz)
			float freq1 = 20.0f + 72.0f * MathF.Exp(-t * 3.4f);
			phaseSub += 2.0f * MathF.PI * freq1 / SampleRate;
			float sub1 = MathF.Sin(phaseSub) * MathF.Exp(-t * 1.35f);

			// 2. Segunda onda de ruptura de cisterna subterránea a los 0.18s
			float t2 = MathF.Max(0.0f, t - 0.18f);
			float env2 = t >= 0.18f ? MathF.Min(1.0f, t2 * 35.0f) * MathF.Exp(-t2 * 1.15f) : 0.0f;
			float freq2 = 24.0f + 46.0f * MathF.Exp(-t2 * 4.5f);
			phaseSub2 += 2.0f * MathF.PI * freq2 / SampleRate;
			float sub2 = MathF.Sin(phaseSub2) * env2;

			// 3. Choque supersónico inicial + desgarro metálico del techo/columnas
			float snap = noise * MathF.Exp(-t * 24.0f) * 1.45f;
			phaseMetal += 2.0f * MathF.PI * (240.0f + 160.0f * lp1) / SampleRate;
			float metalShear = MathF.Sin(phaseMetal) * MathF.Exp(-MathF.Max(0.0f, t - 0.04f) * 4.2f) * 0.42f;

			// 4. Rugido de bola de fuego de combustible + eco urbano prolongado
			float pulseFuego = 0.72f + 0.28f * MathF.Sin(2.0f * MathF.PI * 5.2f * t + lp2 * 4.0f);
			float fuegoRoar = lp2 * MathF.Min(1.0f, t * 14.0f) * MathF.Exp(-t * 0.85f) * 2.65f * pulseFuego;
			float ecoUrbano = lp3 * MathF.Min(1.0f, MathF.Max(0.0f, t - 0.35f) * 3.5f) * MathF.Exp(-MathF.Max(0.0f, t - 0.35f) * 0.78f) * 3.4f;

			// Fade-out limpio al final
			float tailFade = t > 3.25f ? MathF.Max(0.0f, 1.0f - (t - 3.25f) / 0.55f) : 1.0f;
			float mix = (sub1 * 1.65f + sub2 * 1.25f + snap + metalShear + fuegoRoar + ecoUrbano) * tailFade;
			s[i] = MathF.Tanh(mix * 1.05f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarImpactoLadrillo()
	{
		int n = (int)(SampleRate * 0.08f);
		float[] s = new float[n];
		var rng = new Random(404);
		float hpPrev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float hp = noise - hpPrev * 0.65f;
			hpPrev = noise;
			float env = MathF.Exp(-t * 55.0f);
			s[i] = hp * env * 0.85f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarDerrumbe()
	{
		int n = (int)(SampleRate * 1.55f);
		float[] s = new float[n];
		var rng = new Random(505);
		float lp = 0.0f, lp2 = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.88f + noise * 0.12f;
			lp2 = lp2 * 0.94f + lp * 0.06f;

			float pulso = 0.65f + 0.35f * MathF.Sin(2.0f * MathF.PI * 6.5f * t + MathF.Sin(t * 14.0f));
			float env = MathF.Min(1.0f, t * 8.0f) * MathF.Exp(-MathF.Max(0.0f, t - 0.35f) * 2.1f);
			float crujido = (MathF.Abs(noise) > 0.92f ? noise * 0.4f : 0.0f) * env;
			s[i] = MathF.Tanh((lp2 * 3.0f * pulso + crujido) * env);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarBeepC4()
	{
		int n = (int)(SampleRate * 0.11f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float env = MathF.Exp(-t * 18.0f);
			s[i] = MathF.Sin(2.0f * MathF.PI * 1680.0f * t) * env * 0.55f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarLanzarGranada()
	{
		int n = (int)(SampleRate * 0.14f);
		float[] s = new float[n];
		var rng = new Random(909);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.65f + noise * 0.35f;
			float pin = MathF.Sin(2.0f * MathF.PI * 2400.0f * t) * MathF.Exp(-t * 65.0f);
			float whoosh = lp * MathF.Min(1.0f, t * 30.0f) * MathF.Exp(-t * 18.0f);
			s[i] = pin * 0.40f + whoosh * 0.70f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarDanoJugador()
	{
		int n = (int)(SampleRate * 0.18f);
		float[] s = new float[n];
		var rng = new Random(707);
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float thump = MathF.Sin(2.0f * MathF.PI * (75.0f * MathF.Exp(-t * 10.0f)) * t);
			float n1 = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
			s[i] = (thump * 0.9f + n1) * MathF.Exp(-t * 18.0f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarConfirmacionBaja()
	{
		int n = (int)(SampleRate * 0.16f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float freq = t < 0.06f ? 880.0f : 1320.0f;
			float env = MathF.Exp(-t * 16.0f);
			s[i] = MathF.Sin(2.0f * MathF.PI * freq * t) * env * 0.50f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarRecarga()
	{
		int n = (int)(SampleRate * 0.25f);
		float[] s = new float[n];
		var rng = new Random(808);
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float click1 = MathF.Exp(-MathF.Pow((t - 0.03f) / 0.012f, 2.0f));
			float click2 = MathF.Exp(-MathF.Pow((t - 0.16f) / 0.014f, 2.0f));
			float metallic = MathF.Sin(2.0f * MathF.PI * 920.0f * t) * 0.4f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.6f;
			s[i] = metallic * (click1 * 0.65f + click2 * 0.85f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarPickup()
	{
		int n = (int)(SampleRate * 0.22f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float freq = t < 0.09f ? 620.0f : 930.0f;
			s[i] = MathF.Sin(2.0f * MathF.PI * freq * t) * MathF.Exp(-t * 11.0f) * 0.48f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarOleada()
	{
		int n = (int)(SampleRate * 0.65f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float env = MathF.Min(1.0f, t * 12.0f) * MathF.Exp(-MathF.Max(0.0f, t - 0.25f) * 3.8f);
			float horn = MathF.Sin(2.0f * MathF.PI * 220.0f * t) * 0.55f
				+ MathF.Sin(2.0f * MathF.PI * 330.0f * t) * 0.35f
				+ MathF.Sin(2.0f * MathF.PI * 440.0f * t) * 0.18f;
			s[i] = MathF.Tanh(horn * env * 1.1f) * 0.65f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarDisparoTanque()
	{
		int n = (int)(SampleRate * 0.92f);
		float[] s = new float[n];
		var rng = new Random(1250);
		float lp1 = 0.0f, lp2 = 0.0f;
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp1 = lp1 * 0.78f + noise * 0.22f;
			lp2 = lp2 * 0.92f + lp1 * 0.08f;

			float freq = 34.0f + 135.0f * MathF.Exp(-t * 14.0f);
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float thump = MathF.Sin(phase) * MathF.Exp(-t * 4.8f);
			float crack = noise * MathF.Exp(-t * 42.0f);
			float breech = MathF.Sin(2.0f * MathF.PI * 520.0f * t) * MathF.Exp(-MathF.Pow((t - 0.14f) / 0.025f, 2.0f)) * 0.25f;
			s[i] = MathF.Tanh((thump * 1.55f + lp2 * 2.1f * MathF.Exp(-t * 3.1f) + crack * 0.95f + breech) * 1.05f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarAmetralladoraTanque()
	{
		int n = (int)(SampleRate * 0.11f);
		float[] s = new float[n];
		var rng = new Random(1270);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.56f + noise * 0.44f;
			float env = MathF.Exp(-t * 34.0f);
			float punch = MathF.Sin(2.0f * MathF.PI * (110.0f * MathF.Exp(-t * 22.0f)) * t) * MathF.Exp(-t * 42.0f);
			s[i] = MathF.Tanh((lp * 0.95f + punch * 1.15f) * env);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarMotorTanque()
	{
		int n = SampleRate;
		float[] s = new float[n];
		var rng = new Random(7200);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.88f + noise * 0.12f;
			float rumble = MathF.Sin(2.0f * MathF.PI * 36.0f * t) * 0.45f
				+ MathF.Sin(2.0f * MathF.PI * 54.0f * t) * 0.30f
				+ MathF.Sin(2.0f * MathF.PI * 72.0f * t) * 0.18f;
			s[i] = MathF.Tanh((rumble + lp * 0.55f) * 0.72f);
		}
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarMotorMotoFuerte()
	{
		// Motor deportivo de alta cilindrada: loop perfecto en múltiplos de 28 Hz (1 segundo exacto)
		int n = SampleRate;
		float[] s = new float[n];
		var rng = new Random(6500);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.80f + noise * 0.20f;

			// Pulso de combustión 4 tiempos (bombo profundo del escape)
			float pulso = 0.56f + 0.44f * MathF.Pow(MathF.Sin(MathF.PI * 28.0f * t), 2.0f);
			float escape = MathF.Sin(2.0f * MathF.PI * 28.0f * t) * 0.26f
				+ MathF.Sin(2.0f * MathF.PI * 56.0f * t) * 0.62f
				+ MathF.Sin(2.0f * MathF.PI * 112.0f * t) * 0.50f
				+ MathF.Sin(2.0f * MathF.PI * 168.0f * t) * 0.34f
				+ MathF.Sin(2.0f * MathF.PI * 224.0f * t) * 0.20f;

			s[i] = MathF.Tanh((escape * pulso + lp * 0.38f) * 1.48f) * 0.90f;
		}
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarArranqueMoto()
	{
		int n = (int)(SampleRate * 0.68f);
		float[] s = new float[n];
		var rng = new Random(9910);
		float phase = 0.0f;
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.58f + noise * 0.42f;
			float chirp = noise - lp;

			// Acelerón rápido con subida de RPM al soltar embrague
			float env = MathF.Min(1.0f, t * 28.0f) * MathF.Exp(-MathF.Max(0.0f, t - 0.14f) * 3.8f);
			float rpmFreq = 58.0f + 165.0f * (1.0f - MathF.Exp(-t * 6.5f));
			phase += 2.0f * MathF.PI * rpmFreq / SampleRate;
			float roar = MathF.Sin(phase) * 0.78f + MathF.Sin(phase * 2.0f) * 0.52f + MathF.Sin(phase * 3.0f) * 0.32f;
			float tireGrip = chirp * MathF.Exp(-t * 11.5f) * 0.36f;

			s[i] = MathF.Tanh((roar * 1.35f + lp * 0.35f + tireGrip) * env * 1.25f) * 0.92f;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarLluvia()
	{
		int n = SampleRate * 2;
		float[] s = new float[n];
		var rng = new Random(9090);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.72f + noise * 0.28f;
			s[i] = lp * 0.45f;
		}
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarVientoHuracan()
	{
		int n = SampleRate * 3;
		float[] s = new float[n];
		var rng = new Random(9191);
		float lp1 = 0.0f;
		float lp2 = 0.0f;
		float faseAullido = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp1 = lp1 * 0.94f + noise * 0.06f;
			lp2 = lp2 * 0.82f + (noise - lp1) * 0.18f;
			float mod = 0.65f + 0.35f * MathF.Sin(2.0f * MathF.PI * t / 3.0f);
			float freq = 185.0f + 75.0f * MathF.Sin(2.0f * MathF.PI * t / 3.0f);
			faseAullido += 2.0f * MathF.PI * freq / SampleRate;
			float aullido = MathF.Sin(faseAullido) * 0.14f * mod;
			s[i] = MathF.Tanh((lp1 * 2.6f + lp2 * 1.15f + aullido) * mod * 0.85f);
		}
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarRugidoTornado()
	{
		int n = SampleRate * 3;
		float[] s = new float[n];
		var rng = new Random(9292);
		float lp = 0.0f;
		float sub = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.965f + noise * 0.035f;
			sub = sub * 0.985f + lp * 0.015f;
			float pulso = 0.82f + 0.18f * MathF.Sin(2.0f * MathF.PI * 2.0f * t / 3.0f);
			float tren = MathF.Sin(2.0f * MathF.PI * 52.0f * t) * 0.24f + MathF.Sin(2.0f * MathF.PI * 84.0f * t) * 0.14f;
			s[i] = MathF.Tanh((sub * 5.8f + lp * 2.2f + tren) * pulso * 0.88f);
		}
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarGranizoLoop()
	{
		int n = SampleRate * 2;
		float[] s = new float[n];
		var rng = new Random(9393);
		// Sembrar 95 impactos rápidos de piedras de granizo cristalinas
		for (int g = 0; g < 95; g++)
		{
			int ini = rng.Next(0, n - 400);
			float amp = 0.28f + (float)rng.NextDouble() * 0.42f;
			float freq = 1400.0f + (float)rng.NextDouble() * 2400.0f;
			for (int k = 0; k < 340 && ini + k < n; k++)
			{
				float tk = k / (float)SampleRate;
				float env = MathF.Exp(-tk * 125.0f);
				float click = ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.55f + MathF.Sin(2.0f * MathF.PI * freq * tk) * 0.45f) * env * amp;
				s[ini + k] += click;
			}
		}
		for (int i = 0; i < n; i++) s[i] = MathF.Tanh(s[i] * 0.92f);
		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n;
		return wav;
	}

	private static AudioStreamWav GenerarImpactoRayo()
	{
		int n = (int)(SampleRate * 0.95f);
		float[] s = new float[n];
		var rng = new Random(9494);
		float lp = 0.0f;
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float hp = noise - prev * 0.82f;
			prev = noise;
			lp = lp * 0.94f + noise * 0.06f;
			float crack = hp * MathF.Exp(-t * 28.0f) * 1.45f;
			float zap = MathF.Sin(2.0f * MathF.PI * (920.0f - t * 650.0f) * t) * MathF.Exp(-t * 22.0f) * 0.55f;
			float boom = lp * 3.2f * MathF.Exp(-t * 3.4f);
			s[i] = MathF.Tanh((crack + zap + boom) * 0.95f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarVidrioRoto()
	{
		int n = (int)(SampleRate * 0.38f);
		float[] s = new float[n];
		var rng = new Random(3311);
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float hp = noise - prev * 0.85f;
			prev = noise;
			float tinkle = MathF.Sin(2.0f * MathF.PI * 3400.0f * t) * MathF.Exp(-t * 14.0f) * 0.35f
						 + MathF.Sin(2.0f * MathF.PI * 4850.0f * t + 1.2f) * MathF.Exp(-t * 18.0f) * 0.28f
						 + MathF.Sin(2.0f * MathF.PI * 2650.0f * t) * MathF.Exp(-MathF.Max(0.0f, t - 0.07f) * 16.0f) * 0.22f;
			float env = MathF.Exp(-t * 11.0f);
			s[i] = MathF.Tanh((hp * env * 0.85f + tinkle) * 1.15f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarPuerta(bool esMetal)
	{
		int n = (int)(SampleRate * (esMetal ? 0.34f : 0.24f));
		float[] s = new float[n];
		var rng = new Random(esMetal ? 4422 : 4411);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.76f + noise * 0.24f;
			float latch = MathF.Sin(2.0f * MathF.PI * (esMetal ? 420.0f : 195.0f) * t) * MathF.Exp(-t * 28.0f);
			float creak = esMetal
				? MathF.Sin(2.0f * MathF.PI * (240.0f + t * 180.0f) * t) * 0.22f * MathF.Exp(-t * 6.5f)
				: MathF.Sin(2.0f * MathF.PI * 135.0f * t) * 0.30f * MathF.Exp(-t * 14.0f);
			s[i] = MathF.Tanh((latch * 0.72f + creak + lp * MathF.Exp(-t * 10.0f) * 0.35f) * 1.1f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarAscensorDing()
	{
		int n = (int)(SampleRate * 0.45f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float bell = MathF.Sin(2.0f * MathF.PI * 1046.5f * t) * MathF.Exp(-t * 7.5f) * 0.55f
					   + MathF.Sin(2.0f * MathF.PI * 2093.0f * t) * MathF.Exp(-t * 11.0f) * 0.22f;
			s[i] = bell;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarChispaElectrica()
	{
		int n = (int)(SampleRate * 0.22f);
		float[] s = new float[n];
		var rng = new Random(7744);
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float hp = noise - prev * 0.80f;
			prev = noise;
			float buzz = MathF.Sin(2.0f * MathF.PI * 120.0f * t) * 0.35f;
			float env = MathF.Exp(-t * 16.0f);
			s[i] = MathF.Tanh((hp * 0.90f + buzz) * env * 1.25f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarSonarPulso()
	{
		int n = (int)(SampleRate * 0.62f);
		float[] s = new float[n];
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float freq = 320.0f + 740.0f * MathF.Exp(-t * 4.5f) + 180.0f * MathF.Sin(t * 28.0f);
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float sub = MathF.Sin(2.0f * MathF.PI * 110.0f * t) * MathF.Exp(-t * 5.0f) * 0.45f;
			float ping = MathF.Sin(phase) * MathF.Exp(-t * 4.2f) * 0.58f;
			float harm = MathF.Sin(phase * 2.0f) * MathF.Exp(-t * 9.0f) * 0.18f;
			float atk = MathF.Min(1.0f, t * 55.0f);
			s[i] = MathF.Tanh((sub + ping + harm) * atk * 1.1f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarSonarPing()
	{
		int n = (int)(SampleRate * 0.24f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float env = MathF.Min(1.0f, t * 140.0f) * MathF.Exp(-t * 14.0f);
			float tone = MathF.Sin(2.0f * MathF.PI * 1580.0f * t) * 0.65f
					   + MathF.Sin(2.0f * MathF.PI * 2370.0f * t) * 0.28f;
			s[i] = tone * env;
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarNvgEncendido()
	{
		int n = (int)(SampleRate * 0.52f);
		float[] s = new float[n];
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float freq = 950.0f + 2650.0f * (1.0f - MathF.Exp(-t * 5.2f));
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float click = (t < 0.015f ? MathF.Sin(2.0f * MathF.PI * 420.0f * t) * 0.7f : 0.0f);
			float whine = MathF.Sin(phase) * MathF.Min(1.0f, t * 18.0f) * MathF.Exp(-t * 3.8f) * 0.36f;
			s[i] = MathF.Tanh((click + whine) * 1.15f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarSateliteZoom()
	{
		int n = (int)(SampleRate * 0.55f);
		float[] s = new float[n];
		var rng = new Random(8855);
		float lp = 0.0f;
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.86f + noise * 0.14f;
			float freq = 140.0f + 420.0f * (t / 0.55f);
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float env = MathF.Sin(MathF.PI * Mathf.Clamp(t / 0.55f, 0.0f, 1.0f));
			s[i] = MathF.Tanh((MathF.Sin(phase) * 0.42f + lp * 0.55f) * env * 1.1f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarAtaqueAereo()
	{
		int n = (int)(SampleRate * 1.15f);
		float[] s = new float[n];
		var rng = new Random(9911);
		float lp = 0.0f;
		float phase = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.80f + noise * 0.20f;
			float freq = 1480.0f * MathF.Exp(-t * 1.45f) + 210.0f;
			phase += 2.0f * MathF.PI * freq / SampleRate;
			float env = MathF.Min(1.0f, t * 6.0f) * MathF.Exp(-MathF.Max(0.0f, t - 0.85f) * 8.0f);
			s[i] = MathF.Tanh((MathF.Sin(phase) * 0.52f + lp * 0.45f) * env * 1.05f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarSuperRadar()
	{
		int n = (int)(SampleRate * 0.95f);
		float[] s = new float[n];
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float env = MathF.Min(1.0f, t * 24.0f) * MathF.Exp(-t * 2.4f);
			float c1 = MathF.Sin(2.0f * MathF.PI * 220.0f * t) * 0.40f;
			float c2 = MathF.Sin(2.0f * MathF.PI * 440.0f * t) * 0.35f;
			float c3 = MathF.Sin(2.0f * MathF.PI * 659.25f * t) * 0.28f;
			float c4 = MathF.Sin(2.0f * MathF.PI * 880.0f * t) * MathF.Exp(-t * 5.0f) * 0.24f;
			s[i] = MathF.Tanh((c1 + c2 + c3 + c4) * env * 1.15f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarPasoPieFallback()
	{
		int n = (int)(SampleRate * 0.11f);
		float[] s = new float[n];
		var rng = new Random(44101);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.72f + noise * 0.28f;
			float thump = MathF.Sin(2.0f * MathF.PI * (125.0f - t * 480.0f) * t) * MathF.Exp(-t * 36.0f);
			float grit = lp * MathF.Exp(-t * 28.0f) * 0.65f;
			s[i] = MathF.Tanh((thump * 0.75f + grit) * 1.1f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarChapoteoPie()
	{
		int n = (int)(SampleRate * 0.095f);
		float[] s = new float[n];
		var rng = new Random(55213);
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			// Filtro pasa-banda suave para sonido corto de suela sobre agua/lodo
			float hp = noise - prev * 0.78f;
			prev = noise;
			float env = MathF.Min(1.0f, t * 90.0f) * MathF.Exp(-t * 34.0f);
			s[i] = MathF.Tanh(hp * env * 0.55f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarChoqueVehiculo()
	{
		int n = (int)(SampleRate * 0.52f);
		float[] s = new float[n];
		var rng = new Random(77431);
		float lp = 0.0f;
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp = lp * 0.68f + noise * 0.32f;
			float hp = noise - prev * 0.82f;
			prev = noise;

			// Golpe grave de chasis/parachoques + crujido metálico de latonería + vibración de latas
			float thump = MathF.Sin(2.0f * MathF.PI * (96.0f - MathF.Min(65.0f, t * 240.0f)) * t) * MathF.Exp(-t * 16.0f);
			float metalRing = (MathF.Sin(2.0f * MathF.PI * 312.0f * t) * 0.45f
				+ MathF.Sin(2.0f * MathF.PI * 587.0f * t) * 0.35f
				+ MathF.Sin(2.0f * MathF.PI * 1140.0f * t) * 0.25f) * MathF.Exp(-t * 11.5f);
			float crunch = lp * MathF.Exp(-t * 7.8f) * (0.75f + 0.25f * MathF.Sin(t * 95.0f));
			float scrape = hp * MathF.Exp(-t * 12.5f) * 0.52f;
			float env = MathF.Min(1.0f, t * 260.0f);
			s[i] = MathF.Tanh((thump * 0.95f + metalRing * 0.42f + crunch * 0.95f + scrape) * env * 1.15f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarReventonCaucho()
	{
		// Estallido seco de neumático presurizado + silbido rápido de aire escapando (0.48s)
		int n = (int)(SampleRate * 0.48f);
		float[] s = new float[n];
		var rng = new Random(88321);
		float prev = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float hp = noise - prev * 0.86f;
			prev = noise;

			float pop = MathF.Sin(2.0f * MathF.PI * (145.0f * MathF.Exp(-t * 28.0f) + 42.0f) * t) * MathF.Exp(-t * 34.0f);
			float burst = noise * MathF.Exp(-t * 48.0f) * 1.25f;
			float hiss = hp * MathF.Min(1.0f, MathF.Max(0.0f, t - 0.018f) * 40.0f) * MathF.Exp(-t * 7.2f) * 0.65f;
			s[i] = MathF.Tanh((pop * 1.35f + burst + hiss) * 1.1f);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarAmbienteNocturnoMaracay()
	{
		// Loop nocturno tropical natural (6.0s): grillos distantes rítmicos + suave brisa nocturna (cero aves diurnas)
		const float dur = 6.0f;
		int n = (int)(SampleRate * dur);
		float[] s = new float[n];
		var rng = new Random(90421);
		float lp1 = 0.0f;
		float lp2 = 0.0f;

		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp1 = lp1 * 0.965f + noise * 0.035f;
			lp2 = lp2 * 0.88f + lp1 * 0.12f;

			// Brisa nocturna tibia muy suave (ciclos enteros sobre 6s para loop 100% sin saltos)
			float envBrisa = 0.72f + 0.28f * MathF.Sin(2.0f * MathF.PI * (1.0f / dur) * t);
			float brisa = lp2 * envBrisa * 0.18f;

			// Grillo 1 (cercano/medio): chirrido rítmico suave cada ~1.0s con 4 pulsos cortos (~4180 Hz)
			float ciclo1 = t % 1.0f;
			float g1 = 0.0f;
			if (ciclo1 < 0.36f)
			{
				float pulso = MathF.Sin(MathF.PI * ((ciclo1 * 11.111f) % 1.0f));
				float envG1 = MathF.Pow(MathF.Max(0.0f, pulso), 2.2f) * MathF.Sin(MathF.PI * (ciclo1 / 0.36f));
				g1 = (MathF.Sin(2.0f * MathF.PI * 4180.0f * t) * 0.72f
					+ MathF.Sin(2.0f * MathF.PI * 8360.0f * t) * 0.16f) * envG1 * 0.11f;
			}

			// Grillo 2 (más lejano, desfasado): cada ~1.5s, 3 pulsos suaves (~3820 Hz)
			float ciclo2 = (t + 0.58f) % 1.5f;
			float g2 = 0.0f;
			if (ciclo2 < 0.28f)
			{
				float pulso = MathF.Sin(MathF.PI * ((ciclo2 * 10.714f) % 1.0f));
				float envG2 = MathF.Pow(MathF.Max(0.0f, pulso), 2.4f) * MathF.Sin(MathF.PI * (ciclo2 / 0.28f));
				g2 = MathF.Sin(2.0f * MathF.PI * 3820.0f * t) * envG2 * 0.065f;
			}

			// Coro lejano sutil de insectos nocturnos (trémolo suave ~4550 Hz)
			float coroEnv = 0.55f + 0.45f * MathF.Sin(2.0f * MathF.PI * (2.0f / dur) * t + 0.9f);
			float trem = 0.5f + 0.5f * MathF.Sin(2.0f * MathF.PI * 22.0f * t);
			float coro = MathF.Sin(2.0f * MathF.PI * 4550.0f * t) * trem * coroEnv * 0.022f;

			s[i] = MathF.Tanh((brisa + g1 + g2 + coro) * 1.15f);
		}

		// Fundido suave en los bordes (150ms) para loop imperceptible
		int fade = (int)(SampleRate * 0.15f);
		for (int i = 0; i < fade; i++)
		{
			float w = 0.5f * (1.0f - MathF.Cos(MathF.PI * i / (float)fade));
			s[i] = s[i] * w + s[n - fade + i] * (1.0f - w);
		}

		var wav = CrearWav(s);
		wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
		wav.LoopBegin = 0;
		wav.LoopEnd = n - fade;
		return wav;
	}

	private static AudioStreamWav GenerarSwingMelee(bool esPalanca)
	{
		float dur = esPalanca ? 0.28f : 0.17f;
		int n = (int)(SampleRate * dur);
		float[] s = new float[n];
		var rng = new Random(esPalanca ? 77311 : 77309);
		float lp = 0.0f;
		float bp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float u = i / (float)n;
			float env = MathF.Sin(MathF.PI * MathF.Pow(u, 0.65f));
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			float cutoff = esPalanca
				? (0.045f + 0.14f * MathF.Sin(MathF.PI * u))
				: (0.14f + 0.34f * MathF.Sin(MathF.PI * u));
			lp += (noise - lp) * cutoff;
			bp += (lp - bp) * (esPalanca ? 0.03f : 0.09f);
			float air = lp - bp;
			float tone = esPalanca
				? MathF.Sin(2.0f * MathF.PI * (145.0f - 65.0f * u) * (i / (float)SampleRate)) * 0.22f
				: MathF.Sin(2.0f * MathF.PI * (620.0f - 280.0f * u) * (i / (float)SampleRate)) * 0.12f;
			s[i] = MathF.Tanh((air * (esPalanca ? 1.5f : 1.7f) + tone) * env);
		}
		return CrearWav(s);
	}

	private static AudioStreamWav GenerarImpactoMelee(bool esPalancaMetal)
	{
		float dur = esPalancaMetal ? 0.34f : 0.18f;
		int n = (int)(SampleRate * dur);
		float[] s = new float[n];
		var rng = new Random(esPalancaMetal ? 88421 : 88419);
		float lp = 0.0f;
		for (int i = 0; i < n; i++)
		{
			float t = i / (float)SampleRate;
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			if (esPalancaMetal)
			{
				// Resonancia metálica inarmónica tipo crowbar (Half-Life) + golpe seco inicial
				float hitEnv = MathF.Exp(-t * 36.0f);
				float ringEnv = MathF.Exp(-t * 10.5f);
				float ring = MathF.Sin(2.0f * MathF.PI * 612.0f * t) * 0.42f
						   + MathF.Sin(2.0f * MathF.PI * 1190.0f * t) * 0.32f
						   + MathF.Sin(2.0f * MathF.PI * 1985.0f * t) * 0.22f
						   + MathF.Sin(2.0f * MathF.PI * 2840.0f * t) * 0.14f;
				float thud = MathF.Sin(2.0f * MathF.PI * (135.0f - 60.0f * MathF.Min(1.0f, t * 8.0f)) * t) * hitEnv * 0.72f;
				lp = lp * 0.65f + noise * 0.35f;
				s[i] = MathF.Tanh((ring * ringEnv * 0.78f + thud + lp * hitEnv * 0.65f) * 1.15f);
			}
			else
			{
				// Corte afilado de cuchillo + impacto seco en carne/madera
				float sliceEnv = MathF.Exp(-t * 28.0f);
				float bodyEnv = MathF.Exp(-t * 22.0f);
				lp = lp * 0.45f + noise * 0.55f;
				float hp = noise - lp;
				float body = MathF.Sin(2.0f * MathF.PI * (190.0f - 110.0f * MathF.Min(1.0f, t * 10.0f)) * t) * bodyEnv * 0.68f;
				float edge = MathF.Sin(2.0f * MathF.PI * 2150.0f * t) * MathF.Exp(-t * 48.0f) * 0.24f;
				s[i] = MathF.Tanh((body + hp * sliceEnv * 0.72f + edge) * 1.15f);
			}
		}
		return CrearWav(s);
	}
}

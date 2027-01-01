using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Efectos cinematográficos, radio táctica con subtítulos, cámara lenta real (unscaled),
/// pitido de oído (tinnitus + LowPassFilter en Master), marcador 3D de objetivo y pantallas de fin/reintento.
/// Diseñado para 0 overhead cuando no está activo (ColorRect oculto y AudioEffectLowPassFilter deshabilitado).
/// </summary>
public partial class EfectosCinematicosMision : CanvasLayer
{
	public bool EnCamaraLenta => _slowMoActivo;
	public bool EnTrauma => _traumaTimer > 0.0f || _desmayoActivo;
	public bool DesmayoEnNegro => _parpadeoNegro >= 0.90f;

	private ColorRect _overlayShader;
	private ShaderMaterial _matTrauma;

	private PanelContainer _panelRadio;
	private Label _lblRadioEmisor;
	private Label _lblRadioTexto;
	private Label _lblRadioBarras;

	private PanelContainer _panelObjetivo;
	private Label _lblObjetivoTitulo;
	private Label _lblObjetivoDetalle;

	// Sistema de Puntuación en Vivo (Misión 01)
	private PanelContainer _panelPuntaje;
	private Label _lblPuntajeValor;
	private Label _lblPuntajeCombo;
	private VBoxContainer _vboxPopupsPuntos;
	private int _puntajeTotal = 0;
	private int _comboActual = 1;
	private float _comboTimer = 0.0f;
	private float _puntajeFlashTimer = 0.0f;
	private readonly List<(Label lbl, float vida, float vidaMax)> _popupsPuntos = new();
	public int PuntajeActual => _puntajeTotal;

	// Contador de bajas en vivo para la balacera / emboscada final
	private PanelContainer _panelContadorBajas;
	private Label _lblBajasTitulo;
	private Label _lblBajasPips;
	private float _bajasFlashTimer = 0.0f;
	private int _bajasPrevMostradas = -1;

	// Sistema avanzado multi-enemigo en pantalla (marcadores 3D + flechas direccionales en borde de pantalla)
	public struct MarcadorEnemigoHud
	{
		public Vector3 PosMundo;
		public float FracHp;
		public bool EsPesado;
		public bool DisparandoAhora;
	}
	private readonly List<MarcadorEnemigoHud> _marcadoresEnemigos = new();

	// Indicador animado brillante (colores claros luminosos) para Minitanque Puma: Aplastar Motos / Esquivar Camionetas
	public enum TipoIndicadorPuma
	{
		Ninguno = 0,
		AplastarMoto = 1,
		EsquivarCamioneta = 2,
	}

	public struct EstadoIndicadorPuma
	{
		public TipoIndicadorPuma Tipo;
		public float DireccionLateral; // -1 izquierda, +1 derecha
		public float Urgencia;         // 0..1
		public Vector3? PosObjetivo3D;
		public string Titulo;
		public string Subtitulo;
		public float FracHpObjetivo;   // 0..1 (<= 0 oculta barra HP)
		public bool EnPuma;
		public bool AutoFireActivo;
		public string BlancoAutoFire;
		public Vector3? PosMotoSecundaria3D;
	}

	// HUD animado de alto rendimiento (60 FPS, 0 allocs/frame) para el tramo Pickup M2 .50 / Minivan
	public struct TelemetriaPickupHud
	{
		public bool Activo;
		public float FracProgresoRuta;
		public float DistanciaMinivanM;
		public float VelocidadKmh;
		public float FracIntegridadVan;
		public bool GranadaActiva;
		public bool EsquivandoGranada;
		public int ImpactosTotales;
		public int RachaImpactos;
		public int GranadasEsquivadas;
		public int GranadasDestruidas;
		public int RocesSobrevividos;
		public int DisparosTotales;
		public float CalorCanon;
	}

	private struct PopupFeedSlot
	{
		public bool Activo;
		public string Icono;
		public string Texto;
		public int Puntos;
		public Color ColorBrillo;
		public float Edad;
		public float VidaMax;
	}

	private struct PopCentroMira
	{
		public bool Activo;
		public string Texto;
		public Color Color;
		public float Edad;
		public float VidaMax;
		public Vector2 OffsetBase;
	}

	// Indicador animado brillante de Salto de Rampa y Aterrizaje en Moto (Fase 6)
	public struct EstadoIndicadorSaltoMoto
	{
		public bool Activo;
		public bool EnElAire;
		public float DistanciaRampaM;
		public float VelocidadKmh;
		public float AlturaAireM;
		public float TiempoAterrizajeSeg;
		public float DistanciaSaltoEstM;
		public Vector3? PosRampa3D;
		public Vector3? PosAterrizaje3D;
		public Vector3? PosMoto3D;
	}

	private Control _capaHudAnimado;
	private EstadoIndicadorPuma _indPuma;
	private float _indPumaBlend = 0.0f;
	private EstadoIndicadorSaltoMoto _indSalto;
	private float _indSaltoBlend = 0.0f;
	private TelemetriaPickupHud _hudPickup;
	private float _puntajeRodante = 0.0f;
	private float _puntajePopEscala = 0.0f;
	private float _vanHitShakeTimer = 0.0f;
	private float _statImpactoPop = 0.0f;
	private float _statGranadaPop = 0.0f;
	private float _statRocePop = 0.0f;
	private float _hitmarkerPickupTimer = 0.0f;
	private bool _hitmarkerPickupCrit = false;
	private int _prevImpactosHud = 0;
	private int _prevGranadasHud = 0;
	private int _prevRocesHud = 0;
	private readonly PopupFeedSlot[] _feedPickupSlots = new PopupFeedSlot[5];
	private readonly PopCentroMira[] _popsMira = new PopCentroMira[4];
	private int _popMiraCursor = 0;
	private int _rafagaImpactoAcum = 0;
	private int _rafagaPuntosAcum = 0;
	private float _rafagaVentanaTimer = 0.0f;

	private Control _capaMarcador3D;
	private Vector3? _objetivo3DPos;
	private string _objetivo3DEtiqueta = "";
	private Color _objetivo3DColor = new Color(1.0f, 0.25f, 0.22f);

	private PanelContainer _panelResultado;
	private Label _lblResTitulo;
	private Label _lblResDetalle;
	private Button _btnResPrimario;
	private Button _btnResSecundario;
	private Button _btnResLobby;

	private PanelContainer _panelVozAvatar;
	private Label _lblVozAvatar;
	private float _vozAvatarTimer = 0.0f;

	private PanelContainer _panelAlertaPeligro;
	private Label _lblAlertaPeligro;
	private bool _alertaPeligroActiva = false;
	private Button _btnStartBriefing;

	private AudioStreamPlayer _playerRadio;
	private AudioStreamPlayer _playerTinnitus;
	private AudioStreamPlayer _playerSlowMo;
	private AudioStreamPlayer _playerVozAvatar;
	private AudioStreamPlayer _playerRoceBala;
	private AudioStreamPlayer _playerBriefing;
	private AudioEffectLowPassFilter _lowPassMaster;
	private int _lowPassBusIdx = 0;

	private readonly Dictionary<string, AudioStream> _cacheAudio = new();
	private readonly Queue<(string archivo, string emisor, string texto)> _colaRadio = new();
	private float _radioSubTimer = 0.0f;
	private float _radioAnim = 0.0f;

	// Cámara lenta en tiempo real (inmune a Engine.TimeScale)
	private bool _slowMoActivo = false;
	private bool _slowMoUsarSfxOut = true;
	private float _slowMoEscalaObj = 0.28f;
	private float _slowMoTiempoTotal = 0.0f;
	private float _slowMoDuracion = 1.5f;
	private float _slowMoFadeIn = 0.14f;
	private float _slowMoFadeOut = 0.36f;
	private float _intensidadSlowMo = 0.0f;

	// Roce de bala en cámara lenta + chispitas de sangre
	private sealed class GotaSangre
	{
		public MeshInstance3D Mesh;
		public Vector3 Vel;
		public float Edad;
		public float VidaMax;
		public float EscalaBase;
	}
	private bool _roceBalaActivo = false;
	private float _roceBalaTimer = 0.0f;
	private float _roceBalaDuracion = 1.05f;
	private float _roceFlashTimer = 0.0f;
	private float _roceSangre2DTimer = 0.0f;
	private float _roceVozDelay = -1.0f;
	private string _roceVozArchivo = "";
	private string _roceVozSub = "";
	private int _ultimoGrazeIdx = -1;
	private bool _roceSangreDisparada = false;
	private Node3D _roceObjetivo;
	private Vector3 _roceUltPosObj;
	private Node3D _rocePadre3D;
	private Node3D _roceRaiz3D;
	private Node3D _roceBalaVisual;
	private Vector3 _roceInicio;
	private Vector3 _roceFin;
	private Vector3 _rocePunto;
	private Vector3 _roceDir;
	private Vector3 _roceRight;
	private float _roceLado = 1.0f;
	private readonly Vector2[] _splats2DOffset = new Vector2[8];
	private readonly float[] _splats2DRadio = new float[8];
	private readonly List<GotaSangre> _gotasSangre = new();
	private static SphereMesh _sharedGotaMesh;
	private static StandardMaterial3D _sharedMatSangreBrillante;
	private static StandardMaterial3D _sharedMatSangreOscura;
	private static StandardMaterial3D _sharedMatChispaRoce;
	private bool _esMovil = false;

	// Trauma / Pitido / Desmayo
	private float _traumaTimer = 0.0f;
	private float _traumaDuracion = 1.0f;
	private float _intensidadTrauma = 0.0f;
	private bool _desmayoActivo = false;
	private float _desmayoTimer = 0.0f;
	private float _desmayoDuracion = 5.6f;
	private float _parpadeoNegro = 0.0f;
	private bool _lowPassHabilitado = false;

	private ulong _ultimoUsec = 0;
	private float _tiempoReal = 0.0f;
	private Camera3D _camaraRef;

	public Action AlPulsarSeguirOpen;
	public Action AlPulsarReintentar;
	public Action AlPulsarRepetirDesdeInicio;
	public Action AlPulsarLobby;
	public Action AlPulsarStartBriefing;

	public bool BotonStartBriefingVisible => false;
	public bool PanelResultadoVisible => _panelResultado != null && _panelResultado.Visible;
	public bool EstaReproduciendoBriefing => _playerBriefing != null && _playerBriefing.Playing;
	public float TiempoActualBriefing => (_playerBriefing != null && _playerBriefing.Playing) ? _playerBriefing.GetPlaybackPosition() : -1.0f;

	public void EstablecerBotonStartBriefing(bool visible)
	{
		// El botón START permanente ahora vive en MenuPausaStartUi (siempre visible en Misiones y Open World)
		if (_btnStartBriefing != null) _btnStartBriefing.Visible = false;
		if (!_esMovil)
		{
			if (visible)
			{
				Input.MouseMode = Input.MouseModeEnum.Visible;
			}
			else if (_panelResultado == null || !_panelResultado.Visible)
			{
				Input.MouseMode = Input.MouseModeEnum.Captured;
			}
		}
	}

	public bool PuntoEnBotonStartBriefing(Vector2 pos) => BotonStartBriefingVisible && _btnStartBriefing.GetGlobalRect().HasPoint(pos);

	public override void _Ready()
	{
		Name = "EfectosCinematicosMision";
		Layer = 92;
		ProcessMode = ProcessModeEnum.Always;
		_ultimoUsec = Time.GetTicksUsec();
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");

		ConfigurarAudio();
		ConstruirOverlayShader();
		ConstruirMarcador3D();
		ConstruirCapaHudAnimado();
		ConstruirHudObjetivo();
		ConstruirHudPuntaje();
		ConstruirHudContadorBajas();
		ConstruirBannerRadio();
		ConstruirBannerVozAvatar();
		ConstruirBannerAlertaPeligro();
		ConstruirBotonStartBriefing();
		ConstruirPanelResultado();
	}

	public override void _ExitTree()
	{
		RestaurarTodoInmediato();
	}

	private void ConfigurarAudio()
	{
		_playerRadio = new AudioStreamPlayer { Name = "AudioRadioMision", VolumeDb = 1.5f };
		_playerTinnitus = new AudioStreamPlayer { Name = "AudioTinnitusMision", VolumeDb = -2.0f };
		_playerSlowMo = new AudioStreamPlayer { Name = "AudioSlowMoMision", VolumeDb = -1.5f };
		_playerVozAvatar = new AudioStreamPlayer { Name = "AudioVozAvatarMision", VolumeDb = 2.8f };
		_playerRoceBala = new AudioStreamPlayer { Name = "AudioRoceBalaMision", VolumeDb = 1.6f };
		_playerBriefing = new AudioStreamPlayer { Name = "AudioBriefingMision", VolumeDb = 2.0f };
		AddChild(_playerRadio);
		AddChild(_playerTinnitus);
		AddChild(_playerSlowMo);
		AddChild(_playerVozAvatar);
		AddChild(_playerRoceBala);
		AddChild(_playerBriefing);

		// Añadir un LowPassFilter reutilizable en Master (deshabilitado cuando no hay conmoción -> 0 CPU)
		_lowPassBusIdx = AudioServer.GetBusIndex("Master");
		if (_lowPassBusIdx >= 0)
		{
			int count = AudioServer.GetBusEffectCount(_lowPassBusIdx);
			for (int i = 0; i < count; i++)
			{
				if (AudioServer.GetBusEffect(_lowPassBusIdx, i) is AudioEffectLowPassFilter exist)
				{
					_lowPassMaster = exist;
					AudioServer.SetBusEffectEnabled(_lowPassBusIdx, i, false);
					break;
				}
			}
			if (_lowPassMaster == null)
			{
				_lowPassMaster = new AudioEffectLowPassFilter
				{
					CutoffHz = 20500.0f,
					Resonance = 0.65f,
				};
				AudioServer.AddBusEffect(_lowPassBusIdx, _lowPassMaster);
				int idx = AudioServer.GetBusEffectCount(_lowPassBusIdx) - 1;
				AudioServer.SetBusEffectEnabled(_lowPassBusIdx, idx, false);
			}
		}
	}

	private void SetLowPassEstado(bool activo, float cutoffHz)
	{
		if (_lowPassMaster == null || _lowPassBusIdx < 0) return;
		int count = AudioServer.GetBusEffectCount(_lowPassBusIdx);
		for (int i = 0; i < count; i++)
		{
			if (AudioServer.GetBusEffect(_lowPassBusIdx, i) == _lowPassMaster)
			{
				_lowPassMaster.CutoffHz = Mathf.Clamp(cutoffHz, 320.0f, 20500.0f);
				if (_lowPassHabilitado != activo)
				{
					_lowPassHabilitado = activo;
					AudioServer.SetBusEffectEnabled(_lowPassBusIdx, i, activo);
				}
				break;
			}
		}
	}

	private void ConstruirOverlayShader()
	{
		_overlayShader = new ColorRect
		{
			Name = "OverlayTraumaSlowMo",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
			Color = Colors.White,
		};
		_overlayShader.SetAnchorsPreset(Control.LayoutPreset.FullRect);

		var shader = ResourceLoader.Load<Shader>("res://shaders/trauma_distorsion.gdshader");
		if (shader != null)
		{
			_matTrauma = new ShaderMaterial { Shader = shader };
			_overlayShader.Material = _matTrauma;
		}
		AddChild(_overlayShader);
	}

	private void ConstruirMarcador3D()
	{
		_capaMarcador3D = new Control
		{
			Name = "MarcadorObjetivo3D",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_capaMarcador3D.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaMarcador3D.Draw += DibujarMarcador3D;
		AddChild(_capaMarcador3D);
	}

	private void ConstruirCapaHudAnimado()
	{
		_capaHudAnimado = new Control
		{
			Name = "HudAnimadoMision",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
		};
		_capaHudAnimado.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_capaHudAnimado.Draw += DibujarHudAnimado;
		AddChild(_capaHudAnimado);
	}

	public void ActualizarIndicadorPuma(EstadoIndicadorPuma estado)
	{
		_indPuma = estado;
		bool activo = estado.EnPuma || estado.Tipo != TipoIndicadorPuma.Ninguno;
		if (activo && _capaHudAnimado != null)
		{
			_capaHudAnimado.Visible = true;
		}
	}

	public void ActualizarIndicadorSaltoMoto(EstadoIndicadorSaltoMoto estado)
	{
		_indSalto = estado;
		if (estado.Activo && _capaHudAnimado != null)
		{
			_capaHudAnimado.Visible = true;
		}
	}

	public void ActualizarHudPickup(TelemetriaPickupHud data)
	{
		bool cambioActivo = _hudPickup.Activo != data.Activo;
		if (data.Activo)
		{
			if (data.ImpactosTotales > _prevImpactosHud) _statImpactoPop = 1.0f;
			int totalG = data.GranadasEsquivadas + data.GranadasDestruidas;
			if (totalG > _prevGranadasHud) _statGranadaPop = 1.0f;
			if (data.RocesSobrevividos > _prevRocesHud) _statRocePop = 1.0f;
			_prevImpactosHud = data.ImpactosTotales;
			_prevGranadasHud = totalG;
			_prevRocesHud = data.RocesSobrevividos;
		}
		else if (cambioActivo)
		{
			_prevImpactosHud = 0;
			_prevGranadasHud = 0;
			_prevRocesHud = 0;
			_rafagaImpactoAcum = 0;
			_rafagaPuntosAcum = 0;
			_rafagaVentanaTimer = 0.0f;
		}

		_hudPickup = data;
		// En Fase 2 sustituimos visualmente el panel estático de puntaje por el HUD animado completo (cero duplicación)
		if (cambioActivo && _panelPuntaje != null)
		{
			_panelPuntaje.Visible = !data.Activo && _puntajeTotal >= 0 && (_panelObjetivo?.Visible ?? false);
		}
		if (cambioActivo && _vboxPopupsPuntos != null)
		{
			_vboxPopupsPuntos.Visible = !data.Activo;
		}
	}

	public void NotificarImpactoPickupHud(int puntosGanados, bool esGranada = false)
	{
		_vanHitShakeTimer = esGranada ? 0.32f : 0.16f;
		_hitmarkerPickupTimer = esGranada ? 0.28f : 0.15f;
		_hitmarkerPickupCrit = esGranada;
		_statImpactoPop = 1.0f;

		// Micro-popup flotante cerca de la mira central (pre-alocado, 0 GC)
		ref var pm = ref _popsMira[_popMiraCursor];
		_popMiraCursor = (_popMiraCursor + 1) % _popsMira.Length;
		pm.Activo = true;
		pm.Texto = esGranada ? $"+{puntosGanados} 💥" : $"+{puntosGanados}";
		pm.Color = esGranada ? new Color(0.45f, 1.0f, 0.78f) : new Color(1.0f, 0.94f, 0.42f);
		pm.Edad = 0.0f;
		pm.VidaMax = esGranada ? 0.85f : 0.58f;
		pm.OffsetBase = new Vector2((float)GD.RandRange(22.0, 44.0) * ((_popMiraCursor & 1) == 0 ? 1.0f : -1.0f), (float)GD.RandRange(-28.0, -10.0));

		if (!esGranada && _hudPickup.Activo)
		{
			// Agrupar micro-ráfagas continuas de M2 .50 en el feed lateral para que sea súper legible y animado
			_rafagaImpactoAcum++;
			_rafagaPuntosAcum += puntosGanados;
			_rafagaVentanaTimer = 0.75f;
			// Actualizar o insertar el primer slot de ráfaga en el feed
			for (int i = 0; i < _feedPickupSlots.Length; i++)
			{
				if (_feedPickupSlots[i].Activo && _feedPickupSlots[i].Icono == "🎯")
				{
					_feedPickupSlots[i].Texto = _rafagaImpactoAcum > 1 ? $"IMPACTO M2 .50 ×{_rafagaImpactoAcum}" : "IMPACTO M2 .50";
					_feedPickupSlots[i].Puntos = _rafagaPuntosAcum;
					_feedPickupSlots[i].Edad = 0.08f; // mantener vivo con bounce sutil
					_feedPickupSlots[i].VidaMax = 2.0f;
					return;
				}
			}
			EmpujarFeedPickup("🎯", "IMPACTO M2 .50", _rafagaPuntosAcum, new Color(1.0f, 0.93f, 0.44f));
		}
	}

	public void NotificarEventoPickupHud(string icono, string etiqueta, int puntos, Color colorBrillante)
	{
		if (!_hudPickup.Activo) return;
		EmpujarFeedPickup(icono, etiqueta, puntos, colorBrillante);
		if (puntos >= 100)
		{
			ref var pm = ref _popsMira[_popMiraCursor];
			_popMiraCursor = (_popMiraCursor + 1) % _popsMira.Length;
			pm.Activo = true;
			pm.Texto = $"{icono} +{puntos}";
			pm.Color = colorBrillante;
			pm.Edad = 0.0f;
			pm.VidaMax = 1.05f;
			pm.OffsetBase = new Vector2(0.0f, -46.0f);
		}
	}

	private void EmpujarFeedPickup(string icono, string texto, int puntos, Color color)
	{
		// Desplazar slots hacia abajo (0 es el más nuevo) sin crear objetos en el heap
		for (int i = _feedPickupSlots.Length - 1; i > 0; i--)
		{
			_feedPickupSlots[i] = _feedPickupSlots[i - 1];
		}
		_feedPickupSlots[0] = new PopupFeedSlot
		{
			Activo = true,
			Icono = icono ?? "★",
			Texto = texto ?? "",
			Puntos = puntos,
			ColorBrillo = color,
			Edad = 0.0f,
			VidaMax = 2.55f,
		};
	}

	private void ConstruirHudObjetivo()
	{
		_panelObjetivo = new PanelContainer
		{
			Name = "PanelObjetivoMision",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
			Position = new Vector2(18, 108),
		};
		_panelObjetivo.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.055f, 0.095f, 0.80f),
			BorderColor = new Color(1.0f, 0.72f, 0.20f, 0.85f),
			BorderWidthLeft = 4,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomRight = 6,
			ContentMarginLeft = 10,
			ContentMarginRight = 12,
			ContentMarginTop = 6,
			ContentMarginBottom = 6,
		});
		var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vb.AddThemeConstantOverride("separation", 2);
		_panelObjetivo.AddChild(vb);

		_lblObjetivoTitulo = new Label { Text = "MISIÓN 01 · PERSECUCIÓN EN MARACAY", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblObjetivoTitulo.AddThemeFontSizeOverride("font_size", 11);
		_lblObjetivoTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.82f, 0.28f));
		vb.AddChild(_lblObjetivoTitulo);

		_lblObjetivoDetalle = new Label
		{
			Text = "",
			CustomMinimumSize = new Vector2(280, 0),
			AutowrapMode = TextServer.AutowrapMode.Word,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblObjetivoDetalle.AddThemeFontSizeOverride("font_size", 13);
		_lblObjetivoDetalle.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.0f));
		vb.AddChild(_lblObjetivoDetalle);
		AddChild(_panelObjetivo);
	}

	private void ConstruirHudPuntaje()
	{
		_panelPuntaje = new PanelContainer
		{
			Name = "PanelPuntajeMision",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
			Position = new Vector2(18, _esMovil ? 186 : 196),
		};
		_panelPuntaje.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.055f, 0.095f, 0.84f),
			BorderColor = new Color(0.24f, 0.92f, 1.0f, 0.88f),
			BorderWidthLeft = 4,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomRight = 6,
			ContentMarginLeft = 10,
			ContentMarginRight = 12,
			ContentMarginTop = 5,
			ContentMarginBottom = 5,
		});
		var hb = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		hb.AddThemeConstantOverride("separation", 10);
		_panelPuntaje.AddChild(hb);

		_lblPuntajeValor = new Label
		{
			Text = "★ PUNTOS: 0",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblPuntajeValor.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 17);
		_lblPuntajeValor.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.24f));
		_lblPuntajeValor.AddThemeConstantOverride("outline_size", 2);
		_lblPuntajeValor.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.95f));
		hb.AddChild(_lblPuntajeValor);

		_lblPuntajeCombo = new Label
		{
			Text = "",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblPuntajeCombo.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 15);
		_lblPuntajeCombo.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.68f));
		hb.AddChild(_lblPuntajeCombo);
		AddChild(_panelPuntaje);

		_vboxPopupsPuntos = new VBoxContainer
		{
			Name = "PopupsPuntajeMision",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Position = new Vector2(18, _esMovil ? 298 : 316),
		};
		_vboxPopupsPuntos.AddThemeConstantOverride("separation", 2);
		AddChild(_vboxPopupsPuntos);
	}

	private void ConstruirHudContadorBajas()
	{
		_panelContadorBajas = new PanelContainer
		{
			Name = "PanelContadorBajasEmboscada",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
			Position = new Vector2(18, _esMovil ? 230 : 242),
		};
		_panelContadorBajas.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.11f, 0.025f, 0.025f, 0.88f),
			BorderColor = new Color(1.0f, 0.24f, 0.16f, 0.94f),
			BorderWidthLeft = 4,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopRight = 7,
			CornerRadiusBottomRight = 7,
			ContentMarginLeft = 10,
			ContentMarginRight = 12,
			ContentMarginTop = 5,
			ContentMarginBottom = 5,
		});
		var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vb.AddThemeConstantOverride("separation", 2);
		_panelContadorBajas.AddChild(vb);

		_lblBajasTitulo = new Label
		{
			Text = "☠ BAJAS: 0 / 8   ·   QUEDAN: 8",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblBajasTitulo.AddThemeFontSizeOverride("font_size", _esMovil ? 16 : 18);
		_lblBajasTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f));
		_lblBajasTitulo.AddThemeConstantOverride("outline_size", 2);
		_lblBajasTitulo.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.96f));
		vb.AddChild(_lblBajasTitulo);

		_lblBajasPips = new Label
		{
			Text = "",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblBajasPips.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 15);
		_lblBajasPips.AddThemeColorOverride("font_color", new Color(1.0f, 0.32f, 0.24f));
		_lblBajasPips.AddThemeConstantOverride("outline_size", 2);
		_lblBajasPips.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.96f));
		vb.AddChild(_lblBajasPips);

		AddChild(_panelContadorBajas);
	}

	public void ActualizarContadorBajasEmboscada(int bajas, int total, bool visible)
	{
		if (_panelContadorBajas == null) return;
		_panelContadorBajas.Visible = visible && total > 0;
		if (!visible || total <= 0)
		{
			_bajasPrevMostradas = -1;
			return;
		}
		if (_bajasPrevMostradas >= 0 && bajas > _bajasPrevMostradas)
		{
			_bajasFlashTimer = 0.45f;
		}
		_bajasPrevMostradas = bajas;
		int quedan = Mathf.Max(0, total - bajas);
		if (_lblBajasTitulo != null)
		{
			_lblBajasTitulo.Text = quedan == 0
				? $"★ ¡EMBOSCADA DESPEJADA! ({bajas}/{total})"
				: $"☠ BAJAS: {bajas} / {total}   ·   QUEDAN: {quedan}";
		}
		if (_lblBajasPips != null)
		{
			var sb = new System.Text.StringBuilder(total * 3);
			for (int i = 0; i < total; i++)
			{
				if (i > 0) sb.Append(' ');
				sb.Append(i < bajas ? "✓" : "◆");
			}
			_lblBajasPips.Text = sb.ToString();
			_lblBajasPips.AddThemeColorOverride("font_color", quedan == 0
				? new Color(0.28f, 1.0f, 0.56f)
				: new Color(1.0f, 0.34f, 0.22f));
		}
	}

	public void EstablecerMarcadoresEnemigos(List<MarcadorEnemigoHud> enemigos)
	{
		_marcadoresEnemigos.Clear();
		if (enemigos != null)
		{
			for (int i = 0; i < enemigos.Count; i++) _marcadoresEnemigos.Add(enemigos[i]);
		}
		if (_capaMarcador3D != null)
		{
			_capaMarcador3D.Visible = _objetivo3DPos.HasValue || _marcadoresEnemigos.Count > 0 || _roceSangre2DTimer > 0.0f;
			_capaMarcador3D.QueueRedraw();
		}
	}

	public void ReiniciarPuntaje(bool mostrar = true)
	{
		_puntajeTotal = 0;
		_puntajeRodante = 0.0f;
		_puntajePopEscala = 0.0f;
		_comboActual = 1;
		_comboTimer = 0.0f;
		_puntajeFlashTimer = 0.0f;
		_prevImpactosHud = 0;
		_prevGranadasHud = 0;
		_prevRocesHud = 0;
		_rafagaImpactoAcum = 0;
		_rafagaPuntosAcum = 0;
		_rafagaVentanaTimer = 0.0f;
		for (int i = 0; i < _feedPickupSlots.Length; i++) _feedPickupSlots[i].Activo = false;
		for (int i = 0; i < _popsMira.Length; i++) _popsMira[i].Activo = false;
		foreach (var p in _popupsPuntos)
		{
			if (p.lbl != null && IsInstanceValid(p.lbl)) p.lbl.QueueFree();
		}
		_popupsPuntos.Clear();
		if (_lblPuntajeValor != null) _lblPuntajeValor.Text = "★ PUNTOS: 0";
		if (_lblPuntajeCombo != null) _lblPuntajeCombo.Text = "";
		if (_panelPuntaje != null) _panelPuntaje.Visible = mostrar && !_hudPickup.Activo;
		if (_vboxPopupsPuntos != null) _vboxPopupsPuntos.Visible = !_hudPickup.Activo;
	}

	public int SumarPuntos(int puntosBase, string motivo, Color? colorPopup = null, bool incrementaCombo = true, bool mostrarEnFeedClasico = true)
	{
		if (puntosBase <= 0) return 0;
		if (incrementaCombo)
		{
			if (_comboTimer > 0.0f) _comboActual = Mathf.Min(8, _comboActual + 1);
			else _comboActual = 1;
			_comboTimer = 5.5f;
		}
		int mult = incrementaCombo ? _comboActual : 1;
		int ganados = Mathf.RoundToInt(puntosBase * (1.0f + (mult - 1) * 0.25f));
		_puntajeTotal += ganados;
		_puntajeFlashTimer = 0.35f;
		_puntajePopEscala = 1.0f;

		if (_panelPuntaje != null) _panelPuntaje.Visible = !_hudPickup.Activo;
		if (_lblPuntajeValor != null) _lblPuntajeValor.Text = $"★ PUNTOS: {_puntajeTotal:N0}";
		if (_lblPuntajeCombo != null)
		{
			_lblPuntajeCombo.Text = _comboActual > 1 ? $"COMBO x{_comboActual}" : "";
		}

		if (mostrarEnFeedClasico && !_hudPickup.Activo && _vboxPopupsPuntos != null)
		{
			while (_popupsPuntos.Count >= 4)
			{
				var old = _popupsPuntos[0];
				if (old.lbl != null && IsInstanceValid(old.lbl)) old.lbl.QueueFree();
				_popupsPuntos.RemoveAt(0);
			}
			var lbl = new Label
			{
				Text = string.IsNullOrEmpty(motivo) ? $"+{ganados} pts" : $"+{ganados} pts · {motivo}",
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			lbl.AddThemeFontSizeOverride("font_size", _esMovil ? 14 : 15);
			lbl.AddThemeColorOverride("font_color", colorPopup ?? new Color(0.38f, 1.0f, 0.56f));
			lbl.AddThemeConstantOverride("outline_size", 2);
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.02f, 0.02f, 0.95f));
			_vboxPopupsPuntos.AddChild(lbl);
			_popupsPuntos.Add((lbl, 0.0f, 2.15f));
		}
		return ganados;
	}

	private void ConstruirBannerRadio()
	{
		_panelRadio = new PanelContainer
		{
			Name = "BannerRadioTactica",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
		};
		_panelRadio.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_panelRadio.OffsetTop = 18;
		_panelRadio.OffsetLeft = -270;
		_panelRadio.OffsetRight = 270;
		_panelRadio.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.06f, 0.05f, 0.88f),
			BorderColor = new Color(0.28f, 0.96f, 0.54f, 0.85f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 8,
			ContentMarginBottom = 8,
		});

		var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vb.AddThemeConstantOverride("separation", 3);
		_panelRadio.AddChild(vb);

		var hb = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vb.AddChild(hb);

		_lblRadioEmisor = new Label
		{
			Text = "📻 RADIO TÁCTICA",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblRadioEmisor.AddThemeFontSizeOverride("font_size", 11);
		_lblRadioEmisor.AddThemeColorOverride("font_color", new Color(0.35f, 1.0f, 0.62f));
		hb.AddChild(_lblRadioEmisor);

		_lblRadioBarras = new Label { Text = "▂▃▅▆▅▃", MouseFilter = Control.MouseFilterEnum.Ignore };
		_lblRadioBarras.AddThemeFontSizeOverride("font_size", 11);
		_lblRadioBarras.AddThemeColorOverride("font_color", new Color(0.35f, 1.0f, 0.62f));
		hb.AddChild(_lblRadioBarras);

		_lblRadioTexto = new Label
		{
			Text = "",
			AutowrapMode = TextServer.AutowrapMode.Word,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblRadioTexto.AddThemeFontSizeOverride("font_size", 14);
		_lblRadioTexto.AddThemeColorOverride("font_color", new Color(0.95f, 1.0f, 0.96f));
		vb.AddChild(_lblRadioTexto);
		AddChild(_panelRadio);
	}

	private void ConstruirBannerVozAvatar()
	{
		_panelVozAvatar = new PanelContainer
		{
			Name = "BannerVozAvatar",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
		};
		_panelVozAvatar.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		_panelVozAvatar.OffsetLeft = -240;
		_panelVozAvatar.OffsetRight = 240;
		_panelVozAvatar.OffsetTop = -152;
		_panelVozAvatar.OffsetBottom = -112;
		_panelVozAvatar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.04f, 0.03f, 0.84f),
			BorderColor = new Color(1.0f, 0.72f, 0.24f, 0.90f),
			BorderWidthLeft = 3,
			BorderWidthTop = 1,
			BorderWidthRight = 3,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 6,
			ContentMarginBottom = 6,
		});
		_lblVozAvatar = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblVozAvatar.AddThemeFontSizeOverride("font_size", 15);
		_lblVozAvatar.AddThemeColorOverride("font_color", new Color(1.0f, 0.96f, 0.88f));
		_panelVozAvatar.AddChild(_lblVozAvatar);
		AddChild(_panelVozAvatar);
	}

	private void ConstruirBannerAlertaPeligro()
	{
		_panelAlertaPeligro = new PanelContainer
		{
			Name = "BannerAlertaPeligro",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
		};
		_panelAlertaPeligro.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_panelAlertaPeligro.OffsetTop = 104;
		_panelAlertaPeligro.OffsetLeft = -245;
		_panelAlertaPeligro.OffsetRight = 245;
		_panelAlertaPeligro.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.32f, 0.03f, 0.02f, 0.90f),
			BorderColor = new Color(1.0f, 0.42f, 0.14f, 0.98f),
			BorderWidthLeft = 3,
			BorderWidthTop = 2,
			BorderWidthRight = 3,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 6,
			ContentMarginBottom = 6,
		});
		_lblAlertaPeligro = new Label
		{
			Text = "",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_lblAlertaPeligro.AddThemeFontSizeOverride("font_size", 15);
		_lblAlertaPeligro.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.72f));
		_panelAlertaPeligro.AddChild(_lblAlertaPeligro);
		AddChild(_panelAlertaPeligro);
	}

	private void ConstruirBotonStartBriefing()
	{
		_btnStartBriefing = new Button
		{
			Name = "BtnStartBriefing",
			Text = "S T A R T",
			Visible = false,
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
		};
		_btnStartBriefing.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		_btnStartBriefing.OffsetLeft = -82;
		_btnStartBriefing.OffsetRight = 82;
		_btnStartBriefing.OffsetTop = -76;
		_btnStartBriefing.OffsetBottom = -36;

		StyleBoxFlat CrearMarcoStart(float alphaBorde) => new()
		{
			BgColor = new Color(0.0f, 0.0f, 0.0f, 0.0f),
			BorderColor = new Color(0.95f, 0.98f, 1.0f, alphaBorde),
			BorderWidthLeft = 1,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 3,
			CornerRadiusTopRight = 3,
			CornerRadiusBottomLeft = 3,
			CornerRadiusBottomRight = 3,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 6,
			ContentMarginBottom = 6,
		};

		var sbNormal = CrearMarcoStart(0.50f);
		var sbHover = CrearMarcoStart(0.88f);
		_btnStartBriefing.AddThemeStyleboxOverride("normal", sbNormal);
		_btnStartBriefing.AddThemeStyleboxOverride("hover", sbHover);
		_btnStartBriefing.AddThemeStyleboxOverride("pressed", sbHover);
		_btnStartBriefing.AddThemeStyleboxOverride("focus", sbNormal);
		_btnStartBriefing.AddThemeFontSizeOverride("font_size", 15);
		_btnStartBriefing.AddThemeColorOverride("font_color", new Color(0.96f, 0.98f, 1.0f, 0.65f));
		_btnStartBriefing.AddThemeColorOverride("font_hover_color", new Color(1.0f, 1.0f, 1.0f, 0.92f));
		_btnStartBriefing.AddThemeColorOverride("font_pressed_color", new Color(1.0f, 1.0f, 1.0f, 0.92f));
		_btnStartBriefing.Pressed += () => AlPulsarStartBriefing?.Invoke();
		AddChild(_btnStartBriefing);
	}

	private void ConstruirPanelResultado()
	{
		_panelResultado = new PanelContainer
		{
			Name = "PanelResultadoMision",
			Visible = false,
		};
		_panelResultado.SetAnchorsPreset(Control.LayoutPreset.Center);
		_panelResultado.OffsetLeft = -240;
		_panelResultado.OffsetRight = 240;
		_panelResultado.OffsetTop = -130;
		_panelResultado.OffsetBottom = 130;
		_panelResultado.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.05f, 0.09f, 0.95f),
			BorderColor = new Color(0.28f, 0.90f, 1.0f, 0.92f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomLeft = 12,
			CornerRadiusBottomRight = 12,
			ContentMarginLeft = 22,
			ContentMarginRight = 22,
			ContentMarginTop = 18,
			ContentMarginBottom = 18,
		});

		var vb = new VBoxContainer();
		vb.AddThemeConstantOverride("separation", 12);
		_panelResultado.AddChild(vb);

		_lblResTitulo = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_lblResTitulo.AddThemeFontSizeOverride("font_size", 24);
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(0.35f, 1.0f, 0.62f));
		vb.AddChild(_lblResTitulo);

		_lblResDetalle = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.Word,
		};
		_lblResDetalle.AddThemeFontSizeOverride("font_size", 14);
		_lblResDetalle.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.98f));
		vb.AddChild(_lblResDetalle);

		_btnResPrimario = new Button { CustomMinimumSize = new Vector2(0, 42) };
		_btnResPrimario.Pressed += () =>
		{
			_panelResultado.Visible = false;
			if (_btnResPrimario.Text.Contains("REINTENTAR"))
				AlPulsarReintentar?.Invoke();
			else
				AlPulsarSeguirOpen?.Invoke();
		};
		vb.AddChild(_btnResPrimario);

		_btnResSecundario = new Button { Text = "REPETIR MISIÓN 01 (DESDE EL INICIO)", CustomMinimumSize = new Vector2(0, 42) };
		_btnResSecundario.Pressed += () =>
		{
			_panelResultado.Visible = false;
			if (AlPulsarRepetirDesdeInicio != null) AlPulsarRepetirDesdeInicio.Invoke();
			else AlPulsarReintentar?.Invoke();
		};
		vb.AddChild(_btnResSecundario);

		_btnResLobby = new Button { Text = "VOLVER AL LOBBY [P]", CustomMinimumSize = new Vector2(0, 36) };
		_btnResLobby.Pressed += () =>
		{
			RestaurarTodoInmediato();
			AlPulsarLobby?.Invoke();
		};
		vb.AddChild(_btnResLobby);

		AddChild(_panelResultado);
	}

	private AudioStream CargarAudio(string nombreArchivo)
	{
		if (string.IsNullOrEmpty(nombreArchivo)) return null;
		if (_cacheAudio.TryGetValue(nombreArchivo, out var cached)) return cached;
		string ruta = $"res://assets/audio/mision1/{nombreArchivo}";
		if (!ResourceLoader.Exists(ruta)) return null;
		var st = ResourceLoader.Load<AudioStream>(ruta);
		if (st != null) _cacheAudio[nombreArchivo] = st;
		return st;
	}

	public void EstablecerObjetivo(string detalle, string titulo = "MISIÓN 01 · PERSECUCIÓN EN MARACAY")
	{
		if (_lblObjetivoTitulo != null) _lblObjetivoTitulo.Text = titulo;
		if (_lblObjetivoDetalle != null) _lblObjetivoDetalle.Text = detalle ?? "";
		if (_panelObjetivo != null) _panelObjetivo.Visible = !string.IsNullOrWhiteSpace(detalle);
	}

	public void EstablecerMarcador3D(Vector3? posMundo, string etiqueta, Color color)
	{
		_objetivo3DPos = posMundo;
		_objetivo3DEtiqueta = etiqueta ?? "";
		_objetivo3DColor = color;
		if (_capaMarcador3D != null)
		{
			_capaMarcador3D.Visible = _objetivo3DPos.HasValue || _roceSangre2DTimer > 0.0f;
			_capaMarcador3D.QueueRedraw();
		}
	}

	/// <summary>
	/// Limpia por completo todos los marcadores 3D ("OBJETIVO · RPG"), paneles de objetivo,
	/// radio y alertas al terminar la misión y pasar a Mundo Abierto (Open).
	/// </summary>
	public void LimpiarHudParaMundoAbierto()
	{
		_objetivo3DPos = null;
		_objetivo3DEtiqueta = "";
		_roceSangre2DTimer = 0.0f;
		_colaRadio.Clear();
		_radioSubTimer = 0.0f;
		_playerRadio?.Stop();
		_playerTinnitus?.Stop();
		_playerSlowMo?.Stop();
		_playerVozAvatar?.Stop();
		_playerRoceBala?.Stop();
		_playerBriefing?.Stop();
		if (_panelObjetivo != null) _panelObjetivo.Visible = false;
		if (_panelPuntaje != null) _panelPuntaje.Visible = false;
		if (_panelContadorBajas != null) _panelContadorBajas.Visible = false;
		_marcadoresEnemigos.Clear();
		foreach (var p in _popupsPuntos)
		{
			if (p.lbl != null && IsInstanceValid(p.lbl)) p.lbl.QueueFree();
		}
		_popupsPuntos.Clear();
		if (_panelRadio != null) _panelRadio.Visible = false;
		if (_panelVozAvatar != null) _panelVozAvatar.Visible = false;
		if (_panelAlertaPeligro != null) _panelAlertaPeligro.Visible = false;
		if (_panelResultado != null) _panelResultado.Visible = false;
		if (_capaMarcador3D != null)
		{
			_capaMarcador3D.Visible = false;
			_capaMarcador3D.QueueRedraw();
		}
		_hudPickup = default;
		_indPuma = default;
		_indSalto = default;
		if (_capaHudAnimado != null)
		{
			_capaHudAnimado.Visible = false;
			_capaHudAnimado.QueueRedraw();
		}
	}

	public void ReproducirRadio(string nombreArchivo, string emisor, string texto, bool prioritario = false)
	{
		if (prioritario)
		{
			_colaRadio.Clear();
			_playerRadio?.Stop();
			_radioSubTimer = 0.0f;
			ReproducirRadioAhora(nombreArchivo, emisor, texto);
			return;
		}
		if (_playerRadio != null && _playerRadio.Playing)
		{
			_colaRadio.Enqueue((nombreArchivo, emisor, texto));
			return;
		}
		ReproducirRadioAhora(nombreArchivo, emisor, texto);
	}

	private void ReproducirRadioAhora(string nombreArchivo, string emisor, string texto)
	{
		if (_lblRadioEmisor != null) _lblRadioEmisor.Text = $"📻 {emisor}";
		if (_lblRadioTexto != null) _lblRadioTexto.Text = texto;
		if (_panelRadio != null) _panelRadio.Visible = true;

		var stream = CargarAudio(nombreArchivo);
		if (stream != null && _playerRadio != null)
		{
			_playerRadio.Stream = stream;
			_playerRadio.Play();
			_radioSubTimer = Mathf.Max(2.8f, (float)stream.GetLength() + 0.45f);
		}
		else
		{
			_radioSubTimer = Mathf.Clamp(texto.Length * 0.065f, 3.0f, 7.5f);
		}
	}

	public void ReproducirVozAvatar(string nombreArchivo, string textoSubtitulo)
	{
		if (_lblVozAvatar != null) _lblVozAvatar.Text = textoSubtitulo ?? "";
		if (_panelVozAvatar != null) _panelVozAvatar.Visible = !string.IsNullOrWhiteSpace(textoSubtitulo);
		var stream = CargarAudio(nombreArchivo);
		if (stream != null && _playerVozAvatar != null)
		{
			_playerVozAvatar.Stream = stream;
			_playerVozAvatar.Play();
			_vozAvatarTimer = Mathf.Max(1.9f, (float)stream.GetLength() + 0.45f);
		}
		else
		{
			_vozAvatarTimer = 2.2f;
		}
	}

	public float ReproducirBriefing(string nombreArchivo, string textoSubtitulo)
	{
		if (_lblVozAvatar != null) _lblVozAvatar.Text = textoSubtitulo ?? "";
		if (_panelVozAvatar != null) _panelVozAvatar.Visible = !string.IsNullOrWhiteSpace(textoSubtitulo);
		var stream = CargarAudio(nombreArchivo);
		float dur = 11.5f;
		if (stream != null && _playerBriefing != null)
		{
			_playerBriefing.Stream = stream;
			_playerBriefing.Play();
			dur = Mathf.Max(2.5f, (float)stream.GetLength());
		}
		_vozAvatarTimer = dur + 0.35f;
		return dur;
	}

	public void DetenerBriefing()
	{
		if (_playerBriefing != null && _playerBriefing.Playing) _playerBriefing.Stop();
		if (_btnStartBriefing != null) _btnStartBriefing.Visible = false;
		if (_panelVozAvatar != null && (_playerVozAvatar == null || !_playerVozAvatar.Playing))
		{
			_panelVozAvatar.Visible = false;
			_vozAvatarTimer = 0.0f;
		}
	}

	public void MostrarAlertaPeligro(string texto, bool visible)
	{
		_alertaPeligroActiva = visible && !string.IsNullOrWhiteSpace(texto);
		if (_lblAlertaPeligro != null && _alertaPeligroActiva) _lblAlertaPeligro.Text = texto;
		if (_panelAlertaPeligro != null) _panelAlertaPeligro.Visible = _alertaPeligroActiva;
	}

	public void ActivarCamaraLenta(float escalaObj, float duracionRealSeg, float fadeIn = 0.14f, float fadeOut = 0.36f, bool usarSfxSlowMo = true, float slowMoVolDb = -1.5f)
	{
		_slowMoActivo = true;
		_slowMoUsarSfxOut = usarSfxSlowMo;
		_slowMoEscalaObj = Mathf.Clamp(escalaObj, 0.16f, 0.70f);
		_slowMoDuracion = Mathf.Max(0.4f, duracionRealSeg);
		_slowMoFadeIn = Mathf.Max(0.05f, fadeIn);
		_slowMoFadeOut = Mathf.Max(0.08f, fadeOut);
		_slowMoTiempoTotal = 0.0f;

		if (usarSfxSlowMo)
		{
			var stIn = CargarAudio("mision_slowmo_in.wav");
			if (stIn != null && _playerSlowMo != null)
			{
				_playerSlowMo.VolumeDb = slowMoVolDb;
				_playerSlowMo.Stream = stIn;
				_playerSlowMo.Play();
			}
		}
	}

	private static void AsegurarRecursosSangre()
	{
		if (_sharedGotaMesh == null)
		{
			_sharedGotaMesh = new SphereMesh { Radius = 0.048f, Height = 0.096f, RadialSegments = 6, Rings = 4 };
		}
		if (_sharedMatSangreBrillante == null)
		{
			_sharedMatSangreBrillante = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.96f, 0.06f, 0.05f),
			};
		}
		if (_sharedMatSangreOscura == null)
		{
			_sharedMatSangreOscura = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(0.68f, 0.02f, 0.03f),
			};
		}
		if (_sharedMatChispaRoce == null)
		{
			_sharedMatChispaRoce = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.78f, 0.26f),
			};
		}
	}

	/// <summary>
	/// Dispara un roce dramático de bala en cámara lenta siguiendo al jugador en movimiento (Pickup a 30 m/s o a pie):
	/// proyectil 3D brillante + estela, chispitas/gotas de sangre 3D con inercia + salpicadura 2D en el borde de pantalla,
	/// sonido supersónico y voz ÚNICA ElevenLabs del avatar (0..6).
	/// </summary>
	public void ActivarRoceBalaCamaraLenta(Node3D padre3D, Vector3 origenDisparo, Node3D objetivoJugador, int avatarId)
	{
		if (padre3D == null || !IsInstanceValid(padre3D) || objetivoJugador == null || !IsInstanceValid(objetivoJugador) ||
			EnTrauma || EnCamaraLenta || _roceBalaActivo)
			return;

		LimpiarRoceBala3D();
		AsegurarRecursosSangre();

		Vector3 posCabezaJugador = objetivoJugador.GlobalPosition + Vector3.Up * 1.42f;
		Vector3 dir = posCabezaJugador - origenDisparo;
		if (dir.LengthSquared() < 1.0f) dir = Vector3.Forward;
		dir = dir.Normalized();
		Vector3 right = dir.Cross(Vector3.Up);
		if (right.LengthSquared() < 0.001f) right = Vector3.Right;
		right = right.Normalized();

		_roceObjetivo = objetivoJugador;
		_roceUltPosObj = posCabezaJugador;
		_roceLado = GD.Randf() < 0.5f ? -1.0f : 1.0f;
		_roceDir = dir;
		_roceRight = right;
		_rocePunto = posCabezaJugador + right * (_roceLado * 0.28f) + Vector3.Down * 0.08f;
		_roceInicio = _rocePunto - dir * 10.5f;
		_roceFin = _rocePunto + dir * 7.5f;
		_rocePadre3D = padre3D;
		_roceBalaActivo = true;
		_roceBalaTimer = 0.0f;
		_roceBalaDuracion = 1.05f;
		_roceFlashTimer = 0.85f;
		_roceSangreDisparada = false;

		// Contenedor visual 3D
		_roceRaiz3D = new Node3D { Name = "RoceBalaSlowMoVfx" };
		padre3D.AddChild(_roceRaiz3D);

		_roceBalaVisual = new Node3D { Name = "BalaGlowing" };
		var matNucleo = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.96f, 0.72f),
		};
		var matEstela = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.58f, 0.12f, 0.78f),
		};
		_roceBalaVisual.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.044f, Height = 0.56f, RadialSegments = 6 },
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matNucleo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_roceBalaVisual.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.095f, Height = 3.4f, RadialSegments = 6 },
			Position = new Vector3(0.0f, 0.0f, 1.85f),
			Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f),
			MaterialOverride = matEstela,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_roceRaiz3D.AddChild(_roceBalaVisual);
		_roceBalaVisual.GlobalPosition = _roceInicio;
		_roceBalaVisual.LookAt(_roceFin, Vector3.Up);

		ActivarCamaraLenta(0.18f, 1.25f, fadeIn: 0.08f, fadeOut: 0.32f, usarSfxSlowMo: true, slowMoVolDb: -6.0f);

		var stRoce = CargarAudio("mision_bala_roce.wav");
		if (stRoce != null && _playerRoceBala != null)
		{
			_playerRoceBala.VolumeDb = 2.8f;
			_playerRoceBala.Stream = stRoce;
			_playerRoceBala.Play();
		}

		// Voz ÚNICA del avatar seleccionado (0..6, sin filtro de radio/intercom)
		int idAv = Mathf.Clamp(avatarId, 0, 6);
		int idx = GD.RandRange(1, 3);
		if (idx == _ultimoGrazeIdx) idx = (idx % 3) + 1;
		_ultimoGrazeIdx = idx;
		_roceVozDelay = 0.16f;
		_roceVozArchivo = $"avatar_{idAv}_graze_{idx}.wav";
		_roceVozSub = idx switch
		{
			1 => "\"¡Damn!\"",
			2 => "\"¡Hell! ¡Eso estuvo cerca!\"",
			_ => "\"¡Damn it!\"",
		};
	}

	private void GenerarChispitasSangre()
	{
		if (_roceRaiz3D == null || !IsInstanceValid(_roceRaiz3D)) return;
		int numGotas = _esMovil ? 16 : 26;
		for (int i = 0; i < numGotas; i++)
		{
			bool esChispa = i < 4;
			var mat = esChispa ? _sharedMatChispaRoce : ((i % 3 == 0) ? _sharedMatSangreOscura : _sharedMatSangreBrillante);
			float esc = esChispa ? (float)GD.RandRange(0.75, 1.20) : (float)GD.RandRange(0.75, 1.85);
			var mi = new MeshInstance3D
			{
				Mesh = _sharedGotaMesh,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Scale = Vector3.One * esc,
			};
			_roceRaiz3D.AddChild(mi);
			mi.GlobalPosition = _rocePunto + new Vector3(
				(float)GD.RandRange(-0.08, 0.08),
				(float)GD.RandRange(-0.08, 0.08),
				(float)GD.RandRange(-0.08, 0.08)
			);
			Vector3 vel =
				_roceDir * (float)GD.RandRange(1.8, 4.6) +
				_roceRight * (_roceLado * (float)GD.RandRange(1.6, 3.8)) +
				Vector3.Up * (float)GD.RandRange(0.8, 2.8) +
				new Vector3((float)GD.RandRange(-0.55, 0.55), (float)GD.RandRange(-0.30, 0.45), (float)GD.RandRange(-0.55, 0.55));
			_gotasSangre.Add(new GotaSangre
			{
				Mesh = mi,
				Vel = vel,
				Edad = 0.0f,
				VidaMax = (float)GD.RandRange(0.75, 1.25),
				EscalaBase = esc,
			});
		}

		// Preparar salpicadura carmesí 2D en el borde de la pantalla correspondiente al lado del roce
		_roceSangre2DTimer = 1.45f;
		for (int i = 0; i < _splats2DOffset.Length; i++)
		{
			float edgeX = _roceLado < 0.0f ? (float)GD.RandRange(0.03, 0.24) : (float)GD.RandRange(0.76, 0.97);
			float edgeY = (float)GD.RandRange(0.16, 0.80);
			_splats2DOffset[i] = new Vector2(edgeX, edgeY);
			_splats2DRadio[i] = (float)GD.RandRange(6.0, 22.0);
		}
		_capaMarcador3D?.QueueRedraw();
	}

	private void LimpiarRoceBala3D()
	{
		_roceBalaActivo = false;
		_roceVozDelay = -1.0f;
		_roceObjetivo = null;
		_gotasSangre.Clear();
		_roceBalaVisual = null;
		if (_roceRaiz3D != null && IsInstanceValid(_roceRaiz3D))
		{
			_roceRaiz3D.QueueFree();
		}
		_roceRaiz3D = null;
	}

	public void ActivarTraumaChoque(float duracionSeg, bool conDesmayo)
	{
		_traumaDuracion = Mathf.Max(1.5f, duracionSeg);
		_traumaTimer = _traumaDuracion;
		_intensidadTrauma = 1.0f;
		_desmayoActivo = conDesmayo;
		_desmayoDuracion = conDesmayo ? Mathf.Max(4.8f, duracionSeg) : 0.0f;
		_desmayoTimer = 0.0f;

		var stTin = CargarAudio("mision_tinnitus_pitido.wav");
		if (stTin != null && _playerTinnitus != null)
		{
			_playerTinnitus.Stream = stTin;
			_playerTinnitus.VolumeDb = conDesmayo ? -0.5f : -2.2f;
			_playerTinnitus.Play();
		}
		SetLowPassEstado(true, 460.0f);
	}

	public void MostrarVictoria(string detalle)
	{
		RestaurarTodoInmediato();
		EstablecerObjetivo("");
		EstablecerMarcador3D(null, "", Colors.White);
		Input.MouseMode = Input.MouseModeEnum.Visible;
		string rango = _puntajeTotal >= 7500 ? "S · LEYENDA TÁCTICA"
			: (_puntajeTotal >= 5000 ? "A · ÉLITE"
			: (_puntajeTotal >= 2800 ? "B · VETERANO" : "C · OPERADOR"));
		_lblResTitulo.Text = "★ ¡MISIÓN 01 COMPLETADA! ★";
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.56f));
		_lblResDetalle.Text = $"{detalle}\n\n🏆 PUNTUACIÓN FINAL: {_puntajeTotal:N0} PTS  ·  RANGO {rango}";
		_btnResPrimario.Text = "SEGUIR EN MUNDO ABIERTO (OPEN)";
		_btnResSecundario.Visible = true;
		_panelResultado.Visible = true;
	}

	public void MostrarFallo(string motivo)
	{
		RestaurarTodoInmediato();
		Input.MouseMode = Input.MouseModeEnum.Visible;
		_lblResTitulo.Text = "MISIÓN FALLIDA";
		_lblResTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.32f, 0.28f));
		_lblResDetalle.Text = motivo;
		_btnResPrimario.Text = "REINTENTAR DESDE CHECKPOINT";
		_btnResSecundario.Visible = false;
		_panelResultado.Visible = true;
	}

	public void RestaurarTodoInmediato()
	{
		Engine.TimeScale = 1.0;
		_slowMoActivo = false;
		_intensidadSlowMo = 0.0f;
		_traumaTimer = 0.0f;
		_intensidadTrauma = 0.0f;
		_roceFlashTimer = 0.0f;
		_roceSangre2DTimer = 0.0f;
		_desmayoActivo = false;
		_parpadeoNegro = 0.0f;
		_vozAvatarTimer = 0.0f;
		_alertaPeligroActiva = false;
		if (_playerBriefing != null && _playerBriefing.Playing) _playerBriefing.Stop();
		LimpiarRoceBala3D();
		SetLowPassEstado(false, 20500.0f);
		if (_overlayShader != null) _overlayShader.Visible = false;
		if (_panelVozAvatar != null) _panelVozAvatar.Visible = false;
		if (_panelAlertaPeligro != null) _panelAlertaPeligro.Visible = false;
		if (_btnStartBriefing != null) _btnStartBriefing.Visible = false;
		if (_capaMarcador3D != null)
		{
			_capaMarcador3D.Visible = _objetivo3DPos.HasValue;
			_capaMarcador3D.QueueRedraw();
		}
		_hudPickup.Activo = false;
		_indPuma = default;
		_indPumaBlend = 0.0f;
		_indSalto = default;
		_indSaltoBlend = 0.0f;
		_hitmarkerPickupTimer = 0.0f;
		for (int i = 0; i < _feedPickupSlots.Length; i++) _feedPickupSlots[i].Activo = false;
		for (int i = 0; i < _popsMira.Length; i++) _popsMira[i].Activo = false;
		if (_capaHudAnimado != null)
		{
			_capaHudAnimado.Visible = false;
			_capaHudAnimado.QueueRedraw();
		}
	}

	public override void _Process(double delta)
	{
		// Delta en tiempo REAL (inmune a Engine.TimeScale)
		ulong ahora = Time.GetTicksUsec();
		float dtReal = _ultimoUsec == 0 ? 0.016f : Mathf.Clamp((ahora - _ultimoUsec) / 1_000_000.0f, 0.001f, 0.08f);
		_ultimoUsec = ahora;
		_tiempoReal += dtReal;

		// 0. Animación de combo y popups de puntaje
		if (_comboTimer > 0.0f)
		{
			_comboTimer -= dtReal;
			if (_comboTimer <= 0.0f)
			{
				_comboActual = 1;
				if (_lblPuntajeCombo != null) _lblPuntajeCombo.Text = "";
			}
		}
		if (_puntajeFlashTimer > 0.0f)
		{
			_puntajeFlashTimer -= dtReal;
			if (_lblPuntajeValor != null)
			{
				float f = Mathf.Clamp(_puntajeFlashTimer / 0.35f, 0.0f, 1.0f);
				_lblPuntajeValor.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.24f).Lerp(Colors.White, f * 0.65f));
			}
		}
		if (_bajasFlashTimer > 0.0f)
		{
			_bajasFlashTimer -= dtReal;
			if (_lblBajasTitulo != null)
			{
				float fb = Mathf.Clamp(_bajasFlashTimer / 0.45f, 0.0f, 1.0f);
				_lblBajasTitulo.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f).Lerp(new Color(0.32f, 1.0f, 0.56f), fb));
			}
		}
		for (int i = _popupsPuntos.Count - 1; i >= 0; i--)
		{
			var p = _popupsPuntos[i];
			p.vida += dtReal;
			if (p.vida >= p.vidaMax || p.lbl == null || !IsInstanceValid(p.lbl))
			{
				if (p.lbl != null && IsInstanceValid(p.lbl)) p.lbl.QueueFree();
				_popupsPuntos.RemoveAt(i);
				continue;
			}
			float alpha = p.vida > p.vidaMax * 0.65f
				? Mathf.Clamp(1.0f - (p.vida - p.vidaMax * 0.65f) / (p.vidaMax * 0.35f), 0.0f, 1.0f)
				: 1.0f;
			p.lbl.Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
			_popupsPuntos[i] = p;
		}

		// 1. Cámara lenta suave
		if (_slowMoActivo)
		{
			float prevT = _slowMoTiempoTotal;
			_slowMoTiempoTotal += dtReal;
			float total = _slowMoFadeIn + _slowMoDuracion + _slowMoFadeOut;
			float factor;
			if (_slowMoTiempoTotal < _slowMoFadeIn)
			{
				factor = _slowMoTiempoTotal / _slowMoFadeIn;
			}
			else if (_slowMoTiempoTotal < _slowMoFadeIn + _slowMoDuracion)
			{
				factor = 1.0f;
			}
			else if (_slowMoTiempoTotal < total)
			{
				bool prevOut = prevT < _slowMoFadeIn + _slowMoDuracion;
				if (prevOut && _slowMoUsarSfxOut)
				{
					var stOut = CargarAudio("mision_slowmo_out.wav");
					if (stOut != null && _playerSlowMo != null)
					{
						_playerSlowMo.Stream = stOut;
						_playerSlowMo.Play();
					}
				}
				factor = 1.0f - (_slowMoTiempoTotal - _slowMoFadeIn - _slowMoDuracion) / _slowMoFadeOut;
			}
			else
			{
				factor = 0.0f;
				_slowMoActivo = false;
				Engine.TimeScale = 1.0;
			}

			float smooth = factor * factor * (3.0f - 2.0f * factor);
			_intensidadSlowMo = smooth;
			Engine.TimeScale = _slowMoActivo ? Mathf.Lerp(1.0f, _slowMoEscalaObj, smooth) : 1.0;
		}
		else if (_intensidadSlowMo > 0.0f)
		{
			_intensidadSlowMo = 0.0f;
			if (Mathf.Abs((float)Engine.TimeScale - 1.0f) > 0.001f) Engine.TimeScale = 1.0;
		}

		// 2. Trauma / pitido / audio muffled / desmayo
		if (_traumaTimer > 0.0f)
		{
			_traumaTimer = Mathf.Max(0.0f, _traumaTimer - dtReal);
			float frac = _traumaTimer / Mathf.Max(0.1f, _traumaDuracion);
			_intensidadTrauma = Mathf.Pow(frac, 1.15f);
			// Audio bajo el agua: sube lentamente de 460 Hz -> 20500 Hz
			float cutoff = Mathf.Lerp(20500.0f, 460.0f, Mathf.Pow(frac, 1.35f));
			SetLowPassEstado(frac > 0.02f, cutoff);
		}
		else if (_lowPassHabilitado)
		{
			_intensidadTrauma = 0.0f;
			SetLowPassEstado(false, 20500.0f);
		}

		if (_desmayoActivo)
		{
			_desmayoTimer += dtReal;
			float d = _desmayoDuracion;
			if (_desmayoTimer < 0.75f)
			{
				// Cierre de párpados tras impacto
				_parpadeoNegro = Mathf.Clamp(_desmayoTimer / 0.75f, 0.0f, 1.0f);
			}
			else if (_desmayoTimer < d * 0.56f)
			{
				// Negro total breve (enemigos aprovechan para robar otro vehículo y escapar)
				_parpadeoNegro = 1.0f;
			}
			else if (_desmayoTimer < d)
			{
				// Despertar con parpadeo realista
				float u = (_desmayoTimer - d * 0.56f) / Mathf.Max(0.2f, d * 0.44f);
				float blink = Mathf.Sin(u * Mathf.Pi * 3.0f) * 0.22f * (1.0f - u);
				_parpadeoNegro = Mathf.Clamp(1.0f - u + blink, 0.0f, 1.0f);
			}
			else
			{
				_desmayoActivo = false;
				_parpadeoNegro = 0.0f;
			}
		}

		// 2B. Roce de bala en cámara lenta + chispitas de sangre
		if (_roceFlashTimer > 0.0f)
		{
			_roceFlashTimer = Mathf.Max(0.0f, _roceFlashTimer - dtReal);
		}
		if (_roceSangre2DTimer > 0.0f)
		{
			_roceSangre2DTimer = Mathf.Max(0.0f, _roceSangre2DTimer - dtReal);
		}
		if (_roceVozDelay >= 0.0f)
		{
			_roceVozDelay -= dtReal;
			if (_roceVozDelay < 0.0f && !string.IsNullOrEmpty(_roceVozArchivo))
			{
				ReproducirVozAvatar(_roceVozArchivo, _roceVozSub);
			}
		}
		if (_roceBalaActivo)
		{
			_roceBalaTimer += dtReal;
			// Seguir en vivo al jugador (Pickup a 30 m/s o a pie) para que bala y sangre NUNCA queden atrás de la cámara
			Vector3 deltaObj = Vector3.Zero;
			if (_roceObjetivo != null && IsInstanceValid(_roceObjetivo))
			{
				Vector3 posCabeza = _roceObjetivo.GlobalPosition + Vector3.Up * 1.42f;
				deltaObj = posCabeza - _roceUltPosObj;
				_roceUltPosObj = posCabeza;
				_rocePunto = posCabeza + _roceRight * (_roceLado * 0.28f) + Vector3.Down * 0.08f;
				_roceInicio = _rocePunto - _roceDir * 10.5f;
				_roceFin = _rocePunto + _roceDir * 7.5f;
			}
			float t = Mathf.Clamp(_roceBalaTimer / _roceBalaDuracion, 0.0f, 1.0f);
			if (_roceBalaVisual != null && IsInstanceValid(_roceBalaVisual))
			{
				_roceBalaVisual.GlobalPosition = _roceInicio.Lerp(_roceFin, t);
			}
			if (!_roceSangreDisparada && t >= 0.42f)
			{
				_roceSangreDisparada = true;
				GenerarChispitasSangre();
			}
			// Actualizar gotas de sangre con inercia del vehículo + delta simulado (suspendidas en slow-mo!)
			float dtSim = dtReal * Mathf.Max(0.16f, (float)Engine.TimeScale);
			int vivas = 0;
			for (int i = _gotasSangre.Count - 1; i >= 0; i--)
			{
				var g = _gotasSangre[i];
				if (g.Mesh == null || !IsInstanceValid(g.Mesh))
				{
					_gotasSangre.RemoveAt(i);
					continue;
				}
				g.Edad += dtSim;
				if (g.Edad >= g.VidaMax)
				{
					g.Mesh.Visible = false;
					continue;
				}
				vivas++;
				g.Vel.Y -= 9.8f * dtSim;
				g.Vel *= Mathf.Max(0.0f, 1.0f - dtSim * 1.4f);
				g.Mesh.GlobalPosition += deltaObj * 0.80f + g.Vel * dtSim;
				float u = g.Edad / g.VidaMax;
				g.Mesh.Scale = Vector3.One * (g.EscalaBase * Mathf.Lerp(1.0f, 0.18f, u * u));
			}
			if (t >= 1.0f && vivas == 0 && _roceVozDelay < 0.0f)
			{
				LimpiarRoceBala3D();
			}
		}

		if (_vozAvatarTimer > 0.0f)
		{
			_vozAvatarTimer -= dtReal;
			bool sigueHablando = (_playerVozAvatar != null && _playerVozAvatar.Playing) || (_playerBriefing != null && _playerBriefing.Playing);
			if (_vozAvatarTimer <= 0.0f && !sigueHablando && _panelVozAvatar != null)
			{
				_panelVozAvatar.Visible = false;
			}
		}

		if (_alertaPeligroActiva && _panelAlertaPeligro != null)
		{
			float pulso = 0.72f + 0.28f * Mathf.Sin(_tiempoReal * 16.0f);
			_panelAlertaPeligro.Modulate = new Color(1.0f, pulso, pulso, 1.0f);
		}

		float traumaShader = Mathf.Max(_intensidadTrauma, Mathf.Clamp(_roceFlashTimer / 0.85f, 0.0f, 1.0f) * 0.45f);
		bool mostrarShader = (traumaShader > 0.008f) || (_parpadeoNegro > 0.008f) || (_intensidadSlowMo > 0.008f);
		if (_overlayShader != null)
		{
			_overlayShader.Visible = mostrarShader;
			if (mostrarShader && _matTrauma != null)
			{
				_matTrauma.SetShaderParameter("intensidad_trauma", traumaShader);
				_matTrauma.SetShaderParameter("parpadeo_negro", _parpadeoNegro);
				_matTrauma.SetShaderParameter("intensidad_slowmo", _intensidadSlowMo);
				_matTrauma.SetShaderParameter("tiempo_real", _tiempoReal);
			}
		}

		// 3. Radio cola + subtítulos
		if (_radioSubTimer > 0.0f)
		{
			_radioSubTimer -= dtReal;
			_radioAnim += dtReal * 11.0f;
			if (_lblRadioBarras != null)
			{
				int p = (int)_radioAnim % 4;
				_lblRadioBarras.Text = p switch
				{
					0 => "▂▅▃▇▄▂",
					1 => "▄▂▇▅▂▆",
					2 => "▆▄▂▅▇▃",
					_ => "▃▇▅▂▄▅",
				};
			}
			if (_radioSubTimer <= 0.0f && (_playerRadio == null || !_playerRadio.Playing))
			{
				if (_colaRadio.Count > 0)
				{
					var sig = _colaRadio.Dequeue();
					ReproducirRadioAhora(sig.archivo, sig.emisor, sig.texto);
				}
				else if (_panelRadio != null)
				{
					_panelRadio.Visible = false;
				}
			}
		}

		// 4. Redibujar marcador 3D solo cuando existe un objetivo, enemigos activos o salpicadura de sangre 2D; ocultar si está vacío
		bool hayDibujo3D = _objetivo3DPos.HasValue || _marcadoresEnemigos.Count > 0 || _roceSangre2DTimer > 0.0f;
		if (_capaMarcador3D != null)
		{
			if (_capaMarcador3D.Visible != hayDibujo3D)
			{
				_capaMarcador3D.Visible = hayDibujo3D;
				_capaMarcador3D.QueueRedraw();
			}
			else if (hayDibujo3D)
			{
				_capaMarcador3D.QueueRedraw();
			}
		}

		// 5. Actualizar y redibujar HUD Animado (Pickup M2 .50 + Indicadores Brillantes Puma) solo cuando está activo -> 0 CPU fuera de tramo!
		_puntajeRodante = Mathf.MoveToward(_puntajeRodante, _puntajeTotal, Mathf.Max(220.0f, Mathf.Abs(_puntajeTotal - _puntajeRodante) * 9.0f) * dtReal);
		if (_puntajePopEscala > 0.0f) _puntajePopEscala = Mathf.Max(0.0f, _puntajePopEscala - dtReal * 3.8f);
		if (_vanHitShakeTimer > 0.0f) _vanHitShakeTimer = Mathf.Max(0.0f, _vanHitShakeTimer - dtReal);
		if (_statImpactoPop > 0.0f) _statImpactoPop = Mathf.Max(0.0f, _statImpactoPop - dtReal * 4.2f);
		if (_statGranadaPop > 0.0f) _statGranadaPop = Mathf.Max(0.0f, _statGranadaPop - dtReal * 3.2f);
		if (_statRocePop > 0.0f) _statRocePop = Mathf.Max(0.0f, _statRocePop - dtReal * 3.2f);
		if (_hitmarkerPickupTimer > 0.0f) _hitmarkerPickupTimer = Mathf.Max(0.0f, _hitmarkerPickupTimer - dtReal);
		if (_rafagaVentanaTimer > 0.0f)
		{
			_rafagaVentanaTimer -= dtReal;
			if (_rafagaVentanaTimer <= 0.0f)
			{
				_rafagaImpactoAcum = 0;
				_rafagaPuntosAcum = 0;
			}
		}

		bool hayFeedVivo = false;
		for (int i = 0; i < _feedPickupSlots.Length; i++)
		{
			if (!_feedPickupSlots[i].Activo) continue;
			_feedPickupSlots[i].Edad += dtReal;
			if (_feedPickupSlots[i].Edad >= _feedPickupSlots[i].VidaMax) _feedPickupSlots[i].Activo = false;
			else hayFeedVivo = true;
		}
		bool hayPopMira = false;
		for (int i = 0; i < _popsMira.Length; i++)
		{
			if (!_popsMira[i].Activo) continue;
			_popsMira[i].Edad += dtReal;
			if (_popsMira[i].Edad >= _popsMira[i].VidaMax) _popsMira[i].Activo = false;
			else hayPopMira = true;
		}

		float indObj = _indPuma.Tipo != TipoIndicadorPuma.Ninguno ? 1.0f : 0.0f;
		_indPumaBlend = Mathf.MoveToward(_indPumaBlend, indObj, dtReal * 6.5f);

		float saltoObj = _indSalto.Activo ? 1.0f : 0.0f;
		_indSaltoBlend = Mathf.MoveToward(_indSaltoBlend, saltoObj, dtReal * 7.0f);

		bool hayHudAnimado = _hudPickup.Activo || _indPuma.EnPuma || _indPuma.Tipo != TipoIndicadorPuma.Ninguno || _indPumaBlend > 0.01f || _indSalto.Activo || _indSaltoBlend > 0.01f || _hitmarkerPickupTimer > 0.0f || hayFeedVivo || hayPopMira;
		if (_capaHudAnimado != null)
		{
			if (_capaHudAnimado.Visible != hayHudAnimado)
			{
				_capaHudAnimado.Visible = hayHudAnimado;
			}
			if (hayHudAnimado)
			{
				_capaHudAnimado.QueueRedraw();
			}
		}
	}

	private void DibujarHudAnimado()
	{
		var vp = GetViewport();
		if (vp == null || _capaHudAnimado == null) return;
		Vector2 vpSz = vp.GetVisibleRect().Size;
		if (vpSz.X < 100.0f || vpSz.Y < 100.0f) return;
		var font = ThemeDB.FallbackFont;
		if (font == null) return;

		if (_hudPickup.Activo)
		{
			DibujarHudPickupAnimado(vpSz, font);
		}
		if (_hitmarkerPickupTimer > 0.0f)
		{
			DibujarHitmarkerPickup(vpSz);
		}
		DibujarPopsMiraCentro(vpSz, font);

		if (_indPuma.EnPuma || _indPuma.Tipo != TipoIndicadorPuma.Ninguno || _indPumaBlend > 0.01f)
		{
			DibujarIndicadoresPumaBrillantes(vp, vpSz, font);
		}
		if (_indSalto.Activo || _indSaltoBlend > 0.01f)
		{
			DibujarIndicadorSaltoMotoBrillante(vp, vpSz, font);
		}
	}

	/// <summary>
	/// Indicador brillante (colores claros luminosos: cian eléctrico + amarillo sol + verde menta)
	/// para aproximación de rampas de salto en Moto y zona exacta de aterrizaje en el aire (Fase 6).
	/// </summary>
	private void DibujarIndicadorSaltoMotoBrillante(Viewport vp, Vector2 vpSz, Font font)
	{
		float a = _indSaltoBlend;
		if (a <= 0.01f) return;
		float s = _esMovil ? Mathf.Clamp(vpSz.Y / 520.0f, 0.82f, 1.05f) : 1.0f;
		bool aire = _indSalto.EnElAire;
		float pulso = 0.5f + 0.5f * Mathf.Sin(_tiempoReal * (aire ? 15.0f : 10.5f));

		Color colCian = new Color(0.42f, 0.97f, 1.0f, a);
		Color colOro = new Color(1.0f, 0.95f, 0.44f, a);
		Color colMenta = new Color(0.46f, 1.0f, 0.78f, a);
		Color colPrim = aire ? colMenta : colCian;
		Color colSec = colOro;
		Color colBrillo = colPrim.Lerp(colSec, pulso);

		float bw = Mathf.Min(vpSz.X - 60.0f, (_esMovil ? 440.0f : 510.0f) * s);
		float bh = 62.0f * s;
		float bx = (vpSz.X - bw) * 0.5f;
		float by = (_esMovil ? 82.0f : 94.0f) + (1.0f - a) * -16.0f;

		// Halo luminoso + panel claro semitransparente + bordes brillantes
		_capaHudAnimado.DrawRect(new Rect2(bx - 4.0f, by - 4.0f, bw + 8.0f, bh + 8.0f), new Color(colBrillo.R, colBrillo.G, colBrillo.B, (0.20f + 0.14f * pulso) * a), true);
		_capaHudAnimado.DrawRect(new Rect2(bx, by, bw, bh), new Color(0.14f, 0.28f, 0.36f, 0.78f * a), true);
		_capaHudAnimado.DrawRect(new Rect2(bx, by, bw, bh), colBrillo, false, 2.6f);
		_capaHudAnimado.DrawRect(new Rect2(bx + 2.0f, by + 2.0f, bw - 4.0f, 4.0f * s), colPrim, true);

		// Chevrones ascendentes animados (^^^) a ambos lados del banner
		float faseUp = (_tiempoReal * 4.5f) % 1.0f;
		float[] ladosX = { bx + 28.0f * s, bx + bw - 28.0f * s };
		foreach (float cx in ladosX)
		{
			for (int k = 0; k < 3; k++)
			{
				float fk = (faseUp + k * 0.33f) % 1.0f;
				float cy = by + bh - 12.0f * s - fk * (bh - 22.0f * s);
				float ak = Mathf.Sin(fk * Mathf.Pi) * a;
				Color ck = Colors.White.Lerp(colSec, 0.45f);
				ck.A = ak;
				float rr = 8.0f * s;
				_capaHudAnimado.DrawLine(new Vector2(cx - rr, cy + rr * 0.55f), new Vector2(cx, cy - rr * 0.45f), ck, 2.8f * s);
				_capaHudAnimado.DrawLine(new Vector2(cx, cy - rr * 0.45f), new Vector2(cx + rr, cy + rr * 0.55f), ck, 2.8f * s);
			}
		}

		// Textos claros de aproximación / vuelo + aterrizaje
		int fTit = Mathf.Max(13, Mathf.RoundToInt((_esMovil ? 15.0f : 17.0f) * s));
		int fSub = Mathf.Max(10, Mathf.RoundToInt((_esMovil ? 11.5f : 12.5f) * s));
		string tit = aire
			? $"🚀 ¡EN EL AIRE! · ALTURA {_indSalto.AlturaAireM:F1}m · ATERRIZA EN {_indSalto.TiempoAterrizajeSeg:F1}s"
			: $"🚀 ¡RAMPA DE SALTO A {_indSalto.DistanciaRampaM:F0}m! · ¡ACELERA Y ALINÉATE!";
		string sub = aire
			? $"◎ ZONA DE ATERRIZAJE MARCADA ADELANTE · DISTANCIA EST. {_indSalto.DistanciaSaltoEstM:F0}m"
			: $"⚡ VELOCIDAD {Mathf.RoundToInt(_indSalto.VelocidadKmh)} KM/H · ATERRIZAJE EST. ~{_indSalto.DistanciaSaltoEstM:F0}m (+350 PTS)";

		Vector2 tSz = font.GetStringSize(tit, HorizontalAlignment.Left, -1, fTit);
		_capaHudAnimado.DrawStringOutline(font, new Vector2(bx + (bw - tSz.X) * 0.5f, by + 27.0f * s), tit, HorizontalAlignment.Left, -1, fTit, 3, new Color(0.02f, 0.08f, 0.14f, 0.92f * a));
		_capaHudAnimado.DrawString(font, new Vector2(bx + (bw - tSz.X) * 0.5f, by + 27.0f * s), tit, HorizontalAlignment.Left, -1, fTit, Colors.White.Lerp(colPrim, 0.28f));

		Vector2 sSz = font.GetStringSize(sub, HorizontalAlignment.Left, -1, fSub);
		_capaHudAnimado.DrawStringOutline(font, new Vector2(bx + (bw - sSz.X) * 0.5f, by + 46.0f * s), sub, HorizontalAlignment.Left, -1, fSub, 2, new Color(0.02f, 0.06f, 0.10f, 0.90f * a));
		_capaHudAnimado.DrawString(font, new Vector2(bx + (bw - sSz.X) * 0.5f, by + 46.0f * s), sub, HorizontalAlignment.Left, -1, fSub, colSec.Lerp(Colors.White, 0.30f));

		// Barra inferior de proximidad / vuelo
		float barFrac = aire
			? Mathf.Clamp(1.0f - _indSalto.TiempoAterrizajeSeg / 1.8f, 0.08f, 1.0f)
			: Mathf.Clamp(1.0f - _indSalto.DistanciaRampaM / 55.0f, 0.08f, 1.0f);
		_capaHudAnimado.DrawRect(new Rect2(bx + 12.0f, by + bh - 8.0f * s, (bw - 24.0f) * barFrac, 4.0f * s), colBrillo, true);

		// Proyecciones 3D: entrada de rampa + trayectoria + punto exacto de aterrizaje!
		var cam = vp.GetCamera3D();
		if (cam != null && IsInstanceValid(cam))
		{
			if (!aire && _indSalto.PosRampa3D.HasValue)
			{
				DibujarAnillo3DBrillante(cam, vpSz, font, _indSalto.PosRampa3D.Value,
					"▲ ¡SALTO!", colCian, colOro, 0.0f, a, s);
			}
			if (_indSalto.PosAterrizaje3D.HasValue)
			{
				string etqLand = aire
					? $"◎ ATERRIZAJE ({_indSalto.TiempoAterrizajeSeg:F1}s)"
					: "◎ ZONA ATERRIZAJE";
				DibujarAnillo3DBrillante(cam, vpSz, font, _indSalto.PosAterrizaje3D.Value,
					etqLand, colMenta, colOro, 0.0f, a, s);

				// Arco guía luminoso proyectado en pantalla desde la moto/rampa hasta el punto de aterrizaje
				Vector3? origenArc = aire ? _indSalto.PosMoto3D : _indSalto.PosRampa3D;
				if (origenArc.HasValue)
				{
					Vector3 pA = origenArc.Value;
					Vector3 pB = _indSalto.PosAterrizaje3D.Value;
					float peakH = aire ? Mathf.Max(1.0f, _indSalto.AlturaAireM * 0.45f) : 3.2f;
					Vector2? prevPt = null;
					for (int step = 0; step <= 8; step++)
					{
						float u = step / 8.0f;
						Vector3 pw = pA.Lerp(pB, u) + Vector3.Up * (Mathf.Sin(u * Mathf.Pi) * peakH);
						if (cam.IsPositionBehind(pw)) { prevPt = null; continue; }
						Vector2 ps = cam.UnprojectPosition(pw);
						if (prevPt.HasValue && (step % 2 == 1))
						{
							_capaHudAnimado.DrawLine(prevPt.Value, ps, new Color(colMenta.R, colMenta.G, colMenta.B, 0.82f * a), 2.6f * s);
						}
						prevPt = ps;
					}
				}
			}
		}
	}

	private void DibujarHudPickupAnimado(Vector2 vpSz, Font font)
	{
		float s = _esMovil ? Mathf.Clamp(vpSz.Y / 520.0f, 0.80f, 1.05f) : 1.0f;
		float x = 16.0f;
		float y = _esMovil ? 172.0f * s : 186.0f;
		float w = _esMovil ? 248.0f * s : 284.0f;
		float h = _esMovil ? 178.0f * s : 196.0f;

		// Paleta clara y brillante con fondo semitransparente nítido para máxima legibilidad y estilo vivo
		Color colCian = new Color(0.42f, 0.96f, 1.0f, 0.96f);
		Color colMenta = new Color(0.44f, 1.0f, 0.74f, 0.98f);
		Color colOro = new Color(1.0f, 0.93f, 0.42f, 0.98f);
		Color colCoral = new Color(1.0f, 0.52f, 0.64f, 0.98f);
		Color colBg = new Color(0.05f, 0.09f, 0.16f, 0.78f);

		float pulso = 0.5f + 0.5f * Mathf.Sin(_tiempoReal * 6.5f);
		Color colBorde = _hudPickup.GranadaActiva
			? colCoral.Lerp(colOro, 0.5f + 0.5f * Mathf.Sin(_tiempoReal * 18.0f))
			: colCian.Lerp(colMenta, pulso * 0.45f);

		// Fondo principal + borde brillante + línea de escaneo animada (ultra ligera)
		var rectPanel = new Rect2(x, y, w, h);
		_capaHudAnimado.DrawRect(rectPanel, colBg, true);
		_capaHudAnimado.DrawRect(rectPanel, colBorde, false, 2.0f);
		_capaHudAnimado.DrawRect(new Rect2(x, y, 4.5f * s, h), colBorde, true);

		// Barra superior de luz deslizante (scanline animada)
		float scanX = x + 6.0f + ((_tiempoReal * 95.0f) % Mathf.Max(20.0f, w - 58.0f));
		_capaHudAnimado.DrawRect(new Rect2(scanX, y + 1.0f, 44.0f * s, 2.5f), new Color(1.0f, 1.0f, 1.0f, 0.75f), true);

		float pad = 11.0f * s;
		float cy = y + 19.0f * s;

		// 1. Encabezado: Modo + Velocidad en vivo + Estado Granada/Piloto
		int fSm = Mathf.Max(10, Mathf.RoundToInt(11.0f * s));
		int fMd = Mathf.Max(11, Mathf.RoundToInt(13.0f * s));
		int fLg = Mathf.Max(15, Mathf.RoundToInt((18.0f + _puntajePopEscala * 3.5f) * s));

		string estadoTag = _hudPickup.EsquivandoGranada
			? "⚡ ESQUIVANDO GRANADA"
			: (_hudPickup.GranadaActiva ? "⚠ ¡GRANADA EN VÍA!" : "🎯 PERSECUCIÓN M2 .50");
		Color colEstado = _hudPickup.GranadaActiva ? colCoral : colCian;
		_capaHudAnimado.DrawStringOutline(font, new Vector2(x + pad, cy), estadoTag, HorizontalAlignment.Left, -1, fSm, 2, new Color(0, 0, 0, 0.85f));
		_capaHudAnimado.DrawString(font, new Vector2(x + pad, cy), estadoTag, HorizontalAlignment.Left, -1, fSm, colEstado);

		string velTxt = $"{Mathf.RoundToInt(_hudPickup.VelocidadKmh)} KM/H";
		Vector2 velSz = font.GetStringSize(velTxt, HorizontalAlignment.Left, -1, fSm);
		_capaHudAnimado.DrawString(font, new Vector2(x + w - pad - velSz.X, cy), velTxt, HorizontalAlignment.Left, -1, fSm, colMenta);

		// 2. Puntuación rodante (odómetro suave) + Combo multiplicador + Barra de energía de combo
		cy += 24.0f * s;
		int ptsMostrados = Mathf.RoundToInt(_puntajeRodante);
		string ptsTxt = $"★ {ptsMostrados:N0} PTS";
		Color colPts = colOro.Lerp(Colors.White, _puntajePopEscala * 0.65f);
		_capaHudAnimado.DrawStringOutline(font, new Vector2(x + pad, cy), ptsTxt, HorizontalAlignment.Left, -1, fLg, 3, new Color(0, 0, 0, 0.90f));
		_capaHudAnimado.DrawString(font, new Vector2(x + pad, cy), ptsTxt, HorizontalAlignment.Left, -1, fLg, colPts);

		if (_comboActual > 1 && _comboTimer > 0.0f)
		{
			Color colCombo = _comboActual >= 6 ? colCoral : (_comboActual >= 4 ? colOro : colMenta);
			string comboTxt = $"×{_comboActual} COMBO";
			Vector2 cSz = font.GetStringSize(comboTxt, HorizontalAlignment.Left, -1, fMd);
			float cx = x + w - pad - cSz.X - 10.0f * s;
			float cw = cSz.X + 10.0f * s;
			float ch = 18.0f * s;
			var rCombo = new Rect2(cx, cy - 14.5f * s, cw, ch);
			_capaHudAnimado.DrawRect(rCombo, new Color(colCombo.R, colCombo.G, colCombo.B, 0.24f + 0.14f * pulso), true);
			_capaHudAnimado.DrawRect(rCombo, colCombo, false, 1.5f);
			_capaHudAnimado.DrawStringOutline(font, new Vector2(cx + 5.0f * s, cy - 1.5f * s), comboTxt, HorizontalAlignment.Left, -1, fMd, 2, new Color(0, 0, 0, 0.9f));
			_capaHudAnimado.DrawString(font, new Vector2(cx + 5.0f * s, cy - 1.5f * s), comboTxt, HorizontalAlignment.Left, -1, fMd, colCombo);
		}

		// Barra de tiempo del combo
		cy += 6.0f * s;
		float barW = w - pad * 2.0f;
		float comboFrac = _comboActual > 1 ? Mathf.Clamp(_comboTimer / 5.5f, 0.0f, 1.0f) : 0.0f;
		_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW, 3.5f * s), new Color(1.0f, 1.0f, 1.0f, 0.14f), true);
		if (comboFrac > 0.01f)
		{
			Color colBarC = _comboActual >= 6 ? colCoral : (_comboActual >= 4 ? colOro : colMenta);
			_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW * comboFrac, 3.5f * s), colBarC, true);
		}

		// 3. Mini-tramo animado de persecución (Pickup cian persiguiendo Minivan coral + distancia real en metros)
		cy += 18.0f * s;
		string distTxt = $"MINIVAN A {_hudPickup.DistanciaMinivanM:F0}m · RUTA {Mathf.RoundToInt(_hudPickup.FracProgresoRuta * 100.0f)}%";
		_capaHudAnimado.DrawString(font, new Vector2(x + pad, cy), distTxt, HorizontalAlignment.Left, -1, fSm, new Color(0.88f, 0.96f, 1.0f));

		cy += 7.0f * s;
		float trackH = 11.0f * s;
		_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW, trackH), new Color(0.10f, 0.16f, 0.26f, 0.90f), true);
		_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW, trackH), new Color(0.45f, 0.85f, 1.0f, 0.45f), false, 1.0f);

		// Líneas de velocidad animadas sobre la carretera
		float dashOff = (_tiempoReal * 55.0f) % 18.0f;
		for (float dx = barW - dashOff; dx > 4.0f; dx -= 18.0f)
		{
			_capaHudAnimado.DrawRect(new Rect2(x + pad + dx, cy + trackH * 0.44f, 7.0f, 1.6f), new Color(0.75f, 0.95f, 1.0f, 0.35f), true);
		}

		float vanX = x + pad + Mathf.Clamp(0.18f + _hudPickup.FracProgresoRuta * 0.78f, 0.18f, 0.96f) * barW;
		float sepNorm = Mathf.Clamp(_hudPickup.DistanciaMinivanM / 75.0f, 0.05f, 0.32f);
		float pickX = Mathf.Max(x + pad + 6.0f, vanX - sepNorm * barW);
		// Progreso iluminado detrás de la Pickup
		_capaHudAnimado.DrawRect(new Rect2(x + pad + 1.0f, cy + 2.0f, Mathf.Max(2.0f, pickX - (x + pad)), trackH - 4.0f), new Color(0.36f, 0.92f, 1.0f, 0.55f), true);
		// Icono Pickup (cian luminoso) y Minivan (coral/rojo luminoso)
		_capaHudAnimado.DrawCircle(new Vector2(pickX, cy + trackH * 0.5f), 4.5f * s, colCian);
		_capaHudAnimado.DrawCircle(new Vector2(vanX, cy + trackH * 0.5f), (4.8f + (_vanHitShakeTimer > 0.0f ? 2.2f : 0.0f)) * s, _vanHitShakeTimer > 0.0f ? Colors.White : colCoral);

		// 4. Integridad / Daño de la Minivan (barra segmentada con sacudida al impactar)
		cy += trackH + 15.0f * s;
		float shakeX = _vanHitShakeTimer > 0.0f ? Mathf.Sin(_tiempoReal * 65.0f) * 3.0f * (_vanHitShakeTimer / 0.2f) : 0.0f;
		string vanHpLbl = $"BLINDAJE MINIVAN · {Mathf.RoundToInt(_hudPickup.FracIntegridadVan * 100.0f)}%";
		_capaHudAnimado.DrawString(font, new Vector2(x + pad + shakeX, cy), vanHpLbl, HorizontalAlignment.Left, -1, fSm, _vanHitShakeTimer > 0.0f ? colOro : new Color(1.0f, 0.76f, 0.80f));

		cy += 5.0f * s;
		float hpBarH = 7.0f * s;
		_capaHudAnimado.DrawRect(new Rect2(x + pad + shakeX, cy, barW, hpBarH), new Color(0.18f, 0.08f, 0.12f, 0.90f), true);
		Color colHpVan = _vanHitShakeTimer > 0.0f
			? Colors.White
			: colCoral.Lerp(colOro, Mathf.Clamp(_hudPickup.FracIntegridadVan, 0.0f, 1.0f) * 0.55f);
		_capaHudAnimado.DrawRect(new Rect2(x + pad + shakeX, cy, barW * Mathf.Clamp(_hudPickup.FracIntegridadVan, 0.04f, 1.0f), hpBarH), colHpVan, true);

		// 5. Cuadrícula 2×2 de estadísticas en vivo con micro-pop al incrementar
		cy += hpBarH + 17.0f * s;
		float col2X = x + pad + barW * 0.52f;
		int prec = _hudPickup.DisparosTotales > 0
			? Mathf.Clamp(Mathf.RoundToInt(100.0f * _hudPickup.ImpactosTotales / _hudPickup.DisparosTotales), 0, 100)
			: 0;

		Color cImp = colOro.Lerp(Colors.White, _statImpactoPop * 0.75f);
		string txtImp = $"🎯 HITS: {_hudPickup.ImpactosTotales} ({prec}%)";
		_capaHudAnimado.DrawString(font, new Vector2(x + pad, cy - _statImpactoPop * 2.5f), txtImp, HorizontalAlignment.Left, -1, fSm, cImp);

		Color cGran = colMenta.Lerp(Colors.White, _statGranadaPop * 0.75f);
		string txtGran = $"💣 GRAN: {_hudPickup.GranadasEsquivadas}E / {_hudPickup.GranadasDestruidas}D";
		_capaHudAnimado.DrawString(font, new Vector2(col2X, cy - _statGranadaPop * 2.5f), txtGran, HorizontalAlignment.Left, -1, fSm, cGran);

		cy += 17.0f * s;
		Color cRacha = _hudPickup.RachaImpactos >= 5 ? colMenta : colCian;
		string txtRacha = $"🔥 RACHA: {_hudPickup.RachaImpactos}";
		_capaHudAnimado.DrawString(font, new Vector2(x + pad, cy), txtRacha, HorizontalAlignment.Left, -1, fSm, cRacha);

		Color cRoce = new Color(0.84f, 0.92f, 1.0f).Lerp(colOro, _statRocePop);
		string txtRoce = $"💨 ROCES: {_hudPickup.RocesSobrevividos}";
		_capaHudAnimado.DrawString(font, new Vector2(col2X, cy - _statRocePop * 2.5f), txtRoce, HorizontalAlignment.Left, -1, fSm, cRoce);

		// 6. Barra viva de Cadencia / Ráfaga M2 .50 Cal
		cy += 8.0f * s;
		float heat = Mathf.Clamp(_hudPickup.CalorCanon, 0.0f, 1.0f);
		_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW, 4.5f * s), new Color(1.0f, 1.0f, 1.0f, 0.14f), true);
		if (heat > 0.01f)
		{
			Color colHeat = colCian.Lerp(colOro, heat).Lerp(colCoral, Mathf.Max(0.0f, heat - 0.55f) * 2.0f);
			_capaHudAnimado.DrawRect(new Rect2(x + pad, cy, barW * heat, 4.5f * s), colHeat, true);
		}

		// 7. Feed animado de puntos ganados debajo de la tarjeta (slide-in elástico + fade-out, 0 GC!)
		float feedY = y + h + 8.0f * s;
		int fFeed = Mathf.Max(11, Mathf.RoundToInt(12.5f * s));
		for (int i = 0; i < _feedPickupSlots.Length; i++)
		{
			ref var sl = ref _feedPickupSlots[i];
			if (!sl.Activo) continue;
			float tIn = Mathf.Clamp(sl.Edad / 0.18f, 0.0f, 1.0f);
			float easeIn = 1.0f - Mathf.Pow(1.0f - tIn, 3.0f);
			float alpha = sl.Edad > sl.VidaMax * 0.65f
				? Mathf.Clamp(1.0f - (sl.Edad - sl.VidaMax * 0.65f) / (sl.VidaMax * 0.35f), 0.0f, 1.0f)
				: 1.0f;
			float slideX = x + (1.0f - easeIn) * -32.0f;
			float rowH = 22.0f * s;
			string linea = sl.Puntos > 0
				? $"{sl.Icono} +{sl.Puntos} pts · {sl.Texto}"
				: $"{sl.Icono} {sl.Texto}";
			Vector2 lSz = font.GetStringSize(linea, HorizontalAlignment.Left, -1, fFeed);
			float pillW = Mathf.Min(w + 26.0f, lSz.X + 20.0f * s);
			Color c = sl.ColorBrillo;
			_capaHudAnimado.DrawRect(new Rect2(slideX, feedY, pillW, rowH), new Color(0.06f, 0.11f, 0.18f, 0.78f * alpha), true);
			_capaHudAnimado.DrawRect(new Rect2(slideX, feedY, 3.5f * s, rowH), new Color(c.R, c.G, c.B, alpha), true);
			_capaHudAnimado.DrawStringOutline(font, new Vector2(slideX + 9.0f * s, feedY + rowH * 0.74f), linea, HorizontalAlignment.Left, -1, fFeed, 2, new Color(0, 0, 0, 0.90f * alpha));
			_capaHudAnimado.DrawString(font, new Vector2(slideX + 9.0f * s, feedY + rowH * 0.74f), linea, HorizontalAlignment.Left, -1, fFeed, new Color(c.R, c.G, c.B, alpha));
			feedY += rowH + 4.0f * s;
		}
	}

	private void DibujarHitmarkerPickup(Vector2 vpSz)
	{
		Vector2 c = vpSz * 0.5f;
		float t = Mathf.Clamp(_hitmarkerPickupTimer / (_hitmarkerPickupCrit ? 0.28f : 0.15f), 0.0f, 1.0f);
		float d1 = 7.0f + (1.0f - t) * 4.0f;
		float d2 = (_hitmarkerPickupCrit ? 22.0f : 16.0f) + (1.0f - t) * 6.0f;
		Color col = _hitmarkerPickupCrit
			? new Color(0.45f, 1.0f, 0.78f, t)
			: new Color(1.0f, 0.95f, 0.45f, t);
		float g = _hitmarkerPickupCrit ? 3.0f : 2.2f;
		_capaHudAnimado.DrawLine(c + new Vector2(-d1, -d1), c + new Vector2(-d2, -d2), col, g);
		_capaHudAnimado.DrawLine(c + new Vector2(d1, -d1), c + new Vector2(d2, -d2), col, g);
		_capaHudAnimado.DrawLine(c + new Vector2(-d1, d1), c + new Vector2(-d2, d2), col, g);
		_capaHudAnimado.DrawLine(c + new Vector2(d1, d1), c + new Vector2(d2, d2), col, g);
		if (_hitmarkerPickupCrit)
		{
			_capaHudAnimado.DrawArc(c, 18.0f + (1.0f - t) * 18.0f, 0.0f, Mathf.Tau, 20, new Color(col.R, col.G, col.B, t * 0.65f), 2.0f);
		}
	}

	private void DibujarPopsMiraCentro(Vector2 vpSz, Font font)
	{
		Vector2 c = vpSz * 0.5f;
		int fSz = _esMovil ? 15 : 16;
		for (int i = 0; i < _popsMira.Length; i++)
		{
			ref var pm = ref _popsMira[i];
			if (!pm.Activo) continue;
			float u = Mathf.Clamp(pm.Edad / pm.VidaMax, 0.0f, 1.0f);
			float alpha = u < 0.65f ? 1.0f : Mathf.Clamp(1.0f - (u - 0.65f) / 0.35f, 0.0f, 1.0f);
			Vector2 pos = c + pm.OffsetBase + new Vector2(0.0f, -u * 30.0f);
			Vector2 ts = font.GetStringSize(pm.Texto, HorizontalAlignment.Left, -1, fSz);
			Vector2 tp = pos - new Vector2(ts.X * 0.5f, 0.0f);
			Color col = new Color(pm.Color.R, pm.Color.G, pm.Color.B, alpha);
			_capaHudAnimado.DrawStringOutline(font, tp, pm.Texto, HorizontalAlignment.Left, -1, fSz, 3, new Color(0, 0, 0, 0.88f * alpha));
			_capaHudAnimado.DrawString(font, tp, pm.Texto, HorizontalAlignment.Left, -1, fSz, col);
		}
	}

	/// <summary>
	/// Indicadores tácticos animados en COLORES CLAROS PERO BRILLANTES para el tramo del Minitanque Puma:
	/// - Aplastar Moto: Amarillo eléctrico claro + Verde menta neón + Blanco brillante + chevrones animados hacia el lado.
	/// - Esquivar Camioneta Negra: Cian eléctrico claro + Coral neón claro + Ámbar brillante + barra de proximidad y escape.
	/// - Chip compacto de Autofire 30mm siempre visible mientras conduces el Puma.
	/// </summary>
	private void DibujarIndicadoresPumaBrillantes(Viewport vp, Vector2 vpSz, Font font)
	{
		float s = _esMovil ? Mathf.Clamp(vpSz.Y / 520.0f, 0.82f, 1.05f) : 1.0f;

		// 1. Chip compacto luminoso de estado AUTOFIRE 30mm del Minitanque (izquierda, debajo del puntaje)
		if (_indPuma.EnPuma)
		{
			float bx = 18.0f;
			float by = _esMovil ? 228.0f : 242.0f;
			bool locked = _indPuma.AutoFireActivo && !string.IsNullOrEmpty(_indPuma.BlancoAutoFire);
			Color colChip = locked
				? new Color(0.46f, 1.0f, 0.78f, 0.98f)
				: new Color(0.54f, 0.95f, 1.0f, 0.92f);
			string txtChip = locked
				? $"🎯 AUTOFIRE 9 CAÑONES · FIJADO: {_indPuma.BlancoAutoFire}"
				: "🎯 AUTOFIRE 9 CAÑONES · ESCANEANDO ENEMIGOS";
			int fChip = Mathf.Max(11, Mathf.RoundToInt(12.5f * s));
			Vector2 cSz = font.GetStringSize(txtChip, HorizontalAlignment.Left, -1, fChip);
			float bw = cSz.X + 26.0f * s;
			float bh = 25.0f * s;
			float pChip = 0.65f + 0.35f * Mathf.Sin(_tiempoReal * (locked ? 14.0f : 4.5f));

			_capaHudAnimado.DrawRect(new Rect2(bx, by, bw, bh), new Color(0.10f, 0.22f, 0.28f, 0.72f), true);
			_capaHudAnimado.DrawRect(new Rect2(bx, by, bw, bh), new Color(colChip.R, colChip.G, colChip.B, pChip), false, 2.0f);
			_capaHudAnimado.DrawCircle(new Vector2(bx + 10.0f * s, by + bh * 0.5f), (4.2f + (locked ? 1.5f * pChip : 0.0f)) * s, colChip);
			_capaHudAnimado.DrawStringOutline(font, new Vector2(bx + 20.0f * s, by + bh * 0.72f), txtChip, HorizontalAlignment.Left, -1, fChip, 2, new Color(0.02f, 0.06f, 0.10f, 0.92f));
			_capaHudAnimado.DrawString(font, new Vector2(bx + 20.0f * s, by + bh * 0.72f), txtChip, HorizontalAlignment.Left, -1, fChip, Colors.White.Lerp(colChip, 0.35f));
		}

		// 2. Indicador principal brillante (Aplastar Moto o Esquivar Camioneta Negra)
		if (_indPuma.Tipo == TipoIndicadorPuma.Ninguno || _indPumaBlend <= 0.01f) return;

		bool esCamioneta = _indPuma.Tipo == TipoIndicadorPuma.EsquivarCamioneta;
		float a = _indPumaBlend;
		float urg = Mathf.Clamp(_indPuma.Urgencia, 0.25f, 1.0f);
		float freq = esCamioneta ? Mathf.Lerp(10.0f, 22.0f, urg) : 11.5f;
		float pulso = 0.5f + 0.5f * Mathf.Sin(_tiempoReal * freq);

		// Colores CLAROS PERO BRILLANTES (cero tonos oscuros!)
		Color colPrim = esCamioneta
			? new Color(0.40f, 0.97f, 1.0f, a)   // Cian eléctrico claro
			: new Color(1.0f, 0.96f, 0.44f, a);  // Amarillo sol eléctrico claro
		Color colSec = esCamioneta
			? new Color(1.0f, 0.52f, 0.68f, a)   // Coral / rosa neón claro
			: new Color(0.45f, 1.0f, 0.76f, a);  // Verde menta neón claro
		Color colBrillo = colPrim.Lerp(colSec, pulso);
		Color colFondoClaro = esCamioneta
			? new Color(0.18f, 0.32f, 0.42f, 0.78f * a)
			: new Color(0.24f, 0.34f, 0.22f, 0.78f * a);

		// Banner superior-central vibrante con efecto pop-in y bordes luminosos
		float bwBanner = Mathf.Min(vpSz.X - 60.0f, (_esMovil ? 440.0f : 520.0f) * s);
		float bhBanner = (esCamioneta ? 64.0f : 56.0f) * s;
		float bxBanner = (vpSz.X - bwBanner) * 0.5f;
		float byBanner = (_esMovil ? 82.0f : 96.0f) + (1.0f - a) * -18.0f;

		// Halo exterior brillante suave
		_capaHudAnimado.DrawRect(new Rect2(bxBanner - 4.0f, byBanner - 4.0f, bwBanner + 8.0f, bhBanner + 8.0f), new Color(colBrillo.R, colBrillo.G, colBrillo.B, (0.20f + 0.16f * pulso) * a), true);
		_capaHudAnimado.DrawRect(new Rect2(bxBanner, byBanner, bwBanner, bhBanner), colFondoClaro, true);
		_capaHudAnimado.DrawRect(new Rect2(bxBanner, byBanner, bwBanner, bhBanner), colBrillo, false, 2.8f);

		// Franja luminosa superior e inferior
		_capaHudAnimado.DrawRect(new Rect2(bxBanner + 2.0f, byBanner + 2.0f, bwBanner - 4.0f, 4.0f * s), colPrim, true);
		if (esCamioneta)
		{
			// Barra de proximidad/urgencia que se llena conforme se acerca la camioneta negra
			_capaHudAnimado.DrawRect(new Rect2(bxBanner + 10.0f, byBanner + bhBanner - 8.5f * s, (bwBanner - 20.0f) * urg, 4.5f * s), colSec.Lerp(Colors.White, pulso * 0.45f), true);
		}

		// Chevrones direccionales animados deslizándose hacia el lado indicado (-1 izquierda, +1 derecha)
		float dirSign = _indPuma.DireccionLateral < 0.0f ? -1.0f : 1.0f;
		float chevBaseX = dirSign < 0.0f ? bxBanner + 36.0f * s : bxBanner + bwBanner - 36.0f * s;
		float chevCy = byBanner + bhBanner * 0.5f;
		float faseChev = (_tiempoReal * 4.8f) % 1.0f;
		for (int c = 0; c < 3; c++)
		{
			float fC = (faseChev + c * 0.33f) % 1.0f;
			float cxC = chevBaseX + dirSign * (fC * 22.0f * s - 11.0f * s);
			float aC = Mathf.Sin(fC * Mathf.Pi) * a;
			Color colC = Colors.White.Lerp(colPrim, 0.45f);
			colC.A = aC;
			float rC = 9.0f * s;
			Vector2 p1 = new Vector2(cxC - dirSign * rC * 0.6f, chevCy - rC);
			Vector2 p2 = new Vector2(cxC + dirSign * rC * 0.6f, chevCy);
			Vector2 p3 = new Vector2(cxC - dirSign * rC * 0.6f, chevCy + rC);
			_capaHudAnimado.DrawLine(p1, p2, colC, 3.2f * s);
			_capaHudAnimado.DrawLine(p2, p3, colC, 3.2f * s);
		}

		// Textos nítidos y luminosos
		int fTit = Mathf.Max(13, Mathf.RoundToInt((_esMovil ? 15.0f : 17.0f) * s));
		int fSub = Mathf.Max(10, Mathf.RoundToInt((_esMovil ? 11.5f : 12.5f) * s));
		string tit = string.IsNullOrEmpty(_indPuma.Titulo)
			? (esCamioneta ? "⚡ ¡CAMIONETA NEGRA! ¡ESQUIVA O DISPARA!" : "⚡ ¡MOMENTO DE APLASTAR LA MOTO!")
			: _indPuma.Titulo;
		Vector2 tSz = font.GetStringSize(tit, HorizontalAlignment.Left, -1, fTit);
		Vector2 tPos = new Vector2(bxBanner + (bwBanner - tSz.X) * 0.5f, byBanner + 27.0f * s);
		_capaHudAnimado.DrawStringOutline(font, tPos, tit, HorizontalAlignment.Left, -1, fTit, 3, new Color(0.03f, 0.08f, 0.14f, 0.92f * a));
		_capaHudAnimado.DrawString(font, tPos, tit, HorizontalAlignment.Left, -1, fTit, Colors.White.Lerp(colPrim, 0.30f));

		if (!string.IsNullOrEmpty(_indPuma.Subtitulo))
		{
			Vector2 sSz = font.GetStringSize(_indPuma.Subtitulo, HorizontalAlignment.Left, -1, fSub);
			Vector2 sPos = new Vector2(bxBanner + (bwBanner - sSz.X) * 0.5f, byBanner + 46.0f * s);
			_capaHudAnimado.DrawStringOutline(font, sPos, _indPuma.Subtitulo, HorizontalAlignment.Left, -1, fSub, 2, new Color(0.02f, 0.06f, 0.10f, 0.90f * a));
			_capaHudAnimado.DrawString(font, sPos, _indPuma.Subtitulo, HorizontalAlignment.Left, -1, fSub, colSec.Lerp(Colors.White, 0.35f));
		}

		// 3. Flechas luminosas laterales en el borde izquierdo/derecho de la pantalla señalando dirección de giro
		float sideX = dirSign < 0.0f ? 32.0f * s : vpSz.X - 32.0f * s;
		float sideY = vpSz.Y * 0.50f;
		for (int k = 0; k < 2; k++)
		{
			float fK = ((_tiempoReal * 3.8f) + k * 0.5f) % 1.0f;
			float ox = dirSign * (fK * 24.0f * s);
			float ak = Mathf.Sin(fK * Mathf.Pi) * 0.92f * a;
			float rr = (18.0f + k * 4.0f) * s;
			Vector2 tip = new Vector2(sideX + ox + dirSign * rr, sideY);
			Vector2 top = new Vector2(sideX + ox - dirSign * rr * 0.45f, sideY - rr * 0.95f);
			Vector2 bot = new Vector2(sideX + ox - dirSign * rr * 0.45f, sideY + rr * 0.95f);
			_capaHudAnimado.DrawColoredPolygon(new[] { tip, top, bot }, new Color(colBrillo.R, colBrillo.G, colBrillo.B, ak));
		}

		// 4. Anillo / Mira 3D animada proyectada sobre la moto o camioneta negra en el mundo 3D
		var cam = vp.GetCamera3D();
		if (cam != null && IsInstanceValid(cam))
		{
			if (_indPuma.PosObjetivo3D.HasValue)
			{
				DibujarAnillo3DBrillante(cam, vpSz, font, _indPuma.PosObjetivo3D.Value,
					esCamioneta ? "⚠ ¡CAMIONETA!" : "⚡ ¡APLÁSTALA!",
					colPrim, colSec, _indPuma.FracHpObjetivo, a, s);
			}
			if (esCamioneta && _indPuma.PosMotoSecundaria3D.HasValue)
			{
				DibujarAnillo3DBrillante(cam, vpSz, font, _indPuma.PosMotoSecundaria3D.Value,
					"⚡ ¡APLÁSTALA!", new Color(1.0f, 0.96f, 0.44f, a), new Color(0.45f, 1.0f, 0.76f, a), 0.0f, a * 0.9f, s);
			}
		}
	}

	private void DibujarAnillo3DBrillante(Camera3D cam, Vector2 vpSz, Font font, Vector3 posMundo, string etiqueta, Color colA, Color colB, float fracHp, float alpha, float s)
	{
		bool detras = cam.IsPositionBehind(posMundo);
		Vector2 pt = cam.UnprojectPosition(posMundo);
		if (detras)
		{
			pt = vpSz - pt;
			pt.Y = vpSz.Y - 70.0f;
		}
		pt.X = Mathf.Clamp(pt.X, 46.0f, vpSz.X - 46.0f);
		pt.Y = Mathf.Clamp(pt.Y, 60.0f, vpSz.Y - 60.0f);

		float dist = cam.GlobalPosition.DistanceTo(posMundo);
		float wave = (_tiempoReal * 2.6f) % 1.0f;
		float radBase = 16.0f * s;
		float radWave = radBase + wave * 24.0f * s;

		// Onda expansiva brillante + anillo interior rotatorio
		_capaHudAnimado.DrawArc(pt, radWave, 0.0f, Mathf.Tau, 24, new Color(colA.R, colA.G, colA.B, (1.0f - wave) * 0.85f * alpha), 2.5f);
		float angRot = _tiempoReal * 3.8f;
		for (int seg = 0; seg < 4; seg++)
		{
			float a0 = angRot + seg * Mathf.Pi * 0.5f;
			_capaHudAnimado.DrawArc(pt, radBase, a0, a0 + 0.95f, 8, new Color(colB.R, colB.G, colB.B, 0.96f * alpha), 3.0f);
		}
		_capaHudAnimado.DrawCircle(pt, 3.8f * s, new Color(1.0f, 1.0f, 1.0f, alpha));

		// Barra HP clara brillante si aplica (camioneta negra)
		if (fracHp > 0.0f)
		{
			float hw = 46.0f * s;
			float hh = 5.5f * s;
			Vector2 hpPos = pt + new Vector2(-hw * 0.5f, -radBase - 14.0f * s);
			_capaHudAnimado.DrawRect(new Rect2(hpPos - Vector2.One, new Vector2(hw + 2.0f, hh + 2.0f)), new Color(0.05f, 0.12f, 0.20f, 0.85f * alpha), true);
			_capaHudAnimado.DrawRect(new Rect2(hpPos, new Vector2(hw * Mathf.Clamp(fracHp, 0.05f, 1.0f), hh)), colA.Lerp(colB, 1.0f - fracHp), true);
		}

		string lbl = $"{etiqueta} · {dist:F0}m";
		int fSz = Mathf.Max(11, Mathf.RoundToInt(13.0f * s));
		Vector2 ts = font.GetStringSize(lbl, HorizontalAlignment.Left, -1, fSz);
		Vector2 tp = pt + new Vector2(-ts.X * 0.5f, radBase + 16.0f * s);
		_capaHudAnimado.DrawStringOutline(font, tp, lbl, HorizontalAlignment.Left, -1, fSz, 3, new Color(0.03f, 0.08f, 0.14f, 0.92f * alpha));
		_capaHudAnimado.DrawString(font, tp, lbl, HorizontalAlignment.Left, -1, fSz, Colors.White.Lerp(colA, 0.45f));
	}

	private void DibujarMarcador3D()
	{
		var vp = GetViewport();
		if (vp == null) return;
		Vector2 vpSz = vp.GetVisibleRect().Size;

		// Salpicaduras carmesí 2D breves en el borde de la pantalla al rozar una bala
		if (_roceSangre2DTimer > 0.0f)
		{
			float a = Mathf.Clamp(_roceSangre2DTimer / 1.45f, 0.0f, 1.0f);
			for (int i = 0; i < _splats2DOffset.Length; i++)
			{
				Vector2 sp = new Vector2(_splats2DOffset[i].X * vpSz.X, _splats2DOffset[i].Y * vpSz.Y);
				float rad = _splats2DRadio[i] * (0.95f + 0.18f * (1.0f - a));
				Color colSplat = (i % 2 == 0)
					? new Color(0.78f, 0.03f, 0.04f, a * 0.68f)
					: new Color(0.48f, 0.01f, 0.02f, a * 0.56f);
				_capaMarcador3D.DrawCircle(sp, rad, colSplat);
				_capaMarcador3D.DrawCircle(sp + new Vector2(rad * 0.55f, rad * 0.42f), rad * 0.36f, colSplat);
			}
		}

		if (!_objetivo3DPos.HasValue && _marcadoresEnemigos.Count == 0) return;
		_camaraRef = vp.GetCamera3D();
		if (_camaraRef == null || !IsInstanceValid(_camaraRef)) return;

		var font = ThemeDB.FallbackFont;
		Vector3 camPos = _camaraRef.GlobalPosition;

		// A) Sistema Avanzado Multi-Enemigo en Pantalla (corchetes tácticos en vista + flechas direccionales en borde para flancos/espalda)
		if (_marcadoresEnemigos.Count > 0)
		{
			Vector2 centroVp = vpSz * 0.5f;
			float padBorde = _esMovil ? 44.0f : 38.0f;
			for (int i = 0; i < _marcadoresEnemigos.Count; i++)
			{
				var em = _marcadoresEnemigos[i];
				Vector3 posCabeza = em.PosMundo + Vector3.Up * 2.15f;
				float distE = camPos.DistanceTo(em.PosMundo);
				bool detrasE = _camaraRef.IsPositionBehind(posCabeza);
				Vector2 ptE = _camaraRef.UnprojectPosition(posCabeza);
				bool enPantalla = !detrasE && ptE.X >= padBorde && ptE.X <= vpSz.X - padBorde && ptE.Y >= padBorde && ptE.Y <= vpSz.Y - padBorde;

				Color colE = em.DisparandoAhora
					? new Color(1.0f, 0.86f, 0.14f, 0.98f)
					: (em.EsPesado ? new Color(1.0f, 0.14f, 0.42f, 0.96f) : new Color(1.0f, 0.22f, 0.16f, 0.96f));

				if (enPantalla)
				{
					// Corchete táctico + rombo pulsante sobre el enemigo + mini barra HP + distancia
					float sz = em.DisparandoAhora ? (11.5f + 2.5f * Mathf.Sin(_tiempoReal * 18.0f)) : 8.5f;
					// Halo pulsante si te está disparando ahora mismo
					if (em.DisparandoAhora)
					{
						_capaMarcador3D.DrawArc(ptE, sz + 5.0f, 0.0f, Mathf.Tau, 16, new Color(1.0f, 0.25f, 0.10f, 0.85f), 2.2f);
					}
					// Triángulo invertido nítido apuntando a la cabeza del enemigo
					var tri = new[]
					{
						ptE + new Vector2(0.0f, sz),
						ptE + new Vector2(-sz * 0.85f, -sz * 0.65f),
						ptE + new Vector2(sz * 0.85f, -sz * 0.65f),
					};
					var triBg = new[]
					{
						ptE + new Vector2(0.0f, sz + 2.2f),
						ptE + new Vector2(-sz * 0.85f - 2.0f, -sz * 0.65f - 1.8f),
						ptE + new Vector2(sz * 0.85f + 2.0f, -sz * 0.65f - 1.8f),
					};
					_capaMarcador3D.DrawColoredPolygon(triBg, new Color(0.0f, 0.0f, 0.0f, 0.82f));
					_capaMarcador3D.DrawColoredPolygon(tri, colE);

					// Mini barra HP encima del triángulo
					float barW = 28.0f;
					float barH = 4.0f;
					Vector2 barPos = ptE + new Vector2(-barW * 0.5f, -sz - 9.0f);
					_capaMarcador3D.DrawRect(new Rect2(barPos - Vector2.One, new Vector2(barW + 2.0f, barH + 2.0f)), new Color(0, 0, 0, 0.82f), true);
					_capaMarcador3D.DrawRect(new Rect2(barPos, new Vector2(barW * Mathf.Clamp(em.FracHp, 0.05f, 1.0f), barH)), colE, true);

					if (font != null)
					{
						string lblE = em.DisparandoAhora ? $"⚡ {distE:F0}m" : $"{distE:F0}m";
						int fSz = _esMovil ? 13 : 12;
						Vector2 tsE = font.GetStringSize(lblE, HorizontalAlignment.Left, -1, fSz);
						Vector2 tpE = ptE + new Vector2(-tsE.X * 0.5f, -sz - 13.0f);
						_capaMarcador3D.DrawStringOutline(font, tpE, lblE, HorizontalAlignment.Left, -1, fSz, 3, new Color(0, 0, 0, 0.92f));
						_capaMarcador3D.DrawString(font, tpE, lblE, HorizontalAlignment.Left, -1, fSz, colE);
					}
				}
				else
				{
					// Flecha direccional pegada al borde de la pantalla apuntando al enemigo fuera de cámara (360°!)
					Vector2 dirScr = ptE - centroVp;
					if (detrasE) dirScr = -dirScr;
					if (dirScr.LengthSquared() < 1.0f) dirScr = Vector2.Down;
					dirScr = dirScr.Normalized();

					float maxRx = (vpSz.X * 0.5f) - padBorde;
					float maxRy = (vpSz.Y * 0.5f) - padBorde;
					float tX = Mathf.Abs(dirScr.X) > 0.001f ? maxRx / Mathf.Abs(dirScr.X) : float.MaxValue;
					float tY = Mathf.Abs(dirScr.Y) > 0.001f ? maxRy / Mathf.Abs(dirScr.Y) : float.MaxValue;
					Vector2 edgePt = centroVp + dirScr * Mathf.Min(tX, tY);

					Vector2 perpS = new Vector2(-dirScr.Y, dirScr.X);
					float lenA = em.DisparandoAhora ? 16.0f : 13.0f;
					float widA = em.DisparandoAhora ? 11.0f : 9.0f;
					Vector2 tip = edgePt + dirScr * (lenA * 0.65f);
					Vector2 baseL = edgePt - dirScr * (lenA * 0.55f) + perpS * widA;
					Vector2 baseR = edgePt - dirScr * (lenA * 0.55f) - perpS * widA;

					_capaMarcador3D.DrawColoredPolygon(new[] { tip + dirScr * 2.5f, baseL + perpS * 2.0f - dirScr * 1.5f, baseR - perpS * 2.0f - dirScr * 1.5f }, new Color(0, 0, 0, 0.85f));
					_capaMarcador3D.DrawColoredPolygon(new[] { tip, baseL, baseR }, colE);

					if (font != null)
					{
						string dTxt = $"{distE:F0}m";
						int fSz = _esMovil ? 13 : 11;
						Vector2 tsD = font.GetStringSize(dTxt, HorizontalAlignment.Left, -1, fSz);
						Vector2 tpD = edgePt - dirScr * 20.0f - new Vector2(tsD.X * 0.5f, -tsD.Y * 0.35f);
						_capaMarcador3D.DrawStringOutline(font, tpD, dTxt, HorizontalAlignment.Left, -1, fSz, 3, new Color(0, 0, 0, 0.92f));
						_capaMarcador3D.DrawString(font, tpD, dTxt, HorizontalAlignment.Left, -1, fSz, colE);
					}
				}
			}
		}

		if (!_objetivo3DPos.HasValue) return;
		Vector3 target = _objetivo3DPos.Value;
		float dist = camPos.DistanceTo(target);

		bool detras = _camaraRef.IsPositionBehind(target);
		Vector2 pt = _camaraRef.UnprojectPosition(target);
		if (detras)
		{
			pt = vpSz - pt;
			pt.Y = vpSz.Y - 64.0f;
		}
		float margin = 48.0f;
		pt.X = Mathf.Clamp(pt.X, margin, vpSz.X - margin);
		pt.Y = Mathf.Clamp(pt.Y, margin, vpSz.Y - margin);

		float r = 11.0f + 2.5f * Mathf.Sin(_tiempoReal * 6.0f);
		var rombo = new[]
		{
			pt + new Vector2(0, -r),
			pt + new Vector2(r, 0),
			pt + new Vector2(0, r),
			pt + new Vector2(-r, 0),
		};
		_capaMarcador3D.DrawColoredPolygon(new[]
		{
			pt + new Vector2(0, -(r + 2)),
			pt + new Vector2(r + 2, 0),
			pt + new Vector2(0, r + 2),
			pt + new Vector2(-(r + 2), 0),
		}, new Color(0, 0, 0, 0.72f));
		_capaMarcador3D.DrawColoredPolygon(rombo, _objetivo3DColor);
		_capaMarcador3D.DrawCircle(pt, 3.0f, Colors.White);

		if (font != null)
		{
			string txt = string.IsNullOrEmpty(_objetivo3DEtiqueta) ? $"{dist:F0}m" : $"{_objetivo3DEtiqueta} · {dist:F0}m";
			Vector2 ts = font.GetStringSize(txt, HorizontalAlignment.Left, -1, 12);
			Vector2 tp = pt + new Vector2(-ts.X * 0.5f, r + 15.0f);
			_capaMarcador3D.DrawStringOutline(font, tp, txt, HorizontalAlignment.Left, -1, 12, 3, new Color(0, 0, 0, 0.9f));
			_capaMarcador3D.DrawString(font, tp, txt, HorizontalAlignment.Left, -1, 12, _objetivo3DColor);
		}
	}
}

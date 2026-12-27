using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Director completo de la CAMPAÑA 5 ETAPAS: "APOCALIPSIS EN MARACAY" (Misión #3 del Catálogo):
///   · Prólogo (18 s) — "El Cielo se Oscurece": Eclipse Solar Total en La Coromoto, rayos en transformadores y pánico masivo.
///   · Etapa 1 — "Rescate en el Abismo": Terremoto M 8.6 abre la grieta de 22m con rampa transitable + Autobús Sector Zero +
///     carros volcados con faros + cables chispeando. Usa el Sonar [X] + Linterna/NVG para localizar y rescatar 4 sobrevivientes
///     (incluyendo el Técnico Científico; abre escombros con [E] o la Palanca).
///   · Etapa 2 — "Fugas de Gas y Bóveda Enterrada": Réplica rompe 3 tuberías de gas en llamas abajo y expone una Bóveda inclinada 35°;
///     cierra las 3 válvulas [E] y recupera el Contenedor Térmico Clasificado + suministros.
///   · Etapa 3 — "Escape del Abismo · Cuenta Regresiva Meteorito (40 s)": Sirena + Pantalla Holográfica 3D con 40s al impacto;
///     sube del abismo por la rampa o el Gancho Táctico, toma la Moto de escape y observa el impacto del Meteorito (avatar inmune).
///   · Etapa 4 — "Corazón del Cráter": 6 comandos saqueadores rodean el cráter humeante; abátelos, baja protegido por el
///     Contenedor Térmico y extrae el Núcleo del Meteorito [E].
///   · Etapa 5 — "Evacuación Final" (+ Modo Supervivencia Apocalipsis infinito): Apocalipsis Total al máximo; lleva el Núcleo y
///     los rescatados al Punto de Extracción (Parque Santos Michelena o Estadio Hermanos Ghersi) + Panel de Resultados y Rango S/A/B/C
///     con opción de seguir en Supervivencia Apocalipsis (sobrevivientes y cajas perdidas infinitas).
/// </summary>
public partial class MisionApocalipsisDirector : Node3D
{
	public enum EtapaApocalipsis
	{
		Inactiva = 0,
		PrologoEclipse = 1,
		Etapa1RescateAbismo = 2,
		Etapa2GasYBoveda = 3,
		Etapa3EscapeMeteorito = 4,
		Etapa4CorazonCrater = 5,
		Etapa5EvacuacionFinal = 6,
		Resultados = 7,
		SupervivenciaInfinita = 8,
	}

	/// <summary>
	/// Escombro rompible que bloquea a un sobreviviente atrapado en el abismo (rompible con Palanca, melee, disparos o [E]).
	/// </summary>
	public partial class EscombroRescateApocalipsis : StaticBody3D
	{
		public bool Roto { get; private set; } = false;
		public event Action<EscombroRescateApocalipsis> AlRomper;
		private float _hp = 35.0f;

		public void Inicializar(Vector3 pos, float yawRad)
		{
			Name = "EscombroRescateApo";
			CollisionLayer = 1;
			CollisionMask = 1;
			GlobalPosition = pos;
			Rotation = new Vector3(0.0f, yawRad, 0.0f);

			AddChild(new CollisionShape3D
			{
				Shape = new BoxShape3D { Size = new Vector3(1.65f, 1.15f, 0.95f) },
				Position = new Vector3(0.0f, 0.58f, 0.0f),
			});

			var mat = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.43f, 0.39f), Roughness = 0.92f };
			var matAviso = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.65f, 0.14f) };
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(1.55f, 0.95f, 0.85f) },
				Position = new Vector3(0.0f, 0.48f, 0.0f),
				RotationDegrees = new Vector3(8.0f, 6.0f, -11.0f),
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.92f, 0.62f, 0.72f) },
				Position = new Vector3(0.42f, 0.36f, 0.16f),
				RotationDegrees = new Vector3(-12.0f, 18.0f, 14.0f),
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.78f, OuterRadius = 0.86f, Rings = 12, RingSegments = 5 },
				Position = new Vector3(0.0f, 0.08f, 0.0f),
				MaterialOverride = matAviso,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		public bool RecibirGolpe(float dano)
		{
			if (Roto) return false;
			_hp -= dano;
			if (_hp <= 0.0f)
			{
				Romper();
				return true;
			}
			return false;
		}

		public void Romper()
		{
			if (Roto) return;
			Roto = true;
			AlRomper?.Invoke(this);
			QueueFree();
		}
	}

	private sealed class SobrevivienteAbismo
	{
		public int Id;
		public string Nombre;
		public bool EsCientifico;
		public Node3D Raiz;
		public Node3D BrazoIzq;
		public Node3D BrazoDer;
		public MeshInstance3D AroSonar;
		public Label3D Etiqueta;
		public EscombroRescateApocalipsis EscombroBloqueo;
		public Vector3 Pos;
		public bool Rescatado;
		public bool ReveladoSonar;
	}

	private sealed class ValvulaGasAbismo
	{
		public int Id;
		public Node3D Raiz;
		public Node3D Volante;
		public MeshInstance3D Llama;
		public Label3D Etiqueta;
		public Vector3 Pos;
		public bool Cerrada;
		public float AcumVfx;
	}

	private sealed class EmergenciaSupervivencia
	{
		public bool EsCaja;
		public Node3D Raiz;
		public Label3D Etiqueta;
		public Vector3 Pos;
		public bool Resuelta;
	}

	public EtapaApocalipsis Etapa { get; private set; } = EtapaApocalipsis.Inactiva;
	public bool Activa => Etapa != EtapaApocalipsis.Inactiva;
	public bool TieneContenedorTermico { get; private set; } = false;
	public bool TieneNucleoMeteorito { get; private set; } = false;

	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil = false;

	// Geometría del abismo jugable (rampa transitable + plataforma inferior + bus + bóveda 35°)
	private Node3D _raizEscenaAbismo;
	private Vector3 _posRampaEntrada;
	private Vector3 _posFondoAbismo;
	private Vector3 _dirAbismo = Vector3.Forward;
	private Vector3 _rightAbismo = Vector3.Right;
	private float _ySuperficieAbismo = 0.0f;
	private float _yFondoAbismo = -11.5f;

	// Elementos interactivos de campaña
	private readonly List<SobrevivienteAbismo> _sobrevivientes = new();
	private readonly List<ValvulaGasAbismo> _valvulasGas = new();
	private Node3D _bovedaRaiz;
	private Node3D _contenedorTermicoNodo;
	private Vector3 _posContenedorTermico;
	private bool _contenedorRecogido = false;

	// Etapa 3 & 4: Meteorito, Cráter y Comandos Saqueadores
	private Vector3 _posObjetivoMeteorito;
	private Node3D _nucleoCraterNodo;
	private Node3D _nucleoCristal;
	private Vector3 _posNucleoCrater;
	private bool _nucleoExtraido = false;
	private readonly List<EnemigoIA> _comandosCrater = new();
	private int _comandosAbatidos = 0;
	private int _totalComandosCrater = 6;
	private float _timerEscombrosReplica = 0.0f;
	private bool _motoEscapeSpawneada = false;

	// Etapa 5: Evacuación Final
	private Node3D _balizaEvacuacionRaiz;
	private Vector3 _posEvacuacion;
	private string _nombreEvacuacion = "Parque Santos Michelena";

	// Modo Supervivencia Apocalipsis infinito
	private readonly List<EmergenciaSupervivencia> _emergenciasInf = new();
	private float _timerNuevaEmergencia = 0.0f;
	private int _rescatesInfinitos = 0;

	// Tiempos, telemetría y puntaje
	private float _tiempoEtapa = 0.0f;
	private float _tiempoTotal = 0.0f;
	private float _timerAuxilioAudio = 0.0f;
	private float _timerChispaCable = 0.0f;
	private float _timerRayoPrologo = 0.0f;
	private int _puntuacion = 0;
	private int _sobrevivientesRescatados = 0;
	private int _valvulasCerradas = 0;
	private bool _eclipseDisparadoPrologo = false;
	private bool _excepcionSueloActiva = false;

	// Audio radio ElevenLabs dedicado
	private AudioStreamPlayer _canalRadio;
	private AudioStreamPlayer3D _canalAuxilio3D;
	private readonly Dictionary<string, AudioStream> _voces = new();

	// HUD compacto de campaña + Panel de Resultados / Supervivencia
	private CanvasLayer _capaHud;
	private PanelContainer _panelHud;
	private Label _lblEtapa;
	private Label _lblObjetivo;
	private Label _lblDetalle;
	private PanelContainer _panelResultados;
	private Label _lblResTit;
	private Label _lblResRango;
	private Label _lblResStats;
	private Vector2 _ultVpSize = Vector2.Zero;
	private float _animResultados = 0.0f;

	// Puntos de cables chispeando en las paredes del abismo
	private readonly List<Vector3> _puntosCablesAbismo = new();

	public void Inicializar(Mundo mundo, Jugador jugador)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase);
		Name = "MisionApocalipsisDirector";

		_canalRadio = new AudioStreamPlayer { Name = "CanalRadioApocalipsis", VolumeDb = 1.0f };
		AddChild(_canalRadio);

		_canalAuxilio3D = new AudioStreamPlayer3D
		{
			Name = "CanalAuxilioAbismo3D",
			MaxDistance = 42.0f,
			UnitSize = 6.5f,
			VolumeDb = 2.0f,
		};
		AddChild(_canalAuxilio3D);

		CargarVoces();
		ConstruirHud();
		CallDeferred(MethodName.IniciarCampana);
	}

	private void CargarVoces()
	{
		string[] claves =
		{
			"prologo",
			"etapa1_abismo",
			"auxilio_abismo",
			"etapa2_gas_boveda",
			"etapa3_escape",
			"etapa4_crater",
			"etapa5_evacuacion",
			"victoria",
		};
		foreach (string k in claves)
		{
			string path = $"res://assets/audio/mision_apocalipsis/apo_{k}.wav";
			if (ResourceLoader.Exists(path))
			{
				var st = ResourceLoader.Load<AudioStream>(path);
				if (st != null) _voces[k] = st;
			}
		}
	}

	private float ReproducirVoz(string clave)
	{
		if (_canalRadio == null || !_voces.TryGetValue(clave, out var st) || st == null) return 9.0f;
		_canalRadio.Stop();
		_canalRadio.Stream = st;
		_canalRadio.Play();
		return (float)st.GetLength();
	}

	private void ConstruirHud()
	{
		_capaHud = new CanvasLayer { Name = "HudMisionApocalipsis", Layer = 92, Visible = true };
		AddChild(_capaHud);

		_panelHud = new PanelContainer { Name = "PanelHudApocalipsis" };
		_panelHud.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.05f, 0.09f, 0.72f),
			BorderColor = new Color(1.0f, 0.56f, 0.16f, 0.88f),
			BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
			ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
		});
		_capaHud.AddChild(_panelHud);

		var v = new VBoxContainer();
		v.AddThemeConstantOverride("separation", 3);
		_panelHud.AddChild(v);

		_lblEtapa = new Label { Text = "🌋 APOCALIPSIS EN MARACAY · PRÓLOGO" };
		_lblEtapa.AddThemeColorOverride("font_color", new Color(1.0f, 0.80f, 0.24f));
		_lblEtapa.AddThemeConstantOverride("outline_size", 2);
		_lblEtapa.AddThemeColorOverride("font_outline_color", Colors.Black);
		v.AddChild(_lblEtapa);

		_lblObjetivo = new Label { Text = "El cielo se oscurece sobre La Coromoto..." };
		_lblObjetivo.AddThemeColorOverride("font_color", Colors.White);
		_lblObjetivo.AddThemeConstantOverride("outline_size", 2);
		_lblObjetivo.AddThemeColorOverride("font_outline_color", Colors.Black);
		v.AddChild(_lblObjetivo);

		_lblDetalle = new Label { Text = "PTS: 0 · [X] Sonar · [Z] Luz · [I] NVG · [E] Interactuar" };
		_lblDetalle.AddThemeColorOverride("font_color", new Color(0.55f, 0.96f, 1.0f));
		_lblDetalle.AddThemeConstantOverride("outline_size", 2);
		_lblDetalle.AddThemeColorOverride("font_outline_color", Colors.Black);
		v.AddChild(_lblDetalle);

		// Panel de Resultados + Botón para Supervivencia Apocalipsis
		_panelResultados = new PanelContainer { Name = "PanelResultadosApocalipsis", Visible = false };
		_panelResultados.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.06f, 0.11f, 0.94f),
			BorderColor = new Color(1.0f, 0.72f, 0.20f, 0.96f),
			BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
		});
		_capaHud.AddChild(_panelResultados);

		var vr = new VBoxContainer();
		vr.AddThemeConstantOverride("separation", 10);
		_panelResultados.AddChild(vr);

		_lblResTit = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "🏆 APOCALIPSIS EN MARACAY · EVACUACIÓN COMPLETADA" };
		_lblResTit.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.28f));
		_lblResTit.AddThemeConstantOverride("outline_size", 3);
		_lblResTit.AddThemeColorOverride("font_outline_color", Colors.Black);
		vr.AddChild(_lblResTit);

		_lblResRango = new Label { HorizontalAlignment = HorizontalAlignment.Center, Text = "★ RANGO S ★" };
		_lblResRango.AddThemeColorOverride("font_color", new Color(0.32f, 1.0f, 0.65f));
		_lblResRango.AddThemeConstantOverride("outline_size", 4);
		_lblResRango.AddThemeColorOverride("font_outline_color", Colors.Black);
		vr.AddChild(_lblResRango);

		_lblResStats = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Word };
		_lblResStats.AddThemeColorOverride("font_color", Colors.White);
		vr.AddChild(_lblResStats);

		var hb = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hb.AddThemeConstantOverride("separation", 10);
		vr.AddChild(hb);

		Button MkBtn(string txt, Color col)
		{
			var b = new Button { Text = txt, FocusMode = Control.FocusModeEnum.None };
			StyleBoxFlat St(float a) => new()
			{
				BgColor = new Color(col.R, col.G, col.B, a),
				BorderColor = col.Lightened(0.35f),
				BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
				ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6,
			};
			b.AddThemeStyleboxOverride("normal", St(0.86f));
			b.AddThemeStyleboxOverride("hover", St(0.98f));
			b.AddThemeStyleboxOverride("pressed", St(1.0f));
			b.AddThemeColorOverride("font_color", Colors.White);
			return b;
		}

		var btnSurv = MkBtn("🔥 SUPERVIVENCIA APOCALIPSIS", new Color(0.86f, 0.42f, 0.08f));
		btnSurv.Pressed += IniciarSupervivenciaInfinita;
		hb.AddChild(btnSurv);

		var btnRep = MkBtn("🔄 REJUGAR", new Color(0.10f, 0.58f, 0.36f));
		btnRep.Pressed += IniciarCampana;
		hb.AddChild(btnRep);

		var btnLob = MkBtn("🏙️ LOBBY", new Color(0.24f, 0.42f, 0.78f));
		btnLob.Pressed += () => _jugador?.VolverALobbyMovil();
		hb.AddChild(btnLob);
	}

	private void ActualizarLayoutHud()
	{
		var vp = GetViewport();
		if (vp == null || _panelHud == null || _panelResultados == null) return;
		Vector2 sz = vp.GetVisibleRect().Size;
		if (sz.X < 100.0f || sz.Y < 100.0f) return;
		_ultVpSize = sz;

		float esc = _esMovil
			? Mathf.Clamp(sz.Y / 540.0f, 1.35f, 2.05f)
			: Mathf.Clamp(sz.Y / 720.0f, 0.92f, 1.32f);

		float hudW = Mathf.Clamp((_esMovil ? 320.0f : 430.0f) * esc, 280.0f, sz.X * 0.58f);
		float topY = Mathf.Round((_esMovil ? 62.0f : 74.0f) * esc);
		_panelHud.Position = new Vector2((sz.X - hudW) * 0.5f, topY);
		_panelHud.CustomMinimumSize = new Vector2(hudW, 0);
		_panelHud.Size = new Vector2(hudW, _panelHud.Size.Y);

		int fsT = Mathf.Max(13, Mathf.RoundToInt(13.0f * esc));
		int fsS = Mathf.Max(11, Mathf.RoundToInt(11.4f * esc));
		_lblEtapa?.AddThemeFontSizeOverride("font_size", fsT);
		_lblObjetivo?.AddThemeFontSizeOverride("font_size", fsS);
		_lblDetalle?.AddThemeFontSizeOverride("font_size", fsS);

		float rw = Mathf.Clamp(470.0f * esc, 380.0f, sz.X * 0.88f);
		float rh = Mathf.Clamp(330.0f * esc, 260.0f, sz.Y * 0.84f);
		_panelResultados.Position = new Vector2((sz.X - rw) * 0.5f, (sz.Y - rh) * 0.5f);
		_panelResultados.Size = new Vector2(rw, rh);
		_lblResTit?.AddThemeFontSizeOverride("font_size", Mathf.Max(16, Mathf.RoundToInt(16.0f * esc)));
		_lblResRango?.AddThemeFontSizeOverride("font_size", Mathf.Max(26, Mathf.RoundToInt(30.0f * esc)));
		_lblResStats?.AddThemeFontSizeOverride("font_size", Mathf.Max(13, Mathf.RoundToInt(13.2f * esc)));
	}

	private void LimpiarEscenaMision()
	{
		_sobrevivientes.Clear();
		_valvulasGas.Clear();
		_puntosCablesAbismo.Clear();
		foreach (var c in _comandosCrater) if (c != null && IsInstanceValid(c)) c.QueueFree();
		_comandosCrater.Clear();
		foreach (var em in _emergenciasInf) if (em.Raiz != null && IsInstanceValid(em.Raiz)) em.Raiz.QueueFree();
		_emergenciasInf.Clear();
		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo)) _raizEscenaAbismo.QueueFree();
		_raizEscenaAbismo = null;
		if (_bovedaRaiz != null && IsInstanceValid(_bovedaRaiz)) _bovedaRaiz.QueueFree();
		_bovedaRaiz = null;
		if (_nucleoCraterNodo != null && IsInstanceValid(_nucleoCraterNodo)) _nucleoCraterNodo.QueueFree();
		_nucleoCraterNodo = null;
		if (_balizaEvacuacionRaiz != null && IsInstanceValid(_balizaEvacuacionRaiz)) _balizaEvacuacionRaiz.QueueFree();
		_balizaEvacuacionRaiz = null;
		if (_mundo?.Clima?.Extremo?.Desastres != null)
		{
			_mundo.Clima.Extremo.Desastres.PausarRespawnMeteoritoPorMision = false;
		}
		if (_jugador?.RadarActual != null)
		{
			_jugador.RadarActual.ObjetivoMisionPos = null;
			_jugador.RadarActual.VehiculoAliadoMisionPos = null;
			_jugador.RadarActual.TextoRadarMision = "";
		}
		EstablecerExcepcionSuelo(false);
	}

	public override void _ExitTree()
	{
		EstablecerExcepcionSuelo(false);
	}

	private void EstablecerExcepcionSuelo(bool atravesarSuelo)
	{
		if (_excepcionSueloActiva == atravesarSuelo || _jugador == null || !IsInstanceValid(_jugador) || _mundo == null) return;
		_excepcionSueloActiva = atravesarSuelo;
		var suelos = _mundo.CuerposSuperficieSuelo;
		for (int i = 0; i < suelos.Count; i++)
		{
			var s = suelos[i];
			if (s == null || !IsInstanceValid(s)) continue;
			if (atravesarSuelo) _jugador.AddCollisionExceptionWith(s);
			else _jugador.RemoveCollisionExceptionWith(s);
		}
	}

	private void ActualizarAccesoFisicoAbismoYCrater()
	{
		if (_jugador == null || _mundo == null || _jugador.EnVehiculo)
		{
			EstablecerExcepcionSuelo(false);
			return;
		}
		Vector3 pj = _jugador.GlobalPosition;
		bool sobreAbertura = false;

		// 1. Dentro de la huella de la rampa + abismo (Etapas 1, 2 y 3)
		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo) &&
			Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito)
		{
			Vector3 rel = pj - _posRampaEntrada;
			float along = rel.Dot(_dirAbismo);
			float lat = Mathf.Abs(rel.Dot(_rightAbismo));
			if (along >= -2.5f && along <= 68.0f && lat <= 9.2f)
			{
				sobreAbertura = true;
			}
			// Red de seguridad en el fondo del abismo (jamás caer al vacío)
			if (pj.Y < _yFondoAbismo - 4.2f)
			{
				_jugador.GlobalPosition = _posFondoAbismo + _dirAbismo * 4.0f + Vector3.Up * 0.8f;
				_jugador.Velocity = Vector3.Zero;
			}
		}

		// 2. Dentro del Cráter del Meteorito (Etapa 4 y 5)
		var des = _mundo.Clima?.Extremo?.Desastres;
		if (!sobreAbertura && des != null && des.CraterActivo)
		{
			Vector2 dC = new Vector2(pj.X - des.CraterCentro.X, pj.Z - des.CraterCentro.Z);
			if (dC.Length() <= Mathf.Max(14.0f, des.CraterRadio * 0.92f))
			{
				sobreAbertura = true;
			}
		}

		// Mantener la excepción mientras esté bajo el nivel del suelo para no quedar atrapado bajo el techo del asfalto al subir!
		if (!sobreAbertura)
		{
			float sy = _mundo.ObtenerAlturaSuelo(pj.X, pj.Z);
			if (pj.Y < sy - 0.75f) sobreAbertura = true;
		}
		EstablecerExcepcionSuelo(sobreAbertura);
	}

	public void IniciarCampana()
	{
		if (_mundo == null || _jugador == null) return;
		LimpiarEscenaMision();
		if (_panelResultados != null) _panelResultados.Visible = false;
		if (_panelHud != null) _panelHud.Visible = true;
		ActualizarLayoutHud();

		_puntuacion = 0;
		_tiempoTotal = 0.0f;
		_sobrevivientesRescatados = 0;
		_valvulasCerradas = 0;
		_comandosAbatidos = 0;
		_contenedorRecogido = false;
		_nucleoExtraido = false;
		_motoEscapeSpawneada = false;
		TieneContenedorTermico = false;
		TieneNucleoMeteorito = false;
		_eclipseDisparadoPrologo = false;

		// Posicionar al jugador en pleno día en Calle Aragua / La Coromoto con salud y suministros listos
		Vector3 posIni = _jugador.GlobalPosition;
		float sy = _mundo.ObtenerAlturaSuelo(posIni.X, posIni.Z);
		_jugador.GlobalPosition = new Vector3(posIni.X, sy + 0.15f, posIni.Z);
		_jugador.Curar(100.0f);
		_jugador.AgregarMunicionPesada(6, 6);
		_jugador.ArmasBloqueadasPorMision = false;

		_mundo.Clima?.EstablecerHoraMisionCinematica(13.5f, true);
		_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Ninguno, esSorpresivo: false);

		Etapa = EtapaApocalipsis.PrologoEclipse;
		_tiempoEtapa = 18.0f;
		_timerRayoPrologo = 4.2f;

		float dur = ReproducirVoz("prologo");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Eclipse,
			"PRÓLOGO · EL CIELO SE OSCURECE",
			"CAMPAÑA APOCALIPSIS EN MARACAY (5 ETAPAS)",
			"ECLIPSE SOLAR TOTAL INMINENTE",
			_jugador.GlobalPosition,
			"Prepárate en La Coromoto: se aproximan eclipse, rayos y sismo severo.",
			dur);
		_mundo.Combate?.MostrarAlerta("🌑 PRÓLOGO · EL CIELO SE OSCURECE — Prepárate en La Coromoto (5 Etapas)", 4.5f);
		TelemetriaLive.Info("MISION_APO", "CAMPANA_APOCALIPSIS_INICIADA");
	}

	private void MostrarPantallaHolografica(
		PantallaAlertaDesastre3D.ModoAlerta modo,
		string titulo,
		string subtitulo,
		string procedencia,
		Vector3 posObjetivo,
		string rutaTexto,
		float duracionSeg)
	{
		var pant = _mundo?.Clima?.Extremo?.Desastres?.PantallaAlerta;
		if (pant == null || _mundo == null || _jugador == null) return;

		var (lat, lon) = _mundo.LocalXZAGps(posObjetivo.X, posObjetivo.Z);
		float dist = _jugador.GlobalPosition.DistanceTo(posObjetivo);
		string calle = _mundo.ObtenerCalleCercana(posObjetivo, 75.0f);
		if (string.IsNullOrEmpty(calle)) calle = "La Coromoto · Sector 5";

		pant.Datos.Titulo = titulo;
		pant.Datos.Subtitulo = subtitulo;
		pant.Datos.Procedencia = procedencia;
		pant.Datos.LugarExacto = $"{calle} ({dist:F0} m)";
		pant.Datos.RutaComoLlegar = rutaTexto;
		pant.Datos.CoordenadasGps = $"{Math.Abs(lat):F5}° N · {Math.Abs(lon):F5}° W";
		pant.Datos.DistanciaMetros = dist;
		pant.Datos.LineaEstado = $"🌋 ETAPA {(int)Etapa - 1}/5 · PTS {_puntuacion:N0} · [X] SONAR · [E] INTERACTUAR";
		pant.Mostrar(modo, Mathf.Clamp(duracionSeg, 8.0f, 16.0f));
	}

	// =========================================================================
	// ETAPA 1 — RESCATE EN EL ABISMO (Terremoto M 8.6 + 4 Sobrevivientes + Sonar)
	// =========================================================================
	private void IniciarEtapa1RescateAbismo()
	{
		Etapa = EtapaApocalipsis.Etapa1RescateAbismo;
		_tiempoEtapa = 0.0f;
		_sobrevivientesRescatados = 0;

		_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Terremoto, esSorpresivo: false);

		// Definir eje de la grieta transitable justo delante del jugador (~18m al inicio de la rampa)
		Camera3D cam = GetViewport()?.GetCamera3D();
		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : -_jugador.GlobalTransform.Basis.Z;
		fwd.Y = 0.0f;
		_dirAbismo = fwd.LengthSquared() > 0.01f ? fwd.Normalized() : Vector3.Forward;
		_rightAbismo = new Vector3(-_dirAbismo.Z, 0.0f, _dirAbismo.X);

		_posRampaEntrada = _jugador.GlobalPosition + _dirAbismo * 15.0f;
		_ySuperficieAbismo = _mundo.ObtenerAlturaSuelo(_posRampaEntrada.X, _posRampaEntrada.Z);
		_posRampaEntrada.Y = _ySuperficieAbismo;
		_yFondoAbismo = _ySuperficieAbismo - 11.2f;
		_posFondoAbismo = _posRampaEntrada + _dirAbismo * 26.0f;
		_posFondoAbismo.Y = _yFondoAbismo;

		// Alinear la grieta real del terremoto exactamente a lo largo de nuestra rampa y abismo transitable!
		Vector2 segA = new Vector2(_posRampaEntrada.X, _posRampaEntrada.Z);
		Vector2 segB = new Vector2(_posRampaEntrada.X + _dirAbismo.X * 72.0f, _posRampaEntrada.Z + _dirAbismo.Z * 72.0f);
		_mundo.Clima?.Extremo?.Desastres?.AbrirFallaEnSegmentoMision(segA, segB, 8.6f);

		ConstruirEscenarioAbismoTransitable();
		SpawnearCuatroSobrevivientesAbismo();

		float dur = ReproducirVoz("etapa1_abismo");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Terremoto,
			"ETAPA 1/5 · RESCATE EN EL ABISMO",
			"TERREMOTO M 8.6 — FALLA ABIERTA 22m",
			"4 SEÑALES VITALES DETECTADAS ABAJO",
			_posFondoAbismo,
			"Baja por la rampa colapsada o usa el Gancho · Pulsa [X] Sonar + [Z] Luz/[I] NVG y rescata a los 4 sobrevivientes con [E] o Palanca.",
			dur);
		_mundo.Combate?.MostrarAlerta("🌋 ETAPA 1/5 · RESCATE EN EL ABISMO — Pulsa [X] Sonar, baja por la rampa y rescata 4 sobrevivientes!", 4.8f);
	}

	private void ConstruirEscenarioAbismoTransitable()
	{
		if (_raizEscenaAbismo != null && IsInstanceValid(_raizEscenaAbismo)) _raizEscenaAbismo.QueueFree();
		_raizEscenaAbismo = new Node3D { Name = "EscenarioAbismoMision02" };
		AddChild(_raizEscenaAbismo);

		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		var matConcreto = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.30f, 0.28f), Roughness = 0.94f };
		var matAsfalto = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.19f), Roughness = 0.92f };
		var matAmarillo = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.86f, 0.22f) };
		var matFaro = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.95f, 0.72f) };
		var matBus = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.56f, 0.10f), Metallic = 0.25f, Roughness = 0.55f };
		var matAuto = new StandardMaterial3D { AlbedoColor = new Color(0.58f, 0.14f, 0.14f), Metallic = 0.45f, Roughness = 0.42f };

		void AgregarBloqueSolido(string nom, Vector3 pos, Vector3 rotDeg, Vector3 sz, Material mat)
		{
			var sb = new StaticBody3D { Name = nom, GlobalPosition = pos, RotationDegrees = rotDeg, CollisionLayer = 1, CollisionMask = 1 };
			sb.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = sz }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz } });
			_raizEscenaAbismo.AddChild(sb);
		}

		// 1. Rampa colapsada de asfalto de 26m de largo bajando suavemente ~23° desde la calle al fondo del abismo (100% caminable bajando Y subiendo!)
		Vector3 midRampa = (_posRampaEntrada + _posFondoAbismo) * 0.5f + Vector3.Down * 0.35f;
		float pitchRampaDeg = -Mathf.RadToDeg(Mathf.Atan2(_ySuperficieAbismo - _yFondoAbismo, 26.0f));
		AgregarBloqueSolido("RampaColapsadaAbismo", midRampa, new Vector3(pitchRampaDeg, Mathf.RadToDeg(yaw), 0.0f), new Vector3(7.2f, 0.85f, 28.5f), matAsfalto);

		// Baliza luminosa al borde superior de la rampa para localizar la entrada/salida al instante
		var balizaEntrada = new Node3D { GlobalPosition = _posRampaEntrada + Vector3.Up * 0.2f };
		balizaEntrada.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.28f, Height = 8.0f, RadialSegments = 8 },
			Position = new Vector3(0, 4.0f, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.72f, 0.18f, 0.36f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		balizaEntrada.AddChild(new Label3D
		{
			Text = "⬇ RAMPA AL ABISMO / SALIDA ⬆",
			Position = new Vector3(0, 3.2f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0026f,
			FontSize = 26,
			OutlineSize = 6,
			Modulate = new Color(1.0f, 0.88f, 0.28f),
			OutlineModulate = Colors.Black,
		});
		_raizEscenaAbismo.AddChild(balizaEntrada);

		// 2. Plataforma sólida transitable en el fondo del abismo (42m x 16m -> 0 caídas al vacío!)
		Vector3 centroFondo = _posFondoAbismo + _dirAbismo * 18.0f;
		AgregarBloqueSolido("SueloAbismoPrincipal", centroFondo + Vector3.Down * 0.5f, new Vector3(0, Mathf.RadToDeg(yaw), 0), new Vector3(17.0f, 1.0f, 44.0f), matConcreto);

		// 3. Paredes rocosas laterales del cañón subterráneo + cables eléctricos chispeando
		for (int lado = -1; lado <= 1; lado += 2)
		{
			Vector3 posPared = centroFondo + _rightAbismo * (lado * 9.0f) + Vector3.Up * 5.8f;
			AgregarBloqueSolido($"ParedCanon_{lado}", posPared, new Vector3(0, Mathf.RadToDeg(yaw), lado * 6.0f), new Vector3(1.6f, 13.0f, 46.0f), matConcreto);
			for (int k = 0; k < 3; k++)
			{
				Vector3 pCable = _posFondoAbismo + _dirAbismo * (6.0f + k * 12.0f) + _rightAbismo * (lado * 7.4f) + Vector3.Up * (3.2f + (k % 2) * 1.4f);
				_puntosCablesAbismo.Add(pCable);
			}
		}

		// 4. Autobús "SECTOR ZERO" tragado e inclinado 26° en el abismo con faros encendidos
		Vector3 posBus = _posFondoAbismo + _dirAbismo * 8.5f - _rightAbismo * 3.8f + Vector3.Up * 1.35f;
		AgregarBloqueSolido("AutobusSectorZeroAbismo", posBus, new Vector3(14.0f, Mathf.RadToDeg(yaw) + 22.0f, -24.0f), new Vector3(2.65f, 2.85f, 9.6f), matBus);
		var lblBus = new Label3D
		{
			Text = "🚌 AUTOBÚS SECTOR ZERO (ATRAPADO)",
			GlobalPosition = posBus + Vector3.Up * 2.5f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0022f,
			FontSize = 22,
			OutlineSize = 5,
			Modulate = new Color(1.0f, 0.84f, 0.30f),
			OutlineModulate = Colors.Black,
		};
		_raizEscenaAbismo.AddChild(lblBus);

		// 5. Dos carros volcados en el abismo con faros brillando para iluminar la oscuridad
		for (int i = 0; i < 2; i++)
		{
			Vector3 pAuto = _posFondoAbismo + _dirAbismo * (15.0f + i * 11.0f) + _rightAbismo * (i == 0 ? 4.4f : -4.2f) + Vector3.Up * 0.72f;
			AgregarBloqueSolido($"AutoVolcadoAbismo_{i}", pAuto, new Vector3(8.0f, Mathf.RadToDeg(yaw) + (i == 0 ? -38.0f : 145.0f), 165.0f), new Vector3(1.9f, 1.35f, 4.2f), matAuto);
			_raizEscenaAbismo.AddChild(new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f, RadialSegments = 8, Rings = 5 },
				GlobalPosition = pAuto + Vector3.Up * 0.25f + _dirAbismo * 1.6f,
				MaterialOverride = matFaro,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			if (!_esMovil || i == 0)
			{
				_raizEscenaAbismo.AddChild(new OmniLight3D
				{
					GlobalPosition = pAuto + Vector3.Up * 1.2f,
					LightColor = new Color(1.0f, 0.90f, 0.68f),
					LightEnergy = 1.6f,
					OmniRange = 14.0f,
					ShadowEnabled = false,
				});
			}
		}

		// 6. Anillos de anclaje visibles en el borde superior para usar el Gancho Táctico al escapar
		for (int a = -1; a <= 1; a++)
		{
			Vector3 pAnc = _posRampaEntrada + _dirAbismo * (12.0f + a * 8.0f) + _rightAbismo * (a == 0 ? 8.2f : -8.2f) + Vector3.Up * 0.9f;
			_raizEscenaAbismo.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.55f, OuterRadius = 0.70f, Rings = 12, RingSegments = 5 },
				GlobalPosition = pAnc,
				MaterialOverride = matAmarillo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
	}

	private void SpawnearCuatroSobrevivientesAbismo()
	{
		var datos = new (string nombre, bool cientifico, float distAdelante, float lat, bool conEscombro)[]
		{
			("SOBREVIVIENTE #1 (BUS)", false, 7.2f, -1.2f, false),
			("SOBREVIVIENTE #2 (ATRAPADO)", false, 14.5f, 2.2f, true),
			("SOBREVIVIENTE #3 (ATRAPADO)", false, 22.5f, -2.1f, true),
			("DR. MENDOZA · CIENTÍFICO", true, 30.5f, 0.8f, false),
		};

		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		for (int i = 0; i < datos.Length; i++)
		{
			var d = datos[i];
			Vector3 pos = _posFondoAbismo + _dirAbismo * d.distAdelante + _rightAbismo * d.lat;
			pos.Y = _yFondoAbismo;

			var raiz = new Node3D { Name = $"SobrevivienteAbismo_{i + 1}", GlobalPosition = pos };
			_raizEscenaAbismo.AddChild(raiz);

			var matRopa = new StandardMaterial3D
			{
				AlbedoColor = d.cientifico ? new Color(0.92f, 0.96f, 1.0f) : new Color(0.95f, 0.52f, 0.14f),
				Roughness = 0.72f,
			};
			var matPiel = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.58f, 0.44f), Roughness = 0.75f };
			var matPant = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.24f, 0.36f), Roughness = 0.85f };

			raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.46f, 0.68f, 0.28f) }, Position = new Vector3(0, 1.12f, 0), MaterialOverride = matRopa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.32f, 0.32f) }, Position = new Vector3(0, 1.66f, 0), MaterialOverride = matPiel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.78f, 0.26f) }, Position = new Vector3(0, 0.40f, 0), MaterialOverride = matPant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

			var bIzq = new Node3D { Position = new Vector3(-0.30f, 1.40f, 0) };
			bIzq.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.58f, 0.14f) }, Position = new Vector3(0, 0.24f, 0), MaterialOverride = matRopa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(bIzq);

			var bDer = new Node3D { Position = new Vector3(0.30f, 1.40f, 0) };
			bDer.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.58f, 0.14f) }, Position = new Vector3(0, 0.24f, 0), MaterialOverride = matRopa, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(bDer);

			var aro = new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.68f, OuterRadius = 0.78f, Rings = 14, RingSegments = 6 },
				Position = new Vector3(0, 0.08f, 0),
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = d.cientifico ? new Color(0.28f, 0.96f, 1.0f, 0.88f) : new Color(0.36f, 1.0f, 0.52f, 0.88f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			raiz.AddChild(aro);

			var lbl = new Label3D
			{
				Text = $"🆘 {d.nombre}\n[E] RESCATAR",
				Position = new Vector3(0, 2.38f, 0),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0025f,
				FontSize = 24,
				OutlineSize = 6,
				Modulate = d.cientifico ? new Color(0.35f, 0.98f, 1.0f) : new Color(0.45f, 1.0f, 0.58f),
				OutlineModulate = Colors.Black,
			};
			raiz.AddChild(lbl);

			EscombroRescateApocalipsis esc = null;
			if (d.conEscombro)
			{
				esc = new EscombroRescateApocalipsis();
				_raizEscenaAbismo.AddChild(esc);
				esc.Inicializar(pos - _dirAbismo * 1.15f, yaw);
				int idxCap = i;
				esc.AlRomper += _ =>
				{
					_mundo?.Gestor?.CrearPuffVfx(pos, Vector3.Up * 1.8f, 0.45f, 2.0f, 0.45f, new Color(0.65f, 0.60f, 0.55f, 0.88f), false);
					_mundo?.Gestor?.Audio?.ReproducirDerrumbe(0.55f);
					_mundo?.Combate?.MostrarAlerta($"🔧 ¡Escombro despejado! Pulsa [E] para rescatar a {datos[idxCap].nombre}", 2.4f);
				};
			}

			_sobrevivientes.Add(new SobrevivienteAbismo
			{
				Id = i + 1,
				Nombre = d.nombre,
				EsCientifico = d.cientifico,
				Raiz = raiz,
				BrazoIzq = bIzq,
				BrazoDer = bDer,
				AroSonar = aro,
				Etiqueta = lbl,
				EscombroBloqueo = esc,
				Pos = pos,
			});
		}
	}

	// =========================================================================
	// ETAPA 2 — FUGAS DE GAS (3 VÁLVULAS) Y BÓVEDA ENTERRADA 35° (CONTENEDOR TÉRMICO)
	// =========================================================================
	private void IniciarEtapa2GasYBoveda()
	{
		Etapa = EtapaApocalipsis.Etapa2GasYBoveda;
		_tiempoEtapa = 0.0f;
		_valvulasCerradas = 0;
		_contenedorRecogido = false;

		_jugador?.AplicarSacudida(0.85f);
		_mundo?.Gestor?.Audio?.ReproducirGrietaTierra();

		// 1. Crear 3 válvulas de gas en llamas a lo largo del abismo
		var offsetsValv = new (float dist, float lat)[] { (9.5f, 4.2f), (19.0f, -4.4f), (27.5f, 3.8f) };
		var matTubo = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.76f, 0.14f), Metallic = 0.65f, Roughness = 0.35f };
		var matVolante = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.14f, 0.12f), Metallic = 0.55f, Roughness = 0.32f };
		var matLlama = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1.0f, 0.50f, 0.10f, 0.90f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};

		for (int i = 0; i < offsetsValv.Length; i++)
		{
			Vector3 pos = _posFondoAbismo + _dirAbismo * offsetsValv[i].dist + _rightAbismo * offsetsValv[i].lat;
			pos.Y = _yFondoAbismo;
			var raiz = new Node3D { Name = $"ValvulaGas_{i + 1}", GlobalPosition = pos };
			_raizEscenaAbismo.AddChild(raiz);

			raiz.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.24f, Height = 1.4f, RadialSegments = 8 }, Position = new Vector3(0, 0.7f, 0), MaterialOverride = matTubo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			var vol = new Node3D { Position = new Vector3(0, 1.38f, 0) };
			vol.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.32f, Rings = 12, RingSegments = 6 }, MaterialOverride = matVolante, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			raiz.AddChild(vol);

			var llama = new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.44f, Height = 2.6f, RadialSegments = 8 },
				Position = new Vector3(0, 2.6f, 0),
				MaterialOverride = matLlama,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			raiz.AddChild(llama);

			var lbl = new Label3D
			{
				Text = $"🔥 VÁLVULA DE GAS #{i + 1}\n[E] CERRAR FUGA",
				Position = new Vector3(0, 2.35f, 0),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				PixelSize = 0.0024f,
				FontSize = 24,
				OutlineSize = 6,
				Modulate = new Color(1.0f, 0.56f, 0.16f),
				OutlineModulate = Colors.Black,
			};
			raiz.AddChild(lbl);

			_valvulasGas.Add(new ValvulaGasAbismo { Id = i + 1, Raiz = raiz, Volante = vol, Llama = llama, Etiqueta = lbl, Pos = pos });
		}

		// 2. Bóveda Enterrada inclinada 35° al fondo del abismo con el Contenedor Térmico Clasificado
		float yaw = Mathf.Atan2(-_dirAbismo.X, -_dirAbismo.Z);
		Vector3 posBov = _posFondoAbismo + _dirAbismo * 34.5f;
		posBov.Y = _yFondoAbismo;
		_bovedaRaiz = new Node3D { Name = "BovedaEnterrada35", GlobalPosition = posBov, RotationDegrees = new Vector3(0, Mathf.RadToDeg(yaw), 0) };
		AddChild(_bovedaRaiz);

		var matBov = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.35f), Metallic = 0.42f, Roughness = 0.65f };
		var marcoInclinado = new Node3D { RotationDegrees = new Vector3(0, 0, 35.0f), Position = new Vector3(0, 1.8f, 0) };
		_bovedaRaiz.AddChild(marcoInclinado);
		// Techo + paredes laterales abiertas al frente para poder entrar caminando directo al Contenedor!
		marcoInclinado.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(6.2f, 0.45f, 5.4f) }, Position = new Vector3(0, 2.2f, 0), MaterialOverride = matBov, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		marcoInclinado.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.45f, 4.4f, 5.4f) }, Position = new Vector3(-2.9f, 0, 0), MaterialOverride = matBov, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		marcoInclinado.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.45f, 4.4f, 5.4f) }, Position = new Vector3(2.9f, 0, 0), MaterialOverride = matBov, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		marcoInclinado.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(6.2f, 4.4f, 0.45f) }, Position = new Vector3(0, 0, -2.5f), MaterialOverride = matBov, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

		_posContenedorTermico = posBov + Vector3.Up * 0.55f;
		_contenedorTermicoNodo = new Node3D { Name = "ContenedorTermicoClasificado", GlobalPosition = _posContenedorTermico };
		AddChild(_contenedorTermicoNodo);
		_contenedorTermicoNodo.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.95f, 0.68f, 0.68f) },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.46f, 0.72f), Metallic = 0.65f, Roughness = 0.30f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_contenedorTermicoNodo.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.65f, OuterRadius = 0.74f, Rings = 14, RingSegments = 6 },
			Position = new Vector3(0, -0.35f, 0),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 0.96f, 1.0f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_contenedorTermicoNodo.AddChild(new Label3D
		{
			Text = "🧊 CONTENEDOR TÉRMICO CLASIFICADO\n[E] RECUPERAR (+SUMINISTROS)",
			Position = new Vector3(0, 1.35f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0026f,
			FontSize = 24,
			OutlineSize = 6,
			Modulate = new Color(0.32f, 0.98f, 1.0f),
			OutlineModulate = Colors.Black,
		});

		float dur = ReproducirVoz("etapa2_gas_boveda");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Incendios,
			"ETAPA 2/5 · FUGAS DE GAS Y BÓVEDA 35°",
			"DR. MENDOZA: ¡CIERRA LAS 3 VÁLVULAS Y TOMA EL CONTENEDOR!",
			"FUGAS EN LLAMAS EN EL ABISMO",
			_posContenedorTermico,
			"Cierra las 3 válvulas de gas [E] y entra a la bóveda inclinada 35° para recuperar el Contenedor Térmico.",
			dur);
		_mundo.Combate?.MostrarAlerta("🔥 ETAPA 2/5 · Cierra las 3 válvulas de gas [E] y recupera el Contenedor Térmico en la Bóveda 35°!", 4.8f);
	}

	// =========================================================================
	// ETAPA 3 — ESCAPE DEL ABISMO · CUENTA REGRESIVA METEORITO (40 s)
	// =========================================================================
	private void IniciarEtapa3EscapeMeteorito()
	{
		Etapa = EtapaApocalipsis.Etapa3EscapeMeteorito;
		_tiempoEtapa = 40.0f;
		_timerEscombrosReplica = 1.6f;

		// Spawnear Moto de Escape justo al tope de la rampa para salir disparado!
		if (!_motoEscapeSpawneada)
		{
			_motoEscapeSpawneada = true;
			Vector3 posMoto = _posRampaEntrada - _dirAbismo * 4.5f + _rightAbismo * 3.0f;
			posMoto.Y = _mundo.ObtenerAlturaSuelo(posMoto.X, posMoto.Z);
			float yawEscape = Mathf.Atan2(_dirAbismo.X, _dirAbismo.Z);
			_mundo.SpawnearMotoMision(posMoto, yawEscape);
			if (_jugador?.RadarActual != null)
			{
				_jugador.RadarActual.VehiculoAliadoMisionPos = posMoto;
				_jugador.RadarActual.VehiculoAliadoMisionEtiqueta = "🏍️ MOTO ESCAPE";
			}
		}

		// Elegir zona de impacto del Meteorito (~82m fuera de la rampa para ver la bola de fuego gigante y abrir el Cráter!)
		_posObjetivoMeteorito = _posRampaEntrada - _dirAbismo * 82.0f + _rightAbismo * 18.0f;
		_posObjetivoMeteorito.Y = _mundo.ObtenerAlturaSuelo(_posObjetivoMeteorito.X, _posObjetivoMeteorito.Z);

		var des = _mundo?.Clima?.Extremo?.Desastres;
		_mundo?.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.Meteorito, esSorpresivo: false);
		if (des != null)
		{
			des.PausarRespawnMeteoritoPorMision = true;
			des.LanzarMeteoritoMision(40.0f, _posObjetivoMeteorito);
		}

		ReproducirVoz("etapa3_escape");
		_mundo?.Combate?.MostrarAlerta("☄ ETAPA 3/5 · ¡METEORITO EN 40s! Sube del abismo por la rampa o con el Gancho y aléjate!", 5.2f);
	}

	// =========================================================================
	// ETAPA 4 — CORAZÓN DEL CRÁTER (6 Comandos Saqueadores + Núcleo Meteorito)
	// =========================================================================
	private void IniciarEtapa4CorazonCrater()
	{
		Etapa = EtapaApocalipsis.Etapa4CorazonCrater;
		_tiempoEtapa = 0.0f;
		_comandosAbatidos = 0;
		_nucleoExtraido = false;

		var des = _mundo?.Clima?.Extremo?.Desastres;
		Vector3 centroCrater = (des != null && des.CraterActivo) ? des.CraterCentro : _posObjetivoMeteorito;
		float ySueloC = _mundo.ObtenerAlturaSuelo(centroCrater.X, centroCrater.Z);
		_posNucleoCrater = new Vector3(centroCrater.X, ySueloC - 2.6f, centroCrater.Z);

		// 1. Núcleo del Meteorito brillante en el fondo del cráter
		_nucleoCraterNodo = new Node3D { Name = "NucleoMeteoritoMision02", GlobalPosition = _posNucleoCrater };
		AddChild(_nucleoCraterNodo);

		_nucleoCristal = new Node3D { Position = new Vector3(0, 1.15f, 0) };
		_nucleoCraterNodo.AddChild(_nucleoCristal);
		_nucleoCristal.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.72f, Height = 1.44f, RadialSegments = 12, Rings = 8 },
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.62f, 0.14f),
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_nucleoCraterNodo.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.45f, Height = 26.0f, RadialSegments = 8 },
			Position = new Vector3(0, 13.0f, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.56f, 0.14f, 0.34f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_nucleoCraterNodo.AddChild(new Label3D
		{
			Text = "☄ NÚCLEO DEL METEORITO\n[E] EXTRAER (CONTENEDOR TÉRMICO ACTIVO)",
			Position = new Vector3(0, 2.85f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0028f,
			FontSize = 26,
			OutlineSize = 6,
			Modulate = new Color(1.0f, 0.86f, 0.28f),
			OutlineModulate = Colors.Black,
		});

		// 2. Spawnear 6 comandos saqueadores rodeando el borde del cráter
		_comandosCrater.Clear();
		_totalComandosCrater = 6;
		for (int i = 0; i < _totalComandosCrater; i++)
		{
			float ang = i * (Mathf.Tau / _totalComandosCrater);
			float rad = 22.0f + (i % 2) * 5.0f;
			Vector3 posE = new Vector3(centroCrater.X + Mathf.Cos(ang) * rad, ySueloC, centroCrater.Z + Mathf.Sin(ang) * rad);
			posE.Y = _mundo.ObtenerAlturaSuelo(posE.X, posE.Z) + 0.12f;

			var ene = new EnemigoIA();
			AddChild(ene);
			ene.Inicializar(posE, pesado: (i % 3 == 0), oleada: 2, _jugador, _mundo.Combate, _mundo.Gestor, bando: 0);
			_comandosCrater.Add(ene);
		}

		float dur = ReproducirVoz("etapa4_crater");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Meteorito,
			"ETAPA 4/5 · CORAZÓN DEL CRÁTER",
			"COMANDOS SAQUEADORES RODEANDO EL NÚCLEO",
			"CONTENEDOR TÉRMICO ACTIVO · PROTEGIDO",
			_posNucleoCrater,
			"Abate a los 6 comandos saqueadores alrededor del cráter, baja al fondo humeante y extrae el Núcleo con [E].",
			dur);
		_mundo?.Combate?.MostrarAlerta("⚔ ETAPA 4/5 · ¡Abate a los 6 comandos saqueadores y extrae el Núcleo del Cráter [E]!", 5.0f);
	}

	// =========================================================================
	// ETAPA 5 — EVACUACIÓN FINAL EN APOCALIPSIS TOTAL
	// =========================================================================
	private void IniciarEtapa5EvacuacionFinal()
	{
		Etapa = EtapaApocalipsis.Etapa5EvacuacionFinal;
		_tiempoEtapa = 0.0f;

		var des = _mundo?.Clima?.Extremo?.Desastres;
		if (des != null) des.PausarRespawnMeteoritoPorMision = false;
		_mundo?.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.ApocalipsisTotal, esSorpresivo: false);

		// Elegir Punto de Extracción emblemático (Parque Santos Michelena o Estadio Hermanos Ghersi Páez)
		bool usarParque = GD.Randf() < 0.55f;
		_nombreEvacuacion = usarParque ? "Parque Santos Michelena" : "Estadio Hermanos Ghersi Páez";
		Vector2 xzEv = usarParque ? new Vector2(347.8f, 49.8f) : new Vector2(712.6f, 81.8f);
		float yEv = _mundo.ObtenerAlturaSuelo(xzEv.X, xzEv.Y);
		_posEvacuacion = new Vector3(xzEv.X, yEv, xzEv.Y);

		// Spawnear Moto de Evacuación junto al borde del cráter por si el jugador necesita transporte rápido
		Vector3 posMotoEv = _posNucleoCrater + Vector3.Right * 24.0f;
		posMotoEv.Y = _mundo.ObtenerAlturaSuelo(posMotoEv.X, posMotoEv.Z);
		_mundo.SpawnearMotoMision(posMotoEv, 0.0f);
		if (_jugador?.RadarActual != null)
		{
			_jugador.RadarActual.VehiculoAliadoMisionPos = posMotoEv;
			_jugador.RadarActual.VehiculoAliadoMisionEtiqueta = "🏍️ MOTO EVACUACIÓN";
		}

		// Construir Baliza Luminosa Esmeralda de Extracción
		_balizaEvacuacionRaiz = new Node3D { Name = "BalizaEvacuacionApocalipsis", GlobalPosition = _posEvacuacion };
		AddChild(_balizaEvacuacionRaiz);

		var matHaz = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.18f, 1.0f, 0.52f, 0.38f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};
		_balizaEvacuacionRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.4f, BottomRadius = 8.5f, Height = 160.0f, RadialSegments = 14, CapTop = false, CapBottom = false },
			Position = new Vector3(0, 80.0f, 0),
			MaterialOverride = matHaz,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_balizaEvacuacionRaiz.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 11.2f, OuterRadius = 12.0f, Rings = 20, RingSegments = 6 },
			Position = new Vector3(0, 0.25f, 0),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 1.0f, 0.56f) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		_balizaEvacuacionRaiz.AddChild(new Label3D
		{
			Text = $"🚁 PUNTO DE EXTRACCIÓN\n{_nombreEvacuacion.ToUpperInvariant()}",
			Position = new Vector3(0, 9.0f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0032f,
			FontSize = 30,
			OutlineSize = 7,
			Modulate = new Color(0.35f, 1.0f, 0.62f),
			OutlineModulate = Colors.Black,
		});

		float dur = ReproducirVoz("etapa5_evacuacion");
		MostrarPantallaHolografica(
			PantallaAlertaDesastre3D.ModoAlerta.Apocalipsis,
			"ETAPA 5/5 · EVACUACIÓN FINAL",
			"APOCALIPSIS TOTAL EN MARACAY",
			$"EXTRACCIÓN: {_nombreEvacuacion.ToUpperInvariant()}",
			_posEvacuacion,
			$"Lleva el Núcleo y a los rescatados hasta {_nombreEvacuacion} siguiendo la baliza verde y el radar.",
			dur);
		_mundo?.Combate?.MostrarAlerta($"🚁 ETAPA 5/5 · ¡EVACUACIÓN FINAL! Lleva el Núcleo a {_nombreEvacuacion} siguiendo la baliza verde!", 5.2f);
	}

	private void CompletarEvacuacion()
	{
		Etapa = EtapaApocalipsis.Resultados;
		_animResultados = 0.0f;
		_puntuacion += 1500;

		string rango = _puntuacion >= 5200 ? "S" : (_puntuacion >= 4000 ? "A" : (_puntuacion >= 2800 ? "B" : "C"));
		Color colR = rango == "S" ? new Color(1.0f, 0.88f, 0.22f) : (rango == "A" ? new Color(0.32f, 1.0f, 0.62f) : new Color(0.38f, 0.86f, 1.0f));
		int mins = (int)(_tiempoTotal / 60.0f);
		int segs = (int)(_tiempoTotal % 60.0f);

		if (_lblResRango != null)
		{
			_lblResRango.Text = $"★ RANGO {rango} ★";
			_lblResRango.AddThemeColorOverride("font_color", colR);
		}
		if (_lblResStats != null)
		{
			_lblResStats.Text =
				$"PUNTUACIÓN TOTAL: {_puntuacion:N0} PTS\n" +
				$"SOBREVIVIENTES RESCATADOS: {_sobrevivientesRescatados}/4   ·   VÁLVULAS CERRADAS: {_valvulasCerradas}/3\n" +
				$"COMANDOS ABATIDOS: {_comandosAbatidos}/{_totalComandosCrater}   ·   NÚCLEO EXTRAÍDO: SÍ\n" +
				$"EXTRACCIÓN: {_nombreEvacuacion}   ·   TIEMPO: {mins:D2}:{segs:D2}";
		}
		if (_panelHud != null) _panelHud.Visible = false;
		if (_panelResultados != null)
		{
			_panelResultados.Visible = true;
			_panelResultados.Modulate = new Color(1, 1, 1, 0);
		}
		ActualizarLayoutHud();
		ReproducirVoz("victoria");
		_mundo?.Gestor?.Audio?.ReproducirBaja(true);
		TelemetriaLive.Info("MISION_APO", $"EVACUACION_COMPLETADA | rango={rango} pts={_puntuacion} tiempo={_tiempoTotal:F0}s");
	}

	private void IniciarSupervivenciaInfinita()
	{
		Etapa = EtapaApocalipsis.SupervivenciaInfinita;
		if (_panelResultados != null) _panelResultados.Visible = false;
		if (_panelHud != null) _panelHud.Visible = true;
		_timerNuevaEmergencia = 2.0f;
		_rescatesInfinitos = 0;
		_mundo?.Combate?.MostrarAlerta("🔥 MODO SUPERVIVENCIA APOCALIPSIS ACTIVO · Rescata sobrevivientes y recupera cajas perdidas en Maracay!", 4.0f);
	}

	private void SpawnearEmergenciaSupervivencia()
	{
		if (_jugador == null || _mundo == null) return;
		bool esCaja = GD.Randf() < 0.45f;
		float ang = (float)GD.RandRange(0.0, Mathf.Tau);
		float dist = (float)GD.RandRange(38.0, 88.0);
		Vector3 pos = _jugador.GlobalPosition + new Vector3(Mathf.Cos(ang) * dist, 0.0f, Mathf.Sin(ang) * dist);
		pos.Y = _mundo.ObtenerAlturaSuelo(pos.X, pos.Z);

		var raiz = new Node3D { Name = esCaja ? "CajaPerdidaApocalipsis" : "SobrevivienteInfinitoApo", GlobalPosition = pos };
		AddChild(raiz);

		Color col = esCaja ? new Color(1.0f, 0.84f, 0.22f) : new Color(0.32f, 1.0f, 0.58f);
		raiz.AddChild(new MeshInstance3D
		{
			Mesh = esCaja ? new BoxMesh { Size = new Vector3(1.0f, 0.72f, 0.72f) } : new BoxMesh { Size = new Vector3(0.50f, 1.75f, 0.36f) },
			Position = new Vector3(0, esCaja ? 0.36f : 0.88f, 0),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = col, Roughness = 0.55f },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		raiz.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.35f, Height = 45.0f, RadialSegments = 8 },
			Position = new Vector3(0, 22.5f, 0),
			MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(col.R, col.G, col.B, 0.32f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
		var lbl = new Label3D
		{
			Text = esCaja ? "📦 CAJA PERDIDA\n[E] RECUPERAR" : "🆘 SOBREVIVIENTE\n[E] RESCATAR",
			Position = new Vector3(0, 2.5f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FixedSize = true,
			PixelSize = 0.0028f,
			FontSize = 26,
			OutlineSize = 6,
			Modulate = col,
			OutlineModulate = Colors.Black,
		};
		raiz.AddChild(lbl);

		_emergenciasInf.Add(new EmergenciaSupervivencia { EsCaja = esCaja, Raiz = raiz, Etiqueta = lbl, Pos = pos });
		string calle = _mundo.ObtenerCalleCercana(pos, 60.0f);
		_mundo.Combate?.MostrarAlerta(
			esCaja ? $"📦 ¡CAJA DE SUMINISTROS PERDIDA detectada en {calle} ({dist:F0}m)!" : $"🆘 ¡SEÑAL VITAL DETECTADA! Sobreviviente pidiendo auxilio en {calle} ({dist:F0}m)",
			3.2f);
	}

	// =========================================================================
	// INTERACCIONES DEL JUGADOR ([E] / USAR + SONAR [X])
	// =========================================================================
	public void NotificarPulsoSonar()
	{
		if (!Activa) return;
		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			int pendientes = 0;
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				s.ReveladoSonar = true;
				pendientes++;
				if (s.AroSonar != null) s.AroSonar.Scale = Vector3.One * 1.45f;
			}
			if (pendientes > 0)
			{
				_mundo?.Combate?.MostrarAlerta($"📡 SONAR: {pendientes} señales vitales fijadas en el abismo (sigue los marcadores verdes/cian)", 2.8f);
			}
		}
	}

	public string ObtenerEtiquetaInteraccionCercana(Vector3 posJug)
	{
		if (!Activa) return "";

		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				if (posJug.DistanceSquaredTo(s.Pos) <= 3.6f * 3.6f)
				{
					bool bloq = s.EscombroBloqueo != null && IsInstanceValid(s.EscombroBloqueo) && !s.EscombroBloqueo.Roto;
					return bloq ? "DESPEJAR" : "RESCATAR";
				}
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa2GasYBoveda)
		{
			foreach (var v in _valvulasGas)
			{
				if (!v.Cerrada && posJug.DistanceSquaredTo(v.Pos) <= 3.6f * 3.6f)
					return "CERRAR GAS";
			}
			if (!_contenedorRecogido && posJug.DistanceSquaredTo(_posContenedorTermico) <= 3.8f * 3.8f)
				return "CONTENEDOR";
		}
		else if (Etapa == EtapaApocalipsis.Etapa4CorazonCrater)
		{
			if (!_nucleoExtraido && posJug.DistanceSquaredTo(_posNucleoCrater) <= 4.4f * 4.4f)
				return "NÚCLEO";
		}
		else if (Etapa == EtapaApocalipsis.SupervivenciaInfinita)
		{
			foreach (var em in _emergenciasInf)
			{
				if (!em.Resuelta && posJug.DistanceSquaredTo(em.Pos) <= 4.0f * 4.0f)
					return em.EsCaja ? "ABRIR CAJA" : "RESCATAR";
			}
		}
		return "";
	}

	public bool IntentarInteractuarCercano(Vector3 posJug)
	{
		if (!Activa) return false;

		if (Etapa == EtapaApocalipsis.Etapa1RescateAbismo)
		{
			foreach (var s in _sobrevivientes)
			{
				if (s.Rescatado) continue;
				if (posJug.DistanceSquaredTo(s.Pos) <= 3.8f * 3.8f)
				{
					if (s.EscombroBloqueo != null && IsInstanceValid(s.EscombroBloqueo) && !s.EscombroBloqueo.Roto)
					{
						s.EscombroBloqueo.Romper();
						return true;
					}
					s.Rescatado = true;
					_sobrevivientesRescatados++;
					_puntuacion += 350;
					_mundo?.Gestor?.CrearPuffVfx(s.Pos + Vector3.Up, Vector3.Up * 1.8f, 0.35f, 1.6f, 0.4f, new Color(0.32f, 1.0f, 0.56f, 0.92f), true);
					_mundo?.Gestor?.Audio?.ReproducirBaja(true);
					if (s.Raiz != null && IsInstanceValid(s.Raiz)) s.Raiz.QueueFree();
					_mundo?.Combate?.MostrarAlerta($"✅ ¡{s.Nombre} RESCATADO! ({_sobrevivientesRescatados}/4) +350 pts", 2.6f);
					if (_sobrevivientesRescatados >= _sobrevivientes.Count)
					{
						IniciarEtapa2GasYBoveda();
					}
					return true;
				}
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa2GasYBoveda)
		{
			foreach (var v in _valvulasGas)
			{
				if (!v.Cerrada && posJug.DistanceSquaredTo(v.Pos) <= 3.8f * 3.8f)
				{
					v.Cerrada = true;
					_valvulasCerradas++;
					_puntuacion += 250;
					if (v.Llama != null) v.Llama.Visible = false;
					if (v.Etiqueta != null) v.Etiqueta.Text = $"✅ VÁLVULA #{v.Id} CERRADA";
					_mundo?.Gestor?.CrearPuffVfx(v.Pos + Vector3.Up * 1.4f, Vector3.Up * 2.2f, 0.35f, 1.6f, 0.55f, new Color(0.85f, 0.90f, 0.95f, 0.72f), false);
					_mundo?.Gestor?.Audio?.ReproducirBaja(false);
					_mundo?.Combate?.MostrarAlerta($"✅ Válvula de gas #{v.Id} cerrada ({_valvulasCerradas}/3) +250 pts", 2.4f);
					VerificarFinEtapa2();
					return true;
				}
			}
			if (!_contenedorRecogido && posJug.DistanceSquaredTo(_posContenedorTermico) <= 4.0f * 4.0f)
			{
				_contenedorRecogido = true;
				TieneContenedorTermico = true;
				_puntuacion += 500;
				_jugador?.Curar(60.0f);
				_jugador?.AgregarMunicionPesada(6, 6);
				if (_contenedorTermicoNodo != null && IsInstanceValid(_contenedorTermicoNodo)) _contenedorTermicoNodo.QueueFree();
				_mundo?.Gestor?.Audio?.ReproducirBaja(true);
				_mundo?.Combate?.MostrarAlerta("🧊 ¡CONTENEDOR TÉRMICO CLASIFICADO RECUPERADO! (+60 HP, +6 RPG/C4, +500 pts)", 3.0f);
				VerificarFinEtapa2();
				return true;
			}
		}
		else if (Etapa == EtapaApocalipsis.Etapa4CorazonCrater)
		{
			if (!_nucleoExtraido && posJug.DistanceSquaredTo(_posNucleoCrater) <= 4.8f * 4.8f)
			{
				if (_comandosAbatidos < _totalComandosCrater)
				{
					_mundo?.Combate?.MostrarAlerta($"⚔ ¡Aún quedan {_totalComandosCrater - _comandosAbatidos} comandos saqueadores alrededor del cráter!", 2.4f);
					return true;
				}
				_nucleoExtraido = true;
				TieneNucleoMeteorito = true;
				_puntuacion += 800;
				if (_nucleoCraterNodo != null && IsInstanceValid(_nucleoCraterNodo)) _nucleoCraterNodo.QueueFree();
				_mundo?.Gestor?.CrearOndaChoqueHorizontal(_posNucleoCrater + Vector3.Up, 6.0f, 0.42f);
				_mundo?.Gestor?.Audio?.ReproducirBaja(true);
				_mundo?.Combate?.MostrarAlerta("☄ ¡NÚCLEO DEL METEORITO EXTRAÍDO Y ASEGURADO EN EL CONTENEDOR TÉRMICO! (+800 pts)", 3.2f);
				IniciarEtapa5EvacuacionFinal();
				return true;
			}
		}
		else if (Etapa == EtapaApocalipsis.SupervivenciaInfinita)
		{
			foreach (var em in _emergenciasInf)
			{
				if (!em.Resuelta && posJug.DistanceSquaredTo(em.Pos) <= 4.2f * 4.2f)
				{
					em.Resuelta = true;
					_rescatesInfinitos++;
					_puntuacion += em.EsCaja ? 300 : 450;
					_jugador?.Curar(35.0f);
					_jugador?.AgregarMunicionPesada(3, 3);
					if (em.Raiz != null && IsInstanceValid(em.Raiz)) em.Raiz.QueueFree();
					_mundo?.Gestor?.Audio?.ReproducirBaja(true);
					_mundo?.Combate?.MostrarAlerta(
						em.EsCaja ? "📦 ¡Caja perdida recuperada! +35 HP · +3 RPG/C4 · +300 pts" : $"✅ ¡Sobreviviente rescatado en el Apocalipsis! (Total: {_rescatesInfinitos}) +450 pts",
						2.6f);
					return true;
				}
			}
		}
		return false;
	}

	private void VerificarFinEtapa2()
	{
		if (_valvulasCerradas >= _valvulasGas.Count && _contenedorRecogido)
		{
			IniciarEtapa3EscapeMeteorito();
		}
	}

	// =========================================================================
	// LOOP PRINCIPAL DE LA CAMPAÑA
	// =========================================================================
	public override void _Process(double delta)
	{
		if (!Activa || _jugador == null || _mundo == null) return;
		float dt = Mathf.Clamp((float)delta, 0.001f, 0.06f);

		var vp = GetViewport();
		if (vp != null && vp.GetVisibleRect().Size.DistanceSquaredTo(_ultVpSize) > 4.0f)
			ActualizarLayoutHud();

		if (Etapa == EtapaApocalipsis.Resultados)
		{
			_animResultados = Mathf.Min(1.0f, _animResultados + dt * 2.4f);
			if (_panelResultados != null) _panelResultados.Modulate = new Color(1, 1, 1, _animResultados);
			return;
		}

		_tiempoTotal += dt;
		ActualizarAccesoFisicoAbismoYCrater();

		// Animar cables chispeando en el abismo durante Etapas 1, 2 y 3
		if (Etapa >= EtapaApocalipsis.Etapa1RescateAbismo && Etapa <= EtapaApocalipsis.Etapa3EscapeMeteorito && _puntosCablesAbismo.Count > 0)
		{
			_timerChispaCable -= dt;
			if (_timerChispaCable <= 0.0f)
			{
				_timerChispaCable = _esMovil ? 0.65f : 0.35f;
				Vector3 pc = _puntosCablesAbismo[GD.RandRange(0, _puntosCablesAbismo.Count - 1)];
				_mundo.Gestor?.CrearPuffVfx(pc, Vector3.Down * 1.4f, 0.14f, 0.65f, 0.25f, new Color(0.32f, 0.84f, 1.0f, 0.92f), true);
			}
		}

		Vector3? objetivoRadar = null;
		string etqRadar = "OBJETIVO";
		Color colRadar = new Color(1.0f, 0.65f, 0.16f);

		switch (Etapa)
		{
			case EtapaApocalipsis.PrologoEclipse:
				_tiempoEtapa -= dt;
				if (!_eclipseDisparadoPrologo && _tiempoEtapa <= 15.0f)
				{
					_eclipseDisparadoPrologo = true;
					_mundo.Clima?.Extremo?.EstablecerTipo(ClimaExtremoMaracay.TipoClimaExtremo.EclipseTotal, esSorpresivo: false);
					_mundo.Ambientacion?.NotificarExplosionACiviles(_jugador.GlobalPosition, 110.0f);
				}
				_timerRayoPrologo -= dt;
				if (_timerRayoPrologo <= 0.0f)
				{
					_timerRayoPrologo = 4.0f;
					Vector3 pRayo = _jugador.GlobalPosition + new Vector3((float)GD.RandRange(-28, 28), 6.0f, (float)GD.RandRange(-28, 28));
					_mundo.Clima?.Extremo?.InyectarFlashExterno(0.95f);
					_mundo.Gestor?.CrearPuffVfx(pRayo, Vector3.Up * 2.5f, 0.6f, 3.2f, 0.45f, new Color(0.45f, 0.82f, 1.0f, 0.95f), true);
					_mundo.Gestor?.Audio?.ReproducirTransformadorArco(_jugador.GlobalPosition.DistanceTo(pRayo));
				}
				_lblEtapa.Text = "🌑 PRÓLOGO · EL CIELO SE OSCURECE";
				_lblObjetivo.Text = $"Eclipse Solar Total en La Coromoto · Terremoto en {Mathf.CeilToInt(Mathf.Max(0, _tiempoEtapa))}s";
				_lblDetalle.Text = "Observa el Anillo de Diamante · Equipa Linterna [Z] / NVG [I] / Sonar [X]";
				if (_tiempoEtapa <= 0.0f) IniciarEtapa1RescateAbismo();
				break;

			case EtapaApocalipsis.Etapa1RescateAbismo:
				_timerAuxilioAudio -= dt;
				SobrevivienteAbismo masCercano = null;
				float bestSq = float.MaxValue;
				foreach (var s in _sobrevivientes)
				{
					if (s.Rescatado) continue;
					if (s.BrazoIzq != null && s.BrazoDer != null)
					{
						float w = Mathf.Sin(_tiempoTotal * 6.5f + s.Id) * 0.42f;
						s.BrazoIzq.Rotation = new Vector3(0, 0, 0.35f + w);
						s.BrazoDer.Rotation = new Vector3(0, 0, -0.35f - w);
					}
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(s.Pos);
					if (dSq < bestSq) { bestSq = dSq; masCercano = s; }
				}
				if (masCercano != null)
				{
					objetivoRadar = masCercano.Pos;
					etqRadar = masCercano.EsCientifico ? "CIENTÍFICO" : $"RESCATE #{masCercano.Id}";
					colRadar = new Color(0.32f, 1.0f, 0.56f);
					if (_timerAuxilioAudio <= 0.0f && _voces.TryGetValue("auxilio_abismo", out var stAux))
					{
						_timerAuxilioAudio = 9.5f;
						_canalAuxilio3D.GlobalPosition = masCercano.Pos + Vector3.Up * 1.5f;
						_canalAuxilio3D.Stream = stAux;
						_canalAuxilio3D.Play();
					}
				}
				_lblEtapa.Text = "🌋 ETAPA 1/5 · RESCATE EN EL ABISMO";
				_lblObjetivo.Text = $"Sobrevivientes rescatados: {_sobrevivientesRescatados}/4 · Baja por la rampa o usa Gancho";
				_lblDetalle.Text = $"PTS: {_puntuacion:N0} · [X] Sonar · [E]/Palanca despejar escombros · [Z] Luz / [I] NVG";
				break;

			case EtapaApocalipsis.Etapa2GasYBoveda:
				ValvulaGasAbismo proxValv = null;
				float bestV = float.MaxValue;
				foreach (var v in _valvulasGas)
				{
					if (v.Cerrada) continue;
					v.AcumVfx += dt;
					if (v.AcumVfx >= 0.22f)
					{
						v.AcumVfx = 0.0f;
						_mundo.Gestor?.CrearPuffVfx(v.Pos + Vector3.Up * 2.2f, Vector3.Up * 3.4f, 0.30f, 1.35f, 0.45f, new Color(1.0f, 0.46f, 0.08f, 0.86f), true);
					}
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(v.Pos);
					if (dSq < bestV) { bestV = dSq; proxValv = v; }
				}
				if (!_contenedorRecogido && _contenedorTermicoNodo != null && IsInstanceValid(_contenedorTermicoNodo))
				{
					_contenedorTermicoNodo.RotateY(dt * 1.6f);
				}
				if (proxValv != null)
				{
					objetivoRadar = proxValv.Pos;
					etqRadar = $"GAS #{proxValv.Id}";
					colRadar = new Color(1.0f, 0.48f, 0.14f);
				}
				else if (!_contenedorRecogido)
				{
					objetivoRadar = _posContenedorTermico;
					etqRadar = "BÓVEDA 35°";
					colRadar = new Color(0.28f, 0.96f, 1.0f);
				}
				_lblEtapa.Text = "🔥 ETAPA 2/5 · FUGAS DE GAS Y BÓVEDA 35°";
				_lblObjetivo.Text = $"Válvulas cerradas: {_valvulasCerradas}/3  ·  Contenedor Térmico: {(_contenedorRecogido ? "LISTO ✅" : "PENDIENTE")}";
				_lblDetalle.Text = $"PTS: {_puntuacion:N0} · Pulsa [E] en cada válvula y entra a la bóveda inclinada 35°";
				break;

			case EtapaApocalipsis.Etapa3EscapeMeteorito:
				var des3 = _mundo.Clima?.Extremo?.Desastres;
				float restMet = des3 != null && des3.MeteoritoEnCuentaRegresiva ? des3.MeteoritoTiempoRestante : Mathf.Max(0.0f, _tiempoEtapa);
				_tiempoEtapa = Mathf.Max(0.0f, _tiempoEtapa - dt);

				// Escombros cayendo por réplicas mientras escapas hacia arriba del abismo
				_timerEscombrosReplica -= dt;
				if (_timerEscombrosReplica <= 0.0f && _jugador.GlobalPosition.Y < _ySuperficieAbismo - 2.0f)
				{
					_timerEscombrosReplica = 1.4f;
					Vector3 pEsc = _jugador.GlobalPosition + _dirAbismo * (float)GD.RandRange(-6, 6) + _rightAbismo * (float)GD.RandRange(-4, 4) + Vector3.Up * 7.5f;
					_mundo.Gestor?.CrearPuffVfx(pEsc, Vector3.Down * 8.0f, 0.35f, 1.8f, 0.65f, new Color(0.42f, 0.38f, 0.34f, 0.78f), false);
					_jugador.AplicarSacudida(0.32f);
				}

				bool enAbismo = _jugador.GlobalPosition.Y < _ySuperficieAbismo - 2.2f;
				objetivoRadar = enAbismo ? _posRampaEntrada : _posObjetivoMeteorito;
				etqRadar = enAbismo ? "SALIDA RAMPA" : "IMPACTO METEORITO";
				colRadar = enAbismo ? new Color(1.0f, 0.86f, 0.24f) : new Color(1.0f, 0.24f, 0.16f);

				_lblEtapa.Text = "☄ ETAPA 3/5 · ESCAPE DEL ABISMO (METEORITO)";
				_lblObjetivo.Text = enAbismo
					? $"¡SUBE DEL ABISMO POR LA RAMPA O CON EL GANCHO! · Impacto en {restMet:F1}s"
					: $"¡METEORITO EN {restMet:F1}s! Aléjate en Moto y observa el impacto (eres inmune)";
				_lblDetalle.Text = $"PTS: {_puntuacion:N0} · Moto de escape lista al tope de la rampa";

				if (des3 != null && des3.MeteoritoImpactado)
				{
					_puntuacion += 500;
					IniciarEtapa4CorazonCrater();
				}
				break;

			case EtapaApocalipsis.Etapa4CorazonCrater:
				int vivos = 0;
				EnemigoIA proxEne = null;
				float bestE = float.MaxValue;
				for (int i = 0; i < _comandosCrater.Count; i++)
				{
					var e = _comandosCrater[i];
					if (e == null || !IsInstanceValid(e) || e.Muerto) continue;
					vivos++;
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(e.GlobalPosition);
					if (dSq < bestE) { bestE = dSq; proxEne = e; }
				}
				_comandosAbatidos = _totalComandosCrater - vivos;
				if (_nucleoCristal != null && IsInstanceValid(_nucleoCristal)) _nucleoCristal.RotateY(dt * 2.2f);

				if (proxEne != null)
				{
					objetivoRadar = proxEne.GlobalPosition;
					etqRadar = "COMANDO HOSTIL";
					colRadar = new Color(1.0f, 0.24f, 0.20f);
				}
				else
				{
					objetivoRadar = _posNucleoCrater;
					etqRadar = "NÚCLEO CRÁTER";
					colRadar = new Color(1.0f, 0.78f, 0.18f);
				}
				_lblEtapa.Text = "⚔ ETAPA 4/5 · CORAZÓN DEL CRÁTER";
				_lblObjetivo.Text = vivos > 0
					? $"Comandos saqueadores restantes: {vivos}/{_totalComandosCrater} · Luego baja y extrae el Núcleo"
					: "¡Perímetro despejado! Baja al fondo del cráter y extrae el Núcleo con [E]";
				_lblDetalle.Text = $"🧊 CONTENEDOR TÉRMICO ACTIVO · PTS: {_puntuacion:N0}";
				break;

			case EtapaApocalipsis.Etapa5EvacuacionFinal:
				float distEv = _jugador.GlobalPosition.DistanceTo(_posEvacuacion);
				objetivoRadar = _posEvacuacion;
				etqRadar = "EXTRACCIÓN";
				colRadar = new Color(0.26f, 1.0f, 0.56f);
				_lblEtapa.Text = "🚁 ETAPA 5/5 · EVACUACIÓN FINAL (APOCALIPSIS TOTAL)";
				_lblObjetivo.Text = $"Lleva el Núcleo a {_nombreEvacuacion} · {distEv:F0} m restantes";
				_lblDetalle.Text = $"☄ NÚCLEO ASEGURADO · 4/4 RESCATADOS · PTS: {_puntuacion:N0}";
				if (distEv <= 14.5f)
				{
					CompletarEvacuacion();
				}
				break;

			case EtapaApocalipsis.SupervivenciaInfinita:
				_timerNuevaEmergencia -= dt;
				int actInf = 0;
				EmergenciaSupervivencia proxInf = null;
				float bestInf = float.MaxValue;
				for (int i = _emergenciasInf.Count - 1; i >= 0; i--)
				{
					var em = _emergenciasInf[i];
					if (em.Resuelta) { _emergenciasInf.RemoveAt(i); continue; }
					actInf++;
					float dSq = _jugador.GlobalPosition.DistanceSquaredTo(em.Pos);
					if (dSq < bestInf) { bestInf = dSq; proxInf = em; }
				}
				if (_timerNuevaEmergencia <= 0.0f && actInf < 3)
				{
					_timerNuevaEmergencia = 28.0f;
					SpawnearEmergenciaSupervivencia();
				}
				if (proxInf != null)
				{
					objetivoRadar = proxInf.Pos;
					etqRadar = proxInf.EsCaja ? "CAJA PERDIDA" : "SOBREVIVIENTE";
					colRadar = proxInf.EsCaja ? new Color(1.0f, 0.84f, 0.22f) : new Color(0.32f, 1.0f, 0.58f);
				}
				_lblEtapa.Text = "🔥 SUPERVIVENCIA APOCALIPSIS (INFINITO)";
				_lblObjetivo.Text = $"Rescates / Cajas recuperadas: {_rescatesInfinitos} · Emergencias activas: {actInf}";
				_lblDetalle.Text = $"PTS: {_puntuacion:N0} · Sigue las balizas en el radar y pulsa [E] para rescatar";
				break;
		}

		if (_jugador.RadarActual != null)
		{
			_jugador.RadarActual.ObjetivoMisionPos = objetivoRadar;
			_jugador.RadarActual.ObjetivoMisionEtiqueta = etqRadar;
			_jugador.RadarActual.ObjetivoMisionColor = colRadar;
		}
	}
}

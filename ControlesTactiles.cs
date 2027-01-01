using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Controles táctiles automáticos para Android (.apk), modelados exactamente sobre D:\o_s_s_vr:
/// - Pantalla libre (TouchLookZone):
///     * 1 toque (corto, pegado o arrastrando) = solo cámara (NUNCA dispara por accidente).
///     * Doble toque rápido = 1 disparo inmediato (sin disparar al deslizar cámara o hacer zoom con 2 dedos).
///     * Doble toque dejando el dedo pegado en el 2º toque (>= 165 ms) = disparo continuo hasta soltar (incluso rotando cámara).
/// - Botón FUEGO dedicado (abajo-derecha): tocar 1 vez fija el DISPARO AUTOMÁTICO (FUEGO: FIJADO), volver a tocar lo detiene.
/// - Botón ARMAS (debajo del minimapa, mismo diseño e icono SVG que BtnSwitch de o_s_s_vr):
///     * Toque = abre/cierra Menú Holográfico de 15 armas.
///     * Deslizar ◄ ► = cambia de arma al instante sin abrir el menú.
///     * Mantener 2.0s = alterna la linterna de cabecera sin abrir el menú.
/// </summary>
public partial class ControlesTactiles : Control
{
	private const long TapMaxDurationMs = 250;
	private const long HoldStartMs = 165;
	private const long DoubleTapMaxIntervalMs = 340;
	private const float TapMaxDragBasePx = 28.0f;
	private const float DoubleTapMaxDistBasePx = 92.0f;
	private const float SwitchSwipeThresholdBasePx = 28.0f;
	private const float SwitchHoldFlashlightSec = 2.0f;
	private const float TurboHoldCasualSec = 2.0f;
	private const float VistaHoldInspectorSec = 3.0f;

	public bool Activo { get; private set; }
	public Vector2 Movimiento { get; private set; } = Vector2.Zero;
	public bool Disparando => _autoFireActivo || _dedoDisparoPantalla != -1;
	public bool AutoFireActivo => _autoFireActivo;
	public bool DisparandoSecundario => _btnSecundarioPresionado;
	public bool TurboTanque => _btnTurboPresionado || _turboToggle;
	/// <summary>0 = Caminar, 1 = Trote, 2 = Correr, 3 = Prone (conserva arma en todos los ciclos; mantener 2s entra en Casual sin arma).</summary>
	public int ModoMarchaMovil { get; private set; } = 0;

	public void EstablecerModoMarcha(int modo)
	{
		int clamped = Mathf.PosMod(modo, 4);
		if (ModoMarchaMovil == clamped) return;
		ModoMarchaMovil = clamped;
		QueueRedraw();
	}
	public bool FrenandoVehiculo => _btnFrenoPresionado;
	public bool DrifteandoVehiculo => _btnDriftPresionado;
	public bool HablandoMic => _btnMicPresionado;
	public bool DronSubiendo => _btnDronSubirPresionado && _jugador != null && _jugador.EnModoDron;
	public bool DronBajando => _btnDronBajarPresionado && _jugador != null && _jugador.EnModoDron;

	public bool ConsumirDisparoCanonPendiente()
	{
		bool v = _disparoCanonPendiente;
		_disparoCanonPendiente = false;
		return v;
	}

	public bool ConsumirDisparoMgPendiente()
	{
		bool v = _disparoMgPendiente;
		_disparoMgPendiente = false;
		return v;
	}

	private sealed class InfoToquePantalla
	{
		public long StartMs;
		public Vector2 StartPos;
		public Vector2 LastPos;
		public bool MovedFar;
		public bool EsSegundoToque;
		public bool HoldFiring;
	}

	private int _dedoMovimiento = -1;
	private Vector2 _centroPad;
	private Vector2 _posStick;
	private float _radioPad = 145.0f;
	private float _radioStick = 56.0f;
	private float _escala = 1.0f;
	private Vector2 _ultimoViewport = Vector2.Zero;

	private readonly Dictionary<int, Vector2> _dedosCamara = new();
	private readonly Dictionary<int, InfoToquePantalla> _toquesPantalla = new();
	private readonly HashSet<int> _dedosUiBloqueados = new();
	private float _prevPinchDist = -1.0f;

	private bool _autoFireActivo = false;
	private int _dedoDisparoPantalla = -1;
	private long _ultimoTapMs = 0;
	private Vector2 _ultimoTapPos = Vector2.Zero;

	// Doble toque en el centro de la palanca para activar/desactivar BINOC
	private int _padCenterDedo = -1;
	private long _padCenterStartMs = 0;
	private Vector2 _padCenterStartPos = Vector2.Zero;
	private bool _padCenterMoved = false;
	private long _padCenterLastTapMs = 0;
	private const long PadDoubleTapMaxMs = 380;

	private bool _btnSecundarioPresionado = false;
	private bool _btnKfBloqPresionado = false;
	private bool _btnTurboPresionado = false;
	private bool _btnFrenoPresionado = false;
	private bool _btnDriftPresionado = false;
	private bool _btnMicPresionado = false;
	private bool _btnDronSubirPresionado = false;
	private bool _btnDronBajarPresionado = false;
	private bool _turboToggle = false;
	private bool _disparoCanonPendiente = false;
	private bool _disparoMgPendiente = false;
	private float _feedbackLogsTimer = 0.0f;
	private int _ultimoNoLeidosChat = 0;

	// Gesto completo del botón ARMAS (igual que BtnSwitch en hud_vr.gd)
	private int _armasDedo = -1;
	private Vector2 _armasPosInicio = Vector2.Zero;
	private bool _armasDeslizo = false;
	private bool _armasHoldLinternaHecho = false;
	private float _armasHoldSeg = 0.0f;
	private float _armasSwipeFlashTimer = 0.0f;
	private Texture2D _armasIconoTex;

	// Gesto del botón marcha/postura a pie (TURBO): toque corto cicla Caminar/Trote/Correr/Prone conservando arma; mantener 2.0s entra a Modo Casual sin arma
	private int _turboHoldDedo = -1;
	private float _turboHoldSeg = 0.0f;
	private bool _turboHoldCasualHecho = false;

	// Gesto secreto del botón VISTA (1ªP ⇄ 3ªP): toque corto cambia perspectiva, mantener 3.0s abre Inspector 360 limpio
	private int _vistaDedo = -1;
	private string _vistaBtnId = "";
	private float _vistaHoldSeg = 0.0f;
	private bool _vistaHoldInspectorHecho = false;

	private Jugador _jugador;
	private readonly List<RectBoton> _botones = new();

	private sealed class RectBoton
	{
		public string Id;
		public string Texto;
		public Color ColorFondo;
		public Color ColorBorde;
		public Rect2 Rect;
		public int Dedo = -1;
		public int FontSize = 22;
	}

	public void Inicializar(Jugador jugador)
	{
		_jugador = jugador;
		Name = "ControlesTactiles";
		Activo = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) ||
				 OS.HasFeature("mobile") ||
				 DisplayServer.IsTouchscreenAvailable();

		Visible = Activo;
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);

		CargarIconoArmas();
		if (Activo)
		{
			RecalcularBotones();
		}
	}

	public void EstablecerActivoParaPruebas(bool activo)
	{
		Activo = activo;
		Visible = activo;
		if (activo)
		{
			if (_armasIconoTex == null) CargarIconoArmas();
			RecalcularBotones();
			QueueRedraw();
		}
	}

	public void DesactivarAutoFire()
	{
		if (_autoFireActivo)
		{
			_autoFireActivo = false;
			QueueRedraw();
		}
	}

	public void ResetearPorInspector()
	{
		ResetearEstadoTactil();
	}

	public Rect2 ObtenerRectBotonPorId(string id)
	{
		if (_botones.Count == 0) RecalcularBotones();
		foreach (var b in _botones)
		{
			if (b.Id == id && BotonVisible(b)) return b.Rect;
		}
		return new Rect2();
	}

	private void CargarIconoArmas()
	{
		if (_armasIconoTex != null) return;
		const string ruta = "res://assets/textures/tactical_weapon_switch.svg";
		if (FileAccess.FileExists(ruta))
		{
			string svgTxt = FileAccess.GetFileAsString(ruta);
			if (!string.IsNullOrEmpty(svgTxt))
			{
				var img = new Image();
				if (img.LoadSvgFromString(svgTxt, 0.25f) == Error.Ok && !img.IsEmpty())
				{
					_armasIconoTex = ImageTexture.CreateFromImage(img);
					return;
				}
			}
		}
		if (ResourceLoader.Exists(ruta))
		{
			_armasIconoTex = ResourceLoader.Load<Texture2D>(ruta);
		}
	}

	private void RecalcularBotones()
	{
		Vector2 vp = GetViewportRect().Size;
		if (vp.X < 100 || vp.Y < 100) return;

		_ultimoViewport = vp;
		_escala = Mathf.Clamp(vp.Y / 720.0f, 1.0f, 1.85f);

		// Márgenes amplios que alejan los botones de las zonas de gesto lateral/inferior de Android
		float safeRightExtra = 0.0f;
		float safeBottomExtra = 0.0f;
		Rect2I safe = DisplayServer.GetDisplaySafeArea();
		Vector2I winSz = DisplayServer.WindowGetSize();
		if (winSz.X > 100 && winSz.Y > 100 && safe.Size.X > 100 && safe.Size.Y > 100)
		{
			float sx = vp.X / winSz.X;
			float sy = vp.Y / winSz.Y;
			safeRightExtra = Mathf.Max(0.0f, (winSz.X - (safe.Position.X + safe.Size.X)) * sx);
			safeBottomExtra = Mathf.Max(0.0f, (winSz.Y - (safe.Position.Y + safe.Size.Y)) * sy);
		}

		// Joystick grande y cómodo abajo a la izquierda
		_radioPad = 114.0f * _escala;
		_radioStick = 45.0f * _escala;
		_centroPad = new Vector2(_radioPad + 54.0f * _escala, vp.Y - _radioPad - (46.0f * _escala + safeBottomExtra * 0.5f));
		if (_dedoMovimiento == -1) _posStick = _centroPad;

		_botones.Clear();

		float margenDer = Mathf.Max(82.0f * _escala, safeRightExtra + 48.0f * _escala);
		float margenAbj = Mathf.Max(58.0f * _escala, safeBottomExtra + 34.0f * _escala);
		float gap = 16.0f * _escala;

		// Botón dedicado FUEGO / DISPARO AUTO (abajo-derecha, estilo o_s_s_vr BtnAutoFire)
		float wFuego = 132.0f * _escala;
		float hFuego = 104.0f * _escala;
		float xFuego = vp.X - margenDer - wFuego;
		float yFuego = vp.Y - margenAbj - hFuego;

		float wSec = 98.0f * _escala;
		float hSec = 78.0f * _escala;
		float xIzq = xFuego - gap - wSec;

		int fsGrande = Mathf.RoundToInt(17.0f * _escala);
		int fsMed = Mathf.RoundToInt(15.0f * _escala);

		// 1. Botón FUEGO (toggle DISPARO AUTO / FUEGO: FIJADO)
		_botones.Add(new RectBoton
		{
			Id = "FUEGO",
			Texto = "FUEGO",
			ColorFondo = new Color(0.08f, 0.10f, 0.14f, 0.85f),
			ColorBorde = new Color(1.0f, 0.85f, 0.25f, 0.95f),
			Rect = new Rect2(xFuego, yFuego, wFuego, hFuego),
			FontSize = fsGrande
		});

		// 2. Botón ARMAS debajo del minimapa (mismo lugar, estética y funciones que BtnSwitch de o_s_s_vr)
		float mapScale = Mathf.Clamp(vp.Y / 720.0f, 1.0f, 1.6f);
		float mapSide = Mathf.Round(152.0f * mapScale);
		float wArmas = Mathf.Max(mapSide, 152.0f * _escala);
		float hArmas = 54.0f * _escala;
		float xArmas = vp.X - wArmas - 14.0f;
		float yArmas = 12.0f + mapSide + 8.0f * _escala;
		_botones.Add(new RectBoton
		{
			Id = "ARMAS",
			Texto = "ARMAS",
			ColorFondo = new Color(0.08f, 0.10f, 0.14f, 0.85f),
			ColorBorde = new Color(1.0f, 0.85f, 0.25f, 0.95f),
			Rect = new Rect2(xArmas, yArmas, wArmas, hArmas),
			FontSize = fsMed
		});

		// 2B. Botón BAG (4 slots · máx. 8 kg) justo debajo de ARMAS
		float hMoch = 44.0f * _escala;
		_botones.Add(new RectBoton
		{
			Id = "MOCHILA",
			Texto = "BAG",
			ColorFondo = new Color(0.06f, 0.14f, 0.20f, 0.82f),
			ColorBorde = new Color(0.38f, 0.92f, 1.0f, 0.88f),
			Rect = new Rect2(xArmas, yArmas + hArmas + 8.0f * _escala, wArmas, hMoch),
			FontSize = Mathf.Max(13, Mathf.RoundToInt(13.5f * _escala))
		});

		// SALTAR (solo a pie, a la izquierda de FUEGO)
		_botones.Add(new RectBoton
		{
			Id = "SALTAR",
			Texto = "SALTAR",
			ColorFondo = new Color(0.28f, 0.78f, 0.98f, 0.16f),
			ColorBorde = new Color(0.55f, 0.88f, 1.0f, 0.50f),
			Rect = new Rect2(xIzq, vp.Y - margenAbj - hSec, wSec, hSec),
			FontSize = fsMed
		});

		// FRENO (EXCLUSIVO al pilotar cualquier vehículo, en el lugar de SALTAR)
		_botones.Add(new RectBoton
		{
			Id = "FRENO",
			Texto = "FRENO",
			ColorFondo = new Color(0.94f, 0.18f, 0.16f, 0.24f),
			ColorBorde = new Color(1.0f, 0.44f, 0.36f, 0.72f),
			Rect = new Rect2(xIzq, vp.Y - margenAbj - hSec, wSec, hSec),
			FontSize = fsMed
		});

		// C4! / MG 12.7 / FRAG (encima de SALTAR / FRENO)
		float yC4 = vp.Y - margenAbj - hSec - gap - hSec;
		_botones.Add(new RectBoton
		{
			Id = "DETONAR",
			Texto = "C4!",
			ColorFondo = new Color(1.0f, 0.48f, 0.14f, 0.16f),
			ColorBorde = new Color(1.0f, 0.65f, 0.32f, 0.52f),
			Rect = new Rect2(xIzq, yC4, wSec, hSec),
			FontSize = fsMed
		});

		// Botones dedicados de LA HORA DEL KUNG FU (visibles solo en modo Puños/Kung Fu)
		float xKfCol = xIzq - gap - wSec;
		_botones.Add(new RectBoton
		{
			Id = "KF_PATADA",
			Texto = "PATADA",
			ColorFondo = new Color(0.95f, 0.44f, 0.10f, 0.28f),
			ColorBorde = new Color(1.0f, 0.78f, 0.24f, 0.90f),
			Rect = new Rect2(xIzq, yC4, wSec, hSec),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "KF_BLOQ",
			Texto = "BLOQ",
			ColorFondo = new Color(0.14f, 0.56f, 0.92f, 0.26f),
			ColorBorde = new Color(0.42f, 0.86f, 1.0f, 0.88f),
			Rect = new Rect2(xKfCol, vp.Y - margenAbj - hSec, wSec, hSec),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "KF_ROLL",
			Texto = "ESQUIVE",
			ColorFondo = new Color(0.14f, 0.78f, 0.48f, 0.26f),
			ColorBorde = new Color(0.42f, 1.0f, 0.72f, 0.88f),
			Rect = new Rect2(xKfCol, yC4, wSec, hSec),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "KF_TAUNT",
			Texto = "TAUNT",
			ColorFondo = new Color(0.62f, 0.22f, 0.86f, 0.24f),
			ColorBorde = new Color(0.86f, 0.56f, 1.0f, 0.85f),
			Rect = new Rect2(xFuego, yC4 - gap * 0.5f, wFuego, 46.0f * _escala),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "KF_KATANA",
			Texto = "KATANA",
			ColorFondo = new Color(0.08f, 0.58f, 0.36f, 0.30f),
			ColorBorde = new Color(0.28f, 1.0f, 0.62f, 0.94f),
			Rect = new Rect2(xKfCol, yC4 - hSec - gap, wSec, hSec),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "KF_GRAB",
			Texto = "AGARRE",
			ColorFondo = new Color(0.86f, 0.24f, 0.32f, 0.28f),
			ColorBorde = new Color(1.0f, 0.52f, 0.58f, 0.92f),
			Rect = new Rect2(xIzq, yC4 - hSec - gap, wSec, hSec),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});

		// Botones dedicados de PARKOUR EN MARACAY (visibles en Android durante la misión Parkour)
		float wPk = 86.0f * _escala;
		float hPk = 56.0f * _escala;
		float yPkRow1 = yC4 - hSec - gap;
		float yPkRow2 = yPkRow1 - hPk - gap * 0.65f;
		_botones.Add(new RectBoton
		{
			Id = "PK_FLIP",
			Texto = "FLIP",
			ColorFondo = new Color(0.08f, 0.72f, 0.56f, 0.34f),
			ColorBorde = new Color(0.32f, 1.00f, 0.80f, 0.92f),
			Rect = new Rect2(xIzq, yPkRow2, wPk, hPk),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "PK_BACK",
			Texto = "BACKFLIP",
			ColorFondo = new Color(0.14f, 0.56f, 0.94f, 0.34f),
			ColorBorde = new Color(0.46f, 0.88f, 1.00f, 0.92f),
			Rect = new Rect2(xKfCol, yPkRow2, wPk, hPk),
			FontSize = Mathf.Max(11, Mathf.RoundToInt(12.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "PK_ROLL",
			Texto = "ROLL",
			ColorFondo = new Color(0.92f, 0.62f, 0.14f, 0.34f),
			ColorBorde = new Color(1.00f, 0.86f, 0.34f, 0.92f),
			Rect = new Rect2(xKfCol - gap - wPk, yPkRow2, wPk, hPk),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "PK_DIVE",
			Texto = "DIVE",
			ColorFondo = new Color(0.76f, 0.28f, 0.88f, 0.34f),
			ColorBorde = new Color(0.94f, 0.62f, 1.00f, 0.92f),
			Rect = new Rect2(xKfCol - gap - wPk, yPkRow1, wPk, hPk),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});
		_botones.Add(new RectBoton
		{
			Id = "PK_PUSH",
			Texto = "EMPUJAR",
			ColorFondo = new Color(0.90f, 0.26f, 0.20f, 0.34f),
			ColorBorde = new Color(1.00f, 0.58f, 0.44f, 0.92f),
			Rect = new Rect2(xFuego, yPkRow2, wFuego, hPk),
			FontSize = Mathf.Max(12, Mathf.RoundToInt(13.0f * _escala))
		});

		// ▲ SUBIR y ▼ BAJAR (EXCLUSIVOS al volar el DRON FPV)
		_botones.Add(new RectBoton
		{
			Id = "DRON_UP",
			Texto = "▲ SUBIR",
			ColorFondo = new Color(0.14f, 0.78f, 0.52f, 0.30f),
			ColorBorde = new Color(0.42f, 1.0f, 0.74f, 0.90f),
			Rect = new Rect2(xIzq, yC4, wSec, hSec),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "DRON_DN",
			Texto = "▼ BAJAR",
			ColorFondo = new Color(0.16f, 0.58f, 0.94f, 0.30f),
			ColorBorde = new Color(0.46f, 0.86f, 1.0f, 0.90f),
			Rect = new Rect2(xIzq, vp.Y - margenAbj - hSec, wSec, hSec),
			FontSize = fsMed
		});

		// Botones compactos ▲ / ▼ de cambios de velocidad (EXCLUSIVOS en Moto Manual o 3 Modos)
		float wGear = 78.0f * _escala;
		float hGear = 56.0f * _escala;
		float xGear = xIzq - gap - wGear;
		_botones.Add(new RectBoton
		{
			Id = "SUBIR_M",
			Texto = "▲ VEL+",
			ColorFondo = new Color(0.92f, 0.50f, 0.12f, 0.28f),
			ColorBorde = new Color(1.0f, 0.78f, 0.34f, 0.85f),
			Rect = new Rect2(xGear, yC4, wGear, hGear),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "BAJAR_M",
			Texto = "▼ VEL-",
			ColorFondo = new Color(0.18f, 0.62f, 0.92f, 0.28f),
			ColorBorde = new Color(0.48f, 0.88f, 1.0f, 0.85f),
			Rect = new Rect2(xGear, yC4 + hGear + gap * 0.65f, wGear, hGear),
			FontSize = fsMed
		});

		// USAR (encima de C4!): OCULTO por defecto, solo aparece cuando hay interacción necesaria
		_botones.Add(new RectBoton
		{
			Id = "USAR",
			Texto = "USAR",
			ColorFondo = new Color(0.20f, 0.88f, 0.52f, 0.22f),
			ColorBorde = new Color(0.45f, 1.0f, 0.70f, 0.72f),
			Rect = new Rect2(xIzq, yC4 - gap - hSec, wSec, hSec),
			FontSize = fsMed
		});

		// DRON (a pie) / MIRA-VISTA (en vehículo) encima de FUEGO
		float hDron = 66.0f * _escala;
		float yDron = yFuego - gap - hDron;
		_botones.Add(new RectBoton
		{
			Id = "DRON",
			Texto = "DRON",
			ColorFondo = new Color(0.38f, 0.92f, 0.58f, 0.16f),
			ColorBorde = new Color(0.55f, 0.96f, 0.70f, 0.52f),
			Rect = new Rect2(xFuego + (wFuego - wSec) * 0.5f, yDron, wSec, hDron),
			FontSize = fsMed
		});

		// Botón prominente VISTA (3ªP ⇄ 1ªP) justo encima de DRON
		float hVista = 52.0f * _escala;
		_botones.Add(new RectBoton
		{
			Id = "VISTA",
			Texto = "3ªP ⇄ 1ªP",
			ColorFondo = new Color(0.10f, 0.68f, 0.98f, 0.34f),
			ColorBorde = new Color(0.45f, 0.96f, 1.0f, 0.94f),
			Rect = new Rect2(xFuego + (wFuego - wSec) * 0.5f, yDron - gap - hVista, wSec, hVista),
			FontSize = fsMed
		});

		// Barra superior derecha (izquierda del minimapa): GFX | LOGS | MOTO | T-72 | HUD
		float wHud = 92.0f * _escala;
		float hHud = 54.0f * _escala;
		float xHud = vp.X - (mapSide + 28.0f * _escala) - wHud;
		float yHud = 18.0f;
		_botones.Add(new RectBoton
		{
			Id = "HUD",
			Texto = "HUD",
			ColorFondo = new Color(0.64f, 0.46f, 0.94f, 0.20f),
			ColorBorde = new Color(0.80f, 0.68f, 1.0f, 0.55f),
			Rect = new Rect2(xHud, yHud, wHud, hHud),
			FontSize = fsMed
		});

		// FIGHT (La Hora del Kung Fu ON/OFF) debajo de HUD (reemplaza SALA para acceso inmediato)
		_botones.Add(new RectBoton
		{
			Id = "FIGHT",
			Texto = "FIGHT",
			ColorFondo = new Color(0.88f, 0.24f, 0.14f, 0.28f),
			ColorBorde = new Color(1.00f, 0.62f, 0.22f, 0.85f),
			Rect = new Rect2(xHud, yHud + hHud + gap * 0.6f, wHud, 46.0f * _escala),
			FontSize = fsMed
		});

		float wTanque = 104.0f * _escala;
		float xTanque = xHud - gap - wTanque;
		_botones.Add(new RectBoton
		{
			Id = "TANQUE",
			Texto = "T-80",
			ColorFondo = new Color(0.95f, 0.72f, 0.16f, 0.22f),
			ColorBorde = new Color(1.0f, 0.86f, 0.36f, 0.65f),
			Rect = new Rect2(xTanque, yHud, wTanque, hHud),
			FontSize = fsMed
		});

		// Botón CLIMA / HORARIO debajo de T-72 (a la izquierda de SALA)
		_botones.Add(new RectBoton
		{
			Id = "CLIMA",
			Texto = "REAL",
			ColorFondo = new Color(0.16f, 0.62f, 0.94f, 0.24f),
			ColorBorde = new Color(0.48f, 0.88f, 1.0f, 0.76f),
			Rect = new Rect2(xTanque, yHud + hHud + gap * 0.6f, wTanque, 46.0f * _escala),
			FontSize = Mathf.Max(13, Mathf.RoundToInt(13.5f * _escala))
		});

		float wMoto = 104.0f * _escala;
		float xMoto = xTanque - gap - wMoto;
		_botones.Add(new RectBoton
		{
			Id = "MOTO",
			Texto = "MOTO",
			ColorFondo = new Color(0.18f, 0.76f, 0.96f, 0.22f),
			ColorBorde = new Color(0.44f, 0.92f, 1.0f, 0.65f),
			Rect = new Rect2(xMoto, yHud, wMoto, hHud),
			FontSize = fsMed
		});

		// Botón ZOOM rápido (reemplaza a BINOC; 1 toque = zoom máximo / apagar, complementa pinch 2 dedos) debajo de MOTO
		_botones.Add(new RectBoton
		{
			Id = "ZOOM",
			Texto = "ZOOM",
			ColorFondo = new Color(0.08f, 0.36f, 0.54f, 0.28f),
			ColorBorde = new Color(0.36f, 0.94f, 1.0f, 0.82f),
			Rect = new Rect2(xMoto, yHud + hHud + gap * 0.6f, wMoto, 46.0f * _escala),
			FontSize = Mathf.Max(13, Mathf.RoundToInt(13.5f * _escala))
		});

		float wLogs = 92.0f * _escala;
		float xLogs = xMoto - gap - wLogs;
		_botones.Add(new RectBoton
		{
			Id = "LOGS",
			Texto = "LOGS",
			ColorFondo = new Color(0.12f, 0.72f, 0.36f, 0.24f),
			ColorBorde = new Color(0.32f, 0.96f, 0.56f, 0.72f),
			Rect = new Rect2(xLogs, yHud, wLogs, hHud),
			FontSize = fsMed
		});

		float wGfx = 90.0f * _escala;
		float xGfx = xLogs - gap - wGfx;
		_botones.Add(new RectBoton
		{
			Id = "GFX",
			Texto = "GFX",
			ColorFondo = new Color(0.95f, 0.56f, 0.16f, 0.22f),
			ColorBorde = new Color(1.0f, 0.78f, 0.38f, 0.68f),
			Rect = new Rect2(xGfx, yHud, wGfx, hHud),
			FontSize = fsMed
		});

		// Botón TURBO encima del joystick izquierdo + botones MIC (Push-to-Talk) y CHAT a su derecha
		float wTurbo = 108.0f * _escala;
		float hTurbo = 52.0f * _escala;
		float yTurbo = _centroPad.Y - _radioPad - gap * 0.8f - hTurbo;
		float xTurbo = _centroPad.X - wTurbo * 0.5f;
		_botones.Add(new RectBoton
		{
			Id = "TURBO",
			Texto = "TURBO",
			ColorFondo = new Color(0.14f, 0.72f, 0.92f, 0.16f),
			ColorBorde = new Color(0.38f, 0.90f, 1.0f, 0.55f),
			Rect = new Rect2(xTurbo, yTurbo, wTurbo, hTurbo),
			FontSize = fsMed
		});

		float wComm = 88.0f * _escala;
		float xMic = xTurbo + wTurbo + gap * 0.65f;
		_botones.Add(new RectBoton
		{
			Id = "MIC",
			Texto = "MIC",
			ColorFondo = new Color(0.10f, 0.64f, 0.34f, 0.24f),
			ColorBorde = new Color(0.32f, 0.98f, 0.58f, 0.78f),
			Rect = new Rect2(xMic, yTurbo, wComm, hTurbo),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "CHAT",
			Texto = "CHAT",
			ColorFondo = new Color(0.36f, 0.24f, 0.84f, 0.24f),
			ColorBorde = new Color(0.68f, 0.52f, 1.0f, 0.78f),
			Rect = new Rect2(xMic + wComm + gap * 0.55f, yTurbo, wComm, hTurbo),
			FontSize = fsMed
		});

		// Cuarteto táctico compacto sobre TURBO: SONAR, SAT, NVG, TRANCE
		float wTac = 74.0f * _escala;
		float hTac = 46.0f * _escala;
		float yTac = yTurbo - gap * 0.7f - hTac;
		float xTacBase = 36.0f * _escala;
		float tacStep = wTac + gap * 0.55f;
		_botones.Add(new RectBoton
		{
			Id = "SONAR",
			Texto = "SONAR",
			ColorFondo = new Color(0.10f, 0.68f, 0.96f, 0.20f),
			ColorBorde = new Color(0.38f, 0.94f, 1.0f, 0.65f),
			Rect = new Rect2(xTacBase, yTac, wTac, hTac),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "SAT",
			Texto = "SAT",
			ColorFondo = new Color(0.24f, 0.42f, 0.96f, 0.20f),
			ColorBorde = new Color(0.55f, 0.78f, 1.0f, 0.65f),
			Rect = new Rect2(xTacBase + tacStep, yTac, wTac, hTac),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "NVG",
			Texto = "NVG",
			ColorFondo = new Color(0.12f, 0.78f, 0.34f, 0.20f),
			ColorBorde = new Color(0.42f, 1.0f, 0.58f, 0.65f),
			Rect = new Rect2(xTacBase + tacStep * 2.0f, yTac, wTac, hTac),
			FontSize = fsMed
		});
		_botones.Add(new RectBoton
		{
			Id = "RADIO",
			Texto = "TRANCE",
			ColorFondo = new Color(0.56f, 0.20f, 0.88f, 0.22f),
			ColorBorde = new Color(0.28f, 0.90f, 1.0f, 0.70f),
			Rect = new Rect2(xTacBase + tacStep * 3.0f, yTac, wTac * 1.12f, hTac),
			FontSize = fsMed
		});
	}

	private bool BotonVisible(RectBoton btn)
	{
		if (_jugador == null) return true;
		if (_jugador.BinocularesActivos) return false;
		if (_jugador.ModoMisionParkour)
		{
			if (btn.Id == "PK_FLIP" || btn.Id == "PK_BACK" || btn.Id == "PK_ROLL" || btn.Id == "PK_DIVE" || btn.Id == "PK_PUSH")
				return !_jugador.EnVehiculo && !_jugador.EstaMuerto;
			if (btn.Id == "ARMAS" || btn.Id == "MOCHILA" || btn.Id == "DRON" || btn.Id == "DRON_UP" || btn.Id == "DRON_DN" ||
				btn.Id == "TANQUE" || btn.Id == "MOTO" || btn.Id == "SONAR" || btn.Id == "SAT" || btn.Id == "NVG" ||
				btn.Id == "ZOOM" || btn.Id == "KF_KATANA" || btn.Id == "DETONAR" || btn.Id == "CLIMA")
			{
				return false;
			}
		}
		else if (btn.Id == "PK_FLIP" || btn.Id == "PK_BACK" || btn.Id == "PK_ROLL" || btn.Id == "PK_DIVE" || btn.Id == "PK_PUSH")
		{
			return false;
		}
		if (_jugador.ModoMisionFranco)
		{
			if (btn.Id == "DRON" || btn.Id == "DRON_UP" || btn.Id == "DRON_DN" ||
				btn.Id == "TANQUE" || btn.Id == "MOTO" || btn.Id == "SONAR" ||
				btn.Id == "SAT" || btn.Id == "CLIMA" || btn.Id == "FIGHT" || btn.Id == "MOCHILA" ||
				btn.Id == "KF_PATADA" || btn.Id == "KF_BLOQ" || btn.Id == "KF_ROLL" ||
				btn.Id == "KF_TAUNT" || btn.Id == "KF_KATANA" || btn.Id == "KF_GRAB")
			{
				return false;
			}
		}
		if (_jugador.EnModoAr)
		{
			if (_jugador.ModoColisionAr)
			{
				// En COLISIÓN AR: el icono ARMAS se quita (reemplazado por los 3 iconos arriba-derecha: Rifle, Sierra, Lanzallamas)
				return btn.Id == "FUEGO" || btn.Id == "RECARGAR" || btn.Id == "SALTAR" || btn.Id == "RADIO";
			}
			bool enVehAr = _jugador.EnVehiculo;
			// En Visor AR mostrar controles esenciales + invocar vehículos (MOTO / T-72) + DETONAR C4 al plantar!
			if (btn.Id == "FUEGO" || btn.Id == "ZOOM" || btn.Id == "TANQUE" || btn.Id == "MOTO") return true;
			if (btn.Id == "ARMAS" || btn.Id == "RECARGAR" || btn.Id == "SALTAR") return !enVehAr;
			if (btn.Id == "FRENO" || btn.Id == "TURBO") return enVehAr;
			if (btn.Id == "DETONAR") return enVehAr || _jugador.ArmaActualEsC4 || _jugador.TieneC4Plantados;
			return false;
		}
		bool enVeh = _jugador.EnVehiculo;
		bool enPickup = _jugador.EnPickupTorreta;
		bool enSuper = _jugador.EnVehiculoUrbano && _jugador.VehiculoActual.EsSuperdeportivo;
		bool enCarreras = SistemaMisiones.EnModoCarreras;
		if (btn.Id == "ZOOM") return !enCarreras;
		if (btn.Id == "ARMAS") return !enVeh && !enCarreras && !_jugador.ArmasBloqueadasPorMision;
		if (btn.Id == "MOCHILA") return !enVeh && !enCarreras && !_jugador.EscondidoEnTanqueAgua;
		if (btn.Id == "FRENO") return enVeh && !enPickup;
		if (btn.Id == "TURBO") return !enPickup;
		if (btn.Id == "DRON") return !enPickup;
		if (btn.Id == "SALTAR") return !enVeh && !enCarreras && !_jugador.EnModoDron;
		if (btn.Id == "DRON_UP" || btn.Id == "DRON_DN") return !enVeh && _jugador.EnModoDron;
		if (btn.Id == "USAR") return !enPickup && (enCarreras || _jugador.NecesitaUsar);
		if (btn.Id == "DETONAR") return enSuper || (_jugador.EnTanque || _jugador.EnMoto) || (!enVeh && !enCarreras && !_jugador.EnModoDron && !_jugador.EnModoKungFu && !_jugador.ArmasBloqueadasPorMision && (_jugador.CargandoObjeto || _jugador.ArmaActualEsC4 || _jugador.TieneC4Plantados));
		if (btn.Id == "FUEGO") return !enCarreras && (enPickup || enVeh || !_jugador.ArmasBloqueadasPorMision);
		if (btn.Id == "KF_GRAB")
			return _jugador.EnModoKungFu && !_jugador.EnModoKatanaFight;
		if (btn.Id == "KF_KATANA")
			return !enVeh && !enCarreras && !_jugador.EnModoDron && !_jugador.EnAsiento && !_jugador.ArmasBloqueadasPorMision && !_jugador.ModoMisionParkour && (_jugador.EnModoKungFu || _jugador.EnModoCasual);
		if (btn.Id == "KF_PATADA" || btn.Id == "KF_BLOQ" || btn.Id == "KF_ROLL" || btn.Id == "KF_TAUNT")
			return _jugador.EnModoKungFu;
		if (btn.Id == "SUBIR_M" || btn.Id == "BAJAR_M")
			return false;
		if (btn.Id == "VISTA") return !enVeh && !_jugador.EnModoDron;
		if (btn.Id == "FIGHT") return !enVeh && !enCarreras && !_jugador.EnModoDron && !_jugador.EnAsiento && !_jugador.ArmasBloqueadasPorMision;
		if (btn.Id == "TANQUE") return !enCarreras && !SistemaMisiones.EnModoMision && (!_jugador.EsPartidaVps || _jugador.EnTanque || _jugador.CercaDeTanque);
		if (btn.Id == "MOTO") return !enCarreras && !_jugador.EnMiniTanque && !enPickup && (!SistemaMisiones.EnModoMision || _jugador.EnMoto || _jugador.CercaDeMoto);
		return true;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationApplicationFocusOut ||
			what == NotificationWMWindowFocusOut ||
			what == NotificationApplicationPaused ||
			what == NotificationPaused)
		{
			ResetearEstadoTactil();
		}
	}

	private void ResetearEstadoTactil()
	{
		_dedoMovimiento = -1;
		_dedosCamara.Clear();
		_toquesPantalla.Clear();
		_dedosUiBloqueados.Clear();
		_prevPinchDist = -1.0f;
		_autoFireActivo = false;
		_dedoDisparoPantalla = -1;
		_ultimoTapMs = 0;
		_padCenterDedo = -1;
		_padCenterMoved = false;
		_padCenterLastTapMs = 0;
		_btnSecundarioPresionado = false;
		_btnKfBloqPresionado = false;
		_jugador?.EstablecerBloqueoKungFuMovil(false);
		_jugador?.EstablecerEmpujeParkourMovil(false);
		_btnTurboPresionado = false;
		_btnFrenoPresionado = false;
		_btnDriftPresionado = false;
		_btnMicPresionado = false;
		_btnDronSubirPresionado = false;
		_btnDronBajarPresionado = false;
		_turboToggle = false;
		_disparoCanonPendiente = false;
		_disparoMgPendiente = false;
		_armasDedo = -1;
		_armasDeslizo = false;
		_armasHoldLinternaHecho = false;
		_armasHoldSeg = 0.0f;
		_vistaDedo = -1;
		_vistaBtnId = "";
		_vistaHoldSeg = 0.0f;
		_vistaHoldInspectorHecho = false;
		_turboHoldDedo = -1;
		_turboHoldSeg = 0.0f;
		_turboHoldCasualHecho = false;
		Movimiento = Vector2.Zero;
		_posStick = _centroPad;
		foreach (var b in _botones) b.Dedo = -1;
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (!Activo || _jugador == null) return;
		if (_jugador.EnInspectorSandbox || _jugador.ChatAbierto || _jugador.ControlTvAbierto || _jugador.DialogoMemeAbierto)
		{
			if (_vistaDedo != -1 || _turboHoldDedo != -1 || _dedoMovimiento != -1 || _dedosCamara.Count > 0 || _armasDedo != -1 || _btnMicPresionado)
			{
				ResetearEstadoTactil();
			}
			return;
		}
		float dt = (float)delta;
		bool necesitaRedraw = false;

		if (_feedbackLogsTimer > 0.0f)
		{
			_feedbackLogsTimer = Mathf.Max(0.0f, _feedbackLogsTimer - dt);
			if (_feedbackLogsTimer <= 0.0f) necesitaRedraw = true;
		}
		if (_armasSwipeFlashTimer > 0.0f)
		{
			_armasSwipeFlashTimer = Mathf.Max(0.0f, _armasSwipeFlashTimer - dt);
			if (_armasSwipeFlashTimer <= 0.0f) necesitaRedraw = true;
		}
		int noLeidosAhora = ChatSocialManager.Instancia?.TotalNoLeidos ?? 0;
		if (noLeidosAhora != _ultimoNoLeidosChat)
		{
			_ultimoNoLeidosChat = noLeidosAhora;
			necesitaRedraw = true;
		}

		// Mantener ARMAS 2.0s sin deslizar -> alterna linterna (igual que hud_vr.gd)
		if (_armasDedo != -1 && !_armasDeslizo && !_armasHoldLinternaHecho)
		{
			_armasHoldSeg += dt;
			if (_armasHoldSeg >= SwitchHoldFlashlightSec)
			{
				_armasHoldLinternaHecho = true;
				_jugador.AlternarLinternaMovil();
				necesitaRedraw = true;
			}
		}

		// Mantener botón de marcha/postura (TURBO) a pie durante 2.0s sin soltar -> entra en Modo Casual (sin arma)
		if (_turboHoldDedo != -1 && !_turboHoldCasualHecho)
		{
			if (_jugador.EnVehiculo || _jugador.EnModoDron)
			{
				_turboHoldDedo = -1;
				_turboHoldSeg = 0.0f;
				_turboHoldCasualHecho = false;
			}
			else
			{
				_turboHoldSeg += dt;
				if (_turboHoldSeg >= 0.20f) necesitaRedraw = true;
				if (_turboHoldSeg >= TurboHoldCasualSec)
				{
					_turboHoldCasualHecho = true;
					_autoFireActivo = false;
					_jugador.EntrarModoCasualMovil();
					necesitaRedraw = true;
				}
			}
		}

		// Mantener botón 1ªP ⇄ 3ªP (VISTA) por 3.0s -> abre herramienta secreta de chequeo 360 limpio
		if (_vistaDedo != -1 && !_vistaHoldInspectorHecho)
		{
			_vistaHoldSeg += dt;
			if (_vistaHoldSeg >= VistaHoldInspectorSec)
			{
				_vistaHoldInspectorHecho = true;
				_vistaDedo = -1;
				_vistaBtnId = "";
				_vistaHoldSeg = 0.0f;
				ResetearEstadoTactil();
				_jugador.AlternarInspectorSandbox(porTactil: true);
				return;
			}
		}

		// Doble toque dejando el dedo pegado en el 2º toque (>= 165 ms) -> disparo continuo hasta soltar
		// (1 solo toque quieto o corto NUNCA dispara por accidente; en el 2º toque incluso puedes rotar cámara mientras disparas)
		if (_dedoDisparoPantalla == -1 && _dedosCamara.Count == 1 && !_jugador.EstaMuerto && !_jugador.EnModoGeneral && !_jugador.BinocularesActivos)
		{
			long nowMs = (long)Time.GetTicksMsec();
			foreach (var kv in _toquesPantalla)
			{
				var info = kv.Value;
				if (info.EsSegundoToque && !info.HoldFiring && (nowMs - info.StartMs) >= HoldStartMs)
				{
					info.HoldFiring = true;
					_dedoDisparoPantalla = kv.Key;
					necesitaRedraw = true;
					break;
				}
			}
		}

		if (necesitaRedraw) QueueRedraw();
	}

	private void DispararPantallaInmediato()
	{
		if (_jugador == null || _jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.BinocularesActivos) return;
		if (_jugador.EnVehiculo)
		{
			_disparoCanonPendiente = true;
			return;
		}
		if (_jugador.EnModoKungFu)
		{
			_jugador.EjecutarPunoKungFu();
			return;
		}
		_jugador.DispararUnTiroMovil();
	}

	public override void _Input(InputEvent @event)
	{
		if (!Activo || _jugador == null) return;

		if (_jugador.EstaMuerto || _jugador.EnPausaGlobal || _jugador.EnModoGeneral || _jugador.EnInspectorSandbox || _jugador.ChatAbierto || _jugador.ControlTvAbierto || _jugador.DialogoMemeAbierto || _jugador.PanelParkourAbierto)
		{
			if (_dedoMovimiento != -1 || _dedosCamara.Count > 0 || _toquesPantalla.Count > 0 ||
				_autoFireActivo || _dedoDisparoPantalla != -1 || _btnSecundarioPresionado ||
				_btnTurboPresionado || _btnFrenoPresionado || _btnDriftPresionado || _btnMicPresionado || _turboToggle || _armasDedo != -1 || _vistaDedo != -1 || _turboHoldDedo != -1)
			{
				ResetearEstadoTactil();
			}
			return;
		}

		Vector2 vp = GetViewportRect().Size;
		if (_botones.Count == 0 || vp.DistanceSquaredTo(_ultimoViewport) > 4.0f)
		{
			RecalcularBotones();
		}

		if (@event is InputEventScreenTouch touch)
		{
			long nowMs = (long)Time.GetTicksMsec();
			if (touch.Pressed)
			{
				ManejarTouchDown(touch, vp, nowMs);
			}
			else
			{
				ManejarTouchUp(touch, nowMs);
			}
			QueueRedraw();
		}
		else if (@event is InputEventScreenDrag drag)
		{
			ManejarTouchDrag(drag, vp);
		}
	}

	private void ManejarTouchDown(InputEventScreenTouch touch, Vector2 vp, long nowMs)
	{
		// 00. Botón START permanente, Menú de Pausa y botones del Visor AR -> dejar pasar directo al botón UI sin mover cámara ni disparar
		if (_jugador.PuntoEnMenuStartPausa(touch.Position) || _jugador.PuntoEnHudAr(touch.Position))
		{
			_ultimoTapMs = 0;
			_dedosUiBloqueados.Add(touch.Index);
			return;
		}

		// 0A. En modo Binoculares: botones superiores pasan directo al UI; doble toque en el centro de la palanca desactiva; el resto es cámara + pinch zoom
		if (_jugador.BinocularesActivos)
		{
			if (_jugador.PuntoEnBarraBinoculares(touch.Position))
			{
				_dedosUiBloqueados.Add(touch.Index);
				return;
			}
			if (_padCenterDedo == -1 && touch.Position.DistanceTo(_centroPad) <= _radioStick * 1.35f)
			{
				_padCenterDedo = touch.Index;
				_padCenterStartMs = nowMs;
				_padCenterStartPos = touch.Position;
				_padCenterMoved = false;
				return;
			}
			_dedosCamara[touch.Index] = touch.Position;
			if (_dedosCamara.Count == 2)
			{
				using var enB = _dedosCamara.Values.GetEnumerator();
				enB.MoveNext(); Vector2 p0 = enB.Current;
				enB.MoveNext(); Vector2 p1 = enB.Current;
				_prevPinchDist = p0.DistanceTo(p1);
			}
			return;
		}

		// 0. Si el selector en vivo de caja de velocidades de la moto está abierto y tocan dentro -> dejar pasar al UI
		if (_jugador.SelectorTransmisionAbierto && _jugador.PuntoEnSelectorTransmision(touch.Position))
		{
			_dedosUiBloqueados.Add(touch.Index);
			return;
		}

		// 1. Si el Menú Holográfico de Armas o la Mochila están abiertos y se toca dentro del panel -> interacción exclusiva
		if (_jugador.MenuMochilaAbierto && _jugador.PuntoEnMenuMochila(touch.Position))
		{
			_dedosUiBloqueados.Add(touch.Index);
			_jugador.ProcesarToqueMenuMochila(touch.Position);
			return;
		}
		if (_jugador.MenuArmasAbierto && _jugador.PuntoEnMenuArmas(touch.Position))
		{
			_dedosUiBloqueados.Add(touch.Index);
			_jugador.ProcesarToqueMenuArmas(touch.Position);
			return;
		}

		// 2. Minimapa (esquina superior derecha) -> alternar mapa grande (funciona a pie y dentro de cualquier vehículo)
		if (_jugador.PuntoEnMinimapa(touch.Position))
		{
			_ultimoTapMs = 0;
			_dedosUiBloqueados.Add(touch.Index);
			_jugador.AlternarMapaMovil(touch.Position);
			GetViewport()?.SetInputAsHandled();
			return;
		}

		// 3. Botones táctiles visibles
		foreach (var btn in _botones)
		{
			if (!BotonVisible(btn)) continue;
			Rect2 hitRect = btn.Rect.Grow(8.0f * _escala);
			if (hitRect.HasPoint(touch.Position))
			{
				_ultimoTapMs = 0;
				_dedosUiBloqueados.Add(touch.Index);
				btn.Dedo = touch.Index;
				if (btn.Id == "ARMAS")
				{
					IniciarToqueArmas(touch.Index, touch.Position);
				}
				else if (btn.Id == "VISTA" || (btn.Id == "DRON" && _jugador.EnMoto))
				{
					_vistaDedo = touch.Index;
					_vistaBtnId = btn.Id;
					_vistaHoldSeg = 0.0f;
					_vistaHoldInspectorHecho = false;
				}
				else if (btn.Id == "TURBO" && !_jugador.EnVehiculo && !_jugador.EnModoDron)
				{
					_turboHoldDedo = touch.Index;
					_turboHoldSeg = 0.0f;
					_turboHoldCasualHecho = false;
				}
				else
				{
					ManejarAccionBoton(btn.Id, true);
				}
				return;
			}
		}

		// 4. Joystick virtual en zona inferior izquierda (desactivado en Pickup automática: toda la pantalla apunta la M2 .50)
		if (!_jugador.EnPickupTorreta && touch.Position.X < vp.X * 0.40f && touch.Position.Y > vp.Y * 0.42f && _dedoMovimiento == -1)
		{
			_dedoMovimiento = touch.Index;
			if (!_jugador.EnVehiculo && !_jugador.EnModoDron && !_jugador.EnAsiento &&
				touch.Position.DistanceTo(_centroPad) <= _radioStick * 1.25f)
			{
				_padCenterDedo = touch.Index;
				_padCenterStartMs = nowMs;
				_padCenterStartPos = touch.Position;
				_padCenterMoved = false;
			}
			ActualizarPad(touch.Position);
			return;
		}

		// 5. Pantalla libre (TouchLookZone):
		//    - Cámara + Pinch Zoom (1 solo toque nunca dispara)
		//    - Doble toque rápido = 1 tiro inmediato; doble toque dejando el dedo pegado = disparo continuo hasta soltar
		_dedosCamara[touch.Index] = touch.Position;
		if (_dedosCamara.Count == 2)
		{
			using var en = _dedosCamara.Values.GetEnumerator();
			en.MoveNext(); Vector2 p0 = en.Current;
			en.MoveNext(); Vector2 p1 = en.Current;
			_prevPinchDist = p0.DistanceTo(p1);
			// Zoom de 2 dedos nunca dispara
			foreach (var infoEx in _toquesPantalla.Values)
			{
				infoEx.MovedFar = true;
				infoEx.EsSegundoToque = false;
				infoEx.HoldFiring = false;
			}
			_dedoDisparoPantalla = -1;
			_ultimoTapMs = 0;
		}

		bool esDobleToque = _dedosCamara.Count == 1 &&
							_ultimoTapMs > 0 &&
							(nowMs - _ultimoTapMs) <= DoubleTapMaxIntervalMs &&
							touch.Position.DistanceTo(_ultimoTapPos) <= DoubleTapMaxDistBasePx * _escala;

		var info = new InfoToquePantalla
		{
			StartMs = nowMs,
			StartPos = touch.Position,
			LastPos = touch.Position,
			MovedFar = _dedosCamara.Count >= 2,
			EsSegundoToque = esDobleToque,
			HoldFiring = false
		};
		_toquesPantalla[touch.Index] = info;

		if (esDobleToque)
		{
			_ultimoTapMs = 0;
			DispararPantallaInmediato();
		}
	}

	private void ManejarTouchDrag(InputEventScreenDrag drag, Vector2 vp)
	{
		if (drag.Index == _padCenterDedo)
		{
			if (!_padCenterMoved && drag.Position.DistanceTo(_padCenterStartPos) > 22.0f * _escala)
			{
				_padCenterMoved = true;
				_padCenterLastTapMs = 0;
				if (_jugador.BinocularesActivos)
				{
					_dedosCamara[drag.Index] = drag.Position;
				}
			}
			if (_jugador.BinocularesActivos)
			{
				if (_padCenterMoved && _dedosCamara.ContainsKey(drag.Index))
				{
					_dedosCamara[drag.Index] = drag.Position;
					if (drag.Relative.Length() < 300.0f * _escala) _jugador.RotarCamaraTactil(drag.Relative);
				}
				return;
			}
		}
		if (drag.Index == _dedoMovimiento)
		{
			ActualizarPad(drag.Position);
			QueueRedraw();
			return;
		}
		if (drag.Index == _armasDedo)
		{
			ProcesarDeslizamientoArmas(drag.Position);
			return;
		}
		if (_dedosUiBloqueados.Contains(drag.Index))
		{
			return;
		}

		if (_dedosCamara.ContainsKey(drag.Index))
		{
			_dedosCamara[drag.Index] = drag.Position;
			if (_dedosCamara.Count >= 2)
			{
				using var en = _dedosCamara.Values.GetEnumerator();
				en.MoveNext(); Vector2 p0 = en.Current;
				en.MoveNext(); Vector2 p1 = en.Current;
				float dist = p0.DistanceTo(p1);
				if (_prevPinchDist > 0.0f)
				{
					_jugador.AjustarZoomTactil(dist - _prevPinchDist, vp.Y);
				}
				_prevPinchDist = dist;
			}
			else if (drag.Relative.Length() < 300.0f * _escala)
			{
				_jugador.RotarCamaraTactil(drag.Relative);
			}
		}

		if (_toquesPantalla.TryGetValue(drag.Index, out var info))
		{
			info.LastPos = drag.Position;
			if (!info.HoldFiring && !info.EsSegundoToque && drag.Position.DistanceTo(info.StartPos) > TapMaxDragBasePx * _escala)
			{
				info.MovedFar = true;
				_ultimoTapMs = 0;
			}
		}
	}

	private void ManejarTouchUp(InputEventScreenTouch touch, long nowMs)
	{
		if (touch.Index == _padCenterDedo)
		{
			bool fueTapCorto = !_padCenterMoved && (nowMs - _padCenterStartMs) <= TapMaxDurationMs;
			_padCenterDedo = -1;
			_padCenterMoved = false;
			if (fueTapCorto)
			{
				if (_padCenterLastTapMs > 0 && (nowMs - _padCenterLastTapMs) <= PadDoubleTapMaxMs)
				{
					_padCenterLastTapMs = 0;
					if (!_jugador.ModoColisionAr) _jugador.AlternarBinocularesMovil();
				}
				else
				{
					_padCenterLastTapMs = nowMs;
				}
			}
			else
			{
				_padCenterLastTapMs = 0;
			}
		}
		if (touch.Index == _dedoMovimiento)
		{
			_dedoMovimiento = -1;
			Movimiento = Vector2.Zero;
			_posStick = _centroPad;
		}
		if (touch.Index == _armasDedo)
		{
			FinalizarToqueArmas();
		}
		if (touch.Index == _vistaDedo)
		{
			bool yaDisparoInspector = _vistaHoldInspectorHecho;
			string idVista = _vistaBtnId;
			_vistaDedo = -1;
			_vistaBtnId = "";
			_vistaHoldSeg = 0.0f;
			_vistaHoldInspectorHecho = false;
			if (!yaDisparoInspector && _jugador != null)
			{
				if (idVista == "VISTA")
				{
					_jugador.AlternarPerspectivaMovil();
				}
				else if (idVista == "DRON" && _jugador.EnMoto)
				{
					_jugador.AlternarCamaraMotoMovil();
				}
			}
		}

		if (touch.Index == _turboHoldDedo)
		{
			bool yaEntroCasual = _turboHoldCasualHecho;
			_turboHoldDedo = -1;
			_turboHoldSeg = 0.0f;
			_turboHoldCasualHecho = false;
			if (!yaEntroCasual && _jugador != null && !_jugador.EnVehiculo && !_jugador.EnModoDron)
			{
				// Toque corto: cicla siempre Caminar(0) -> Trote(1) -> Correr(2) -> Prone(3) -> Caminar(0) conservando el arma equipada!
				ModoMarchaMovil = (ModoMarchaMovil + 1) % 4;
				_jugador.NotificarCambioMarchaMovil(ModoMarchaMovil);
			}
			QueueRedraw();
		}

		_dedosUiBloqueados.Remove(touch.Index);

		foreach (var btn in _botones)
		{
			if (btn.Dedo == touch.Index)
			{
				btn.Dedo = -1;
				if (btn.Id != "ARMAS" && btn.Id != "VISTA" && !(btn.Id == "DRON" && _jugador.EnMoto) && !(btn.Id == "TURBO" && !_jugador.EnVehiculo && !_jugador.EnModoDron))
				{
					ManejarAccionBoton(btn.Id, false);
				}
			}
		}

		if (_dedosCamara.Remove(touch.Index) && _dedosCamara.Count < 2)
		{
			_prevPinchDist = -1.0f;
		}

		if (touch.Index == _dedoDisparoPantalla)
		{
			_dedoDisparoPantalla = -1;
			_ultimoTapMs = 0;
		}

		if (_toquesPantalla.TryGetValue(touch.Index, out var info))
		{
			if (!info.EsSegundoToque && !info.HoldFiring && !info.MovedFar)
			{
				long dur = nowMs - info.StartMs;
				float dist = touch.Position.DistanceTo(info.StartPos);
				if (dur <= TapMaxDurationMs && dist <= TapMaxDragBasePx * _escala)
				{
					// 1er toque rápido: NO dispara; solo arma la ventana de doble toque
					_ultimoTapMs = nowMs;
					_ultimoTapPos = touch.Position;
				}
				else
				{
					_ultimoTapMs = 0;
				}
			}
			else
			{
				_ultimoTapMs = 0;
			}
			_toquesPantalla.Remove(touch.Index);
		}
	}

	private void IniciarToqueArmas(int touchIdx, Vector2 pos)
	{
		_armasDedo = touchIdx;
		_armasPosInicio = pos;
		_armasDeslizo = false;
		_armasHoldLinternaHecho = false;
		_armasHoldSeg = 0.0f;
	}

	private void ProcesarDeslizamientoArmas(Vector2 posActual)
	{
		if (_jugador == null || _jugador.EnVehiculo || _armasDeslizo || _armasHoldLinternaHecho) return;
		float umbralPx = SwitchSwipeThresholdBasePx * _escala;
		float dx = posActual.X - _armasPosInicio.X;
		if (Mathf.Abs(dx) >= umbralPx)
		{
			_armasDeslizo = true;
			if (dx < 0.0f) _jugador.SiguienteArmaMovil();
			else _jugador.AnteriorArmaMovil();
			_armasSwipeFlashTimer = 0.25f;
			QueueRedraw();
		}
	}

	private void FinalizarToqueArmas()
	{
		if (!_armasDeslizo && !_armasHoldLinternaHecho && _jugador != null && !_jugador.EnVehiculo)
		{
			_jugador.AlternarMenuArmasMovil();
		}
		_armasDedo = -1;
		_armasDeslizo = false;
		_armasHoldLinternaHecho = false;
		_armasHoldSeg = 0.0f;
	}

	private void ActualizarPad(Vector2 posDedo)
	{
		Vector2 delta = posDedo - _centroPad;
		if (delta.Length() > _radioPad)
		{
			delta = delta.Normalized() * _radioPad;
		}
		_posStick = _centroPad + delta;
		Movimiento = new Vector2(delta.X / _radioPad, delta.Y / _radioPad);
	}

	private void ManejarAccionBoton(string id, bool presionado)
	{
		bool enTanque = _jugador.EnTanque;
		bool enMiniTanque = _jugador.EnMiniTanque;
		bool enPickup = _jugador.EnPickupTorreta;
		bool enMoto = _jugador.EnMoto;
		bool enVehUrb = _jugador.EnVehiculoUrbano;
		bool enVeh = enTanque || enMiniTanque || enPickup || enMoto || enVehUrb;

		if (id == "FRENO")
		{
			_btnFrenoPresionado = presionado && enVeh;
			return;
		}
		if (id == "MIC")
		{
			_btnMicPresionado = presionado;
			QueueRedraw();
			return;
		}
		if (id == "DRON_UP")
		{
			_btnDronSubirPresionado = presionado && !enVeh && _jugador.EnModoDron;
			QueueRedraw();
			return;
		}
		if (id == "DRON_DN")
		{
			_btnDronBajarPresionado = presionado && !enVeh && _jugador.EnModoDron;
			QueueRedraw();
			return;
		}
		if (enVeh && id == "DETONAR")
		{
			if (enVehUrb && _jugador.VehiculoActual.EsSuperdeportivo)
			{
				_btnDriftPresionado = presionado;
				QueueRedraw();
				return;
			}
			_btnSecundarioPresionado = presionado;
			if (presionado) _disparoMgPendiente = true;
			return;
		}
		if (id == "KF_BLOQ")
		{
			_btnKfBloqPresionado = presionado && _jugador.EnModoKungFu;
			_jugador.EstablecerBloqueoKungFuMovil(_btnKfBloqPresionado);
			QueueRedraw();
			return;
		}
		if (id == "PK_PUSH")
		{
			_jugador.EstablecerEmpujeParkourMovil(presionado && _jugador.ModoMisionParkour);
			QueueRedraw();
			return;
		}
		if (!presionado) return;

		if (id == "PK_FLIP") { _jugador.EjecutarParkourMovil(1); QueueRedraw(); return; }
		if (id == "PK_BACK") { _jugador.EjecutarParkourMovil(3); QueueRedraw(); return; }
		if (id == "PK_ROLL") { _jugador.EjecutarParkourMovil(4); QueueRedraw(); return; }
		if (id == "PK_DIVE") { _jugador.EjecutarParkourMovil(5); QueueRedraw(); return; }

		if (id == "KF_GRAB") { _jugador.EjecutarAgarreKungFu(); QueueRedraw(); return; }
		if (id == "KF_PATADA") { _jugador.EjecutarPatadaKungFu(); QueueRedraw(); return; }
		if (id == "KF_ROLL") { _jugador.EjecutarEsquiveKungFu(); QueueRedraw(); return; }
		if (id == "KF_TAUNT") { _jugador.EjecutarTauntKungFu(); QueueRedraw(); return; }
		if (id == "KF_KATANA") { _jugador.AlternarKatanaFight(); QueueRedraw(); return; }

		if (id == "FUEGO")
		{
			if (!enVeh && _jugador != null && _jugador.EnModoKungFu)
			{
				_jugador.EjecutarPunoKungFu();
				QueueRedraw();
				return;
			}
			if (!enVeh && _jugador != null && _jugador.CargandoObjeto)
			{
				_jugador.LanzarObjetoCargado();
				QueueRedraw();
				return;
			}
			_autoFireActivo = !_autoFireActivo;
			if (_autoFireActivo)
			{
				DispararPantallaInmediato();
			}
			QueueRedraw();
			return;
		}
		if (id == "MOCHILA")
		{
			_jugador.AlternarMochilaMovil();
			QueueRedraw();
			return;
		}

		if (id == "TURBO")
		{
			if (enVeh || (_jugador != null && _jugador.EnModoDron))
			{
				_turboToggle = !_turboToggle;
			}
			else
			{
				// Fallback seguro (normalmente manejado por toque corto / mantener 2s)
				ModoMarchaMovil = (ModoMarchaMovil + 1) % 4;
				_jugador?.NotificarCambioMarchaMovil(ModoMarchaMovil);
			}
			QueueRedraw();
			return;
		}
		if (id == "CHAT")
		{
			_jugador.AlternarChatMovil();
			QueueRedraw();
			return;
		}
		if (id == "USAR")
		{
			_jugador.InteractuarMovil();
			return;
		}
		if (id == "LOGS")
		{
			_jugador.CopiarLogsMovil();
			_feedbackLogsTimer = 2.5f;
			QueueRedraw();
			return;
		}
		if (id == "GFX")
		{
			_jugador.AlternarCalidadGraficaMovil();
			QueueRedraw();
			return;
		}
		if (id == "VISTA")
		{
			_jugador.AlternarPerspectivaMovil();
			QueueRedraw();
			return;
		}
		if (id == "FIGHT")
		{
			_jugador.AlternarModoFight();
			QueueRedraw();
			return;
		}
		if (id == "ZOOM")
		{
			_jugador.AvanzarZoomProgresivoMovil();
			QueueRedraw();
			return;
		}
		if (id == "CLIMA")
		{
			_jugador.AlternarClimaMovil();
			QueueRedraw();
			return;
		}
		if (id == "SONAR")
		{
			_jugador.ActivarSonarMovil();
			QueueRedraw();
			return;
		}
		if (id == "SAT")
		{
			_jugador.AlternarModoGeneralMovil();
			QueueRedraw();
			return;
		}
		if (id == "NVG")
		{
			_jugador.AlternarVisionNocturnaMovil();
			QueueRedraw();
			return;
		}
		if (id == "RADIO")
		{
			_jugador.CiclarRadioTranceMovil();
			QueueRedraw();
			return;
		}

		if (id == "SUBIR_M")
		{
			_jugador.SubirMarchaMotoMovil();
			return;
		}
		if (id == "BAJAR_M")
		{
			_jugador.BajarMarchaMotoMovil();
			return;
		}
		if (enVeh)
		{
			switch (id)
			{
				case "DRON":
					if (enTanque) _jugador.AlternarCamaraTanqueMovil();
					else if (enMiniTanque) _jugador.AlternarCamaraMiniTanqueMovil();
					else if (enMoto) _jugador.AlternarCamaraMotoMovil();
					else if (enVehUrb) _jugador.AlternarCamaraVehiculoUrbanoMovil();
					break;
				case "USAR":
					if (SistemaMisiones.EnModoCarreras) _jugador.RecolocarAutoCarreraMovil();
					break;
				case "MOTO":
					if (enTanque) _jugador.AlternarBarreminasTanqueMovil();
					else _jugador.AlternarVehiculoMovil();
					break;
				case "TANQUE": _jugador.AlternarVehiculoMovil(); break;
				case "HUD": _jugador.AlternarHudMovil(); break;
			}
			return;
		}

		switch (id)
		{
			case "SALTAR": _jugador.SaltarMovil(); break;
			case "DETONAR":
				if (_jugador.CargandoObjeto)
				{
					if (_jugador.CargandoBotiquin) _jugador.UsarBotiquinEnMano();
					else if (_jugador.CargandoBebidaOComida) _jugador.UsarBebidaEnMano();
					else _jugador.SoltarObjetoSuave();
				}
				else _jugador.DetonarC4Movil();
				break;
			case "DRON":
				_btnDronSubirPresionado = false;
				_btnDronBajarPresionado = false;
				_jugador.AlternarDronMovil();
				break;
			case "HUD": _jugador.AlternarHudMovil(); break;
			case "TANQUE": _jugador.SubirOTeleportarTanqueMovil(); break;
			case "MOTO": _jugador.SubirOTeleportarMotoMovil(); break;
		}
	}

	public override void _Draw()
	{
		if (!Activo || (_jugador != null && (_jugador.EstaMuerto || _jugador.EnModoGeneral || _jugador.EnInspectorSandbox || _jugador.ChatAbierto || _jugador.ControlTvAbierto || _jugador.DialogoMemeAbierto || _jugador.PanelParkourAbierto))) return;
		if (_botones.Count == 0 || GetViewportRect().Size.DistanceSquaredTo(_ultimoViewport) > 4.0f)
		{
			RecalcularBotones();
		}

		Font font = ThemeDB.FallbackFont;
		if (_jugador != null && _jugador.BinocularesActivos)
		{
			// Indicador sutil en el centro de la palanca para salir con doble toque sin tapar la vista binocular
			DrawCircle(_centroPad, _radioStick * 0.92f, new Color(0.04f, 0.14f, 0.22f, 0.42f));
			DrawArc(_centroPad, _radioStick * 0.92f, 0, Mathf.Tau, 32, new Color(0.38f, 0.94f, 1.0f, 0.72f), 2.0f);
			if (font != null)
			{
				int fsBin = Mathf.Max(11, Mathf.RoundToInt(11.5f * _escala));
				string tBin = "BINOC ×2";
				Vector2 szBin = font.GetStringSize(tBin, HorizontalAlignment.Left, -1, fsBin);
				DrawString(font, _centroPad + new Vector2(-szBin.X * 0.5f, szBin.Y * 0.32f), tBin, HorizontalAlignment.Left, -1, fsBin, new Color(0.75f, 0.98f, 1.0f, 0.92f));
			}
			return;
		}

		if (_jugador == null || !_jugador.EnPickupTorreta)
		{
			// Joystick grande y muy transparente + icono BINOC ×2 en el centro de la palanca
			DrawCircle(_centroPad, _radioPad, new Color(0.55f, 0.45f, 0.85f, 0.10f));
			DrawArc(_centroPad, _radioPad, 0, Mathf.Tau, 48, new Color(1.0f, 1.0f, 1.0f, 0.30f), 2.2f);
			DrawArc(_centroPad, _radioPad * 0.55f, 0, Mathf.Tau, 36, new Color(1.0f, 1.0f, 1.0f, 0.14f), 1.2f);
			float alphaStick = _dedoMovimiento >= 0 ? 0.42f : 0.24f;
			DrawCircle(_posStick, _radioStick, new Color(0.90f, 0.94f, 1.0f, alphaStick));
			DrawArc(_posStick, _radioStick, 0, Mathf.Tau, 32, new Color(1.0f, 1.0f, 1.0f, 0.45f), 1.8f);
			if (_posStick.DistanceSquaredTo(_centroPad) < 100.0f)
			{
				float rL = 7.0f * _escala;
				Color cBin = new Color(0.45f, 0.94f, 1.0f, 0.75f);
				DrawArc(_centroPad + new Vector2(-rL * 0.82f, -4.0f * _escala), rL * 0.72f, 0, Mathf.Tau, 20, cBin, 1.6f);
				DrawArc(_centroPad + new Vector2(rL * 0.82f, -4.0f * _escala), rL * 0.72f, 0, Mathf.Tau, 20, cBin, 1.6f);
				if (font != null)
				{
					int fsBin = Mathf.Max(10, Mathf.RoundToInt(10.0f * _escala));
					string tBin = "BINOC ×2";
					Vector2 szBin = font.GetStringSize(tBin, HorizontalAlignment.Left, -1, fsBin);
					DrawString(font, _centroPad + new Vector2(-szBin.X * 0.5f, 12.0f * _escala), tBin, HorizontalAlignment.Left, -1, fsBin, new Color(0.85f, 0.98f, 1.0f, 0.82f));
				}
			}
		}

		bool enTanque = _jugador != null && _jugador.EnTanque;
		bool enMiniTanque = _jugador != null && _jugador.EnMiniTanque;
		bool enMoto = _jugador != null && _jugador.EnMoto;
		bool enVehUrb = _jugador != null && _jugador.EnVehiculoUrbano;
		bool enDron = _jugador != null && _jugador.EnModoDron;
		bool enVeh = enTanque || enMiniTanque || enMoto || enVehUrb;
		bool cercaMiniTanque = _jugador != null && _jugador.CercaDeMiniTanque;
		bool cercaTanque = _jugador != null && _jugador.CercaDeTanque;
		bool cercaMoto = _jugador != null && _jugador.CercaDeMoto;
		bool menuArmasAbierto = _jugador != null && _jugador.MenuArmasAbierto;
		string etqUsar = _jugador?.EtiquetaInteraccionCercana ?? "";
		bool tieneInteraccion = !enVeh && !string.IsNullOrEmpty(etqUsar);

		bool enSuperVeh = enVehUrb && _jugador != null && _jugador.VehiculoActual.EsSuperdeportivo;
		bool enCarrerasHud = SistemaMisiones.EnModoCarreras;
		foreach (var btn in _botones)
		{
			if (!BotonVisible(btn)) continue;

			if (btn.Id == "FUEGO")
			{
				DibujarBotonFuego(font, btn, enTanque, enMoto, enMiniTanque);
				continue;
			}
			if (btn.Id == "ARMAS")
			{
				DibujarBotonArmas(font, btn, menuArmasAbierto);
				continue;
			}

			string textoVis = btn.Id switch
			{
				"DETONAR" => enSuperVeh ? (_btnDriftPresionado ? "DRIFT ON" : "DRIFT") : (enTanque ? "MG 12.7" : (enMoto ? "FRAG" : ((_jugador != null && _jugador.CargandoObjeto) ? (_jugador.CargandoBotiquin ? "CURAR +" : (_jugador.CargandoBebidaOComida ? "BEBER ⚡" : "SOLTAR")) : ((_jugador != null && _jugador.TieneC4Plantados) ? $"💥 C4! ({_jugador.CantidadC4Plantados})" : btn.Texto)))),
				"MOCHILA" => _jugador != null ? $"BAG ({_jugador.ItemsMochilaCount}/4 · {_jugador.PesoActualMochilaKg:F1}kg)" : "BAG",
				"FRENO" => "FRENO",
				"SALTAR" => btn.Texto,
				"TURBO" => (enVeh || enDron)
					? (enSuperVeh ? (_turboToggle ? "NITRO ON" : "NITRO") : (_turboToggle ? "TURBO ON" : "TURBO"))
					: ((_jugador != null && _jugador.EnProne) || ModoMarchaMovil == 3
						? "PRONE"
						: ((_jugador != null && _jugador.AgotadoEstamina)
							? "AGOTADO"
							: (ModoMarchaMovil == 4 ? "CASUAL" : (ModoMarchaMovil == 2 ? "CORRER" : (ModoMarchaMovil == 1 ? "TROTE" : "CAMINAR"))))),
				"ZOOM" => (_jugador != null && _jugador.ZoomOpticoActivo)
					? $"ZOOM {_jugador.MultiplicadorZoomActual:F1}x"
					: "ZOOM",
				"MIC" => _btnMicPresionado ? "🎙 HABLA" : "🎙 MIC",
				"CHAT" => (ChatSocialManager.Instancia != null && ChatSocialManager.Instancia.TotalNoLeidos > 0)
					? $"CHAT({ChatSocialManager.Instancia.TotalNoLeidos})"
					: "CHAT",
				"USAR" => enCarrerasHud ? "↺ PISTA" : (enVeh ? "SALIR" : ((_jugador != null && _jugador.CargandoObjeto) ? (_jugador.CargandoObjetoPesado ? "SOLTAR" : "GUARDAR") : (tieneInteraccion ? etqUsar : (cercaMiniTanque ? "ARAÑA ↑" : (cercaTanque ? "T-80 ↑" : (cercaMoto ? "MOTO ↑" : "USAR")))))),
				"DRON" => enTanque ? "MIRA" : ((enMoto || enVehUrb || enMiniTanque) ? "VISTA" : (enDron ? "SALIR" : "DRON")),
				"CLIMA" => _jugador != null
					? (_jugador.ClimaExtremoActivo ? _jugador.EtiquetaClimaCortaMovil : $"☀ {_jugador.EtiquetaClimaCortaMovil}")
					: "☀ REAL",
				"TANQUE" => enTanque ? "SALIR" : (cercaTanque ? "T-80 ↑" : "T-80"),
				"MOTO" => enTanque ? "BARREM" : (enMoto ? "SALIR" : (cercaMoto ? ((_jugador != null && _jugador.CercaDeMotoAjena) ? "ROBAR ↑" : "MOTO ↑") : ((_jugador != null && _jugador.EsMultijugador) ? (_jugador.TotalMotosFlota > 0 ? $"MOTO({_jugador.TotalMotosFlota})" : "SIN MOTO") : "MOTO"))),
				"LOGS" => _feedbackLogsTimer > 0.0f ? "COPIADO!" : btn.Texto,
				"GFX" => _jugador != null ? _jugador.EtiquetaCalidadGrafica : "GFX",
				"VISTA" => (_jugador != null && _jugador.EnTerceraPersona) ? "3ªP ⇄ 1ªP" : "1ªP ⇄ 3ªP",
				"FIGHT" => (_jugador != null && _jugador.EnModoKungFu) ? (_jugador.EnModoKatanaFight ? (_jugador.ModoFightBanderaActiva ? "FIGHT ON" : "FIGHT") : "FIGHT ON") : "FIGHT",
				"KF_KATANA" => (_jugador != null && _jugador.EnModoKatanaFight) ? "⚔ LIBRE" : "⚔ SAMURAI",
				"KF_GRAB" => (_jugador != null && _jugador.EnAgarreKungFu) ? "LANZAR" : "AGARRE",
				"KF_PATADA" => (_jugador != null && _jugador.EnModoKatanaFight) ? "PATADAS" : ((_jugador != null && _jugador.EnAgarreKungFu) ? "LANZAR" : "PATADA"),
				"KF_BLOQ" => (_jugador != null && _jugador.EnModoKatanaFight) ? "PARRY" : "BLOQ",
				"KF_TAUNT" => (_jugador != null && _jugador.ComboCorteEspecialListo) ? "⚡ ESPECIAL!" : ((_jugador != null && _jugador.EnModoKatanaFight) ? "⚡ PODER" : "TAUNT"),
				"SONAR" => (_jugador != null && !_jugador.SonarListo) ? $"{_jugador.CooldownSonar:F0}s" : "SONAR",
				"NVG" => (_jugador != null && _jugador.VisionNocturnaActiva) ? "NVG ON" : "NVG",
				"RADIO" => RadioTranceManager.Instancia != null && RadioTranceManager.Instancia.EstaSonando
					? (RadioTranceManager.Instancia.CanalActual switch
					{
						"uplifting" => "UPLIFT",
						"psytrance" => "PSY/GOA",
						"progressive" => "PROG",
						"vocal" => "VOCAL",
						"hardtrance" => "HARD",
						"classic" => "CLASS",
						_ => "TRANCE"
					})
					: "TRANCE",
				_ => btn.Texto
			};

			bool pulsado = btn.Dedo >= 0;
			bool esClimaExtremoBtn = (btn.Id == "CLIMA" && _jugador != null && _jugador.ClimaExtremoActivo);
			bool esProneBtn = (btn.Id == "TURBO" && !enVeh && !enDron && ((_jugador != null && _jugador.EnProne) || ModoMarchaMovil == 3));
			bool esCasualBtn = (btn.Id == "TURBO" && !enVeh && !enDron && !esProneBtn && _jugador != null && _jugador.EnModoCasual);
			bool turboActivo = (btn.Id == "TURBO" && !esProneBtn && ((enVeh || enDron) ? _turboToggle : (ModoMarchaMovil == 1 || ModoMarchaMovil == 2))) ||
							   (btn.Id == "ZOOM" && _jugador != null && _jugador.ZoomOpticoActivo) ||
							   (btn.Id == "FIGHT" && _jugador != null && _jugador.ModoFightBanderaActiva) ||
							   (btn.Id == "KF_KATANA" && _jugador != null && _jugador.EnModoKatanaFight) ||
							   (btn.Id == "KF_GRAB" && _jugador != null && _jugador.EnAgarreKungFu) ||
							   (btn.Id == "KF_TAUNT" && _jugador != null && _jugador.ComboCorteEspecialListo) ||
							   (btn.Id == "VISTA") ||
							   (btn.Id == "MIC" && _btnMicPresionado) ||
							   (btn.Id == "CHAT" && ChatSocialManager.Instancia != null && ChatSocialManager.Instancia.TotalNoLeidos > 0) ||
							   (btn.Id == "NVG" && _jugador != null && _jugador.VisionNocturnaActiva) ||
							   (btn.Id == "RADIO" && RadioTranceManager.Instancia != null && RadioTranceManager.Instancia.EstaSonando);
			bool logsCopiado = (btn.Id == "LOGS" && _feedbackLogsTimer > 0.0f);
			bool resaltarSubir = (!enVeh && ((btn.Id == "TANQUE" && cercaTanque) || (btn.Id == "MOTO" && cercaMoto) || (btn.Id == "USAR" && _jugador != null && _jugador.NecesitaUsar)));

			Color fondoBase = logsCopiado
				? new Color(0.10f, 0.85f, 0.42f, 0.42f)
				: (esProneBtn
					? new Color(0.88f, 0.52f, 0.10f, 0.42f)
					: (esClimaExtremoBtn
					? new Color(0.92f, 0.32f, 0.10f, 0.42f)
					: (esCasualBtn
						? new Color(0.18f, 0.72f, 0.62f, 0.36f)
						: (turboActivo
							? new Color(0.14f, 0.85f, 1.0f, 0.36f)
							: (resaltarSubir ? new Color(0.20f, 0.88f, 0.42f, 0.34f) : btn.ColorFondo)))));
			Color bordeBase = logsCopiado
				? new Color(0.45f, 1.0f, 0.68f, 0.96f)
				: (esProneBtn
					? new Color(1.0f, 0.84f, 0.32f, 0.98f)
					: (esClimaExtremoBtn
					? new Color(1.0f, 0.74f, 0.24f, 0.98f)
					: (esCasualBtn
						? new Color(0.55f, 0.96f, 0.85f, 0.92f)
						: (turboActivo
							? new Color(0.55f, 0.96f, 1.0f, 0.94f)
							: (resaltarSubir ? new Color(0.45f, 1.0f, 0.65f, 0.88f) : btn.ColorBorde)))));

			bool enArHud = _jugador != null && _jugador.EnModoAr;
			Color fondo = enArHud
				? (pulsado ? new Color(bordeBase.R, bordeBase.G, bordeBase.B, 0.16f) : new Color(0.0f, 0.0f, 0.0f, 0.0f))
				: (pulsado ? new Color(fondoBase.R, fondoBase.G, fondoBase.B, 0.50f) : fondoBase);
			bool fondoClaroAr = enArHud && _jugador.ObtenerLuminanciaFondoAr(btn.Rect) > 0.52f;
			Color borde = enArHud
				? (fondoClaroAr
					? new Color(bordeBase.R * 0.42f, bordeBase.G * 0.42f, bordeBase.B * 0.42f, pulsado ? 0.90f : 0.62f)
					: new Color(bordeBase.R, bordeBase.G, bordeBase.B, pulsado ? 0.92f : 0.58f))
				: (pulsado ? new Color(bordeBase.R, bordeBase.G, bordeBase.B, 0.95f) : bordeBase);

			if (fondo.A > 0.005f) DrawRect(btn.Rect, fondo, true);
			DrawRect(btn.Rect, borde, false, enArHud ? 1.6f : 2.2f);

			// Barra visual discreta de progreso al mantener 2s el botón de marcha para guardar arma (Modo Casual)
			if (btn.Id == "TURBO" && _turboHoldDedo != -1 && !_turboHoldCasualHecho && _turboHoldSeg > 0.22f && !enVeh && !enDron)
			{
				float fracHold = Mathf.Clamp(_turboHoldSeg / TurboHoldCasualSec, 0.0f, 1.0f);
				float hBar = Mathf.Max(4.0f, 5.0f * _escala);
				var rBar = new Rect2(btn.Rect.Position.X + 2.0f, btn.Rect.Position.Y + btn.Rect.Size.Y - hBar - 2.0f, (btn.Rect.Size.X - 4.0f) * fracHold, hBar);
				DrawRect(rBar, new Color(0.32f, 0.98f, 0.82f, 0.95f), true);
			}

			if (font != null)
			{
				Vector2 ts = font.GetStringSize(textoVis, HorizontalAlignment.Left, -1, btn.FontSize);
				Vector2 p = btn.Rect.Position + (btn.Rect.Size - ts) * 0.5f + new Vector2(0, ts.Y * 0.78f);
				Color colTxt = enArHud
					? (fondoClaroAr ? new Color(0.05f, 0.09f, 0.15f, 0.98f) : new Color(0.98f, 0.99f, 1.0f, 0.98f))
					: new Color(1, 1, 1, 0.90f);
				Color colSom = enArHud
					? (fondoClaroAr ? new Color(1.0f, 1.0f, 1.0f, 0.68f) : new Color(0.0f, 0.0f, 0.0f, 0.72f))
					: new Color(0, 0, 0, 0.55f);
				DrawString(font, p + new Vector2(1.5f, 1.5f), textoVis, HorizontalAlignment.Left, -1, btn.FontSize, colSom);
				DrawString(font, p, textoVis, HorizontalAlignment.Left, -1, btn.FontSize, colTxt);
			}
		}
	}

	private void DibujarBotonFuego(Font font, RectBoton btn, bool enTanque, bool enMoto, bool enMiniTanque)
	{
		bool pulsado = btn.Dedo >= 0;
		bool enAr = _jugador != null && _jugador.EnModoAr;
		bool claroAr = enAr && _jugador.ObtenerLuminanciaFondoAr(btn.Rect) > 0.52f;
		bool pumaLock = enMiniTanque && !_autoFireActivo && _jugador?.MiniTanqueActual != null && _jugador.MiniTanqueActual.AutoFireEnganchado;
		Color bg = enAr
			? (_autoFireActivo ? new Color(0.92f, 0.22f, 0.08f, 0.18f) : (pulsado ? new Color(1.0f, 0.85f, 0.25f, 0.16f) : new Color(0.0f, 0.0f, 0.0f, 0.0f)))
			: (_autoFireActivo
				? new Color(0.92f, 0.22f, 0.08f, pulsado ? 0.95f : 0.88f)
				: (pumaLock
					? new Color(0.08f, 0.36f, 0.34f, pulsado ? 0.95f : 0.88f)
					: new Color(0.08f, 0.10f, 0.14f, pulsado ? 0.94f : 0.85f)));
		Color bd = enAr
			? (_autoFireActivo
				? (claroAr ? new Color(0.78f, 0.08f, 0.02f, 0.90f) : new Color(1.00f, 0.86f, 0.25f, 0.88f))
				: (claroAr ? new Color(0.18f, 0.22f, 0.28f, 0.65f) : new Color(1.00f, 0.85f, 0.25f, 0.62f)))
			: (_autoFireActivo
				? new Color(1.00f, 0.88f, 0.25f, 0.98f)
				: (pumaLock
					? new Color(0.45f, 1.00f, 0.78f, 0.98f)
					: new Color(1.00f, 0.85f, 0.25f, 0.95f)));

		DibujarCajaEstiloOssVr(btn.Rect, bg, bd, 10.0f * _escala, enAr ? 1.6f : 2.2f);

		if (font == null) return;

		bool enVehFuego = enTanque || enMoto || enMiniTanque;
		bool cargandoObj = !enVehFuego && _jugador != null && _jugador.CargandoObjeto;
		bool enKungFu = !enVehFuego && !cargandoObj && _jugador != null && _jugador.EnModoKungFu;
		bool enKatana = enKungFu && _jugador.EnModoKatanaFight;
		bool enCasual = !enVehFuego && !cargandoObj && !enKungFu && _jugador != null && _jugador.EnModoCasual;
		string titulo = cargandoObj
			? "LANZAR"
			: (enKatana
				? "CORTE"
				: (enKungFu
					? ((_jugador != null && _jugador.EnAgarreKungFu) ? "RODILLAZO" : "PUÑO")
					: (enCasual
						? "CASUAL"
						: (_autoFireActivo
							? "FUEGO: FIJADO"
							: (enTanque ? "125mm AUTO" : (enMiniTanque ? (pumaLock ? "9 CAÑONES" : "FUEGO ×9") : (_jugador != null && _jugador.EnPickupTorreta ? "M2 .50" : (enMoto ? "TIRO AUTO" : "FUEGO"))))))));
		string sub = cargandoObj
			? $"{_jugador.MasaObjetoCargadoKg:F1} KG"
			: (enKatana
				? "MODO SAMURAI 7×"
				: (enKungFu
					? ((_jugador != null && _jugador.EnAgarreKungFu) ? "GOLPE EN AGARRE" : "COMBO 6× ARTES MARCIALES")
					: (enCasual
						? "SIN ARMA"
						: (_autoFireActivo ? "TOCA PARA PARAR" : (enMiniTanque ? (pumaLock ? "DISPARANDO SOLO" : "BUSCA ENEMIGOS") : "DISPARO AUTO")))));

		Color colTit = enAr
			? (claroAr ? (_autoFireActivo ? new Color(0.76f, 0.06f, 0.02f, 0.98f) : new Color(0.05f, 0.08f, 0.14f, 0.98f))
			           : new Color(1.0f, _autoFireActivo ? 0.96f : 0.98f, _autoFireActivo ? 0.45f : 1.0f, 0.98f))
			: new Color(1.0f, _autoFireActivo ? 0.98f : 0.96f, _autoFireActivo ? 0.86f : 0.98f, 0.98f);
		Color colSub = enAr
			? (claroAr ? new Color(0.22f, 0.14f, 0.02f, 0.95f) : new Color(1.0f, 0.90f, 0.35f, 0.95f))
			: new Color(1.0f, 0.90f, 0.35f, 0.95f);
		Color colSom = enAr
			? (claroAr ? new Color(1.0f, 1.0f, 1.0f, 0.70f) : new Color(0.0f, 0.0f, 0.0f, 0.72f))
			: new Color(0, 0, 0, 0.72f);

		Vector2 ts = font.GetStringSize(titulo, HorizontalAlignment.Left, -1, btn.FontSize);
		Vector2 p = btn.Rect.Position + new Vector2((btn.Rect.Size.X - ts.X) * 0.5f, btn.Rect.Size.Y * 0.45f + ts.Y * 0.28f);
		DrawString(font, p + new Vector2(1.5f, 1.5f), titulo, HorizontalAlignment.Left, -1, btn.FontSize, colSom);
		DrawString(font, p, titulo, HorizontalAlignment.Left, -1, btn.FontSize, colTit);

		int fsSub = Mathf.Max(11, Mathf.RoundToInt(btn.FontSize * 0.64f));
		Vector2 tsSub = font.GetStringSize(sub, HorizontalAlignment.Left, -1, fsSub);
		Vector2 pSub = btn.Rect.Position + new Vector2((btn.Rect.Size.X - tsSub.X) * 0.5f, btn.Rect.Size.Y * 0.80f);
		DrawString(font, pSub + new Vector2(1.0f, 1.0f), sub, HorizontalAlignment.Left, -1, fsSub, colSom);
		DrawString(font, pSub, sub, HorizontalAlignment.Left, -1, fsSub, colSub);
	}

	private void DibujarBotonArmas(Font font, RectBoton btn, bool menuAbierto)
	{
		bool pulsado = btn.Dedo >= 0;
		bool swipeFlash = _armasSwipeFlashTimer > 0.0f;
		bool enAr = _jugador != null && _jugador.EnModoAr;
		bool claroAr = enAr && _jugador.ObtenerLuminanciaFondoAr(btn.Rect) > 0.52f;

		Color bg = enAr
			? (pulsado || menuAbierto ? new Color(1.0f, 0.88f, 0.28f, 0.16f) : new Color(0.0f, 0.0f, 0.0f, 0.0f))
			: (swipeFlash
				? new Color(0.36f, 0.28f, 0.06f, 0.92f)
				: (menuAbierto
					? new Color(0.28f, 0.24f, 0.05f, pulsado ? 0.96f : 0.90f)
					: new Color(0.08f, 0.10f, 0.14f, pulsado ? 0.94f : 0.85f)));
		Color bd = enAr
			? (claroAr ? new Color(0.24f, 0.18f, 0.02f, menuAbierto ? 0.88f : 0.62f) : new Color(1.00f, 0.88f, 0.30f, menuAbierto ? 0.92f : 0.62f))
			: (menuAbierto || swipeFlash
				? new Color(1.00f, 0.95f, 0.45f, 1.00f)
				: new Color(1.00f, 0.85f, 0.25f, 0.95f));

		DibujarCajaEstiloOssVr(btn.Rect, bg, bd, 10.0f * _escala, enAr ? 1.6f : 2.2f);

		float iconPad = 6.0f * _escala;
		float iconSide = btn.Rect.Size.Y - iconPad * 2.0f;
		if (_armasIconoTex != null && iconSide > 8.0f)
		{
			var iconRect = new Rect2(btn.Rect.Position.X + iconPad, btn.Rect.Position.Y + iconPad, iconSide, iconSide);
			DrawTextureRect(_armasIconoTex, iconRect, false);
		}

		if (font == null) return;
		string txt = menuAbierto ? "ARMAS [ON]" : "ARMAS";
		int fs = Mathf.RoundToInt(14.0f * _escala);
		Vector2 ts = font.GetStringSize(txt, HorizontalAlignment.Left, -1, fs);
		float leftZone = _armasIconoTex != null ? iconSide + iconPad * 1.4f : 8.0f * _escala;
		float textAreaW = Mathf.Max(10.0f, btn.Rect.Size.X - leftZone);
		Vector2 p = new Vector2(
			btn.Rect.Position.X + leftZone + (textAreaW - ts.X) * 0.5f,
			btn.Rect.Position.Y + (btn.Rect.Size.Y + ts.Y) * 0.5f - 2.0f * _escala
		);
		Color colTxt = enAr
			? (claroAr ? new Color(0.06f, 0.08f, 0.14f, 0.98f) : (menuAbierto ? new Color(1.0f, 0.96f, 0.52f, 1.0f) : new Color(0.98f, 0.99f, 1.0f, 0.98f)))
			: (menuAbierto ? new Color(1.0f, 0.96f, 0.52f, 1.0f) : new Color(0.98f, 0.98f, 1.0f, 0.98f));
		Color colSom = enAr
			? (claroAr ? new Color(1.0f, 1.0f, 1.0f, 0.72f) : new Color(0.0f, 0.0f, 0.0f, 0.75f))
			: new Color(0, 0, 0, 0.78f);
		DrawString(font, p + new Vector2(1.2f, 1.2f), txt, HorizontalAlignment.Left, -1, fs, colSom);
		DrawString(font, p, txt, HorizontalAlignment.Left, -1, fs, colTxt);
	}

	private void DibujarCajaEstiloOssVr(Rect2 r, Color bg, Color border, float radius, float borderW)
	{
		if (bg.A > 0.005f) DrawRect(r, bg, true);
		DrawRect(r, border, false, borderW);
		// Refuerzo de esquinas tácticas estilo o_s_s_vr
		float c = Mathf.Min(radius, Mathf.Min(r.Size.X, r.Size.Y) * 0.28f);
		Color cornerCol = new Color(1.0f, 0.96f, 0.70f, border.A);
		float cw = borderW + 0.6f;
		DrawLine(r.Position, r.Position + new Vector2(c, 0), cornerCol, cw);
		DrawLine(r.Position, r.Position + new Vector2(0, c), cornerCol, cw);
		DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X - c, r.Position.Y), cornerCol, cw);
		DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X, r.Position.Y + c), cornerCol, cw);
		DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X + c, r.End.Y), cornerCol, cw);
		DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X, r.End.Y - c), cornerCol, cw);
		DrawLine(r.End, r.End - new Vector2(c, 0), cornerCol, cw);
		DrawLine(r.End, r.End - new Vector2(0, c), cornerCol, cw);
	}
}

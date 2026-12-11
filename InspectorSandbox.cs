using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Herramienta de inspección 360° limpia estilo BabylonJS ArcRotateCamera (idéntica a tecla B de D:\o_s_s).
/// - PC: SOLO tecla [B] activa/desactiva, cero UI/HUD/botones/textos en pantalla (secreto).
///       [ESC] también cierra si ya está activo.
///       Arrastrar Clic Izq = Órbita 360°, Doble Clic Izq / [R] = Centrar pan,
///       Arrastrar Clic Der/Medio = Pan libre, Rueda / [E]/[Q] = Zoom proporcional,
///       Flechas / Stick Der = Rotar, [Espacio] = Congelar/Reanudar animación del avatar.
/// - Teléfono (Android): se activa manteniendo 3.0s el botón 1ªP ⇄ 3ªP (VISTA).
///       1 dedo = Órbita 360°, 2 dedos = Pinch Zoom + Pan, 3 dedos o botón "Salir" = Cerrar.
/// </summary>
public partial class InspectorSandbox : CanvasLayer
{
	private const float MinOrbitDist = 0.25f;
	private const float MaxOrbitDistPie = 14.0f;
	private const float MaxOrbitDistVehiculo = 24.0f;

	public bool EstaActivo { get; private set; } = false;

	private Jugador _jugador;
	private bool _esMovil = false;
	private Camera3D _inspectorCamera;
	private Camera3D _camaraAnterior;
	private Button _btnExitClean;

	// Estado orbital ArcRotateCamera
	private float _orbitYaw = 0.0f;
	private float _orbitPitch = -12.0f;
	private float _orbitDistance = 2.2f;
	private float _orbitTargetYOffset = 1.15f;
	private float _maxOrbitDistActual = MaxOrbitDistPie;
	private Vector3 _orbitPanOffset = Vector3.Zero;
	private bool _animCongelada = false;

	// Estado ratón (PC)
	private bool _isOrbitDragging = false;
	private bool _isPanDragging = false;

	// Estado táctil (Android)
	private readonly Dictionary<int, Vector2> _activeTouches = new();
	private float _prevPinchDist = -1.0f;
	private Vector2 _prevPinchCenter = Vector2.Zero;

	// Capas UI y etiquetas 3D ocultadas temporalmente al entrar
	private readonly List<CanvasLayer> _hiddenUiLayers = new();
	private readonly List<Node3D> _hiddenNameplates3d = new();

	public void Inicializar(Jugador jugador, bool esMovil)
	{
		_jugador = jugador;
		_esMovil = esMovil;
		Name = "InspectorSandbox";
		Layer = 120;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;

		_inspectorCamera = new Camera3D
		{
			Name = "InspectorCamera3D",
			Fov = 60.0f,
			Near = 0.02f,
			Far = _esMovil ? 320.0f : 2500.0f,
			Current = false,
			PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
		};
		AddChild(_inspectorCamera);

		// En móvil: botón discreto "Salir" visible ÚNICAMENTE mientras el inspector está activo en teléfono.
		// En PC: jamás se crea ni se muestra absolutamente nada en pantalla.
		if (_esMovil)
		{
			_btnExitClean = new Button
			{
				Name = "BtnExitClean",
				Text = "Salir",
				FocusMode = Control.FocusModeEnum.None,
				MouseFilter = Control.MouseFilterEnum.Stop,
				AnchorLeft = 1.0f,
				AnchorRight = 1.0f,
				AnchorTop = 0.0f,
				AnchorBottom = 0.0f,
				OffsetLeft = -112.0f,
				OffsetTop = 18.0f,
				OffsetRight = -16.0f,
				OffsetBottom = 58.0f,
				Visible = false
			};
			_btnExitClean.AddThemeFontSizeOverride("font_size", 16);
			var styleExit = new StyleBoxFlat
			{
				BgColor = new Color(0.08f, 0.10f, 0.14f, 0.78f),
				BorderColor = new Color(1.0f, 1.0f, 1.0f, 0.35f),
				BorderWidthLeft = 1,
				BorderWidthRight = 1,
				BorderWidthTop = 1,
				BorderWidthBottom = 1,
				CornerRadiusTopLeft = 8,
				CornerRadiusTopRight = 8,
				CornerRadiusBottomLeft = 8,
				CornerRadiusBottomRight = 8
			};
			var styleExitPress = (StyleBoxFlat)styleExit.Duplicate();
			styleExitPress.BgColor = new Color(0.22f, 0.28f, 0.36f, 0.92f);
			_btnExitClean.AddThemeStyleboxOverride("normal", styleExit);
			_btnExitClean.AddThemeStyleboxOverride("hover", styleExit);
			_btnExitClean.AddThemeStyleboxOverride("pressed", styleExitPress);
			_btnExitClean.Pressed += Cerrar;
			AddChild(_btnExitClean);
		}
	}

	public void Alternar(bool porTactil = false)
	{
		if (EstaActivo)
		{
			Cerrar();
		}
		else
		{
			Abrir(porTactil);
		}
	}

	public void Abrir(bool porTactil = false)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;
		if (_jugador.EstaMuerto || _jugador.EnModoGeneral) return;

		bool yaActivo = EstaActivo;
		EstaActivo = true;
		_isOrbitDragging = false;
		_isPanDragging = false;
		_animCongelada = false;
		_activeTouches.Clear();
		_prevPinchDist = -1.0f;
		_prevPinchCenter = Vector2.Zero;

		_camaraAnterior = GetViewport()?.GetCamera3D();
		if (_camaraAnterior == _inspectorCamera)
		{
			_camaraAnterior = _jugador.CamaraPrincipal;
		}
		if (_inspectorCamera != null && _camaraAnterior != null && GodotObject.IsInstanceValid(_camaraAnterior))
		{
			_inspectorCamera.Far = Mathf.Max(_esMovil ? 240.0f : 2500.0f, _camaraAnterior.Far);
		}

		OcultarTodoHudYEtiquetas();
		if (_btnExitClean != null)
		{
			_btnExitClean.Visible = _esMovil;
		}

		_jugador.EstablecerInspectorActivo(true);

		if (!yaActivo)
		{
			Node3D objetivo = ObtenerObjetivoActual(out float defaultY, out float defaultDist, out float maxDist);
			_orbitTargetYOffset = defaultY;
			_orbitDistance = defaultDist;
			_maxOrbitDistActual = maxDist;
			_orbitYaw = objetivo != null ? Mathf.RadToDeg(objetivo.GlobalRotation.Y) + 180.0f : 180.0f;
			_orbitPitch = -12.0f;
			_orbitPanOffset = Vector3.Zero;
		}

		ActualizarCamaraOrbita();
		_inspectorCamera?.MakeCurrent();

		if (!_esMovil)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}

		TelemetriaLive.Info("INSPECTOR", $"Modo chequeo 360 limpio ACTIVADO ({(porTactil ? "TACTIL_3S" : "PC_KEY_B")}) | Dist={_orbitDistance:F2}m");
	}

	public void Cerrar()
	{
		if (!EstaActivo) return;

		EstaActivo = false;
		_isOrbitDragging = false;
		_isPanDragging = false;
		_orbitPanOffset = Vector3.Zero;
		_activeTouches.Clear();
		_prevPinchDist = -1.0f;
		_prevPinchCenter = Vector2.Zero;

		if (_btnExitClean != null)
		{
			_btnExitClean.Visible = false;
		}

		if (_jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			if (_animCongelada)
			{
				_jugador.AvatarRig?.EstablecerAnimacionCongelada(false);
				_animCongelada = false;
			}
			_jugador.EstablecerInspectorActivo(false);
		}

		if (_camaraAnterior != null && GodotObject.IsInstanceValid(_camaraAnterior) && _camaraAnterior.IsInsideTree())
		{
			_camaraAnterior.MakeCurrent();
		}
		else if (_jugador?.CamaraPrincipal != null && GodotObject.IsInstanceValid(_jugador.CamaraPrincipal))
		{
			_jugador.CamaraPrincipal.MakeCurrent();
		}
		_camaraAnterior = null;

		RestaurarTodoHudYEtiquetas();

		if (!_esMovil && OS.GetName() != "Android" && OS.GetName() != "iOS")
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
		}

		TelemetriaLive.Info("INSPECTOR", "Modo chequeo 360 limpio CERRADO");
	}

	private Node3D ObtenerObjetivoActual(out float defaultY, out float defaultDist, out float maxDist)
	{
		if (_jugador != null && GodotObject.IsInstanceValid(_jugador))
		{
			if (_jugador.EnTanque && _jugador.TanqueActual != null && GodotObject.IsInstanceValid(_jugador.TanqueActual))
			{
				defaultY = 1.65f;
				defaultDist = 6.5f;
				maxDist = MaxOrbitDistVehiculo;
				return _jugador.TanqueActual;
			}
			if (_jugador.EnMoto && _jugador.MotoActual != null && GodotObject.IsInstanceValid(_jugador.MotoActual))
			{
				defaultY = 1.05f;
				defaultDist = 3.2f;
				maxDist = MaxOrbitDistVehiculo;
				return _jugador.MotoActual;
			}
		}
		defaultY = 1.15f;
		defaultDist = 2.2f;
		maxDist = MaxOrbitDistPie;
		return _jugador;
	}

	private void OcultarTodoHudYEtiquetas()
	{
		RestaurarTodoHudYEtiquetas();
		var root = GetTree()?.Root;
		if (root == null) return;

		RecorrerYOcultar(root);
	}

	private void RecorrerYOcultar(Node nodo)
	{
		foreach (Node hijo in nodo.GetChildren())
		{
			if (hijo == this) continue;

			if (hijo is CanvasLayer cl)
			{
				if (cl.Visible)
				{
					cl.Visible = false;
					_hiddenUiLayers.Add(cl);
				}
			}
			else if (hijo is Label3D lbl3d)
			{
				if (lbl3d.Visible)
				{
					lbl3d.Visible = false;
					_hiddenNameplates3d.Add(lbl3d);
				}
			}
			else if (hijo is Node3D n3d && n3d.Name == "TacticalNameplate")
			{
				if (n3d.Visible)
				{
					n3d.Visible = false;
					_hiddenNameplates3d.Add(n3d);
				}
			}

			if (hijo.GetChildCount() > 0)
			{
				RecorrerYOcultar(hijo);
			}
		}
	}

	private void RestaurarTodoHudYEtiquetas()
	{
		foreach (var cl in _hiddenUiLayers)
		{
			if (cl != null && GodotObject.IsInstanceValid(cl))
			{
				cl.Visible = true;
			}
		}
		_hiddenUiLayers.Clear();

		foreach (var np in _hiddenNameplates3d)
		{
			if (np != null && GodotObject.IsInstanceValid(np))
			{
				np.Visible = true;
			}
		}
		_hiddenNameplates3d.Clear();
	}

	public override void _Input(InputEvent @event)
	{
		if (_jugador == null || !GodotObject.IsInstanceValid(_jugador)) return;

		// No interceptar campos de texto ni cuando el chat social está abierto
		Control focus = GetViewport()?.GuiGetFocusOwner();
		if (focus is LineEdit || focus is TextEdit) return;
		if (!EstaActivo && _jugador.ChatAbierto) return;

		// En PC: ÚNICAMENTE la tecla B (sin modificadores) activa/desactiva el modo chequeo 360 limpio.
		// Ninguna otra tecla (ni F2, ni TAB) puede activarlo.
		if (@event is InputEventKey key && key.Pressed && !key.Echo)
		{
			if (key.Keycode == Key.B && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed)
			{
				if (EstaActivo || (!_jugador.EstaMuerto && !_jugador.EnModoGeneral && !GetTree().Paused))
				{
					Alternar(porTactil: false);
					GetViewport().SetInputAsHandled();
					return;
				}
			}

			if (!EstaActivo) return;

			// ESC cierra limpiamente el modo chequeo sin disparar otros menús
			if (key.Keycode == Key.Escape)
			{
				Cerrar();
				GetViewport().SetInputAsHandled();
				return;
			}

			// R reinicia el desplazamiento Pan al centro del objetivo
			if (key.Keycode == Key.R)
			{
				_orbitPanOffset = Vector3.Zero;
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
				return;
			}

			// Espacio congela / reanuda la animación del avatar
			if (key.Keycode == Key.Space)
			{
				if (_jugador.AvatarRig != null && GodotObject.IsInstanceValid(_jugador.AvatarRig))
				{
					_animCongelada = !_animCongelada;
					_jugador.AvatarRig.EstablecerAnimacionCongelada(_animCongelada);
					GetViewport().SetInputAsHandled();
					return;
				}
			}
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!EstaActivo) return;

		// Gestos táctiles (móvil): 1 dedo órbita 360°, 2 dedos pinch zoom + pan, 3 dedos salir
		if (@event is InputEventScreenTouch touch)
		{
			if (_btnExitClean != null && _btnExitClean.Visible && _btnExitClean.GetGlobalRect().Grow(10.0f).HasPoint(touch.Position))
			{
				return;
			}
			if (touch.Pressed)
			{
				_activeTouches[touch.Index] = touch.Position;
				if (_activeTouches.Count >= 3)
				{
					Cerrar();
					GetViewport().SetInputAsHandled();
					return;
				}
				if (_activeTouches.Count == 2)
				{
					using var en = _activeTouches.Values.GetEnumerator();
					en.MoveNext(); Vector2 p0 = en.Current;
					en.MoveNext(); Vector2 p1 = en.Current;
					_prevPinchDist = p0.DistanceTo(p1);
					_prevPinchCenter = (p0 + p1) * 0.5f;
				}
			}
			else
			{
				_activeTouches.Remove(touch.Index);
				if (_activeTouches.Count < 2)
				{
					_prevPinchDist = -1.0f;
					_prevPinchCenter = Vector2.Zero;
				}
			}
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event is InputEventScreenDrag drag)
		{
			_activeTouches[drag.Index] = drag.Position;
			if (_activeTouches.Count >= 2)
			{
				using var en = _activeTouches.Values.GetEnumerator();
				en.MoveNext(); Vector2 p0 = en.Current;
				en.MoveNext(); Vector2 p1 = en.Current;
				float currentDist = p0.DistanceTo(p1);
				Vector2 currentCenter = (p0 + p1) * 0.5f;
				if (_prevPinchDist > 0.0f)
				{
					float distDelta = currentDist - _prevPinchDist;
					Vector2 panDelta = currentCenter - _prevPinchCenter;
					if (Mathf.Abs(distDelta) > 0.5f)
					{
						float zoomFactor = Mathf.Clamp(1.0f - distDelta * 0.004f, 0.85f, 1.15f);
						_orbitDistance = Mathf.Clamp(_orbitDistance * zoomFactor, MinOrbitDist, _maxOrbitDistActual);
					}
					if (panDelta.LengthSquared() > 0.25f && _inspectorCamera != null)
					{
						float panScale = _orbitDistance * 0.0018f;
						Basis camB = _inspectorCamera.GlobalTransform.Basis;
						_orbitPanOffset += (-camB.X * panDelta.X + camB.Y * panDelta.Y) * panScale;
					}
					ActualizarCamaraOrbita();
				}
				_prevPinchDist = currentDist;
				_prevPinchCenter = currentCenter;
				GetViewport().SetInputAsHandled();
				return;
			}
			else if (_activeTouches.Count == 1)
			{
				Vector2 deltaM = drag.Relative;
				_orbitYaw -= deltaM.X * 0.38f;
				_orbitPitch = Mathf.Clamp(_orbitPitch - deltaM.Y * 0.38f, -89.0f, 89.0f);
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
				return;
			}
		}

		// Controles ratón estilo BabylonJS Sandbox (idéntico a D:\o_s_s):
		// - Rueda: zoom proporcional
		// - Clic Izq arrastrar: órbita 360° (Doble clic izq reinicia pan)
		// - Clic Der / Medio arrastrar: pan suave libre
		if (@event is InputEventMouseButton mb)
		{
			if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
			{
				_orbitDistance = Mathf.Clamp(_orbitDistance * 0.88f, MinOrbitDist, _maxOrbitDistActual);
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
			{
				_orbitDistance = Mathf.Clamp(_orbitDistance * 1.14f, MinOrbitDist, _maxOrbitDistActual);
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.Left)
			{
				if (mb.Pressed && mb.DoubleClick)
				{
					_orbitPanOffset = Vector3.Zero;
					ActualizarCamaraOrbita();
				}
				_isOrbitDragging = mb.Pressed;
				GetViewport().SetInputAsHandled();
			}
			else if (mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle)
			{
				_isPanDragging = mb.Pressed;
				GetViewport().SetInputAsHandled();
			}
			return;
		}

		if (@event is InputEventMouseMotion mm)
		{
			Vector2 deltaM = mm.Relative;
			if (_isOrbitDragging)
			{
				_orbitYaw -= deltaM.X * 0.36f;
				_orbitPitch = Mathf.Clamp(_orbitPitch - deltaM.Y * 0.36f, -89.0f, 89.0f);
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
			}
			else if (_isPanDragging && _inspectorCamera != null)
			{
				float panScale = _orbitDistance * 0.0017f;
				Basis camB = _inspectorCamera.GlobalTransform.Basis;
				_orbitPanOffset += (-camB.X * deltaM.X + camB.Y * deltaM.Y) * panScale;
				ActualizarCamaraOrbita();
				GetViewport().SetInputAsHandled();
			}
		}
	}

	public override void _Process(double delta)
	{
		if (!EstaActivo) return;

		float dt = (float)delta;
		float rotX = 0.0f;
		float rotY = 0.0f;

		if (Input.IsKeyPressed(Key.Left)) rotX -= 1.0f;
		if (Input.IsKeyPressed(Key.Right)) rotX += 1.0f;
		if (Input.IsKeyPressed(Key.Up)) rotY += 1.0f;
		if (Input.IsKeyPressed(Key.Down)) rotY -= 1.0f;

		foreach (int j in Input.GetConnectedJoypads())
		{
			float jx = Input.GetJoyAxis(j, JoyAxis.RightX);
			float jy = Input.GetJoyAxis(j, JoyAxis.RightY);
			if (Mathf.Abs(jx) > 0.15f) rotX += jx;
			if (Mathf.Abs(jy) > 0.15f) rotY -= jy;
		}

		if (rotX != 0.0f || rotY != 0.0f)
		{
			_orbitYaw -= rotX * 90.0f * dt;
			_orbitPitch = Mathf.Clamp(_orbitPitch + rotY * 70.0f * dt, -85.0f, 85.0f);
		}

		if (Input.IsKeyPressed(Key.E))
		{
			_orbitDistance = Mathf.Clamp(_orbitDistance - dt * 2.8f, MinOrbitDist, _maxOrbitDistActual);
		}
		else if (Input.IsKeyPressed(Key.Q))
		{
			_orbitDistance = Mathf.Clamp(_orbitDistance + dt * 2.8f, MinOrbitDist, _maxOrbitDistActual);
		}

		ActualizarCamaraOrbita();
	}

	private void ActualizarCamaraOrbita()
	{
		if (_inspectorCamera == null || !GodotObject.IsInstanceValid(_inspectorCamera)) return;
		Node3D objetivo = ObtenerObjetivoActual(out _, out _, out _);
		if (objetivo == null || !GodotObject.IsInstanceValid(objetivo)) return;

		Vector3 targetCenter = objetivo.GlobalPosition + new Vector3(0.0f, _orbitTargetYOffset, 0.0f) + _orbitPanOffset;
		float yawRad = Mathf.DegToRad(_orbitYaw);
		float pitchRad = Mathf.DegToRad(_orbitPitch);

		Vector3 camOffset = new Vector3(
			Mathf.Sin(yawRad) * Mathf.Cos(pitchRad),
			Mathf.Sin(-pitchRad),
			Mathf.Cos(yawRad) * Mathf.Cos(pitchRad)
		) * _orbitDistance;

		_inspectorCamera.GlobalPosition = targetCenter + camOffset;
		_inspectorCamera.LookAt(targetCenter, Vector3.Up);
	}
}

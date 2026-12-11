using Godot;
using System;

/// <summary>
/// Ascensor funcional multi-piso para torres de 5 a 16 pisos (Residencias Coromoto, Torres Ali Fung / El Siglo).
/// - Cabina AnimatableBody3D (SyncToPhysics = true) que sube y baja suavemente dentro del foso hasta la Azotea.
/// - Puertas automáticas corredizas en cabina sincronizadas al detenerse.
/// - Botones interactivos exteriores (PB y Azotea) e interiores (▲ SUBIR, ▼ BAJAR, ★ AZOTEA / PB).
/// - Si la estructura del edificio colapsa, el ascensor queda fuera de servicio.
/// </summary>
public partial class AscensorInteractivo : Node3D
{
	public enum AccionBotonAscensor
	{
		LlamarPiso = 0,
		SubirUnPiso = 1,
		BajarUnPiso = 2,
		ExpresoAzoteaOPb = 3
	}

	public int EdificioId { get; private set; }
	public int TotalNiveles { get; private set; } // 0..Pisos (donde Pisos == Azotea)
	public int PisoActual { get; private set; } = 0;
	public int PisoDestino { get; private set; } = 0;
	public bool EnMovimiento { get; private set; } = false;
	public bool Averiado { get; private set; } = false;

	private float _pisoBaseY;
	private float _altoPiso;
	private float _altoCabina;
	private float _anchoFoso;
	private float _profFoso;

	private AnimatableBody3D _cabina;
	private Node3D _puertaCabIzq;
	private Node3D _puertaCabDer;
	private CollisionShape3D _colPuertaCabina;
	private Label3D _lblPisoCabina;
	private float _aperturaPuertas = 1.0f; // 1 = abiertas, 0 = cerradas
	private float _esperaPuertas = 0.0f;
	private float _yActual;
	private AudioDestruccion _audio;

	public void Inicializar(
		int edificioId,
		Vector3 posFosoBase, // centro XZ del foso, Y = pisoBaseY
		float yawRad,
		int pisosEdificio,
		float altoPiso,
		float anchoFoso,
		float profFoso,
		AudioDestruccion audio)
	{
		BibliotecaInteriores.AsegurarInicializado();
		EdificioId = edificioId;
		TotalNiveles = Math.Max(2, pisosEdificio + 1); // 0..pisosEdificio (último nivel = Azotea!)
		_pisoBaseY = posFosoBase.Y;
		_altoPiso = altoPiso;
		_altoCabina = Mathf.Min(2.45f, altoPiso - 0.30f);
		_anchoFoso = anchoFoso;
		_profFoso = profFoso;
		_audio = audio;

		Name = $"Ascensor_Ed{edificioId:D4}";
		GlobalPosition = posFosoBase;
		Rotation = new Vector3(0.0f, yawRad, 0.0f);

		ConstruirCabina();
		ConstruirBotonesExteriores();

		PisoActual = 0;
		PisoDestino = 0;
		_yActual = 0.0f;
		_aperturaPuertas = 1.0f;
		ActualizarVisualCabina();
		SetPhysicsProcess(false);
	}

	private void ConstruirCabina()
	{
		float w = _anchoFoso - 0.18f;
		float d = _profFoso - 0.18f;
		float h = _altoCabina;
		float t = 0.08f;

		_cabina = new AnimatableBody3D
		{
			Name = "CabinaAscensor",
			SyncToPhysics = true
		};
		AddChild(_cabina);

		// Suelo de cabina (con colisión sólida para transportar al jugador sin vibración)
		_cabina.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(w, 0.14f, d) },
			Position = new Vector3(0.0f, 0.07f, 0.0f),
			MaterialOverride = BibliotecaInteriores.MatPisoCeramica,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabina.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.07f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(w, 0.14f, d) }
		});

		// Techo de cabina + panel luminoso interior (0 luces dinámicas)
		_cabina.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(w, 0.10f, d) },
			Position = new Vector3(0.0f, h - 0.05f, 0.0f),
			MaterialOverride = BibliotecaInteriores.MatAscensorAcero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabina.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, h - 0.05f, 0.0f),
			Shape = new BoxShape3D { Size = new Vector3(w, 0.10f, d) }
		});
		_cabina.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(w * 0.55f, 0.04f, d * 0.55f) },
			Position = new Vector3(0.0f, h - 0.11f, 0.0f),
			MaterialOverride = BibliotecaInteriores.MatLuzTechoOn,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});

		// Paredes trasera (-Z), izquierda (-X) y derecha (+X); frente (+Z) lleva puertas corredizas
		AgregarParedCabina(new Vector3(0.0f, h * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(w, h, t));
		AgregarParedCabina(new Vector3(-w * 0.5f + t * 0.5f, h * 0.5f, 0.0f), new Vector3(t, h, d));
		AgregarParedCabina(new Vector3(w * 0.5f - t * 0.5f, h * 0.5f, 0.0f), new Vector3(t, h, d));

		// Puertas corredizas del frente (+Z)
		float wPuerta = w * 0.48f;
		_puertaCabIzq = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(wPuerta, h - 0.22f, 0.06f) },
			Position = new Vector3(-wPuerta * 0.5f, h * 0.5f, d * 0.5f - 0.04f),
			MaterialOverride = BibliotecaInteriores.MatAscensorPuerta,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_puertaCabDer = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(wPuerta, h - 0.22f, 0.06f) },
			Position = new Vector3(wPuerta * 0.5f, h * 0.5f, d * 0.5f - 0.04f),
			MaterialOverride = BibliotecaInteriores.MatAscensorPuerta,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_cabina.AddChild(_puertaCabIzq);
		_cabina.AddChild(_puertaCabDer);

		// Barrera de seguridad frontal mientras la cabina está cerrada / en movimiento
		_colPuertaCabina = new CollisionShape3D
		{
			Position = new Vector3(0.0f, h * 0.5f, d * 0.5f - 0.04f),
			Shape = new BoxShape3D { Size = new Vector3(w, h - 0.22f, 0.08f) },
			Disabled = true
		};
		_cabina.AddChild(_colPuertaCabina);

		// Display digital del piso actual encima de la botonera interior (pared derecha)
		_lblPisoCabina = new Label3D
		{
			Text = "PB",
			FontSize = 36,
			PixelSize = 0.008f,
			Modulate = new Color(0.32f, 1.0f, 0.55f),
			Shaded = false,
			Position = new Vector3(w * 0.5f - 0.12f, 1.78f, 0.36f),
			RotationDegrees = new Vector3(0.0f, -90.0f, 0.0f)
		};
		_cabina.AddChild(_lblPisoCabina);

		// 3 botones grandes interiores en pared derecha (fáciles de apuntar en PC y móvil)
		CrearBotonInteractivo(_cabina, new Vector3(w * 0.5f - 0.12f, 1.48f, 0.36f), -90.0f,
			AccionBotonAscensor.SubirUnPiso, -1, "▲ SUBIR", BibliotecaInteriores.MatBotonVerde);
		CrearBotonInteractivo(_cabina, new Vector3(w * 0.5f - 0.12f, 1.24f, 0.36f), -90.0f,
			AccionBotonAscensor.BajarUnPiso, -1, "▼ BAJAR", BibliotecaInteriores.MatBotonAmbar);
		CrearBotonInteractivo(_cabina, new Vector3(w * 0.5f - 0.12f, 1.00f, 0.36f), -90.0f,
			AccionBotonAscensor.ExpresoAzoteaOPb, -1, "★ AZOTEA/PB", BibliotecaInteriores.MatBotonRojo);
	}

	private void AgregarParedCabina(Vector3 pos, Vector3 tam)
	{
		_cabina.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = tam },
			Position = pos,
			MaterialOverride = BibliotecaInteriores.MatAscensorAcero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		_cabina.AddChild(new CollisionShape3D
		{
			Position = pos,
			Shape = new BoxShape3D { Size = tam }
		});
	}

	private void ConstruirBotonesExteriores()
	{
		// Colocar botón de llamada exterior en cada piso (y en la Azotea!) al lado derecho de la puerta del foso
		for (int p = 0; p < TotalNiveles; p++)
		{
			float y = p * _altoPiso + 1.28f;
			string etq = p == 0 ? "LLAMAR (PB)" : (p == TotalNiveles - 1 ? "LLAMAR (AZOTEA)" : $"LLAMAR (P{p})");
			CrearBotonInteractivo(
				this,
				new Vector3(_anchoFoso * 0.5f + 0.16f, y, _profFoso * 0.5f + 0.08f),
				0.0f,
				AccionBotonAscensor.LlamarPiso,
				p,
				etq,
				BibliotecaInteriores.MatBotonVerde
			);
		}
	}

	private void CrearBotonInteractivo(
		Node3D padre,
		Vector3 posLocal,
		float yawDeg,
		AccionBotonAscensor accion,
		int pisoLlamada,
		string texto,
		Material matBtn)
	{
		var btn = new StaticBody3D
		{
			Name = $"BtnAscensor_{accion}_{pisoLlamada}",
			Position = posLocal,
			RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f)
		};
		btn.SetMeta("ascensor_ref", this);
		btn.SetMeta("ascensor_accion", (int)accion);
		btn.SetMeta("ascensor_piso", pisoLlamada);
		btn.SetMeta("ascensor_texto", texto);

		btn.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.16f, 0.06f) },
			MaterialOverride = BibliotecaInteriores.MatBarandaMetal,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		btn.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.09f, 0.07f) },
			Position = new Vector3(0.0f, 0.0f, 0.015f),
			MaterialOverride = matBtn,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		});
		btn.AddChild(new Label3D
		{
			Text = texto,
			FontSize = 20,
			PixelSize = 0.005f,
			Modulate = Colors.White,
			Shaded = false,
			Position = new Vector3(0.0f, 0.11f, 0.04f)
		});
		btn.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(0.32f, 0.24f, 0.18f) }
		});
		padre.AddChild(btn);
	}

	public static bool IntentarResolverBoton(Node col, out AscensorInteractivo asc, out AccionBotonAscensor accion, out int piso, out string texto)
	{
		asc = null;
		accion = AccionBotonAscensor.LlamarPiso;
		piso = 0;
		texto = "";
		if (col == null || !col.HasMeta("ascensor_ref")) return false;
		if (col.GetMeta("ascensor_ref").Obj is AscensorInteractivo a && IsInstanceValid(a))
		{
			asc = a;
			accion = (AccionBotonAscensor)(int)col.GetMeta("ascensor_accion");
			piso = (int)col.GetMeta("ascensor_piso");
			texto = (string)col.GetMeta("ascensor_texto");
			return true;
		}
		return false;
	}

	public string EjecutarAccion(AccionBotonAscensor accion, int pisoSolicitado)
	{
		if (Averiado) return "ASCENSOR FUERA DE SERVICIO (DAÑO ESTRUCTURAL)";

		int nuevoDestino = PisoDestino;
		switch (accion)
		{
			case AccionBotonAscensor.LlamarPiso:
				nuevoDestino = Mathf.Clamp(pisoSolicitado, 0, TotalNiveles - 1);
				break;
			case AccionBotonAscensor.SubirUnPiso:
				nuevoDestino = Mathf.Clamp(PisoActual + 1, 0, TotalNiveles - 1);
				break;
			case AccionBotonAscensor.BajarUnPiso:
				nuevoDestino = Mathf.Clamp(PisoActual - 1, 0, TotalNiveles - 1);
				break;
			case AccionBotonAscensor.ExpresoAzoteaOPb:
				nuevoDestino = (PisoActual >= TotalNiveles - 1) ? 0 : (TotalNiveles - 1);
				break;
		}

		PisoDestino = nuevoDestino;
		if (PisoDestino == PisoActual && !EnMovimiento)
		{
			_esperaPuertas = 0.0f;
			_audio?.ReproducirAscensorDing();
			return $"ASCENSOR EN {EtiquetaPiso(PisoActual)}";
		}

		EnMovimiento = true;
		_esperaPuertas = 0.28f;
		SetPhysicsProcess(true);
		_audio?.ReproducirAscensorDing();
		return $"ASCENSOR → {EtiquetaPiso(PisoDestino)}";
	}

	public void AveriarPorColapso()
	{
		Averiado = true;
		EnMovimiento = false;
		if (_lblPisoCabina != null)
		{
			_lblPisoCabina.Text = "ERR";
			_lblPisoCabina.Modulate = new Color(1.0f, 0.22f, 0.18f);
		}
	}

	public void ColapsarCabina(GestorDestruccion gestor)
	{
		AveriarPorColapso();
		if (_cabina != null && IsInstanceValid(_cabina) && gestor != null)
		{
			Vector3 pos = _cabina.GlobalPosition + Vector3.Up * (_altoCabina * 0.5f);
			gestor.CrearEscombrosMetalicos(pos, new Vector3(_anchoFoso, _altoCabina, _profFoso), 4);
		}
		QueueFree();
	}

	public bool JugadorDentroDeCabina(Vector3 posJugador)
	{
		if (_cabina == null || !IsInstanceValid(_cabina)) return false;
		Vector3 local = _cabina.ToLocal(posJugador);
		return Mathf.Abs(local.X) <= _anchoFoso * 0.55f &&
			   Mathf.Abs(local.Z) <= _profFoso * 0.55f &&
			   local.Y >= -0.3f && local.Y <= _altoCabina + 0.5f;
	}

	private string EtiquetaPiso(int p)
	{
		if (p <= 0) return "PB";
		if (p >= TotalNiveles - 1) return "AZOTEA";
		return $"PISO {p}";
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Averiado || _cabina == null || !IsInstanceValid(_cabina)) return;
		float dt = (float)delta;

		float targetY = PisoDestino * _altoPiso;
		if (EnMovimiento)
		{
			// Cerrar puertas antes de moverse
			if (_aperturaPuertas > 0.02f)
			{
				_aperturaPuertas = Mathf.MoveToward(_aperturaPuertas, 0.0f, dt * 2.4f);
				ActualizarVisualCabina();
				return;
			}
			if (_esperaPuertas > 0.0f)
			{
				_esperaPuertas -= dt;
				return;
			}

			float vel = TotalNiveles > 7 ? 5.6f : 3.8f;
			_yActual = Mathf.MoveToward(_yActual, targetY, vel * dt);
			PisoActual = Mathf.Clamp(Mathf.RoundToInt(_yActual / Mathf.Max(1.0f, _altoPiso)), 0, TotalNiveles - 1);

			if (Mathf.Abs(_yActual - targetY) < 0.01f)
			{
				_yActual = targetY;
				PisoActual = PisoDestino;
				EnMovimiento = false;
				_audio?.ReproducirAscensorDing();
			}
			ActualizarVisualCabina();
		}
		else if (_aperturaPuertas < 0.99f)
		{
			_aperturaPuertas = Mathf.MoveToward(_aperturaPuertas, 1.0f, dt * 2.2f);
			ActualizarVisualCabina();
		}
		else
		{
			SetPhysicsProcess(false);
		}
	}

	private void ActualizarVisualCabina()
	{
		if (_cabina == null) return;
		_cabina.Position = new Vector3(0.0f, _yActual, 0.0f);

		float w = _anchoFoso - 0.18f;
		float wPuerta = w * 0.48f;
		float d = _profFoso - 0.18f;
		float slide = _aperturaPuertas * (wPuerta * 0.90f);
		if (_puertaCabIzq != null)
		{
			_puertaCabIzq.Position = new Vector3(-wPuerta * 0.5f - slide, _altoCabina * 0.5f, d * 0.5f - 0.04f);
			_puertaCabIzq.Visible = _aperturaPuertas < 0.94f;
		}
		if (_puertaCabDer != null)
		{
			_puertaCabDer.Position = new Vector3(wPuerta * 0.5f + slide, _altoCabina * 0.5f, d * 0.5f - 0.04f);
			_puertaCabDer.Visible = _aperturaPuertas < 0.94f;
		}
		if (_colPuertaCabina != null)
		{
			_colPuertaCabina.SetDeferred(CollisionShape3D.PropertyName.Disabled, _aperturaPuertas > 0.45f);
		}
		if (_lblPisoCabina != null)
		{
			_lblPisoCabina.Text = EtiquetaPiso(PisoActual);
		}
	}
}

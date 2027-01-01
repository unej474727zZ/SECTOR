using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// NPC interactivo del meme "What's your name? / F*** you, Tony! / Ezekiel!"
/// parado en la acera de enfrente de Minas Grill (Av. Bolívar).
/// Reproduce el audio original en inglés con subtítulos bilingües y respuestas ramificadas,
/// incluyendo cruzar la avenida para pelear mano a mano con LA HORA DEL KUNG FU.
/// </summary>
public partial class TonyMemeNpc : CharacterBody3D
{
	public static bool CorridorDialogoActivo { get; private set; } = false;
	public static Vector3 PuntoDialogoA { get; private set; } = Vector3.Zero;
	public static Vector3 PuntoDialogoB { get; private set; } = Vector3.Zero;

	private enum EstadoMeme
	{
		Esperando = 0,
		Dialogo = 1,
		PeleandoKungFu = 2,
		Noqueado = 3
	}

	private Mundo _mundo;
	private Jugador _jugador;
	private AvatarRigController _rig;
	private AudioStreamPlayer3D _vozNpc;
	private AudioStreamPlayer _vozJugador;
	private DialogoMemeUi _ui;
	private Label3D _etiqueta;

	private Vector3 _posAceraBase;
	private float _yawBase;
	private EstadoMeme _estado = EstadoMeme.Esperando;
	private int _pasoDialogo = 0;
	private float _hp = 180.0f;
	private const float HpMax = 180.0f;
	private bool _noqueadoDefinitivo = false;
	private float _cooldownReinicio = 0.0f;
	private float _timerRespuestaPendiente = 0.0f;
	private Action _accionPendiente;
	private float _cooldownGolpeNpc = 0.0f;
	private float _staggerTimer = 0.0f;
	private int _comboNpc = 0;
	private float _grabbedTimer = 0.0f;

	public bool Noqueado => _estado == EstadoMeme.Noqueado;

	private readonly Dictionary<string, AudioStream> _cacheAudio = new();

	public void Inicializar(Mundo mundo, Jugador jugador, Vector3 posAcera, float yawMirandoMinasGrill)
	{
		_mundo = mundo;
		_jugador = jugador;
		_posAceraBase = posAcera;
		_yawBase = yawMirandoMinasGrill;
		Name = "TonyMemeNpc";

		CollisionLayer = 4; // Misma capa de NPCs/Enemigos
		CollisionMask = 1;
		FloorMaxAngle = Mathf.DegToRad(62.0f);
		FloorSnapLength = 0.28f;

		GlobalPosition = posAcera;
		Rotation = new Vector3(0.0f, yawMirandoMinasGrill, 0.0f);

		AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 0.90f, 0.0f),
			Shape = new CapsuleShape3D { Radius = 0.34f, Height = 1.80f }
		});

		_rig = new AvatarRigController { Name = "AvatarRigEzekiel" };
		AddChild(_rig);
		_rig.CargarAvatar(2, modoPreview: false, cargarArmas: false);
		_rig.EstablecerModoPrimeraPersona(false);
		_rig.EstablecerModoCasual(true);

		_etiqueta = new Label3D
		{
			Name = "EtiquetaEzekiel",
			Text = "EZEKIEL (ACERA DE ENFRENTE)",
			Position = new Vector3(0.0f, 2.12f, 0.0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 34,
			PixelSize = 0.0052f,
			Modulate = new Color(0.86f, 1.0f, 0.24f),
			OutlineSize = 7,
			OutlineModulate = Colors.Black,
			VisibilityRangeEnd = 45.0f
		};
		AddChild(_etiqueta);

		_vozNpc = new AudioStreamPlayer3D
		{
			Name = "VozEzekiel3D",
			Position = new Vector3(0.0f, 1.65f, 0.0f),
			MaxDistance = 52.0f,
			UnitSize = 9.0f,
			VolumeDb = 3.0f
		};
		AddChild(_vozNpc);

		_vozJugador = new AudioStreamPlayer
		{
			Name = "VozJugadorMeme",
			VolumeDb = -1.5f
		};
		AddChild(_vozJugador);

		_ui = new DialogoMemeUi { Name = "DialogoMemeUi" };
		AddChild(_ui);
	}

	private AudioStream CargarClip(string nombreSinExt)
	{
		if (_cacheAudio.TryGetValue(nombreSinExt, out var s)) return s;
		string ruta = $"res://assets/audio/meme_tony/{nombreSinExt}.wav";
		if (ResourceLoader.Exists(ruta))
		{
			s = ResourceLoader.Load<AudioStream>(ruta);
			_cacheAudio[nombreSinExt] = s;
			return s;
		}
		return null;
	}

	private void ReproducirVozNpc(string clip)
	{
		var st = CargarClip(clip);
		if (st != null && _vozNpc != null)
		{
			_vozNpc.Stream = st;
			_vozNpc.Play();
		}
	}

	private float ReproducirVozJugador(string clip)
	{
		var st = CargarClip(clip);
		if (st != null && _vozJugador != null)
		{
			_vozJugador.Stream = st;
			_vozJugador.Play();
			return (float)st.GetLength();
		}
		return 0.9f;
	}

	private void ProgramarDespues(float seg, Action acc)
	{
		_timerRespuestaPendiente = Mathf.Max(0.15f, seg);
		_accionPendiente = acc;
	}

	public void RecibirGolpeKungFu(float dano, Vector3 impulso, bool esPesado, bool esCabeza)
	{
		if (_estado == EstadoMeme.Noqueado) return;
		_hp = Mathf.Max(0.0f, _hp - dano);
		Velocity = new Vector3(impulso.X, Mathf.Max(Velocity.Y, impulso.Y * 0.7f), impulso.Z);
		_staggerTimer = esPesado ? 0.78f : 0.36f;

		if (_estado == EstadoMeme.Dialogo)
		{
			_ui?.Cerrar(invocarCallback: false);
		}

		if (_hp <= 0.0f)
		{
			Noquear();
			return;
		}

		if (esPesado)
		{
			_staggerTimer = 2.05f;
			_rig?.ReproducirAccionKungFu("ma_knock_a", 1.08f, speedScale: 1.22f, interrumpible: false);
			_rig?.EncadenarAccionKungFu("ma_getup_a", 1.25f, speedScale: 1.42f, interrumpible: false);
		}
		else
		{
			string clipHit = esCabeza ? "ma_hit_a" : "kf_hit_chest";
			_rig?.ReproducirAccionKungFu(clipHit, 0.36f, speedScale: 1.10f);
		}
		if (_estado != EstadoMeme.PeleandoKungFu)
		{
			IniciarPeleaKungFu();
		}
		ActualizarEtiquetaHp();
	}

	public bool IniciarAgarreRecibido(Vector3 posObjetivo, float yawMirar, float duracion)
	{
		if (_estado == EstadoMeme.Noqueado) return false;
		if (_estado == EstadoMeme.Dialogo) _ui?.Cerrar(invocarCallback: false);
		if (_estado != EstadoMeme.PeleandoKungFu) IniciarPeleaKungFu();
		_grabbedTimer = Mathf.Max(0.4f, duracion);
		_staggerTimer = Mathf.Max(_staggerTimer, _grabbedTimer);
		Velocity = Vector3.Zero;
		GlobalPosition = posObjetivo;
		Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		_rig?.ReproducirAccionKungFu("ma_grab_idle_b", duracion, speedScale: 1.0f, interrumpible: false);
		return true;
	}

	public void MantenerAgarreRecibido(Vector3 posObjetivo, float yawMirar)
	{
		if (_estado == EstadoMeme.Noqueado) return;
		_grabbedTimer = Mathf.Max(_grabbedTimer, 0.35f);
		GlobalPosition = GlobalPosition.Lerp(posObjetivo, 0.55f);
		Rotation = new Vector3(0.0f, yawMirar, 0.0f);
		Velocity = Vector3.Zero;
	}

	public bool RecibirGolpeEnAgarre(float dano)
	{
		if (_estado == EstadoMeme.Noqueado) return true;
		_hp = Mathf.Max(0.0f, _hp - dano);
		ActualizarEtiquetaHp();
		if (_hp <= 0.0f)
		{
			_grabbedTimer = 0.0f;
			Noquear();
			return true;
		}
		_grabbedTimer = Mathf.Max(_grabbedTimer, 1.4f);
		_staggerTimer = Mathf.Max(_staggerTimer, 1.4f);
		_rig?.ReproducirAccionKungFu("ma_grab_hit_b", 0.54f, speedScale: 1.22f, interrumpible: false);
		_rig?.EncadenarAccionKungFu("ma_grab_idle_b", 2.0f, speedScale: 1.0f, interrumpible: false);
		return false;
	}

	public void RomperAgarreRecibido(float dano, Vector3 impulso, bool derribo)
	{
		_grabbedTimer = 0.0f;
		if (_estado == EstadoMeme.Noqueado) return;
		if (dano > 0.0f)
		{
			_hp = Mathf.Max(0.0f, _hp - dano);
			ActualizarEtiquetaHp();
			if (_hp <= 0.0f)
			{
				Noquear();
				return;
			}
		}
		Velocity = new Vector3(impulso.X, Mathf.Max(Velocity.Y, impulso.Y * 0.6f), impulso.Z);
		if (derribo)
		{
			_staggerTimer = 2.10f;
			_rig?.ReproducirAccionKungFu("ma_knock_a", 1.08f, speedScale: 1.22f, interrumpible: false);
			_rig?.EncadenarAccionKungFu("ma_getup_a", 1.25f, speedScale: 1.42f, interrumpible: false);
		}
		else if (dano > 0.0f)
		{
			_staggerTimer = 0.78f;
			_rig?.ReproducirAccionKungFu("ma_grab_break_b", 0.72f, speedScale: 1.18f, interrumpible: false);
		}
		else
		{
			_staggerTimer = 0.25f;
			_rig?.DetenerAccionKungFu();
		}
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, bool esExplosion = false)
	{
		RecibirGolpeKungFu(dano, impulso, esExplosion || dano >= 32.0f, false);
		return _estado == EstadoMeme.Noqueado;
	}

	private void Noquear()
	{
		_estado = EstadoMeme.Noqueado;
		_noqueadoDefinitivo = true;
		CorridorDialogoActivo = false;
		_accionPendiente = null;
		_timerRespuestaPendiente = 0.0f;
		_jugador?.LimpiarEnfoqueDialogo();
		_ui?.Cerrar(invocarCallback: false);
		_rig?.EstablecerModoKungFu(false);
		_rig?.ActualizarMovimiento(Vector2.Zero, true, false, false, 0.0f, muerto: true);
		if (_etiqueta != null)
		{
			_etiqueta.Text = "EZEKIEL [NOQUEADO]";
			_etiqueta.Modulate = new Color(1.0f, 0.38f, 0.32f);
		}
		_mundo?.Combate?.MostrarAlerta("¡NOQUEASTE A EZEKIEL EN LA AV. BOLÍVAR!", 3.2f);
	}

	private void IniciarPeleaKungFu()
	{
		if (_noqueadoDefinitivo) return;
		_estado = EstadoMeme.PeleandoKungFu;
		CorridorDialogoActivo = false;
		_accionPendiente = null;
		_timerRespuestaPendiente = 0.0f;
		_jugador?.LimpiarEnfoqueDialogo();
		_ui?.Cerrar(invocarCallback: false);
		_rig?.EstablecerModoCasual(false);
		_rig?.EstablecerModoKungFu(true);
		ReproducirVozNpc("13_fuck_you_rage");
		ActualizarEtiquetaHp();
		_mundo?.Combate?.MostrarAlerta("¡EZEKIEL CRUZA LA AV. BOLÍVAR PARA PELEAR! — ¡LA HORA DEL KUNG FU!", 3.6f);
	}

	private void ActualizarEtiquetaHp()
	{
		if (_etiqueta == null) return;
		if (_estado == EstadoMeme.PeleandoKungFu)
		{
			_etiqueta.Text = $"EZEKIEL · KUNG FU ({Mathf.CeilToInt(_hp)}/{(int)HpMax})";
			_etiqueta.Modulate = new Color(1.0f, 0.45f, 0.22f);
		}
		else
		{
			_etiqueta.Text = "EZEKIEL (ACERA DE ENFRENTE)";
			_etiqueta.Modulate = new Color(0.86f, 1.0f, 0.24f);
		}
	}

	private void AbrirPasoDialogo(int paso)
	{
		_pasoDialogo = paso;
		_estado = EstadoMeme.Dialogo;
		_rig?.ReproducirAccionKungFu("ma_taunt", 1.45f, speedScale: 1.05f);

		switch (paso)
		{
			case 0:
				ReproducirVozNpc("01_hey");
				_ui.MostrarPaso(
					"DESCONOCIDO (ACERA DE ENFRENTE)",
					"HEY!",
					"¡OYE!",
					new[]
					{
						"HELLO?!  (¿ALÓ?! — Seguir el meme)",
						"Seguir caminando e ignorarlo",
						"¡CRUZA LA CALLE Y VEN A PELEAR!  (Kung Fu)"
					},
					ElegirPaso0,
					CancelarDialogo
				);
				break;

			case 1:
				ReproducirVozNpc("02_guess_what");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"GUESS WHAT!",
					"¡ADIVINA QUÉ!",
					new[]
					{
						"WHAT?!  (¡¿QUÉ?!)",
						"No me importa, déjame quieto",
						"¡Adivina este puño!  (Pelea Kung Fu)"
					},
					ElegirPaso1,
					CancelarDialogo
				);
				break;

			case 2:
				ReproducirVozNpc("03_really_wanna_know");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"YOU REALLY WANNA KNOW?!",
					"¿DE VERDAD QUIERES SABER?!",
					new[]
					{
						"YES!  (¡SÍ!)",
						"Nah, olvídalo...",
						"¡Cruza para decírmelo en la cara!  (Pelea)"
					},
					ElegirPaso2,
					CancelarDialogo
				);
				break;

			case 3:
				ReproducirVozNpc("04_fuck_you_npc");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"FUCK YOU!",
					"¡VETE A LA MIERDA!",
					new[]
					{
						"FUCK YOU!  (¡VETE TÚ A LA MIERDA!)",
						"Qué grosero... me voy",
						"¡Ahora sí te parto la cara!  (Pelea Kung Fu)"
					},
					ElegirPaso3,
					CancelarDialogo
				);
				break;

			case 4:
				ReproducirVozNpc("05_whats_your_name_1");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"FUCK YOU! ... WHAT'S YOUR NAME?!",
					"¡VETE A LA MIERDA! ... ¡¿CÓMO TE LLAMAS?!",
					new[]
					{
						"WHAT?!  (¡¿QUÉ?!)",
						"TONY!  (¡TONY!)",
						"¡Me llamo Kung Fu!  (Pelea)"
					},
					ElegirPaso4,
					CancelarDialogo
				);
				break;

			case 5:
				ReproducirVozNpc("06_whats_your_name_2");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"WHAT'S YOUR NAME?!",
					"¡¿CÓMO TE LLAMAS?!",
					new[]
					{
						"TONY!  (¡TONY!)",
						"Ninguno, chau",
						"¡Ven a averiguarlo aquí!  (Pelea)"
					},
					ElegirPaso5,
					CancelarDialogo
				);
				break;

			case 6:
				ReproducirVozNpc("07_fuck_you_tony");
				_ui.MostrarPaso(
					"DESCONOCIDO",
					"FUCK YOU, TONY!",
					"¡VETE A LA MIERDA, TONY!",
					new[]
					{
						"FUCK YOU! WHAT'S YOUR NAME?!  (¡VETE TÚ! ¡¿CÓMO TE LLAMAS?!)",
						"Bueno ya, me voy a comer a Minas Grill",
						"¡Baja para acá!  (Pelea Kung Fu)"
					},
					ElegirPaso6,
					CancelarDialogo
				);
				break;

			case 7:
				ReproducirVozNpc("09_ezekiel");
				_ui.MostrarPaso(
					"EZEKIEL",
					"EZEKIEL!",
					"¡EZEQUIEL!",
					new[]
					{
						"EZEKIEL?! THAT NAME FUCKING SUCKS!  (¡ESE NOMBRE ES UNA MIERDA!)",
						"Bonito nombre, pana. Suerte.",
						"¡Te voy a noquear, Ezekiel!  (Pelea Kung Fu)"
					},
					ElegirPaso7,
					CancelarDialogo
				);
				break;

			case 8:
				ReproducirVozNpc("10_guess_last_night");
				_ui.MostrarPaso(
					"EZEKIEL",
					"HEY! GUESS WHAT I DID LAST NIGHT!",
					"¡OYE! ¡ADIVINA QUÉ HICE ANOCHE!",
					new[]
					{
						"DON'T YOU FUCKING BRING MY MOTHER INTO THIS!  (¡NO METAS A MI MAMÁ EN ESTO!)",
						"No quiero saber...",
						"¡No te metas con mi mamá!  (Pelea Kung Fu)"
					},
					ElegirPaso8,
					CancelarDialogo
				);
				break;

			case 9:
				ReproducirVozNpc("11_built_fire");
				_ui.MostrarSubtituloSolo("EZEKIEL", "I BUILT THAT FIRE OVER THERE!", "¡PRENDÍ ESE FUEGO DE ALLÁ!");
				ProgramarDespues(2.2f, () =>
				{
					ReproducirVozNpc("12_mother_finale");
					_ui.MostrarPaso(
						"EZEKIEL",
						"AND THEN I FUCKED YOUR MOTHER NEXT TO IT! — FUCK YOU!",
						"¡Y LUEGO ME TIRÉ A TU MAMÁ AL LADO! — ¡VETE A LA MIERDA!",
						new[]
						{
							"FUCK YOU!!  (¡CRUZA Y PELEA KUNG FU!)",
							"Reírse e irse a Minas Grill",
							"¡AHORA SÍ SE ARMÓ!  (Pelea Kung Fu)"
						},
						(idx) =>
						{
							if (idx == 1) CancelarDialogo();
							else IniciarPeleaKungFu();
						},
						CancelarDialogo
					);
				});
				break;
		}
	}

	private void ElegirPaso0(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_jugador?.EnfocarObjetivoDialogo(GlobalPosition + Vector3.Up * 1.45f);
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "HELLO?!", "¿ALÓ?!");
		ProgramarDespues(ReproducirVozJugador("p_hello") + 0.15f, () => AbrirPasoDialogo(1));
	}

	private void ElegirPaso1(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "WHAT?!", "¡¿QUÉ?!");
		ProgramarDespues(ReproducirVozJugador("p_what") + 0.15f, () => AbrirPasoDialogo(2));
	}

	private void ElegirPaso2(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "YES!", "¡SÍ!");
		ProgramarDespues(ReproducirVozJugador("p_yes") + 0.15f, () => AbrirPasoDialogo(3));
	}

	private void ElegirPaso3(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "FUCK YOU!", "¡VETE TÚ A LA MIERDA!");
		ProgramarDespues(ReproducirVozJugador("p_fuck_you") + 0.15f, () => AbrirPasoDialogo(4));
	}

	private void ElegirPaso4(int i)
	{
		if (i == 2) { IniciarPeleaKungFu(); return; }
		if (i == 1)
		{
			_ui.MostrarSubtituloSolo("TÚ (TONY)", "TONY!", "¡TONY!");
			ProgramarDespues(ReproducirVozJugador("p_tony") + 0.15f, () => AbrirPasoDialogo(6));
			return;
		}
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "WHAT?!", "¡¿QUÉ?!");
		ProgramarDespues(ReproducirVozJugador("p_what") + 0.15f, () => AbrirPasoDialogo(5));
	}

	private void ElegirPaso5(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "TONY!", "¡TONY!");
		ProgramarDespues(ReproducirVozJugador("p_tony") + 0.15f, () => AbrirPasoDialogo(6));
	}

	private void ElegirPaso6(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "FUCK YOU! WHAT'S YOUR NAME?!", "¡VETE TÚ! ¡¿CÓMO TE LLAMAS?!");
		ProgramarDespues(ReproducirVozJugador("p_fu_whats_name") + 0.15f, () =>
		{
			ReproducirVozNpc("08_what_ezekiel");
			_ui.MostrarSubtituloSolo("EZEKIEL", "WHAT?!", "¡¿QUÉ?!");
			ProgramarDespues(1.05f, () =>
			{
				_ui.MostrarSubtituloSolo("TÚ (TONY)", "WHAT'S YOUR NAME?!", "¡¿CÓMO TE LLAMAS?!");
				ProgramarDespues(ReproducirVozJugador("p_whats_name_2") + 0.15f, () => AbrirPasoDialogo(7));
			});
		});
	}

	private void ElegirPaso7(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "EZEKIEL?! THAT NAME FUCKING SUCKS!", "¡¿EZEQUIEL?! ¡ESE NOMBRE ES UNA MIERDA!");
		ProgramarDespues(ReproducirVozJugador("p_ezekiel_sucks") + 0.2f, () => AbrirPasoDialogo(8));
	}

	private void ElegirPaso8(int i)
	{
		if (i == 1) { CancelarDialogo(); return; }
		if (i == 2) { IniciarPeleaKungFu(); return; }
		_ui.MostrarSubtituloSolo("TÚ (TONY)", "DON'T YOU FUCKING BRING MY MOTHER INTO THIS!", "¡NO METAS A MI MAMÁ EN ESTO!");
		ProgramarDespues(ReproducirVozJugador("p_dont_bring_mother") + 0.2f, () => AbrirPasoDialogo(9));
	}

	private void CancelarDialogo()
	{
		_accionPendiente = null;
		_timerRespuestaPendiente = 0.0f;
		CorridorDialogoActivo = false;
		_jugador?.LimpiarEnfoqueDialogo();
		if (DialogoMemeUi.EstaAbiertoGlobal) _ui?.Cerrar(invocarCallback: false);
		if (_noqueadoDefinitivo) return;
		_estado = EstadoMeme.Esperando;
		_cooldownReinicio = 45.0f;
		ReproducirVozNpc("04_fuck_you_npc");
		_rig?.ReproducirAccionKungFu("kf_taunt", 1.8f);
	}

	/// <summary>
	/// Verifica línea de visión 100% despejada al aire libre entre Ezekiel y el jugador (sin paredes, columnas ni carros en medio).
	/// </summary>
	private bool TieneLineaVisualDespejada()
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null || _jugador == null || !IsInstanceValid(_jugador)) return false;
		var excl = new Godot.Collections.Array<Rid> { GetRid(), _jugador.GetRid() };
		foreach (float h in new[] { 1.55f, 1.05f })
		{
			Vector3 a = GlobalPosition + Vector3.Up * h;
			Vector3 b = _jugador.GlobalPosition + Vector3.Up * h;
			var rq = PhysicsRayQueryParameters3D.Create(a, b);
			rq.CollisionMask = uint.MaxValue;
			rq.Exclude = excl;
			var hit = space.IntersectRay(rq);
			if (hit.Count > 0) return false;
		}
		return true;
	}

	/// <summary>
	/// Durante el diálogo, despeja únicamente el pasillo visual ENTRE Ezekiel y el jugador
	/// desplazando a los lados a cualquier peatón o vehículo que hubiera quedado atravesado en medio.
	/// </summary>
	private void DespejarEntreEzekielYJugador()
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null || _jugador == null || !IsInstanceValid(_jugador)) return;

		Vector3 a = GlobalPosition;
		Vector3 b = _jugador.GlobalPosition;
		Vector2 a2 = new Vector2(a.X, a.Z);
		Vector2 b2 = new Vector2(b.X, b.Z);
		Vector2 seg = b2 - a2;
		float segLen = seg.Length();
		if (segLen < 2.2f) return;
		Vector2 dir = seg / segLen;
		Vector2 perp = new Vector2(-dir.Y, dir.X);

		Vector3 mid = (a + b) * 0.5f + Vector3.Up * 1.15f;
		var q = new PhysicsShapeQueryParameters3D
		{
			Shape = new BoxShape3D { Size = new Vector3(4.6f, 2.6f, Mathf.Max(1.0f, segLen - 1.6f)) },
			Transform = new Transform3D(Basis.LookingAt(new Vector3(dir.X, 0.0f, dir.Y), Vector3.Up), mid),
			CollideWithBodies = true,
			CollideWithAreas = false,
			CollisionMask = uint.MaxValue,
			Exclude = new Godot.Collections.Array<Rid> { GetRid(), _jugador.GetRid() }
		};
		var hits = space.IntersectShape(q, 16);
		foreach (var d in hits)
		{
			if (!d.ContainsKey("collider")) continue;
			var col = d["collider"].AsGodotObject();
			if (col is VehiculoUrbano veh && !veh.OcupadoPorJugador && !veh.Destruido)
			{
				Vector2 vp = new Vector2(veh.GlobalPosition.X, veh.GlobalPosition.Z);
				float side = (vp - a2).Dot(perp) >= 0.0f ? 1.0f : -1.0f;
				Vector3 off = new Vector3(perp.X * side * 6.5f, 0.0f, perp.Y * side * 6.5f);
				veh.GlobalPosition += off;
				veh.LinearVelocity = Vector3.Zero;
			}
			else if (col is CharacterBody3D npc && (npc is CivilPanico || npc is MinasGrillNpc || npc is EnemigoIA))
			{
				Vector2 np = new Vector2(npc.GlobalPosition.X, npc.GlobalPosition.Z);
				float side = (np - a2).Dot(perp) >= 0.0f ? 1.0f : -1.0f;
				npc.GlobalPosition += new Vector3(perp.X * side * 3.8f, 0.0f, perp.Y * side * 3.8f);
			}
		}
	}

	public override void _ExitTree()
	{
		CorridorDialogoActivo = false;
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		if (_jugador == null || !IsInstanceValid(_jugador)) return;

		if (_timerRespuestaPendiente > 0.0f)
		{
			_timerRespuestaPendiente -= dt;
			if (_timerRespuestaPendiente <= 0.0f)
			{
				var acc = _accionPendiente;
				_accionPendiente = null;
				acc?.Invoke();
			}
		}

		if (_cooldownReinicio > 0.0f) _cooldownReinicio = Mathf.Max(0.0f, _cooldownReinicio - dt);
		if (_cooldownGolpeNpc > 0.0f) _cooldownGolpeNpc = Mathf.Max(0.0f, _cooldownGolpeNpc - dt);
		if (_staggerTimer > 0.0f) _staggerTimer = Mathf.Max(0.0f, _staggerTimer - dt);

		if (_estado == EstadoMeme.Noqueado || _noqueadoDefinitivo)
		{
			// Una vez noqueado, permanece derrotado y jamás vuelve a interrumpir con el diálogo
			CorridorDialogoActivo = false;
			if (!IsOnFloor())
			{
				Velocity += Vector3.Down * 18.0f * dt;
				MoveAndSlide();
			}
			return;
		}

		Vector3 deltaJug = _jugador.GlobalPosition - GlobalPosition;
		Vector2 deltaXZ = new Vector2(deltaJug.X, deltaJug.Z);
		float dist = deltaXZ.Length();

		// Optimización FPS (PC/Android): LOD por distancia y hibernación del rig cuando el jugador está lejos de Minas Grill
		if (_estado == EstadoMeme.Esperando && dist > 78.0f)
		{
			if (_rig != null && _rig.Visible) _rig.Visible = false;
			if (_etiqueta != null && _etiqueta.Visible) _etiqueta.Visible = false;
			return;
		}
		if (_rig != null)
		{
			if (!_rig.Visible) _rig.Visible = true;
			_rig.EstablecerLodDistancia(dist);
		}
		if (_etiqueta != null && !_etiqueta.Visible) _etiqueta.Visible = true;

		// Gravedad
		if (!IsOnFloor()) Velocity += Vector3.Down * 18.0f * dt;

		if (_estado == EstadoMeme.Esperando)
		{
			Velocity = new Vector3(Mathf.MoveToward(Velocity.X, 0.0f, dt * 12.0f), Velocity.Y, Mathf.MoveToward(Velocity.Z, 0.0f, dt * 12.0f));
			MoveAndSlide();

			if (dist < 38.0f && deltaXZ.LengthSquared() > 0.1f)
			{
				float yaw = Mathf.Atan2(-deltaXZ.X, -deltaXZ.Y);
				Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, dt * 6.0f), 0.0f);
			}
			_rig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, 0.0f, false);

			// Solo grita cuando el jugador está al aire libre con línea de visión 100% despejada (jamás dentro de Minas Grill ni detrás de muros/carros!)
			if (_cooldownReinicio <= 0.0f && dist <= 27.0f && dist >= 4.0f &&
				!_jugador.EstaMuerto && !_jugador.EnVehiculo && !_jugador.EnModoDron && !_jugador.EnAsiento &&
				!_jugador.ChatAbierto && !_jugador.ControlTvAbierto && !DialogoMemeUi.EstaAbiertoGlobal &&
				TieneLineaVisualDespejada())
			{
				AbrirPasoDialogo(0);
			}
		}
		else if (_estado == EstadoMeme.Dialogo)
		{
			CorridorDialogoActivo = true;
			PuntoDialogoA = GlobalPosition;
			PuntoDialogoB = _jugador.GlobalPosition;
			DespejarEntreEzekielYJugador();
			Velocity = new Vector3(0.0f, Velocity.Y, 0.0f);
			MoveAndSlide();
			if (deltaXZ.LengthSquared() > 0.1f)
			{
				float yaw = Mathf.Atan2(-deltaXZ.X, -deltaXZ.Y);
				Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, dt * 8.0f), 0.0f);
			}
			_rig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, 0.0f, false);
			if (dist > 48.0f || _jugador.EstaMuerto)
			{
				_jugador?.LimpiarEnfoqueDialogo();
				_ui?.Cerrar(invocarCallback: false);
				CancelarDialogo();
			}
		}
		else if (_estado == EstadoMeme.PeleandoKungFu)
		{
			if (_jugador.EstaMuerto || dist > 65.0f)
			{
				_estado = EstadoMeme.Esperando;
				_hp = HpMax;
				_cooldownReinicio = 25.0f;
				GlobalPosition = _posAceraBase;
				_rig?.EstablecerModoKungFu(false);
				_rig?.EstablecerModoCasual(true);
				ActualizarEtiquetaHp();
				return;
			}

			if (deltaXZ.LengthSquared() > 0.05f)
			{
				float yaw = Mathf.Atan2(-deltaXZ.X, -deltaXZ.Y);
				Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, yaw, dt * 10.0f), 0.0f);
			}

			if (_grabbedTimer > 0.0f)
			{
				_grabbedTimer = Mathf.Max(0.0f, _grabbedTimer - dt);
				Velocity = Vector3.Zero;
				_rig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, 0.0f, false);
				return;
			}

			if (_staggerTimer > 0.0f)
			{
				Velocity = new Vector3(Mathf.MoveToward(Velocity.X, 0.0f, dt * 9.0f), Velocity.Y, Mathf.MoveToward(Velocity.Z, 0.0f, dt * 9.0f));
				MoveAndSlide();
				_rig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, 0.0f, false);
				return;
			}

			if (dist > 1.85f)
			{
				Vector3 dir = new Vector3(deltaXZ.X, 0.0f, deltaXZ.Y).Normalized();
				float vel = dist > 6.0f ? 6.2f : 4.2f;
				Vector3 posAntes = GlobalPosition;
				Velocity = new Vector3(dir.X * vel, Velocity.Y, dir.Z * vel);
				MoveAndSlide();
				Vector3 avance = GlobalPosition - posAntes;
				avance.Y = 0.0f;
				float esperado = vel * dt;
				if (IsOnFloor() && esperado > 0.004f && avance.Length() < esperado * 0.35f)
				{
					if (!IntentarSubirAcera(dir, Mathf.Max(0.45f, vel * dt * 2.5f)) && Velocity.Y <= 0.1f)
					{
						Velocity = new Vector3(dir.X * vel, 3.2f, dir.Z * vel);
					}
				}
				_rig?.ActualizarMovimiento(new Vector2(0.0f, dist > 6.0f ? 0.95f : 0.55f), IsOnFloor(), false, false, 0.0f, false);
			}
			else
			{
				Velocity = new Vector3(0.0f, Velocity.Y, 0.0f);
				MoveAndSlide();
				_rig?.ActualizarMovimiento(Vector2.Zero, IsOnFloor(), false, false, 0.0f, false);

				if (_cooldownGolpeNpc <= 0.0f)
				{
					int paso = _comboNpc % 6;
					(string anim, float dur, float spd, bool pesado) golpe = paso switch
					{
						0 => ("ma_atk_p_1", 0.44f, 1.15f, false),
						1 => ("ma_atk_p_2", 0.54f, 1.18f, false),
						2 => ("ma_atk_p_3", 0.62f, 1.18f, true),
						3 => ("ma_atk_k_1", 0.72f, 1.24f, false),
						4 => ("ma_atk_k_2", 0.74f, 1.22f, true),
						_ => ("ma_atk_k_3", 1.00f, 1.42f, true)
					};
					_comboNpc++;
					_cooldownGolpeNpc = golpe.pesado ? 1.15f : 0.72f;
					_rig?.ReproducirAccionKungFu(golpe.anim, golpe.dur, golpe.spd);
					_jugador.RecibirDano(golpe.pesado ? 14.0f : 8.0f, GlobalPosition);
				}
			}
		}
	}

	private bool IntentarSubirAcera(Vector3 dirHoriz, float paso)
	{
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null || dirHoriz.LengthSquared() < 0.01f) return false;
		Vector3 probe = GlobalPosition + dirHoriz * paso;
		var q = PhysicsRayQueryParameters3D.Create(probe + Vector3.Up * 0.55f, probe - Vector3.Up * 0.12f);
		q.CollisionMask = 1;
		q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
		var hit = space.IntersectRay(q);
		if (hit.Count == 0) return false;
		float deltaY = hit["position"].AsVector3().Y - GlobalPosition.Y;
		if (deltaY < 0.04f || deltaY > 0.48f) return false;

		Transform3D xfUp = GlobalTransform;
		xfUp.Origin += Vector3.Up * (deltaY + 0.04f);
		if (TestMove(xfUp, dirHoriz * (paso * 0.85f))) return false;
		GlobalPosition = xfUp.Origin + dirHoriz * (paso * 0.45f);
		return true;
	}
}

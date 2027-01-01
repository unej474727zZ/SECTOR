using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Director de combate táctico en La Coromoto: oleadas progresivas, spawn en calles reales,
/// trazadoras de balas, botiquines/munición, bajas por explosión/derrumbe y modo Sandbox.
/// </summary>
public partial class GestorCombate : Node3D
{
	public int OleadaActual { get; private set; } = 1;
	public int EnemigosPendientesSpawn { get; private set; } = 0;
	public int BajasTotales { get; private set; } = 0;
	public int Puntos { get; private set; } = 0;
	public bool CaosDesatado { get; private set; } = false;
	public bool CombateActivo { get; set; } = false;
	public string MensajeAlerta { get; private set; } = "La Coromoto en calma — El caos solo se desata cuando tú lo decidas";
	public float TiempoMensajeAlerta { get; private set; } = 3.2f;

	// Recursos compartidos ultra-livianos para NPCs y VFX
	public BoxMesh MallaCaja { get; private set; }
	public StandardMaterial3D MatEnemigoUniforme { get; private set; }
	public StandardMaterial3D MatEnemigoPesado { get; private set; }
	public StandardMaterial3D MatPantalon { get; private set; }
	public StandardMaterial3D MatCascoAsalto { get; private set; }
	public StandardMaterial3D MatCascoPesado { get; private set; }
	public StandardMaterial3D MatCascoBandoB { get; private set; }
	public StandardMaterial3D MatVisor { get; private set; }
	public StandardMaterial3D MatArmaEnemiga { get; private set; }
	public StandardMaterial3D MatFlashDisparo { get; private set; }
	public StandardMaterial3D MatBarraHp { get; private set; }
	public StandardMaterial3D MatCuerpoNpcBatch { get; private set; }
	private readonly Dictionary<int, ArrayMesh> _cacheMallaNpc = new();
	private bool _esMovil = false;

	private StandardMaterial3D _matTrazadoraEnemiga;
	private StandardMaterial3D _matTrazadoraJugador;
	private StandardMaterial3D _matBotiquin;
	private StandardMaterial3D _matMunicion;

	private Mundo _mundo;
	public Mundo MundoActual => _mundo;
	private Jugador _jugador;
	public Jugador JugadorPrincipal => _jugador;
	private GestorDestruccion _gestorDest;

	private readonly List<EnemigoIA> _enemigos = new();
	private readonly List<TrazadoraInfo> _trazadoras = new();
	private readonly List<PickupInfo> _pickups = new();
	private List<Vector3> _puntosCalles = new();

	private float _temporizadorOleada = 3.2f;
	private float _temporizadorSpawn = 0.0f;
	private float _temporizadorSniper = 2.5f;
	private float _cooldownAlertaCalle = 0.0f;
	private const int MaxEnemigosSimultaneos = 10;
	private const int MaxSnipersAzotea = 3;
	private readonly Queue<int> _ultimasAzoteasSniper = new();
	private readonly Random _rngSnipers = new Random(Guid.NewGuid().GetHashCode() ^ (int)(Time.GetTicksUsec() & 0x7FFFFFFF));

	private sealed class TrazadoraInfo
	{
		public MeshInstance3D Nodo;
		public float Vida;
	}

	private sealed class PickupInfo
	{
		public MeshInstance3D Nodo;
		public Vector3 PosBase;
		public bool EsBotiquin;
		public int ArmaBotinIdx = -1;
		public int DolaresBotin = 0;
		public float Edad;
	}

	public int EnemigosVivosCount
	{
		get
		{
			int c = 0;
			foreach (var e in _enemigos)
			{
				if (e != null && IsInstanceValid(e) && !e.Muerto) c++;
			}
			return c;
		}
	}

	public IReadOnlyList<EnemigoIA> ObtenerEnemigosVivos() => _enemigos;

	public void Inicializar(Mundo mundo, Jugador jugador, GestorDestruccion gestorDest)
	{
		_mundo = mundo;
		_jugador = jugador;
		_gestorDest = gestorDest;
		_esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		Name = "GestorCombate";

		_puntosCalles = mundo.ObtenerPuntosSpawnCalles();
		InicializarRecursos();
	}

	private void InicializarRecursos()
	{
		MallaCaja = new BoxMesh { Size = Vector3.One };
		MatCuerpoNpcBatch = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.78f, Metallic = 0.08f };
		MatEnemigoUniforme = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.21f, 0.24f), Roughness = 0.85f };
		MatEnemigoPesado = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.14f, 0.14f), Roughness = 0.72f, Metallic = 0.25f };
		MatPantalon = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.14f, 0.16f), Roughness = 0.90f };
		MatCascoAsalto = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.16f, 0.14f), Roughness = 0.50f };
		MatCascoPesado = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.56f, 0.10f), Roughness = 0.42f, Metallic = 0.30f };
		MatCascoBandoB = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.62f, 0.96f), Roughness = 0.46f };
		MatVisor = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.92f, 0.30f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		MatArmaEnemiga = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.45f, Metallic = 0.50f };
		MatFlashDisparo = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.78f, 0.20f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		MatBarraHp = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.22f, 0.18f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

		_matTrazadoraEnemiga = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.40f, 0.12f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matTrazadoraJugador = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.92f, 0.48f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matBotiquin = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.94f, 0.42f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_matMunicion = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.78f, 0.16f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
	}

	/// <summary>
	/// Fusiona las 6-7 cajas estáticas del cuerpo de un NPC en 1 solo ArrayMesh con VertexColor (1 draw call por NPC en vez de 7).
	/// </summary>
	public ArrayMesh ObtenerMallaCuerpoNpc(int bando, bool pesado, bool sniper)
	{
		int key = (bando << 2) | (pesado ? 2 : 0) | (sniper ? 1 : 0);
		if (_cacheMallaNpc.TryGetValue(key, out var cached)) return cached;

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		static void AgregarCaja(SurfaceTool s, Vector3 pos, Vector3 sz, Color col)
		{
			Vector3 h = sz * 0.5f;
			Vector3[] p =
			{
				pos + new Vector3(-h.X, -h.Y,  h.Z), pos + new Vector3( h.X, -h.Y,  h.Z),
				pos + new Vector3( h.X,  h.Y,  h.Z), pos + new Vector3(-h.X,  h.Y,  h.Z),
				pos + new Vector3(-h.X, -h.Y, -h.Z), pos + new Vector3( h.X, -h.Y, -h.Z),
				pos + new Vector3( h.X,  h.Y, -h.Z), pos + new Vector3(-h.X,  h.Y, -h.Z)
			};
			void Quad(int a, int b, int c, int d, Vector3 n)
			{
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[a]);
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[b]);
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[c]);
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[a]);
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[c]);
				s.SetNormal(n); s.SetColor(col); s.AddVertex(p[d]);
			}
			Quad(0, 1, 2, 3, Vector3.Back);
			Quad(5, 4, 7, 6, Vector3.Forward);
			Quad(4, 0, 3, 7, Vector3.Left);
			Quad(1, 5, 6, 2, Vector3.Right);
			Quad(3, 2, 6, 7, Vector3.Up);
			Quad(4, 5, 1, 0, Vector3.Down);
		}

		Color colPantalon = new Color(0.12f, 0.14f, 0.16f);
		Color colArmadura = pesado ? new Color(0.28f, 0.14f, 0.14f) : new Color(0.18f, 0.21f, 0.24f);
		Color colCasco = bando == 0
			? (pesado ? new Color(0.95f, 0.56f, 0.10f) : new Color(0.84f, 0.16f, 0.14f))
			: new Color(0.18f, 0.62f, 0.96f);
		Color colVisor = new Color(1.0f, 0.92f, 0.30f);
		Color colArma = new Color(0.12f, 0.12f, 0.13f);

		AgregarCaja(st, new Vector3(-0.14f, 0.36f, 0), new Vector3(0.20f, 0.72f, 0.22f), colPantalon);
		AgregarCaja(st, new Vector3( 0.14f, 0.36f, 0), new Vector3(0.20f, 0.72f, 0.22f), colPantalon);
		AgregarCaja(st, new Vector3(0, 1.04f, 0), new Vector3(0.54f, 0.68f, 0.30f), colArmadura);
		AgregarCaja(st, new Vector3(0, 1.56f, 0), new Vector3(0.32f, 0.32f, 0.32f), colCasco);
		AgregarCaja(st, new Vector3(0, 1.57f, -0.15f), new Vector3(0.26f, 0.10f, 0.06f), colVisor);

		float largoRifle = sniper ? 1.18f : 0.72f;
		AgregarCaja(st, new Vector3(0.26f, 1.14f, -0.34f - (sniper ? 0.18f : 0.0f)), new Vector3(0.08f, 0.10f, largoRifle), colArma);
		if (sniper)
		{
			AgregarCaja(st, new Vector3(0.26f, 1.24f, -0.32f), new Vector3(0.06f, 0.06f, 0.34f), colArma);
		}

		var mesh = st.Commit();
		_cacheMallaNpc[key] = mesh;
		return mesh;
	}

	public void DesatarCaos(string motivo = null)
	{
		if (_jugador != null && _jugador.EnModoAr) return;
		if (CaosDesatado) return;
		CaosDesatado = true;
		CombateActivo = true;
		MostrarAlerta("⚠ ¡CAOS DESATADO EN LA COROMOTO! Hostiles y blindados activados", 3.4f);
	}

	public void LimpiarEnemigosMundoAbiertoParaAr()
	{
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var e = _enemigos[i];
			if (e != null && IsInstanceValid(e)) e.QueueFree();
		}
		_enemigos.Clear();
	}

	public void AlternarCombate()
	{
		CombateActivo = !CombateActivo;
		if (CombateActivo) CaosDesatado = true;
		MostrarAlerta(CombateActivo ? "⚠ CAOS / COMBATE ACTIVADO" : "COMBATE EN PAUSA (Pulsa K para reanudar)", 2.8f);
	}

	public void ReiniciarOleadaActualTrasMuerte(bool mostrarAlerta = true)
	{
		// Limpiamos enemigos demasiado pegados al spawn del jugador para un respawn justo
		if (_jugador == null) return;
		Vector3 posJ = _jugador.GlobalPosition;
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var e = _enemigos[i];
			if (e == null || !IsInstanceValid(e) || e.Muerto)
			{
				_enemigos.RemoveAt(i);
				continue;
			}
			if (e.GlobalPosition.DistanceTo(posJ) < 28.0f)
			{
				e.QueueFree();
				_enemigos.RemoveAt(i);
				EnemigosPendientesSpawn++;
			}
		}
		if (mostrarAlerta)
		{
			MostrarAlerta($"REAPARECISTE EN ZONA ALEATORIA — OLEADA {Math.Max(1, OleadaActual)}", 3.0f);
		}
	}

	public void MostrarAlerta(string texto, float duracion = 3.2f)
	{
		MensajeAlerta = texto;
		TiempoMensajeAlerta = duracion;
	}

	public void AgregarPuntos(int pts)
	{
		Puntos += pts;
		if (pts > 0)
		{
			Sector5SaveManager.GanarDolares(pts, guardar: false);
		}
	}

	private int ContarSnipersVivos()
	{
		int c = 0;
		foreach (var e in _enemigos)
		{
			if (e != null && IsInstanceValid(e) && !e.Muerto && e.EsSniper) c++;
		}
		return c;
	}

	public void AplicarExplosionAEnemigos(Vector3 centro, float radio, float danoMax, float impulso)
	{
		float rSq = (radio + 1.5f) * (radio + 1.5f);
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var e = _enemigos[i];
			if (e == null || !IsInstanceValid(e) || e.Muerto) continue;

			Vector3 delta = (e.GlobalPosition + Vector3.Up * 1.0f) - centro;
			float dSq = delta.LengthSquared();
			if (dSq > rSq) continue;

			float dist = Mathf.Sqrt(dSq);
			float falloff = Mathf.Clamp(1.0f - (dist / (radio + 1.5f)), 0.0f, 1.0f);
			float dano = danoMax * (0.35f + 0.65f * falloff);
			Vector3 dir = dist > 0.1f ? (delta / dist) : Vector3.Up;
			e.RecibirDano(dano, centro, (dir + Vector3.Up * 0.6f).Normalized() * impulso, esExplosion: true);
		}
	}

	public void AplicarDerrumbeAEnemigos(Vector3 centroEdificio, float radio)
	{
		AplicarExplosionAEnemigos(centroEdificio, radio, 250.0f, 10.0f);
	}

	public Vector3 ObtenerPuntoCalleAleatorio(Vector3 cercaDe, float radioMax = 140.0f)
	{
		if (_puntosCalles == null || _puntosCalles.Count == 0) return cercaDe;
		for (int i = 0; i < 20; i++)
		{
			Vector3 cand = _puntosCalles[(int)(GD.Randi() % (uint)_puntosCalles.Count)];
			float d = cand.DistanceTo(cercaDe);
			if (d >= 18.0f && d <= radioMax) return cand;
		}
		return _puntosCalles[(int)(GD.Randi() % (uint)_puntosCalles.Count)];
	}

	public EnemigoIA BuscarObjetivoNpcRival(EnemigoIA solicitante, float rangoMax)
	{
		EnemigoIA mejor = null;
		float mejorDSq = rangoMax * rangoMax;
		Vector3 pos = solicitante.GlobalPosition;
		foreach (var otro in _enemigos)
		{
			if (otro == null || otro == solicitante || !IsInstanceValid(otro) || otro.Muerto) continue;
			if (otro.Bando == solicitante.Bando) continue;
			float dSq = pos.DistanceSquaredTo(otro.GlobalPosition);
			if (dSq < mejorDSq)
			{
				mejorDSq = dSq;
				mejor = otro;
			}
		}
		return mejor;
	}

	public void NotificarMuerteEnemigo(EnemigoIA enemigo, Vector3 pos, bool headshot, bool porExplosion, bool matadoPorJugador = true)
	{
		if (matadoPorJugador)
		{
			BajasTotales++;
			Sector5SaveManager.Datos.BajasTotales++;
			int pagoUsd = enemigo.EsSniper ? 350 : (enemigo.EsPesado ? 250 : 120);
			if (headshot) pagoUsd += 50;
			if (porExplosion) pagoUsd += 40;
			Puntos += pagoUsd;
			Sector5SaveManager.GanarDolares(pagoUsd, guardar: true);

			_gestorDest?.Audio?.ReproducirBaja(headshot || enemigo.EsSniper);
			_jugador?.MostrarConfirmacionImpacto(true);

			string razon = enemigo.EsSniper
				? "¡SNIPER DE AZOTEA ABATIDO!"
				: (headshot ? "¡HEADSHOT!" : (porExplosion ? "¡BAJA EXPLOSIVA!" : "HOSTIL ELIMINADO"));
			MostrarAlerta($"{razon} (+${pagoUsd:N0})", 1.9f);
		}

		// En Mundo Abierto, todo enemigo abatido deja caer su botín real (su arma + dinero + botiquín/suministros)
		int armaEnemigo = enemigo.EsSniper
			? (int)Jugador.ArmaTipo.Sniper50Cal
			: (enemigo.EsPesado ? (int)Jugador.ArmaTipo.DualSmgs : (int)Jugador.ArmaTipo.M16A2);
		int efectivoBotin = enemigo.EsSniper ? 140 : (enemigo.EsPesado ? 110 : 65);
		if (matadoPorJugador && _jugador != null && _jugador.EnMundoAbiertoEconomia)
		{
			bool esBotiquin = (_jugador.Salud < 55.0f) && (GD.Randf() < 0.45f);
			SpawnPickup(pos + new Vector3(0, 0.55f, 0), esBotiquin, armaEnemigo, efectivoBotin);
		}
		else if (GD.Randf() < 0.45f)
		{
			bool esBotiquin = (_jugador != null && _jugador.Salud < 65.0f) ? (GD.Randf() < 0.65f) : (GD.Randf() < 0.35f);
			SpawnPickup(pos + new Vector3(0, 0.55f, 0), esBotiquin, armaEnemigo, efectivoBotin);
		}
	}

	public void NotificarBajaAvatarRemoto(int armaRemotaIdx, Vector3 pos)
	{
		if (_jugador == null || !_jugador.EnMundoAbiertoEconomia) return;
		int armaDrop = Mathf.Clamp(armaRemotaIdx, 0, 18);
		SpawnPickup(pos + new Vector3(0, 0.55f, 0), esBotiquin: false, armaBotinIdx: armaDrop, dolaresBotin: 220);
	}

	private void SpawnPickup(Vector3 pos, bool esBotiquin, int armaBotinIdx = -1, int dolaresBotin = 50)
	{
		if (_pickups.Count >= 14)
		{
			var viejo = _pickups[0];
			if (viejo.Nodo != null && IsInstanceValid(viejo.Nodo)) viejo.Nodo.QueueFree();
			_pickups.RemoveAt(0);
		}

		var nodo = new MeshInstance3D
		{
			Mesh = MallaCaja,
			Position = pos,
			Scale = esBotiquin ? new Vector3(0.45f, 0.30f, 0.45f) : new Vector3(0.55f, 0.34f, 0.38f),
			MaterialOverride = esBotiquin ? _matBotiquin : _matMunicion
		};
		AddChild(nodo);
		_pickups.Add(new PickupInfo
		{
			Nodo = nodo,
			PosBase = pos,
			EsBotiquin = esBotiquin,
			ArmaBotinIdx = armaBotinIdx,
			DolaresBotin = dolaresBotin,
			Edad = 0.0f
		});
	}

	private readonly Stack<MeshInstance3D> _poolTrazadorasLibres = new();

	public void CrearTrazadora(Vector3 origen, Vector3 destino, bool esEnemiga)
	{
		float largo = origen.DistanceTo(destino);
		if (largo < 0.4f) return;

		MeshInstance3D nodo = null;
		if (_trazadoras.Count >= 24)
		{
			var v0 = _trazadoras[0];
			_trazadoras.RemoveAt(0);
			if (v0.Nodo != null && IsInstanceValid(v0.Nodo)) nodo = v0.Nodo;
		}
		else
		{
			while (_poolTrazadorasLibres.Count > 0)
			{
				var cand = _poolTrazadorasLibres.Pop();
				if (cand != null && IsInstanceValid(cand)) { nodo = cand; break; }
			}
		}

		float largoVis = Mathf.Min(largo, 85.0f);
		Vector3 dir = (destino - origen).Normalized();
		Vector3 mid = origen + dir * (largoVis * 0.5f);
		if (nodo == null)
		{
			nodo = new MeshInstance3D
			{
				Mesh = MallaCaja,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(nodo);
		}
		nodo.MaterialOverride = esEnemiga ? _matTrazadoraEnemiga : _matTrazadoraJugador;
		nodo.Visible = true;
		Vector3 upRef = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.96f ? Vector3.Right : Vector3.Up;
		nodo.LookAtFromPosition(mid, destino, upRef);
		nodo.Scale = new Vector3(0.032f, 0.032f, largoVis);

		_trazadoras.Add(new TrazadoraInfo { Nodo = nodo, Vida = esEnemiga ? 0.085f : 0.055f });

		// Alertar al Panel Táctico VR de la moto si pasan disparos o trazadoras cerca del piloto
		if (_jugador != null && IsInstanceValid(_jugador) && _jugador.EnMoto && !_jugador.EstaMuerto)
		{
			Vector3 posJ = _jugador.GlobalPosition + Vector3.Up * 1.1f;
			if (origen.DistanceSquaredTo(posJ) > 4.5f * 4.5f)
			{
				Vector3 seg = destino - origen;
				float segLenSq = seg.LengthSquared();
				if (segLenSq > 0.01f)
				{
					float t = Mathf.Clamp((posJ - origen).Dot(seg) / segLenSq, 0.0f, 1.0f);
					Vector3 closest = origen + seg * t;
					if (closest.DistanceSquaredTo(posJ) <= 12.0f * 12.0f)
					{
						_jugador.NotificarFuegoCercanoEnMoto(origen, esEnemiga ? "FUEGO HOSTIL" : "FUEGO CERCANO");
					}
				}
			}
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (!CombateActivo || SistemaMisiones.EnModoMision || _jugador == null || _jugador.EstaMuerto || _jugador.EnModoAr) return;

		// Spawns de enemigos y snipers fuera de _PhysicsProcess para evitar tirones de Jolt CPU en móvil
		bool esIntegrada = !_esMovil && GestorGraficosMaracay.EsGpuIntegradaActual;
		int maxCalle = _esMovil ? 4 : (esIntegrada ? 4 : 8);
		int maxSnipers = _esMovil ? 1 : (esIntegrada ? 2 : MaxSnipersAzotea);
		_temporizadorSpawn -= dt;
		if (_temporizadorSpawn <= 0.0f && (_enemigos.Count - ContarSnipersVivos()) < maxCalle)
		{
			if (SpawnUnEnemigo())
			{
				_temporizadorSpawn = _esMovil ? 2.6f : 1.6f;
				return;
			}
			_temporizadorSpawn = 0.8f;
		}

		// Reciclar francotiradores que quedaron muy lejos (>265m) del jugador
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			var e = _enemigos[i];
			if (e != null && IsInstanceValid(e) && !e.Muerto && e.EsSniper &&
				e.GlobalPosition.DistanceSquaredTo(_jugador.GlobalPosition) > 265.0f * 265.0f)
			{
				_enemigos.RemoveAt(i);
				e.QueueFree();
			}
		}

		_temporizadorSniper -= dt;
		if (_temporizadorSniper <= 0.0f && ContarSnipersVivos() < maxSnipers)
		{
			_temporizadorSniper = SpawnSniperAzotea() ? 5.5f : 2.5f;
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;

		if (TiempoMensajeAlerta > 0.0f)
		{
			TiempoMensajeAlerta = Mathf.Max(0.0f, TiempoMensajeAlerta - dt);
		}
		if (_cooldownAlertaCalle > 0.0f)
		{
			_cooldownAlertaCalle = Mathf.Max(0.0f, _cooldownAlertaCalle - dt);
		}

		ActualizarTrazadoras(dt);
		ActualizarPickups(dt);

		// Limpiar referencias de enemigos eliminados
		for (int i = _enemigos.Count - 1; i >= 0; i--)
		{
			if (_enemigos[i] == null || !IsInstanceValid(_enemigos[i]) || _enemigos[i].Muerto)
			{
				_enemigos.RemoveAt(i);
			}
		}
	}

	private bool SpawnSniperAzotea()
	{
		if (_mundo == null || _jugador == null) return false;
		Vector3 posJ = _jugador.GlobalPosition;
		var azoteas = _mundo.ObtenerAzoteasAltas(posJ, 32.0f, 235.0f);
		if (azoteas.Count < 6) azoteas = _mundo.ObtenerAzoteasAltas(posJ, 24.0f, 380.0f);
		if (azoteas.Count == 0) return false;

		// Evitar repetir la misma azotea ocupada o usada recientemente
		var ocupadas = new HashSet<int>();
		foreach (var e in _enemigos)
		{
			if (e != null && IsInstanceValid(e) && !e.Muerto && e.EsSniper && e.EdificioAzoteaId >= 0)
				ocupadas.Add(e.EdificioAzoteaId);
		}
		var recientes = new HashSet<int>(_ultimasAzoteasSniper);

		// Mezcla aleatoria real (Fisher-Yates con semilla de alta entropía)
		for (int i = azoteas.Count - 1; i > 0; i--)
		{
			int j = _rngSnipers.Next(i + 1);
			(azoteas[i], azoteas[j]) = (azoteas[j], azoteas[i]);
		}

		Mundo.EdificioRegistro elegida = null;
		foreach (var cand in azoteas)
		{
			if (!ocupadas.Contains(cand.Id) && !recientes.Contains(cand.Id))
			{
				elegida = cand;
				break;
			}
		}
		if (elegida == null)
		{
			foreach (var cand in azoteas)
			{
				if (!ocupadas.Contains(cand.Id))
				{
					elegida = cand;
					break;
				}
			}
		}
		if (elegida == null) return false;

		_ultimasAzoteasSniper.Enqueue(elegida.Id);
		while (_ultimasAzoteasSniper.Count > 14) _ultimasAzoteasSniper.Dequeue();

		float radioSeg = Mathf.Clamp(Mathf.Min(elegida.MaxX - elegida.MinX, elegida.MaxZ - elegida.MinZ) * 0.30f, 1.4f, 6.8f);
		double angIni = _rngSnipers.NextDouble() * Math.PI * 2.0;
		float radIni = (float)(_rngSnipers.NextDouble() * radioSeg * 0.55);
		Vector3 posAzotea = new Vector3(
			elegida.CentroXZ.X + Mathf.Cos((float)angIni) * radIni,
			elegida.TopY + 0.02f,
			elegida.CentroXZ.Y + Mathf.Sin((float)angIni) * radIni
		);
		int bando = _rngSnipers.Next(2);

		var sn = new EnemigoIA();
		AddChild(sn);
		sn.InicializarSniperAzotea(posAzotea, elegida.Id, radioSeg, OleadaActual, _jugador, this, _gestorDest, bando);
		_enemigos.Add(sn);

		if (_cooldownAlertaCalle <= 0.01f && TiempoMensajeAlerta <= 0.2f)
		{
			string calle = _mundo.ObtenerCalleCercana(posAzotea, 45.0f);
			string lugar = !string.IsNullOrEmpty(elegida.Nombre) ? elegida.Nombre : (!string.IsNullOrEmpty(calle) ? calle : "La Coromoto");
			float dist = posJ.DistanceTo(posAzotea);
			MostrarAlerta($"⚠ SNIPER EN AZOTEA ALEATORIA ({elegida.Pisos} pisos) sobre {lugar} ({dist:F0} m)", 3.4f);
			_cooldownAlertaCalle = 18.0f;
		}
		return true;
	}

	private void IniciarSiguienteOleada()
	{
		OleadaActual++;
		EnemigosPendientesSpawn = Math.Min(18, 3 + OleadaActual * 2);
		_temporizadorSpawn = 0.2f;
		_temporizadorOleada = 4.8f;

		if (OleadaActual > 1)
		{
			int bonoOleada = OleadaActual * 150;
			Puntos += bonoOleada;
			Sector5SaveManager.GanarDolares(bonoOleada, guardar: true);
			_jugador?.RecargarSuministrosOleada();
		}

		_gestorDest?.Audio?.ReproducirOleada();
		MostrarAlerta($"¡OLEADA {OleadaActual}! — {EnemigosPendientesSpawn} hostiles avanzando por La Coromoto", 4.2f);
	}

	private bool SpawnUnEnemigo()
	{
		if (_jugador == null || _puntosCalles == null || _puntosCalles.Count == 0) return false;

		Vector3 posJ = _jugador.GlobalPosition;
		Vector3? elegido = null;

		// Buscar un punto real sobre una calle a 32m..78m del jugador
		for (int intento = 0; intento < 35; intento++)
		{
			Vector3 cand = _puntosCalles[(int)(GD.Randi() % (uint)_puntosCalles.Count)];
			float d = cand.DistanceTo(posJ);
			if (d >= 32.0f && d <= 78.0f)
			{
				elegido = cand;
				break;
			}
		}

		if (elegido == null)
		{
			// Fallback: el punto de calle más cercano fuera de 30m
			float mejorD = float.MaxValue;
			foreach (var cand in _puntosCalles)
			{
				float d = cand.DistanceTo(posJ);
				if (d >= 26.0f && d < mejorD)
				{
					mejorD = d;
					elegido = cand;
				}
			}
		}

		if (elegido == null) return false;

		bool esPesado = GD.Randf() < 0.25f;
		int bando = _enemigos.Count % 2;
		var en = new EnemigoIA();
		AddChild(en);
		en.Inicializar(elegido.Value, esPesado, OleadaActual, _jugador, this, _gestorDest, bando);
		_enemigos.Add(en);

		if (_cooldownAlertaCalle <= 0.01f && TiempoMensajeAlerta <= 0.1f && _mundo != null)
		{
			string calle = _mundo.ObtenerCalleCercana(elegido.Value, 38.0f);
			if (!string.IsNullOrEmpty(calle))
			{
				float dist = posJ.DistanceTo(elegido.Value);
				MostrarAlerta($"⚠ ACTIVIDAD HOSTIL EN {calle.ToUpperInvariant()} ({dist:F0} m) — Pulsa [X] para Pulso de Sonar", 3.2f);
				_cooldownAlertaCalle = 24.0f;
			}
		}
		return true;
	}

	private void ActualizarTrazadoras(float dt)
	{
		for (int i = _trazadoras.Count - 1; i >= 0; i--)
		{
			var tr = _trazadoras[i];
			tr.Vida -= dt;
			if (tr.Vida <= 0.0f)
			{
				if (tr.Nodo != null && IsInstanceValid(tr.Nodo))
				{
					tr.Nodo.Visible = false;
					_poolTrazadorasLibres.Push(tr.Nodo);
				}
				_trazadoras.RemoveAt(i);
			}
		}
	}

	private void ActualizarPickups(float dt)
	{
		if (_pickups.Count == 0 || _jugador == null) return;
		Vector3 posJ = _jugador.GlobalPosition;

		for (int i = _pickups.Count - 1; i >= 0; i--)
		{
			var p = _pickups[i];
			p.Edad += dt;
			if (p.Edad > 35.0f || p.Nodo == null || !IsInstanceValid(p.Nodo))
			{
				if (p.Nodo != null && IsInstanceValid(p.Nodo)) p.Nodo.QueueFree();
				_pickups.RemoveAt(i);
				continue;
			}

			p.Nodo.RotateY(dt * 2.2f);
			p.Nodo.Position = p.PosBase + new Vector3(0, Mathf.Sin(p.Edad * 3.5f) * 0.14f, 0);

			if (!_jugador.EstaMuerto && posJ.DistanceSquaredTo(p.PosBase) < 2.6f * 2.6f)
			{
				int usd = Math.Max(35, p.DolaresBotin);
				Sector5SaveManager.GanarDolares(usd, guardar: true);
				var desbloqueadas = new List<string>();

				// En Mundo Abierto (si no es Admin):
				// 1) Si empiezas de cero / sin nada, desbloquea en orden: Palanca (barra) -> Cuchillo -> Revólver .44
				// 2) Además, TODO lo que llevaba el enemigo abatido (su rifle/sniper/SMGs) pasa a ser tuyo!
				if (_jugador.EnMundoAbiertoEconomia && !Sector5SaveManager.EsModoAdmin)
				{
					int idxPalanca = (int)Jugador.ArmaTipo.Palanca;
					int idxCuchillo = (int)Jugador.ArmaTipo.Cuchillo;
					int idxRevolver = (int)Jugador.ArmaTipo.Revolver;
					if (!Sector5SaveManager.PoseeArmaEnOpen(idxPalanca))
					{
						Sector5SaveManager.DesbloquearArmaEnOpen(idxPalanca, guardar: false);
						desbloqueadas.Add("PALANCA");
					}
					else if (!Sector5SaveManager.PoseeArmaEnOpen(idxCuchillo))
					{
						Sector5SaveManager.DesbloquearArmaEnOpen(idxCuchillo, guardar: false);
						desbloqueadas.Add("CUCHILLO");
					}
					else if (!Sector5SaveManager.PoseeArmaEnOpen(idxRevolver))
					{
						Sector5SaveManager.DesbloquearArmaEnOpen(idxRevolver, guardar: false);
						desbloqueadas.Add("REVÓLVER .44");
					}

					if (p.ArmaBotinIdx >= 0 && p.ArmaBotinIdx < 19 && !Sector5SaveManager.PoseeArmaEnOpen(p.ArmaBotinIdx))
					{
						Sector5SaveManager.DesbloquearArmaEnOpen(p.ArmaBotinIdx, guardar: false);
						MenuArmasHolografico.ObtenerResumenArma(p.ArmaBotinIdx, out string cortoArma, out _, out _);
						if (!desbloqueadas.Contains(cortoArma)) desbloqueadas.Add(cortoArma);
					}
					if (desbloqueadas.Count > 0) Sector5SaveManager.Guardar();
				}

				if (p.EsBotiquin)
				{
					_jugador.Curar(35.0f);
				}
				else
				{
					_jugador.AgregarMunicionPesada(2, 3);
				}

				string extraLoot = desbloqueadas.Count > 0
					? $" + DESBLOQUEADO: {string.Join(" & ", desbloqueadas)} [G/F6]"
					: (p.EsBotiquin ? " · +35 HP" : " · +2 RPG / +3 C4");
				MostrarAlerta($"💰 BOTÍN ENEMIGO: +${usd:N0}{extraLoot}", desbloqueadas.Count > 0 ? 3.6f : 1.9f);
				_gestorDest?.Audio?.ReproducirPickup();
				p.Nodo.QueueFree();
				_pickups.RemoveAt(i);
			}
		}
	}
}

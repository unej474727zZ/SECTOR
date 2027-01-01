using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Streaming ligero de peatones urbanos por proximidad para que La Coromoto se sienta viva sin arruinar FPS.
/// - Reutiliza CivilPanico (CaminandoCalmado) con pool propio estrictamente acotado por hardware.
/// - Spawnea en aceras/vías reales delante del jugador (con sesgo de avance si va en vehículo) y recicla los lejanos.
/// - Auto-throttle automático si los FPS bajan del umbral de seguridad.
/// </summary>
public partial class GestorMultitudProximidad : Node3D
{
	private Mundo _mundo;
	private Jugador _jugador;
	private bool _esMovil;
	private bool _esGpuIntegrada;

	private int _maxBase = 18;
	private float _radioMin = 20.0f;
	private float _radioMax = 70.0f;
	private float _radioDespawn = 86.0f;

	private readonly List<CivilPanico> _pool = new();
	private readonly List<Vector2> _puntosAceras = new();
	private float _acumTick = 0.0f;
	private readonly Random _rng = new();

	public int ActivosCount => _pool.Count;

	public void Inicializar(Mundo mundo, Jugador jugador, bool esMovil)
	{
		_mundo = mundo;
		_jugador = jugador;
		_esMovil = esMovil;
		_esGpuIntegrada = esMovil || GestorGraficosMaracay.EsGpuIntegradaActual;
		Name = "GestorMultitudProximidad";

		if (_esMovil)
		{
			if (SistemaMisiones.EnModoMision)
			{
				_maxBase = 6;
				_radioMin = 16.0f;
				_radioMax = 46.0f;
				_radioDespawn = 56.0f;
			}
			else
			{
				_maxBase = 12;
				_radioMin = 18.0f;
				_radioMax = 56.0f;
				_radioDespawn = 68.0f;
			}
		}
		else if (_esGpuIntegrada)
		{
			_maxBase = SistemaMisiones.EnModoMision ? 12 : 18;
			_radioMin = 20.0f;
			_radioMax = 70.0f;
			_radioDespawn = 86.0f;
		}
		else
		{
			_maxBase = 28;
			_radioMin = 22.0f;
			_radioMax = 86.0f;
			_radioDespawn = 104.0f;
		}

		RecopilarPuntosAceras();
		TelemetriaLive.Info("MULTITUD", $"Streaming peatones por proximidad activo | Puntos={_puntosAceras.Count} | Presupuesto máx={_maxBase}");
	}

	private void RecopilarPuntosAceras()
	{
		_puntosAceras.Clear();
		var vias = _mundo?.ObtenerTodasLasViasRadar();
		if (vias == null) return;

		foreach (var poly in vias)
		{
			if (poly == null || poly.Length < 2) continue;
			for (int i = 0; i < poly.Length - 1; i++)
			{
				Vector2 a = poly[i];
				Vector2 b = poly[i + 1];
				Vector2 diff = b - a;
				float len = diff.Length();
				if (len < 12.0f) continue;

				Vector2 dir = diff / len;
				Vector2 perp = new Vector2(-dir.Y, dir.X);
				int pasos = Math.Max(1, Mathf.FloorToInt(len / 28.0f));
				for (int p = 0; p < pasos; p++)
				{
					float t = (p + 0.5f) / pasos;
					float lado = ((i + p) % 2 == 0) ? 1.0f : -1.0f;
					Vector2 cand = a.Lerp(b, t) + perp * (lado * 4.4f);
					if (_mundo.EstaLibreDeOtrosEdificios(cand.X, cand.Y, -1, 0.7f))
					{
						_puntosAceras.Add(cand);
					}
				}
			}
		}
	}

	public override void _Process(double delta)
	{
		if (_mundo == null || _jugador == null || !IsInstanceValid(_jugador) || _puntosAceras.Count == 0) return;

		_acumTick += (float)delta;
		if (_acumTick < 0.45f) return;
		_acumTick = 0.0f;

		Vector3 pPos = _jugador.GlobalPosition;
		float despSq = _radioDespawn * _radioDespawn;

		// 1. Limpiar inválidos, muertos o muy lejanos
		for (int i = _pool.Count - 1; i >= 0; i--)
		{
			var c = _pool[i];
			if (c == null || !IsInstanceValid(c) || c.Muerto || c.GlobalPosition.DistanceSquaredTo(pPos) > despSq)
			{
				if (c != null && IsInstanceValid(c) && !c.Muerto) c.QueueFree();
				_pool.RemoveAt(i);
			}
		}

		// 2. Auto-throttle dinámico según FPS reales
		double fps = Engine.GetFramesPerSecond();
		int umbral = _esMovil ? 24 : 36;
		int maxPermitido = (fps > 1.0 && fps < umbral) ? Math.Max(4, _maxBase / 2) : _maxBase;

		int faltan = maxPermitido - _pool.Count;
		if (faltan <= 0) return;

		// Sesgo hacia adelante cuando el jugador se mueve o va en vehículo
		Vector3 fwd3 = -_jugador.GlobalTransform.Basis.Z;
		Vector2 fwd = new Vector2(fwd3.X, fwd3.Z);
		if (fwd.LengthSquared() > 0.01f) fwd = fwd.Normalized();
		else fwd = Vector2.Up;

		float distMinSq = _radioMin * _radioMin;
		float distMaxSq = _radioMax * _radioMax;
		int spawnsHechos = 0;
		const int maxSpawnsPorTick = 2;

		for (int intento = 0; intento < 24 && spawnsHechos < maxSpawnsPorTick && spawnsHechos < faltan; intento++)
		{
			Vector2 cand = _puntosAceras[_rng.Next(_puntosAceras.Count)];
			float dx = cand.X - pPos.X;
			float dz = cand.Y - pPos.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < distMinSq || dSq > distMaxSq) continue;

			// En vehículo, priorizar peatones que aparecen por delante del jugador
			if (_jugador.EnVehiculo && dSq > 900.0f)
			{
				Vector2 dirC = new Vector2(dx, dz) / Mathf.Sqrt(dSq);
				if (dirC.Dot(fwd) < -0.15f) continue;
			}

			// Evitar apilamiento entre peatones del pool
			bool muyCerca = false;
			for (int k = 0; k < _pool.Count; k++)
			{
				var otro = _pool[k];
				if (otro == null || !IsInstanceValid(otro)) continue;
				float ox = otro.GlobalPosition.X - cand.X;
				float oz = otro.GlobalPosition.Z - cand.Y;
				if (ox * ox + oz * oz < 28.0f) { muyCerca = true; break; }
			}
			if (muyCerca) continue;

			float sueloY = _mundo.ObtenerAlturaSuelo(cand.X, cand.Y);
			Vector3 spawnPos = new Vector3(cand.X, sueloY + 0.01f, cand.Y);
			Vector3 destino = new Vector3(cand.X + fwd.X * 18.0f, sueloY + 0.01f, cand.Y + fwd.Y * 18.0f);

			var civil = new CivilPanico();
			AddChild(civil);
			civil.Inicializar(spawnPos, destino, _mundo, _esMovil, CivilPanico.ModoComportamientoCivil.CaminandoCalmado, 55.0f);
			_pool.Add(civil);
			spawnsHechos++;
		}
	}
}

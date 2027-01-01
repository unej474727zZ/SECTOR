using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema ligero de Nieve + Huellas Universales en Nieve (Sector 5):
/// - Copos pequeños cayendo (1 MultiMeshInstance3D, sin sombras, arrastrados por el viento real).
/// - Huellas en la nieve para TODOS los que tengan pies (jugador, jugadores online, NPCs enemigos,
///   civiles y NPCs de hitos) en un único MultiMeshInstance3D con buffer circular y desvanecimiento suave.
/// </summary>
public partial class NieveYHuellasManager : Node3D
{
	private ClimaMaracay _clima;
	private bool _esMovil = false;

	// Copos de nieve pequeños cayendo
	private MultiMeshInstance3D _coposNodo;
	private MultiMesh _mmCopos;
	private int _numCopos = 340;
	private Vector3[] _coposOffset;
	private float[] _coposVelCaida;
	private float[] _coposFase;
	private float[] _coposEscala;

	// Huellas universales en nieve (ring buffer)
	private struct HuellaEstado
	{
		public bool Activa;
		public Vector3 Pos;
		public float Yaw;
		public float Edad;
		public bool EsProne;
		public bool PieDer;
	}

	private sealed class RastreadorPie
	{
		public Vector3 UltimaPos;
		public bool SiguientePieDer;
		public bool TienePos;
	}

	private MultiMeshInstance3D _huellasNodo;
	private MultiMesh _mmHuellas;
	private int _maxHuellas = 1000;
	private HuellaEstado[] _huellas;
	private int _cursorHuella = 0;
	private bool _hayHuellasActivas = false;
	private readonly Dictionary<ulong, RastreadorPie> _rastreadores = new();
	private float _tiempo = 0.0f;
	private float _acumFadeHuellas = 0.0f;
	private float _acumLimpiezaRastros = 0.0f;
	private const float VidaHuellaSeg = 52.0f;

	private static readonly Transform3D TransformOculta = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.0001f), new Vector3(0.0f, -600.0f, 0.0f));

	public void Inicializar(ClimaMaracay clima, bool esMovil)
	{
		_clima = clima;
		_esMovil = esMovil;
		Name = "NieveYHuellasManager";

		_numCopos = _esMovil ? 150 : 340;
		_maxHuellas = _esMovil ? 320 : 1000;

		ConstruirCopos();
		ConstruirHuellas();
	}

	private void ConstruirCopos()
	{
		_coposOffset = new Vector3[_numCopos];
		_coposVelCaida = new float[_numCopos];
		_coposFase = new float[_numCopos];
		_coposEscala = new float[_numCopos];

		var quad = new QuadMesh { Size = new Vector2(0.060f, 0.060f) };
		_mmCopos = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = quad,
			InstanceCount = _numCopos
		};

		var matCopo = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.95f, 0.98f, 1.00f, 0.88f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false
		};

		var rng = new Random(7741);
		for (int i = 0; i < _numCopos; i++)
		{
			_coposOffset[i] = new Vector3(
				(float)(rng.NextDouble() * 34.0 - 17.0),
				(float)(rng.NextDouble() * 18.0 - 2.0),
				(float)(rng.NextDouble() * 34.0 - 17.0)
			);
			_coposVelCaida[i] = 1.45f + (float)rng.NextDouble() * 1.65f;
			_coposFase[i] = (float)(rng.NextDouble() * Mathf.Tau);
			_coposEscala[i] = 0.65f + (float)rng.NextDouble() * 0.78f;
			_mmCopos.SetInstanceTransform(i, TransformOculta);
		}

		_coposNodo = new MultiMeshInstance3D
		{
			Name = "Nieve_Copos_1DrawCall",
			Multimesh = _mmCopos,
			MaterialOverride = matCopo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_coposNodo);
	}

	private void ConstruirHuellas()
	{
		_huellas = new HuellaEstado[_maxHuellas];
		var plane = new PlaneMesh { Size = new Vector2(1.0f, 1.0f) };
		_mmHuellas = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = plane,
			InstanceCount = _maxHuellas
		};

		var matHuella = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
		};

		for (int i = 0; i < _maxHuellas; i++)
		{
			_mmHuellas.SetInstanceTransform(i, TransformOculta);
			_mmHuellas.SetInstanceColor(i, new Color(0.56f, 0.66f, 0.80f, 0.0f));
		}

		_huellasNodo = new MultiMeshInstance3D
		{
			Name = "Nieve_Huellas_1DrawCall",
			Multimesh = _mmHuellas,
			MaterialOverride = matHuella,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_huellasNodo);
	}

	/// <summary>
	/// Registra un paso de cualquier entidad con pies (jugador, remoto, NPC enemigo, civil o hito).
	/// Solo deja huella cuando hay cobertura real de nieve y el punto no está bajo techo.
	/// </summary>
	public void RegistrarPasoNieve(ulong entidadId, Vector3 posPies, Vector3 dirFrente, bool esProne = false)
	{
		if (_clima == null || _huellasNodo == null || _mmHuellas == null) return;
		if (_clima.CoberturaNieve < 0.15f) return;
		if (_clima.PuntoBajoTechoEdificio(posPies + Vector3.Up * 0.45f)) return;

		if (!_rastreadores.TryGetValue(entidadId, out var r))
		{
			r = new RastreadorPie { UltimaPos = posPies, SiguientePieDer = false, TienePos = true };
			_rastreadores[entidadId] = r;
			return;
		}

		Vector3 d = posPies - r.UltimaPos;
		float distXZ = Mathf.Sqrt(d.X * d.X + d.Z * d.Z);
		float umbralPaso = esProne ? 0.56f : 0.62f;
		if (distXZ > 6.5f)
		{
			// Teletransporte / respawn: reiniciar punto sin estampar raya
			r.UltimaPos = posPies;
			return;
		}
		if (distXZ < umbralPaso) return;

		Vector3 dir = new Vector3(dirFrente.X, 0.0f, dirFrente.Z);
		if (dir.LengthSquared() < 0.002f)
		{
			dir = new Vector3(d.X, 0.0f, d.Z);
		}
		dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector3.Forward;
		Vector3 right = new Vector3(-dir.Z, 0.0f, dir.X);

		float lado = r.SiguientePieDer ? 0.11f : -0.11f;
		Vector3 posEstampa = posPies + right * (esProne ? 0.0f : lado);
		posEstampa.Y = posPies.Y + 0.028f;
		float yaw = Mathf.Atan2(dir.X, dir.Z);

		EstamparHuella(posEstampa, yaw, esProne, r.SiguientePieDer);

		r.UltimaPos = posPies;
		r.SiguientePieDer = !r.SiguientePieDer;
	}

	/// <summary>
	/// Registra dos rodadas de cauchos en la nieve (drift y donuts 360° incluidos) reutilizando el mismo MultiMesh.
	/// </summary>
	public void RegistrarRodadaVehiculo(ulong vehId, Vector3 posIzq, Vector3 posDer, Vector3 dirFrente, bool derrapando)
	{
		if (_clima == null || _huellasNodo == null || _mmHuellas == null) return;
		if (_clima.CoberturaNieve < 0.15f) return;

		Vector3 centro = (posIzq + posDer) * 0.5f;
		if (!_rastreadores.TryGetValue(vehId, out var r))
		{
			r = new RastreadorPie { UltimaPos = centro, SiguientePieDer = false, TienePos = true };
			_rastreadores[vehId] = r;
			return;
		}

		Vector3 d = centro - r.UltimaPos;
		float distXZ = Mathf.Sqrt(d.X * d.X + d.Z * d.Z);
		if (distXZ > 12.0f)
		{
			r.UltimaPos = centro;
			return;
		}
		if (distXZ < (derrapando ? 0.50f : 0.72f)) return;

		Vector3 dir = new Vector3(dirFrente.X, 0.0f, dirFrente.Z);
		if (dir.LengthSquared() < 0.002f) dir = new Vector3(d.X, 0.0f, d.Z);
		dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector3.Forward;
		float yaw = Mathf.Atan2(dir.X, dir.Z);
		float cob = Mathf.Clamp(_clima.CoberturaNieve, 0.15f, 1.0f);
		float ancho = derrapando ? 0.34f : 0.24f;
		float largo = derrapando ? 0.88f : 0.82f;
		Color col = derrapando
			? new Color(0.24f, 0.31f, 0.42f, 0.82f * cob)
			: new Color(0.38f, 0.48f, 0.62f, 0.68f * cob);

		EstamparMarcaRodada(new Vector3(posIzq.X, posIzq.Y + 0.03f, posIzq.Z), yaw, ancho, largo, col);
		EstamparMarcaRodada(new Vector3(posDer.X, posDer.Y + 0.03f, posDer.Z), yaw, ancho, largo, col);
		r.UltimaPos = centro;
	}

	private void EstamparMarcaRodada(Vector3 pos, float yaw, float ancho, float largo, Color col)
	{
		int idx = _cursorHuella;
		_cursorHuella = (_cursorHuella + 1) % _maxHuellas;

		_huellas[idx] = new HuellaEstado
		{
			Activa = true,
			Pos = pos,
			Yaw = yaw,
			Edad = 0.0f,
			EsProne = true,
			PieDer = false
		};

		Basis b = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(new Vector3(ancho, 1.0f, largo));
		_mmHuellas.SetInstanceTransform(idx, new Transform3D(b, pos));
		_mmHuellas.SetInstanceColor(idx, col);
		_hayHuellasActivas = true;
		_huellasNodo.Visible = true;
	}

	private void EstamparHuella(Vector3 pos, float yaw, bool esProne, bool pieDer)
	{
		int idx = _cursorHuella;
		_cursorHuella = (_cursorHuella + 1) % _maxHuellas;

		_huellas[idx] = new HuellaEstado
		{
			Activa = true,
			Pos = pos,
			Yaw = yaw,
			Edad = 0.0f,
			EsProne = esProne,
			PieDer = pieDer
		};

		Vector3 esc = esProne
			? new Vector3(0.42f, 1.0f, 0.56f)
			: new Vector3(0.145f, 1.0f, 0.305f);
		Basis b = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(esc);
		_mmHuellas.SetInstanceTransform(idx, new Transform3D(b, pos));

		float cob = Mathf.Clamp(_clima.CoberturaNieve, 0.15f, 1.0f);
		Color c = esProne
			? new Color(0.50f, 0.60f, 0.74f, 0.58f * cob)
			: new Color(0.44f, 0.55f, 0.71f, 0.72f * cob);
		_mmHuellas.SetInstanceColor(idx, c);
		_hayHuellasActivas = true;
		_huellasNodo.Visible = true;
	}

	public void LimpiarHuellas()
	{
		if (_mmHuellas == null) return;
		for (int i = 0; i < _maxHuellas; i++)
		{
			_huellas[i].Activa = false;
			_mmHuellas.SetInstanceTransform(i, TransformOculta);
		}
		_rastreadores.Clear();
		_hayHuellasActivas = false;
		if (_huellasNodo != null) _huellasNodo.Visible = false;
	}

	public void Actualizar(float dt, Camera3D cam)
	{
		if (_clima == null) return;
		_tiempo += dt;

		Vector3 camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;
		float intNieve = _clima.IntensidadNieve;
		Vector3 viento = _clima.ObtenerVectorVientoMundo();

		// 1. Actualizar copos pequeños cayendo
		if (_coposNodo != null && _mmCopos != null)
		{
			bool nevando = intNieve > 0.03f;
			_coposNodo.Visible = nevando;
			if (nevando)
			{
				int activos = Mathf.Clamp((int)(_numCopos * Mathf.Clamp(intNieve * 1.15f, 0.28f, 1.0f)), 48, _numCopos);
				float factorViento = 0.55f + intNieve * 0.45f;
				float vxBase = viento.X * factorViento;
				float vzBase = viento.Z * factorViento;

				for (int i = 0; i < _numCopos; i++)
				{
					if (i >= activos)
					{
						_mmCopos.SetInstanceTransform(i, TransformOculta);
						continue;
					}
					Vector3 off = _coposOffset[i];
					float fase = _coposFase[i];
					float swayX = Mathf.Sin(_tiempo * 1.9f + fase) * 0.65f;
					float swayZ = Mathf.Cos(_tiempo * 1.5f + fase * 1.3f) * 0.65f;

					off.X += (vxBase + swayX) * dt;
					off.Z += (vzBase + swayZ) * dt;
					off.Y -= _coposVelCaida[i] * (0.85f + intNieve * 0.65f) * dt;

					if (off.Y < -3.0f) off.Y += 18.0f;
					if (off.X > 17.0f) off.X -= 34.0f;
					else if (off.X < -17.0f) off.X += 34.0f;
					if (off.Z > 17.0f) off.Z -= 34.0f;
					else if (off.Z < -17.0f) off.Z += 34.0f;

					_coposOffset[i] = off;
					Vector3 posCopo = camPos + off;
					if (_clima.PuntoBajoTechoEdificio(posCopo))
					{
						_mmCopos.SetInstanceTransform(i, TransformOculta);
					}
					else
					{
						float sc = _coposEscala[i];
						_mmCopos.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(sc, sc, sc)), posCopo));
					}
				}
			}
		}

		// 2. Desvanecimiento gradual de huellas en la nieve (actualizado ~2 veces/seg para costo CPU casi cero)
		if (_hayHuellasActivas)
		{
			_acumFadeHuellas += dt;
			if (_acumFadeHuellas >= 0.45f)
			{
				float step = _acumFadeHuellas;
				_acumFadeHuellas = 0.0f;
				float cob = _clima.CoberturaNieve;
				float multVelocidadDesv = intNieve > 0.25f ? 1.0f : (cob < 0.10f ? 6.0f : 0.65f);
				bool quedaAlguna = false;

				for (int i = 0; i < _maxHuellas; i++)
				{
					if (!_huellas[i].Activa) continue;
					_huellas[i].Edad += step * multVelocidadDesv;
					if (_huellas[i].Edad >= VidaHuellaSeg || cob < 0.04f)
					{
						_huellas[i].Activa = false;
						_mmHuellas.SetInstanceTransform(i, TransformOculta);
						continue;
					}
					quedaAlguna = true;
					float fade = 1.0f - Mathf.Clamp(_huellas[i].Edad / VidaHuellaSeg, 0.0f, 1.0f);
					float alfaBase = _huellas[i].EsProne ? 0.58f : 0.72f;
					Color c = _huellas[i].EsProne
						? new Color(0.50f, 0.60f, 0.74f, alfaBase * fade * cob)
						: new Color(0.44f, 0.55f, 0.71f, alfaBase * fade * cob);
					_mmHuellas.SetInstanceColor(i, c);
				}

				_hayHuellasActivas = quedaAlguna;
				if (_huellasNodo != null) _huellasNodo.Visible = quedaAlguna;
			}
		}

		_acumLimpiezaRastros += dt;
		if (_acumLimpiezaRastros >= 18.0f)
		{
			_acumLimpiezaRastros = 0.0f;
			if (_clima.CoberturaNieve < 0.05f || _rastreadores.Count > 240)
			{
				_rastreadores.Clear();
			}
		}
	}
}

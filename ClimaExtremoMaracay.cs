using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Sistema modular de Clima Extremo ("Extreme Weather") para Maracay Destructible (Sector 5):
/// - Tormenta Eléctrica Severa: rayos 3D ramificados con impactos destructivos reales, incendios,
///   truenos por distancia y parpadeo/apagón temporal del alumbrado público.
/// - Huracán + Granizada Extrema + Niebla Densa + Inundación Urbana:
///   viento físico con ráfagas sobre follaje/escombros/jugador, granizo 3D rebotando en calles (1 MultiMesh),
///   plano de agua inundada adaptado al relieve DEM real de Maracay (1 draw call, 0 screen blits) y niebla densa.
/// - Tornado EF-4 Destructivo: embudo 3D con shader ciclónico + nube pared + anillo de escombros (3 draw calls),
///   succión y lanzamiento físico real de autos, motos, escombros, corotos, civiles/NPCs y daño estructural.
/// - Apocalipsis Climático: todos los fenómenos extremos activos simultáneamente.
/// - Solo se activa manualmente desde el selector de Clima (el modo Normal / Real 24h respeta 100% el clima real de Maracay sin sorpresas).
/// </summary>
public partial class ClimaExtremoMaracay : Node3D
{
	public enum TipoClimaExtremo
	{
		Ninguno = 0,
		TormentaElectrica = 1,
		HuracanInundacion = 2,
		TornadoEf4 = 3,
		Terremoto = 4,
		IncendiosUrbanos = 5,
		Meteorito = 6,
		EclipseTotal = 7,
		ApocalipsisTotal = 8,
		Nevada = 9,
		TormentaNieve = 10,
		NeblinaDensa = 11,
		NieveYGranizo = 12
	}

	public DesastresCatastroficosMaracay Desastres { get; private set; }
	public float IntensidadEclipse => Desastres?.IntensidadEclipse ?? 0.0f;
	public float FlashAnilloDiamante => Desastres?.FlashAnilloDiamante ?? 0.0f;
	public void InyectarFlashExterno(float f) => FlashRelampagoExtra = Mathf.Max(FlashRelampagoExtra, f);

	public TipoClimaExtremo TipoActivo { get; private set; } = TipoClimaExtremo.Ninguno;
	public bool EsEventoSorpresivo { get; private set; } = false;
	public bool EstaActivo => TipoActivo != TipoClimaExtremo.Ninguno;

	public float NivelInundacion { get; private set; } = 0.0f;
	public float IntensidadGranizo { get; private set; } = 0.0f;
	public float IntensidadNiebla { get; private set; } = 0.0f;
	public float FuerzaViento01 { get; private set; } = 0.0f;
	public float VientoKmhExtra { get; private set; } = 0.0f;
	public Vector3 VectorViento { get; private set; } = Vector3.Zero;
	public float FlashRelampagoExtra { get; private set; } = 0.0f;
	public bool ApagonElectricoActivo { get; private set; } = false;
	public bool JugadorBajoTecho { get; private set; } = false;

	public bool TornadoActivo => _tornadoActivo;
	public Vector3 PosicionTornado => _tornadoPos;
	public const float RadioInfluenciaTornado = 46.0f;

	public bool HayRayosActivos => TipoActivo == TipoClimaExtremo.TormentaElectrica || TipoActivo == TipoClimaExtremo.ApocalipsisTotal;
	public bool HayHuracanActivo => TipoActivo == TipoClimaExtremo.HuracanInundacion || TipoActivo == TipoClimaExtremo.ApocalipsisTotal;
	public bool HayTornadoObjetivo => TipoActivo == TipoClimaExtremo.TornadoEf4 || TipoActivo == TipoClimaExtremo.ApocalipsisTotal;

	public string DescripcionEstado => TipoActivo switch
	{
		TipoClimaExtremo.TormentaElectrica => "Tormenta Eléctrica Extrema",
		TipoClimaExtremo.HuracanInundacion => "Huracán · Granizo · Inundación",
		TipoClimaExtremo.TornadoEf4 => "Tornado EF-4",
		TipoClimaExtremo.Terremoto => "Terremoto M 8.6 · Falla Abierta",
		TipoClimaExtremo.IncendiosUrbanos => "Incendios Urbanos Múltiples",
		TipoClimaExtremo.Meteorito => "Alerta Roja · Impacto de Meteorito",
		TipoClimaExtremo.EclipseTotal => "Eclipse Solar Total",
		TipoClimaExtremo.ApocalipsisTotal => "Apocalipsis Total",
		TipoClimaExtremo.Nevada => "Nevada · Huellas en Nieve",
		TipoClimaExtremo.TormentaNieve => "Tormenta de Nieve · Ventisca",
		TipoClimaExtremo.NeblinaDensa => "Neblina Densa Táctica",
		TipoClimaExtremo.NieveYGranizo => "Nieve + Granizo · Pista Congelada",
		_ => ""
	};

	private Mundo _mundo;
	private ClimaMaracay _clima;
	private bool _esMovil;
	private Texture2D _texRuido;
	private float _tiempo = 0.0f;

	// Viento dinámico con ráfagas
	private float _anguloVientoRad = 0.65f;
	private float _acumChequeoTecho = 0.0f;

	// Rayos 3D (pool de 2 simultáneos)
	private sealed class Rayo3D
	{
		public MeshInstance3D Nodo;
		public ImmediateMesh Mesh;
		public StandardMaterial3D Mat;
		public float Edad;
		public float Duracion;
		public bool Activo;
	}
	private readonly Rayo3D[] _rayos = new Rayo3D[4];
	private int _indiceRayo = 0;
	private float _timerSiguienteRayo = 2.0f;
	private float _timerApagon = 0.0f;
	private float _faseParpadeoApagon = 0.0f;

	// Granizo 3D (1 MultiMeshInstance3D con rebotes físicos sobre el suelo)
	private MultiMeshInstance3D _granizoNodo;
	private MultiMesh _mmGranizo;
	private int _numGranizos;
	private Vector3[] _granizoPos;
	private Vector3[] _granizoVel;
	private bool[] _granizoReboto;
	private bool _granizoInicializado = false;
	private float _cooldownImpactoGranizoJugador = 0.0f;

	// Ráfagas visuales 3D de viento huracanado (1 solo MultiMesh, 0 draw calls extra)
	private MultiMeshInstance3D _vientoVisNodo;
	private MultiMesh _mmVientoVis;
	private int _numRafagasVis;
	private Vector3[] _rafagasPos;
	private float[] _rafagasVelMul;
	private bool _rafagasInicializadas = false;

	// Inundación urbana dinámica adaptada al DEM real de Maracay (1 solo MeshInstance3D)
	private MeshInstance3D _inundacionNodo;
	private ArrayMesh _inundacionMesh;
	private ShaderMaterial _matInundacion;
	private Vector2 _inundCentroXZ = new Vector2(99999.0f, 99999.0f);
	private const int InundGridN = 12; // 13x13 vértices = 169 muestras DEM, 288 triángulos
	private const float InundTam = 132.0f;
	private readonly Vector3[] _inundVerts = new Vector3[(InundGridN + 1) * (InundGridN + 1)];
	private readonly Vector3[] _inundNorms = new Vector3[(InundGridN + 1) * (InundGridN + 1)];
	private readonly Vector2[] _inundUvs = new Vector2[(InundGridN + 1) * (InundGridN + 1)];
	private readonly int[] _inundIndices = new int[InundGridN * InundGridN * 6];
	private bool _inundIndicesListos = false;

	// Tornado EF-4 (3 draw calls: embudo + nube pared + anillo de escombros MultiMesh)
	private Node3D _tornadoRaiz;
	private MeshInstance3D _tornadoEmbudo;
	private ShaderMaterial _matTornado;
	private MeshInstance3D _tornadoNubePared;
	private MultiMeshInstance3D _tornadoEscombrosNodo;
	private MultiMesh _mmTornadoEscombros;
	private int _numEscombrosTornado;
	private float[] _torEscAng;
	private float[] _torEscRad;
	private float[] _torEscAlt;
	private float[] _torEscVelAng;
	private float[] _torEscEscala;

	private bool _tornadoActivo = false;
	private float _tornadoIntensidadVis = 0.0f;
	private Vector3 _tornadoPos = Vector3.Zero;
	private Vector2 _tornadoDir = Vector2.Right;
	private float _acumFisicaClima = 0.0f;
	private float _acumDanoTornado = 0.0f;
	private float _acumDanoEdifTornado = 0.0f;
	private float _acumAudioClima = 0.0f;

	// Eventos sorpresivos desactivados por orden directa: el modo Normal / Real 24h es 100% clima real sincronizado
	public bool EventosSorpresivosHabilitados { get; set; } = false;
	private float _timerProximoSorpresa = 220.0f;
	private float _timerDuracionSorpresa = 0.0f;

	public void Inicializar(Mundo mundo, ClimaMaracay clima, Texture2D texRuidoSeamless, bool esMovil)
	{
		_mundo = mundo;
		_clima = clima;
		_texRuido = texRuidoSeamless;
		_esMovil = esMovil;
		Name = "ClimaExtremoMaracay";

		ConstruirPoolRayos();
		ConstruirGranizo();
		ConstruirRafagasVientoVis();
		ConstruirInundacion();
		ConstruirTornado();

		Desastres = new DesastresCatastroficosMaracay();
		AddChild(Desastres);
		Desastres.Inicializar(_mundo, _clima, this, _esMovil);

		_timerProximoSorpresa = (float)GD.RandRange(195.0, 320.0);
	}

	public void EstablecerTipo(TipoClimaExtremo nuevoTipo, bool esSorpresivo = false)
	{
		if (TipoActivo == nuevoTipo && EsEventoSorpresivo == esSorpresivo) return;

		TipoClimaExtremo anterior = TipoActivo;
		TipoActivo = nuevoTipo;
		EsEventoSorpresivo = esSorpresivo;

		if (nuevoTipo == TipoClimaExtremo.Ninguno)
		{
			_timerDuracionSorpresa = 0.0f;
			_timerApagon = 0.0f;
			ApagonElectricoActivo = false;
			if (_tornadoActivo)
			{
				_tornadoActivo = false;
			}
			OcultarRayos();
		}
		else
		{
			if (HayRayosActivos)
			{
				// Primer rayo rápido para impacto visual inmediato al activar el modo
				_timerSiguienteRayo = esSorpresivo ? 2.2f : 0.75f;
			}
			else
			{
				_timerApagon = 0.0f;
				ApagonElectricoActivo = false;
			}

			if (HayTornadoObjetivo)
			{
				if (!_tornadoActivo)
				{
					SpawnearTornadoVisible();
				}
			}
			else
			{
				_tornadoActivo = false;
			}

			if (HayHuracanActivo && !esSorpresivo && NivelInundacion < 0.62f)
			{
				// En activación manual arranca ya visible sobre el asfalto para respuesta inmediata
				NivelInundacion = 0.65f;
				_inundCentroXZ = new Vector2(99999.0f, 99999.0f);
			}

			if (esSorpresivo)
			{
				string aviso = nuevoTipo switch
				{
					TipoClimaExtremo.TormentaElectrica => "[EXTREME WEATHER] ¡TORMENTA ELÉCTRICA SEVERA SOBRE MARACAY!",
					TipoClimaExtremo.HuracanInundacion => "[EXTREME WEATHER] ¡HURACÁN, GRANIZADA E INUNDACIÓN EN LAS CALLES!",
					TipoClimaExtremo.TornadoEf4 => "[EXTREME WEATHER] ¡TORNADO EF-4 TOCANDO TIERRA EN LA COROMOTO!",
					_ => "[EXTREME WEATHER] ¡APOCALIPSIS CLIMÁTICO EN MARACAY!"
				};
				_mundo?.Combate?.MostrarAlerta(aviso, 4.4f);
				TelemetriaLive.Info("EXTREME_WEATHER", $"Evento sorpresivo iniciado: {nuevoTipo}");
			}
			else if (anterior != nuevoTipo)
			{
				TelemetriaLive.Info("EXTREME_WEATHER", $"Modo manual activado: {nuevoTipo}");
			}
		}

		Desastres?.AplicarModo(nuevoTipo, esSorpresivo);
	}

	private void ConstruirPoolRayos()
	{
		for (int i = 0; i < _rayos.Length; i++)
		{
			var mesh = new ImmediateMesh();
			var mat = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.92f, 0.96f, 1.0f, 1.0f),
				EmissionEnabled = true,
				Emission = new Color(0.76f, 0.90f, 1.0f),
				EmissionEnergyMultiplier = 5.2f,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
				NoDepthTest = false
			};
			var nodo = new MeshInstance3D
			{
				Name = $"Rayo3D_{i}",
				Mesh = mesh,
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			AddChild(nodo);
			_rayos[i] = new Rayo3D
			{
				Nodo = nodo,
				Mesh = mesh,
				Mat = mat,
				Activo = false
			};
		}
	}

	private void OcultarRayos()
	{
		for (int i = 0; i < _rayos.Length; i++)
		{
			if (_rayos[i] != null)
			{
				_rayos[i].Activo = false;
				if (_rayos[i].Nodo != null) _rayos[i].Nodo.Visible = false;
			}
		}
	}

	private void ConstruirGranizo()
	{
		_numGranizos = _esMovil ? 64 : 144;
		_granizoPos = new Vector3[_numGranizos];
		_granizoVel = new Vector3[_numGranizos];
		_granizoReboto = new bool[_numGranizos];

		_mmGranizo = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new BoxMesh { Size = new Vector3(0.068f, 0.068f, 0.068f) },
			InstanceCount = _numGranizos
		};
		var matGranizo = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.88f, 0.95f, 1.0f, 0.92f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};
		_granizoNodo = new MultiMeshInstance3D
		{
			Name = "Granizo_3D_1DrawCall",
			Multimesh = _mmGranizo,
			MaterialOverride = matGranizo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_granizoNodo);
	}

	private void ConstruirRafagasVientoVis()
	{
		_numRafagasVis = _esMovil ? 38 : 72;
		_rafagasPos = new Vector3[_numRafagasVis];
		_rafagasVelMul = new float[_numRafagasVis];
		var rng = new Random(8484);
		for (int i = 0; i < _numRafagasVis; i++)
		{
			_rafagasVelMul[i] = 0.78f + (float)rng.NextDouble() * 0.55f;
		}
		_mmVientoVis = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new BoxMesh { Size = new Vector3(2.8f, 0.045f, 0.045f) },
			InstanceCount = _numRafagasVis
		};
		var matV = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.84f, 0.90f, 0.95f, 0.34f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};
		_vientoVisNodo = new MultiMeshInstance3D
		{
			Name = "VientoHuracan_3D_1DrawCall",
			Multimesh = _mmVientoVis,
			MaterialOverride = matV,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_vientoVisNodo);
	}

	private void ConstruirInundacion()
	{
		int k = 0;
		for (int z = 0; z < InundGridN; z++)
		{
			for (int x = 0; x < InundGridN; x++)
			{
				int v00 = z * (InundGridN + 1) + x;
				int v10 = v00 + 1;
				int v01 = v00 + (InundGridN + 1);
				int v11 = v01 + 1;
				_inundIndices[k++] = v00;
				_inundIndices[k++] = v10;
				_inundIndices[k++] = v11;
				_inundIndices[k++] = v00;
				_inundIndices[k++] = v11;
				_inundIndices[k++] = v01;
			}
		}
		_inundIndicesListos = true;

		_inundacionMesh = new ArrayMesh();
		var shader = ResourceLoader.Load<Shader>("res://shaders/inundacion_maracay.gdshader");
		Material mat;
		if (shader != null)
		{
			_matInundacion = new ShaderMaterial { Shader = shader };
			if (_texRuido != null) _matInundacion.SetShaderParameter("tex_ruido", _texRuido);
			_matInundacion.SetShaderParameter("nivel", 0.0f);
			mat = _matInundacion;
		}
		else
		{
			mat = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.14f, 0.22f, 0.24f, 0.62f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				Roughness = 0.12f
			};
		}

		_inundacionNodo = new MeshInstance3D
		{
			Name = "InundacionUrbana_1DrawCall",
			Mesh = _inundacionMesh,
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false
		};
		AddChild(_inundacionNodo);
	}

	private void ReconstruirMallaInundacionEn(Vector2 centroXZ)
	{
		if (!_inundIndicesListos || _mundo == null || _inundacionMesh == null) return;
		_inundCentroXZ = centroXZ;
		float half = InundTam * 0.5f;
		float step = InundTam / InundGridN;

		int idx = 0;
		for (int gz = 0; gz <= InundGridN; gz++)
		{
			float lz = -half + gz * step;
			float wz = centroXZ.Y + lz;
			for (int gx = 0; gx <= InundGridN; gx++)
			{
				float lx = -half + gx * step;
				float wx = centroXZ.X + lx;
				float ySuelo = _mundo.ObtenerAlturaSuelo(wx, wz);
				// El asfalto real de Maracay se ubica ~0.16..0.20m sobre el DEM; partir en +0.22m hace visible el agua sobre la calzada
				_inundVerts[idx] = new Vector3(lx, ySuelo + 0.22f, lz);
				_inundNorms[idx] = Vector3.Up;
				_inundUvs[idx] = new Vector2(gx / (float)InundGridN, gz / (float)InundGridN);
				idx++;
			}
		}

		_inundacionMesh.ClearSurfaces();
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = _inundVerts;
		arrays[(int)Mesh.ArrayType.Normal] = _inundNorms;
		arrays[(int)Mesh.ArrayType.TexUV] = _inundUvs;
		arrays[(int)Mesh.ArrayType.Index] = _inundIndices;
		_inundacionMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

		_inundacionNodo.GlobalPosition = new Vector3(centroXZ.X, 0.0f, centroXZ.Y);
	}

	private void ConstruirTornado()
	{
		_tornadoRaiz = new Node3D
		{
			Name = "TornadoEF4_Raiz",
			Visible = false
		};
		AddChild(_tornadoRaiz);

		var cylEmbudo = new CylinderMesh
		{
			TopRadius = 21.0f,
			BottomRadius = 3.2f,
			Height = 120.0f,
			RadialSegments = _esMovil ? 14 : 20,
			Rings = _esMovil ? 10 : 14,
			CapTop = false,
			CapBottom = false
		};
		var shTor = ResourceLoader.Load<Shader>("res://shaders/tornado_maracay.gdshader");
		Material matEmb;
		if (shTor != null)
		{
			_matTornado = new ShaderMaterial { Shader = shTor };
			if (_texRuido != null) _matTornado.SetShaderParameter("tex_ruido", _texRuido);
			matEmb = _matTornado;
		}
		else
		{
			matEmb = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.18f, 0.20f, 0.22f, 0.78f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled
			};
		}
		_tornadoEmbudo = new MeshInstance3D
		{
			Name = "Tornado_Embudo",
			Mesh = cylEmbudo,
			MaterialOverride = matEmb,
			Position = new Vector3(0.0f, 58.0f, 0.0f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_tornadoRaiz.AddChild(_tornadoEmbudo);

		// Nube pared superior girando en el techo del embudo
		var matWall = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.10f, 0.12f, 0.15f, 0.84f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};
		_tornadoNubePared = new MeshInstance3D
		{
			Name = "Tornado_NubePared",
			Mesh = new CylinderMesh
			{
				TopRadius = 62.0f,
				BottomRadius = 36.0f,
				Height = 12.0f,
				RadialSegments = 16,
				Rings = 1
			},
			MaterialOverride = matWall,
			Position = new Vector3(0.0f, 118.0f, 0.0f),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_tornadoRaiz.AddChild(_tornadoNubePared);

		// Anillo giratorio de escombros / hojas / chapas arrancadas (1 MultiMesh)
		_numEscombrosTornado = _esMovil ? 44 : 84;
		_torEscAng = new float[_numEscombrosTornado];
		_torEscRad = new float[_numEscombrosTornado];
		_torEscAlt = new float[_numEscombrosTornado];
		_torEscVelAng = new float[_numEscombrosTornado];
		_torEscEscala = new float[_numEscombrosTornado];

		var rng = new Random(7741);
		for (int i = 0; i < _numEscombrosTornado; i++)
		{
			_torEscAng[i] = (float)(rng.NextDouble() * Math.PI * 2.0);
			float hFrac = (float)rng.NextDouble();
			_torEscAlt[i] = 1.0f + hFrac * 52.0f;
			_torEscRad[i] = Mathf.Lerp(4.2f, 19.5f, hFrac) + (float)(rng.NextDouble() * 4.5);
			_torEscVelAng[i] = (3.4f + (float)rng.NextDouble() * 3.8f) * (1.15f - hFrac * 0.45f);
			_torEscEscala[i] = 0.35f + (float)rng.NextDouble() * 1.15f;
		}

		_mmTornadoEscombros = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new BoxMesh { Size = new Vector3(0.85f, 0.16f, 0.52f) },
			InstanceCount = _numEscombrosTornado
		};
		var matEsc = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.24f, 0.22f, 0.19f, 0.90f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
		};
		_tornadoEscombrosNodo = new MultiMeshInstance3D
		{
			Name = "Tornado_EscombrosOrbita",
			Multimesh = _mmTornadoEscombros,
			MaterialOverride = matEsc,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_tornadoRaiz.AddChild(_tornadoEscombrosNodo);
	}

	private void SpawnearTornadoVisible()
	{
		var cam = GetViewport()?.GetCamera3D();
		Vector3 refPos = _mundo?.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual)
			? _mundo.JugadorActual.GlobalPosition
			: (cam != null ? cam.GlobalPosition : Vector3.Zero);

		Vector3 fwd = cam != null ? -cam.GlobalTransform.Basis.Z : Vector3.Forward;
		fwd.Y = 0.0f;
		if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
		else fwd = fwd.Normalized();

		// Aparece claramente visible justo al frente (~46 m) para espectáculo inmediato sin caer encima del jugador
		Vector3 pos = refPos + fwd * 46.0f + new Vector3((float)GD.RandRange(-10.0, 10.0), 0.0f, (float)GD.RandRange(-10.0, 10.0));
		pos.Y = _mundo != null ? _mundo.ObtenerAlturaSuelo(pos.X, pos.Z) : refPos.Y;

		_tornadoPos = pos;
		Vector2 perp = new Vector2(-fwd.Z, fwd.X);
		if (GD.Randf() < 0.5f) perp = -perp;
		_tornadoDir = (perp * 0.80f - new Vector2(fwd.X, fwd.Z) * 0.25f).Normalized();
		_tornadoActivo = true;
		_tornadoIntensidadVis = 0.35f;
		_tornadoRaiz.GlobalPosition = _tornadoPos;
		_tornadoRaiz.Visible = true;
	}

	public void Actualizar(float dt, bool esModoReal24h, float luzDia, Color colorHorizonte)
	{
		_tiempo += dt;

		// 1. Eventos sorpresivos ocasionales en modo REAL 24H
		ActualizarEventosSorpresivos(dt, esModoReal24h);

		// 2. Suavizar niveles de viento, granizo, niebla e inundación
		float objViento = TipoActivo switch
		{
			TipoClimaExtremo.TormentaElectrica => 0.65f,
			TipoClimaExtremo.HuracanInundacion => 0.92f,
			TipoClimaExtremo.TornadoEf4 => 0.78f,
			TipoClimaExtremo.Terremoto => 0.25f,
			TipoClimaExtremo.IncendiosUrbanos => 0.42f,
			TipoClimaExtremo.Meteorito => 0.55f,
			TipoClimaExtremo.EclipseTotal => 0.24f, // Brisa fresca anómala de eclipse ("eclipse wind")
			TipoClimaExtremo.ApocalipsisTotal => 1.0f,
			TipoClimaExtremo.Nevada => 0.22f,
			TipoClimaExtremo.TormentaNieve => 0.86f,
			TipoClimaExtremo.NeblinaDensa => 0.14f,
			TipoClimaExtremo.NieveYGranizo => 0.74f,
			_ => 0.0f
		};
		float objGranizo = HayHuracanActivo ? 0.95f : (TipoActivo == TipoClimaExtremo.NieveYGranizo ? 0.90f : 0.0f);
		float objNiebla = TipoActivo switch
		{
			TipoClimaExtremo.TormentaElectrica => 0.36f,
			TipoClimaExtremo.HuracanInundacion => 0.88f,
			TipoClimaExtremo.TornadoEf4 => 0.56f,
			TipoClimaExtremo.Terremoto => 0.30f,
			TipoClimaExtremo.IncendiosUrbanos => 0.48f,
			TipoClimaExtremo.Meteorito => 0.38f,
			TipoClimaExtremo.EclipseTotal => 0.14f,
			TipoClimaExtremo.ApocalipsisTotal => 0.94f,
			TipoClimaExtremo.Nevada => 0.24f,
			TipoClimaExtremo.TormentaNieve => 0.72f,
			TipoClimaExtremo.NeblinaDensa => 0.84f,
			TipoClimaExtremo.NieveYGranizo => 0.52f,
			_ => 0.0f
		};
		float objInund = HayHuracanActivo ? 1.0f : 0.0f;

		FuerzaViento01 = Mathf.MoveToward(FuerzaViento01, objViento, dt * 0.45f);
		IntensidadGranizo = Mathf.MoveToward(IntensidadGranizo, objGranizo, dt * 0.55f);
		IntensidadNiebla = Mathf.MoveToward(IntensidadNiebla, objNiebla, dt * 0.35f);
		NivelInundacion = Mathf.MoveToward(NivelInundacion, objInund, dt * (objInund > NivelInundacion ? 0.14f : 0.30f));

		// Ráfagas orgánicas de viento
		_anguloVientoRad += Mathf.Sin(_tiempo * 0.23f) * dt * 0.18f;
		float rafaga = 0.76f + 0.24f * Mathf.Sin(_tiempo * 1.45f) * Mathf.Cos(_tiempo * 0.72f);
		VientoKmhExtra = FuerzaViento01 * 138.0f * rafaga;
		Vector3 dirViento = new Vector3(Mathf.Cos(_anguloVientoRad), 0.0f, Mathf.Sin(_anguloVientoRad));
		VectorViento = dirViento * (FuerzaViento01 * 14.5f * rafaga);

		// Follaje de todos los árboles y palmeras de Maracay azotados por el viento (0 draw calls extra)
		_mundo?.Ambientacion?.ActualizarVientoFollaje(FuerzaViento01 * rafaga);

		// 3. Relámpagos 3D destructivos y apagón eléctrico
		if (FlashRelampagoExtra > 0.0f)
		{
			FlashRelampagoExtra = Mathf.MoveToward(FlashRelampagoExtra, 0.0f, dt * 3.4f);
		}
		ActualizarRayos3D(dt);

		// 4. Granizada física 3D con rebotes + ráfagas visuales de viento huracanado
		ActualizarGranizo(dt);
		ActualizarRafagasVientoVis(dt);

		// 5. Inundación urbana adaptada al relieve DEM real
		ActualizarInundacion(dt, colorHorizonte);

		// 6. Tornado EF-4 (visuales + desplazamiento)
		ActualizarTornadoVisualYMovimiento(dt, luzDia);

		// 6B. Desastres Catastróficos (Terremoto + Grieta Abismal, Incendios, Meteorito, Eclipse, Caos Multitud)
		Desastres?.Actualizar(dt);

		// 7. Chequeo liviano de techo sobre el jugador (cada 0.25s)
		_acumChequeoTecho += dt;
		if (_acumChequeoTecho >= 0.25f)
		{
			_acumChequeoTecho = 0.0f;
			ActualizarChequeoTechoJugador();
		}

		// 8. Audio procedural de clima extremo (cada 0.12s)
		_acumAudioClima += dt;
		if (_acumAudioClima >= 0.12f)
		{
			_acumAudioClima = 0.0f;
			float torProx = 0.0f;
			if (_tornadoActivo && _tornadoIntensidadVis > 0.05f)
			{
				var cam = GetViewport()?.GetCamera3D();
				Vector3 pRef = cam != null ? cam.GlobalPosition : Vector3.Zero;
				float d = new Vector2(pRef.X - _tornadoPos.X, pRef.Z - _tornadoPos.Z).Length();
				torProx = Mathf.Clamp(1.0f - d / 135.0f, 0.0f, 1.0f) * _tornadoIntensidadVis;
			}
			float factorTechoAudio = JugadorBajoTecho ? 0.58f : 1.0f;
			_mundo?.Gestor?.Audio?.ActualizarAudioClimaExtremo(
				FuerzaViento01 * rafaga * factorTechoAudio,
				IntensidadGranizo * (JugadorBajoTecho ? 0.72f : 1.0f),
				torProx
			);
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!EstaActivo && !_tornadoActivo && FuerzaViento01 < 0.05f) return;

		float dt = (float)delta;
		_acumFisicaClima += dt;
		if (_acumFisicaClima < 0.05f) return; // 20 Hz estables (ahorra CPU Jolt en móvil e Intel HD 4600)
		float step = _acumFisicaClima;
		_acumFisicaClima = 0.0f;

		// Empujar escombros rígidos y corotos por viento y/o vórtice del tornado
		_mundo?.Gestor?.AplicarFuerzasClimaExtremo(
			VectorViento,
			_tornadoActivo && _tornadoIntensidadVis > 0.20f,
			_tornadoPos,
			RadioInfluenciaTornado,
			_tornadoIntensidadVis,
			step
		);

		if (_tornadoActivo && _tornadoIntensidadVis > 0.20f)
		{
			AplicarFisicaTornadoAMundo(step);
		}
	}

	private void ActualizarEventosSorpresivos(float dt, bool esModoReal24h)
	{
		if (!EventosSorpresivosHabilitados || !esModoReal24h)
		{
			if (EsEventoSorpresivo)
			{
				EstablecerTipo(TipoClimaExtremo.Ninguno, esSorpresivo: false);
				_timerDuracionSorpresa = 0.0f;
			}
			return;
		}

		if (EsEventoSorpresivo && EstaActivo)
		{
			_timerDuracionSorpresa -= dt;
			if (_timerDuracionSorpresa <= 0.0f)
			{
				EstablecerTipo(TipoClimaExtremo.Ninguno, esSorpresivo: false);
				_mundo?.Combate?.MostrarAlerta("[CLIMA] El clima extremo en Maracay comienza a despejarse.", 3.0f);
				_timerProximoSorpresa = (float)GD.RandRange(290.0, 510.0);
			}
			return;
		}

		if (!EstaActivo)
		{
			_timerProximoSorpresa -= dt;
			if (_timerProximoSorpresa <= 0.0f)
			{
				// Elegir uno de los 3 eventos extremos de forma orgánica
				float r = GD.Randf();
				TipoClimaExtremo elegido = r < 0.40f
					? TipoClimaExtremo.TormentaElectrica
					: (r < 0.74f ? TipoClimaExtremo.HuracanInundacion : TipoClimaExtremo.TornadoEf4);
				_timerDuracionSorpresa = (float)GD.RandRange(68.0, 96.0);
				EstablecerTipo(elegido, esSorpresivo: true);
			}
		}
	}

	private void ActualizarRayos3D(float dt)
	{
		// Animar los rayos activos (parpadeo realista de descarga de retorno)
		for (int i = 0; i < _rayos.Length; i++)
		{
			var r = _rayos[i];
			if (r == null || !r.Activo) continue;
			r.Edad += dt;
			if (r.Edad >= r.Duracion)
			{
				r.Activo = false;
				r.Nodo.Visible = false;
				continue;
			}
			float t = r.Edad / r.Duracion;
			// Doble pulso eléctrico: pico 0..0.30, bajada 0.30..0.48, re-descarga 0.48..0.70, apagado
			float alpha = t < 0.28f
				? 1.0f
				: (t < 0.46f ? 0.30f : (t < 0.68f ? 0.92f : Mathf.Lerp(0.92f, 0.0f, (t - 0.68f) / 0.32f)));
			r.Mat.AlbedoColor = new Color(0.92f, 0.96f, 1.0f, alpha);
			r.Mat.EmissionEnergyMultiplier = 2.0f + alpha * 5.0f;
		}

		// Temporizador de apagón eléctrico en el alumbrado público
		if (_timerApagon > 0.0f)
		{
			_timerApagon -= dt;
			_faseParpadeoApagon += dt * 26.0f;
			// Al inicio y al restablecerse parpadea brevemente; en medio queda totalmente apagado
			bool parpadeoBorde = _timerApagon < 0.55f && (Mathf.Sin(_faseParpadeoApagon) > 0.15f);
			ApagonElectricoActivo = !parpadeoBorde;
			if (_timerApagon <= 0.0f)
			{
				ApagonElectricoActivo = false;
			}
		}
		else
		{
			ApagonElectricoActivo = false;
		}

		if (!HayRayosActivos) return;

		_timerSiguienteRayo -= dt;
		if (_timerSiguienteRayo <= 0.0f)
		{
			// Tormenta eléctrica mucho más intensa y violenta contra líneas eléctricas y transformadores!
			_timerSiguienteRayo = TipoActivo == TipoClimaExtremo.ApocalipsisTotal
				? (float)GD.RandRange(0.55, 1.35)
				: (float)GD.RandRange(0.85, 2.05);
			DispararRayoDestructivo();
			// 45% probabilidad de segundo impacto encadenado casi simultáneo sobre la red eléctrica!
			if (GD.Randf() < 0.45f)
			{
				DispararRayoDestructivo();
			}
		}
	}

	private void DispararRayoDestructivo()
	{
		if (_mundo == null) return;
		var cam = GetViewport()?.GetCamera3D();
		Vector3 posJugador = _mundo.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual)
			? _mundo.JugadorActual.GlobalPosition
			: (cam != null ? cam.GlobalPosition : Vector3.Zero);

		Vector3 camFwd = cam != null ? -cam.GlobalTransform.Basis.Z : Vector3.Forward;
		camFwd.Y = 0.0f;
		if (camFwd.LengthSquared() < 0.01f) camFwd = Vector3.Forward;
		else camFwd = camFwd.Normalized();

		// Punto candidato (68% en el campo visual frontal para espectáculo real)
		float angBase = Mathf.Atan2(camFwd.Z, camFwd.X);
		float spread = GD.Randf() < 0.68f ? (float)GD.RandRange(-0.95, 0.95) : (float)GD.RandRange(-Math.PI, Math.PI);
		float dist = (float)GD.RandRange(22.0, 88.0);
		Vector3 candidato = new Vector3(
			posJugador.X + Mathf.Cos(angBase + spread) * dist,
			posJugador.Y,
			posJugador.Z + Mathf.Sin(angBase + spread) * dist
		);
		candidato.Y = _mundo.ObtenerAlturaSuelo(candidato.X, candidato.Z);

		Vector3 puntoImpacto = candidato;
		bool impactoAlto = false;
		bool impactoEnEdificio = false;

		// 1. Priorizar FUERTEMENTE postes y líneas eléctricas (82%!) para destruir el tendido y transformadores!
		if (_mundo.Ambientacion != null && GD.Randf() < 0.82f &&
			_mundo.Ambientacion.BuscarObjetivoAltoParaRayo(candidato, 34.0f, out Vector3 objAlto))
		{
			if (objAlto.DistanceTo(posJugador) >= 11.0f)
			{
				puntoImpacto = objAlto;
				impactoAlto = true;
			}
		}

		// 2. O azotea de un edificio cercano
		if (!impactoAlto && GD.Randf() < 0.55f)
		{
			Mundo.EdificioRegistro mejorEd = null;
			float mejorScore = -1.0f;
			foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(candidato, 26.0f))
			{
				if (ed.Destruido) continue;
				Vector3 techo = new Vector3(ed.CentroXZ.X, ed.TopY, ed.CentroXZ.Y);
				if (techo.DistanceTo(posJugador) < 13.0f) continue;
				float score = ed.Alto - techo.DistanceTo(candidato) * 0.25f;
				if (score > mejorScore)
				{
					mejorScore = score;
					mejorEd = ed;
				}
			}
			if (mejorEd != null)
			{
				puntoImpacto = new Vector3(mejorEd.CentroXZ.X, mejorEd.TopY + 0.15f, mejorEd.CentroXZ.Y);
				impactoEnEdificio = true;
			}
		}

		// 3. Construir geometría 3D ramificada del rayo
		var r = _rayos[_indiceRayo];
		_indiceRayo = (_indiceRayo + 1) % _rayos.Length;
		if (r != null)
		{
			ConstruirGeometriaRayo(r.Mesh, puntoImpacto);
			r.Edad = 0.0f;
			r.Duracion = (float)GD.RandRange(0.24, 0.36);
			r.Activo = true;
			r.Nodo.Visible = true;
		}

		// 4. Destello global + daño masivo en tendido eléctrico / transformadores / edificios
		float distReal = posJugador.DistanceTo(puntoImpacto);
		FlashRelampagoExtra = 1.25f;

		if (_mundo.Gestor != null)
		{
			bool golpeoLineaElectrica = _mundo.Ambientacion != null && _mundo.Ambientacion.DestruirLineaElectricaPorRayo(puntoImpacto, _mundo.Gestor);
			if (golpeoLineaElectrica)
			{
				_mundo.Gestor.Audio?.ReproducirTransformadorArco(distReal);
			}

			if (impactoEnEdificio)
			{
				_mundo.Gestor.DetonarExplosion(
					puntoImpacto,
					radio: 7.2f,
					danoMax: 245.0f,
					fuerzaImpulso: 19.0f,
					origen: GestorDestruccion.OrigenExplosion.Terremoto,
					c4InicialEnCadena: 0,
					silenciarAudio: true,
					danoEstructuralMax: 340.0f
				);
			}
			else
			{
				_mundo.Ambientacion?.AplicarExplosionAArbolesYPostes(puntoImpacto, 11.5f, 320.0f, _mundo.Gestor);
				_mundo.Ambientacion?.AplicarExplosionACarros(puntoImpacto, 8.5f, 220.0f, _mundo.Gestor);
				_mundo.Ambientacion?.AplicarExplosionATechos(puntoImpacto, 9.0f, 180.0f, 18.0f, _mundo.Gestor);
				_mundo.Vehiculos?.AplicarExplosionAVehiculos(puntoImpacto, 10.5f, 175.0f, 20.0f, _mundo.Gestor);
				_mundo.Combate?.AplicarExplosionAEnemigos(puntoImpacto, 10.0f, 165.0f, 18.0f);
			}
			_mundo.Gestor.RegistrarZonaFuego(puntoImpacto, 4.2f, 22.0f, 1.25f, "impacto de rayo");
			_mundo.Gestor.CrearFlashLuzTemporal(puntoImpacto + Vector3.Up * 2.8f, 62.0f, 14.5f, 0.34f);

			for (int k = 0; k < 7; k++)
			{
				Vector3 velSp = new Vector3(
					(float)GD.RandRange(-11.0, 11.0),
					(float)GD.RandRange(3.5, 13.5),
					(float)GD.RandRange(-11.0, 11.0)
				);
				_mundo.Gestor.CrearPuffVfx(
					puntoImpacto + Vector3.Up * 0.6f,
					velSp,
					0.36f,
					1.95f,
					0.46f,
					new Color(0.62f, 0.88f, 1.0f, 0.98f),
					esFuego: true
				);
			}
			_mundo.Gestor.Audio?.ReproducirImpactoRayo(distReal);
		}

		if (_mundo.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual))
		{
			float shake = Mathf.Clamp(1.35f / (1.0f + distReal * 0.030f), 0.14f, 1.05f);
			_mundo.JugadorActual.AplicarSacudida(shake);
		}

		// Apagón eléctrico más intenso y prolongado al reventar transformadores y líneas
		if (distReal < 130.0f && GD.Randf() < 0.85f)
		{
			_timerApagon = (float)GD.RandRange(3.0, 6.5);
		}
	}

	private static void ConstruirGeometriaRayo(ImmediateMesh mesh, Vector3 destino)
	{
		mesh.ClearSurfaces();
		mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);

		Vector3 origen = destino + new Vector3(
			(float)GD.RandRange(-24.0, 24.0),
			140.0f,
			(float)GD.RandRange(-24.0, 24.0)
		);

		const int segs = 14;
		Vector3 prev = origen;
		for (int i = 1; i <= segs; i++)
		{
			float t = i / (float)segs;
			Vector3 basePt = origen.Lerp(destino, t);
			float jitterAmp = i == segs ? 0.0f : Mathf.Sin(t * Mathf.Pi) * 6.8f;
			Vector3 curr = basePt + new Vector3(
				(float)GD.RandRange(-jitterAmp, jitterAmp),
				0.0f,
				(float)GD.RandRange(-jitterAmp, jitterAmp)
			);
			float grosor = Mathf.Lerp(0.46f, 0.20f, t);
			EmitirSegmentoCruzado(mesh, prev, curr, grosor);

			// Ramificaciones eléctricas secundarias
			if (i >= 3 && i <= 10 && GD.Randf() < 0.42f)
			{
				Vector3 brPrev = curr;
				Vector3 brDir = new Vector3((float)GD.RandRange(-1.0, 1.0), -1.35f, (float)GD.RandRange(-1.0, 1.0)).Normalized();
				for (int b = 1; b <= 4; b++)
				{
					Vector3 brCurr = brPrev + brDir * (float)GD.RandRange(6.5, 11.5) + new Vector3((float)GD.RandRange(-2.5, 2.5), 0.0f, (float)GD.RandRange(-2.5, 2.5));
					EmitirSegmentoCruzado(mesh, brPrev, brCurr, Mathf.Lerp(0.18f, 0.06f, b / 4.0f));
					brPrev = brCurr;
				}
			}

			prev = curr;
		}

		mesh.SurfaceEnd();
	}

	private static void EmitirSegmentoCruzado(ImmediateMesh mesh, Vector3 a, Vector3 b, float r)
	{
		Vector3 dir = b - a;
		if (dir.LengthSquared() < 0.001f) return;
		Vector3 fwd = dir.Normalized();
		Vector3 refUp = Mathf.Abs(fwd.Y) > 0.92f ? Vector3.Right : Vector3.Up;
		Vector3 right = fwd.Cross(refUp).Normalized() * r;
		Vector3 side = fwd.Cross(right).Normalized() * r;

		// Quad 1 (plano right)
		EmitirQuad(mesh, a - right, a + right, b + right, b - right);
		// Quad 2 perpendicular (plano side) -> visible con grosor desde cualquier dirección 360°
		EmitirQuad(mesh, a - side, a + side, b + side, b - side);
	}

	private static void EmitirQuad(ImmediateMesh mesh, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
	{
		mesh.SurfaceAddVertex(v0);
		mesh.SurfaceAddVertex(v1);
		mesh.SurfaceAddVertex(v2);
		mesh.SurfaceAddVertex(v0);
		mesh.SurfaceAddVertex(v2);
		mesh.SurfaceAddVertex(v3);
	}

	private void ActualizarGranizo(float dt)
	{
		if (_granizoNodo == null || _mmGranizo == null) return;
		bool activo = IntensidadGranizo > 0.04f;
		_granizoNodo.Visible = activo;
		if (!activo)
		{
			_granizoInicializado = false;
			return;
		}

		var cam = GetViewport()?.GetCamera3D();
		Vector3 camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;
		float yBaseSuelo = _mundo != null ? _mundo.ObtenerAlturaSuelo(camPos.X, camPos.Z) : camPos.Y - 1.7f;

		if (!_granizoInicializado)
		{
			for (int i = 0; i < _numGranizos; i++)
			{
				ReiniciarGranizo(i, camPos, aleatorioAltura: true);
			}
			_granizoInicializado = true;
		}

		int activos = Mathf.Clamp((int)(_numGranizos * IntensidadGranizo), 20, _numGranizos);
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0.0f, -500.0f, 0.0f));
		Basis rotBase = Basis.FromEuler(new Vector3(_tiempo * 6.0f, _tiempo * 4.5f, 0.4f));

		for (int i = 0; i < _numGranizos; i++)
		{
			if (i >= activos)
			{
				_mmGranizo.SetInstanceTransform(i, oculto);
				continue;
			}

			Vector3 p = _granizoPos[i];
			Vector3 v = _granizoVel[i];
			v.Y -= 26.0f * dt;
			p += v * dt;

			float dx = p.X - camPos.X;
			float dz = p.Z - camPos.Z;
			if (dx * dx + dz * dz > 26.0f * 26.0f || p.Y < yBaseSuelo - 4.0f)
			{
				ReiniciarGranizo(i, camPos, aleatorioAltura: false);
				p = _granizoPos[i];
			}
			else if (!_granizoReboto[i] && p.Y <= yBaseSuelo + 0.14f)
			{
				// Rebote físico del granizo contra el asfalto
				_granizoReboto[i] = true;
				p.Y = yBaseSuelo + 0.15f;
				v = new Vector3(
					(float)GD.RandRange(-4.5, 4.5),
					(float)GD.RandRange(4.8, 8.8),
					(float)GD.RandRange(-4.5, 4.5)
				);
			}

			_granizoPos[i] = p;
			_granizoVel[i] = v;
			if (_clima != null && _clima.PuntoBajoTechoEdificio(p))
			{
				_mmGranizo.SetInstanceTransform(i, oculto);
			}
			else
			{
				_mmGranizo.SetInstanceTransform(i, new Transform3D(rotBase, p));
			}
		}

		// Sacudida sutil si el jugador está al descubierto bajo granizada intensa
		_cooldownImpactoGranizoJugador = Mathf.Max(0.0f, _cooldownImpactoGranizoJugador - dt);
		if (!JugadorBajoTecho && _cooldownImpactoGranizoJugador <= 0.0f && _mundo?.JugadorActual != null &&
			IsInstanceValid(_mundo.JugadorActual) && !_mundo.JugadorActual.EnVehiculo && !_mundo.JugadorActual.EstaMuerto)
		{
			_cooldownImpactoGranizoJugador = (float)GD.RandRange(1.4, 2.8);
			_mundo.JugadorActual.AplicarSacudida(0.08f * IntensidadGranizo);
		}
	}

	private void ReiniciarGranizo(int i, Vector3 camPos, bool aleatorioAltura)
	{
		_granizoPos[i] = new Vector3(
			camPos.X + (float)GD.RandRange(-21.0, 21.0) - VectorViento.X * 0.45f,
			camPos.Y + (aleatorioAltura ? (float)GD.RandRange(-1.0, 19.0) : (float)GD.RandRange(14.0, 21.0)),
			camPos.Z + (float)GD.RandRange(-21.0, 21.0) - VectorViento.Z * 0.45f
		);
		_granizoVel[i] = new Vector3(
			VectorViento.X * 0.65f + (float)GD.RandRange(-1.5, 1.5),
			-(float)GD.RandRange(21.0, 29.0),
			VectorViento.Z * 0.65f + (float)GD.RandRange(-1.5, 1.5)
		);
		_granizoReboto[i] = false;
	}

	private void ActualizarRafagasVientoVis(float dt)
	{
		if (_vientoVisNodo == null || _mmVientoVis == null) return;
		bool vis = FuerzaViento01 > 0.36f;
		_vientoVisNodo.Visible = vis;
		if (!vis)
		{
			_rafagasInicializadas = false;
			return;
		}

		var cam = GetViewport()?.GetCamera3D();
		Vector3 camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;
		Vector3 dirV = VectorViento.LengthSquared() > 0.01f ? VectorViento.Normalized() : Vector3.Right;
		float yawV = Mathf.Atan2(-dirV.Z, dirV.X);
		Basis rotV = Basis.FromEuler(new Vector3(0.0f, yawV, 0.0f));
		Transform3D oculto = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), new Vector3(0.0f, -500.0f, 0.0f));

		if (!_rafagasInicializadas)
		{
			for (int i = 0; i < _numRafagasVis; i++)
			{
				_rafagasPos[i] = camPos + new Vector3(
					(float)GD.RandRange(-24.0, 24.0),
					(float)GD.RandRange(-1.0, 12.0),
					(float)GD.RandRange(-24.0, 24.0)
				);
			}
			_rafagasInicializadas = true;
		}

		float spdBase = 16.0f + FuerzaViento01 * 24.0f;
		int activos = Mathf.Clamp((int)(_numRafagasVis * FuerzaViento01), 12, _numRafagasVis);
		for (int i = 0; i < _numRafagasVis; i++)
		{
			if (i >= activos)
			{
				_mmVientoVis.SetInstanceTransform(i, oculto);
				continue;
			}
			Vector3 p = _rafagasPos[i] + dirV * (spdBase * _rafagasVelMul[i] * dt);
			p.Y += Mathf.Sin(_tiempo * 3.5f + i) * 0.8f * dt;
			if (p.DistanceSquaredTo(camPos) > 27.0f * 27.0f)
			{
				p = camPos - dirV * 21.0f + new Vector3(
					(float)GD.RandRange(-18.0, 18.0),
					(float)GD.RandRange(-0.5, 11.0),
					(float)GD.RandRange(-18.0, 18.0)
				);
			}
			_rafagasPos[i] = p;
			if (_clima != null && _clima.PuntoBajoTechoEdificio(p))
			{
				_mmVientoVis.SetInstanceTransform(i, oculto);
			}
			else
			{
				_mmVientoVis.SetInstanceTransform(i, new Transform3D(rotV, p));
			}
		}
	}

	private void ActualizarInundacion(float dt, Color colorHorizonte)
	{
		if (_inundacionNodo == null) return;
		bool vis = NivelInundacion > 0.02f;
		_inundacionNodo.Visible = vis;
		if (!vis) return;

		var cam = GetViewport()?.GetCamera3D();
		Vector3 refPos = _mundo?.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual)
			? _mundo.JugadorActual.GlobalPosition
			: (cam != null ? cam.GlobalPosition : Vector3.Zero);

		Vector2 curXZ = new Vector2(refPos.X, refPos.Z);
		if (curXZ.DistanceSquaredTo(_inundCentroXZ) > 16.0f * 16.0f)
		{
			ReconstruirMallaInundacionEn(curXZ);
		}

		if (_matInundacion != null)
		{
			_matInundacion.SetShaderParameter("tiempo", _tiempo);
			_matInundacion.SetShaderParameter("nivel", NivelInundacion);
			_matInundacion.SetShaderParameter("altura_extra", NivelInundacion * 0.24f);
			_matInundacion.SetShaderParameter("flash_relampago", FlashRelampagoExtra);
			_matInundacion.SetShaderParameter("color_cielo", colorHorizonte);
		}
	}

	private void ActualizarTornadoVisualYMovimiento(float dt, float luzDia)
	{
		if (_tornadoRaiz == null) return;

		float objVis = _tornadoActivo ? 1.0f : 0.0f;
		_tornadoIntensidadVis = Mathf.MoveToward(_tornadoIntensidadVis, objVis, dt * 0.45f);
		bool vis = _tornadoIntensidadVis > 0.02f;
		_tornadoRaiz.Visible = vis;
		if (!vis) return;

		if (_tornadoActivo)
		{
			// Desplazamiento orgánico serpenteando por las calles cerca del jugador
			float giro = Mathf.Sin(_tiempo * 0.42f) * 0.45f * dt;
			_tornadoDir = _tornadoDir.Rotated(giro).Normalized();

			if (_mundo?.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual))
			{
				Vector2 toJug = new Vector2(
					_mundo.JugadorActual.GlobalPosition.X - _tornadoPos.X,
					_mundo.JugadorActual.GlobalPosition.Z - _tornadoPos.Z
				);
				float dJug = toJug.Length();
				if (dJug > 115.0f)
				{
					// Vuelve suavemente hacia el sector del jugador para nunca perderse lejos
					_tornadoDir = _tornadoDir.Lerp(toJug / dJug, Mathf.Clamp(dt * 0.85f, 0.0f, 1.0f)).Normalized();
				}
				else if (dJug < 18.0f)
				{
					// Desvío leve para que pase rozando / barriendo en vez de quedarse eternamente clavado sobre el spawn
					Vector2 tang = new Vector2(-toJug.Y, toJug.X).Normalized();
					_tornadoDir = _tornadoDir.Lerp(tang, Mathf.Clamp(dt * 0.55f, 0.0f, 1.0f)).Normalized();
				}
			}

			float velTor = 5.4f;
			_tornadoPos.X += _tornadoDir.X * velTor * dt;
			_tornadoPos.Z += _tornadoDir.Y * velTor * dt;
			if (_mundo != null)
			{
				float yObj = _mundo.ObtenerAlturaSuelo(_tornadoPos.X, _tornadoPos.Z);
				_tornadoPos.Y = Mathf.Lerp(_tornadoPos.Y, yObj, Mathf.Clamp(dt * 4.0f, 0.0f, 1.0f));
			}
			_tornadoRaiz.GlobalPosition = _tornadoPos;
		}

		if (_matTornado != null)
		{
			_matTornado.SetShaderParameter("tiempo", _tiempo);
			_matTornado.SetShaderParameter("intensidad", _tornadoIntensidadVis);
			_matTornado.SetShaderParameter("flash_relampago", FlashRelampagoExtra);
			_matTornado.SetShaderParameter("luz_dia", luzDia);
		}
		if (_tornadoNubePared != null)
		{
			_tornadoNubePared.RotateY(dt * 0.85f);
		}

		// Actualizar órbita ascendente del anillo de escombros del tornado
		if (_mmTornadoEscombros != null)
		{
			for (int i = 0; i < _numEscombrosTornado; i++)
			{
				_torEscAng[i] += _torEscVelAng[i] * dt;
				_torEscAlt[i] += (4.8f + (i % 5) * 0.9f) * dt;
				if (_torEscAlt[i] > 56.0f) _torEscAlt[i] = 1.0f;

				float hFrac = _torEscAlt[i] / 56.0f;
				float rad = Mathf.Lerp(4.2f, 20.5f, hFrac) + (_torEscRad[i] * 0.16f);
				float ang = _torEscAng[i];
				Vector3 posLoc = new Vector3(Mathf.Cos(ang) * rad, _torEscAlt[i], Mathf.Sin(ang) * rad);
				Basis b = Basis.FromEuler(new Vector3(ang * 1.7f, ang * 2.3f, ang * 0.9f))
					.Scaled(Vector3.One * (_torEscEscala[i] * _tornadoIntensidadVis));
				_mmTornadoEscombros.SetInstanceTransform(i, new Transform3D(b, posLoc));
			}
		}
	}

	private void AplicarFisicaTornadoAMundo(float dt)
	{
		if (_mundo == null) return;
		Vector3 c = _tornadoPos;
		float rMax = RadioInfluenciaTornado;
		float rSq = rMax * rMax;

		// 1. Vehículos urbanos (RigidBody3D): succión, giro y elevación realista por masa (acotado para mantener Phys < 20ms)
		var vehs = _mundo.Vehiculos?.ObtenerVehiculosActivos();
		if (vehs != null)
		{
			float rVeh = _esMovil ? 34.0f : rMax;
			float rVehSq = rVeh * rVeh;
			int maxVehActivos = _esMovil ? 4 : 8;
			int vehMovidos = 0;
			for (int i = 0; i < vehs.Count && vehMovidos < maxVehActivos; i++)
			{
				var v = vehs[i];
				if (v == null || !IsInstanceValid(v) || v.Desintegrado) continue;
				Vector3 p = v.GlobalPosition;
				float dx = c.X - p.X;
				float dz = c.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq > rVehSq || p.Y > c.Y + 40.0f) continue;
				vehMovidos++;

				float dist = Mathf.Sqrt(dSq);
				float factor = Mathf.Clamp(1.0f - dist / rVeh, 0.0f, 1.0f);
				float fSq = factor * factor;
				Vector3 hacia = dist > 0.35f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
				Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);

				v.DespertarFisica();
				float pesoFactor = v.EsAutobus ? 0.30f : 1.0f;
				float lift = dist < 17.5f ? (22.0f * (1.0f - dist / 17.5f) * pesoFactor) : (3.5f * fSq * pesoFactor);
				Vector3 acel = (hacia * (16.5f * factor) + tang * (24.0f * fSq) + Vector3.Up * lift) * pesoFactor * _tornadoIntensidadVis;

				if (v.LinearVelocity.Length() < 23.0f)
				{
					v.ApplyCentralImpulse(acel * v.Mass * dt);
				}
				v.ApplyTorqueImpulse(new Vector3(tang.X * 0.45f, 1.0f, tang.Z * 0.45f) * (v.Mass * 2.2f * fSq * pesoFactor * dt));
			}
		}

		// 2. Motos urbanas (CharacterBody3D)
		var motos = _mundo.ObtenerMotos();
		if (motos != null)
		{
			for (int i = 0; i < motos.Count; i++)
			{
				var m = motos[i];
				if (m == null || !IsInstanceValid(m) || m.Destruida) continue;
				Vector3 p = m.GlobalPosition;
				float dx = c.X - p.X;
				float dz = c.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq > rSq || p.Y > c.Y + 35.0f) continue;

				float dist = Mathf.Sqrt(dSq);
				float factor = Mathf.Clamp(1.0f - dist / rMax, 0.0f, 1.0f);
				Vector3 hacia = dist > 0.35f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
				Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
				float lift = dist < 15.0f ? 18.0f * (1.0f - dist / 15.0f) : 0.0f;
				Vector3 dVel = (hacia * (12.0f * factor) + tang * (16.5f * factor * factor) + Vector3.Up * lift) * dt * _tornadoIntensidadVis;
				m.AplicarFuerzaClima(dVel, 2.2f * factor * factor * dt);
			}
		}

		// 3. Civiles y enemigos cercanos: pánico y arrastre ciclónico
		var civiles = _mundo.Ambientacion?.ObtenerCivilesPanico();
		if (civiles != null)
		{
			for (int i = 0; i < civiles.Count; i++)
			{
				var cv = civiles[i];
				if (cv == null || !IsInstanceValid(cv) || cv.Muerto) continue;
				Vector3 p = cv.GlobalPosition;
				float dx = c.X - p.X;
				float dz = c.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq > 55.0f * 55.0f) continue;

				if (dSq > 30.0f * 30.0f)
				{
					cv.ReaccionarAExplosion(c, 58.0f);
					continue;
				}
				float dist = Mathf.Sqrt(dSq);
				float factor = Mathf.Clamp(1.0f - dist / 30.0f, 0.0f, 1.0f);
				Vector3 hacia = dist > 0.35f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
				Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
				cv.Velocity += (hacia * (11.0f * factor) + tang * (15.0f * factor) + Vector3.Up * (dist < 13.0f ? 14.0f : 2.0f) * factor) * dt;
			}
		}

		var enemigos = _mundo.Combate?.ObtenerEnemigosVivos();
		if (enemigos != null)
		{
			for (int i = 0; i < enemigos.Count; i++)
			{
				var en = enemigos[i];
				if (en == null || !IsInstanceValid(en)) continue;
				Vector3 p = en.GlobalPosition;
				float dx = c.X - p.X;
				float dz = c.Z - p.Z;
				float dSq = dx * dx + dz * dz;
				if (dSq > 32.0f * 32.0f) continue;
				float dist = Mathf.Sqrt(dSq);
				float factor = Mathf.Clamp(1.0f - dist / 32.0f, 0.0f, 1.0f);
				Vector3 hacia = dist > 0.35f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
				Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
				en.Velocity += (hacia * (10.5f * factor) + tang * (14.5f * factor) + Vector3.Up * (dist < 13.0f ? 13.0f : 1.5f) * factor) * dt;
			}
		}

		// 4. Daño periódico a árboles, postes, tanques de agua en techos y fachadas destructibles al paso del embudo
		_acumDanoTornado += dt;
		if (_acumDanoTornado >= 0.72f)
		{
			_acumDanoTornado = 0.0f;
			_mundo.Ambientacion?.AplicarExplosionAArbolesYPostes(c, 14.5f, 88.0f, _mundo.Gestor);
			_mundo.Ambientacion?.AplicarExplosionATechos(c + Vector3.Up * 6.5f, 15.5f, 75.0f, 14.0f, _mundo.Gestor);
			// Polvo base levantado
			_mundo.Gestor?.CrearPuffVfx(
				c + new Vector3((float)GD.RandRange(-5.0, 5.0), 0.8f, (float)GD.RandRange(-5.0, 5.0)),
				Vector3.Up * 6.5f,
				1.4f,
				6.2f,
				0.95f,
				new Color(0.24f, 0.22f, 0.19f, 0.42f),
				esFuego: false
			);
		}

		// 4B. DESTRUCCIÓN ESTRUCTURAL REAL AL PASO DEL TORNADO EF-4 (JAMÁS pasa intacto por una casa!)
		// Evalúa cada 0.42s (~2.2m de avance) SIN depender del conteo histórico total _edificiosDestructibles.Count!
		_acumDanoEdifTornado += dt;
		float intervaloEdif = _esMovil ? 0.65f : 0.42f;
		if (_acumDanoEdifTornado >= intervaloEdif)
		{
			_acumDanoEdifTornado = 0.0f;
			float radioNucleoCasa = _esMovil ? 7.2f : 8.8f;
			int casasGolpeadas = 0;
			int maxCasasTick = _esMovil ? 1 : 2;
			bool detonoEnPaso = false;

			// 1) Detectar TODA casa/edificio intacto tocado por el embudo del tornado y convertirlo + destruirlo al instante
			foreach (var ed in _mundo.ObtenerEdificiosCercanosEnChunks(c, 18.0f))
			{
				if (casasGolpeadas >= maxCasasTick) break;
				if (ed == null || ed.Destruido) continue;

				float qx = Mathf.Clamp(c.X, ed.MinX, ed.MaxX);
				float qz = Mathf.Clamp(c.Z, ed.MinZ, ed.MaxZ);
				float dxE = c.X - qx;
				float dzE = c.Z - qz;
				float distAabb = Mathf.Sqrt(dxE * dxE + dzE * dzE);
				if (distAabb > radioNucleoCasa) continue;

				var edDest = _mundo.ConvertirADestructiblePorId(ed.Id);
				if (edDest == null || !IsInstanceValid(edDest)) continue;

				casasGolpeadas++;
				detonoEnPaso = true;
				Vector3 puntoImpacto = new Vector3(
					Mathf.Lerp(qx, ed.CentroXZ.X, 0.35f),
					Mathf.Lerp(ed.BaseY + 1.5f, ed.TopY, 0.45f),
					Mathf.Lerp(qz, ed.CentroXZ.Y, 0.35f)
				);

				_mundo.Gestor?.DetonarExplosion(
					puntoImpacto,
					radio: _esMovil ? 10.5f : 13.8f,
					danoMax: 360.0f,
					fuerzaImpulso: 34.0f,
					origen: GestorDestruccion.OrigenExplosion.Terremoto,
					c4InicialEnCadena: 0,
					silenciarAudio: true,
					danoEstructuralMax: 760.0f
				);

				// Si el vórtice pasa directamente por encima/dentro de la vivienda -> derrumbe total garantizado!
				if (distAabb <= 4.4f && IsInstanceValid(edDest) && !edDest.Colapsado)
				{
					edDest.ForzarDerrumbePorTerremoto(_mundo.Gestor);
				}

				_mundo.Gestor?.CrearPuffVfx(
					puntoImpacto + Vector3.Up * 2.0f,
					Vector3.Up * 11.5f,
					3.2f, 13.5f, 1.8f,
					new Color(0.42f, 0.36f, 0.30f, 0.72f),
					esFuego: false
				);
				TelemetriaLive.Info("TORNADO_EF4", $"Tornado EF-4 destruye Ed#{ed.Id} (distBorde={distAabb:F1}m, colapsado={edDest.Colapsado}) en ({c.X:F1},{c.Z:F1})");
			}

			// 2) Rematar edificios ya parcialmente dañados que sigan bajo el embudo sin colapsar
			if (casasGolpeadas < maxCasasTick)
			{
				foreach (var edDest in _mundo.ObtenerEdificiosDestructibles())
				{
					if (casasGolpeadas >= maxCasasTick) break;
					if (edDest == null || !IsInstanceValid(edDest) || edDest.Colapsado || edDest.Registro == null) continue;
					var r = edDest.Registro;
					float qx = Mathf.Clamp(c.X, r.MinX, r.MaxX);
					float qz = Mathf.Clamp(c.Z, r.MinZ, r.MaxZ);
					float distAabb = Mathf.Sqrt((c.X - qx) * (c.X - qx) + (c.Z - qz) * (c.Z - qz));
					if (distAabb > radioNucleoCasa) continue;

					casasGolpeadas++;
					detonoEnPaso = true;
					Vector3 pGolpe = new Vector3(qx, r.BaseY + Mathf.Min(3.5f, r.Alto * 0.5f), qz);
					_mundo.Gestor?.DetonarExplosion(
						pGolpe,
						radio: _esMovil ? 10.5f : 13.5f,
						danoMax: 340.0f,
						fuerzaImpulso: 32.0f,
						origen: GestorDestruccion.OrigenExplosion.Terremoto,
						c4InicialEnCadena: 0,
						silenciarAudio: true,
						danoEstructuralMax: 720.0f
					);
					if (distAabb <= 4.8f && IsInstanceValid(edDest) && !edDest.Colapsado)
					{
						edDest.ForzarDerrumbePorTerremoto(_mundo.Gestor);
					}
				}
			}

			if (detonoEnPaso)
			{
				_mundo.Ambientacion?.AplicarExplosionACarros(c, 13.5f, 240.0f, _mundo.Gestor);
				_mundo.ParqueSantos?.AplicarExplosionAReja(c, 14.0f, 320.0f, 22.0f, _mundo.Gestor);
				_mundo.ParqueSantos?.AplicarExplosionAMobiliario(c, 14.0f, 320.0f, 22.0f, _mundo.Gestor);
			}
		}

		// 5. Sacudida de cámara del jugador según cercanía al tornado
		if (_mundo.JugadorActual != null && IsInstanceValid(_mundo.JugadorActual))
		{
			float dJ = new Vector2(_mundo.JugadorActual.GlobalPosition.X - c.X, _mundo.JugadorActual.GlobalPosition.Z - c.Z).Length();
			if (dJ < 62.0f)
			{
				float s = Mathf.Clamp((1.0f - dJ / 62.0f) * 0.26f, 0.0f, 0.26f);
				_mundo.JugadorActual.AplicarSacudida(s);
			}
		}
	}

	private void ActualizarChequeoTechoJugador()
	{
		var jug = _mundo?.JugadorActual;
		if (jug == null || !IsInstanceValid(jug) || jug.EnModoDron)
		{
			JugadorBajoTecho = false;
			return;
		}
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null)
		{
			JugadorBajoTecho = false;
			return;
		}
		Vector3 desde = jug.GlobalPosition + Vector3.Up * 1.45f;
		var q = PhysicsRayQueryParameters3D.Create(desde, desde + Vector3.Up * 18.0f, 1u);
		var hit = space.IntersectRay(q);
		JugadorBajoTecho = hit.Count > 0;
	}

	/// <summary>
	/// Devuelve la aceleración/empuje vectorial que el clima extremo ejerce sobre el jugador a pie.
	/// Bajo techo sólido (dentro de una casa/edificio) el viento y el granizo quedan bloqueados.
	/// </summary>
	public Vector3 CalcularEmpujeJugadorPie(Vector3 posJugador, out bool enNucleoTornado)
	{
		enNucleoTornado = false;
		if (JugadorBajoTecho || (!EstaActivo && !_tornadoActivo && FuerzaViento01 < 0.05f))
			return Vector3.Zero;

		Vector3 empuje = Vector3.Zero;

		// Empuje lateral de viento huracanado (perceptible y cinematográfico, nunca injugable)
		if (FuerzaViento01 > 0.30f)
		{
			empuje += VectorViento * 0.24f;
		}

		// Succión y elevación del Tornado EF-4 si el jugador se acerca al embudo
		if (_tornadoActivo && _tornadoIntensidadVis > 0.20f)
		{
			float dx = _tornadoPos.X - posJugador.X;
			float dz = _tornadoPos.Z - posJugador.Z;
			float dSq = dx * dx + dz * dz;
			if (dSq < RadioInfluenciaTornado * RadioInfluenciaTornado)
			{
				float dist = Mathf.Sqrt(dSq);
				float factor = Mathf.Clamp(1.0f - dist / RadioInfluenciaTornado, 0.0f, 1.0f);
				Vector3 hacia = dist > 0.35f ? new Vector3(dx / dist, 0.0f, dz / dist) : Vector3.Right;
				Vector3 tang = new Vector3(-hacia.Z, 0.0f, hacia.X);
				empuje += (hacia * (12.5f * factor) + tang * (14.0f * factor * factor)) * _tornadoIntensidadVis;

				if (dist < 13.5f)
				{
					enNucleoTornado = true;
					float fNucleo = Mathf.Clamp(1.0f - dist / 13.5f, 0.0f, 1.0f);
					empuje.Y += (15.5f + fNucleo * 11.0f) * _tornadoIntensidadVis;
				}
			}
		}

		return empuje;
	}
}

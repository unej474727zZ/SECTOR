using Godot;
using System.Collections.Generic;

/// <summary>
/// Pantalla de Smart TV conectable al relay de streaming del VPS (TvStreamingManager):
/// - Arranca con el shader de Ruido Cósmico (0% CPU/red mientras nadie la mire).
/// - Se activa automáticamente solo cuando el jugador entra al rango y mira de frente.
/// - En Casa #70 (PermiteControlRemoto = true) permite cambiar canal o escribir/pegar cualquier URL en vivo.
/// - Si pertenece a un CorotoReactivo destruido, apaga la señal de inmediato.
/// </summary>
public partial class TvPantallaLive : Node3D
{
	private static readonly List<TvPantallaLive> _todas = new();
	public static IReadOnlyList<TvPantallaLive> TodasLasPantallas => _todas;

	public string CanalId { get; private set; } = "playstation";
	public string NombreDisplay { get; private set; } = "SMART TV";
	public bool EsCasa70 { get; private set; } = false;
	public bool PermiteControlRemoto { get; private set; } = false;
	public float RangoActivacion { get; private set; } = 18.0f;
	public CorotoReactivo CorotoPadre { get; private set; }
	public bool EstaReproduciendo { get; private set; } = false;

	private MeshInstance3D _pantallaMesh;
	private StandardMaterial3D _matLive;
	private MeshInstance3D _ledEstado;
	private StandardMaterial3D _matLed;

	public bool EstaOperativa
	{
		get
		{
			if (!IsInsideTree() || !IsVisibleInTree()) return false;
			if (CorotoPadre != null && (!GodotObject.IsInstanceValid(CorotoPadre) || CorotoPadre.Destruido)) return false;
			return true;
		}
	}

	public Vector3 DireccionFrontalWorld => GlobalTransform.Basis.Z.Normalized();

	public void Inicializar(
		string canalId,
		string nombreDisplay,
		Vector2 tamPantalla,
		bool esCasa70 = false,
		bool permiteControlRemoto = false,
		float rangoActivacion = 18.0f,
		CorotoReactivo corotoPadre = null,
		MeshInstance3D meshExistente = null,
		bool crearColliderControl = false)
	{
		BibliotecaInteriores.AsegurarInicializado();
		CanalId = string.IsNullOrWhiteSpace(canalId) ? "playstation" : canalId.Trim().ToLowerInvariant();
		NombreDisplay = string.IsNullOrWhiteSpace(nombreDisplay) ? "SMART TV" : nombreDisplay;
		EsCasa70 = esCasa70;
		PermiteControlRemoto = permiteControlRemoto;
		RangoActivacion = Mathf.Max(6.0f, rangoActivacion);
		CorotoPadre = corotoPadre;

		if (meshExistente != null)
		{
			_pantallaMesh = meshExistente;
		}
		else
		{
			_pantallaMesh = new MeshInstance3D
			{
				Name = "PantallaLiveQuad",
				Mesh = new QuadMesh { Size = tamPantalla },
				MaterialOverride = BibliotecaInteriores.MatPantallaTvRuidoCosmico,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				VisibilityRangeEnd = Mathf.Max(34.0f, rangoActivacion + 16.0f)
			};
			AddChild(_pantallaMesh);
		}

		_matLive = new StandardMaterial3D
		{
			AlbedoColor = Colors.White,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Roughness = 0.25f,
			Metallic = 0.0f
		};

		if (crearColliderControl)
		{
			var colBody = new StaticBody3D { Name = "ColControlTv" };
			colBody.CollisionLayer = 1;
			colBody.CollisionMask = 1;
			colBody.SetMeta("tv_pantalla_live", true);
			colBody.AddChild(new CollisionShape3D
			{
				Position = new Vector3(0.0f, 0.0f, -0.02f),
				Shape = new BoxShape3D { Size = new Vector3(tamPantalla.X + 0.08f, tamPantalla.Y + 0.08f, 0.12f) }
			});
			AddChild(colBody);

			_matLed = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.20f, 0.85f, 1.0f),
				EmissionEnabled = true,
				Emission = new Color(0.20f, 0.85f, 1.0f),
				EmissionEnergyMultiplier = 2.2f,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
			};
			_ledEstado = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.045f, 0.012f, 0.012f) },
				Position = new Vector3(tamPantalla.X * 0.44f, -tamPantalla.Y * 0.5f - 0.020f, 0.008f),
				MaterialOverride = _matLed,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			};
			AddChild(_ledEstado);
		}
	}

	public override void _EnterTree()
	{
		if (!_todas.Contains(this)) _todas.Add(this);
	}

	public override void _ExitTree()
	{
		_todas.Remove(this);
	}

	public static TvPantallaLive ResolverDesdeCollider(Node col)
	{
		Node cur = col;
		int depth = 0;
		while (cur != null && depth < 6)
		{
			if (cur is TvPantallaLive tv) return tv;
			cur = cur.GetParent();
			depth++;
		}
		return null;
	}

	public void EstablecerCanal(string nuevoCanalId)
	{
		CanalId = string.IsNullOrWhiteSpace(nuevoCanalId) ? "cosmic" : nuevoCanalId.Trim().ToLowerInvariant();
		if (CanalId == "cosmic")
		{
			MostrarRuidoCosmico();
		}
	}

	public void AplicarTexturaEnVivo(ImageTexture tex)
	{
		if (_pantallaMesh == null || !GodotObject.IsInstanceValid(_pantallaMesh)) return;
		if (tex == null)
		{
			MostrarRuidoCosmico();
			return;
		}
		_matLive.AlbedoTexture = tex;
		if (_pantallaMesh.MaterialOverride != _matLive)
		{
			_pantallaMesh.MaterialOverride = _matLive;
		}
		EstaReproduciendo = true;
		if (_matLed != null)
		{
			_matLed.AlbedoColor = new Color(0.18f, 1.0f, 0.46f);
			_matLed.Emission = new Color(0.18f, 1.0f, 0.46f);
		}
	}

	public void MostrarRuidoCosmico()
	{
		if (_pantallaMesh != null && GodotObject.IsInstanceValid(_pantallaMesh))
		{
			if (_pantallaMesh.MaterialOverride != BibliotecaInteriores.MatPantallaTvRuidoCosmico)
			{
				_pantallaMesh.MaterialOverride = BibliotecaInteriores.MatPantallaTvRuidoCosmico;
			}
		}
		EstaReproduciendo = false;
		if (_matLed != null)
		{
			_matLed.AlbedoColor = new Color(1.0f, 0.35f, 0.20f);
			_matLed.Emission = new Color(1.0f, 0.35f, 0.20f);
		}
	}
}

using Godot;
using System;

/// <summary>
/// Lámina de vidrio real semitransparente y destructible montada en los vanos reales de ventanas
/// de los edificios dentro de la Burbuja Activa.
/// Permite ver el interior con corotos y se rompe al primer disparo, explosión, salto o choque.
/// </summary>
public partial class VidrioRompible : StaticBody3D
{
	public int EdificioId { get; private set; }
	public int IndiceVidrio { get; private set; }
	public bool Roto { get; private set; } = false;
	public float Hp { get; private set; } = 8.0f;
	public Vector2 Dimensiones { get; private set; } = new Vector2(1.2f, 1.15f);

	private InterioresManager _manager;
	private MeshInstance3D _mallaVidrio;
	private CollisionShape3D _colision;

	public void Inicializar(
		int edificioId,
		int indiceVidrio,
		Vector3 posicionCentro,
		Basis rotacion,
		float ancho,
		float alto,
		InterioresManager manager)
	{
		BibliotecaInteriores.AsegurarInicializado();
		EdificioId = edificioId;
		IndiceVidrio = indiceVidrio;
		Dimensiones = new Vector2(ancho, alto);
		_manager = manager;

		Name = $"Vidrio_{edificioId}_{indiceVidrio}";
		Transform = new Transform3D(rotacion, posicionCentro);

		// 1 solo BoxMesh delgado semitransparente (12 tris, CastShadow = Off, culling agresivo en móvil)
		bool esMovil = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		_mallaVidrio = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(ancho, alto, 0.025f) },
			MaterialOverride = BibliotecaInteriores.MatVidrioVentana,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = esMovil ? 32.0f : 75.0f
		};
		AddChild(_mallaVidrio);

		_colision = new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(ancho, alto, 0.07f) }
		};
		AddChild(_colision);
	}

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 direccion, GestorDestruccion gestor)
	{
		if (Roto) return false;
		Hp -= dano;
		if (Hp <= 0.0f)
		{
			Romper(puntoImpacto, direccion, gestor);
			return true;
		}
		return false;
	}

	public void Romper(Vector3 puntoImpacto, Vector3 direccion, GestorDestruccion gestor)
	{
		if (Roto) return;
		Roto = true;

		Vector3 centro = GlobalPosition;
		Vector3 dir = direccion.LengthSquared() > 0.01f ? direccion.Normalized() : -GlobalTransform.Basis.Z;

		gestor?.Audio?.ReproducirVidrioRoto(centro);
		gestor?.CrearPuffVfx(
			centro,
			dir * 1.8f + Vector3.Up * 0.4f,
			0.28f,
			1.35f,
			0.35f,
			new Color(0.84f, 0.94f, 1.0f, 0.65f),
			false
		);

		// Generar 4 fragmentos livianos de vidrio en el pool compartido Jolt
		if (gestor != null)
		{
			int numShards = 4;
			for (int i = 0; i < numShards; i++)
			{
				Vector3 off = GlobalTransform.Basis.X * (float)GD.RandRange(-Dimensiones.X * 0.35, Dimensiones.X * 0.35)
							+ Vector3.Up * (float)GD.RandRange(-Dimensiones.Y * 0.35, Dimensiones.Y * 0.35);
				Vector3 tam = new Vector3((float)GD.RandRange(0.14, 0.30), (float)GD.RandRange(0.12, 0.28), 0.024f);
				Vector3 vel = dir * (float)GD.RandRange(3.0, 7.5)
							+ Vector3.Up * (float)GD.RandRange(0.6, 2.4)
							+ GlobalTransform.Basis.X * (float)GD.RandRange(-2.0, 2.0);
				gestor.SpawnFragmentoVidrio(centro + off, tam, BibliotecaInteriores.MatVidrioRotoShard, vel);
			}
		}

		_manager?.RegistrarVidrioRoto(EdificioId, IndiceVidrio);
		QueueFree();
	}
}

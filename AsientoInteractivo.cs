using Godot;
using System.Collections.Generic;

/// <summary>
/// Mueble con plazas interactivas para sentarse (sofá de 3 puestos, sillón individual, sillas).
/// Al acercarse y pulsar [E] / USAR, alinea el avatar sobre el cojín con las animaciones
/// sit_enter / sit_idle / sit_talking / sit_exit y orienta la vista hacia el televisor o frente del mueble.
/// </summary>
public partial class AsientoInteractivo : StaticBody3D
{
	public readonly struct PlazaAsiento
	{
		public readonly Vector3 OffsetLocalAncla;
		public readonly Vector3 OffsetLocalSalida;

		public PlazaAsiento(Vector3 ancla, Vector3 salida)
		{
			OffsetLocalAncla = ancla;
			OffsetLocalSalida = salida;
		}
	}

	public string NombreDisplay { get; private set; } = "SOFÁ";
	public TvPantallaLive TvAsociado { get; set; }

	private readonly List<PlazaAsiento> _plazas = new();

	public void Inicializar(string nombreDisplay, Vector3 tamColision, Vector3 offsetColision, IEnumerable<PlazaAsiento> plazas, TvPantallaLive tvAsociado = null)
	{
		NombreDisplay = string.IsNullOrWhiteSpace(nombreDisplay) ? "SOFÁ" : nombreDisplay;
		TvAsociado = tvAsociado;
		Name = $"Asiento_{NombreDisplay.Replace(" ", "_")}";
		CollisionLayer = 1;
		CollisionMask = 1;
		SetMeta("asiento_interactivo", true);

		_plazas.Clear();
		if (plazas != null) _plazas.AddRange(plazas);
		if (_plazas.Count == 0)
		{
			// Respaldo: 1 plaza frontal (+Z es el frente de sofa_3puestos.glb / sillon_individual.glb)
			_plazas.Add(new PlazaAsiento(new Vector3(0.0f, 0.0f, 0.30f), new Vector3(0.0f, 0.0f, 0.85f)));
		}

		AddChild(new CollisionShape3D
		{
			Position = offsetColision,
			Shape = new BoxShape3D { Size = tamColision }
		});
	}

	public static AsientoInteractivo ResolverDesdeCollider(Node col)
	{
		Node cur = col;
		int depth = 0;
		while (cur != null && depth < 6)
		{
			if (cur is AsientoInteractivo a) return a;
			cur = cur.GetParent();
			depth++;
		}
		return null;
	}

	/// <summary>
	/// Devuelve la plaza libre más cercana al jugador:
	/// - posAncla: origen del CharacterBody3D (suelo Y) para que la cadera en sit_idle (Z=-0.32 local del esqueleto = +0.32 detrás del avatar)
	///   caiga exactamente sobre el cojín y los pies apoyen en el piso.
	/// - yawJugador: rotación Y del jugador mirando al frente del sofá (+Z del asiento = -Z del jugador).
	/// - posSalida: punto seguro delante del sofá al levantarse.
	/// </summary>
	public void ObtenerPlazaMasCercana(Vector3 posJugador, out Vector3 posAncla, out float yawJugador, out Vector3 posSalida)
	{
		Transform3D xf = GlobalTransform;
		Vector3 fwdAsiento = xf.Basis.Z;
		fwdAsiento.Y = 0.0f;
		if (fwdAsiento.LengthSquared() < 1e-4f) fwdAsiento = Vector3.Back;
		fwdAsiento = fwdAsiento.Normalized();

		// El jugador mira hacia -Z local; para mirar hacia fwdAsiento, Rotation.Y = Atan2(-fwd.X, -fwd.Z)
		yawJugador = Mathf.Atan2(-fwdAsiento.X, -fwdAsiento.Z);

		int mejorIdx = 0;
		float mejorDistSq = float.MaxValue;
		for (int i = 0; i < _plazas.Count; i++)
		{
			Vector3 pWorld = xf * _plazas[i].OffsetLocalAncla;
			float dSq = pWorld.DistanceSquaredTo(posJugador);
			if (dSq < mejorDistSq)
			{
				mejorDistSq = dSq;
				mejorIdx = i;
			}
		}

		PlazaAsiento elegida = _plazas[mejorIdx];
		posAncla = xf * elegida.OffsetLocalAncla;
		posSalida = xf * elegida.OffsetLocalSalida;
	}
}

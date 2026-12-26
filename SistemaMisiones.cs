using System;

/// <summary>
/// Registro global de modos de juego (Mundo Abierto vs Misiones) y catálogo escalable de misiones.
/// Permite agregar fácilmente nuevas misiones al catálogo sin modificar el Lobby.
/// </summary>
public static class SistemaMisiones
{
	public enum ModoJuego
	{
		MundoAbierto = 0,
		Misiones = 1,
		VisorArMixta = 2,
	}

	public sealed class DefinicionMision
	{
		public string Id { get; init; }
		public int Numero { get; init; }
		public string Titulo { get; init; }
		public string Resumen { get; init; }
		public bool Disponible { get; init; }
	}

	public const string IdMision01 = "mision_01_persecucion_coromoto";

	public static readonly DefinicionMision[] Catalogo =
	{
		new DefinicionMision
		{
			Id = IdMision01,
			Numero = 1,
			Titulo = "MISIÓN 01 · PERSECUCIÓN EN MARACAY",
			Resumen = "Rutas aleatorias sin repetir por todo Maracay · Pickup M2 .50 → Vuelco Slow-Mo → SPz Puma → T-72 → Moto en Zona Destruida (2 Carros Slow-Mo) → Emboscada a pie → Fuga SUV y Explosión Final RPG-7 + Puntaje.",
			Disponible = true,
		},
		new DefinicionMision
		{
			Id = "mision_02_proximamente",
			Numero = 2,
			Titulo = "MISIÓN 02 · PRÓXIMAMENTE",
			Resumen = "Nueva operación táctica en preparación para futuras actualizaciones.",
			Disponible = false,
		},
	};

	public static ModoJuego ModoSeleccionado { get; set; } = ModoJuego.MundoAbierto;
	public static string MisionSeleccionadaId { get; set; } = IdMision01;

	public static bool EnModoMision => ModoSeleccionado == ModoJuego.Misiones;
	public static bool EnModoArMixta => ModoSeleccionado == ModoJuego.VisorArMixta;

	public static DefinicionMision ObtenerMisionSeleccionada()
	{
		foreach (var m in Catalogo)
		{
			if (m.Id == MisionSeleccionadaId && m.Disponible) return m;
		}
		return Catalogo[0];
	}
}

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
	public const string IdSideQuestArPerimetro = "side_quest_ar_perimetro_real";
	public const string IdMision03Apocalipsis = "mision_03_apocalipsis_maracay";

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
			Id = IdSideQuestArPerimetro,
			Numero = 2,
			Titulo = "SIDE QUEST AR · OPERACIÓN PERÍMETRO REAL",
			Resumen = "Operación táctica 4 fases en Realidad Aumentada (sentado o de pie): defiende la Baliza ante Brecha de Drones, Enjambre Kamikaze 360° + Torretas, Asalto Aéreo con Apoyo Pesado y Jefe Dron Nodriza con 3 Generadores de Escudo + Rango S/A/B/C.",
			Disponible = true,
		},
		new DefinicionMision
		{
			Id = IdMision03Apocalipsis,
			Numero = 3,
			Titulo = "MISIÓN 03 · APOCALIPSIS EN MARACAY (5 ETAPAS)",
			Resumen = "Campaña encadenada de 5 etapas + Supervivencia infinita: Prólogo Eclipse → Etapa 1 Rescate en el Abismo 22m (4 sobrevivientes + Sonar) → Etapa 2 3 Válvulas de Gas y Bóveda 35° (Contenedor Térmico) → Etapa 3 Escape del Abismo con Meteorito 40s → Etapa 4 Corazón del Cráter (6 Comandos + Núcleo) → Etapa 5 Evacuación Final en Apocalipsis Total.",
			Disponible = true,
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

using System;

/// <summary>
/// Registro global de modos de juego (Mundo Abierto, Misiones, Competencias y AR/VR) y catálogo escalable.
/// Competencias agrupa:
///   0 = Carreras Caóticas en Maracay
///   1 = Competencia de Corte Aéreo ($)
///   2 = Parkour en Maracay (vs Rivales)
/// </summary>
public static class SistemaMisiones
{
	public enum ModoJuego
	{
		MundoAbierto = 0,
		Misiones = 1,
		VisorArMixta = 2,
		CarrerasCaoticas = 3, // Modo 🏆 COMPETENCIAS
	}

	public sealed class DefinicionMision
	{
		public string Id { get; init; }
		public int Numero { get; init; }
		public string Titulo { get; init; }
		public string Resumen { get; init; }
		public bool Disponible { get; init; }
		public bool SoloPc { get; init; } = false;
		public bool EsCompetencia { get; init; } = false;
	}

	public const string IdMision01 = "mision_01_persecucion_coromoto";
	public const string IdSideQuestArPerimetro = "side_quest_ar_perimetro_real";
	public const string IdMision03Apocalipsis = "mision_03_apocalipsis_maracay";
	public const string IdMision04Franco = "mision_04_franco";
	public const string IdSideQuestParkour = "side_quest_parkour_maracay";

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
		new DefinicionMision
		{
			Id = IdMision04Franco,
			Numero = 4,
			Titulo = "MISIÓN 04 · FRANCO · DUELO EN AZOTEAS",
			Resumen = "Solo u Online FFA (sin radar, sin drones, sin vehículos): Sniper .50 CAL, Gancho, C4 (con Micro-Cámara PiP en PC), M67 Frag, M18 Humo y Binoculares [F8]. Travesía aleatoria de punta a punta por techos o Último en Pie. Duelo exacto a 2 tiros, el suelo es muerte y clima físico elegido antes de iniciar (incluye Nieve con huellas).",
			Disponible = true,
		},
		new DefinicionMision
		{
			Id = IdSideQuestParkour,
			Numero = 5,
			Titulo = "PARKOUR EN MARACAY (VS RIVALES)",
			Resumen = "PC y Android · 100% al aire libre (azoteas verificadas a cielo abierto): rampas neón, trampolines dorados y cajas empujables vs 2–6 rivales NPC (Amara Cyber, Amara Urban y Escuadrón). Sin armas ni radar: acrobacias, empujón físico, combo Flow, premios en $ y Rango S/A/B/C.",
			Disponible = true,
			SoloPc = false,
			EsCompetencia = true,
		},
	};

	public static ModoJuego ModoSeleccionado { get; set; } = ModoJuego.MundoAbierto;
	public static string MisionSeleccionadaId { get; set; } = IdMision01;
	/// <summary>0 = Visor AR Libre, 1 = COLISIÓN (AR), 2 = Operación Perímetro Real (AR).</summary>
	public static int ArSubModo { get; set; } = 0;
	/// <summary>0 = Carreras Caóticas, 1 = Competencia Corte Aéreo ($), 2 = Parkour en Maracay.</summary>
	public static int CompetenciaSubModo { get; set; } = 0;

	public static bool EnModoCompetencias => ModoSeleccionado == ModoJuego.CarrerasCaoticas;
	public static bool EnModoCarreras => ModoSeleccionado == ModoJuego.CarrerasCaoticas && CompetenciaSubModo == 0;
	public static bool EnCompetenciaCorteAereo => ModoSeleccionado == ModoJuego.CarrerasCaoticas && CompetenciaSubModo == 1;
	public static bool EnCompetenciaParkour =>
		(ModoSeleccionado == ModoJuego.CarrerasCaoticas && CompetenciaSubModo == 2)
		|| (ModoSeleccionado == ModoJuego.Misiones && MisionSeleccionadaId == IdSideQuestParkour);
	public static bool EnModoMision => ModoSeleccionado == ModoJuego.Misiones || EnCompetenciaParkour;
	public static bool EnModoArMixta => ModoSeleccionado == ModoJuego.VisorArMixta;
	public static bool EsEntradaDirectaAr =>
		EnModoArMixta || (ModoSeleccionado == ModoJuego.Misiones && MisionSeleccionadaId == IdSideQuestArPerimetro);

	// Preferencias persistentes de sesión para Carreras Caóticas
	public static int CarreraAutoIdx { get; set; } = 0;
	public static int CarreraSubModoIdx { get; set; } = 0;
	public static int CarreraClimaPreset { get; set; } = 16; // Nieve + Granizo por defecto
	public static bool CarreraCaosHard { get; set; } = true;

	public static DefinicionMision ObtenerMisionSeleccionada()
	{
		foreach (var m in Catalogo)
		{
			if (m.Id == MisionSeleccionadaId && m.Disponible && !m.EsCompetencia) return m;
		}
		return Catalogo[0];
	}
}

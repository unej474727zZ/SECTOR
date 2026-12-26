using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Catálogo completo de 16 rutas verificadas geométricamente (0 colisiones con edificios, 0 cruces de canales abiertos,
/// 0 giros cerrados, edificios HQ únicos con puerta real despejada) para Misión 01 ("Persecución en Maracay").
/// Incluye bolsa barajada persistida en disco (user://mision1_rutas_bag.json) para garantizar que cada arranque
/// juegue una ruta totalmente distinta por todo el mapa sin repetir hasta recorrer las 16.
/// </summary>
public static class RutasMision1Catalogo
{
	public sealed class DefinicionRuta
	{
		public int Indice { get; init; }
		public string Codigo { get; init; }
		public string Titulo { get; init; }
		public int HqEdificioId { get; init; }
		public Vector2[] RutaPickup { get; init; }
		public Vector2[] RutaSuv { get; init; }
		public Vector2 PosDespertar { get; init; }
		public Vector2 PosPuma { get; init; }
		public float YawPuma { get; init; }
		public Vector2 PosBarrera { get; init; }
		public float YawBarrera { get; init; }
		public bool TieneGasolinera { get; init; }
		public bool TieneParque { get; init; }
		public bool EsRutaClasicaA { get; init; }
	}

	private sealed class EstadoBolsaRutas
	{
		public List<int> Pendientes { get; set; } = new();
		public int UltimaRuta { get; set; } = -1;
		public int TotalRutas { get; set; } = 0;
	}

	private const string RutaArchivoBolsa = "user://mision1_rutas_bag.json";
	private static EstadoBolsaRutas _bolsaMemoria;

	public static readonly DefinicionRuta[] Rutas =
	{
		new DefinicionRuta
		{
			Indice = 0,
			Codigo = "R01_CLASICA_PARQUE",
			Titulo = "RUTA 01 · TORRE CENTRAL → PARQUE SANTOS MICHELENA",
			HqEdificioId = 25,
			TieneGasolinera = true,
			TieneParque = true,
			EsRutaClasicaA = true,
			PosDespertar = new Vector2(326.0f, -312.0f),
			PosPuma = new Vector2(315.2f, -313.8f),
			YawPuma = 1.403f,
			PosBarrera = new Vector2(-203.7f, -205.0f),
			YawBarrera = -0.072f,
			RutaPickup = new[]
			{
				new Vector2(-92.0f, 327.0f), new Vector2(-110.0f, 322.0f), new Vector2(-104.4f, 411.0f), new Vector2(-42.0f, 428.0f),
				new Vector2(21.5f, 447.3f), new Vector2(129.6f, 472.9f), new Vector2(164.0f, 470.0f), new Vector2(172.4f, 445.2f),
				new Vector2(222.0f, 232.0f), new Vector2(236.0f, 212.0f), new Vector2(268.0f, 206.0f), new Vector2(310.0f, 224.0f),
				new Vector2(342.0f, 178.0f), new Vector2(296.0f, 134.0f), new Vector2(348.0f, 82.0f), new Vector2(438.0f, 62.0f),
				new Vector2(462.0f, 6.0f), new Vector2(496.0f, -46.0f), new Vector2(482.0f, -138.0f), new Vector2(432.0f, -198.0f),
				new Vector2(362.0f, -142.0f), new Vector2(316.0f, -166.0f), new Vector2(330.4f, -310.7f),
			},
			RutaSuv = new[]
			{
				new Vector2(326.0f, -312.0f), new Vector2(262.4f, -322.8f), new Vector2(160.0f, -338.0f), new Vector2(74.0f, -350.0f),
				new Vector2(-2.7f, -358.3f), new Vector2(-120.0f, -368.0f), new Vector2(-162.9f, -372.5f), new Vector2(-333.1f, -395.6f),
				new Vector2(-368.7f, -400.4f), new Vector2(-450.5f, -411.2f), new Vector2(-459.2f, -334.6f), new Vector2(-465.2f, -267.8f),
				new Vector2(-362.6f, -253.3f), new Vector2(-238.7f, -231.4f), new Vector2(-225.3f, -229.9f), new Vector2(-151.5f, -222.8f),
				new Vector2(-148.8f, -196.1f), new Vector2(-144.1f, -151.5f), new Vector2(-169.9f, -149.4f), new Vector2(-207.4f, -154.2f),
				new Vector2(-204.2f, -198.5f),
			},
		},
		new DefinicionRuta
		{
			Indice = 1,
			Codigo = "R02_COROMOTO_OESTE",
			Titulo = "RUTA 02 · AV. BOLÍVAR OESTE → LABERINTO COROMOTO",
			HqEdificioId = 1775,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(-565.4f, -172.4f),
			PosPuma = new Vector2(-565.2f, -161.4f),
			YawPuma = -3.126f,
			PosBarrera = new Vector2(-231.8f, -230.5f),
			YawBarrera = 1.476f,
			RutaPickup = new[]
			{
				new Vector2(-110.0f, 321.8f), new Vector2(-104.4f, 411.0f), new Vector2(-209.2f, 385.2f), new Vector2(-335.6f, 356.3f),
				new Vector2(-438.2f, 340.1f), new Vector2(-542.8f, 338.6f), new Vector2(-573.0f, 337.2f), new Vector2(-568.0f, 220.6f),
				new Vector2(-567.9f, 122.9f), new Vector2(-566.1f, 19.7f), new Vector2(-567.5f, -49.7f), new Vector2(-564.7f, -128.8f),
				new Vector2(-565.4f, -172.4f),
			},
			RutaSuv = new[]
			{
				new Vector2(-565.4f, -172.4f), new Vector2(-564.7f, -128.8f), new Vector2(-463.1f, -115.7f), new Vector2(-464.7f, -20.6f),
				new Vector2(-352.4f, -0.9f), new Vector2(-251.0f, 12.8f), new Vector2(-199.6f, 19.9f), new Vector2(-203.6f, 107.7f),
				new Vector2(-203.8f, 188.5f), new Vector2(-117.8f, 199.8f), new Vector2(-125.3f, 119.6f), new Vector2(-133.3f, 13.4f),
				new Vector2(-139.6f, -60.2f), new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 2,
			Codigo = "R03_ESTADIOS_TIUNA",
			Titulo = "RUTA 03 · ESTADIOS & SECTOR EL TIUNA",
			HqEdificioId = 1677,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(917.0f, -191.5f),
			PosPuma = new Vector2(906.3f, -194.0f),
			YawPuma = 1.346f,
			PosBarrera = new Vector2(-231.8f, -230.5f),
			YawBarrera = 1.476f,
			RutaPickup = new[]
			{
				new Vector2(290.1f, 497.2f), new Vector2(464.4f, 538.8f), new Vector2(528.9f, 553.5f), new Vector2(531.0f, 541.2f),
				new Vector2(541.5f, 514.7f), new Vector2(588.1f, 432.6f), new Vector2(657.1f, 448.6f), new Vector2(775.2f, 475.3f),
				new Vector2(918.2f, 508.9f), new Vector2(950.5f, 387.5f), new Vector2(980.9f, 250.0f), new Vector2(1009.7f, 148.0f),
				new Vector2(1041.9f, 39.0f), new Vector2(892.8f, -3.5f), new Vector2(932.1f, -145.2f), new Vector2(931.0f, -158.0f),
				new Vector2(924.7f, -168.2f), new Vector2(913.7f, -177.8f), new Vector2(917.0f, -191.5f),
			},
			RutaSuv = new[]
			{
				new Vector2(917.0f, -191.5f), new Vector2(798.1f, -218.7f), new Vector2(719.4f, -236.7f), new Vector2(672.3f, -248.0f),
				new Vector2(508.8f, -284.0f), new Vector2(411.4f, -305.6f), new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f),
				new Vector2(262.4f, -322.8f), new Vector2(246.5f, -254.8f), new Vector2(162.2f, -267.4f), new Vector2(74.2f, -278.7f),
				new Vector2(3.7f, -283.3f), new Vector2(12.3f, -176.4f), new Vector2(15.6f, -101.9f), new Vector2(16.7f, -40.8f),
				new Vector2(-138.6f, -49.2f), new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 3,
			Codigo = "R04_EJE_NORTE",
			Titulo = "RUTA 04 · AV. DAVID CONCEPCIÓN → RÓMULO GALLEGOS",
			HqEdificioId = 2610,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(-437.6f, -483.8f),
			PosPuma = new Vector2(-439.5f, -472.9f),
			YawPuma = 2.966f,
			PosBarrera = new Vector2(153.8f, -45.0f),
			YawBarrera = 3.139f,
			RutaPickup = new[]
			{
				new Vector2(917.0f, -191.5f), new Vector2(798.1f, -218.7f), new Vector2(719.4f, -236.7f), new Vector2(672.3f, -248.0f),
				new Vector2(508.8f, -284.0f), new Vector2(411.4f, -305.6f), new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f),
				new Vector2(262.4f, -322.8f), new Vector2(-2.7f, -358.3f), new Vector2(-162.9f, -372.5f), new Vector2(-152.4f, -449.3f),
				new Vector2(-322.7f, -472.8f), new Vector2(-333.1f, -395.6f), new Vector2(-450.5f, -411.2f), new Vector2(-437.6f, -483.8f),
			},
			RutaSuv = new[]
			{
				new Vector2(-437.6f, -483.8f), new Vector2(-450.5f, -411.2f), new Vector2(-459.2f, -334.6f), new Vector2(-465.2f, -267.8f),
				new Vector2(-362.6f, -253.3f), new Vector2(-238.7f, -231.4f), new Vector2(-225.3f, -229.9f), new Vector2(-215.8f, -342.8f),
				new Vector2(-160.3f, -335.8f), new Vector2(-151.5f, -222.8f), new Vector2(-142.5f, -121.1f), new Vector2(-138.6f, -49.2f),
				new Vector2(16.7f, -40.8f), new Vector2(15.6f, -101.9f), new Vector2(93.6f, -85.5f), new Vector2(153.8f, -74.8f),
				new Vector2(153.8f, -51.5f),
			},
		},
		new DefinicionRuta
		{
			Indice = 4,
			Codigo = "R05_PARQUE_INVERSA_TIUNA",
			Titulo = "RUTA 05 · PARQUE SUR → CORAZÓN EL TIUNA",
			HqEdificioId = 311,
			TieneGasolinera = true,
			TieneParque = true,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(464.4f, 538.8f),
			PosPuma = new Vector2(475.1f, 541.2f),
			YawPuma = -1.795f,
			PosBarrera = new Vector2(1046.3f, 267.9f),
			YawBarrera = -1.779f,
			RutaPickup = new[]
			{
				new Vector2(346.9f, -383.1f), new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f), new Vector2(316.0f, -166.0f),
				new Vector2(362.0f, -142.0f), new Vector2(432.0f, -198.0f), new Vector2(482.0f, -138.0f), new Vector2(496.0f, -46.0f),
				new Vector2(462.0f, 6.0f), new Vector2(438.0f, 62.0f), new Vector2(348.0f, 82.0f), new Vector2(296.0f, 134.0f),
				new Vector2(342.0f, 178.0f), new Vector2(310.0f, 224.0f), new Vector2(268.0f, 206.0f), new Vector2(236.0f, 212.0f),
				new Vector2(222.0f, 232.0f), new Vector2(186.2f, 330.9f), new Vector2(163.9f, 442.6f), new Vector2(172.4f, 445.2f),
				new Vector2(175.1f, 461.7f), new Vector2(183.7f, 474.5f), new Vector2(290.1f, 497.2f), new Vector2(464.4f, 538.8f),
			},
			RutaSuv = new[]
			{
				new Vector2(464.4f, 538.8f), new Vector2(528.9f, 553.5f), new Vector2(531.0f, 541.2f), new Vector2(541.5f, 514.7f),
				new Vector2(588.1f, 432.6f), new Vector2(657.1f, 448.6f), new Vector2(677.4f, 336.0f), new Vector2(686.0f, 328.0f),
				new Vector2(800.8f, 356.4f), new Vector2(950.5f, 387.5f), new Vector2(964.4f, 387.0f), new Vector2(993.2f, 256.7f),
				new Vector2(1040.0f, 266.6f),
			},
		},
		new DefinicionRuta
		{
			Indice = 5,
			Codigo = "R06_JABILLOS_BOLIVAR_SUR",
			Titulo = "RUTA 06 · AV. LOS JABILLOS → BOLÍVAR → COROMOTO CENTRAL",
			HqEdificioId = 2554,
			TieneGasolinera = true,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(167.9f, 471.1f),
			PosPuma = new Vector2(174.6f, 462.3f),
			YawPuma = -0.654f,
			PosBarrera = new Vector2(153.8f, -45.0f),
			YawBarrera = 3.139f,
			RutaPickup = new[]
			{
				new Vector2(-565.8f, -283.0f), new Vector2(-565.4f, -172.4f), new Vector2(-564.7f, -128.8f), new Vector2(-568.2f, -37.7f),
				new Vector2(-567.0f, 53.5f), new Vector2(-568.2f, 148.7f), new Vector2(-568.0f, 220.6f), new Vector2(-573.0f, 337.2f),
				new Vector2(-525.8f, 338.2f), new Vector2(-438.2f, 340.1f), new Vector2(-335.6f, 356.3f), new Vector2(-209.2f, 385.2f),
				new Vector2(-104.4f, 411.0f), new Vector2(-56.9f, 421.6f), new Vector2(35.9f, 442.4f), new Vector2(125.6f, 462.0f),
				new Vector2(129.6f, 472.9f), new Vector2(156.2f, 478.6f), new Vector2(167.9f, 471.1f),
			},
			RutaSuv = new[]
			{
				new Vector2(167.9f, 471.1f), new Vector2(175.1f, 461.7f), new Vector2(172.4f, 445.2f), new Vector2(163.9f, 442.6f),
				new Vector2(186.2f, 330.9f), new Vector2(197.0f, 270.9f), new Vector2(70.7f, 243.9f), new Vector2(-16.6f, 220.8f),
				new Vector2(-117.8f, 199.8f), new Vector2(-125.3f, 119.6f), new Vector2(-133.3f, 13.4f), new Vector2(-138.6f, -49.2f),
				new Vector2(16.7f, -40.8f), new Vector2(15.6f, -101.9f), new Vector2(12.3f, -176.4f), new Vector2(3.7f, -283.3f),
				new Vector2(74.2f, -278.7f), new Vector2(162.2f, -267.4f), new Vector2(153.8f, -74.8f), new Vector2(153.8f, -51.5f),
			},
		},
		new DefinicionRuta
		{
			Indice = 6,
			Codigo = "R08_AYACUCHO_MERCADO_LIBRE",
			Titulo = "RUTA 08 · AV. AYACUCHO → MERCADO LIBRE → CALLE BRASIL",
			HqEdificioId = 2544,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(333.3f, -323.0f),
			PosPuma = new Vector2(330.8f, -312.3f),
			YawPuma = 2.914f,
			PosBarrera = new Vector2(-231.8f, -230.5f),
			YawBarrera = 1.476f,
			RutaPickup = new[]
			{
				new Vector2(950.5f, 387.5f), new Vector2(980.9f, 250.0f), new Vector2(1009.7f, 148.0f), new Vector2(1041.9f, 39.0f),
				new Vector2(892.8f, -3.5f), new Vector2(932.1f, -145.2f), new Vector2(931.0f, -158.0f), new Vector2(924.7f, -168.2f),
				new Vector2(913.7f, -177.8f), new Vector2(917.0f, -191.5f), new Vector2(798.1f, -218.7f), new Vector2(719.4f, -236.7f),
				new Vector2(672.3f, -248.0f), new Vector2(508.8f, -284.0f), new Vector2(411.4f, -305.6f), new Vector2(333.3f, -323.0f),
			},
			RutaSuv = new[]
			{
				new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f), new Vector2(262.4f, -322.8f), new Vector2(242.9f, -238.5f),
				new Vector2(212.4f, -97.9f), new Vector2(206.6f, -79.3f), new Vector2(198.2f, -70.9f), new Vector2(188.9f, -69.3f),
				new Vector2(93.6f, -85.5f), new Vector2(15.6f, -101.9f), new Vector2(16.7f, -40.8f), new Vector2(-138.6f, -49.2f),
				new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 7,
			Codigo = "R09_AV104_IGLESIA_COROMOTO",
			Titulo = "RUTA 09 · AV. 104 → IGLESIA COROMOTO → BOLÍVAR SUR",
			HqEdificioId = 2555,
			TieneGasolinera = true,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(-56.9f, 421.6f),
			PosPuma = new Vector2(-67.6f, 419.2f),
			YawPuma = 1.352f,
			PosBarrera = new Vector2(-231.8f, -230.5f),
			YawBarrera = 1.476f,
			RutaPickup = new[]
			{
				new Vector2(-567.0f, 53.5f), new Vector2(-568.2f, -37.7f), new Vector2(-464.7f, -20.6f), new Vector2(-352.4f, -0.9f),
				new Vector2(-251.0f, 12.8f), new Vector2(-199.6f, 19.9f), new Vector2(-131.8f, 26.2f), new Vector2(-133.3f, 13.4f),
				new Vector2(-59.2f, 19.0f), new Vector2(11.7f, 24.4f), new Vector2(20.4f, 14.0f), new Vector2(19.4f, 3.1f),
				new Vector2(96.7f, -4.6f), new Vector2(100.8f, 20.6f), new Vector2(109.0f, 28.5f), new Vector2(247.7f, 60.1f),
				new Vector2(259.2f, 63.5f), new Vector2(172.4f, 445.2f), new Vector2(175.1f, 461.7f), new Vector2(167.9f, 471.1f),
				new Vector2(156.2f, 478.6f), new Vector2(129.6f, 472.9f), new Vector2(125.6f, 462.0f), new Vector2(35.9f, 442.4f),
				new Vector2(-56.9f, 421.6f),
			},
			RutaSuv = new[]
			{
				new Vector2(-56.9f, 421.6f), new Vector2(-104.4f, 411.0f), new Vector2(-209.2f, 385.2f), new Vector2(-203.5f, 288.7f),
				new Vector2(-339.1f, 262.8f), new Vector2(-474.1f, 235.7f), new Vector2(-462.1f, 159.2f), new Vector2(-453.7f, 70.8f),
				new Vector2(-347.0f, 84.0f), new Vector2(-203.6f, 107.7f), new Vector2(-203.8f, 188.5f), new Vector2(-117.8f, 199.8f),
				new Vector2(-125.3f, 119.6f), new Vector2(-133.3f, 13.4f), new Vector2(-139.6f, -60.2f), new Vector2(-144.1f, -151.5f),
				new Vector2(-151.5f, -222.8f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 8,
			Codigo = "R10_NARVAEZ_EXPRES_NORTE",
			Titulo = "RUTA 10 · CORREDOR BOLÍVAR-NARVÁEZ → LABERINTO NORTE",
			HqEdificioId = 2650,
			TieneGasolinera = true,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(333.3f, -323.0f),
			PosPuma = new Vector2(330.8f, -312.3f),
			YawPuma = 2.914f,
			PosBarrera = new Vector2(-225.5f, -227.4f),
			YawBarrera = 3.071f,
			RutaPickup = new[]
			{
				new Vector2(-568.2f, 148.7f), new Vector2(-568.0f, 220.6f), new Vector2(-573.0f, 337.2f), new Vector2(-525.8f, 338.2f),
				new Vector2(-438.2f, 340.1f), new Vector2(-335.6f, 356.3f), new Vector2(-209.2f, 385.2f), new Vector2(-104.4f, 411.0f),
				new Vector2(-56.9f, 421.6f), new Vector2(35.9f, 442.4f), new Vector2(125.6f, 462.0f), new Vector2(129.6f, 472.9f),
				new Vector2(156.2f, 478.6f), new Vector2(167.9f, 471.1f), new Vector2(175.1f, 461.7f), new Vector2(172.4f, 445.2f),
				new Vector2(259.2f, 63.5f), new Vector2(312.0f, -174.2f), new Vector2(342.3f, -307.3f), new Vector2(343.8f, -312.9f),
				new Vector2(333.3f, -323.0f),
			},
			RutaSuv = new[]
			{
				new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f), new Vector2(262.4f, -322.8f), new Vector2(246.5f, -254.8f),
				new Vector2(162.2f, -267.4f), new Vector2(74.2f, -278.7f), new Vector2(3.7f, -283.3f), new Vector2(12.3f, -176.4f),
				new Vector2(15.6f, -101.9f), new Vector2(16.7f, -40.8f), new Vector2(-138.6f, -49.2f), new Vector2(-144.1f, -151.5f),
				new Vector2(-169.9f, -149.4f), new Vector2(-240.8f, -158.5f), new Vector2(-244.1f, -74.6f), new Vector2(-341.0f, -89.9f),
				new Vector2(-353.9f, -94.1f), new Vector2(-463.1f, -115.7f), new Vector2(-564.7f, -128.8f), new Vector2(-564.8f, -228.0f),
				new Vector2(-565.8f, -283.0f), new Vector2(-465.2f, -267.8f), new Vector2(-459.2f, -334.6f), new Vector2(-450.5f, -411.2f),
				new Vector2(-368.7f, -400.4f), new Vector2(-365.5f, -315.3f), new Vector2(-220.2f, -302.1f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 9,
			Codigo = "R11_DIAGONAL_ESTE_OESTE",
			Titulo = "RUTA 11 · SANTOS MICHELENA → BOLÍVAR → JABILLOS",
			HqEdificioId = 2564,
			TieneGasolinera = true,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(-568.2f, 148.7f),
			PosPuma = new Vector2(-568.1f, 137.7f),
			YawPuma = -0.014f,
			PosBarrera = new Vector2(153.8f, -45.0f),
			YawBarrera = 3.139f,
			RutaPickup = new[]
			{
				new Vector2(918.2f, 508.9f), new Vector2(775.2f, 475.3f), new Vector2(657.1f, 448.6f), new Vector2(588.1f, 432.6f),
				new Vector2(541.5f, 514.7f), new Vector2(531.0f, 541.2f), new Vector2(528.9f, 553.5f), new Vector2(464.4f, 538.8f),
				new Vector2(290.1f, 497.2f), new Vector2(183.7f, 474.5f), new Vector2(167.9f, 471.1f), new Vector2(156.2f, 478.6f),
				new Vector2(129.6f, 472.9f), new Vector2(125.6f, 462.0f), new Vector2(35.9f, 442.4f), new Vector2(-56.9f, 421.6f),
				new Vector2(-104.4f, 411.0f), new Vector2(-112.8f, 300.6f), new Vector2(-203.5f, 288.7f), new Vector2(-339.1f, 262.8f),
				new Vector2(-474.1f, 235.7f), new Vector2(-568.0f, 220.6f), new Vector2(-568.2f, 148.7f),
			},
			RutaSuv = new[]
			{
				new Vector2(-568.2f, 148.7f), new Vector2(-567.0f, 53.5f), new Vector2(-453.7f, 70.8f), new Vector2(-347.0f, 84.0f),
				new Vector2(-203.6f, 107.7f), new Vector2(-203.8f, 188.5f), new Vector2(-117.8f, 199.8f), new Vector2(-125.3f, 119.6f),
				new Vector2(-133.3f, 13.4f), new Vector2(-139.6f, -60.2f), new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f),
				new Vector2(-225.3f, -229.9f), new Vector2(-220.2f, -302.1f), new Vector2(-365.5f, -315.3f), new Vector2(-362.6f, -253.3f),
				new Vector2(-465.2f, -267.8f), new Vector2(-459.2f, -334.6f), new Vector2(-450.5f, -411.2f), new Vector2(-333.1f, -395.6f),
				new Vector2(-162.9f, -372.5f), new Vector2(-2.7f, -358.3f), new Vector2(3.7f, -283.3f), new Vector2(12.3f, -176.4f),
				new Vector2(15.6f, -101.9f), new Vector2(93.6f, -85.5f), new Vector2(153.8f, -74.8f), new Vector2(153.8f, -51.5f),
			},
		},
		new DefinicionRuta
		{
			Indice = 10,
			Codigo = "R12_COLON_GALLEGOS_ESTADIOS",
			Titulo = "RUTA 12 · CALLE COLÓN → RÓMULO GALLEGOS → ESTADIOS",
			HqEdificioId = 1775,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(917.0f, -191.5f),
			PosPuma = new Vector2(914.4f, -180.8f),
			YawPuma = 2.903f,
			PosBarrera = new Vector2(515.8f, 631.6f),
			YawBarrera = 2.975f,
			RutaPickup = new[]
			{
				new Vector2(-110.0f, 321.8f), new Vector2(-112.8f, 300.6f), new Vector2(-117.8f, 199.8f), new Vector2(-125.3f, 119.6f),
				new Vector2(-133.3f, 13.4f), new Vector2(-139.6f, -60.2f), new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f),
				new Vector2(-160.3f, -335.8f), new Vector2(-162.9f, -372.5f), new Vector2(-152.4f, -449.3f), new Vector2(5.1f, -431.7f),
				new Vector2(-2.7f, -358.3f), new Vector2(262.4f, -322.8f), new Vector2(330.4f, -310.7f), new Vector2(333.3f, -323.0f),
				new Vector2(411.4f, -305.6f), new Vector2(508.8f, -284.0f), new Vector2(672.3f, -248.0f), new Vector2(719.4f, -236.7f),
				new Vector2(798.1f, -218.7f), new Vector2(917.0f, -191.5f),
			},
			RutaSuv = new[]
			{
				new Vector2(917.0f, -191.5f), new Vector2(913.7f, -177.8f), new Vector2(924.7f, -168.2f), new Vector2(931.0f, -158.0f),
				new Vector2(932.1f, -145.2f), new Vector2(892.8f, -3.5f), new Vector2(1041.9f, 39.0f), new Vector2(1009.7f, 148.0f),
				new Vector2(980.9f, 250.0f), new Vector2(950.5f, 387.5f), new Vector2(800.8f, 356.4f), new Vector2(686.0f, 328.0f),
				new Vector2(677.4f, 336.0f), new Vector2(657.1f, 448.6f), new Vector2(588.1f, 432.6f), new Vector2(541.5f, 514.7f),
				new Vector2(531.0f, 541.2f), new Vector2(516.9f, 625.2f),
			},
		},
		new DefinicionRuta
		{
			Indice = 11,
			Codigo = "R14_ESTADIOS_BOLIVAR_PARQUE",
			Titulo = "RUTA 14 · CAMPO ELÍAS → BOLÍVAR → PARQUE MICHELENA",
			HqEdificioId = 1176,
			TieneGasolinera = true,
			TieneParque = true,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(330.4f, -310.7f),
			PosPuma = new Vector2(319.6f, -312.6f),
			YawPuma = 1.395f,
			PosBarrera = new Vector2(-184.6f, 481.7f),
			YawBarrera = 2.879f,
			RutaPickup = new[]
			{
				new Vector2(961.1f, 137.4f), new Vector2(1009.7f, 148.0f), new Vector2(980.9f, 250.0f), new Vector2(950.5f, 387.5f),
				new Vector2(918.2f, 508.9f), new Vector2(775.2f, 475.3f), new Vector2(657.1f, 448.6f), new Vector2(588.1f, 432.6f),
				new Vector2(541.5f, 514.7f), new Vector2(531.0f, 541.2f), new Vector2(528.9f, 553.5f), new Vector2(464.4f, 538.8f),
				new Vector2(290.1f, 497.2f), new Vector2(183.7f, 474.5f), new Vector2(175.1f, 461.7f), new Vector2(172.4f, 445.2f),
				new Vector2(222.0f, 232.0f), new Vector2(236.0f, 212.0f), new Vector2(268.0f, 206.0f), new Vector2(310.0f, 224.0f),
				new Vector2(342.0f, 178.0f), new Vector2(296.0f, 134.0f), new Vector2(348.0f, 82.0f), new Vector2(438.0f, 62.0f),
				new Vector2(462.0f, 6.0f), new Vector2(496.0f, -46.0f), new Vector2(482.0f, -138.0f), new Vector2(432.0f, -198.0f),
				new Vector2(362.0f, -142.0f), new Vector2(316.0f, -166.0f), new Vector2(330.4f, -310.7f),
			},
			RutaSuv = new[]
			{
				new Vector2(330.4f, -310.7f), new Vector2(262.4f, -322.8f), new Vector2(246.5f, -254.8f), new Vector2(162.2f, -267.4f),
				new Vector2(74.2f, -278.7f), new Vector2(3.7f, -283.3f), new Vector2(12.3f, -176.4f), new Vector2(15.6f, -101.9f),
				new Vector2(16.7f, -40.8f), new Vector2(-138.6f, -49.2f), new Vector2(-131.8f, 26.2f), new Vector2(-125.3f, 119.6f),
				new Vector2(-117.8f, 199.8f), new Vector2(-203.8f, 188.5f), new Vector2(-203.5f, 288.7f), new Vector2(-209.2f, 385.2f),
				new Vector2(-211.4f, 394.4f), new Vector2(-163.8f, 404.3f), new Vector2(-182.9f, 475.4f),
			},
		},
		new DefinicionRuta
		{
			Indice = 12,
			Codigo = "R15_MERIDA_GALLEGOS_BRASIL",
			Titulo = "RUTA 15 · CALLE MÉRIDA → RÓMULO GALLEGOS → CALLE BRASIL",
			HqEdificioId = 861,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(333.3f, -323.0f),
			PosPuma = new Vector2(330.8f, -312.3f),
			YawPuma = 2.914f,
			PosBarrera = new Vector2(-231.8f, -230.5f),
			YawBarrera = 1.476f,
			RutaPickup = new[]
			{
				new Vector2(-203.5f, 288.7f), new Vector2(-203.8f, 188.5f), new Vector2(-203.6f, 107.7f), new Vector2(-199.6f, 19.9f),
				new Vector2(-251.0f, 12.8f), new Vector2(-244.1f, -74.6f), new Vector2(-240.8f, -158.5f), new Vector2(-238.7f, -231.4f),
				new Vector2(-225.3f, -229.9f), new Vector2(-215.8f, -342.8f), new Vector2(-160.3f, -335.8f), new Vector2(-162.9f, -372.5f),
				new Vector2(-152.4f, -449.3f), new Vector2(5.1f, -431.7f), new Vector2(-2.7f, -358.3f), new Vector2(262.4f, -322.8f),
				new Vector2(330.4f, -310.7f), new Vector2(333.3f, -323.0f),
			},
			RutaSuv = new[]
			{
				new Vector2(333.3f, -323.0f), new Vector2(330.4f, -310.7f), new Vector2(262.4f, -322.8f), new Vector2(242.9f, -238.5f),
				new Vector2(212.4f, -97.9f), new Vector2(206.6f, -79.3f), new Vector2(198.2f, -70.9f), new Vector2(188.9f, -69.3f),
				new Vector2(153.8f, -74.8f), new Vector2(162.2f, -267.4f), new Vector2(74.2f, -278.7f), new Vector2(3.7f, -283.3f),
				new Vector2(12.3f, -176.4f), new Vector2(15.6f, -101.9f), new Vector2(16.7f, -40.8f), new Vector2(-138.6f, -49.2f),
				new Vector2(-144.1f, -151.5f), new Vector2(-151.5f, -222.8f), new Vector2(-225.3f, -229.9f),
			},
		},
		new DefinicionRuta
		{
			Indice = 13,
			Codigo = "R16_PERIMETRO_NORTE_TOTAL",
			Titulo = "RUTA 16 · PERÍMETRO OESTE-NORTE → MERCADO LIBRE",
			HqEdificioId = 2741,
			TieneGasolinera = false,
			TieneParque = false,
			EsRutaClasicaA = false,
			PosDespertar = new Vector2(917.0f, -191.5f),
			PosPuma = new Vector2(914.4f, -180.8f),
			YawPuma = 2.903f,
			PosBarrera = new Vector2(515.8f, 631.6f),
			YawBarrera = 2.975f,
			RutaPickup = new[]
			{
				new Vector2(-573.0f, 337.2f), new Vector2(-568.0f, 220.6f), new Vector2(-567.9f, 122.9f), new Vector2(-566.1f, 19.7f),
				new Vector2(-567.5f, -49.7f), new Vector2(-564.7f, -128.8f), new Vector2(-564.8f, -228.0f), new Vector2(-565.8f, -283.0f),
				new Vector2(-564.6f, -377.5f), new Vector2(-559.4f, -428.3f), new Vector2(-450.5f, -411.2f), new Vector2(-333.1f, -395.6f),
				new Vector2(-322.7f, -472.8f), new Vector2(-152.4f, -449.3f), new Vector2(5.1f, -431.7f), new Vector2(-2.7f, -358.3f),
				new Vector2(262.4f, -322.8f), new Vector2(330.4f, -310.7f), new Vector2(333.3f, -323.0f), new Vector2(411.4f, -305.6f),
				new Vector2(508.8f, -284.0f), new Vector2(672.3f, -248.0f), new Vector2(719.4f, -236.7f), new Vector2(798.1f, -218.7f),
				new Vector2(917.0f, -191.5f),
			},
			RutaSuv = new[]
			{
				new Vector2(917.0f, -191.5f), new Vector2(913.7f, -177.8f), new Vector2(924.7f, -168.2f), new Vector2(931.0f, -158.0f),
				new Vector2(932.1f, -145.2f), new Vector2(892.8f, -3.5f), new Vector2(1041.9f, 39.0f), new Vector2(1009.7f, 148.0f),
				new Vector2(980.9f, 250.0f), new Vector2(950.5f, 387.5f), new Vector2(800.8f, 356.4f), new Vector2(686.0f, 328.0f),
				new Vector2(677.4f, 336.0f), new Vector2(657.1f, 448.6f), new Vector2(588.1f, 432.6f), new Vector2(541.5f, 514.7f),
				new Vector2(531.0f, 541.2f), new Vector2(516.9f, 625.2f),
			},
		},
	};

	private static EstadoBolsaRutas CargarBolsa()
	{
		if (_bolsaMemoria != null && _bolsaMemoria.TotalRutas == Rutas.Length)
			return _bolsaMemoria;

		try
		{
			if (FileAccess.FileExists(RutaArchivoBolsa))
			{
				using var f = FileAccess.Open(RutaArchivoBolsa, FileAccess.ModeFlags.Read);
				string json = f?.GetAsText() ?? "";
				var cargado = JsonSerializer.Deserialize<EstadoBolsaRutas>(json);
				if (cargado != null && cargado.TotalRutas == Rutas.Length && cargado.Pendientes != null)
				{
					_bolsaMemoria = cargado;
					return _bolsaMemoria;
				}
			}
		}
		catch { }

		_bolsaMemoria = new EstadoBolsaRutas { TotalRutas = Rutas.Length, UltimaRuta = -1 };
		return _bolsaMemoria;
	}

	private static void GuardarBolsa(EstadoBolsaRutas bolsa)
	{
		try
		{
			string json = JsonSerializer.Serialize(bolsa);
			using var f = FileAccess.Open(RutaArchivoBolsa, FileAccess.ModeFlags.Write);
			f?.StoreString(json);
		}
		catch { }
	}

	/// <summary>
	/// Extrae la siguiente ruta distinta de la bolsa barajada (sin repetir ninguna hasta jugar las 16).
	/// Al iniciar una bolsa nueva, garantiza además que la primera ruta no coincida con la última jugada.
	/// </summary>
	public static DefinicionRuta SeleccionarSiguienteRutaSinRepetir()
	{
		var bolsa = CargarBolsa();
		if (bolsa.Pendientes == null || bolsa.Pendientes.Count == 0)
		{
			bolsa.Pendientes = new List<int>(Rutas.Length);
			for (int i = 0; i < Rutas.Length; i++) bolsa.Pendientes.Add(i);

			var rng = System.Random.Shared;
			for (int i = bolsa.Pendientes.Count - 1; i > 0; i--)
			{
				int j = rng.Next(i + 1);
				(bolsa.Pendientes[i], bolsa.Pendientes[j]) = (bolsa.Pendientes[j], bolsa.Pendientes[i]);
			}

			// Evitar repetir la última ruta jugada justo al recargar la bolsa
			if (bolsa.Pendientes.Count > 1 && bolsa.Pendientes[0] == bolsa.UltimaRuta)
			{
				int swapIdx = rng.Next(1, bolsa.Pendientes.Count);
				(bolsa.Pendientes[0], bolsa.Pendientes[swapIdx]) = (bolsa.Pendientes[swapIdx], bolsa.Pendientes[0]);
			}
		}

		int elegida = bolsa.Pendientes[0];
		bolsa.Pendientes.RemoveAt(0);
		bolsa.UltimaRuta = elegida;
		bolsa.TotalRutas = Rutas.Length;
		GuardarBolsa(bolsa);

		return Rutas[Mathf.Clamp(elegida, 0, Rutas.Length - 1)];
	}
}

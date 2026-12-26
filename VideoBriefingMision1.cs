using Godot;
using System;

/// <summary>
/// Video táctico animado procedural (640x360) para el briefing de la Misión 01.
/// Sincronizado con briefing_mision1.wav (~23s) en 4 actos claros de la operación.
/// </summary>
public partial class VideoBriefingMision1 : Control
{
	private float _t = 0.0f;
	private float _duracion = 23.0f;

	public void ActualizarTiempo(float tiempoSeg, float duracionTotal)
	{
		_t = Mathf.Max(0.0f, tiempoSeg);
		_duracion = Mathf.Max(1.0f, duracionTotal);
		QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 sz = Size;
		if (sz.X < 10.0f || sz.Y < 10.0f) return;

		float w = sz.X;
		float h = sz.Y;
		var font = ThemeDB.FallbackFont;

		// Fondo táctico azul nocturno
		DrawRect(new Rect2(0, 0, w, h), new Color(0.015f, 0.045f, 0.085f, 1.0f));

		// Rejilla sutil estilo radar/satélite
		var colGrid = new Color(0.10f, 0.42f, 0.56f, 0.22f);
		for (float x = 0; x < w; x += 32.0f) DrawLine(new Vector2(x, 0), new Vector2(x, h), colGrid, 1.0f);
		for (float y = 0; y < h; y += 32.0f) DrawLine(new Vector2(0, y), new Vector2(w, y), colGrid, 1.0f);

		// Seleccionar acto según progreso real del audio
		if (_t < 5.5f)
		{
			DibujarActo1_Minivan(w, h, _t / 5.5f, font);
		}
		else if (_t < 11.0f)
		{
			DibujarActo2_PickupM2(w, h, (_t - 5.5f) / 5.5f, font);
		}
		else if (_t < 16.5f)
		{
			DibujarActo3_GranadasYGasolinera(w, h, (_t - 11.0f) / 5.5f, font);
		}
		else
		{
			DibujarActo4_ParquePumaMotoRpg(w, h, Mathf.Clamp((_t - 16.5f) / Mathf.Max(1.0f, _duracion - 16.5f), 0.0f, 1.0f), font);
		}

		// Scanlines muy sutiles
		var colScan = new Color(0.0f, 0.0f, 0.0f, 0.14f);
		for (float y = 0; y < h; y += 4.0f) DrawLine(new Vector2(0, y), new Vector2(w, y), colScan, 1.0f);

		// Barra superior REC + timecode
		DrawRect(new Rect2(0, 0, w, 30), new Color(0.0f, 0.02f, 0.04f, 0.78f));
		bool blink = ((int)(_t * 2.5f) % 2) == 0;
		DrawCircle(new Vector2(18, 15), 5.0f, blink ? new Color(1.0f, 0.20f, 0.16f) : new Color(0.45f, 0.08f, 0.08f));
		DrawString(font, new Vector2(30, 20), "REC  MANDO ALFA · PLAN DE MISIÓN 01", HorizontalAlignment.Left, -1, 13, new Color(0.65f, 0.96f, 1.0f));
		int seg = Mathf.FloorToInt(_t);
		DrawString(font, new Vector2(w - 64, 20), $"00:{seg:00}", HorizontalAlignment.Left, -1, 13, new Color(1.0f, 0.85f, 0.35f));

		// Barra inferior de progreso + ecualizador de voz
		DrawRect(new Rect2(0, h - 38, w, 38), new Color(0.0f, 0.02f, 0.04f, 0.84f));
		float prog = Mathf.Clamp(_t / _duracion, 0.0f, 1.0f);
		DrawRect(new Rect2(18, h - 14, w - 110, 4), new Color(0.16f, 0.32f, 0.42f, 0.75f));
		DrawRect(new Rect2(18, h - 14, (w - 110) * prog, 4), new Color(0.18f, 0.96f, 1.0f, 0.95f));

		for (int i = 0; i < 12; i++)
		{
			float amp = 4.0f + 12.0f * Mathf.Abs(Mathf.Sin(_t * 8.5f + i * 0.9f));
			DrawRect(new Rect2(w - 80 + i * 5.2f, h - 10 - amp, 3.2f, amp), new Color(0.26f, 0.98f, 0.62f, 0.88f));
		}

		// Borde interno cian muy fino
		DrawRect(new Rect2(1, 1, w - 2, h - 2), new Color(0.18f, 0.94f, 1.0f, 0.55f), false, 1.5f);
	}

	private void DibujarActo1_Minivan(float w, float h, float u, Font font)
	{
		// Vista aérea estilizada de Av. Bolívar
		DrawRect(new Rect2(0, h * 0.36f, w, h * 0.28f), new Color(0.10f, 0.13f, 0.17f));
		for (float x = -40; x < w + 40; x += 48)
		{
			float dx = x - (u * 260.0f) % 48.0f;
			DrawRect(new Rect2(dx, h * 0.495f, 24, 3), new Color(0.95f, 0.82f, 0.28f, 0.65f));
		}
		// Barrido circular de radar
		Vector2 cRad = new Vector2(w * 0.52f, h * 0.50f);
		float rSweep = 26.0f + (u * 190.0f) % 140.0f;
		DrawArc(cRad, rSweep, 0, Mathf.Tau, 36, new Color(0.18f, 0.94f, 1.0f, 0.32f), 1.5f);
		float ang = u * Mathf.Tau * 2.0f;
		DrawLine(cRad, cRad + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 125.0f, new Color(0.18f, 0.94f, 1.0f, 0.42f), 1.8f);

		// Minivan roja huyendo por la avenida
		float mx = Mathf.Lerp(100.0f, w - 120.0f, u);
		float my = h * 0.48f;
		DrawRect(new Rect2(mx - 24, my - 12, 48, 24), new Color(0.94f, 0.18f, 0.16f));
		DrawRect(new Rect2(mx + 6, my - 9, 12, 18), new Color(0.75f, 0.92f, 1.0f, 0.72f));
		DrawArc(new Vector2(mx, my), 34.0f + 5.0f * Mathf.Sin(_t * 10.0f), 0, Mathf.Tau, 24, new Color(1.0f, 0.28f, 0.22f, 0.85f), 2.0f);
		DrawString(font, new Vector2(mx - 34, my - 42), "OBJETIVO", HorizontalAlignment.Left, -1, 12, new Color(1.0f, 0.42f, 0.35f));

		DrawString(font, new Vector2(22, h - 54), "FASE 1 · INTERCEPTAR MINIVAN ROJA · AV. BOLÍVAR", HorizontalAlignment.Left, -1, 15, new Color(0.95f, 0.98f, 1.0f));
	}

	private void DibujarActo2_PickupM2(float w, float h, float u, Font font)
	{
		// Torre Central (izq) -> Flechas verdes -> Pickup azul con torreta M2 (der)
		DrawRect(new Rect2(44, h * 0.28f, 76, 130), new Color(0.14f, 0.24f, 0.34f));
		DrawRect(new Rect2(44, h * 0.28f, 76, 130), new Color(0.26f, 0.88f, 1.0f, 0.65f), false, 1.5f);
		DrawString(font, new Vector2(52, h * 0.28f + 22), "TORRE", HorizontalAlignment.Left, -1, 12, new Color(0.68f, 0.94f, 1.0f));

		// Chevrons verdes animados
		for (int i = 0; i < 6; i++)
		{
			float cx = 148.0f + i * 34.0f;
			float cy = h * 0.50f;
			float glow = 0.28f + 0.72f * Mathf.Max(0.0f, Mathf.Sin(_t * 8.0f - i * 0.9f));
			var colC = new Color(0.22f, 1.0f, 0.48f, glow);
			DrawLine(new Vector2(cx - 8, cy - 10), new Vector2(cx + 8, cy), colC, 3.0f);
			DrawLine(new Vector2(cx - 8, cy + 10), new Vector2(cx + 8, cy), colC, 3.0f);
		}

		// Pickup azul + torreta M2 .50 Cal disparando trazadoras
		Vector2 pPick = new Vector2(395, h * 0.50f);
		DrawRect(new Rect2(pPick.X - 38, pPick.Y - 20, 76, 40), new Color(0.16f, 0.38f, 0.68f));
		DrawRect(new Rect2(pPick.X - 24, pPick.Y - 14, 24, 28), new Color(0.28f, 0.56f, 0.88f));
		// Torreta girando y disparando
		float sweep = Mathf.Sin(u * Mathf.Pi * 3.0f) * 0.26f;
		Vector2 dirT = new Vector2(Mathf.Cos(sweep), Mathf.Sin(sweep));
		DrawCircle(pPick + new Vector2(-12, 0), 8.0f, new Color(0.88f, 0.92f, 0.96f));
		DrawLine(pPick + new Vector2(-12, 0), pPick + new Vector2(-12, 0) + dirT * 42.0f, new Color(0.95f, 0.96f, 1.0f), 4.0f);
		float tracer = (u * 5.0f) % 1.0f;
		Vector2 tr0 = pPick + new Vector2(-12, 0) + dirT * (46.0f + tracer * 110.0f);
		Vector2 tr1 = tr0 + dirT * 34.0f;
		DrawLine(tr0, tr1, new Color(1.0f, 0.84f, 0.28f, 0.95f), 2.8f);
		DrawString(font, new Vector2(pPick.X - 32, pPick.Y - 30), "M2 .50 CAL", HorizontalAlignment.Left, -1, 11, new Color(1.0f, 0.85f, 0.32f));

		DrawString(font, new Vector2(22, h - 54), "FASE 2 · ABORDAR PICKUP · TORRETA M2 .50 CAL", HorizontalAlignment.Left, -1, 15, new Color(0.95f, 0.98f, 1.0f));
	}

	private void DibujarActo3_GranadasYGasolinera(float w, float h, float u, Font font)
	{
		// Carretera con 3 carriles
		DrawRect(new Rect2(0, h * 0.26f, w, h * 0.46f), new Color(0.11f, 0.14f, 0.18f));
		DrawLine(new Vector2(0, h * 0.41f), new Vector2(w, h * 0.41f), new Color(0.92f, 0.92f, 0.92f, 0.25f), 1.5f);
		DrawLine(new Vector2(0, h * 0.57f), new Vector2(w, h * 0.57f), new Color(0.92f, 0.92f, 0.92f, 0.25f), 1.5f);

		// Granada roja parpadeando
		Vector2 pGran = new Vector2(w * 0.44f, h * 0.49f);
		bool flash = ((int)(_t * 9.0f) % 2) == 0;
		DrawArc(pGran, 18.0f + 8.0f * (u * 3.0f % 1.0f), 0, Mathf.Tau, 20, new Color(1.0f, 0.24f, 0.14f, 0.82f), 2.0f);
		DrawCircle(pGran, 7.0f, flash ? new Color(1.0f, 0.24f, 0.14f) : new Color(0.45f, 0.12f, 0.08f));

		// Trayectoria curva de esquive de la pickup
		float py = h * 0.49f + Mathf.Sin(u * Mathf.Pi) * -58.0f;
		float px = Mathf.Lerp(105.0f, 360.0f, u);
		DrawRect(new Rect2(px - 24, py - 12, 48, 24), new Color(0.18f, 0.44f, 0.78f));

		// Bomba de gasolina detonando a la derecha
		Vector2 pGas = new Vector2(w * 0.78f, h * 0.44f);
		float wave = (u * 1.6f) % 1.0f;
		DrawCircle(pGas, 18.0f + wave * 64.0f, new Color(1.0f, 0.48f, 0.12f, (1.0f - wave) * 0.65f));
		DrawCircle(pGas, 12.0f + wave * 34.0f, new Color(1.0f, 0.86f, 0.24f, (1.0f - wave) * 0.85f));
		DrawString(font, new Vector2(pGas.X - 38, pGas.Y + 46), "GASOLINERA", HorizontalAlignment.Left, -1, 11, new Color(1.0f, 0.76f, 0.28f));

		DrawString(font, new Vector2(22, h - 54), "FASE 3 · ESQUIVAR GRANADAS · GASOLINERA", HorizontalAlignment.Left, -1, 15, new Color(0.95f, 0.98f, 1.0f));
	}

	private void DibujarActo4_ParquePumaMotoRpg(float w, float h, float u, Font font)
	{
		// Tarjetas secuenciales rápidas: PARQUE -> SPz PUMA -> T-72 -> MOTO -> RPG
		string[] etiquetas = { "PARQUE", "SPz PUMA", "T-72", "MOTO", "RPG-7" };
		Color[] colores =
		{
			new Color(0.28f, 0.95f, 0.52f),
			new Color(0.26f, 0.84f, 1.0f),
			new Color(1.0f, 0.40f, 0.20f),
			new Color(1.0f, 0.82f, 0.24f),
			new Color(1.0f, 0.25f, 0.32f),
		};

		int activo = Mathf.Clamp(Mathf.FloorToInt(u * etiquetas.Length), 0, etiquetas.Length - 1);
		for (int i = 0; i < etiquetas.Length; i++)
		{
			float bx = 36.0f + i * 116.0f;
			float by = h * 0.36f;
			bool esAct = i <= activo;
			Color col = esAct ? colores[i] : new Color(0.32f, 0.42f, 0.50f, 0.45f);
			DrawRect(new Rect2(bx, by, 98, 72), new Color(col.R, col.G, col.B, esAct ? 0.20f : 0.06f));
			DrawRect(new Rect2(bx, by, 98, 72), col, false, i == activo ? 2.5f : 1.2f);
			DrawString(font, new Vector2(bx + 12, by + 42), etiquetas[i], HorizontalAlignment.Left, -1, 13, col);
			if (i < etiquetas.Length - 1)
			{
				DrawLine(new Vector2(bx + 99, by + 36), new Vector2(bx + 115, by + 36), col, 2.0f);
			}
		}

		// Retícula de bloqueo RPG en la esquina del objetivo final
		if (activo == etiquetas.Length - 1)
		{
			Vector2 c = new Vector2(36.0f + 4 * 116.0f + 49.0f, h * 0.36f + 36.0f);
			DrawArc(c, 42.0f + 6.0f * Mathf.Sin(_t * 14.0f), 0, Mathf.Tau, 24, new Color(1.0f, 0.22f, 0.22f, 0.90f), 2.0f);
		}

		DrawString(font, new Vector2(22, h - 54), "FASE 4 · PARQUE · SPz PUMA · MOTO Y RPG", HorizontalAlignment.Left, -1, 15, new Color(0.95f, 0.98f, 1.0f));
	}
}

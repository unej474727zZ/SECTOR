using Godot;

/// <summary>
/// Retícula Táctica Inteligente dibujada en 2D en el centro de la pantalla:
/// cambia automáticamente de color y geometría según lo que apuntas:
/// - Neutro (blanco): terreno/cielo
/// - Hostil / Sniper / T-90M (rojo + corchetes cerrados)
/// - Explosivo: carros, surtidores, bombonas (naranja + rombo de peligro)
/// - Estructura destructible / poste / semáforo / tanque (amarillo táctico)
/// - Interactuable: puertas, ascensores, POIs, vehículos aliados (cian brillante)
/// Incluye expansión dinámica por retroceso y hitmarker X al impactar/eliminar.
/// </summary>
public partial class ReticulaTactica : Control
{
	public enum TipoObjetivoMira
	{
		Neutro,
		Hostil,
		Explosivo,
		Destructible,
		Interactuable
	}

	private TipoObjetivoMira _tipo = TipoObjetivoMira.Neutro;
	private float _dispersion = 0.0f;
	private float _hitmarkerTimer = 0.0f;
	private bool _hitmarkerCritico = false;
	private bool _nvgActivo = false;

	public override void _Ready()
	{
		Name = "ReticulaTactica";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
	}

	public void EstablecerObjetivo(TipoObjetivoMira tipo)
	{
		if (_tipo != tipo)
		{
			_tipo = tipo;
			QueueRedraw();
		}
	}

	public void EstablecerEstadoVisual(float dispersionNorm, bool nvgActivo)
	{
		bool cambio = Mathf.Abs(_dispersion - dispersionNorm) > 0.02f || _nvgActivo != nvgActivo;
		_dispersion = dispersionNorm;
		_nvgActivo = nvgActivo;
		if (cambio || _hitmarkerTimer > 0.0f) QueueRedraw();
	}

	public void ActivarHitmarker(bool critico)
	{
		_hitmarkerTimer = critico ? 0.24f : 0.12f;
		_hitmarkerCritico = critico;
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		if (_hitmarkerTimer > 0.0f)
		{
			_hitmarkerTimer = Mathf.Max(0.0f, _hitmarkerTimer - (float)delta);
			QueueRedraw();
		}
	}

	public override void _Draw()
	{
		Vector2 c = GetViewportRect().Size * 0.5f;
		if (c.X < 10.0f || c.Y < 10.0f) return;

		Color col = _tipo switch
		{
			TipoObjetivoMira.Hostil => new Color(1.0f, 0.22f, 0.18f, 0.96f),
			TipoObjetivoMira.Explosivo => new Color(1.0f, 0.56f, 0.14f, 0.96f),
			TipoObjetivoMira.Destructible => new Color(1.0f, 0.90f, 0.36f, 0.92f),
			TipoObjetivoMira.Interactuable => new Color(0.32f, 0.96f, 1.0f, 0.96f),
			_ => _nvgActivo ? new Color(0.45f, 1.0f, 0.62f, 0.90f) : new Color(0.98f, 0.99f, 1.0f, 0.88f)
		};
		Color sombra = new Color(0.0f, 0.0f, 0.0f, 0.65f);

		bool esMovil = OS.GetName().Equals("Android", System.StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		float s = esMovil ? 1.0f : GestorGraficosMaracay.FactorEscalaUiPc;

		float gap = ((_tipo == TipoObjetivoMira.Hostil ? 5.0f : 6.5f) + _dispersion * 9.0f) * s;
		float largo = (_tipo == TipoObjetivoMira.Hostil ? 9.5f : 8.0f) * s;
		float grosor = Mathf.Max(1.2f, 2.0f * s);
		float gSec = Mathf.Max(1.0f, 1.8f * s);

		// 4 brazos de la mira con sombra fina para contraste total en cielo o sombra
		Vector2[] dirs = { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down };
		foreach (var d in dirs)
		{
			Vector2 a = c + d * gap;
			Vector2 b = c + d * (gap + largo);
			DrawLine(a + Vector2.One, b + Vector2.One, sombra, grosor + 0.8f);
			DrawLine(a, b, col, grosor);
		}

		// Punto central
		DrawCircle(c, Mathf.Max(1.0f, 1.7f * s), col);

		// Indicador geométrico inteligente según tipo de objetivo
		if (_tipo == TipoObjetivoMira.Hostil)
		{
			// Corchetes tácticos [ ] cerrando sobre el blanco
			float bx = gap + largo + 5.5f * s;
			float by = 8.0f * s;
			float tip = 4.0f * s;
			DrawLine(c + new Vector2(-bx, -by), c + new Vector2(-bx, by), col, gSec);
			DrawLine(c + new Vector2(-bx, -by), c + new Vector2(-bx + tip, -by), col, gSec);
			DrawLine(c + new Vector2(-bx, by), c + new Vector2(-bx + tip, by), col, gSec);

			DrawLine(c + new Vector2(bx, -by), c + new Vector2(bx, by), col, gSec);
			DrawLine(c + new Vector2(bx, -by), c + new Vector2(bx - tip, -by), col, gSec);
			DrawLine(c + new Vector2(bx, by), c + new Vector2(bx - tip, by), col, gSec);
		}
		else if (_tipo == TipoObjetivoMira.Explosivo)
		{
			// Rombo naranja de advertencia explosiva
			float r = gap + 7.5f * s;
			Vector2[] pts =
			{
				c + new Vector2(0, -r),
				c + new Vector2(r, 0),
				c + new Vector2(0, r),
				c + new Vector2(-r, 0),
				c + new Vector2(0, -r)
			};
			DrawPolyline(pts, col, Mathf.Max(1.0f, 1.7f * s));
		}
		else if (_tipo == TipoObjetivoMira.Interactuable)
		{
			// Anillo cian sutil de interacción lista
			DrawArc(c, gap + 5.0f * s, 0, Mathf.Tau, 24, new Color(col.R, col.G, col.B, 0.72f), Mathf.Max(1.0f, 1.6f * s));
		}

		// Hitmarker en X al impactar o abatir objetivo
		if (_hitmarkerTimer > 0.0f)
		{
			Color colHit = _hitmarkerCritico ? new Color(1.0f, 0.20f, 0.14f, 0.98f) : new Color(1.0f, 0.92f, 0.30f, 0.95f);
			float d1 = 4.5f * s;
			float d2 = (_hitmarkerCritico ? 14.0f : 11.0f) * s;
			float gHit = Mathf.Max(1.4f, 2.4f * s);
			DrawLine(c + new Vector2(-d1, -d1), c + new Vector2(-d2, -d2), colHit, gHit);
			DrawLine(c + new Vector2(d1, -d1), c + new Vector2(d2, -d2), colHit, gHit);
			DrawLine(c + new Vector2(-d1, d1), c + new Vector2(-d2, d2), colHit, gHit);
			DrawLine(c + new Vector2(d1, d1), c + new Vector2(d2, d2), colHit, gHit);
		}
	}
}

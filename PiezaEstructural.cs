using Godot;
using System;

public enum TipoPiezaEstructural
{
	Pared,
	Columna,
	Losa,
	Escalera,
	CasetaAzotea,
	Baranda,
	FosoAscensor
}

/// <summary>
/// Pieza estructural destructible de un edificio (panel de bloque, columna de concreto, losa/platabanda,
/// escalera, baranda, foso de ascensor o caseta de azotea).
/// </summary>
public partial class PiezaEstructural : StaticBody3D
{
	public EdificioDestructible EdificioPadre { get; set; }
	public TipoPiezaEstructural Tipo { get; set; }
	public int Piso { get; set; }
	public float Hp { get; set; }
	public float HpMax { get; set; }
	public bool Destruida { get; private set; } = false;
	public Vector3 TamanoAprox { get; set; } = Vector3.One;
	public Color ColorBase { get; set; } = Colors.Gray;

	public MeshInstance3D Malla { get; set; }
	public Material MaterialDanado { get; set; }
	public Action<PiezaEstructural, GestorDestruccion> AlDestruirse { get; set; }

	public bool EsSoporte => Tipo == TipoPiezaEstructural.Pared || Tipo == TipoPiezaEstructural.Columna;

	public bool RecibirDano(float dano, Vector3 puntoImpacto, Vector3 impulso, GestorDestruccion gestor, bool evaluarColapso = true)
	{
		if (Destruida) return false;

		Hp -= dano;

		// Estado agrietado: revela el bloque de arcilla rojo / concreto fracturado bajo el friso
		if (Hp > 0.0f && Hp <= HpMax * 0.68f && Malla != null && MaterialDanado != null)
		{
			Malla.MaterialOverride = MaterialDanado;
		}

		if (Hp <= 0.0f)
		{
			Destruir(puntoImpacto, impulso, gestor, evaluarColapso);
			return true;
		}
		return false;
	}

	public void Destruir(Vector3 puntoImpacto, Vector3 impulso, GestorDestruccion gestor, bool evaluarColapso = true)
	{
		if (Destruida) return;
		Destruida = true;

		gestor?.GenerarEscombrosDePieza(this, puntoImpacto, impulso);

		if (evaluarColapso)
		{
			EdificioPadre?.NotificarPiezaDestruida(this, gestor);
		}
		AlDestruirse?.Invoke(this, gestor);

		QueueFree();
	}

	/// <summary>
	/// Desprende la pieza entera como cuerpo rígido Jolt cuando pierde su soporte estructural (derrumbe real).
	/// </summary>
	public void DesprenderPorColapso(GestorDestruccion gestor, Vector3 empujeInicial)
	{
		if (Destruida) return;
		Destruida = true;

		gestor?.ConvertirPiezaEnEscombroCayendo(this, empujeInicial);
		QueueFree();
	}
}

using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Señalización 3D prioritaria de La Coromoto:
/// 1) Nombres grandes pintados directamente sobre el asfalto (exactamente a y_asfalto + 0.14m).
/// 2) Letreros azules de esquina estilo Maracay a 3.2m de altura.
/// 3) Balizas y letreros flotantes (NoDepthTest=true) en lugares clave (Tu Esquina, Residencias Coromoto, Ali Fung, El Siglo, etc.).
/// </summary>
public partial class SenalizacionMaracay : Node3D
{
	public int TotalRotulosAsfalto { get; private set; }
	public int TotalPostesLetrero { get; private set; }
	public int TotalHitos { get; private set; }

	public sealed class RotuloCallePunto
	{
		public string Nombre { get; init; }
		public Vector3 Posicion { get; set; }
		public bool EsAvenida { get; init; }
	}

	private sealed class RotuloPendienteSnap
	{
		public Label3D Label;
		public RotuloCallePunto Punto;
		public Vector2 PosXZ;
		public Vector2 DirXZ;
	}

	private readonly List<RotuloCallePunto> _puntosRotulos = new();
	public IReadOnlyList<RotuloCallePunto> ObtenerPuntosRotulos() => _puntosRotulos;

	private Node3D _contAsfalto;
	private Node3D _contPostes;
	private Node3D _contHitos;
	private readonly List<Label3D> _etiquetasPostes = new();
	private readonly List<RotuloPendienteSnap> _rotulosPorAjustar = new();
	private readonly List<(Node3D nodo, Label3D lbl)> _postesPorAjustar = new();
	private sealed class PosteLetreroEstado
	{
		public int IndiceMm;
		public Vector3 PosBase;
		public Node3D NodoLetrero;
		public Label3D Label;
		public bool Derribado = false;
	}
	private readonly List<PosteLetreroEstado> _postesLetrero = new();
	private MultiMesh _mmPostesLetreros;
	private CylinderMesh _mallaPosteBatch;
	private StandardMaterial3D _matPosteBatch;
	private bool _snapPendiente = true;

	public void EstablecerEtiquetasVisibles(bool visible)
	{
		if (_contAsfalto != null && IsInstanceValid(_contAsfalto)) _contAsfalto.Visible = visible;
		if (_contHitos != null && IsInstanceValid(_contHitos)) _contHitos.Visible = visible;
		foreach (var lbl in _etiquetasPostes)
		{
			if (lbl != null && IsInstanceValid(lbl)) lbl.Visible = visible;
		}
	}

	public void Construir(
		IReadOnlyList<Mundo.TramoCalleInfo> tramos,
		IReadOnlyList<Mundo.LandmarkInfo> landmarks)
	{
		Name = "Senalizacion_Maracay";
		ColocarNombresEnAsfalto(tramos);
		ColocarHitosYBalizas(landmarks);
		TelemetriaLive.Info("SENALIZACION",
			$"Creados {TotalRotulosAsfalto} rótulos en asfalto, {TotalPostesLetrero} letreros de esquina y {TotalHitos} hitos elevados.");
	}

	private void ColocarNombresEnAsfalto(IReadOnlyList<Mundo.TramoCalleInfo> tramos)
	{
		if (tramos == null) return;

		_contAsfalto = new Node3D { Name = "Rotulos_Asfalto" };
		_contPostes = new Node3D { Name = "Letreros_Esquina" };
		AddChild(_contAsfalto);
		AddChild(_contPostes);
		var contAsfalto = _contAsfalto;
		var contPostes = _contPostes;

		var posicionesPorNombre = new Dictionary<string, List<Vector2>>(StringComparer.OrdinalIgnoreCase);
		var todasLasPosiciones = new List<Vector2>();
		var postesPos = new List<Vector2>();

		var mallaPoste = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.055f, Height = 3.1f, RadialSegments = 6, Rings = 1 };
		var matPoste = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.58f, 0.62f), Roughness = 0.5f, Metallic = 0.4f };
		_mallaPosteBatch = mallaPoste;
		_matPosteBatch = matPoste;

		foreach (var tramo in tramos)
		{
			if (string.IsNullOrWhiteSpace(tramo.Nombre) || tramo.Puntos3D == null || tramo.Puntos3D.Length < 2) continue;
			string nombre = tramo.Nombre.Trim();
			bool esAvenida = nombre.StartsWith("Avenida", StringComparison.OrdinalIgnoreCase) ||
							 nombre.StartsWith("Av.", StringComparison.OrdinalIgnoreCase);

			if (!posicionesPorNombre.TryGetValue(nombre, out var listaMismo))
			{
				listaMismo = new List<Vector2>();
				posicionesPorNombre[nombre] = listaMismo;
			}

			for (int i = 0; i < tramo.Puntos3D.Length - 1; i++)
			{
				Vector3 a3 = tramo.Puntos3D[i];
				Vector3 b3 = tramo.Puntos3D[i + 1];
				Vector2 a = new Vector2(a3.X, a3.Z);
				Vector2 b = new Vector2(b3.X, b3.Z);
				float segLen = a.DistanceTo(b);
				if (segLen < 7.0f) continue;

				// En tramos largos ponemos varios rótulos cada ~38m
				int muestras = Math.Max(1, Mathf.FloorToInt(segLen / 38.0f));
				for (int m = 0; m < muestras; m++)
				{
					float t = (m + 0.5f) / muestras;
					Vector3 mid3 = a3.Lerp(b3, t);
					Vector2 mid = new Vector2(mid3.X, mid3.Z);

					bool muyCercaMismo = false;
					foreach (var p in listaMismo)
					{
						if (p.DistanceSquaredTo(mid) < 36.0f * 36.0f) { muyCercaMismo = true; break; }
					}
					if (muyCercaMismo) continue;

					bool muyCercaOtro = false;
					foreach (var p in todasLasPosiciones)
					{
						if (p.DistanceSquaredTo(mid) < 12.0f * 12.0f) { muyCercaOtro = true; break; }
					}
					if (muyCercaOtro) continue;

					Vector2 dir = (b - a) / segLen;
					if (dir.X < -0.15f || (Mathf.Abs(dir.X) <= 0.15f && dir.Y > 0.0f))
					{
						dir = -dir;
					}

					// Base ortonormal plana sobre el asfalto: X a lo largo de la vía, Z apuntando hacia arriba (+Y)
					Vector3 xAxis = new Vector3(dir.X, 0.0f, dir.Y);
					Vector3 zAxis = Vector3.Up;
					Vector3 yAxis = zAxis.Cross(xAxis).Normalized();
					Basis basisPlano = new Basis(xAxis, yAxis, zAxis);

					// 1. Texto limpio y proporcionado pintado sobre el asfalto (en móvil se omite para ahorrar ~487 nodos Label3D y raycasts; se mantiene en HUD + postes de esquina)
					Vector3 posTexto = new Vector3(mid3.X, mid3.Y + 0.06f, mid3.Z);
					bool esMovilRot = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
					if (!esMovilRot)
					{
						var lbl = new Label3D
						{
							Text = nombre.ToUpperInvariant(),
							FontSize = esAvenida ? 44 : 38,
							PixelSize = esAvenida ? 0.019f : 0.016f,
							OutlineSize = 6,
							Modulate = esAvenida ? new Color(1.0f, 0.90f, 0.24f, 0.66f) : new Color(1.0f, 1.0f, 1.0f, 0.62f),
							OutlineModulate = new Color(0.04f, 0.05f, 0.07f, 0.40f),
							Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
							AlphaCut = Label3D.AlphaCutMode.Discard,
							DoubleSided = true,
							Shaded = false,
							CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
							RenderPriority = 12,
							VisibilityRangeEnd = 34.0f,
							Transform = new Transform3D(basisPlano, posTexto)
						};
						contAsfalto.AddChild(lbl);

						var puntoRot = new RotuloCallePunto
						{
							Nombre = nombre,
							Posicion = posTexto,
							EsAvenida = esAvenida
						};
						_puntosRotulos.Add(puntoRot);
						_rotulosPorAjustar.Add(new RotuloPendienteSnap
						{
							Label = lbl,
							Punto = puntoRot,
							PosXZ = mid,
							DirXZ = dir
						});
						TotalRotulosAsfalto++;
					}

					listaMismo.Add(mid);
					todasLasPosiciones.Add(mid);

					// 2. Letrero discreto de esquina sin marco opaco cada ~58m
					bool posteCerca = false;
					foreach (var pp in postesPos)
					{
						if (pp.DistanceSquaredTo(mid) < 55.0f * 55.0f) { posteCerca = true; break; }
					}
					if (!posteCerca)
					{
						Vector2 perp = new Vector2(-dir.Y, dir.X);
						Vector3 posPoste = new Vector3(mid3.X + perp.X * 3.8f, mid3.Y, mid3.Z + perp.Y * 3.8f);
						var nodoPoste = new Node3D { Position = posPoste };

						bool esMovilSenal = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
						bool esIntSenal = esMovilSenal || GestorGraficosMaracay.EsGpuIntegradaActual;
						nodoPoste.AddChild(new MeshInstance3D
						{
							Name = "TuboPoste",
							Mesh = mallaPoste,
							Position = new Vector3(0, 1.55f, 0),
							MaterialOverride = matPoste,
							CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
							VisibilityRangeEnd = esMovilSenal ? 44.0f : (esIntSenal ? 95.0f : 165.0f)
						});
						var lblPoste = new Label3D
						{
							Text = nombre.ToUpperInvariant(),
							FontSize = 32,
							PixelSize = 0.0095f,
							OutlineSize = 5,
							Modulate = new Color(1.0f, 1.0f, 1.0f, 0.72f),
							OutlineModulate = new Color(0.03f, 0.06f, 0.14f, 0.45f),
							Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
							AlphaCut = Label3D.AlphaCutMode.Discard,
							DoubleSided = true,
							Shaded = false,
							CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
							RenderPriority = 14,
							VisibilityRangeEnd = esMovilSenal ? 22.0f : 28.0f,
							Position = new Vector3(0, 3.05f, 0)
						};
						nodoPoste.AddChild(lblPoste);
						_etiquetasPostes.Add(lblPoste);
						_postesPorAjustar.Add((nodoPoste, lblPoste));

						contPostes.AddChild(nodoPoste);
						postesPos.Add(mid);
						TotalPostesLetrero++;
					}
				}
			}
		}
	}

	private void ColocarHitosYBalizas(IReadOnlyList<Mundo.LandmarkInfo> landmarks)
	{
		if (landmarks == null) return;

		_contHitos = new Node3D { Name = "Hitos_Lugares" };
		AddChild(_contHitos);
		var contHitos = _contHitos;

		var mallaBaliza = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.45f, Height = 46.0f, RadialSegments = 8, Rings = 1 };

		foreach (var lm in landmarks)
		{
			Color color;
			bool conRayo = false;

			if (lm.Tipo == "home")
			{
				color = new Color(0.24f, 1.0f, 0.52f);
				conRayo = true;
			}
			else if (lm.Tipo == "primary")
			{
				color = new Color(0.32f, 0.90f, 1.0f);
				conRayo = true;
			}
			else
			{
				color = new Color(1.0f, 0.86f, 0.32f);
			}

			// Los nombres flotantes limpios los proyecta MarcadoresHud (sin doble texto encimado).
			// Aquí dejamos únicamente los haces de luz verticales sutiles al estar cerca.
			if (conRayo)
			{
				var matHaz = new StandardMaterial3D
				{
					AlbedoColor = new Color(color.R, color.G, color.B, 0.15f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					CullMode = BaseMaterial3D.CullModeEnum.Disabled
				};
				contHitos.AddChild(new MeshInstance3D
				{
					Mesh = mallaBaliza,
					Position = new Vector3(lm.Posicion.X, lm.Posicion.Y + 23.0f, lm.Posicion.Z),
					VisibilityRangeEnd = 55.0f,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					MaterialOverride = matHaz
				});
			}

			TotalHitos++;
		}
	}

	/// <summary>
	/// En el primer tick de física Jolt, proyecta con raycast TODOS los rótulos de asfalto y postes de esquina
	/// exactamente sobre la calzada/suelo real con su pendiente exacta (0 letras flotando en todo el mapa).
	/// </summary>
	public override void _PhysicsProcess(double delta)
	{
		if (!_snapPendiente)
		{
			SetPhysicsProcess(false);
			return;
		}
		var space = GetWorld3D()?.DirectSpaceState;
		if (space == null) return;

		_snapPendiente = false;
		int ajustados = 0;
		int eliminados = 0;
		int postesAjustados = 0;
		int postesEliminados = 0;

		foreach (var item in _rotulosPorAjustar)
		{
			if (item.Label == null || !IsInstanceValid(item.Label)) continue;

			Vector3 oriC = new Vector3(item.PosXZ.X, 95.0f, item.PosXZ.Y);
			Vector3 finC = new Vector3(item.PosXZ.X, -25.0f, item.PosXZ.Y);
			var hitC = space.IntersectRay(PhysicsRayQueryParameters3D.Create(oriC, finC));
			if (hitC.Count == 0 || hitC["collider"].Obj is not Node colC || !colC.HasMeta("is_road_surface"))
			{
				// Si no cayó exactamente sobre asfalto/calzada (ej. techo, parque o borde fuera de vía), eliminar para nunca flotar
				item.Label.QueueFree();
				_puntosRotulos.Remove(item.Punto);
				eliminados++;
				continue;
			}

			Vector3 pC = hitC["position"].AsVector3();
			Vector3 nC = hitC["normal"].AsVector3().Normalized();
			if (nC.Y < 0.70f)
			{
				item.Label.QueueFree();
				_puntosRotulos.Remove(item.Punto);
				eliminados++;
				continue;
			}

			// Muestrear 2.2m atrás y adelante a lo largo de la calle para inclinar el texto exacto a la pendiente del asfalto
			Vector2 pA2 = item.PosXZ - item.DirXZ * 2.2f;
			Vector2 pB2 = item.PosXZ + item.DirXZ * 2.2f;
			var hitA = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(pA2.X, pC.Y + 12.0f, pA2.Y), new Vector3(pA2.X, pC.Y - 12.0f, pA2.Y)));
			var hitB = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(pB2.X, pC.Y + 12.0f, pB2.Y), new Vector3(pB2.X, pC.Y - 12.0f, pB2.Y)));

			Vector3 pA = (hitA.Count > 0 && hitA["collider"].Obj is Node colA && colA.HasMeta("is_road_surface"))
				? hitA["position"].AsVector3()
				: new Vector3(pA2.X, pC.Y, pA2.Y);
			Vector3 pB = (hitB.Count > 0 && hitB["collider"].Obj is Node colB && colB.HasMeta("is_road_surface"))
				? hitB["position"].AsVector3()
				: new Vector3(pB2.X, pC.Y, pB2.Y);

			// Si la calzada hace una curva/cresta brusca en este punto (> 0.20m de flecha), eliminar para que jamás sobresalga flotando
			float yMidLine = (pA.Y + pB.Y) * 0.5f;
			if (Mathf.Abs(pC.Y - yMidLine) > 0.20f)
			{
				item.Label.QueueFree();
				_puntosRotulos.Remove(item.Punto);
				eliminados++;
				continue;
			}

			Vector3 xAxis = (pB - pA).Normalized();
			Vector3 zAxis = nC;
			// Ortogonalizar xAxis sobre el plano real del asfalto
			xAxis = (xAxis - zAxis * xAxis.Dot(zAxis)).Normalized();
			if (xAxis.LengthSquared() < 0.01f) xAxis = new Vector3(item.DirXZ.X, 0.0f, item.DirXZ.Y).Normalized();
			Vector3 yAxis = zAxis.Cross(xAxis).Normalized();
			zAxis = xAxis.Cross(yAxis).Normalized();

			Vector3 posFinal = new Vector3(pC.X, Mathf.Max(pC.Y, yMidLine) + 0.055f, pC.Z);
			item.Label.GlobalTransform = new Transform3D(new Basis(xAxis, yAxis, zAxis), posFinal);
			item.Punto.Posicion = posFinal;
			ajustados++;
		}

		var posPostesBatch = new List<Vector3>(_postesPorAjustar.Count);
		foreach (var (nodoPoste, lblPoste) in _postesPorAjustar)
		{
			if (nodoPoste == null || !IsInstanceValid(nodoPoste)) continue;
			Vector3 p = nodoPoste.GlobalPosition;
			var hitP = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(p.X, 95.0f, p.Z), new Vector3(p.X, -25.0f, p.Z)));
			if (hitP.Count == 0 || (hitP["collider"].Obj is Node colP && (colP.HasMeta("is_building_chunk") || colP.HasMeta("interior_building_id"))))
			{
				_etiquetasPostes.Remove(lblPoste);
				nodoPoste.QueueFree();
				postesEliminados++;
				continue;
			}
			Vector3 hitPos = hitP["position"].AsVector3();
			Vector3 posAnclado = new Vector3(p.X, hitPos.Y, p.Z);
			nodoPoste.GlobalPosition = posAnclado;
			int idxMm = posPostesBatch.Count;
			posPostesBatch.Add(posAnclado + new Vector3(0.0f, 1.55f, 0.0f));
			_postesLetrero.Add(new PosteLetreroEstado
			{
				IndiceMm = idxMm,
				PosBase = posAnclado,
				NodoLetrero = nodoPoste,
				Label = lblPoste
			});
			var tubo = nodoPoste.GetNodeOrNull<MeshInstance3D>("TuboPoste");
			if (tubo != null && IsInstanceValid(tubo)) tubo.QueueFree();
			postesAjustados++;
		}

		// Fusionar todos los tubos metálicos de postes de esquina en 1 solo MultiMesh (96 DC -> 1 DC)
		if (posPostesBatch.Count > 0 && _mallaPosteBatch != null && _contPostes != null && IsInstanceValid(_contPostes))
		{
			var mmPostes = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				Mesh = _mallaPosteBatch,
				InstanceCount = posPostesBatch.Count
			};
			for (int i = 0; i < posPostesBatch.Count; i++)
			{
				mmPostes.SetInstanceTransform(i, new Transform3D(Basis.Identity, posPostesBatch[i]));
			}
			_mmPostesLetreros = mmPostes;
			_contPostes.AddChild(new MultiMeshInstance3D
			{
				Name = "PostesLetreros_MM",
				Multimesh = mmPostes,
				MaterialOverride = _matPosteBatch,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
		}

		_rotulosPorAjustar.Clear();
		_postesPorAjustar.Clear();
		SetPhysicsProcess(false);

		TelemetriaLive.Info("SENALIZACION",
			$"Snap exacto al asfalto completado: {ajustados} rótulos pegados a calzada ({eliminados} flotantes/fuera de vía eliminados) | " +
			$"{postesAjustados} letreros de esquina anclados ({postesEliminados} sobre edificios eliminados).");
	}

	public bool AplastarPostesPorTanque(Vector3 centroCasco, Vector3 dirMov, float radioXZ, GestorDestruccion gestor)
	{
		if (_postesLetrero.Count == 0) return false;
		bool aplasto = false;
		Vector3 frente = centroCasco + dirMov * 2.0f;
		float rSq = radioXZ * radioXZ;
		for (int i = 0; i < _postesLetrero.Count; i++)
		{
			var p = _postesLetrero[i];
			if (p.Derribado) continue;
			float dx1 = p.PosBase.X - centroCasco.X, dz1 = p.PosBase.Z - centroCasco.Z;
			float dx2 = p.PosBase.X - frente.X, dz2 = p.PosBase.Z - frente.Z;
			if ((dx1 * dx1 + dz1 * dz1 <= rSq || dx2 * dx2 + dz2 * dz2 <= rSq) && Mathf.Abs(p.PosBase.Y - centroCasco.Y) <= 4.5f)
			{
				DerribarPosteLetrero(p, gestor);
				aplasto = true;
			}
		}
		return aplasto;
	}

	public void AplicarExplosionAPostes(Vector3 centro, float radio, GestorDestruccion gestor)
	{
		if (_postesLetrero.Count == 0) return;
		float rMax = radio + 2.5f;
		float rSq = rMax * rMax;
		for (int i = 0; i < _postesLetrero.Count; i++)
		{
			var p = _postesLetrero[i];
			if (p.Derribado) continue;
			float dx = p.PosBase.X - centro.X, dz = p.PosBase.Z - centro.Z;
			if (dx * dx + dz * dz <= rSq && Mathf.Abs(p.PosBase.Y - centro.Y) <= rMax + 5.0f)
			{
				DerribarPosteLetrero(p, gestor);
			}
		}
	}

	private void DerribarPosteLetrero(PosteLetreroEstado p, GestorDestruccion gestor)
	{
		if (p.Derribado) return;
		p.Derribado = true;
		_mmPostesLetreros?.SetInstanceTransform(p.IndiceMm, new Transform3D(Basis.FromScale(Vector3.Zero), p.PosBase + new Vector3(0.0f, 1.55f, 0.0f)));
		if (p.Label != null) _etiquetasPostes.Remove(p.Label);
		if (p.NodoLetrero != null && IsInstanceValid(p.NodoLetrero)) p.NodoLetrero.QueueFree();
		gestor?.CrearEscombrosPoste(p.PosBase + Vector3.Up * 1.6f);
	}
}

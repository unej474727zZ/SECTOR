using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Controlador completo de avatar humanoide (Mixamo SkeletonProfileHumanoid) para Sector 5:
/// - Locomoción instantánea sin deslizamiento (estados separados idle_stand / move con Sync=true y root motion limpio).
/// - Posicionamiento Weapon-First calibrado por arma sobre AimPivot (15 armas completas, estilo D:\o_s_s_vr).
/// - Solver IK analítico de 2 huesos (UpperArm -> LowerArm -> Hand) + cierre procedural de los 5 dedos por mano.
/// - MODO MOTO: sienta al avatar sobre Motorcycle.glb con animación 'driving' e IK de ambas manos al manubrio.
/// - True-FPS: en 1ª persona mantiene visibles brazos, manos y armas; oculta únicamente Neck/Head.
/// </summary>
public partial class AvatarRigController : Node3D
{
	public const int TotalArmas = 20;

	private sealed class WeaponRigDef
	{
		public Vector3 Pos;
		public Vector3 Offset1P;
		public Vector3 RotDeg;
		public float Escala = 1.0f;
		public float TorsoBladeDeg = 0.0f;
		public bool DedoIndiceGatillo = true;
		public bool HandSigueRotacionArma = false;
		public bool UsaIkDer = true;
		public Vector3 GripR;
		public Vector3 FingerDirR = Vector3.Forward;
		public Vector3 PalmDirR = Vector3.Left;
		public Vector3 PoleR = new Vector3(0.75f, -0.55f, 0.35f);
		public float CurlDer = 68.0f;

		public bool UsaIkIzq = true;
		public Vector3 GripL;
		public Vector3 FingerDirL = Vector3.Forward;
		public Vector3 PalmDirL = Vector3.Right;
		public Vector3 PoleL = new Vector3(-0.75f, -0.55f, 0.35f);
		public float CurlIzq = 60.0f;

		public bool EsDual = false;
	}

	private static readonly WeaponRigDef[] ArmaRigs =
	{
		// [0] M16A2 (agarres medidos en m16a2_clean.glb y alineados estilo o_s_s: palma derecha firme en empuñadura hacia gatillo + palma izquierda abrazando el guardamano acanalado)
		new()
		{
			Pos = new Vector3(0.095f, -0.088f, -0.29f), Offset1P = new Vector3(0.0f, 0.055f, -0.02f),
			RotDeg = Vector3.Zero, Escala = 0.88f, TorsoBladeDeg = 20.0f,
			GripR = new Vector3(0.006f, -0.014f, 0.028f), FingerDirR = new Vector3(-0.14f, 0.06f, -0.988f), PalmDirR = Vector3.Left,
			PoleR = new Vector3(0.75f, -0.65f, 0.25f), CurlDer = 88.0f,
			GripL = new Vector3(-0.006f, 0.032f, -0.225f), FingerDirL = new Vector3(0.80f, 0.06f, -0.59f), PalmDirL = new Vector3(0.50f, 0.85f, -0.14f),
			PoleL = new Vector3(-0.52f, -0.82f, 0.24f), CurlIzq = 84.0f
		},
		// [1] Dual Desert Eagle (Akimbo simétrico exacto estilo o_s_s: ambas pistolas visibles, cant táctico y retroceso alterno real)
		new()
		{
			Pos = new Vector3(0.172f, -0.125f, -0.37f), Offset1P = new Vector3(0.0f, 0.06f, -0.02f),
			RotDeg = new Vector3(0.0f, 0.0f, -5.0f), Escala = 1.0f, EsDual = true, HandSigueRotacionArma = true,
			GripR = new Vector3(0.022f, 0.016f, 0.014f), FingerDirR = new Vector3(-0.04f, -0.02f, -0.999f), PalmDirR = new Vector3(-0.996f, 0.087f, 0.0f), CurlDer = 82.0f,
			GripL = new Vector3(-0.022f, 0.016f, 0.014f), FingerDirL = new Vector3(0.04f, -0.02f, -0.999f), PalmDirL = new Vector3(0.996f, 0.087f, 0.0f), CurlIzq = 82.0f
		},
		// [2] Dual SMGs (Akimbo simétrico exacto estilo o_s_s: ambas SMGs visibles, cant táctico y retroceso alterno real)
		new()
		{
			Pos = new Vector3(0.172f, -0.180f, -0.37f), Offset1P = new Vector3(0.0f, 0.06f, -0.02f),
			RotDeg = new Vector3(0.0f, 0.0f, -5.0f), Escala = 0.95f, EsDual = true, HandSigueRotacionArma = true,
			GripR = new Vector3(0.022f, 0.072f, 0.016f), FingerDirR = new Vector3(-0.04f, -0.02f, -0.999f), PalmDirR = new Vector3(-0.996f, 0.087f, 0.0f), CurlDer = 82.0f,
			GripL = new Vector3(-0.022f, 0.072f, 0.016f), FingerDirL = new Vector3(0.04f, -0.02f, -0.999f), PalmDirL = new Vector3(0.996f, 0.087f, 0.0f), CurlIzq = 82.0f
		},
		// [3] Sniper .50 Cal (empuñadura bullpup real medida en sniper_50cal_clean.glb: trigger Z=-0.442, grip_bmg_0 Z=[-0.165,-0.114]; dedos cerrados firmes sin flotar)
		new()
		{
			Pos = new Vector3(0.062f, 0.012f, -0.63f), Offset1P = new Vector3(0.0f, 0.044f, -0.04f),
			RotDeg = new Vector3(0.0f, 180.0f, 0.0f), Escala = 0.58f, TorsoBladeDeg = 28.0f,
			GripR = new Vector3(-0.004f, -0.070f, -0.565f), FingerDirR = new Vector3(-0.14f, -0.06f, -0.988f), PalmDirR = Vector3.Left, PoleR = new Vector3(0.95f, -0.65f, 0.06f), CurlDer = 92.0f,
			GripL = new Vector3(0.010f, -0.106f, -0.142f), FingerDirL = new Vector3(0.20f, -0.04f, -0.978f), PalmDirL = new Vector3(0.97f, 0.06f, 0.24f),
			PoleL = new Vector3(-0.84f, -0.62f, 0.18f), CurlIzq = 90.0f
		},
		// [4] Minigun M134 (disparo desde la cadera; agarre en barra vertical frontal izq + asa trasera der)
		new()
		{
			Pos = new Vector3(0.08f, -0.26f, -0.27f), Offset1P = new Vector3(0.0f, 0.06f, -0.04f), Escala = 0.84f, DedoIndiceGatillo = false,
			GripR = new Vector3(0.002f, 0.058f, 0.252f), FingerDirR = new Vector3(-0.22f, -0.15f, -0.96f), PalmDirR = Vector3.Left, CurlDer = 80.0f,
			GripL = new Vector3(-0.140f, 0.035f, 0.010f), FingerDirL = new Vector3(0.50f, -0.10f, -0.86f), PalmDirL = Vector3.Right,
			PoleL = new Vector3(-0.88f, -0.40f, 0.25f), CurlIzq = 80.0f
		},
		// [5] Lanzallamas Táctico (palma izquierda por encima del manillar frontal + mano derecha en empuñadura trasera)
		new()
		{
			Pos = new Vector3(0.06f, -0.22f, -0.27f), Offset1P = new Vector3(-0.02f, 0.06f, -0.04f), Escala = 0.86f, TorsoBladeDeg = 10.0f, DedoIndiceGatillo = false,
			GripR = new Vector3(0.085f, -0.005f, 0.200f), FingerDirR = new Vector3(-0.28f, -0.20f, -0.94f), PalmDirR = Vector3.Left, CurlDer = 76.0f,
			GripL = new Vector3(-0.052f, 0.105f, -0.045f), FingerDirL = new Vector3(0.68f, -0.18f, -0.71f), PalmDirL = new Vector3(0.30f, -0.92f, -0.24f),
			PoleL = new Vector3(-0.80f, -0.55f, 0.30f), CurlIzq = 76.0f
		},
		// [6] Motosierra (en 1ªP se eleva y agranda al estilo DOOM para lucir una gran motosierra demente!)
		new()
		{
			Pos = new Vector3(0.09f, -0.24f, -0.24f), Offset1P = new Vector3(0.055f, 0.165f, -0.075f),
			RotDeg = new Vector3(11.0f, 12.0f, -8.0f), Escala = 0.98f, TorsoBladeDeg = 16.0f, DedoIndiceGatillo = false,
			GripR = new Vector3(0.025f, -0.058f, 0.105f), FingerDirR = new Vector3(-0.30f, -0.20f, -0.93f), PalmDirR = Vector3.Left, CurlDer = 80.0f,
			GripL = new Vector3(0.010f, 0.144f, -0.188f), FingerDirL = new Vector3(0.78f, -0.25f, -0.56f), PalmDirL = new Vector3(0.15f, -0.97f, -0.15f),
			PoleL = new Vector3(-0.90f, -0.38f, 0.32f), CurlIzq = 80.0f
		},
		// [7] Twin DShK 12.7mm (spade grips reales en la parte trasera de Object_28, igual que twin_dshk_bazooka_weapon.gd)
		new()
		{
			Pos = new Vector3(0.0f, -0.28f, -0.25f), Offset1P = new Vector3(0.0f, 0.04f, -0.06f), Escala = 1.40f, DedoIndiceGatillo = false,
			GripR = new Vector3(0.052f, 0.051f, -0.081f), FingerDirR = new Vector3(-0.18f, 0.20f, -0.96f), PalmDirR = Vector3.Left,
			PoleR = new Vector3(0.85f, -0.50f, 0.35f), CurlDer = 80.0f,
			GripL = new Vector3(-0.071f, 0.051f, -0.081f), FingerDirL = new Vector3(0.18f, 0.20f, -0.96f), PalmDirL = Vector3.Right,
			PoleL = new Vector3(-0.85f, -0.50f, 0.35f), CurlIzq = 80.0f
		},
		// [8] Pistola Gancho (empuñadura real pCube5_ammo_0 en grapple_gun_clean.glb)
		new()
		{
			Pos = new Vector3(0.06f, -0.115f, -0.35f), Offset1P = new Vector3(0.0f, 0.06f, 0.02f), Escala = 1.0f,
			GripR = new Vector3(0.0f, -0.005f, -0.026f), FingerDirR = new Vector3(-0.22f, -0.12f, -0.97f), PalmDirR = Vector3.Left, CurlDer = 76.0f,
			GripL = new Vector3(-0.018f, -0.012f, -0.018f), FingerDirL = new Vector3(0.62f, 0.12f, -0.78f), PalmDirL = new Vector3(0.75f, 0.25f, 0.60f),
			PoleL = new Vector3(-0.65f, -0.70f, 0.30f), CurlIzq = 72.0f
		},
		// [9] RPG-7 apoyado limpio sobre el hombro derecho (sin rozar cabeza/mejilla)
		new()
		{
			Pos = new Vector3(0.215f, 0.005f, -0.12f), Offset1P = new Vector3(-0.02f, 0.02f, 0.0f), Escala = 1.0f, TorsoBladeDeg = 18.0f,
			GripR = new Vector3(0.0f, -0.06f, -0.15f), FingerDirR = new Vector3(-0.22f, -0.20f, -0.95f), PalmDirR = Vector3.Left, CurlDer = 76.0f,
			GripL = new Vector3(0.0f, -0.01f, -0.22f), FingerDirL = new Vector3(0.45f, 0.28f, -0.84f), PalmDirL = new Vector3(0.42f, 0.88f, -0.18f),
			PoleL = new Vector3(-0.65f, -0.75f, 0.25f), CurlIzq = 66.0f
		},
		// [10] ATGM Javelin apoyado limpio sobre el hombro derecho (despejado de la cara)
		new()
		{
			Pos = new Vector3(0.225f, 0.005f, -0.12f), Offset1P = new Vector3(-0.02f, 0.02f, 0.0f), Escala = 1.0f, TorsoBladeDeg = 18.0f,
			GripR = new Vector3(0.0f, -0.05f, -0.16f), FingerDirR = new Vector3(-0.22f, -0.20f, -0.95f), PalmDirR = Vector3.Left, CurlDer = 76.0f,
			GripL = new Vector3(0.0f, -0.01f, -0.23f), FingerDirL = new Vector3(0.45f, 0.28f, -0.84f), PalmDirL = new Vector3(0.42f, 0.88f, -0.18f),
			PoleL = new Vector3(-0.65f, -0.75f, 0.25f), CurlIzq = 66.0f
		},
		// [11] Mina C-4 (una mano derecha natural relajada, brazo izquierdo libre/relajado)
		new()
		{
			Pos = new Vector3(0.21f, -0.21f, -0.30f), Offset1P = new Vector3(-0.05f, 0.21f, 0.02f), RotDeg = new Vector3(12.0f, -24.0f, 6.0f), Escala = 1.0f,
			GripR = new Vector3(0.0f, -0.01f, 0.02f), FingerDirR = new Vector3(-0.45f, 0.35f, -0.82f), PalmDirR = new Vector3(-0.55f, 0.65f, 0.52f),
			CurlDer = 62.0f, UsaIkIzq = false, DedoIndiceGatillo = false
		},
		// [12] Granada M67 (una mano derecha natural, brazo izquierdo libre/relajado)
		new()
		{
			Pos = new Vector3(0.21f, -0.18f, -0.30f), Offset1P = new Vector3(-0.05f, 0.20f, 0.02f), Escala = 1.0f,
			GripR = new Vector3(0.0f, 0.0f, 0.01f), FingerDirR = new Vector3(-0.45f, 0.20f, -0.87f), PalmDirR = new Vector3(-0.78f, 0.25f, 0.56f),
			CurlDer = 70.0f, UsaIkIzq = false, DedoIndiceGatillo = false
		},
		// [13] Granada Antitanque RKG-3 (una mano derecha natural, brazo izquierdo libre/relajado)
		new()
		{
			Pos = new Vector3(0.21f, -0.18f, -0.30f), Offset1P = new Vector3(-0.05f, 0.20f, 0.02f), Escala = 1.0f,
			GripR = new Vector3(0.0f, -0.02f, 0.01f), FingerDirR = new Vector3(-0.40f, 0.15f, -0.90f), PalmDirR = new Vector3(-0.82f, 0.20f, 0.52f),
			CurlDer = 72.0f, UsaIkIzq = false, DedoIndiceGatillo = false
		},
		// [14] Designador Satélite (tablet sostenida con ambas manos frente al pecho)
		new()
		{
			Pos = new Vector3(0.0f, -0.17f, -0.35f), Offset1P = new Vector3(0.0f, 0.08f, 0.0f), RotDeg = new Vector3(-24.0f, 0.0f, 0.0f), Escala = 1.0f,
			GripR = new Vector3(0.11f, 0.0f, 0.0f), FingerDirR = new Vector3(-0.20f, 0.55f, -0.81f), PalmDirR = Vector3.Left, CurlDer = 56.0f,
			GripL = new Vector3(-0.11f, 0.0f, 0.0f), FingerDirL = new Vector3(0.20f, 0.55f, -0.81f), PalmDirL = Vector3.Right, CurlIzq = 56.0f,
			DedoIndiceGatillo = false
		},
		// [15] Granada de Humo Táctico M18 (una mano derecha natural)
		new()
		{
			Pos = new Vector3(0.21f, -0.18f, -0.30f), Offset1P = new Vector3(-0.05f, 0.20f, 0.02f), Escala = 1.0f,
			GripR = new Vector3(0.0f, -0.01f, 0.01f), FingerDirR = new Vector3(-0.42f, 0.18f, -0.88f), PalmDirR = new Vector3(-0.80f, 0.22f, 0.54f),
			CurlDer = 72.0f, UsaIkIzq = false, DedoIndiceGatillo = false
		},
		// [16] Revólver Magnum .44 (agarre táctico a dos manos con índice curvado sobre el gatillo + tambor/martillo animados)
		new()
		{
			Pos = new Vector3(0.055f, -0.105f, -0.37f), Offset1P = new Vector3(0.0f, 0.062f, -0.015f), Escala = 1.0f, TorsoBladeDeg = 8.0f,
			GripR = new Vector3(0.010f, 0.006f, 0.008f), FingerDirR = new Vector3(-0.10f, 0.01f, -0.995f), PalmDirR = Vector3.Left, CurlDer = 76.0f,
			GripL = new Vector3(-0.014f, -0.004f, 0.008f), FingerDirL = new Vector3(0.66f, 0.08f, -0.75f), PalmDirL = new Vector3(0.78f, 0.22f, 0.58f),
			PoleL = new Vector3(-0.62f, -0.72f, 0.30f), CurlIzq = 74.0f
		},
		// [17] Cuchillo Táctico de Combate (knife_clean.glb: filo al frente -Z, hoja +Y, empuñadura centrada en 0,0,0)
		new()
		{
			Pos = new Vector3(0.24f, -0.18f, -0.35f), Offset1P = new Vector3(-0.045f, 0.085f, -0.02f),
			RotDeg = new Vector3(-20.0f, 12.0f, 10.0f), Escala = 1.0f, TorsoBladeDeg = 12.0f,
			DedoIndiceGatillo = false, HandSigueRotacionArma = true,
			GripR = new Vector3(0.006f, 0.0f, 0.005f), FingerDirR = new Vector3(-0.08f, 0.0f, -0.996f), PalmDirR = Vector3.Left,
			PoleR = new Vector3(0.78f, -0.52f, 0.34f), CurlDer = 82.0f, UsaIkIzq = false
		},
		// [18] Palanca Industrial Crowbar (crowbar_clean.glb: gancho curvo al frente -Z, barra +Y, agarre en 0,0,0)
		new()
		{
			Pos = new Vector3(0.26f, -0.22f, -0.35f), Offset1P = new Vector3(-0.045f, 0.085f, -0.02f),
			RotDeg = new Vector3(-24.0f, 8.0f, 12.0f), Escala = 1.0f, TorsoBladeDeg = 14.0f,
			DedoIndiceGatillo = false, HandSigueRotacionArma = true,
			GripR = new Vector3(0.008f, 0.0f, 0.005f), FingerDirR = new Vector3(-0.08f, 0.0f, -0.996f), PalmDirR = Vector3.Left,
			PoleR = new Vector3(0.80f, -0.50f, 0.34f), CurlDer = 84.0f, UsaIkIzq = false
		},
		// [19] Katana Táctica Sci-Fi (katana_clean.glb: filo verde neón -Z, hoja +Y 88cm, empuñadura centrada en 0,0,0)
		new()
		{
			Pos = new Vector3(0.22f, -0.20f, -0.36f), Offset1P = new Vector3(-0.04f, 0.08f, -0.02f),
			RotDeg = new Vector3(-18.0f, 14.0f, 12.0f), Escala = 1.0f, TorsoBladeDeg = 16.0f,
			DedoIndiceGatillo = false, HandSigueRotacionArma = true,
			GripR = new Vector3(0.006f, 0.0f, 0.005f), FingerDirR = new Vector3(-0.08f, 0.0f, -0.996f), PalmDirR = Vector3.Left,
			PoleR = new Vector3(0.80f, -0.50f, 0.34f), CurlDer = 86.0f, UsaIkIzq = false
		},
	};

	public int AvatarId { get; private set; } = -1;
	public bool Cargado => _skeleton != null && GodotObject.IsInstanceValid(_skeleton);
	public bool EnPrimeraPersona { get; private set; } = false;
	public bool ModoCasual { get; private set; } = false;
	public bool EnProne { get; private set; } = false;
	public bool AnimacionCongelada { get; private set; } = false;
	public float HipsRestY { get; private set; } = 1.00f;

	private Node3D _modeloRaiz;
	private Skeleton3D _skeleton;
	private AnimationPlayer _animPlayer;
	private AnimationTree _animTree;
	private BoneAttachment3D _manoDerecha;
	private BoneAttachment3D _caderaSocket;

	// Pivote ergonómico de armas anclado dinámicamente a la altura/avance real de hombros del avatar y alineado con el aim pitch
	private Node3D _aimPivot;
	private float _chestHeight = 1.38f;
	private float _shoulderHeight = 1.38f;
	private float _liveAimPivotY = 1.38f;
	private float _liveAimPivotZ = 0.0f;
	private float _armReach = 0.48f;
	private readonly Node3D[] _propsArma = new Node3D[TotalArmas];
	private readonly Node3D[] _muzzles = new Node3D[TotalArmas];
	private Node3D _propDualDeagleIzq;
	private Node3D _propDualSmgIzq;
	private Node3D _muzzleDeagleIzq;
	private Node3D _muzzleSmgIzq;
	private Node3D _muzzleDshkIzq;
	private Node3D _muzzleDshkDer;
	private readonly EfectosArmas3D _efectosArmas = new();
	private Node3D _minigunBarrels;
	private float _minigunSpinSpeed = 0.0f;
	private Node3D _revolverChamber;
	private Node3D _revolverHammer;
	private Node3D _revolverTrigger;
	private Node3D _revolverUnloader;
	private float _revolverChamberAngle = 0.0f;
	private float _revolverChamberTarget = 0.0f;
	private float _revolverShotAnim = 0.0f;
	private float _revolverReloadTimer = 0.0f;

	// Props en BoneAttachment3D RightHand exclusivos para animaciones de plantar C-4, lanzar granada y Katana en FIGHT
	private Node3D _propC4Mano;
	private Node3D _propM67Mano;
	private Node3D _propRkg3Mano;
	private Node3D _propHumoMano;
	private Node3D _propKatanaMano;
	private Node3D _propKatanaVaina;
	private Node3D _propKatanaEnVaina;
	private MeshInstance3D _katanaSlashVfx;
	private StandardMaterial3D _katanaSlashMat;
	private float _katanaSlashVfxTimer = 0.0f;
	private float _katanaSlashVfxDur = 0.22f;

	// Modo Moto (piloto sentado sobre el sillín con IK de manos en los puños y pies en los estribos)
	private bool _enMoto = false;
	private Node3D _motoGripIzq;
	private Node3D _motoGripDer;
	private Node3D _motoFootpegIzq;
	private Node3D _motoFootpegDer;

	private readonly List<MeshInstance3D> _mallasAvatar = new();
	private MeshInstance3D _flashBocaAvatar;
	private MeshInstance3D _flashBocaAvatar2;
	private float _flashTimer = 0.0f;
	private bool _dualNextRight = true;
	private bool _ultimoDisparoDualDer = true;
	private bool _tieneObjetivoMiraMundo = false;
	private Vector3 _objetivoMiraMundo = Vector3.Zero;
	private float _recoilBackZ = 0.0f;
	private float _recoilPitch = 0.0f;
	private float _recoilDualDerZ = 0.0f;
	private float _recoilDualIzqZ = 0.0f;
	// Estado Akimbo exacto estilo o_s_s (Dual Desert Eagle & Dual SMGs: zoom convergente + retroceso alterno + corredera/cerrojo/martillo + recarga 3 fases)
	private float _akimboAdsBlend = 0.0f;
	private float _akimboRecoilR = 0.0f;
	private float _akimboRecoilL = 0.0f;
	private float _akimboReloadTimer = 0.0f;
	private float _akimboReloadDur = 1.65f;
	private bool _akimboMagDropped = false;
	private float _akimboIdleTime = 0.0f;
	private Node3D _deSlideR, _deSlideL, _deHammerR, _deHammerL, _deMagR, _deMagL, _deBulletR, _deBulletL;
	private Vector3 _deSlideRRest, _deSlideLRest, _deMagRRest, _deMagLRest, _deBulletRRest, _deBulletLRest;
	private Basis _deHammerRRest = Basis.Identity, _deHammerLRest = Basis.Identity;
	private Node3D _smgBoltR, _smgBoltL, _smgMagR, _smgMagL, _smgBulletR, _smgBulletL;
	private Vector3 _smgBoltRRest, _smgBoltLRest, _smgMagRRest, _smgMagLRest, _smgBulletRRest, _smgBulletLRest;
	private static BoxMesh _akimboDroppedMagMesh;
	private static StandardMaterial3D _akimboDroppedMagMat;
	private static CylinderMesh _akimboCasingMesh;
	private static StandardMaterial3D _akimboCasingMat;
	private float _meleeSwingTimer = 0.0f;
	private float _meleeSwingDur = 0.30f;
	private int _meleeSwingCombo = 0;
	private bool _meleeSwingEsPalanca = false;
	private int _meleeAutoComboCounter = 0;

	private int _armaActual = 0;
	private float _timerOcultarMano = 0.0f;
	private float _timerPlantarSuelo = 0.0f;
	private float _timerPlantarPared = 0.0f;
	private float _timerLanzarGranada = 0.0f;
	private float _timerDetonar = 0.0f;
	private float _aimPitchRad = 0.0f;
	private bool _enVehiculo = false;
	private bool _enAsiento = false;
	private bool _sentadoHablando = false;
	private float _timerSitEnter = 0.0f;
	private float _timerSitExit = 0.0f;
	private float _timerProneEnter = 0.0f;
	private float _timerProneExit = 0.0f;
	public bool ModoKungFu { get; private set; } = false;
	public bool ModoKatanaFight { get; private set; } = false;
	public bool BloqueandoKungFu { get; set; } = false;
	public bool EnAccionKungFu => _timerKfAccion > 0.0f;
	public bool EnAccionParkour => _timerKfAccion > 0.0f && _kfAccionActual.StartsWith("pk_", StringComparison.Ordinal);
	public bool EnClimb1m => _timerClimb1m > 0.0f;
	private float _timerKfAccion = 0.0f;
	private float _durKfAccion = 0.0f;
	private string _kfAccionActual = "";
	private string _kfEstadoTransActual = "";
	private bool _kfAccionInterrumpible = false;
	private string _kfColaAnim = "";
	private float _kfColaDur = 0.0f;
	private float _kfColaScale = 1.0f;
	private bool _kfColaInterrumpible = false;
	private AnimationNodeAnimation _nodeKfDynA;
	private AnimationNodeAnimation _nodeKfDynB;
	private AnimationNodeAnimation _nodeKatIdleDyn;
	private AnimationNodeAnimation _nodeJumpDyn;
	private AnimationNodeAnimation _nodeDeathDyn;
	private AnimationNodeAnimation _nodeKatCrouchMoveDyn;
	private string _clipJumpNormal = "loco_jump";
	private bool _kfDynUseB = false;
	private float _katIdleCycleTimer = 4.5f;
	private int _katIdleVariant = 0;
	private bool _eraBloqueandoKatana = false;
	private bool _katCrouchMoviendoPrev = false;
	private bool _eraMuertoRig = false;
	private float _timerClimb1m = 0.0f;
	private bool _enCaidaLibre = false;
	private float _timerLand = 0.0f;
	private float _timerLandBloqueo = 0.0f;
	private bool _landEsFuerte = false;
	private bool _muerto = false;
	private bool _modoPreview = false;
	private bool _corriendoAnim = false;
	private string _estadoAnimActual = "";

	private int _lodIntervalFrames = 1;
	private int _lodCounter = 0;
	private float _lodAccumDt = 0.0f;
	private bool _ocultarArmaPorDistancia = false;
	private bool _ocultarArmaPorAds = false;
	private Node3D _anclaArmaAds = null;
	private Node3D _anclaArmaAdsIzq = null;

	public void EstablecerOcultarArmaPorAds(bool ocultar)
	{
		if (!ocultar)
		{
			_anclaArmaAds = null;
			_anclaArmaAdsIzq = null;
		}
		if (_ocultarArmaPorAds == ocultar) return;
		_ocultarArmaPorAds = ocultar;
		ActualizarVisibilidadArmas();
	}

	public void EstablecerAnclaArmaAds(Node3D modDer, Node3D modIzq = null)
	{
		_anclaArmaAds = modDer;
		_anclaArmaAdsIzq = modIzq;
	}

	private int _boneHipsIdx = -1;
	private int _boneSpineIdx = -1;
	private int _boneNeckIdx = -1;
	private int _boneHeadIdx = -1;
	private int _boneChestIdx = -1;
	private int _boneUpperChestIdx = -1;
	private int _boneLeftShoulderIdx = -1;
	private int _boneLeftUpperArmIdx = -1;
	private int _boneLeftLowerArmIdx = -1;
	private int _boneLeftHandIdx = -1;
	private int _boneRightShoulderIdx = -1;
	private int _boneRightUpperArmIdx = -1;
	private int _boneRightLowerArmIdx = -1;
	private int _boneRightHandIdx = -1;
	private int _boneLeftUpperLegIdx = -1;
	private int _boneLeftLowerLegIdx = -1;
	private int _boneLeftFootIdx = -1;
	private int _boneRightUpperLegIdx = -1;
	private int _boneRightLowerLegIdx = -1;
	private int _boneRightFootIdx = -1;

	private readonly List<int> _dedosDer = new();
	private readonly List<int> _pulgarDer = new();
	private readonly List<int> _dedosIzq = new();
	private readonly List<int> _pulgarIzq = new();

	private static readonly string[] HuesosTrenSuperior =
	{
		"Spine", "Chest", "UpperChest", "Neck", "Head",
		"LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
		"LeftThumbMetacarpal", "LeftThumbProximal", "LeftThumbDistal",
		"LeftIndexProximal", "LeftIndexIntermediate", "LeftIndexDistal",
		"LeftMiddleProximal", "LeftMiddleIntermediate", "LeftMiddleDistal",
		"LeftRingProximal", "LeftRingIntermediate", "LeftRingDistal",
		"LeftLittleProximal", "LeftLittleIntermediate", "LeftLittleDistal",
		"RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
		"RightThumbMetacarpal", "RightThumbProximal", "RightThumbDistal",
		"RightIndexProximal", "RightIndexIntermediate", "RightIndexDistal",
		"RightMiddleProximal", "RightMiddleIntermediate", "RightMiddleDistal",
		"RightRingProximal", "RightRingIntermediate", "RightRingDistal",
		"RightLittleProximal", "RightLittleIntermediate", "RightLittleDistal",
	};

	public bool CargarAvatar(int avatarId, bool modoPreview = false, bool cargarArmas = true)
	{
		_modoPreview = modoPreview;
		AvatarId = Mathf.Clamp(avatarId, 0, AvatarCatalog.Avatares.Count - 1);
		var info = AvatarCatalog.Obtener(AvatarId);
		return CargarAvatarDesdeRuta(info.RutaGlb, modoPreview, cargarArmas, info.Codigo);
	}

	public bool CargarAvatarDesdeRuta(string rutaGlb, bool modoPreview = false, bool cargarArmas = false, string etiqueta = "")
	{
		_modoPreview = modoPreview;
		LimpiarActual();

		var scene = ResourceLoader.Load<PackedScene>(rutaGlb);
		if (scene == null)
		{
			GD.PushError($"[AVATAR_RIG] No se pudo cargar {rutaGlb}");
			return false;
		}

		_modeloRaiz = scene.Instantiate<Node3D>();
		_modeloRaiz.Name = "ModeloAvatar";
		// Mixamo exportado mira hacia +Z; rotamos 180° en Y para alinear con el frente -Z de Godot
		_modeloRaiz.Rotation = new Vector3(0.0f, Mathf.Pi, 0.0f);
		AddChild(_modeloRaiz);

		_skeleton = BuscarSkeleton(_modeloRaiz);
		if (_skeleton == null)
		{
			GD.PushError($"[AVATAR_RIG] {(string.IsNullOrEmpty(etiqueta) ? rutaGlb : etiqueta)} no tiene Skeleton3D.");
			return false;
		}
		// Garantizar compatibilidad con los Animation tracks 'Skeleton3D:BoneName' incluso tras retargeting (GeneralSkeleton)
		_skeleton.Name = "Skeleton3D";

		ResolverHuesos();
		RecopilarMallas(_modeloRaiz);
		ConfigurarAnimaciones();
		if (cargarArmas)
		{
			ConstruirArmasYManos();
		}

		if (_animTree != null)
		{
			_animTree.MixerApplied += AlActualizarEsqueleto;
		}

		if (_flashBocaAvatar == null || !GodotObject.IsInstanceValid(_flashBocaAvatar))
		{
			_flashBocaAvatar = new MeshInstance3D
			{
				Name = "FlashBocaAvatar",
				Mesh = new SphereMesh { Radius = 0.052f, Height = 0.104f, RadialSegments = 6, Rings = 4 },
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.85f, 0.25f),
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
				}
			};
			AddChild(_flashBocaAvatar);
		}
		if (_flashBocaAvatar2 == null || !GodotObject.IsInstanceValid(_flashBocaAvatar2))
		{
			_flashBocaAvatar2 = new MeshInstance3D
			{
				Name = "FlashBocaAvatar2",
				Mesh = new SphereMesh { Radius = 0.052f, Height = 0.104f, RadialSegments = 6, Rings = 4 },
				Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1.0f, 0.85f, 0.25f),
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
				}
			};
			AddChild(_flashBocaAvatar2);
		}

		EquiparArma(_armaActual);
		EstablecerModoPrimeraPersona(EnPrimeraPersona);
		if (cargarArmas || _modoPreview)
		{
			AplicarPersonalizacionAvatar(AvatarCatalog.PerfilActual?.Custom);
			if (cargarArmas) AplicarAccesoriosArmasGuardados();
		}
		AlActualizarEsqueleto();
		return true;
	}

	private void ResolverHuesos()
	{
		_boneHipsIdx = _skeleton.FindBone("Hips");
		_boneSpineIdx = _skeleton.FindBone("Spine");
		_boneNeckIdx = _skeleton.FindBone("Neck");
		_boneHeadIdx = _skeleton.FindBone("Head");
		_boneChestIdx = _skeleton.FindBone("Chest");
		_boneUpperChestIdx = _skeleton.FindBone("UpperChest");
		_boneLeftShoulderIdx = _skeleton.FindBone("LeftShoulder");
		_boneLeftUpperArmIdx = _skeleton.FindBone("LeftUpperArm");
		_boneLeftLowerArmIdx = _skeleton.FindBone("LeftLowerArm");
		_boneLeftHandIdx = _skeleton.FindBone("LeftHand");
		_boneRightShoulderIdx = _skeleton.FindBone("RightShoulder");
		_boneRightUpperArmIdx = _skeleton.FindBone("RightUpperArm");
		_boneRightLowerArmIdx = _skeleton.FindBone("RightLowerArm");
		_boneRightHandIdx = _skeleton.FindBone("RightHand");
		_boneLeftUpperLegIdx = _skeleton.FindBone("LeftUpperLeg");
		_boneLeftLowerLegIdx = _skeleton.FindBone("LeftLowerLeg");
		_boneLeftFootIdx = _skeleton.FindBone("LeftFoot");
		_boneRightUpperLegIdx = _skeleton.FindBone("RightUpperLeg");
		_boneRightLowerLegIdx = _skeleton.FindBone("RightLowerLeg");
		_boneRightFootIdx = _skeleton.FindBone("RightFoot");

		if (_boneHipsIdx >= 0)
		{
			HipsRestY = Mathf.Clamp(_skeleton.GetBoneGlobalRest(_boneHipsIdx).Origin.Y, 0.72f, 1.25f);
			// Normalizar MotionScale de Skeleton3D a la altura real de cadera de cada avatar (incluye modular_creative 0.793m):
			_skeleton.MotionScale = Mathf.Clamp(HipsRestY / 0.992f, 0.75f, 1.15f);
		}
		if (_boneLeftUpperArmIdx >= 0 && _boneRightUpperArmIdx >= 0)
		{
			float shY = 0.5f * (_skeleton.GetBoneGlobalRest(_boneLeftUpperArmIdx).Origin.Y + _skeleton.GetBoneGlobalRest(_boneRightUpperArmIdx).Origin.Y);
			_shoulderHeight = Mathf.Clamp(shY, 1.15f, 1.65f);
			_chestHeight = _shoulderHeight;
			_liveAimPivotY = _shoulderHeight;
			_liveAimPivotZ = 0.0f;
		}
		else if (_boneUpperChestIdx >= 0)
		{
			_chestHeight = Mathf.Clamp(_skeleton.GetBoneGlobalRest(_boneUpperChestIdx).Origin.Y + 0.06f, 1.15f, 1.65f);
			_shoulderHeight = _chestHeight;
			_liveAimPivotY = _shoulderHeight;
			_liveAimPivotZ = 0.0f;
		}
		if (_boneRightUpperArmIdx >= 0 && _boneRightLowerArmIdx >= 0 && _boneRightHandIdx >= 0)
		{
			Vector3 p0 = _skeleton.GetBoneGlobalRest(_boneRightUpperArmIdx).Origin;
			Vector3 p1 = _skeleton.GetBoneGlobalRest(_boneRightLowerArmIdx).Origin;
			Vector3 p2 = _skeleton.GetBoneGlobalRest(_boneRightHandIdx).Origin;
			_armReach = Mathf.Clamp(p0.DistanceTo(p1) + p1.DistanceTo(p2), 0.42f, 0.60f);
		}

		_dedosDer.Clear();
		_pulgarDer.Clear();
		_dedosIzq.Clear();
		_pulgarIzq.Clear();

		string[] sufijosDedos =
		{
			"IndexProximal", "IndexIntermediate", "IndexDistal",
			"MiddleProximal", "MiddleIntermediate", "MiddleDistal",
			"RingProximal", "RingIntermediate", "RingDistal",
			"LittleProximal", "LittleIntermediate", "LittleDistal"
		};
		string[] sufijosPulgar = { "ThumbMetacarpal", "ThumbProximal", "ThumbDistal" };

		foreach (var suf in sufijosDedos)
		{
			int br = _skeleton.FindBone("Right" + suf);
			if (br >= 0) _dedosDer.Add(br);
			int bl = _skeleton.FindBone("Left" + suf);
			if (bl >= 0) _dedosIzq.Add(bl);
		}
		foreach (var suf in sufijosPulgar)
		{
			int br = _skeleton.FindBone("Right" + suf);
			if (br >= 0) _pulgarDer.Add(br);
			int bl = _skeleton.FindBone("Left" + suf);
			if (bl >= 0) _pulgarIzq.Add(bl);
		}
	}

	private void LimpiarActual()
	{
		_mallasAvatar.Clear();
		if (_animTree != null && GodotObject.IsInstanceValid(_animTree))
		{
			_animTree.MixerApplied -= AlActualizarEsqueleto;
		}
		if (_aimPivot != null && GodotObject.IsInstanceValid(_aimPivot))
		{
			_aimPivot.QueueFree();
		}
		if (_modeloRaiz != null && GodotObject.IsInstanceValid(_modeloRaiz))
		{
			_modeloRaiz.QueueFree();
		}
		_modeloRaiz = null;
		_skeleton = null;
		_animPlayer = null;
		_animTree = null;
		_manoDerecha = null;
		_caderaSocket = null;
		_headSocket = null;
		_chestSocket = null;
		_shoulderLSocket = null;
		_shoulderRSocket = null;
		_kneeLSocket = null;
		_kneeRSocket = null;
		_gearAttachNodes.Clear();
		_zoneMaterials.Clear();
		_mallasZonaBindings.Clear();
		_ultimaFirmaMorfologia = "";
		_aimPivot = null;
		_propDualDeagleIzq = null;
		_propDualSmgIzq = null;
		_muzzleDeagleIzq = null;
		_muzzleSmgIzq = null;
		_deSlideR = _deSlideL = _deHammerR = _deHammerL = _deMagR = _deMagL = _deBulletR = _deBulletL = null;
		_smgBoltR = _smgBoltL = _smgMagR = _smgMagL = _smgBulletR = _smgBulletL = null;
		_muzzleDshkIzq = null;
		_muzzleDshkDer = null;
		_minigunBarrels = null;
		_revolverChamber = null;
		_revolverHammer = null;
		_revolverTrigger = null;
		_revolverUnloader = null;
		_propC4Mano = null;
		_propM67Mano = null;
		_propRkg3Mano = null;
		_propHumoMano = null;
		_propKatanaMano = null;
		_propKatanaVaina = null;
		_propKatanaEnVaina = null;
		_katanaSlashVfx = null;
		_katanaSlashMat = null;
		_nodeKfDynA = null;
		_nodeKfDynB = null;
		_nodeKatIdleDyn = null;
		_nodeJumpDyn = null;
		_nodeDeathDyn = null;
		_nodeKatCrouchMoveDyn = null;
		_kfAccionActual = "";
		_kfEstadoTransActual = "";
		_kfColaAnim = "";
		_estadoAnimActual = "";
		_efectosArmas.Limpiar();
		Array.Clear(_propsArma, 0, _propsArma.Length);
		Array.Clear(_muzzles, 0, _muzzles.Length);
	}

	private void ConfigurarAnimaciones()
	{
		if (_skeleton == null) return;
		var padreSkel = _skeleton.GetParent();
		foreach (Node c in padreSkel.GetChildren())
		{
			if (c is AnimationPlayer oldAp) oldAp.QueueFree();
		}

		_animPlayer = new AnimationPlayer
		{
			Name = "AnimPlayerAvatar",
			RootNode = new NodePath("..")
		};
		padreSkel.AddChild(_animPlayer);

		var lib = AvatarCatalog.ObtenerAnimLibraryCompartida();
		if (lib != null)
		{
			_animPlayer.AddAnimationLibrary("", lib);
		}

		var rootTree = new AnimationNodeBlendTree();

		string ClipLoc(string nombre, string fallback) => (lib != null && lib.HasAnimation(nombre)) ? nombre : fallback;

		// 1. BlendSpace2D SOLO para movimiento (aceleración progresiva real: Walking -> Running -> Medium Run -> Fast Run)
		var bsMove = new AnimationNodeBlendSpace2D
		{
			BlendMode = AnimationNodeBlendSpace2D.BlendModeEnum.Interpolated,
			SyncMode = AnimationNodeBlendSpace2D.SyncModeEnum.Independent,
			MinSpace = new Vector2(-1.1f, -1.1f),
			MaxSpace = new Vector2(1.1f, 1.1f)
		};
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_walk", "walk") }, new Vector2(0.0f, 0.36f), -1, "walk");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_jog", "walk") }, new Vector2(0.0f, 0.62f), -1, "jog");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_run_med", "rifle_run") }, new Vector2(0.0f, 0.82f), -1, "run_med");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_run_fast", "rifle_run") }, new Vector2(0.0f, 1.0f), -1, "run_fast");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_walk_back" }, new Vector2(0.0f, -0.48f), -1, "walk_b");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_run_back" }, new Vector2(0.0f, -1.0f), -1, "run_b");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_strafe_left" }, new Vector2(-0.85f, 0.0f), -1, "strafe_l");
		bsMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_strafe_right" }, new Vector2(0.85f, 0.0f), -1, "strafe_r");

		// 1B. BlendSpace2D completo para movimiento empuñando la Katana (walk/run/strafe 8 direcciones reales)
		var bsKatanaMove = new AnimationNodeBlendSpace2D
		{
			BlendMode = AnimationNodeBlendSpace2D.BlendModeEnum.Interpolated,
			SyncMode = AnimationNodeBlendSpace2D.SyncModeEnum.Independent,
			MinSpace = new Vector2(-1.1f, -1.1f),
			MaxSpace = new Vector2(1.1f, 1.1f)
		};
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_walk_fwd", ClipLoc("loco_walk", "walk")) }, new Vector2(0.0f, 0.42f), -1, "kw_fwd");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_run_fwd", ClipLoc("loco_run_fast", "rifle_run")) }, new Vector2(0.0f, 1.0f), -1, "kr_fwd");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_walk_back", "rifle_walk_back") }, new Vector2(0.0f, -0.45f), -1, "kw_back");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_run_back", "rifle_run_back") }, new Vector2(0.0f, -1.0f), -1, "kr_back");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_strafe_l", "rifle_strafe_left") }, new Vector2(-0.45f, 0.0f), -1, "ks_l");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_strafe_run_l", "rifle_strafe_left") }, new Vector2(-1.0f, 0.0f), -1, "ksr_l");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_strafe_r", "rifle_strafe_right") }, new Vector2(0.45f, 0.0f), -1, "ks_r");
		bsKatanaMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("kat_strafe_run_r", "rifle_strafe_right") }, new Vector2(1.0f, 0.0f), -1, "ksr_r");

		// 1C. BlendSpace2D direccional 4 vías para Prone/Crawl (Fwd / Bwd / Left / Right sin rifle invisible)
		var bsProneCrawl = new AnimationNodeBlendSpace2D
		{
			BlendMode = AnimationNodeBlendSpace2D.BlendModeEnum.Interpolated,
			SyncMode = AnimationNodeBlendSpace2D.SyncModeEnum.Independent,
			MinSpace = new Vector2(-1.1f, -1.1f),
			MaxSpace = new Vector2(1.1f, 1.1f)
		};
		string clipProneFwd = ClipLoc("prone_crawl", "crouch_walk");
		bsProneCrawl.AddBlendPoint(new AnimationNodeAnimation { Animation = clipProneFwd }, new Vector2(0.0f, 1.0f), -1, "crawl_fwd");
		bsProneCrawl.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("prone_crawl_bwd", clipProneFwd) }, new Vector2(0.0f, -1.0f), -1, "crawl_bwd");
		bsProneCrawl.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("prone_crawl_left", clipProneFwd) }, new Vector2(-1.0f, 0.0f), -1, "crawl_l");
		bsProneCrawl.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("prone_crawl_right", clipProneFwd) }, new Vector2(1.0f, 0.0f), -1, "crawl_r");

		// 1D. BlendSpace2D de Artes Marciales sin armas (caminar en guardia ma_walk_f / ma_walk_b + trote/carrera)
		var bsFightMove = new AnimationNodeBlendSpace2D
		{
			BlendMode = AnimationNodeBlendSpace2D.BlendModeEnum.Interpolated,
			SyncMode = AnimationNodeBlendSpace2D.SyncModeEnum.Independent,
			MinSpace = new Vector2(-1.1f, -1.1f),
			MaxSpace = new Vector2(1.1f, 1.1f)
		};
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("ma_walk_f", ClipLoc("loco_walk", "walk")) }, new Vector2(0.0f, 0.42f), -1, "fw_fwd");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_jog", "walk") }, new Vector2(0.0f, 0.72f), -1, "fw_jog");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("loco_run_fast", "rifle_run") }, new Vector2(0.0f, 1.0f), -1, "fw_run");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = ClipLoc("ma_walk_b", "rifle_walk_back") }, new Vector2(0.0f, -0.45f), -1, "fw_back");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_run_back" }, new Vector2(0.0f, -1.0f), -1, "fw_run_b");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_strafe_left" }, new Vector2(-0.85f, 0.0f), -1, "fw_sl");
		bsFightMove.AddBlendPoint(new AnimationNodeAnimation { Animation = "rifle_strafe_right" }, new Vector2(0.85f, 0.0f), -1, "fw_sr");

		var stateTrans = new AnimationNodeTransition { XfadeTime = 0.06 };
		stateTrans.AddInput("idle_stand");
		stateTrans.AddInput("move");
		stateTrans.AddInput("jump");
		stateTrans.AddInput("driving");
		stateTrans.AddInput("plant_ground");
		stateTrans.AddInput("death");
		stateTrans.AddInput("sit_enter");
		stateTrans.AddInput("sit_idle");
		stateTrans.AddInput("sit_talking");
		stateTrans.AddInput("sit_exit");
		stateTrans.AddInput("kf_idle");
		stateTrans.AddInput("kf_jab");
		stateTrans.AddInput("kf_cross");
		stateTrans.AddInput("kf_hook");
		stateTrans.AddInput("kf_boxing");
		stateTrans.AddInput("kf_kick");
		stateTrans.AddInput("kf_block");
		stateTrans.AddInput("kf_roll");
		stateTrans.AddInput("kf_slide");
		stateTrans.AddInput("kf_taunt");
		stateTrans.AddInput("kf_hit_chest");
		stateTrans.AddInput("kf_hit_head");
		stateTrans.AddInput("kf_knockback");
		stateTrans.AddInput("prone_idle");
		stateTrans.AddInput("prone_crawl");
		stateTrans.AddInput("idle_armed");
		stateTrans.AddInput("kf_katana_idle");   // 26
		stateTrans.AddInput("kf_katana_a");      // 27
		stateTrans.AddInput("kf_katana_b");      // 28
		stateTrans.AddInput("kf_katana_c");      // 29
		stateTrans.AddInput("kf_katana_heavy");  // 30
		stateTrans.AddInput("kf_katana_dash");   // 31
		stateTrans.AddInput("kf_katana_block");  // 32
		stateTrans.AddInput("kf_katana_draw");   // 33
		stateTrans.AddInput("kf_katana_sheath"); // 34
		stateTrans.AddInput("climb_1m");         // 35
		stateTrans.AddInput("fall_loop");        // 36
		stateTrans.AddInput("land_soft");        // 37
		stateTrans.AddInput("land_heavy");       // 38
		stateTrans.AddInput("katana_move");      // 39
		stateTrans.AddInput("kf_dyn_a");         // 40
		stateTrans.AddInput("kf_dyn_b");         // 41
		stateTrans.AddInput("kat_crouch_idle");  // 42
		stateTrans.AddInput("kat_crouch_move");  // 43
		stateTrans.AddInput("kat_crouch_block"); // 44
		stateTrans.AddInput("kat_block_idle_l"); // 45
		stateTrans.AddInput("ninja_fall_loop");  // 46
		stateTrans.AddInput("prone_enter");      // 47
		stateTrans.AddInput("prone_exit");       // 48
		stateTrans.AddInput("fight_move");       // 49
		stateTrans.SetInputReset(2, true); // Reiniciar siempre el salto desde el despegue
		stateTrans.SetInputReset(5, true); // Reiniciar muerte desde el inicio
		stateTrans.SetInputReset(6, true);
		stateTrans.SetInputReset(9, true);
		for (int kfReset = 11; kfReset <= 22; kfReset++)
		{
			if (kfReset != 16 && kfReset != 18) stateTrans.SetInputReset(kfReset, true);
		}
		foreach (int rIdx in new[] { 27, 28, 29, 30, 31, 33, 34, 35, 37, 38, 40, 41, 47, 48 })
		{
			stateTrans.SetInputReset(rIdx, true);
		}

		var animIdleStand = new AnimationNodeAnimation { Animation = ClipLoc("loco_idle", "idle") };
		var moveScale = new AnimationNodeTimeScale();
		string clipJump = lib != null && lib.HasAnimation("loco_jump")
			? "loco_jump"
			: (lib != null && lib.HasAnimation("jump_oss")
				? "jump_oss"
				: (lib != null && lib.HasAnimation("rifle_jump_clean") ? "rifle_jump_clean" : "rifle_jump"));
		_clipJumpNormal = clipJump;
		_nodeJumpDyn = new AnimationNodeAnimation { Animation = clipJump };
		var animDriving = new AnimationNodeAnimation { Animation = "driving" };
		var animPlantGround = new AnimationNodeAnimation { Animation = "plant_c4_ground" };
		var animPlantGroundScale = new AnimationNodeTimeScale();
		_nodeDeathDyn = new AnimationNodeAnimation { Animation = "death" };
		string clipSitEnter = lib != null && lib.HasAnimation("sit_enter") ? "sit_enter" : "driving";
		string clipSitIdle = lib != null && lib.HasAnimation("sit_idle") ? "sit_idle" : "driving";
		string clipSitTalking = lib != null && lib.HasAnimation("sit_talking") ? "sit_talking" : clipSitIdle;
		string clipSitExit = lib != null && lib.HasAnimation("sit_exit") ? "sit_exit" : "idle";
		var animSitEnter = new AnimationNodeAnimation { Animation = clipSitEnter };
		var animSitIdle = new AnimationNodeAnimation { Animation = clipSitIdle };
		var animSitTalking = new AnimationNodeAnimation { Animation = clipSitTalking };
		var animSitExit = new AnimationNodeAnimation { Animation = clipSitExit };

		var upperPoseTrans = new AnimationNodeTransition { XfadeTime = 0.10 };
		upperPoseTrans.AddInput("idle");
		upperPoseTrans.AddInput("tablet");
		upperPoseTrans.AddInput("armed");
		upperPoseTrans.AddInput("armed_1h");

		var actionSel = new AnimationNodeTransition { XfadeTime = 0.05 };
		actionSel.AddInput("melee_hit");
		actionSel.AddInput("reload");
		actionSel.AddInput("throw");
		actionSel.AddInput("plant_wall");
		actionSel.AddInput("hit");

		var actionScale = new AnimationNodeTimeScale();
		var oneShot = new AnimationNodeOneShot
		{
			FadeInTime = 0.05,
			FadeOutTime = 0.12,
			MixMode = AnimationNodeOneShot.MixModeEnum.Blend
		};

		var upperBlend = new AnimationNodeBlend2 { FilterEnabled = true };
		string skelRel = _animPlayer.GetParent().GetPathTo(_skeleton);
		foreach (string bone in HuesosTrenSuperior)
		{
			if (_skeleton.FindBone(bone) >= 0)
			{
				upperBlend.SetFilterPath(new NodePath($"{skelRel}:{bone}"), true);
			}
		}

		rootTree.AddNode("idle_stand", animIdleStand);
		rootTree.AddNode("move", bsMove);
		rootTree.AddNode("move_scale", moveScale);
		rootTree.AddNode("jump", _nodeJumpDyn);
		rootTree.AddNode("driving", animDriving);
		rootTree.AddNode("plant_ground_anim", animPlantGround);
		rootTree.AddNode("plant_ground", animPlantGroundScale);
		rootTree.AddNode("death", _nodeDeathDyn);
		rootTree.AddNode("sit_enter", animSitEnter);
		rootTree.AddNode("sit_idle", animSitIdle);
		rootTree.AddNode("sit_talking", animSitTalking);
		rootTree.AddNode("sit_exit", animSitExit);
		string ClipKf(string nombre, string fallback) => (lib != null && lib.HasAnimation(nombre)) ? nombre : fallback;
		rootTree.AddNode("kf_idle", new AnimationNodeAnimation { Animation = ClipKf("ma_fight_idle", ClipKf("kf_idle", "idle")) });
		rootTree.AddNode("kf_jab", new AnimationNodeAnimation { Animation = ClipKf("kf_jab", "melee_attack") });
		rootTree.AddNode("kf_cross", new AnimationNodeAnimation { Animation = ClipKf("kf_cross", "melee_attack") });
		rootTree.AddNode("kf_hook", new AnimationNodeAnimation { Animation = ClipKf("kf_hook", "melee_attack") });
		rootTree.AddNode("kf_boxing", new AnimationNodeAnimation { Animation = ClipKf("kf_boxing", "melee_attack") });
		rootTree.AddNode("kf_kick", new AnimationNodeAnimation { Animation = ClipKf("kf_kick", "melee_attack") });
		rootTree.AddNode("kf_block", new AnimationNodeAnimation { Animation = ClipKf("ma_guard_idle", ClipKf("kf_block", "idle")) });
		rootTree.AddNode("kf_roll", new AnimationNodeAnimation { Animation = ClipKf("kf_roll", "idle") });
		rootTree.AddNode("kf_slide", new AnimationNodeAnimation { Animation = ClipKf("kf_slide", "idle") });
		rootTree.AddNode("kf_taunt", new AnimationNodeAnimation { Animation = ClipKf("kf_taunt", "idle") });
		rootTree.AddNode("kf_hit_chest", new AnimationNodeAnimation { Animation = ClipKf("kf_hit_chest", "hit_reaction") });
		rootTree.AddNode("kf_hit_head", new AnimationNodeAnimation { Animation = ClipKf("kf_hit_head", "hit_reaction") });
		rootTree.AddNode("kf_knockback", new AnimationNodeAnimation { Animation = ClipKf("kf_knockback", "hit_reaction") });
		rootTree.AddNode("prone_idle", new AnimationNodeAnimation { Animation = ClipLoc("prone_idle", "crouch_idle") });
		rootTree.AddNode("prone_crawl_bs", bsProneCrawl);
		rootTree.AddNode("prone_crawl", new AnimationNodeTimeScale());
		rootTree.AddNode("prone_enter", new AnimationNodeAnimation { Animation = ClipLoc("prone_enter", ClipLoc("prone_idle", "crouch_idle")) });
		rootTree.AddNode("prone_exit", new AnimationNodeAnimation { Animation = ClipLoc("prone_exit", ClipLoc("loco_idle", "idle")) });
		rootTree.AddNode("idle_armed", new AnimationNodeAnimation { Animation = "idle" });
		_nodeKatIdleDyn = new AnimationNodeAnimation { Animation = ClipKf("kf_katana_idle", ClipKf("kf_idle", "idle")) };
		rootTree.AddNode("kf_katana_idle", _nodeKatIdleDyn);
		rootTree.AddNode("kf_katana_a", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_a", "melee_attack") });
		rootTree.AddNode("kf_katana_b", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_b", "melee_attack") });
		rootTree.AddNode("kf_katana_c_anim", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_c", "melee_attack") });
		rootTree.AddNode("kf_katana_c", new AnimationNodeTimeScale());
		rootTree.AddNode("kf_katana_heavy_anim", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_heavy", "melee_attack") });
		rootTree.AddNode("kf_katana_heavy", new AnimationNodeTimeScale());
		rootTree.AddNode("kf_katana_dash_anim", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_dash", "melee_attack") });
		rootTree.AddNode("kf_katana_dash", new AnimationNodeTimeScale());
		rootTree.AddNode("kf_katana_block", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_block", ClipKf("kf_block", "idle")) });
		rootTree.AddNode("kf_katana_draw", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_draw", "idle") });
		rootTree.AddNode("kf_katana_sheath_anim", new AnimationNodeAnimation { Animation = ClipKf("kf_katana_sheath", "idle") });
		rootTree.AddNode("kf_katana_sheath", new AnimationNodeTimeScale());
		rootTree.AddNode("climb_1m", new AnimationNodeAnimation { Animation = ClipLoc("loco_climb_1m", clipJump) });
		rootTree.AddNode("fall_loop", new AnimationNodeAnimation { Animation = ClipLoc("loco_fall_loop", clipJump) });
		rootTree.AddNode("land_soft_anim", new AnimationNodeAnimation { Animation = ClipLoc("loco_land_soft", "idle") });
		rootTree.AddNode("land_soft", new AnimationNodeTimeScale());
		rootTree.AddNode("land_heavy_anim", new AnimationNodeAnimation { Animation = ClipLoc("loco_land_heavy", "idle") });
		rootTree.AddNode("land_heavy", new AnimationNodeTimeScale());
		rootTree.AddNode("katana_move_bs", bsKatanaMove);
		rootTree.AddNode("katana_move_scale", new AnimationNodeTimeScale());
		rootTree.AddNode("fight_move_bs", bsFightMove);
		rootTree.AddNode("fight_move_scale", new AnimationNodeTimeScale());
		_nodeKfDynA = new AnimationNodeAnimation { Animation = ClipKf("kat_slash_1", "melee_attack") };
		_nodeKfDynB = new AnimationNodeAnimation { Animation = ClipKf("kat_slash_2", "melee_attack") };
		rootTree.AddNode("kf_dyn_a_anim", _nodeKfDynA);
		rootTree.AddNode("kf_dyn_a_scale", new AnimationNodeTimeScale());
		rootTree.AddNode("kf_dyn_b_anim", _nodeKfDynB);
		rootTree.AddNode("kf_dyn_b_scale", new AnimationNodeTimeScale());
		rootTree.AddNode("kat_crouch_idle", new AnimationNodeAnimation { Animation = ClipKf("kat_crouch_idle", "crouch_idle") });
		_nodeKatCrouchMoveDyn = new AnimationNodeAnimation { Animation = ClipKf("kat_crouch_move_1", "crouch_walk") };
		rootTree.AddNode("kat_crouch_move_anim", _nodeKatCrouchMoveDyn);
		rootTree.AddNode("kat_crouch_move_scale", new AnimationNodeTimeScale());
		rootTree.AddNode("kat_crouch_block", new AnimationNodeAnimation { Animation = ClipKf("kat_crouch_block_idle", ClipKf("kf_katana_block", "idle")) });
		rootTree.AddNode("kat_block_idle_l", new AnimationNodeAnimation { Animation = ClipKf("kat_block_idle", ClipKf("kf_katana_block", "idle")) });
		rootTree.AddNode("ninja_fall_loop", new AnimationNodeAnimation { Animation = ClipKf("kf_ninja_jump_loop", ClipLoc("loco_fall_loop", clipJump)) });
		rootTree.AddNode("state", stateTrans);

		rootTree.AddNode("pose_idle", new AnimationNodeAnimation { Animation = ClipLoc("loco_idle", "idle") });
		rootTree.AddNode("pose_tablet", new AnimationNodeAnimation { Animation = "satellite_tablet" });
		rootTree.AddNode("pose_armed", new AnimationNodeAnimation { Animation = "rifle_idle" });
		rootTree.AddNode("pose_armed_1h", new AnimationNodeAnimation { Animation = "idle" });
		rootTree.AddNode("upper_pose", upperPoseTrans);

		rootTree.AddNode("act_melee", new AnimationNodeAnimation { Animation = "melee_attack" });
		rootTree.AddNode("act_reload", new AnimationNodeAnimation { Animation = "rifle_reload" });
		string clipThrow = lib != null && lib.HasAnimation("grenade_throw_clean") ? "grenade_throw_clean" : "throw_overhand";
		rootTree.AddNode("act_throw", new AnimationNodeAnimation { Animation = clipThrow });
		rootTree.AddNode("act_plant_wall", new AnimationNodeAnimation { Animation = "plant_c4_wall" });
		rootTree.AddNode("act_hit", new AnimationNodeAnimation { Animation = "hit_reaction" });
		rootTree.AddNode("action_sel", actionSel);
		rootTree.AddNode("action_scale", actionScale);
		rootTree.AddNode("upper_oneshot", oneShot);
		rootTree.AddNode("upper_blend", upperBlend);

		rootTree.ConnectNode("plant_ground", 0, "plant_ground_anim");
		rootTree.ConnectNode("move_scale", 0, "move");
		rootTree.ConnectNode("state", 0, "idle_stand");
		rootTree.ConnectNode("state", 1, "move_scale");
		rootTree.ConnectNode("state", 2, "jump");
		rootTree.ConnectNode("state", 3, "driving");
		rootTree.ConnectNode("state", 4, "plant_ground");
		rootTree.ConnectNode("state", 5, "death");
		rootTree.ConnectNode("state", 6, "sit_enter");
		rootTree.ConnectNode("state", 7, "sit_idle");
		rootTree.ConnectNode("state", 8, "sit_talking");
		rootTree.ConnectNode("state", 9, "sit_exit");
		rootTree.ConnectNode("state", 10, "kf_idle");
		rootTree.ConnectNode("state", 11, "kf_jab");
		rootTree.ConnectNode("state", 12, "kf_cross");
		rootTree.ConnectNode("state", 13, "kf_hook");
		rootTree.ConnectNode("state", 14, "kf_boxing");
		rootTree.ConnectNode("state", 15, "kf_kick");
		rootTree.ConnectNode("state", 16, "kf_block");
		rootTree.ConnectNode("state", 17, "kf_roll");
		rootTree.ConnectNode("state", 18, "kf_slide");
		rootTree.ConnectNode("state", 19, "kf_taunt");
		rootTree.ConnectNode("state", 20, "kf_hit_chest");
		rootTree.ConnectNode("state", 21, "kf_hit_head");
		rootTree.ConnectNode("state", 22, "kf_knockback");
		rootTree.ConnectNode("prone_crawl", 0, "prone_crawl_bs");
		rootTree.ConnectNode("state", 23, "prone_idle");
		rootTree.ConnectNode("state", 24, "prone_crawl");
		rootTree.ConnectNode("state", 25, "idle_armed");
		rootTree.ConnectNode("kf_katana_c", 0, "kf_katana_c_anim");
		rootTree.ConnectNode("kf_katana_heavy", 0, "kf_katana_heavy_anim");
		rootTree.ConnectNode("kf_katana_dash", 0, "kf_katana_dash_anim");
		rootTree.ConnectNode("kf_katana_sheath", 0, "kf_katana_sheath_anim");
		rootTree.ConnectNode("land_soft", 0, "land_soft_anim");
		rootTree.ConnectNode("land_heavy", 0, "land_heavy_anim");
		rootTree.ConnectNode("state", 26, "kf_katana_idle");
		rootTree.ConnectNode("state", 27, "kf_katana_a");
		rootTree.ConnectNode("state", 28, "kf_katana_b");
		rootTree.ConnectNode("state", 29, "kf_katana_c");
		rootTree.ConnectNode("state", 30, "kf_katana_heavy");
		rootTree.ConnectNode("state", 31, "kf_katana_dash");
		rootTree.ConnectNode("state", 32, "kf_katana_block");
		rootTree.ConnectNode("state", 33, "kf_katana_draw");
		rootTree.ConnectNode("state", 34, "kf_katana_sheath");
		rootTree.ConnectNode("state", 35, "climb_1m");
		rootTree.ConnectNode("state", 36, "fall_loop");
		rootTree.ConnectNode("state", 37, "land_soft");
		rootTree.ConnectNode("state", 38, "land_heavy");
		rootTree.ConnectNode("katana_move_scale", 0, "katana_move_bs");
		rootTree.ConnectNode("kf_dyn_a_scale", 0, "kf_dyn_a_anim");
		rootTree.ConnectNode("kf_dyn_b_scale", 0, "kf_dyn_b_anim");
		rootTree.ConnectNode("kat_crouch_move_scale", 0, "kat_crouch_move_anim");
		rootTree.ConnectNode("state", 39, "katana_move_scale");
		rootTree.ConnectNode("state", 40, "kf_dyn_a_scale");
		rootTree.ConnectNode("state", 41, "kf_dyn_b_scale");
		rootTree.ConnectNode("state", 42, "kat_crouch_idle");
		rootTree.ConnectNode("state", 43, "kat_crouch_move_scale");
		rootTree.ConnectNode("state", 44, "kat_crouch_block");
		rootTree.ConnectNode("state", 45, "kat_block_idle_l");
		rootTree.ConnectNode("state", 46, "ninja_fall_loop");
		rootTree.ConnectNode("state", 47, "prone_enter");
		rootTree.ConnectNode("state", 48, "prone_exit");
		rootTree.ConnectNode("fight_move_scale", 0, "fight_move_bs");
		rootTree.ConnectNode("state", 49, "fight_move_scale");

		rootTree.ConnectNode("upper_pose", 0, "pose_idle");
		rootTree.ConnectNode("upper_pose", 1, "pose_tablet");
		rootTree.ConnectNode("upper_pose", 2, "pose_armed");
		rootTree.ConnectNode("upper_pose", 3, "pose_armed_1h");

		rootTree.ConnectNode("action_sel", 0, "act_melee");
		rootTree.ConnectNode("action_sel", 1, "act_reload");
		rootTree.ConnectNode("action_sel", 2, "act_throw");
		rootTree.ConnectNode("action_sel", 3, "act_plant_wall");
		rootTree.ConnectNode("action_sel", 4, "act_hit");
		rootTree.ConnectNode("action_scale", 0, "action_sel");

		rootTree.ConnectNode("upper_oneshot", 0, "upper_pose");
		rootTree.ConnectNode("upper_oneshot", 1, "action_scale");

		rootTree.ConnectNode("upper_blend", 0, "state");
		rootTree.ConnectNode("upper_blend", 1, "upper_oneshot");
		rootTree.ConnectNode("output", 0, "upper_blend");

		_animTree = new AnimationTree
		{
			Name = "AnimTreeAvatar",
			TreeRoot = rootTree,
			RootNode = new NodePath(".."),
			AnimPlayer = new NodePath("../" + _animPlayer.Name)
		};
		padreSkel.AddChild(_animTree);
		_animTree.Active = true;

		CambiarEstadoAnim(ModoCasual ? "idle_stand" : "idle_armed");
		_animTree.Set("parameters/move_scale/scale", 1.0f);
		_animTree.Set("parameters/prone_crawl/scale", 1.0f);
		_animTree.Set("parameters/kf_katana_c/scale", 1.45f);
		_animTree.Set("parameters/kf_katana_heavy/scale", 1.55f);
		_animTree.Set("parameters/kf_katana_dash/scale", 1.38f);
		_animTree.Set("parameters/kf_katana_sheath/scale", 1.48f);
		_animTree.Set("parameters/land_soft/scale", 1.35f);
		_animTree.Set("parameters/land_heavy/scale", 1.25f);
		_animTree.Set("parameters/katana_move_scale/scale", 1.0f);
		_animTree.Set("parameters/fight_move_scale/scale", 1.0f);
		_animTree.Set("parameters/kf_dyn_a_scale/scale", 1.0f);
		_animTree.Set("parameters/kf_dyn_b_scale/scale", 1.0f);
		_animTree.Set("parameters/kat_crouch_move_scale/scale", 1.0f);
		ActualizarUpperPose();
		_animTree.Set("parameters/plant_ground/scale", 2.1f);
		_animTree.Set("parameters/action_scale/scale", 1.0f);
		_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
	}

	private void ConstruirArmasYManos()
	{
		if (_skeleton == null) return;

		// BoneAttachment únicamente para animaciones donde la mano anima el prop (plantar C-4, lanzar granada y Katana FIGHT)
		_manoDerecha = new BoneAttachment3D { Name = "SocketManoDerecha", BoneName = "RightHand" };
		_skeleton.AddChild(_manoDerecha);
		_caderaSocket = new BoneAttachment3D { Name = "SocketCaderaVaina", BoneName = "Hips" };
		_skeleton.AddChild(_caderaSocket);

		// Pivote ergonómico de armas anclado a la altura de hombros y rotado según aim pitch (Weapon-First como o_s_s_vr)
		_aimPivot = new Node3D
		{
			Name = "AimPivot",
			Position = new Vector3(0.0f, _chestHeight, 0.0f)
		};
		AddChild(_aimPivot);

		// Armas limpias de o_s_s_vr (slots 0..8)
		MontarGlbEnAimPivot(0, AvatarCatalog.RutaRifleM16, "WeaponSlot_0_M16");
		CrearMuzzleReal(0, new Vector3(-0.0044f, 0.0729f, -0.5984f));
		MontarGlbEnAimPivot(1, AvatarCatalog.RutaDesertEagle, "WeaponSlot_1_DeagleDer");
		CrearMuzzleReal(1, new Vector3(0.0052f, 0.0874f, -0.201f));
		MontarGlbEnAimPivot(2, AvatarCatalog.RutaSmg, "WeaponSlot_2_SmgDer");
		CrearMuzzleReal(2, new Vector3(0.0006f, 0.1538f, -0.260f));
		MontarGlbEnAimPivot(3, AvatarCatalog.RutaSniper50Cal, "WeaponSlot_3_Sniper");
		if (_propsArma[3] != null)
		{
			AlargarCanonSniper50(_propsArma[3]);
			// sniper_50cal_clean.glb original tenía la boca en Z=+0.268; tras alargar el cañón (+34 u. locales = +0.360m) queda en Z=+0.628
			var mSnip = new Marker3D { Name = "MuzzlePointReal", Position = new Vector3(0.0f, 0.045f, 0.628f) };
			_propsArma[3].AddChild(mSnip);
			_muzzles[3] = mSnip;
		}
		MontarGlbEnAimPivot(4, AvatarCatalog.RutaMinigun, "WeaponSlot_4_Minigun");
		CrearMuzzleReal(4, new Vector3(0.001f, -0.0935f, -0.684f));
		if (_propsArma[4] != null)
		{
			_minigunBarrels = _propsArma[4].FindChild("barrels_minigun_0", true, false) as Node3D;
		}
		MontarGlbEnAimPivot(5, AvatarCatalog.RutaFlamethrower, "WeaponSlot_5_Flamer");
		CrearMuzzleReal(5, new Vector3(0.0368f, 0.0564f, -0.6912f));
		MontarGlbEnAimPivot(6, AvatarCatalog.RutaChainsaw, "WeaponSlot_6_Chainsaw");
		MontarGlbEnAimPivot(7, AvatarCatalog.RutaTwinDshk, "WeaponSlot_7_TwinDshk");
		if (_propsArma[7] != null)
		{
			// Igual que twin_dshk_bazooka_weapon.gd: mostrar solo cañones, montura y cadenas de alimentación
			var permitidasDshk = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
			{
				"Object_28", "Object_26", "Object_24", "Object_4", "Object_10"
			};
			FiltrarMallasRecursivo(_propsArma[7], permitidasDshk);
			_muzzleDshkIzq = new Marker3D { Name = "MuzzlePointDshkIzq", Position = new Vector3(-0.0634f, 0.0848f, -0.8274f) };
			_muzzleDshkDer = new Marker3D { Name = "MuzzlePointDshkDer", Position = new Vector3(0.0467f, 0.0846f, -0.8274f) };
			_propsArma[7].AddChild(_muzzleDshkIzq);
			_propsArma[7].AddChild(_muzzleDshkDer);
			_muzzles[7] = _muzzleDshkDer;
		}
		MontarGlbEnAimPivot(8, AvatarCatalog.RutaGrappleGun, "WeaponSlot_8_Grapple");

		// Armas izquierdas dedicadas Akimbo (1 = Deagle Izq, 2 = SMG Izq) mirando al frente (-Z)
		var psDe = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaDesertEagle);
		if (psDe != null)
		{
			_propDualDeagleIzq = psDe.Instantiate<Node3D>();
			_propDualDeagleIzq.Name = "WeaponSlot_1_DeagleIzq";
			var d1 = ArmaRigs[1];
			_propDualDeagleIzq.Position = new Vector3(-d1.Pos.X, d1.Pos.Y, d1.Pos.Z);
			_propDualDeagleIzq.RotationDegrees = new Vector3(d1.RotDeg.X, -d1.RotDeg.Y, -d1.RotDeg.Z);
			_propDualDeagleIzq.Scale = Vector3.One * d1.Escala;
			_aimPivot.AddChild(_propDualDeagleIzq);
			var mDeIzq = new Marker3D { Name = "MuzzlePointRealIzq", Position = new Vector3(0.0052f, 0.0874f, -0.201f) };
			_propDualDeagleIzq.AddChild(mDeIzq);
			_muzzleDeagleIzq = mDeIzq;
			ConfigurarSombrasRecursivo(_propDualDeagleIzq, GeometryInstance3D.ShadowCastingSetting.Off);
		}
		var psSmg = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaSmg);
		if (psSmg != null)
		{
			_propDualSmgIzq = psSmg.Instantiate<Node3D>();
			_propDualSmgIzq.Name = "WeaponSlot_2_SmgIzq";
			var d2 = ArmaRigs[2];
			_propDualSmgIzq.Position = new Vector3(-d2.Pos.X, d2.Pos.Y, d2.Pos.Z);
			_propDualSmgIzq.RotationDegrees = new Vector3(d2.RotDeg.X, -d2.RotDeg.Y, -d2.RotDeg.Z);
			_propDualSmgIzq.Scale = Vector3.One * d2.Escala;
			_aimPivot.AddChild(_propDualSmgIzq);
			var mSmgIzq = new Marker3D { Name = "MuzzlePointRealIzq", Position = new Vector3(0.0006f, 0.1538f, -0.260f) };
			_propDualSmgIzq.AddChild(mSmgIzq);
			_muzzleSmgIzq = mSmgIzq;
			ConfigurarSombrasRecursivo(_propDualSmgIzq, GeometryInstance3D.ShadowCastingSetting.Off);
		}
		CachearPiezasMecanicasAkimbo();

		// Props tácticos locales de Sector-5 (9=RPG, 10=ATGM, 11=C4, 12=M67, 13=RKG3, 14=Satélite)
		var box = new BoxMesh { Size = Vector3.One };
		var matMetal = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.21f), Roughness = 0.45f, Metallic = 0.55f };
		var matMadera = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.27f, 0.14f), Roughness = 0.78f };
		var matRpgTubo = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.30f, 0.20f), Roughness = 0.65f };
		var matC4 = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.23f), Roughness = 0.72f };
		var matLed = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.15f, 0.10f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

		// [9] RPG-7
		var rpg = new Node3D { Name = "WeaponSlot_9_RPG7" };
		rpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.095f, 0.095f, 0.92f), Position = new Vector3(0.0f, 0.04f, -0.05f), MaterialOverride = matRpgTubo });
		rpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.145f, 0.145f, 0.24f), Position = new Vector3(0.0f, 0.04f, -0.58f), MaterialOverride = matMetal });
		rpg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.055f, 0.13f, 0.06f), Position = new Vector3(0.0f, -0.06f, -0.15f), MaterialOverride = matMadera });
		var mRpg = new Marker3D { Name = "MuzzlePoint", Position = new Vector3(0.0f, 0.04f, -0.72f) };
		rpg.AddChild(mRpg);
		RegistrarEnAimPivot(9, rpg, mRpg);

		// [10] ATGM Javelin
		var atgm = new Node3D { Name = "WeaponSlot_10_ATGM" };
		atgm.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.13f, 0.13f, 0.92f), Position = new Vector3(0.0f, 0.03f, -0.06f), MaterialOverride = matRpgTubo });
		atgm.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.17f, 0.17f, 0.21f), Position = new Vector3(0.0f, 0.03f, -0.55f), MaterialOverride = matMetal });
		var mAtgm = new Marker3D { Name = "MuzzlePoint", Position = new Vector3(0.0f, 0.03f, -0.68f) };
		atgm.AddChild(mAtgm);
		RegistrarEnAimPivot(10, atgm, mAtgm);

		// [11] Mina C-4 (en mano relajada) + copia en RightHand para animación de plantar
		var c4 = CrearModeloC4(box, matC4, matLed);
		c4.Name = "WeaponSlot_11_C4";
		RegistrarEnAimPivot(11, c4, null);

		_propC4Mano = CrearModeloC4(box, matC4, matLed);
		_propC4Mano.Name = "ManoProp_C4";
		_propC4Mano.Position = new Vector3(0.0f, 0.05f, 0.04f);
		_propC4Mano.Visible = false;
		_manoDerecha.AddChild(_propC4Mano);
		ConfigurarSombrasRecursivo(_propC4Mano, GeometryInstance3D.ShadowCastingSetting.Off);

		// [12] Granada M67 + copia en RightHand para lanzamiento
		var frag = CrearModeloM67(box, matRpgTubo, matMetal, matLed);
		frag.Name = "WeaponSlot_12_M67";
		RegistrarEnAimPivot(12, frag, null);

		_propM67Mano = CrearModeloM67(box, matRpgTubo, matMetal, matLed);
		_propM67Mano.Name = "ManoProp_M67";
		_propM67Mano.Position = new Vector3(0.0f, 0.05f, 0.03f);
		_propM67Mano.Visible = false;
		_manoDerecha.AddChild(_propM67Mano);
		ConfigurarSombrasRecursivo(_propM67Mano, GeometryInstance3D.ShadowCastingSetting.Off);

		// [13] Granada RKG-3 AT + copia en RightHand para lanzamiento
		var rkg = CrearModeloRkg3(box);
		rkg.Name = "WeaponSlot_13_RKG3";
		RegistrarEnAimPivot(13, rkg, null);

		_propRkg3Mano = CrearModeloRkg3(box);
		_propRkg3Mano.Name = "ManoProp_RKG3";
		_propRkg3Mano.Position = new Vector3(0.0f, 0.05f, 0.03f);
		_propRkg3Mano.Visible = false;
		_manoDerecha.AddChild(_propRkg3Mano);
		ConfigurarSombrasRecursivo(_propRkg3Mano, GeometryInstance3D.ShadowCastingSetting.Off);

		// [14] Designador Satélite
		var sat = new Node3D { Name = "WeaponSlot_14_Satelite" };
		var matPant = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.85f, 1.0f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		sat.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.22f, 0.14f, 0.028f), MaterialOverride = matMetal });
		sat.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.18f, 0.10f, 0.01f), Position = new Vector3(0.0f, 0.0f, 0.016f), MaterialOverride = matPant });
		RegistrarEnAimPivot(14, sat, null);

		// [15] Granada de Humo Táctico M18 + copia en RightHand para lanzamiento
		var humo = CrearModeloHumoM18();
		humo.Name = "WeaponSlot_15_HumoM18";
		RegistrarEnAimPivot(15, humo, null);

		_propHumoMano = CrearModeloHumoM18();
		_propHumoMano.Name = "ManoProp_HumoM18";
		_propHumoMano.Position = new Vector3(0.0f, 0.05f, 0.03f);
		_propHumoMano.Visible = false;
		_manoDerecha.AddChild(_propHumoMano);
		ConfigurarSombrasRecursivo(_propHumoMano, GeometryInstance3D.ShadowCastingSetting.Off);

		// [16] Revólver Magnum .44 (revolver_clean.glb con tambor, martillo, gatillo y extractor móviles)
		MontarGlbEnAimPivot(16, AvatarCatalog.RutaRevolver, "WeaponSlot_16_Revolver");
		CrearMuzzleReal(16, new Vector3(0.0f, 0.0727f, -0.263f));
		if (_propsArma[16] != null)
		{
			_revolverChamber = _propsArma[16].FindChild("chamber", true, false) as Node3D;
			_revolverHammer = _propsArma[16].FindChild("hammer", true, false) as Node3D;
			_revolverTrigger = _propsArma[16].FindChild("trigger", true, false) as Node3D;
			_revolverUnloader = _propsArma[16].FindChild("unloader", true, false) as Node3D;
		}

		// [17] Cuchillo Táctico de Combate (knife_clean.glb)
		MontarGlbEnAimPivot(17, AvatarCatalog.RutaCuchillo, "WeaponSlot_17_Cuchillo");

		// [18] Palanca Industrial Crowbar (crowbar_clean.glb)
		MontarGlbEnAimPivot(18, AvatarCatalog.RutaPalanca, "WeaponSlot_18_Palanca");

		// [19] Katana Táctica Sci-Fi (katana_clean.glb) en AimPivot + sockets dedicados FIGHT (RightHand + Hips Vaina)
		MontarGlbEnAimPivot(19, AvatarCatalog.RutaKatana, "WeaponSlot_19_Katana");
		MontarKatanaYVainaFight();

		// Efectos 3D físicos: cintas animadas Twin DShK (Opción A) + calor realista de cañón + humo sutil por fuego sostenido
		_efectosArmas.InicializarPools(this);
		_efectosArmas.ConfigurarTwinDshkCintas(_propsArma[7]);
		_efectosArmas.RegistrarArmaCalor(0, _propsArma[0]);
		_efectosArmas.RegistrarArmaCalor(1, _propsArma[1]);
		_efectosArmas.RegistrarArmaCalor(21, _propDualDeagleIzq, perfilBaseId: 1);
		_efectosArmas.RegistrarArmaCalor(2, _propsArma[2]);
		_efectosArmas.RegistrarArmaCalor(22, _propDualSmgIzq, perfilBaseId: 2);
		_efectosArmas.RegistrarArmaCalor(3, _propsArma[3]);
		_efectosArmas.RegistrarArmaCalor(4, _propsArma[4]);
		_efectosArmas.RegistrarArmaCalor(5, _propsArma[5]);
		_efectosArmas.RegistrarArmaCalor(7, _propsArma[7]);
		_efectosArmas.RegistrarArmaCalor(16, _propsArma[16]);
	}

	private static Node3D CrearModeloHumoM18()
	{
		var h = new Node3D();
		h.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.042f, BottomRadius = 0.042f, Height = 0.145f, RadialSegments = 8 }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.34f, 0.28f), Roughness = 0.55f } });
		h.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.044f, BottomRadius = 0.044f, Height = 0.032f, RadialSegments = 8 }, Position = new Vector3(0.0f, 0.025f, 0.0f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.92f, 0.88f), Roughness = 0.45f } });
		return h;
	}

	private static Node3D CrearModeloC4(BoxMesh box, StandardMaterial3D matC4, StandardMaterial3D matLed)
	{
		var c4 = new Node3D();
		c4.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.14f, 0.095f, 0.06f), MaterialOverride = matC4 });
		c4.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.028f, 0.028f, 0.028f), Position = new Vector3(0.035f, 0.02f, -0.032f), MaterialOverride = matLed });
		return c4;
	}

	private static Node3D CrearModeloM67(BoxMesh box, StandardMaterial3D matCuerpo, StandardMaterial3D matMetal, StandardMaterial3D matLed)
	{
		var frag = new Node3D();
		frag.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.050f, Height = 0.11f, RadialSegments = 8, Rings = 6 }, MaterialOverride = matCuerpo });
		frag.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.024f, 0.04f, 0.024f), Position = new Vector3(0.0f, 0.052f, 0.0f), MaterialOverride = matMetal });
		frag.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.020f, 0.020f, 0.020f), Position = new Vector3(0.022f, 0.060f, 0.0f), MaterialOverride = matLed });
		return frag;
	}

	private static Node3D CrearModeloRkg3(BoxMesh box)
	{
		var rkg = new Node3D();
		rkg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.058f, 0.16f, 0.058f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.38f, 0.18f), Roughness = 0.6f } });
		rkg.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.075f, 0.048f, 0.075f), Position = new Vector3(0.0f, 0.085f, 0.0f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.94f, 0.96f), Roughness = 0.85f } });
		return rkg;
	}

	private static ArrayMesh _mallaSniperCanonLargoCache;

	/// <summary>
	/// Extiende el tubo del cañón del Sniper .50 Cal (base_bmg_0) desplazando el freno de boca (+32 u. locales = +34 cm en espacio del arma)
	/// sin deformar el receptor, mira telescópica, cargador ni el freno de boca original.
	/// </summary>
	public static void AlargarCanonSniper50(Node3D sniperRoot)
	{
		if (sniperRoot == null) return;
		var baseMeshNode = sniperRoot.FindChild("base_bmg_0", true, false) as MeshInstance3D;
		if (baseMeshNode == null || baseMeshNode.Mesh == null) return;

		if (_mallaSniperCanonLargoCache == null)
		{
			Mesh orig = baseMeshNode.Mesh;
			var nuevo = new ArrayMesh();
			const float zCorteCanon = 46.0f;
			const float deltaCanonZ = 34.0f; // Alarga el cañón ~3x (aspecto auténtico de francotirador antimaterial .50 BMG)

			for (int s = 0; s < orig.GetSurfaceCount(); s++)
			{
				var arraysOrig = orig.SurfaceGetArrays(s);
				var arrays = new Godot.Collections.Array();
				arrays.Resize((int)Mesh.ArrayType.Max);
				var verts = arraysOrig[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				if (verts != null && verts.Length > 0)
				{
					for (int i = 0; i < verts.Length; i++)
					{
						Vector3 v = verts[i];
						if (v.Z > zCorteCanon)
						{
							v.Z += deltaCanonZ;
							verts[i] = v;
						}
					}
					arrays[(int)Mesh.ArrayType.Vertex] = verts;
				}
				// Copiar solo atributos estándar (evita ERR_INVALID_PARAMETER por Custom0/Custom1 = TEXCOORD_2/3 del GLB)
				int[] copiar =
				{
					(int)Mesh.ArrayType.Normal,
					(int)Mesh.ArrayType.Tangent,
					(int)Mesh.ArrayType.Color,
					(int)Mesh.ArrayType.TexUV,
					(int)Mesh.ArrayType.TexUV2,
					(int)Mesh.ArrayType.Index
				};
				foreach (int idx in copiar)
				{
					if (idx < arraysOrig.Count && arraysOrig[idx].VariantType != Variant.Type.Nil)
					{
						arrays[idx] = arraysOrig[idx];
					}
				}
				nuevo.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
				var mat = orig.SurfaceGetMaterial(s);
				if (mat != null && nuevo.GetSurfaceCount() > s) nuevo.SurfaceSetMaterial(s, mat);
			}
			if (nuevo.GetSurfaceCount() > 0)
			{
				_mallaSniperCanonLargoCache = nuevo;
			}
		}

		if (_mallaSniperCanonLargoCache != null)
		{
			baseMeshNode.Mesh = _mallaSniperCanonLargoCache;
		}
	}

	private void MontarGlbEnAimPivot(int slot, string rutaGlb, string nodeName)
	{
		var ps = AvatarCatalog.ObtenerEscenaArma(rutaGlb);
		Node3D inst = ps != null ? ps.Instantiate<Node3D>() : new Node3D();
		inst.Name = nodeName;
		var m = inst.FindChild("MuzzlePoint", true, false) as Node3D;
		RegistrarEnAimPivot(slot, inst, m);
	}

	private void CrearMuzzleReal(int slot, Vector3 localPos)
	{
		if (slot < 0 || slot >= _propsArma.Length || _propsArma[slot] == null) return;
		var m = new Marker3D { Name = $"MuzzlePointReal_{slot}", Position = localPos };
		_propsArma[slot].AddChild(m);
		_muzzles[slot] = m;
	}

	private void RegistrarEnAimPivot(int slot, Node3D nodo, Node3D muzzle)
	{
		var def = ArmaRigs[slot];
		nodo.Position = def.Pos;
		nodo.RotationDegrees = def.RotDeg;
		nodo.Scale = Vector3.One * def.Escala;
		_aimPivot.AddChild(nodo);
		ConfigurarSombrasRecursivo(nodo, GeometryInstance3D.ShadowCastingSetting.Off);
		_propsArma[slot] = nodo;
		_muzzles[slot] = muzzle;
	}

	private void ActualizarUpperPose()
	{
		if (_animTree == null) return;
		string pose;
		if (ModoCasual || ModoKungFu)
		{
			pose = "idle";
		}
		else if (_armaActual == 14)
		{
			pose = "tablet";
		}
		else if (ArmaRigs[_armaActual].UsaIkIzq)
		{
			pose = "armed";
		}
		else
		{
			pose = "armed_1h";
		}
		_animTree.Set("parameters/upper_pose/transition_request", pose);
	}

	public void EquiparArma(int armaTipo)
	{
		if (armaTipo == 254)
		{
			EstablecerModoKungFu(true);
			EstablecerModoKatanaFight(false);
			return;
		}
		if (armaTipo == 253)
		{
			EstablecerModoKungFu(true);
			EstablecerModoKatanaFight(true);
			return;
		}
		EstablecerModoKungFu(false);
		_armaActual = Mathf.Clamp(armaTipo, 0, TotalArmas - 1);
		_meleeSwingTimer = 0.0f;
		ActualizarVisibilidadArmas();
		ActualizarUpperPose();
	}

	public void EstablecerModoCasual(bool activo)
	{
		if (activo)
		{
			ModoKungFu = false;
			ModoKatanaFight = false;
			BloqueandoKungFu = false;
		}
		if (ModoCasual == activo)
		{
			ActualizarVisibilidadArmas();
			return;
		}
		ModoCasual = activo;
		if (activo) _flashTimer = 0.0f;
		ActualizarVisibilidadArmas();
		ActualizarUpperPose();
	}

	private bool EnAccionAnimadaMano()
	{
		return _timerPlantarSuelo > 0.0f || _timerPlantarPared > 0.0f || _timerLanzarGranada > 0.0f;
	}

	public void EstablecerModoKungFu(bool activo)
	{
		if (ModoKungFu == activo) return;
		ModoKungFu = activo;
		if (!activo)
		{
			BloqueandoKungFu = false;
			ModoKatanaFight = false;
		}
		ActualizarVisibilidadArmas();
		ActualizarUpperPose();
	}

	public void EstablecerModoKatanaFight(bool activo)
	{
		if (ModoKatanaFight == activo) return;
		ModoKatanaFight = activo;
		ActualizarVisibilidadArmas();
	}

	public void IniciarClimbUp1m(float duracion = 0.64f)
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
		_timerClimb1m = Mathf.Max(0.25f, duracion);
		_timerLand = 0.0f;
		_timerLandBloqueo = 0.0f;
		_enCaidaLibre = false;
		_estadoAnimActual = "";
		CambiarEstadoAnim("climb_1m");
		_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
		ActualizarVisibilidadArmas();
	}

	public void EstablecerCaidaLibre(bool cayendoLibre)
	{
		_enCaidaLibre = cayendoLibre;
	}

	public void NotificarAterrizaje(bool fuerte)
	{
		if (_animTree == null || _muerto || _enVehiculo || EnProne) return;
		_enCaidaLibre = false;
		_landEsFuerte = fuerte;
		_timerLand = fuerte ? 0.68f : 0.40f;
		_timerLandBloqueo = fuerte ? 0.28f : 0.0f;
		_estadoAnimActual = "";
		CambiarEstadoAnim(fuerte ? "land_heavy" : "land_soft");
		_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
	}

	public void ActivarEstelaKatana(float duracion = 0.24f)
	{
		_katanaSlashVfxDur = Mathf.Max(0.08f, duracion);
		_katanaSlashVfxTimer = _katanaSlashVfxDur;
		if (_katanaSlashVfx != null && GodotObject.IsInstanceValid(_katanaSlashVfx))
		{
			_katanaSlashVfx.Visible = true;
		}
	}

	private float _proneSlopePitch = 0.0f;
	private float _proneSlopeLiftY = 0.0f;

	/// <summary>
	/// Adapta suavemente la inclinación y altura visual del cuerpo en Prone para que siga rampas
	/// y bordes de acera reales sin quedar tragado por el pavimento.
	/// </summary>
	public void EstablecerAlineacionProne(float pitchRampRad, float yLiftM, float dt)
	{
		float targetPitch = EnProne ? Mathf.Clamp(pitchRampRad, -0.48f, 0.48f) : 0.0f;
		float targetLift = EnProne ? Mathf.Clamp(yLiftM, 0.0f, 0.42f) : 0.0f;
		float k = Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f);
		_proneSlopePitch = Mathf.Lerp(_proneSlopePitch, targetPitch, k);
		_proneSlopeLiftY = Mathf.Lerp(_proneSlopeLiftY, targetLift, k);
		if (_modeloRaiz != null && GodotObject.IsInstanceValid(_modeloRaiz))
		{
			// _modeloRaiz mira +Z antes de rotar 180° en Y -> X negativo levanta la cabeza (+Z local) en subidas!
			_modeloRaiz.Position = new Vector3(0.0f, _proneSlopeLiftY, 0.0f);
			_modeloRaiz.Rotation = new Vector3(-_proneSlopePitch, Mathf.Pi, 0.0f);
		}
	}

	public void EstablecerProne(bool prone)
	{
		if (EnProne == prone) return;
		EnProne = prone;
		_katCrouchMoviendoPrev = false;
		if (ModoKungFu && ModoKatanaFight && !_muerto && !_enVehiculo)
		{
			_timerProneEnter = 0.0f;
			_timerProneExit = 0.0f;
			ReproducirAccionKungFu(prone ? "kat_crouch_enter" : "kat_crouch_exit", 0.34f, speedScale: 1.45f, interrumpible: true);
		}
		else if (!_muerto && !_enVehiculo && !_enAsiento)
		{
			if (prone)
			{
				_timerProneExit = 0.0f;
				_timerProneEnter = 0.45f;
			}
			else
			{
				_timerProneEnter = 0.0f;
				_timerProneExit = 0.45f;
			}
		}
		ActualizarVisibilidadArmas();
	}

	private static readonly HashSet<string> PuertosFijosKf = new(StringComparer.Ordinal)
	{
		"kf_idle", "kf_jab", "kf_cross", "kf_hook", "kf_boxing", "kf_kick",
		"kf_block", "kf_roll", "kf_slide", "kf_taunt", "kf_hit_chest", "kf_hit_head", "kf_knockback",
		"kf_katana_idle", "kf_katana_a", "kf_katana_b", "kf_katana_c", "kf_katana_heavy",
		"kf_katana_dash", "kf_katana_block", "kf_katana_draw", "kf_katana_sheath",
		"climb_1m", "fall_loop", "land_soft", "land_heavy"
	};

	public void ReproducirAccionKungFu(string animNombre, float duracion, float speedScale = 1.0f, bool interrumpible = false)
	{
		if (_animTree == null || _muerto) return;
		_kfAccionActual = animNombre;
		_durKfAccion = Mathf.Max(0.14f, duracion);
		_timerKfAccion = _durKfAccion;
		_kfAccionInterrumpible = interrumpible;
		_kfColaAnim = "";

		string puertoDestino = animNombre;
		var lib = AvatarCatalog.ObtenerAnimLibraryCompartida();
		if (!PuertosFijosKf.Contains(animNombre))
		{
			if (lib != null && lib.HasAnimation(animNombre) && _nodeKfDynA != null && _nodeKfDynB != null)
			{
				_kfDynUseB = !_kfDynUseB;
				if (_kfDynUseB)
				{
					_nodeKfDynB.Animation = animNombre;
					_animTree.Set("parameters/kf_dyn_b_scale/scale", Mathf.Clamp(speedScale, 0.45f, 2.5f));
					puertoDestino = "kf_dyn_b";
				}
				else
				{
					_nodeKfDynA.Animation = animNombre;
					_animTree.Set("parameters/kf_dyn_a_scale/scale", Mathf.Clamp(speedScale, 0.45f, 2.5f));
					puertoDestino = "kf_dyn_a";
				}
			}
			else
			{
				puertoDestino = "kf_katana_a";
			}
		}

		_kfEstadoTransActual = puertoDestino;
		_estadoAnimActual = "";
		CambiarEstadoAnim(puertoDestino);
		_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);

		bool esCorteKatana = animNombre.StartsWith("kf_katana_a") || animNombre.StartsWith("kf_katana_b") ||
			animNombre.StartsWith("kf_katana_c") || animNombre == "kf_katana_heavy" || animNombre == "kf_katana_dash" ||
			animNombre.StartsWith("kat_slash_") || animNombre.StartsWith("kat_attack_") ||
			animNombre == "kat_ual_attack" || animNombre == "kat_ual_reg_combo" || animNombre.StartsWith("kat_casting_");
		if (esCorteKatana)
		{
			ActivarEstelaKatana(Mathf.Min(0.42f, duracion * 0.65f));
		}
		ActualizarVisibilidadArmas();
	}

	public void EncadenarAccionKungFu(string animSiguiente, float duracion, float speedScale = 1.0f, bool interrumpible = true)
	{
		_kfColaAnim = animSiguiente;
		_kfColaDur = Mathf.Max(0.15f, duracion);
		_kfColaScale = speedScale;
		_kfColaInterrumpible = interrumpible;
	}

	public void ReproducirAccionParkour(string animNombre, float duracion, float speedScale = 1.0f, bool interrumpible = false)
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
		_timerLand = 0.0f;
		_timerLandBloqueo = 0.0f;
		_enCaidaLibre = false;
		ReproducirAccionKungFu(animNombre, duracion, speedScale, interrumpible);
		// Si la Katana está desenvainada en acrobacia de parkour, activar la estela verde neón!
		if (KatanaDebeEstarEnMano() && (animNombre == "pk_front_flip_run" || animNombre == "pk_front_flip_stand"
			|| animNombre == "pk_backflip" || animNombre == "pk_roll_acro" || animNombre == "pk_dive_roll"))
		{
			ActivarEstelaKatana(Mathf.Min(0.85f, duracion * 0.72f));
		}
	}

	public void DetenerAccionParkour()
	{
		if (!EnAccionParkour) return;
		_timerKfAccion = 0.0f;
		_durKfAccion = 0.0f;
		_kfAccionActual = "";
		_kfEstadoTransActual = "";
		_kfColaAnim = "";
		_kfAccionInterrumpible = false;
		ActualizarVisibilidadArmas();
	}

	public void NotificarGiroEnSitioKatana(float deltaYawRad)
	{
		if (!ModoKungFu || !ModoKatanaFight || _muerto || _enVehiculo || EnProne || _timerClimb1m > 0.0f) return;
		if (_timerKfAccion > 0.0f && !_kfAccionInterrumpible) return;
		float deg = Mathf.RadToDeg(deltaYawRad);
		if (Mathf.Abs(deg) < 42.0f) return;
		bool es180 = Mathf.Abs(deg) >= 132.0f;
		string clip = es180
			? (deg > 0.0f ? "kat_turn_180_l" : "kat_turn_180_r")
			: (deg > 0.0f ? "kat_turn_l" : "kat_turn_r");
		ReproducirAccionKungFu(clip, es180 ? 0.50f : 0.44f, speedScale: 1.65f, interrumpible: true);
	}

	public void DetenerAccionKungFu()
	{
		_timerKfAccion = 0.0f;
		_durKfAccion = 0.0f;
		_kfAccionActual = "";
		_kfEstadoTransActual = "";
		_kfColaAnim = "";
		_kfAccionInterrumpible = false;
		ActualizarVisibilidadArmas();
	}

	public void ReproducirLevantarseDelSuelo()
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
		var lib = AvatarCatalog.ObtenerAnimLibraryCompartida();
		if (ModoKungFu && !ModoKatanaFight && lib != null && lib.HasAnimation("ma_getup_a"))
		{
			ReproducirAccionKungFu("ma_getup_a", 1.30f, speedScale: 1.40f, interrumpible: true);
			return;
		}
		ReproducirAccionKungFu("loco_lay_to_idle", 0.96f, speedScale: 1.52f, interrumpible: true);
	}

	public void ReproducirImpactoKatana(bool agachadoBloqueo = false)
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
		if (agachadoBloqueo)
		{
			ReproducirAccionKungFu("kat_crouch_block_hit", 0.42f, speedScale: 1.45f, interrumpible: true);
			return;
		}
		int v = (int)(GD.Randi() % 3) + 1;
		ReproducirAccionKungFu($"kat_impact_{v}", 0.44f, speedScale: 1.45f, interrumpible: true);
	}

	private bool KatanaDebeEstarEnMano()
	{
		if (_enMoto || _enVehiculo || _enAsiento || _ocultarArmaPorDistancia || _ocultarArmaPorAds) return false;
		if (_muerto) return ModoKatanaFight; // Mantiene la katana en mano durante kat_death_1 / kat_death_2
		if (_timerKfAccion > 0.0f && _durKfAccion > 0.01f)
		{
			float prog = 1.0f - Mathf.Clamp(_timerKfAccion / _durKfAccion, 0.0f, 1.0f);
			if (_kfAccionActual == "kf_katana_draw" || _kfAccionActual == "kf_katana_draw_2") return prog >= 0.34f;
			if (_kfAccionActual == "kf_katana_sheath" || _kfAccionActual == "kf_katana_sheath_2") return prog < 0.56f;
		}
		return ModoKatanaFight && _timerClimb1m <= 0.0f;
	}

	private void ActualizarVisibilidadArmas()
	{
		bool enAccionMano = EnAccionAnimadaMano();
		bool sinArmaVisual = ModoCasual || ModoKungFu || ModoKatanaFight || EnAccionKungFu || BloqueandoKungFu || _timerClimb1m > 0.0f;
		bool mostrarAimPivot = !sinArmaVisual && !_enMoto && !_enVehiculo && !_enAsiento && !_muerto && !_ocultarArmaPorDistancia && !_ocultarArmaPorAds && !enAccionMano;
		if (_aimPivot != null) _aimPivot.Visible = mostrarAimPivot;

		for (int i = 0; i < _propsArma.Length; i++)
		{
			if (_propsArma[i] != null)
			{
				_propsArma[i].Visible = !sinArmaVisual && (i == _armaActual);
			}
		}
		if (_propDualDeagleIzq != null) _propDualDeagleIzq.Visible = !sinArmaVisual && (_armaActual == 1);
		if (_propDualSmgIzq != null) _propDualSmgIzq.Visible = !sinArmaVisual && (_armaActual == 2);

		bool mostrarEnMano = !ModoCasual && !_enMoto && !_enVehiculo && !_muerto && enAccionMano && _timerOcultarMano <= 0.0f;
		if (_propC4Mano != null) _propC4Mano.Visible = mostrarEnMano && _armaActual == 11;
		if (_propM67Mano != null) _propM67Mano.Visible = mostrarEnMano && _armaActual == 12;
		if (_propRkg3Mano != null) _propRkg3Mano.Visible = mostrarEnMano && _armaActual == 13;
		if (_propHumoMano != null) _propHumoMano.Visible = mostrarEnMano && _armaActual == 15;

		// Katana Sci-Fi + Vaina EXCLUSIVAMENTE en Modo Samurai (,) o durante desenfunde/enfunde (NUNCA en Modo Fight [K] puro!)
		bool enDrawSheath = _kfAccionActual == "kf_katana_sheath" || _kfAccionActual == "kf_katana_sheath_2" ||
			_kfAccionActual == "kf_katana_draw" || _kfAccionActual == "kf_katana_draw_2";
		bool mostrarVaina = (ModoKatanaFight || enDrawSheath)
			&& !_enMoto && !_enVehiculo && !_enAsiento && !_ocultarArmaPorDistancia && !EnPrimeraPersona;
		bool enManoKatana = KatanaDebeEstarEnMano();
		if (_propKatanaMano != null) _propKatanaMano.Visible = enManoKatana;
		if (_propKatanaVaina != null) _propKatanaVaina.Visible = mostrarVaina;
		if (_propKatanaEnVaina != null) _propKatanaEnVaina.Visible = mostrarVaina && !enManoKatana;
		if (_katanaSlashVfx != null && !enManoKatana) _katanaSlashVfx.Visible = false;
	}

	private void MontarKatanaYVainaFight()
	{
		var psKatana = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaKatana);
		if (psKatana != null && _manoDerecha != null)
		{
			_propKatanaMano = psKatana.Instantiate<Node3D>();
			_propKatanaMano.Name = "ManoProp_KatanaFight";
			// Base ortonormal verificada sobre SkeletonProfileHumanoid RightHand en Sword_Idle / Sword_Regular_A / Sword_Block:
			// +Y_kat (hoja) sale por el pulgar (+X_RH) inclinada 15° hacia los dedos (+Y_RH);
			// -Z_kat (filo verde neón) apunta hacia los nudillos (+Y_RH) al frente del puño cerrado.
			Vector3 yKat = new Vector3(0.966f, 0.259f, 0.0f).Normalized();
			Vector3 zKat = new Vector3(0.259f, -0.966f, 0.0f).Normalized();
			Vector3 xKat = yKat.Cross(zKat).Normalized();
			_propKatanaMano.Basis = new Basis(xKat, yKat, zKat).Orthonormalized();
			_propKatanaMano.Position = new Vector3(0.006f, 0.082f, 0.026f);
			_propKatanaMano.Visible = false;
			_manoDerecha.AddChild(_propKatanaMano);
			ConfigurarSombrasRecursivo(_propKatanaMano, GeometryInstance3D.ShadowCastingSetting.Off);

			// Estela de filo verde neón a lo largo de la hoja para tajos de katana
			_katanaSlashMat = new StandardMaterial3D
			{
				AlbedoColor = new Color(0.22f, 1.0f, 0.56f, 0.72f),
				EmissionEnabled = true,
				Emission = new Color(0.20f, 1.0f, 0.55f),
				EmissionEnergyMultiplier = 2.6f,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				BlendMode = BaseMaterial3D.BlendModeEnum.Add,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
				NoDepthTest = false
			};
			_katanaSlashVfx = new MeshInstance3D
			{
				Name = "KatanaSlashArcVfx",
				Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.80f, 0.22f) },
				Position = new Vector3(0.0f, 0.48f, -0.10f),
				MaterialOverride = _katanaSlashMat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Visible = false
			};
			_propKatanaMano.AddChild(_katanaSlashVfx);
		}

		var psVaina = AvatarCatalog.ObtenerEscenaArma(AvatarCatalog.RutaKatanaVaina);
		if (psVaina != null && _caderaSocket != null)
		{
			_propKatanaVaina = psVaina.Instantiate<Node3D>();
			_propKatanaVaina.Name = "CaderaProp_KatanaVaina";
			// Cadera izquierda (+X en esqueleto Mixamo): boca adelante-arriba lista para desenfunde cruzado,
			// cuerpo de la vaina hacia atrás-abajo (-Z, -Y) y levemente afuera (+X) para no atravesar el muslo.
			Vector3 yVaina = new Vector3(0.14f, -0.60f, -0.788f).Normalized();
			Vector3 filoUp = new Vector3(0.0f, 0.78f, -0.62f).Normalized();
			Vector3 xVaina = yVaina.Cross(-filoUp).Normalized();
			Vector3 zVaina = xVaina.Cross(yVaina).Normalized();
			_propKatanaVaina.Basis = new Basis(xVaina, yVaina, zVaina).Orthonormalized();
			_propKatanaVaina.Position = new Vector3(0.165f, -0.01f, 0.055f);
			_propKatanaVaina.Visible = false;
			_caderaSocket.AddChild(_propKatanaVaina);
			ConfigurarSombrasRecursivo(_propKatanaVaina, GeometryInstance3D.ShadowCastingSetting.Off);

			if (psKatana != null)
			{
				_propKatanaEnVaina = psKatana.Instantiate<Node3D>();
				_propKatanaEnVaina.Name = "KatanaEnfundada";
				// Diferencia geométrica exacta (P_grip - P_mouth) * scale = -0.1055m: la hoja encaja al milímetro dentro de la vaina!
				_propKatanaEnVaina.Position = new Vector3(0.0f, -0.1055f, 0.0f);
				_propKatanaEnVaina.Visible = false;
				_propKatanaVaina.AddChild(_propKatanaEnVaina);
				ConfigurarSombrasRecursivo(_propKatanaEnVaina, GeometryInstance3D.ShadowCastingSetting.Off);
			}
		}
	}

	public void EstablecerModoMoto(bool activo, Node3D gripIzq, Node3D gripDer, Node3D footpegIzq = null, Node3D footpegDer = null)
	{
		_enMoto = activo;
		_motoGripIzq = gripIzq;
		_motoGripDer = gripDer;
		_motoFootpegIzq = footpegIzq;
		_motoFootpegDer = footpegDer;
		_enVehiculo = _enMoto;
		if (activo) _enAsiento = false;
		ActualizarVisibilidadArmas();
	}

	public void EstablecerSentado(bool sentado, bool hablando = false)
	{
		if (sentado && !_enAsiento)
		{
			_enAsiento = true;
			_timerSitEnter = 1.22f;
			_timerSitExit = 0.0f;
			ActualizarVisibilidadArmas();
		}
		else if (!sentado && _enAsiento)
		{
			_enAsiento = false;
			_timerSitEnter = 0.0f;
			_timerSitExit = 0.62f;
			ActualizarVisibilidadArmas();
		}
		_sentadoHablando = hablando;
	}

	public void EstablecerModoPrimeraPersona(bool primeraPersona)
	{
		if (_modoPreview) primeraPersona = false;
		EnPrimeraPersona = primeraPersona;

		// True-FPS: en 1ª persona se mantienen visibles brazos, manos y armas; solo se escalan Neck/Head a 0.001 en AlActualizarEsqueleto
		bool esMovilRig = OS.GetName().Equals("Android", StringComparison.OrdinalIgnoreCase) || OS.HasFeature("mobile");
		var modoSombra = (esMovilRig || _lodIntervalFrames > 1)
			? GeometryInstance3D.ShadowCastingSetting.Off
			: GeometryInstance3D.ShadowCastingSetting.On;

		foreach (var mi in _mallasAvatar)
		{
			if (mi != null && GodotObject.IsInstanceValid(mi)) mi.CastShadow = modoSombra;
		}
		if (_headSocket != null && GodotObject.IsInstanceValid(_headSocket))
		{
			_headSocket.Visible = !EnPrimeraPersona;
		}
		ActualizarVisibilidadArmas();
	}

	public void EstablecerAnimacionCongelada(bool congelada)
	{
		AnimacionCongelada = congelada;
		if (_animTree != null && GodotObject.IsInstanceValid(_animTree))
		{
			if (congelada)
			{
				_animTree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
				_animTree.Advance(0.0);
			}
			else
			{
				_animTree.CallbackModeProcess = _lodIntervalFrames > 1
					? AnimationMixer.AnimationCallbackModeProcess.Manual
					: AnimationMixer.AnimationCallbackModeProcess.Idle;
			}
		}
	}

	public Vector3 ObtenerPosicionCamaraFpsLocal()
	{
		// Anclado establemente encima de los hombros (sin vibración de cabeza ni recorte de torso)
		return new Vector3(0.0f, _shoulderHeight + 0.16f, -0.07f);
	}

	public void EstablecerLodDistancia(float distanciaMetros)
	{
		if (distanciaMetros < 25.0f) _lodIntervalFrames = 1;
		else if (distanciaMetros < 60.0f) _lodIntervalFrames = 3;
		else _lodIntervalFrames = 6;

		bool ocultarArma = distanciaMetros > 60.0f;
		if (ocultarArma != _ocultarArmaPorDistancia)
		{
			_ocultarArmaPorDistancia = ocultarArma;
			ActualizarVisibilidadArmas();
		}
		var som = distanciaMetros < 25.0f
			? GeometryInstance3D.ShadowCastingSetting.On
			: GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (var mi in _mallasAvatar)
		{
			if (mi != null && GodotObject.IsInstanceValid(mi)) mi.CastShadow = som;
		}
	}

	private void CambiarEstadoAnim(string nuevo)
	{
		if (_animTree == null || _estadoAnimActual == nuevo) return;
		_estadoAnimActual = nuevo;
		_animTree.Set("parameters/state/transition_request", nuevo);
	}

	public void IniciarSaltoInmediato(bool corriendo = false)
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
		var lib = AvatarCatalog.ObtenerAnimLibraryCompartida();
		if (_nodeJumpDyn != null)
		{
			string clipJ = _clipJumpNormal;
			if (ModoKungFu && ModoKatanaFight && lib != null)
			{
				string cand = corriendo ? "kat_jump_run" : "kat_jump_idle";
				if (lib.HasAnimation(cand)) clipJ = cand;
			}
			else if (ModoKungFu && lib != null && lib.HasAnimation("kf_ninja_jump_start"))
			{
				clipJ = "kf_ninja_jump_start";
			}
			_nodeJumpDyn.Animation = clipJ;
		}
		_estadoAnimActual = "";
		CambiarEstadoAnim("jump");
	}

	public void ActualizarPitchEnVivo(float aimPitchRad)
	{
		float maxPitch = EnPrimeraPersona ? Mathf.DegToRad(72.0f) : Mathf.DegToRad(64.0f);
		_aimPitchRad = Mathf.Clamp(aimPitchRad, -maxPitch, maxPitch);
	}

	public void ActualizarMovimiento(Vector2 velLocal, bool enSuelo, bool enVehiculo, bool enModoSatelite, float aimPitchRad, bool muerto, float moveTimeScale = 1.0f)
	{
		_enVehiculo = enVehiculo || _enMoto;
		bool recienMuerto = muerto && !_eraMuertoRig;
		_eraMuertoRig = muerto;
		_muerto = muerto;
		float maxPitch = EnPrimeraPersona ? Mathf.DegToRad(72.0f) : Mathf.DegToRad(64.0f);
		_aimPitchRad = Mathf.Clamp(aimPitchRad, -maxPitch, maxPitch);
		if (_animTree == null) return;

		if (muerto)
		{
			if (recienMuerto && _nodeDeathDyn != null)
			{
				var libD = AvatarCatalog.ObtenerAnimLibraryCompartida();
				string clipDeath = "death";
				if (ModoKatanaFight && libD != null)
				{
					string candD = (GD.Randi() % 2 == 0) ? "kat_death_1" : "kat_death_2";
					if (libD.HasAnimation(candD)) clipDeath = candD;
				}
				_nodeDeathDyn.Animation = clipDeath;
				_estadoAnimActual = "";
			}
			CambiarEstadoAnim("death");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			ActualizarVisibilidadArmas();
			return;
		}
		if (_enMoto || enVehiculo)
		{
			CambiarEstadoAnim("driving");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			ActualizarVisibilidadArmas();
			return;
		}
		if (_enAsiento)
		{
			string stSit = _timerSitEnter > 0.0f
				? "sit_enter"
				: (_sentadoHablando ? "sit_talking" : "sit_idle");
			CambiarEstadoAnim(stSit);
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			ActualizarVisibilidadArmas();
			return;
		}
		if (_timerSitExit > 0.0f && velLocal.LengthSquared() < 0.04f)
		{
			CambiarEstadoAnim("sit_exit");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}
		if (_timerPlantarSuelo > 0.0f)
		{
			CambiarEstadoAnim("plant_ground");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			ActualizarVisibilidadArmas();
			return;
		}
		if (_timerClimb1m > 0.0f)
		{
			CambiarEstadoAnim("climb_1m");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}
		// Interrumpir instantáneamente acciones suaves (giros, salida de bloqueo, recuperaciones, levantarse tras 45%) si el jugador se mueve
		if (_timerKfAccion > 0.0f && _kfAccionInterrumpible && velLocal.LengthSquared() > 0.08f)
		{
			bool esGetUp = _kfAccionActual == "loco_lay_to_idle" || _kfAccionActual == "ma_getup_a";
			bool permitirCorte = !esGetUp || (_timerKfAccion < _durKfAccion * 0.55f);
			if (permitirCorte)
			{
				_timerKfAccion = 0.0f;
				_kfAccionActual = "";
				_kfEstadoTransActual = "";
				_kfColaAnim = "";
			}
		}
		if (_timerKfAccion > 0.0f && !string.IsNullOrEmpty(_kfEstadoTransActual))
		{
			CambiarEstadoAnim(_kfEstadoTransActual);
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}

		// Transición entrada/salida de bloqueo dinámico con katana
		bool bloqKatanaAhora = ModoKungFu && ModoKatanaFight && BloqueandoKungFu && enSuelo;
		if (bloqKatanaAhora && !_eraBloqueandoKatana)
		{
			_eraBloqueandoKatana = true;
			ReproducirAccionKungFu(EnProne ? "kat_crouch_block_in" : "kat_block_in", 0.22f, speedScale: 2.1f, interrumpible: true);
			return;
		}
		if (!bloqKatanaAhora && _eraBloqueandoKatana)
		{
			_eraBloqueandoKatana = false;
			if (ModoKungFu && ModoKatanaFight && enSuelo && !EnProne && velLocal.LengthSquared() < 0.04f)
			{
				ReproducirAccionKungFu("kat_block_out", 0.26f, speedScale: 2.0f, interrumpible: true);
				return;
			}
		}

		if (ModoKungFu && BloqueandoKungFu && enSuelo)
		{
			string stBloq = ModoKatanaFight
				? (EnProne ? "kat_crouch_block" : "kat_block_idle_l")
				: "kf_block";
			CambiarEstadoAnim(stBloq);
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}

		// Guardia agachada samurai con Katana desenvainada:
		// al moverse (W/A/S/D o joystick móvil) se levanta y camina/trota/corre con locomoción real de katana;
		// al soltar el movimiento vuelve a agacharse en guardia samurai.
		if (EnProne && enSuelo && ModoKungFu && ModoKatanaFight)
		{
			bool movCrouch = velLocal.LengthSquared() > 0.004f;
			if (movCrouch)
			{
				_katCrouchMoviendoPrev = true;
				_corriendoAnim = velLocal.Length() > 0.65f;
				CambiarEstadoAnim("katana_move");
				_animTree.Set("parameters/katana_move_scale/scale", Mathf.Clamp(moveTimeScale, 0.68f, 1.48f));
				_animTree.Set("parameters/katana_move_bs/blend_position", new Vector2(
					Mathf.Clamp(velLocal.X, -1.0f, 1.0f),
					Mathf.Clamp(velLocal.Y, -1.0f, 1.0f)
				));
				_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
				return;
			}
			_corriendoAnim = false;
			if (_katCrouchMoviendoPrev)
			{
				_katCrouchMoviendoPrev = false;
				ReproducirAccionKungFu("kat_crouch_enter", 0.28f, speedScale: 1.75f, interrumpible: true);
				return;
			}
			CambiarEstadoAnim("kat_crouch_idle");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}

		if (EnProne && enSuelo)
		{
			_corriendoAnim = false;
			bool gateando = velLocal.LengthSquared() > 0.004f;
			if (gateando) _timerProneEnter = 0.0f;
			if (_timerProneEnter > 0.0f)
			{
				CambiarEstadoAnim("prone_enter");
				_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
				return;
			}
			CambiarEstadoAnim(gateando ? "prone_crawl" : "prone_idle");
			if (gateando)
			{
				Vector2 dirCrawl = velLocal.Normalized();
				_animTree.Set("parameters/prone_crawl_bs/blend_position", new Vector2(
					Mathf.Clamp(dirCrawl.X, -1.0f, 1.0f),
					Mathf.Clamp(dirCrawl.Y, -1.0f, 1.0f)
				));
				_animTree.Set("parameters/prone_crawl/scale", Mathf.Clamp(moveTimeScale, 0.72f, 1.38f));
			}
			bool oneShotProne = (bool)_animTree.Get("parameters/upper_oneshot/active");
			float curU = (float)_animTree.Get("parameters/upper_blend/blend_amount");
			_animTree.Set("parameters/upper_blend/blend_amount", Mathf.MoveToward(curU, oneShotProne ? 1.0f : 0.0f, 0.35f));
			return;
		}
		if (!EnProne && enSuelo && _timerProneExit > 0.0f)
		{
			if (velLocal.LengthSquared() > 0.05f)
			{
				_timerProneExit = 0.0f;
			}
			else
			{
				_corriendoAnim = false;
				CambiarEstadoAnim("prone_exit");
				_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
				return;
			}
		}

		if (!enSuelo)
		{
			if (_enCaidaLibre)
			{
				CambiarEstadoAnim(ModoKungFu ? "ninja_fall_loop" : "fall_loop");
			}
			else
			{
				CambiarEstadoAnim("jump");
			}
		}
		else if (_timerLand > 0.0f && (velLocal.LengthSquared() < 0.06f || _timerLandBloqueo > 0.0f))
		{
			_corriendoAnim = false;
			CambiarEstadoAnim(_landEsFuerte ? "land_heavy" : "land_soft");
			_animTree.Set("parameters/upper_blend/blend_amount", 0.0f);
			return;
		}
		else if (velLocal.LengthSquared() > 0.0025f)
		{
			_corriendoAnim = velLocal.Length() > 0.65f;
			if (ModoKungFu && ModoKatanaFight)
			{
				CambiarEstadoAnim("katana_move");
				_animTree.Set("parameters/katana_move_scale/scale", Mathf.Clamp(moveTimeScale, 0.65f, 1.48f));
				_animTree.Set("parameters/katana_move_bs/blend_position", new Vector2(
					Mathf.Clamp(velLocal.X, -1.0f, 1.0f),
					Mathf.Clamp(velLocal.Y, -1.0f, 1.0f)
				));
			}
			else if (ModoKungFu && !ModoCasual)
			{
				CambiarEstadoAnim("fight_move");
				_animTree.Set("parameters/fight_move_scale/scale", Mathf.Clamp(moveTimeScale, 0.68f, 1.52f));
				_animTree.Set("parameters/fight_move_bs/blend_position", new Vector2(
					Mathf.Clamp(velLocal.X, -1.0f, 1.0f),
					Mathf.Clamp(velLocal.Y, -1.0f, 1.0f)
				));
			}
			else
			{
				CambiarEstadoAnim("move");
				_animTree.Set("parameters/move_scale/scale", Mathf.Clamp(moveTimeScale, 0.55f, 1.55f));
				_animTree.Set("parameters/move/blend_position", new Vector2(
					Mathf.Clamp(velLocal.X, -1.0f, 1.0f),
					Mathf.Clamp(velLocal.Y, -1.0f, 1.0f)
				));
			}
		}
		else
		{
			_corriendoAnim = false;
			string stQuieto = (ModoKungFu && !ModoCasual)
				? (ModoKatanaFight ? "kf_katana_idle" : "kf_idle")
				: (ModoCasual ? "idle_stand" : "idle_armed");
			CambiarEstadoAnim(stQuieto);
		}

		bool oneShotActivo = (bool)_animTree.Get("parameters/upper_oneshot/active");
		bool moviendose = velLocal.LengthSquared() > 0.0025f;
		// En Casual hacia adelante (Walk/Jog/Medium Run/Fast Run/Jump): brazos 100% naturales del clip Mixamo;
		// Cuando está ARMADO moviéndose o saltando: estabilizar tren superior hacia pose armada ('rifle_idle'/'idle')
		// para evitar que el braceo desarmado tuerza hombros o meta el brazo izquierdo en el pecho (Sniper/M16/Minigun).
		bool armadoMoviendoOSaltando = !ModoCasual && !ModoKungFu && (!enSuelo || moviendose);
		bool retrocesoOStrafeCasual = ModoCasual && enSuelo && moviendose &&
									  (velLocal.Y < -0.10f || Mathf.Abs(velLocal.X) > 0.30f);
		float targetUpper = oneShotActivo
			? 1.0f
			: (enModoSatelite && !ModoCasual
				? 0.88f
				: (armadoMoviendoOSaltando
					? 0.88f
					: (retrocesoOStrafeCasual ? 0.78f : 0.0f)));
		float curUpper = (float)_animTree.Get("parameters/upper_blend/blend_amount");
		float pasoUpper = armadoMoviendoOSaltando ? 0.55f : 0.35f;
		_animTree.Set("parameters/upper_blend/blend_amount", Mathf.MoveToward(curUpper, targetUpper, pasoUpper));
	}

	public void ReproducirAtaqueMelee(bool esPalanca, int comboIdx)
	{
		_meleeSwingEsPalanca = esPalanca;
		_meleeSwingCombo = esPalanca ? Mathf.PosMod(comboIdx, 2) : Mathf.PosMod(comboIdx, 3);
		_meleeSwingDur = esPalanca
			? (_meleeSwingCombo == 0 ? 0.44f : 0.46f)
			: (_meleeSwingCombo == 2 ? 0.31f : 0.27f);
		_meleeSwingTimer = _meleeSwingDur;
	}

	public void ReproducirDisparo()
	{
		if (_armaActual == 17 || _armaActual == 18)
		{
			bool esPal = _armaActual == 18;
			ReproducirAtaqueMelee(esPal, _meleeAutoComboCounter++);
			return;
		}
		if (_armaActual == 4) _minigunSpinSpeed = 48.0f;
		if (_armaActual == 0 || _armaActual == 1 || _armaActual == 2 || _armaActual == 3 || _armaActual == 4 || _armaActual == 7 || _armaActual == 16)
		{
			_flashTimer = 0.045f;
		}
		bool dualFueDer = _dualNextRight;
		if (_armaActual == 16)
		{
			_recoilBackZ = Mathf.Min(0.095f, _recoilBackZ + 0.052f);
			_recoilPitch = Mathf.Min(0.16f, _recoilPitch + 0.115f);
			_revolverChamberTarget += Mathf.Pi / 3.0f; // 60° exactos (tambor de 6 tiros)
			_revolverShotAnim = 1.0f;
		}
		else if (ArmaRigs[_armaActual].EsDual)
		{
			_ultimoDisparoDualDer = _dualNextRight;
			if (_dualNextRight)
			{
				_recoilDualDerZ = Mathf.Min(0.09f, _recoilDualDerZ + 0.06f);
				_akimboRecoilR = 1.0f;
			}
			else
			{
				_recoilDualIzqZ = Mathf.Min(0.09f, _recoilDualIzqZ + 0.06f);
				_akimboRecoilL = 1.0f;
			}
			SpawnearCasquilloAkimbo(_dualNextRight);
			_dualNextRight = !_dualNextRight;
		}
		else
		{
			_recoilBackZ = Mathf.Min(0.08f, _recoilBackZ + 0.035f);
			_recoilPitch = Mathf.Min(0.09f, _recoilPitch + 0.035f);
		}
		_efectosArmas.RegistrarDisparo(_armaActual, dualFueDer);
		if (_armaActual == 6) { DispararOneShot("melee_hit", 1.35f); }
	}

	public void EstablecerZoomAkimbo(float adsBlend)
	{
		_akimboAdsBlend = Mathf.Clamp(adsBlend, 0.0f, 1.0f);
	}

	public void IniciarRecargaAkimbo(float duracionSeg = 1.65f)
	{
		_akimboReloadDur = Mathf.Max(0.65f, duracionSeg);
		_akimboReloadTimer = _akimboReloadDur;
		_akimboMagDropped = false;
		_akimboRecoilR = 0.0f;
		_akimboRecoilL = 0.0f;
	}

	public void ReproducirRecarga()
	{
		if (_armaActual == 16) _revolverReloadTimer = 1.35f;
		if (_armaActual == 1 || _armaActual == 2) IniciarRecargaAkimbo(_armaActual == 1 ? 1.65f : 1.50f);
		if (_armaActual == 7) _efectosArmas.IniciarRecargaVisualTwinDshk(1.35f);
		DispararOneShot("reload", 1.35f);
	}

	public void EstablecerMunicionTwinDshk(float ratio, bool disparando = false)
		=> _efectosArmas.EstablecerMunicionTwinDshk(ratio, disparando);

	public void IniciarRecargaVisualTwinDshk(float duracionSeg = 1.35f)
		=> _efectosArmas.IniciarRecargaVisualTwinDshk(duracionSeg);

	public void ForzarCalorArmaDebug(int canalId, float calorNorm)
		=> _efectosArmas.ForzarCalorDebug(canalId, calorNorm);

	private Vector3? ObtenerPosBocaParaHumo(int slot, bool ladoIzq)
	{
		if (!IsInsideTree()) return null;
		if (slot == 1 && ladoIzq && _muzzleDeagleIzq != null && GodotObject.IsInstanceValid(_muzzleDeagleIzq))
			return _muzzleDeagleIzq.GlobalPosition;
		if (slot == 2 && ladoIzq && _muzzleSmgIzq != null && GodotObject.IsInstanceValid(_muzzleSmgIzq))
			return _muzzleSmgIzq.GlobalPosition;
		if (slot == 7)
		{
			var mk = ladoIzq ? _muzzleDshkIzq : _muzzleDshkDer;
			if (mk != null && GodotObject.IsInstanceValid(mk)) return mk.GlobalPosition;
		}
		if (slot >= 0 && slot < _muzzles.Length && _muzzles[slot] != null && GodotObject.IsInstanceValid(_muzzles[slot]))
			return _muzzles[slot].GlobalPosition;
		return null;
	}

	public void ReproducirLanzarGranada()
	{
		_timerLanzarGranada = 0.78f;
		_timerOcultarMano = 0.0f;
		ActualizarVisibilidadArmas();
		DispararOneShot("throw", 1.55f);
	}

	public void ReproducirImpacto() => DispararOneShot("hit", 1.10f);

	public void ReproducirPlantarC4(bool enSuelo)
	{
		if (_animTree == null) return;
		_timerOcultarMano = 0.0f;
		if (enSuelo)
		{
			_timerPlantarSuelo = 0.55f;
			_estadoAnimActual = "";
			CambiarEstadoAnim("plant_ground");
		}
		else
		{
			_timerPlantarPared = 0.65f;
			DispararOneShot("plant_wall", 1.65f);
		}
		ActualizarVisibilidadArmas();
	}

	public void ReproducirDetonarC4()
	{
		_timerDetonar = 0.25f;
		DispararOneShot("plant_wall", 2.4f);
	}

	public void OcultarPropManoTemporalmente(float segundos)
	{
		_timerOcultarMano = Mathf.Max(_timerOcultarMano, segundos);
		ActualizarVisibilidadArmas();
	}

	public Vector3 ObtenerPosicionManoDerecha()
	{
		if (!IsInsideTree()) return GlobalPosition;
		if (_manoDerecha != null && GodotObject.IsInstanceValid(_manoDerecha))
			return _manoDerecha.GlobalPosition;
		return GlobalPosition + Vector3.Up * 1.35f;
	}

	public void EstablecerObjetivoMiraMundo(bool activo, Vector3 puntoMundo)
	{
		_tieneObjetivoMiraMundo = activo;
		_objetivoMiraMundo = puntoMundo;
	}

	public Vector3 ObtenerPosicionBocaCanon(bool usarUltimoDisparado = false)
	{
		if (!IsInsideTree()) return GlobalPosition;
		bool ladoDer = usarUltimoDisparado ? _ultimoDisparoDualDer : _dualNextRight;
		if (_armaActual == 1 && !ladoDer && _muzzleDeagleIzq != null && GodotObject.IsInstanceValid(_muzzleDeagleIzq))
			return _muzzleDeagleIzq.GlobalPosition;
		if (_armaActual == 2 && !ladoDer && _muzzleSmgIzq != null && GodotObject.IsInstanceValid(_muzzleSmgIzq))
			return _muzzleSmgIzq.GlobalPosition;
		if (_armaActual >= 0 && _armaActual < _muzzles.Length && _muzzles[_armaActual] != null && GodotObject.IsInstanceValid(_muzzles[_armaActual]))
			return _muzzles[_armaActual].GlobalPosition;
		return ObtenerPosicionManoDerecha();
	}

	public void ObtenerPosicionesBocasTwinDshk(out Vector3 bocaIzq, out Vector3 bocaDer)
	{
		Vector3 fallback = ObtenerPosicionBocaCanon();
		bocaIzq = (_muzzleDshkIzq != null && GodotObject.IsInstanceValid(_muzzleDshkIzq))
			? _muzzleDshkIzq.GlobalPosition
			: fallback;
		bocaDer = (_muzzleDshkDer != null && GodotObject.IsInstanceValid(_muzzleDshkDer))
			? _muzzleDshkDer.GlobalPosition
			: fallback;
	}

	private void DispararOneShot(string accion, float escalaTiempo)
	{
		if (_animTree == null || _muerto) return;
		_animTree.Set("parameters/action_sel/transition_request", accion);
		_animTree.Set("parameters/action_scale/scale", escalaTiempo);
		_animTree.Set("parameters/upper_oneshot/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
		_animTree.Set("parameters/upper_blend/blend_amount", 1.0f);
	}

	private void EvaluarAnimacionMelee(out Vector3 posOff, out Vector3 rotDegOff, out float torsoYawExtraDeg)
	{
		posOff = Vector3.Zero;
		rotDegOff = Vector3.Zero;
		torsoYawExtraDeg = 0.0f;
		if (_meleeSwingTimer <= 0.0f || _meleeSwingDur <= 0.001f || (_armaActual != 17 && _armaActual != 18)) return;

		float p = 1.0f - Mathf.Clamp(_meleeSwingTimer / _meleeSwingDur, 0.0f, 1.0f);
		// Fases fluidas: 0..0.24 preparación (windup), 0.24..0.58 golpe rápido (strike), 0.58..1.0 retorno a guardia
		Vector3 windPos, strikePos;
		Vector3 windRot, strikeRot;
		float windTorso, strikeTorso;

		if (!_meleeSwingEsPalanca)
		{
			// CUCHILLO TÁCTICO: combo de 3 golpes (tajo diagonal der->izq, revés izq->der, estocada frontal)
			if (_meleeSwingCombo == 0)
			{
				windPos = new Vector3(0.11f, 0.10f, 0.06f);
				windRot = new Vector3(24.0f, -26.0f, -28.0f);
				windTorso = -10.0f;
				strikePos = new Vector3(-0.34f, -0.06f, -0.14f);
				strikeRot = new Vector3(-56.0f, 54.0f, 70.0f);
				strikeTorso = 24.0f;
			}
			else if (_meleeSwingCombo == 1)
			{
				windPos = new Vector3(-0.26f, 0.02f, -0.05f);
				windRot = new Vector3(-22.0f, 46.0f, 66.0f);
				windTorso = 16.0f;
				strikePos = new Vector3(0.16f, 0.06f, -0.12f);
				strikeRot = new Vector3(-42.0f, -40.0f, -52.0f);
				strikeTorso = -20.0f;
			}
			else
			{
				windPos = new Vector3(0.04f, -0.05f, 0.10f);
				windRot = new Vector3(-62.0f, 8.0f, 16.0f);
				windTorso = -8.0f;
				strikePos = new Vector3(-0.08f, 0.03f, -0.22f);
				strikeRot = new Vector3(-82.0f, 12.0f, 34.0f);
				strikeTorso = 18.0f;
			}
		}
		else
		{
			// PALANCA CROWBAR: combo de 2 golpes pesados (martillazo diagonal superior y barrido cruzado industrial)
			if (_meleeSwingCombo == 0)
			{
				windPos = new Vector3(0.10f, 0.22f, 0.09f);
				windRot = new Vector3(42.0f, -18.0f, -22.0f);
				windTorso = -16.0f;
				strikePos = new Vector3(-0.32f, -0.16f, -0.16f);
				strikeRot = new Vector3(-92.0f, 44.0f, 56.0f);
				strikeTorso = 28.0f;
			}
			else
			{
				windPos = new Vector3(-0.26f, -0.03f, 0.04f);
				windRot = new Vector3(-28.0f, 50.0f, 72.0f);
				windTorso = 18.0f;
				strikePos = new Vector3(0.15f, 0.09f, -0.15f);
				strikeRot = new Vector3(-76.0f, -36.0f, -62.0f);
				strikeTorso = -24.0f;
			}
		}

		if (p < 0.24f)
		{
			float t = p / 0.24f;
			float e = t * t * (3.0f - 2.0f * t);
			posOff = Vector3.Zero.Lerp(windPos, e);
			rotDegOff = Vector3.Zero.Lerp(windRot, e);
			torsoYawExtraDeg = Mathf.Lerp(0.0f, windTorso, e);
		}
		else if (p < 0.56f)
		{
			float t = (p - 0.24f) / 0.32f;
			// Curva explosiva de impacto (acelera rápido hacia el pico del tajo/golpe)
			float e = 1.0f - Mathf.Pow(1.0f - t, 3.0f);
			posOff = windPos.Lerp(strikePos, e);
			rotDegOff = windRot.Lerp(strikeRot, e);
			torsoYawExtraDeg = Mathf.Lerp(windTorso, strikeTorso, e);
		}
		else
		{
			float t = (p - 0.56f) / 0.44f;
			float e = t * t * (3.0f - 2.0f * t);
			posOff = strikePos.Lerp(Vector3.Zero, e);
			rotDegOff = strikeRot.Lerp(Vector3.Zero, e);
			torsoYawExtraDeg = Mathf.Lerp(strikeTorso, 0.0f, e);
		}
	}

	private void ActualizarAimPivotTransform(Vector3 extraLocalOffset = default)
	{
		if (_aimPivot == null || !GodotObject.IsInstanceValid(_aimPivot)) return;
		var def = ArmaRigs[_armaActual];
		float pitch = _modoPreview ? 0.0f : (EnProne ? Mathf.Clamp(_aimPitchRad, Mathf.DegToRad(-20.0f), Mathf.DegToRad(28.0f)) : (_aimPitchRad + _recoilPitch));
		float yawConv = 0.0f;
		float pivY = EnProne
			? Mathf.Clamp(_liveAimPivotY + 0.06f, 0.24f, 0.52f)
			: ((EnPrimeraPersona && !_modoPreview) ? _shoulderHeight : _liveAimPivotY);
		float pivZ = EnProne
			? (_liveAimPivotZ - (EnPrimeraPersona && !_modoPreview ? 0.14f : 0.06f))
			: ((EnPrimeraPersona && !_modoPreview) ? 0.0f : _liveAimPivotZ);
		if (!EnPrimeraPersona && !_modoPreview && _tieneObjetivoMiraMundo && !ModoCasual && !ModoKungFu && !_enMoto && _armaActual != 14)
		{
			Vector3 targetLocal = ToLocal(_objetivoMiraMundo);
			float offX = (def.EsDual || _armaActual == 7) ? 0.0f : def.Pos.X;
			Vector3 refLocal = new Vector3(offX, pivY + def.Pos.Y * 0.5f, pivZ);
			Vector3 delta = targetLocal - refLocal;
			if (delta.LengthSquared() > 4.0f && -delta.Z > 1.2f)
			{
				yawConv = Mathf.Clamp(Mathf.Atan2(-delta.X, -delta.Z), Mathf.DegToRad(-24.0f), Mathf.DegToRad(24.0f));
				float horiz = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
				float pitchTarget = Mathf.Atan2(delta.Y, Mathf.Max(0.25f, horiz));
				pitch = Mathf.Clamp(pitchTarget, _aimPitchRad - Mathf.DegToRad(14.0f), _aimPitchRad + Mathf.DegToRad(14.0f)) + (EnProne ? 0.0f : _recoilPitch);
				if (EnProne) pitch = Mathf.Clamp(pitch, Mathf.DegToRad(-20.0f), Mathf.DegToRad(28.0f));
			}
		}
		if (_armaActual == 7) pitch += _efectosArmas.TwinDshkReloadPitchRad;
		_aimPivot.Position = new Vector3(0.0f, pivY, pivZ + _recoilBackZ);
		_aimPivot.Rotation = new Vector3(pitch, yawConv, 0.0f);
		Vector3 off1p = (EnPrimeraPersona && !_modoPreview) ? def.Offset1P : Vector3.Zero;
		if ((_armaActual == 1 && _propDualDeagleIzq != null) || (_armaActual == 2 && _propDualSmgIzq != null))
		{
			AplicarTransformAkimboEstiloOss(def, off1p, extraLocalOffset);
		}
		else if (_propsArma[_armaActual] != null)
		{
			EvaluarAnimacionMelee(out Vector3 meleePos, out Vector3 meleeRotDeg, out _);
			// Escala el arco de movimiento melee según el alcance real de brazo de cada avatar (avatar_01..07)
			float reachScale = Mathf.Clamp(_armReach / 0.48f, 0.86f, 1.08f);
			_propsArma[_armaActual].Position = def.Pos + off1p + extraLocalOffset + meleePos * reachScale;
			_propsArma[_armaActual].RotationDegrees = def.RotDeg + meleeRotDeg;
			// En 1ªP la Motosierra [6] se luce mucho más grande e imponente (gran motosierra demente!)
			float escArma = (_armaActual == 6 && EnPrimeraPersona && !_modoPreview) ? 1.52f : def.Escala;
			_propsArma[_armaActual].Scale = Vector3.One * escArma;
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		bool cambioVis = false;
		if (_timerOcultarMano > 0.0f)
		{
			_timerOcultarMano -= dt;
			if (_timerOcultarMano <= 0.0f) cambioVis = true;
		}
		if (_timerPlantarSuelo > 0.0f)
		{
			_timerPlantarSuelo = Mathf.Max(0.0f, _timerPlantarSuelo - dt);
			if (_timerPlantarSuelo <= 0.0f) cambioVis = true;
		}
		if (_timerPlantarPared > 0.0f)
		{
			_timerPlantarPared = Mathf.Max(0.0f, _timerPlantarPared - dt);
			if (_timerPlantarPared <= 0.0f) cambioVis = true;
		}
		if (_timerLanzarGranada > 0.0f)
		{
			_timerLanzarGranada = Mathf.Max(0.0f, _timerLanzarGranada - dt);
			if (_timerLanzarGranada <= 0.0f) cambioVis = true;
		}
		if (_timerDetonar > 0.0f) _timerDetonar = Mathf.Max(0.0f, _timerDetonar - dt);
		if (_timerSitEnter > 0.0f) _timerSitEnter = Mathf.Max(0.0f, _timerSitEnter - dt);
		if (_timerSitExit > 0.0f) _timerSitExit = Mathf.Max(0.0f, _timerSitExit - dt);
		if (_timerProneEnter > 0.0f) _timerProneEnter = Mathf.Max(0.0f, _timerProneEnter - dt);
		if (_timerProneExit > 0.0f) _timerProneExit = Mathf.Max(0.0f, _timerProneExit - dt);
		if (_timerClimb1m > 0.0f)
		{
			_timerClimb1m = Mathf.Max(0.0f, _timerClimb1m - dt);
			if (_timerClimb1m <= 0.0f) cambioVis = true;
		}
		if (_timerLand > 0.0f) _timerLand = Mathf.Max(0.0f, _timerLand - dt);
		if (_timerLandBloqueo > 0.0f) _timerLandBloqueo = Mathf.Max(0.0f, _timerLandBloqueo - dt);
		if (_timerKfAccion > 0.0f)
		{
			bool prevEnMano = KatanaDebeEstarEnMano();
			_timerKfAccion = Mathf.Max(0.0f, _timerKfAccion - dt);
			if (_timerKfAccion <= 0.0f)
			{
				if (!string.IsNullOrEmpty(_kfColaAnim))
				{
					string sig = _kfColaAnim;
					float sigDur = _kfColaDur;
					float sigScale = _kfColaScale;
					bool sigInt = _kfColaInterrumpible;
					_kfColaAnim = "";
					ReproducirAccionKungFu(sig, sigDur, sigScale, sigInt);
				}
				else
				{
					_kfAccionActual = "";
					_kfEstadoTransActual = "";
					_kfAccionInterrumpible = false;
					cambioVis = true;
				}
			}
			else if (KatanaDebeEstarEnMano() != prevEnMano) cambioVis = true;
		}
		// Rotación orgánica de las 5 guardias quietas con katana (kf_katana_idle + kat_idle_1..4)
		if (ModoKungFu && ModoKatanaFight && _estadoAnimActual == "kf_katana_idle" && _nodeKatIdleDyn != null)
		{
			_katIdleCycleTimer -= dt;
			if (_katIdleCycleTimer <= 0.0f)
			{
				string[] idlesKat = { "kf_katana_idle", "kat_idle_1", "kat_idle_2", "kat_idle_3", "kat_idle_4" };
				_katIdleVariant = (_katIdleVariant + 1) % idlesKat.Length;
				var libI = AvatarCatalog.ObtenerAnimLibraryCompartida();
				string cand = idlesKat[_katIdleVariant];
				if (libI != null && libI.HasAnimation(cand))
				{
					_nodeKatIdleDyn.Animation = cand;
				}
				_katIdleCycleTimer = _katIdleVariant == 0 ? 4.2f : 6.2f;
			}
		}
		if (_katanaSlashVfxTimer > 0.0f)
		{
			_katanaSlashVfxTimer = Mathf.Max(0.0f, _katanaSlashVfxTimer - dt);
			if (_katanaSlashVfx != null && GodotObject.IsInstanceValid(_katanaSlashVfx))
			{
				bool visSlash = _katanaSlashVfxTimer > 0.0f && KatanaDebeEstarEnMano();
				_katanaSlashVfx.Visible = visSlash;
				if (visSlash && _katanaSlashMat != null)
				{
					float u = Mathf.Clamp(_katanaSlashVfxTimer / Mathf.Max(0.01f, _katanaSlashVfxDur), 0.0f, 1.0f);
					float alpha = Mathf.Sin(u * Mathf.Pi) * 0.78f;
					_katanaSlashMat.AlbedoColor = new Color(0.24f, 1.0f, 0.58f, alpha);
					_katanaSlashVfx.Scale = new Vector3(1.0f, 1.0f, Mathf.Lerp(0.45f, 1.55f, Mathf.Sin(u * Mathf.Pi)));
				}
			}
		}
		if (cambioVis) ActualizarVisibilidadArmas();

		_recoilBackZ = Mathf.MoveToward(_recoilBackZ, 0.0f, dt * 0.45f);
		_recoilPitch = Mathf.MoveToward(_recoilPitch, 0.0f, dt * 0.35f);
		_recoilDualDerZ = Mathf.MoveToward(_recoilDualDerZ, 0.0f, dt * 0.55f);
		_recoilDualIzqZ = Mathf.MoveToward(_recoilDualIzqZ, 0.0f, dt * 0.55f);
		float akimboDecay = EnPrimeraPersona ? 9.5f : 8.2f; // Velocidad exacta de recuperación de o_s_s
		_akimboRecoilR = Mathf.MoveToward(_akimboRecoilR, 0.0f, dt * akimboDecay);
		_akimboRecoilL = Mathf.MoveToward(_akimboRecoilL, 0.0f, dt * akimboDecay);
		_akimboIdleTime += dt * 2.1f;
		if (_akimboReloadTimer > 0.0f)
		{
			_akimboReloadTimer = Mathf.Max(0.0f, _akimboReloadTimer - dt);
		}
		ActualizarPiezasMecanicasAkimbo();
		if (_meleeSwingTimer > 0.0f) _meleeSwingTimer = Mathf.Max(0.0f, _meleeSwingTimer - dt);

		ActualizarAimPivotTransform();

		if (_flashTimer > 0.0f)
		{
			_flashTimer = Mathf.Max(0.0f, _flashTimer - dt);
			bool vis = _flashTimer > 0.0f && Visible && !ModoCasual && !_ocultarArmaPorDistancia && !_enMoto;
			if (_armaActual == 7)
			{
				ObtenerPosicionesBocasTwinDshk(out Vector3 bIzq, out Vector3 bDer);
				if (_flashBocaAvatar != null && GodotObject.IsInstanceValid(_flashBocaAvatar))
				{
					_flashBocaAvatar.Visible = vis;
					if (vis) _flashBocaAvatar.GlobalPosition = bIzq;
				}
				if (_flashBocaAvatar2 != null && GodotObject.IsInstanceValid(_flashBocaAvatar2))
				{
					_flashBocaAvatar2.Visible = vis;
					if (vis) _flashBocaAvatar2.GlobalPosition = bDer;
				}
			}
			else
			{
				if (_flashBocaAvatar != null && GodotObject.IsInstanceValid(_flashBocaAvatar))
				{
					_flashBocaAvatar.Visible = vis;
					if (vis) _flashBocaAvatar.GlobalPosition = ObtenerPosicionBocaCanon(usarUltimoDisparado: true);
				}
				if (_flashBocaAvatar2 != null && GodotObject.IsInstanceValid(_flashBocaAvatar2) && _flashBocaAvatar2.Visible)
				{
					_flashBocaAvatar2.Visible = false;
				}
			}
		}
		else
		{
			if (_flashBocaAvatar != null && GodotObject.IsInstanceValid(_flashBocaAvatar) && _flashBocaAvatar.Visible)
			{
				_flashBocaAvatar.Visible = false;
			}
			if (_flashBocaAvatar2 != null && GodotObject.IsInstanceValid(_flashBocaAvatar2) && _flashBocaAvatar2.Visible)
			{
				_flashBocaAvatar2.Visible = false;
			}
		}

		if (_minigunSpinSpeed > 0.05f)
		{
			if (_minigunBarrels != null && GodotObject.IsInstanceValid(_minigunBarrels))
			{
				_minigunBarrels.RotateZ(-_minigunSpinSpeed * dt);
			}
			_minigunSpinSpeed = Mathf.MoveToward(_minigunSpinSpeed, 0.0f, dt * 65.0f);
		}

		bool armaVisEfectos = Visible && !ModoCasual && !ModoKungFu && !_ocultarArmaPorDistancia && !_enMoto && !_enVehiculo && !_muerto;
		_efectosArmas.Actualizar(dt, _armaActual, armaVisEfectos, EnPrimeraPersona, ObtenerPosBocaParaHumo);

		// Animación mecánica real del Revólver .44 (tambor giratorio 60°, martillo, gatillo y basculado al recargar)
		if (_armaActual == 16 || _revolverShotAnim > 0.0f || _revolverReloadTimer > 0.0f)
		{
			if (Mathf.Abs(_revolverChamberTarget - _revolverChamberAngle) > 0.001f)
			{
				_revolverChamberAngle = Mathf.Lerp(_revolverChamberAngle, _revolverChamberTarget, Mathf.Clamp(dt * 24.0f, 0.0f, 1.0f));
				if (_revolverChamber != null && GodotObject.IsInstanceValid(_revolverChamber))
				{
					_revolverChamber.Rotation = new Vector3(0.0f, 0.0f, _revolverChamberAngle);
				}
			}
			if (_revolverShotAnim > 0.0f)
			{
				_revolverShotAnim = Mathf.Max(0.0f, _revolverShotAnim - dt * 6.5f);
				float sCurve = Mathf.Sin(_revolverShotAnim * Mathf.Pi);
				if (_revolverHammer != null && GodotObject.IsInstanceValid(_revolverHammer))
				{
					_revolverHammer.Rotation = new Vector3(-0.78f * sCurve, 0.0f, 0.0f);
				}
				if (_revolverTrigger != null && GodotObject.IsInstanceValid(_revolverTrigger))
				{
					_revolverTrigger.Rotation = new Vector3(-0.42f * sCurve, 0.0f, 0.0f);
				}
			}
			if (_revolverReloadTimer > 0.0f)
			{
				_revolverReloadTimer = Mathf.Max(0.0f, _revolverReloadTimer - dt);
				float openT = _revolverReloadTimer > 1.10f
					? (1.35f - _revolverReloadTimer) / 0.25f
					: (_revolverReloadTimer < 0.25f ? _revolverReloadTimer / 0.25f : 1.0f);
				if (_revolverUnloader != null && GodotObject.IsInstanceValid(_revolverUnloader))
				{
					_revolverUnloader.Rotation = new Vector3(0.0f, 0.0f, -1.35f * Mathf.Clamp(openT, 0.0f, 1.0f));
				}
			}
		}

		if (AnimacionCongelada)
		{
			ActualizarAimPivotTransform();
			if (_animTree != null && GodotObject.IsInstanceValid(_animTree))
			{
				_animTree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
				_animTree.Advance(0.0);
			}
			return;
		}

		if (_animTree != null && _lodIntervalFrames > 1)
		{
			_lodAccumDt += dt;
			_lodCounter++;
			if (_lodCounter >= _lodIntervalFrames)
			{
				_lodCounter = 0;
				_animTree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
				_animTree.Advance(_lodAccumDt);
				_lodAccumDt = 0.0f;
			}
		}
		else if (_animTree != null && _animTree.CallbackModeProcess != AnimationMixer.AnimationCallbackModeProcess.Idle)
		{
			_animTree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Idle;
			_lodAccumDt = 0.0f;
		}
	}

	private void AlActualizarEsqueleto()
	{
		if (_skeleton == null || !IsInsideTree()) return;

		bool ocultarCabeza = EnPrimeraPersona && !_modoPreview && !_muerto;
		Vector3 escalaCabeza = ocultarCabeza ? new Vector3(0.001f, 0.001f, 0.001f) : Vector3.One;

		if (_muerto)
		{
			if (_boneNeckIdx >= 0) _skeleton.SetBonePoseScale(_boneNeckIdx, escalaCabeza);
			if (_boneHeadIdx >= 0) _skeleton.SetBonePoseScale(_boneHeadIdx, escalaCabeza);
			return;
		}

		// 1. Modo Moto: piloto sentado SOBRE el sillín negro (sin enterrarse en el tanque) con alcance
		// biomecánico cerrado a los puños del manubrio (0.00 cm error para los 7 avatares en PC y móvil)
		if (_enMoto)
		{
			_skeleton.ResetBonePoses();
			if (_boneNeckIdx >= 0) _skeleton.SetBonePoseScale(_boneNeckIdx, escalaCabeza);
			if (_boneHeadIdx >= 0) _skeleton.SetBonePoseScale(_boneHeadIdx, escalaCabeza);

			Vector3 motoFwd = -GlobalTransform.Basis.Z;
			Vector3 motoRight = GlobalTransform.Basis.X;
			Vector3 fingerM = (motoFwd * 0.88f + Vector3.Down * 0.47f).Normalized();

			bool tieneGripsM = _motoGripIzq != null && GodotObject.IsInstanceValid(_motoGripIzq)
							&& _motoGripDer != null && GodotObject.IsInstanceValid(_motoGripDer);
			if (tieneGripsM)
			{
				// Cadera anclada sobre el sillín (maxHipsFwd=0.06m y maxHipsDown=0.015m impiden atravesar el tanque o hundirse)
				AjustarTorsoYHipsParaAlcanceManubrio(
					_motoGripIzq.GlobalPosition, _motoGripDer.GlobalPosition,
					fingerM, fingerM, palmOffset: 0.048f,
					baseHipsOffSkel: Vector3.Zero,
					baseSpineDeg: 18.0f, baseChestDeg: 16.0f, baseUpperChestDeg: 12.0f,
					maxExtraPitchDeg: 34.0f, maxHipsFwd: 0.06f, maxHipsDown: 0.015f);
			}
			else
			{
				RotarHuesoDesdeRest(_boneSpineIdx, Vector3.Right, Mathf.DegToRad(18.0f));
				RotarHuesoDesdeRest(_boneChestIdx, Vector3.Right, Mathf.DegToRad(16.0f));
				RotarHuesoDesdeRest(_boneUpperChestIdx, Vector3.Right, Mathf.DegToRad(12.0f));
				RotarHuesoDesdeRest(_boneNeckIdx, Vector3.Right, Mathf.DegToRad(-22.0f));
				RotarHuesoDesdeRest(_boneHeadIdx, Vector3.Right, Mathf.DegToRad(-18.0f));
			}

			Vector3 targetFootIzq = (_motoFootpegIzq != null && GodotObject.IsInstanceValid(_motoFootpegIzq))
				? _motoFootpegIzq.GlobalPosition
				: GlobalTransform * new Vector3(-0.245f, 0.34f, 0.09f);
			Vector3 targetFootDer = (_motoFootpegDer != null && GodotObject.IsInstanceValid(_motoFootpegDer))
				? _motoFootpegDer.GlobalPosition
				: GlobalTransform * new Vector3(0.245f, 0.34f, 0.09f);

			// Rodillas ligeramente abiertas abrazando el EXTERIOR del tanque/carenado y pies apoyados sobre los estribos
			ResolverIkPierna(_boneHipsIdx, _boneLeftUpperLegIdx, _boneLeftLowerLegIdx, _boneLeftFootIdx,
				targetFootIzq, (motoFwd * 0.76f - motoRight * 0.58f + Vector3.Up * 0.28f).Normalized(),
				(motoFwd - motoRight * 0.12f + Vector3.Down * 0.14f).Normalized());
			ResolverIkPierna(_boneHipsIdx, _boneRightUpperLegIdx, _boneRightLowerLegIdx, _boneRightFootIdx,
				targetFootDer, (motoFwd * 0.76f + motoRight * 0.58f + Vector3.Up * 0.28f).Normalized(),
				(motoFwd + motoRight * 0.12f + Vector3.Down * 0.14f).Normalized());

			if (_motoGripIzq != null && GodotObject.IsInstanceValid(_motoGripIzq))
			{
				Vector3 palmL = Vector3.Down;
				Vector3 poleL = (-motoRight * 0.72f + Vector3.Down * 0.55f - motoFwd * 0.42f).Normalized();
				ResolverIkBrazo(_boneLeftShoulderIdx, _boneLeftUpperArmIdx, _boneLeftLowerArmIdx, _boneLeftHandIdx,
					_motoGripIzq.GlobalPosition, fingerM, palmL, poleL, 0.048f, false);
				AplicarCierreDedos(_dedosIzq, _pulgarIzq, 80.0f, false, false);
			}
			if (_motoGripDer != null && GodotObject.IsInstanceValid(_motoGripDer))
			{
				Vector3 palmR = Vector3.Down;
				Vector3 poleR = (motoRight * 0.72f + Vector3.Down * 0.55f - motoFwd * 0.42f).Normalized();
				ResolverIkBrazo(_boneRightShoulderIdx, _boneRightUpperArmIdx, _boneRightLowerArmIdx, _boneRightHandIdx,
					_motoGripDer.GlobalPosition, fingerM, palmR, poleR, 0.048f, true);
				AplicarCierreDedos(_dedosDer, _pulgarDer, 80.0f, true, false);
			}
			return;
		}

		// 2. Ocultar ÚNICAMENTE cuello y cabeza en 1ª persona (brazos, manos y torso permanecen visibles)
		if (_boneNeckIdx >= 0) _skeleton.SetBonePoseScale(_boneNeckIdx, escalaCabeza);
		if (_boneHeadIdx >= 0) _skeleton.SetBonePoseScale(_boneHeadIdx, escalaCabeza);

		if (_enVehiculo) return;

		// 3. Inclinación natural de cintura para arriba (en Modo Casual 3P / Prone no doblar columna para evitar joroba)
		bool enAccion = EnAccionAnimadaMano();
		bool usandoAnclaAdsTemprano = EnPrimeraPersona && !_modoPreview && _ocultarArmaPorAds && _anclaArmaAds != null && GodotObject.IsInstanceValid(_anclaArmaAds);
		if (!_modoPreview && !enAccion && !EnAccionParkour && Mathf.Abs(_aimPitchRad) >= 0.008f)
		{
			bool soloCuelloCabeza = EnProne || (ModoCasual && !EnPrimeraPersona);
			float maxPitchProne = EnProne ? Mathf.Clamp(_aimPitchRad, Mathf.DegToRad(-20.0f), Mathf.DegToRad(28.0f)) : _aimPitchRad;
			float factorPitch = _enAsiento ? 0.55f : (EnPrimeraPersona ? (usandoAnclaAdsTemprano ? 0.80f : 0.55f) : (soloCuelloCabeza ? 0.65f : 1.0f));
			float pTotal = maxPitchProne * factorPitch;
			void AplicarPitchHueso(int boneIdx, float peso)
			{
				if (boneIdx < 0 || Mathf.Abs(peso) < 0.001f) return;
				var q = _skeleton.GetBonePoseRotation(boneIdx);
				_skeleton.SetBonePoseRotation(boneIdx, q * new Quaternion(Vector3.Right, -pTotal * peso));
				_skeleton.ForceUpdateBoneChildTransform(boneIdx);
			}
			if (!soloCuelloCabeza)
			{
				AplicarPitchHueso(_boneSpineIdx, _enAsiento ? 0.14f : 0.22f);
				AplicarPitchHueso(_boneChestIdx, _enAsiento ? 0.18f : 0.26f);
				AplicarPitchHueso(_boneUpperChestIdx, _enAsiento ? 0.18f : 0.22f);
			}
			AplicarPitchHueso(_boneNeckIdx, soloCuelloCabeza ? 0.24f : 0.14f);
			AplicarPitchHueso(_boneHeadIdx, soloCuelloCabeza ? 0.36f : 0.16f);
		}

		if (_enAsiento) return;

		// Durante plantar C-4 o lanzar granada, la animación del esqueleto controla libremente los brazos
		if (enAccion)
		{
			if ((_armaActual == 11 || _armaActual == 12 || _armaActual == 13) && _timerOcultarMano <= 0.0f)
			{
				AplicarCierreDedos(_dedosDer, _pulgarDer, 64.0f, true, false);
			}
			return;
		}

		// En Modo Casual, ClimbUp 1m, Parkour, transición Crawl Enter/Exit o Kung Fu el avatar actúa sin IK de rifle (en Katana cerramos firme el puño derecho sobre la empuñadura)
		if (EnAccionParkour)
		{
			if (KatanaDebeEstarEnMano())
			{
				AplicarCierreDedos(_dedosDer, _pulgarDer, 86.0f, true, false);
			}
			return;
		}
		if (_timerClimb1m > 0.0f || _timerProneEnter > 0.0f || _timerProneExit > 0.0f) return;
		if (ModoCasual || ModoKungFu || EnAccionKungFu || BloqueandoKungFu)
		{
			if (KatanaDebeEstarEnMano())
			{
				AplicarCierreDedos(_dedosDer, _pulgarDer, 86.0f, true, false);
			}
			return;
		}

		// 4. Giro táctico de torso (bladed stance) para rifles/lanzadores + torsión dinámica en tajos/golpes melee (omitir en Prone; suavizar en ADS 1P)
		var def = ArmaRigs[_armaActual];
		bool usandoAnclaAds = EnPrimeraPersona && !_modoPreview && _ocultarArmaPorAds && _anclaArmaAds != null && GodotObject.IsInstanceValid(_anclaArmaAds);
		EvaluarAnimacionMelee(out _, out _, out float torsoMeleeExtraDeg);
		float bladeTotalDeg = EnProne ? 0.0f : ((usandoAnclaAds ? def.TorsoBladeDeg * 0.35f : def.TorsoBladeDeg) + torsoMeleeExtraDeg);
		if (!EnProne && def.EsDual && !EnPrimeraPersona)
		{
			// Torsión táctica alternada de torso estilo o_s_s al disparar Akimbo en 3ª persona
			float krT = Mathf.Pow(_akimboRecoilR, 0.62f);
			float klT = Mathf.Pow(_akimboRecoilL, 0.62f);
			bladeTotalDeg += (-krT + klT) * 5.8f;
		}
		if (Mathf.Abs(bladeTotalDeg) > 0.1f)
		{
			float bladeRad = Mathf.DegToRad(bladeTotalDeg);
			if (_boneChestIdx >= 0)
			{
				var q = _skeleton.GetBonePoseRotation(_boneChestIdx);
				_skeleton.SetBonePoseRotation(_boneChestIdx, q * new Quaternion(Vector3.Up, -bladeRad * 0.55f));
				_skeleton.ForceUpdateBoneChildTransform(_boneChestIdx);
			}
			if (_boneUpperChestIdx >= 0)
			{
				var q = _skeleton.GetBonePoseRotation(_boneUpperChestIdx);
				_skeleton.SetBonePoseRotation(_boneUpperChestIdx, q * new Quaternion(Vector3.Up, -bladeRad * 0.45f));
				_skeleton.ForceUpdateBoneChildTransform(_boneUpperChestIdx);
			}
			if (_boneNeckIdx >= 0)
			{
				var q = _skeleton.GetBonePoseRotation(_boneNeckIdx);
				_skeleton.SetBonePoseRotation(_boneNeckIdx, q * new Quaternion(Vector3.Up, bladeRad * 0.45f));
				_skeleton.ForceUpdateBoneChildTransform(_boneNeckIdx);
			}
			if (_boneHeadIdx >= 0)
			{
				var q = _skeleton.GetBonePoseRotation(_boneHeadIdx);
				_skeleton.SetBonePoseRotation(_boneHeadIdx, q * new Quaternion(Vector3.Up, bladeRad * 0.55f));
				_skeleton.ForceUpdateBoneChildTransform(_boneHeadIdx);
			}
		}

		// 5. Seguir en vivo la altura y avance real de los hombros del avatar en 3ª persona (y también en 1P cuando está en Prone)
		if ((EnProne || !EnPrimeraPersona || _modoPreview) && _boneLeftUpperArmIdx >= 0 && _boneRightUpperArmIdx >= 0)
		{
			Transform3D invRig = GlobalTransform.AffineInverse();
			Vector3 shL = invRig * (_skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin);
			Vector3 shR = invRig * (_skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin);
			Vector3 shMid = 0.5f * (shL + shR);
			if (EnProne)
			{
				_liveAimPivotY = Mathf.Clamp(shMid.Y, 0.14f, 0.56f);
				_liveAimPivotZ = Mathf.Clamp(shMid.Z, -0.35f, 0.45f);
			}
			else
			{
				_liveAimPivotY = Mathf.Clamp(shMid.Y, _shoulderHeight - 0.42f, _shoulderHeight + 0.38f);
				_liveAimPivotZ = Mathf.Clamp(shMid.Z, -0.26f, 0.16f);
			}
		}
		else
		{
			_liveAimPivotY = _shoulderHeight;
			_liveAimPivotZ = 0.0f;
		}

		// Posicionar arma en AimPivot con ajuste automático de alcance para cualquier avatar (avatar_01..07)
		// Si estamos en ADS 1ªP, las manos del avatar siguen directamente el modelo ADS de la cámara (cero manos flotando vacías!)
		ActualizarAimPivotTransform();
		Node3D modDer = usandoAnclaAds ? _anclaArmaAds : _propsArma[_armaActual];
		if (modDer == null || !GodotObject.IsInstanceValid(modDer)) return;

		if (!usandoAnclaAds)
		{
			float maxReachSeguro = _armReach * 0.94f;
			float shiftZ = 0.0f;
			if (def.UsaIkDer && _boneRightUpperArmIdx >= 0)
			{
				Vector3 shRW = _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin;
				Vector3 gRW = modDer.GlobalTransform * def.GripR;
				float distR = shRW.DistanceTo(gRW);
				if (distR > maxReachSeguro) shiftZ = Mathf.Max(shiftZ, distR - maxReachSeguro);
			}
			if (def.UsaIkIzq && !def.EsDual && _boneLeftUpperArmIdx >= 0)
			{
				Vector3 shLW = _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin;
				Vector3 gLW = modDer.GlobalTransform * def.GripL;
				float distL = shLW.DistanceTo(gLW);
				if (distL > maxReachSeguro) shiftZ = Mathf.Max(shiftZ, distL - maxReachSeguro);
			}
			if (shiftZ > 0.002f)
			{
				float maxShift = _armaActual == 3
					? (EnProne ? 0.18f : 0.035f)
					: (EnProne ? 0.32f : 0.18f);
				ActualizarAimPivotTransform(new Vector3(0.0f, 0.0f, Mathf.Min(shiftZ, maxShift)));
			}
		}

		if (_aimPivot == null || !GodotObject.IsInstanceValid(_aimPivot)) return;
		// 6. Resolver IK de ambos brazos sobre los agarres reales (GripR / GripL) del arma activa
		Transform3D xfDer = modDer.GlobalTransform;
		Basis rigBasis = usandoAnclaAds ? xfDer.Basis.Orthonormalized() : _aimPivot.GlobalTransform.Basis;

		if (def.UsaIkDer)
		{
			Basis handRefBasis = def.HandSigueRotacionArma ? xfDer.Basis.Orthonormalized() : rigBasis;
			Vector3 targetDerW = xfDer * def.GripR;
			Vector3 fingerDerW = (handRefBasis * def.FingerDirR).Normalized();
			Vector3 palmDerW = (handRefBasis * def.PalmDirR).Normalized();
			Vector3 poleDerW = ((usandoAnclaAds ? rigBasis : GlobalTransform.Basis) * def.PoleR).Normalized();
			ResolverIkBrazo(_boneRightShoulderIdx, _boneRightUpperArmIdx, _boneRightLowerArmIdx, _boneRightHandIdx,
				targetDerW, fingerDerW, palmDerW, poleDerW, 0.052f, true);
			AplicarCierreDedos(_dedosDer, _pulgarDer, def.CurlDer, true, def.DedoIndiceGatillo);
		}

		if (def.UsaIkIzq)
		{
			Node3D modIzq = usandoAnclaAds && _anclaArmaAdsIzq != null && GodotObject.IsInstanceValid(_anclaArmaAdsIzq)
						  ? _anclaArmaAdsIzq
						  : (_armaActual == 1 && _propDualDeagleIzq != null ? _propDualDeagleIzq
						    : (_armaActual == 2 && _propDualSmgIzq != null ? _propDualSmgIzq : modDer));
			Transform3D xfIzq = modIzq.GlobalTransform;
			// En ADS 1ªP de M16A2, bajar ligeramente el agarre izquierdo por debajo del guardamano para que nunca tape el alza/huequito en ningún ángulo!
			Vector3 gripLLocal = (usandoAnclaAds && _armaActual == 0)
				? (def.GripL + new Vector3(-0.006f, -0.028f, -0.045f))
				: def.GripL;
			Basis handRefBasisL = def.HandSigueRotacionArma ? xfIzq.Basis.Orthonormalized() : rigBasis;
			Vector3 targetIzqW = xfIzq * gripLLocal;
			Vector3 fingerIzqW = (handRefBasisL * def.FingerDirL).Normalized();
			Vector3 palmIzqW = (handRefBasisL * def.PalmDirL).Normalized();
			Vector3 poleIzqW = ((usandoAnclaAds ? rigBasis : GlobalTransform.Basis) * def.PoleL).Normalized();
			ResolverIkBrazo(_boneLeftShoulderIdx, _boneLeftUpperArmIdx, _boneLeftLowerArmIdx, _boneLeftHandIdx,
				targetIzqW, fingerIzqW, palmIzqW, poleIzqW, 0.052f, false);
			AplicarCierreDedos(_dedosIzq, _pulgarIzq, def.CurlIzq, false, def.EsDual && def.DedoIndiceGatillo);
		}
		else if (_boneLeftUpperArmIdx >= 0 && (_armaActual == 17 || _armaActual == 18))
		{
			// Guardia natural / contrapeso del brazo izquierdo con Cuchillo o Palanca (evita pose fantasma de rifle en cualquier movimiento)
			Vector3 shLW = _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin;
			Vector3 fwdW = -GlobalTransform.Basis.Z;
			Vector3 rightW = GlobalTransform.Basis.X;
			float swingRetro = Mathf.Clamp(torsoMeleeExtraDeg / 30.0f, -0.8f, 1.0f);
			Vector3 targetGuard = shLW
				+ Vector3.Down * (_corriendoAnim ? 0.30f : 0.24f)
				+ fwdW * (0.20f - swingRetro * 0.12f)
				- rightW * (0.04f + swingRetro * 0.08f);
			Vector3 fingerGuard = (fwdW * 0.78f + rightW * 0.24f + Vector3.Down * 0.42f).Normalized();
			Vector3 poleGuard = (-rightW * 0.65f + Vector3.Down * 0.58f - fwdW * 0.48f).Normalized();
			ResolverIkBrazo(_boneLeftShoulderIdx, _boneLeftUpperArmIdx, _boneLeftLowerArmIdx, _boneLeftHandIdx,
				targetGuard, fingerGuard, rightW, poleGuard, 0.045f, false);
			AplicarCierreDedos(_dedosIzq, _pulgarIzq, 48.0f, false, false);
		}
	}

	private void RotarHuesoDesdeRest(int boneIdx, Vector3 axis, float rad)
	{
		if (_skeleton == null || boneIdx < 0) return;
		Quaternion restQ = _skeleton.GetBoneRest(boneIdx).Basis.GetRotationQuaternion();
		_skeleton.SetBonePoseRotation(boneIdx, restQ * new Quaternion(axis, rad));
		_skeleton.ForceUpdateBoneChildTransform(boneIdx);
	}

	/// <summary>
	/// Solver biomecánico en lazo cerrado para vehículos con manubrio (Moto y Monopatín):
	/// mide la distancia real hombro→puño de cada brazo para el avatar activo y ajusta dinámicamente
	/// inclinación del torso, ligero giro al cruzar, protracción escapular y desplazamiento de cadera
	/// hasta garantizar que ambas manos lleguen cómodamente al manubrio con codo natural (0 cm error).
	/// </summary>
	private void AjustarTorsoYHipsParaAlcanceManubrio(
		Vector3 gripLWorld, Vector3 gripRWorld,
		Vector3 fingerLWorld, Vector3 fingerRWorld,
		float palmOffset,
		Vector3 baseHipsOffSkel,
		float baseSpineDeg, float baseChestDeg, float baseUpperChestDeg,
		float maxExtraPitchDeg, float maxHipsFwd, float maxHipsDown)
	{
		if (_skeleton == null || _boneLeftUpperArmIdx < 0 || _boneRightUpperArmIdx < 0 ||
			_boneLeftLowerArmIdx < 0 || _boneRightLowerArmIdx < 0 ||
			_boneLeftHandIdx < 0 || _boneRightHandIdx < 0)
		{
			return;
		}

		Transform3D skelInv = _skeleton.GlobalTransform.AffineInverse();
		Vector3 fingerLSkel = (skelInv.Basis * fingerLWorld).Normalized();
		Vector3 fingerRSkel = (skelInv.Basis * fingerRWorld).Normalized();
		Vector3 wristL = (skelInv * gripLWorld) - fingerLSkel * palmOffset;
		Vector3 wristR = (skelInv * gripRWorld) - fingerRSkel * palmOffset;

		float armL = _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin.DistanceTo(_skeleton.GetBoneGlobalPose(_boneLeftLowerArmIdx).Origin)
				   + _skeleton.GetBoneGlobalPose(_boneLeftLowerArmIdx).Origin.DistanceTo(_skeleton.GetBoneGlobalPose(_boneLeftHandIdx).Origin);
		float armR = _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin.DistanceTo(_skeleton.GetBoneGlobalPose(_boneRightLowerArmIdx).Origin)
				   + _skeleton.GetBoneGlobalPose(_boneRightLowerArmIdx).Origin.DistanceTo(_skeleton.GetBoneGlobalPose(_boneRightHandIdx).Origin);

		float safeL = Mathf.Max(0.20f, armL * 0.90f);
		float safeR = Mathf.Max(0.20f, armR * 0.90f);

		Vector3 hipsRest = _boneHipsIdx >= 0 ? _skeleton.GetBoneRest(_boneHipsIdx).Origin : Vector3.Zero;
		// En espacio del esqueleto Mixamo (+Z = frente, +X = izquierda): rotar en +Y avanza el hombro derecho (-X -> +Z)
		float yawTorsoDeg = Mathf.Clamp((wristR.Z - wristL.Z) * 58.0f, -16.0f, 16.0f);

		void AplicarPostura(Vector3 hipsOff, float extraPitchDeg, float protractDeg)
		{
			if (_boneHipsIdx >= 0)
			{
				_skeleton.SetBonePosePosition(_boneHipsIdx, hipsRest + hipsOff);
				_skeleton.ForceUpdateBoneChildTransform(_boneHipsIdx);
			}

			float sp = baseSpineDeg + extraPitchDeg * 0.38f;
			float ch = baseChestDeg + extraPitchDeg * 0.34f;
			float uc = baseUpperChestDeg + extraPitchDeg * 0.28f;
			float totalPitch = sp + ch + uc;

			RotarHuesoDesdeRest(_boneSpineIdx, Vector3.Right, Mathf.DegToRad(sp));
			if (_boneChestIdx >= 0)
			{
				Quaternion restQ = _skeleton.GetBoneRest(_boneChestIdx).Basis.GetRotationQuaternion();
				Quaternion q = restQ * new Quaternion(Vector3.Right, Mathf.DegToRad(ch)) * new Quaternion(Vector3.Up, Mathf.DegToRad(yawTorsoDeg * 0.55f));
				_skeleton.SetBonePoseRotation(_boneChestIdx, q);
				_skeleton.ForceUpdateBoneChildTransform(_boneChestIdx);
			}
			if (_boneUpperChestIdx >= 0)
			{
				Quaternion restQ = _skeleton.GetBoneRest(_boneUpperChestIdx).Basis.GetRotationQuaternion();
				Quaternion q = restQ * new Quaternion(Vector3.Right, Mathf.DegToRad(uc)) * new Quaternion(Vector3.Up, Mathf.DegToRad(yawTorsoDeg * 0.45f));
				_skeleton.SetBonePoseRotation(_boneUpperChestIdx, q);
				_skeleton.ForceUpdateBoneChildTransform(_boneUpperChestIdx);
			}

			// Protracción escapular realista (avanza ambos hombros hacia el manubrio)
			if (_boneLeftShoulderIdx >= 0)
			{
				Vector3 shRestPos = _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin;
				Quaternion rL = _skeleton.GetBoneRest(_boneLeftShoulderIdx).Basis.GetRotationQuaternion();
				float radP = Mathf.DegToRad(protractDeg);
				// Probar sentido que acerca LeftUpperArm a wristL
				_skeleton.SetBonePoseRotation(_boneLeftShoulderIdx, rL * new Quaternion(Vector3.Up, radP));
				_skeleton.ForceUpdateBoneChildTransform(_boneLeftShoulderIdx);
				float dPos = _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin.DistanceSquaredTo(wristL);
				_skeleton.SetBonePoseRotation(_boneLeftShoulderIdx, rL * new Quaternion(Vector3.Up, -radP));
				_skeleton.ForceUpdateBoneChildTransform(_boneLeftShoulderIdx);
				float dNeg = _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin.DistanceSquaredTo(wristL);
				if (dPos < dNeg)
				{
					_skeleton.SetBonePoseRotation(_boneLeftShoulderIdx, rL * new Quaternion(Vector3.Up, radP));
					_skeleton.ForceUpdateBoneChildTransform(_boneLeftShoulderIdx);
				}
			}
			if (_boneRightShoulderIdx >= 0)
			{
				Quaternion rR = _skeleton.GetBoneRest(_boneRightShoulderIdx).Basis.GetRotationQuaternion();
				float radP = Mathf.DegToRad(protractDeg);
				_skeleton.SetBonePoseRotation(_boneRightShoulderIdx, rR * new Quaternion(Vector3.Up, radP));
				_skeleton.ForceUpdateBoneChildTransform(_boneRightShoulderIdx);
				float dPos = _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin.DistanceSquaredTo(wristR);
				_skeleton.SetBonePoseRotation(_boneRightShoulderIdx, rR * new Quaternion(Vector3.Up, -radP));
				_skeleton.ForceUpdateBoneChildTransform(_boneRightShoulderIdx);
				float dNeg = _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin.DistanceSquaredTo(wristR);
				if (dPos < dNeg)
				{
					_skeleton.SetBonePoseRotation(_boneRightShoulderIdx, rR * new Quaternion(Vector3.Up, radP));
					_skeleton.ForceUpdateBoneChildTransform(_boneRightShoulderIdx);
				}
			}

			// Compensar cuello y cabeza para que la mirada quede siempre nivelada hacia la vía
			float compHead = -Mathf.Clamp(totalPitch * 0.86f, 0.0f, 64.0f);
			if (_boneNeckIdx >= 0)
			{
				Quaternion restN = _skeleton.GetBoneRest(_boneNeckIdx).Basis.GetRotationQuaternion();
				_skeleton.SetBonePoseRotation(_boneNeckIdx, restN * new Quaternion(Vector3.Right, Mathf.DegToRad(compHead * 0.54f)) * new Quaternion(Vector3.Up, Mathf.DegToRad(-yawTorsoDeg * 0.50f)));
				_skeleton.ForceUpdateBoneChildTransform(_boneNeckIdx);
			}
			if (_boneHeadIdx >= 0)
			{
				Quaternion restH = _skeleton.GetBoneRest(_boneHeadIdx).Basis.GetRotationQuaternion();
				_skeleton.SetBonePoseRotation(_boneHeadIdx, restH * new Quaternion(Vector3.Right, Mathf.DegToRad(compHead * 0.46f)) * new Quaternion(Vector3.Up, Mathf.DegToRad(-yawTorsoDeg * 0.50f)));
				_skeleton.ForceUpdateBoneChildTransform(_boneHeadIdx);
			}
		}

		Vector3 hipsOff = baseHipsOffSkel;
		float extraPitch = 0.0f;
		float protract = 4.0f;

		for (int iter = 0; iter < 6; iter++)
		{
			AplicarPostura(hipsOff, extraPitch, protract);

			Vector3 shL = _skeleton.GetBoneGlobalPose(_boneLeftUpperArmIdx).Origin;
			Vector3 shR = _skeleton.GetBoneGlobalPose(_boneRightUpperArmIdx).Origin;
			float defL = shL.DistanceTo(wristL) - safeL;
			float defR = shR.DistanceTo(wristR) - safeR;
			float def = Mathf.Max(defL, defR);
			if (def <= 0.003f) break;

			// 1. Inclinar torso adelante primero (más natural y deportivo)
			if (extraPitch < maxExtraPitchDeg)
			{
				float addPitch = Mathf.Min(maxExtraPitchDeg - extraPitch, def * 145.0f + 3.5f);
				extraPitch += addPitch;
				protract = Mathf.Min(16.0f, protract + 4.0f);
				continue;
			}

			// 2. Protracción completa de clavículas
			if (protract < 18.0f)
			{
				protract = 18.0f;
				continue;
			}

			// 3. Si el avatar aún no alcanza (brazos cortos o giro fuerte), acercar cadera hacia el plano del manubrio
			Vector3 midGrip = 0.5f * (wristL + wristR);
			Vector3 midSh = 0.5f * (shL + shR);
			Vector3 dirAcercar = midGrip - midSh;
			float distMid = dirAcercar.Length();
			if (distMid > 0.01f)
			{
				Vector3 step = (dirAcercar / distMid) * (def + 0.012f);
				hipsOff.Z = Mathf.Clamp(hipsOff.Z + Mathf.Max(0.0f, step.Z), baseHipsOffSkel.Z, baseHipsOffSkel.Z + maxHipsFwd);
				if (step.Y < 0.0f)
				{
					hipsOff.Y = Mathf.Clamp(hipsOff.Y + step.Y * 0.75f, baseHipsOffSkel.Y - maxHipsDown, baseHipsOffSkel.Y);
				}
			}
		}
	}

	/// <summary>
	/// Solver IK analítico de 2 huesos en espacio del esqueleto usando exclusivamente SetBonePoseRotation:
	/// coloca el centro de la palma en targetWorldPos, alinea el eje de los dedos (+Y) con fingerDirWorld,
	/// la cara de la palma (+Z) con palmDirWorld, y alinea el giro del antebrazo para evitar muñecas torcidas.
	/// </summary>
	private void ResolverIkBrazo(
		int bParent, int bUpper, int bFore, int bHand,
		Vector3 targetPalmWorldPos, Vector3 fingerDirWorld, Vector3 palmDirWorld, Vector3 poleDirWorld,
		float palmOffset, bool esDerecha)
	{
		if (_skeleton == null || bUpper < 0 || bFore < 0 || bHand < 0) return;

		Transform3D skelInv = _skeleton.GlobalTransform.AffineInverse();
		Vector3 fingerSkel = (skelInv.Basis * fingerDirWorld).Normalized();
		Vector3 palmSkel = (skelInv.Basis * palmDirWorld).Normalized();
		palmSkel = palmSkel - fingerSkel * palmSkel.Dot(fingerSkel);
		if (palmSkel.LengthSquared() < 1e-5f)
		{
			palmSkel = fingerSkel.Cross(Vector3.Up);
			if (palmSkel.LengthSquared() < 1e-5f) palmSkel = Vector3.Right;
		}
		palmSkel = palmSkel.Normalized();
		Vector3 xHandSkel = fingerSkel.Cross(palmSkel).Normalized();
		Basis handBasisSkel = new Basis(xHandSkel, fingerSkel, palmSkel).Orthonormalized();

		Vector3 targetWristSkel = (skelInv * targetPalmWorldPos) - fingerSkel * palmOffset;
		Vector3 poleSkel = (skelInv.Basis * poleDirWorld).Normalized();

		Transform3D tParent = bParent >= 0 ? _skeleton.GetBoneGlobalPose(bParent) : Transform3D.Identity;
		Transform3D tUp = _skeleton.GetBoneGlobalPose(bUpper);
		Transform3D tFo = _skeleton.GetBoneGlobalPose(bFore);
		Transform3D tHa = _skeleton.GetBoneGlobalPose(bHand);

		Vector3 a = tUp.Origin;
		Vector3 b = tFo.Origin;
		Vector3 c = tHa.Origin;
		float l1 = a.DistanceTo(b);
		float l2 = b.DistanceTo(c);
		if (l1 < 0.01f || l2 < 0.01f) return;

		Vector3 toTarget = targetWristSkel - a;
		float maxReach = (l1 + l2) * 0.985f;
		float d = toTarget.Length();
		if (d < 0.02f) return;
		if (d > maxReach)
		{
			toTarget *= (maxReach / d);
			d = maxReach;
		}
		Vector3 uNew = toTarget / d;

		float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2.0f * l1 * d), -0.995f, 0.995f);
		float sinA = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - cosA * cosA));

		Vector3 bendDir = poleSkel - uNew * poleSkel.Dot(uNew);
		if (bendDir.LengthSquared() < 1e-5f)
		{
			bendDir = Vector3.Down - uNew * Vector3.Down.Dot(uNew);
			if (bendDir.LengthSquared() < 1e-5f) bendDir = Vector3.Right;
		}
		bendDir = bendDir.Normalized();

		Vector3 bNew = a + uNew * (l1 * cosA) + bendDir * (l1 * sinA);
		Vector3 cNew = a + toTarget;

		Vector3 oldDir1 = (b - a).Normalized();
		Vector3 newDir1 = (bNew - a).Normalized();
		Quaternion q1 = new Quaternion(oldDir1, newDir1);
		Basis newUpGlobalBasis = (new Basis(q1) * tUp.Basis).Orthonormalized();
		_skeleton.SetBonePoseRotation(bUpper, (tParent.Basis.Inverse() * newUpGlobalBasis).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bUpper);

		Transform3D updatedFo = _skeleton.GetBoneGlobalPose(bFore);
		Transform3D updatedHa = _skeleton.GetBoneGlobalPose(bHand);
		Vector3 oldDir2 = (updatedHa.Origin - updatedFo.Origin).Normalized();
		Vector3 desiredLowerDir = (cNew - updatedFo.Origin).Normalized();
		if (desiredLowerDir.LengthSquared() < 1e-5f) desiredLowerDir = newDir1;

		// 1. Alinear el vector real (codo -> muñeca) con desiredLowerDir sin asumir que bHand está en +Y exacto de bFore
		// (corrige el offset X/Z del hueso Hand en avatar_02..07 y garantiza 0.0 mm de error en muñeca/palma)
		Quaternion qAim = new Quaternion(oldDir2, desiredLowerDir);
		Basis aimFoBasis = (new Basis(qAim) * updatedFo.Basis).Orthonormalized();

		// 2. Giro axial (twist) estrictamente alrededor de desiredLowerDir para orientar la palma sin mover la muñeca
		Vector3 palmHint = (palmSkel * 0.72f + newUpGlobalBasis.Z * 0.28f).Normalized();
		Vector3 foreXHint = esDerecha ? -palmHint : palmHint;
		Vector3 curXProj = aimFoBasis.X - desiredLowerDir * aimFoBasis.X.Dot(desiredLowerDir);
		Vector3 tgtXProj = foreXHint - desiredLowerDir * foreXHint.Dot(desiredLowerDir);
		Basis newFoGlobalBasis = aimFoBasis;
		if (curXProj.LengthSquared() > 1e-5f && tgtXProj.LengthSquared() > 1e-5f)
		{
			curXProj = curXProj.Normalized();
			tgtXProj = tgtXProj.Normalized();
			float sinTwist = desiredLowerDir.Dot(curXProj.Cross(tgtXProj));
			float cosTwist = Mathf.Clamp(curXProj.Dot(tgtXProj), -1.0f, 1.0f);
			float twistAngle = Mathf.Atan2(sinTwist, cosTwist);
			newFoGlobalBasis = (new Basis(new Quaternion(desiredLowerDir, twistAngle)) * aimFoBasis).Orthonormalized();
		}

		_skeleton.SetBonePoseRotation(bFore, (newUpGlobalBasis.Inverse() * newFoGlobalBasis).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bFore);

		_skeleton.SetBonePoseRotation(bHand, (newFoGlobalBasis.Inverse() * handBasisSkel).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bHand);
	}

	private void ResolverIkPierna(
		int bHips, int bThigh, int bShin, int bFoot,
		Vector3 targetFootWorldPos, Vector3 kneePoleWorldDir, Vector3 footForwardWorldDir)
	{
		if (_skeleton == null || bThigh < 0 || bShin < 0 || bFoot < 0) return;

		Transform3D skelInv = _skeleton.GlobalTransform.AffineInverse();
		Vector3 targetFootSkel = skelInv * targetFootWorldPos;
		Vector3 kneePoleSkel = (skelInv.Basis * kneePoleWorldDir).Normalized();
		Vector3 footFwdSkel = (skelInv.Basis * footForwardWorldDir).Normalized();

		Transform3D tHips = bHips >= 0 ? _skeleton.GetBoneGlobalPose(bHips) : Transform3D.Identity;
		Transform3D tThigh = _skeleton.GetBoneGlobalPose(bThigh);
		Transform3D tShin = _skeleton.GetBoneGlobalPose(bShin);
		Transform3D tFoot = _skeleton.GetBoneGlobalPose(bFoot);

		Vector3 a = tThigh.Origin;
		Vector3 b = tShin.Origin;
		Vector3 c = tFoot.Origin;
		float l1 = a.DistanceTo(b);
		float l2 = b.DistanceTo(c);
		if (l1 < 0.01f || l2 < 0.01f) return;

		Vector3 toTarget = targetFootSkel - a;
		float maxReach = (l1 + l2) * 0.985f;
		float d = toTarget.Length();
		if (d < 0.05f) return;
		if (d > maxReach)
		{
			toTarget *= (maxReach / d);
			d = maxReach;
		}
		Vector3 uNew = toTarget / d;

		float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2.0f * l1 * d), -0.995f, 0.995f);
		float sinA = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - cosA * cosA));

		Vector3 bendDir = kneePoleSkel - uNew * kneePoleSkel.Dot(uNew);
		if (bendDir.LengthSquared() < 1e-5f) bendDir = Vector3.Forward;
		bendDir = bendDir.Normalized();

		Vector3 bNew = a + uNew * (l1 * cosA) + bendDir * (l1 * sinA);
		Vector3 cNew = a + toTarget;

		Vector3 oldDir1 = (b - a).Normalized();
		Vector3 newDir1 = (bNew - a).Normalized();
		Quaternion q1 = new Quaternion(oldDir1, newDir1);
		Basis newThighGlobalBasis = (new Basis(q1) * tThigh.Basis).Orthonormalized();
		_skeleton.SetBonePoseRotation(bThigh, (tHips.Basis.Inverse() * newThighGlobalBasis).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bThigh);

		Transform3D updatedShin = _skeleton.GetBoneGlobalPose(bShin);
		Transform3D updatedFoot = _skeleton.GetBoneGlobalPose(bFoot);
		Vector3 oldDir2 = (updatedFoot.Origin - updatedShin.Origin).Normalized();
		Vector3 newDir2 = (cNew - updatedShin.Origin).Normalized();
		Quaternion q2 = new Quaternion(oldDir2, newDir2);
		Basis newShinGlobalBasis = (new Basis(q2) * updatedShin.Basis).Orthonormalized();
		_skeleton.SetBonePoseRotation(bShin, (newThighGlobalBasis.Inverse() * newShinGlobalBasis).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bShin);

		// En SkeletonProfileHumanoid: LeftFoot/RightFoot tienen +Y = puntera y +Z = empeine arriba
		Vector3 footUpSkel = (skelInv.Basis * Vector3.Up).Normalized();
		Vector3 footX = footFwdSkel.Cross(footUpSkel);
		if (footX.LengthSquared() < 1e-5f) footX = Vector3.Right;
		footX = footX.Normalized();
		footUpSkel = footX.Cross(footFwdSkel).Normalized();
		Basis footBasisSkel = new Basis(footX, footFwdSkel, footUpSkel).Orthonormalized();
		_skeleton.SetBonePoseRotation(bFoot, (newShinGlobalBasis.Inverse() * footBasisSkel).Orthonormalized().GetRotationQuaternion());
		_skeleton.ForceUpdateBoneChildTransform(bFoot);
	}

	private void AplicarCierreDedos(List<int> dedos, List<int> pulgar, float curlDeg, bool esDerecha, bool dedoIndiceGatillo = true)
	{
		if (_skeleton == null || curlDeg <= 0.1f) return;
		float rad = Mathf.DegToRad(curlDeg);
		float gatilloPull = _revolverShotAnim > 0.0f
			? Mathf.Sin(_revolverShotAnim * Mathf.Pi)
			: (_flashTimer > 0.0f ? 0.85f : 0.0f);
		for (int i = 0; i < dedos.Count; i++)
		{
			int b = dedos[i];
			float factor = (i % 3) switch { 0 => 0.88f, 1 => 1.0f, _ => 0.74f };
			// Dedo índice (índices 0, 1, 2): extendido hacia el guardamonte/gatillo en vez de cerrarse en puño
			if (dedoIndiceGatillo && i < 3)
			{
				if (esDerecha && _armaActual == 16)
				{
					// Solo Revólver .44: índice curvado de forma natural dentro del guardamonte sobre el gatillo (sin quedar recto hacia afuera)
					factor = i switch
					{
						0 => Mathf.Lerp(0.26f, 0.36f, gatilloPull),
						1 => Mathf.Lerp(0.72f, 0.88f, gatilloPull),
						_ => Mathf.Lerp(0.64f, 0.78f, gatilloPull)
					};
				}
				else
				{
					factor *= 0.68f;
				}
			}
			Quaternion restQ = _skeleton.GetBoneRest(b).Basis.GetRotationQuaternion();
			_skeleton.SetBonePoseRotation(b, restQ * new Quaternion(Vector3.Right, rad * factor));
		}
		// En Mixamo SkeletonProfileHumanoid el cierre hacia la palma (+Z de la mano) de los pulgares
		// ocurre girando alrededor de +Z (Left: +Z, Right: -Z) con ligera oposición en X
		float thumbZSign = esDerecha ? -1.0f : 1.0f;
		for (int i = 0; i < pulgar.Count; i++)
		{
			int b = pulgar[i];
			float f = i == 0 ? 0.36f : 0.48f;
			Quaternion restQ = _skeleton.GetBoneRest(b).Basis.GetRotationQuaternion();
			Quaternion qCurl = new Quaternion(Vector3.Back, rad * f * thumbZSign) * new Quaternion(Vector3.Right, rad * 0.16f);
			_skeleton.SetBonePoseRotation(b, restQ * qCurl);
		}
	}

	private static void FiltrarMallasRecursivo(Node n, HashSet<string> nombresPermitidos)
	{
		if (n is MeshInstance3D mi)
		{
			mi.Visible = nombresPermitidos.Contains(mi.Name);
		}
		foreach (Node c in n.GetChildren()) FiltrarMallasRecursivo(c, nombresPermitidos);
	}

	private void RecopilarMallas(Node n)
	{
		if (n is MeshInstance3D mi) _mallasAvatar.Add(mi);
		foreach (Node c in n.GetChildren()) RecopilarMallas(c);
	}

	private static Skeleton3D BuscarSkeleton(Node n)
	{
		if (n is Skeleton3D s) return s;
		foreach (Node c in n.GetChildren())
		{
			var r = BuscarSkeleton(c);
			if (r != null) return r;
		}
		return null;
	}

	// Evolución 3D en vivo para COLISIÓN AR (cañón M16 creciendo, espada Motosierra creciendo, boquilla plasma Lanzallamas!)
	private bool _colisionEvolCreada = false;
	private float _colisionDemenciaVisual = 0.0f;
	private float _colisionAnimTiempo = 0.0f;
	private Node3D _extCanonM16;
	private StandardMaterial3D _matGlowM16;
	private Node3D _extEspadaSierra;
	private Node3D _dientesSierraTop;
	private Node3D _dientesSierraBot;
	private StandardMaterial3D _matGlowSierra;
	private Marker3D _puntaSierraColision;
	private Node3D _extBoquillaLlamas;
	private StandardMaterial3D _matGlowLlamas;
	private static readonly Vector3 BaseMuzzleM16 = new(-0.0044f, 0.0729f, -0.5984f);
	private static readonly Vector3 BaseMuzzleFlamer = new(0.0368f, 0.0564f, -0.6912f);
	private static readonly Vector3 BasePuntaSierra = new(0.0f, 0.0f, -0.56f);

	private void AsegurarNodosEvolucionColisionAr()
	{
		if (_colisionEvolCreada) return;
		_colisionEvolCreada = true;

		var matAceroOsc = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.18f), Metallic = 0.85f, Roughness = 0.26f };
		var matAceroCla = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.66f, 0.72f), Metallic = 0.90f, Roughness = 0.22f };

		// 1. Extensión modular de cañón del Rifle M16A2 (crece hacia -Z + anillos térmicos incandescentes + freno de boca!)
		if (_propsArma[0] != null && GodotObject.IsInstanceValid(_propsArma[0]))
		{
			_matGlowM16 = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.68f, 0.14f),
			};
			_extCanonM16 = new Node3D { Name = "ColisionExtCanonM16", Position = BaseMuzzleM16, Visible = false };
			_propsArma[0].AddChild(_extCanonM16);

			_extCanonM16.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.028f, Height = 1.0f, RadialSegments = 8 },
				Position = new Vector3(0.0f, 0.0f, -0.50f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = matAceroOsc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_extCanonM16.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.068f, 0.068f, 0.14f) },
				Position = new Vector3(0.0f, 0.0f, -0.98f),
				MaterialOverride = matAceroOsc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			for (int r = 0; r < 3; r++)
			{
				_extCanonM16.AddChild(new MeshInstance3D
				{
					Mesh = new CylinderMesh { TopRadius = 0.036f, BottomRadius = 0.036f, Height = 0.055f, RadialSegments = 8 },
					Position = new Vector3(0.0f, 0.0f, -0.22f - r * 0.28f),
					RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
					MaterialOverride = _matGlowM16,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}
		}

		// 2. Extensión gigante de espada de la Motosierra (crece hacia -Z + cadena dentada incandescente animada!)
		if (_propsArma[6] != null && GodotObject.IsInstanceValid(_propsArma[6]))
		{
			_matGlowSierra = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.62f, 0.10f),
			};
			_extEspadaSierra = new Node3D { Name = "ColisionExtEspadaSierra", Position = BasePuntaSierra, Visible = false };
			_propsArma[6].AddChild(_extEspadaSierra);

			// Barra guía de acero alargada
			_extEspadaSierra.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.024f, 0.132f, 1.0f) },
				Position = new Vector3(0.0f, 0.0f, -0.50f),
				MaterialOverride = matAceroCla,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			// Franja central oscura + punta redondeada
			_extEspadaSierra.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.030f, 0.058f, 0.94f) },
				Position = new Vector3(0.0f, 0.0f, -0.49f),
				MaterialOverride = matAceroOsc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_extEspadaSierra.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.072f, BottomRadius = 0.072f, Height = 0.032f, RadialSegments = 10 },
				Position = new Vector3(0.0f, 0.0f, -1.00f),
				RotationDegrees = new Vector3(0.0f, 0.0f, 90.0f),
				MaterialOverride = _matGlowSierra,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});

			// Dientes incandescentes superiores e inferiores animados
			_dientesSierraTop = new Node3D { Position = new Vector3(0.0f, 0.076f, 0.0f) };
			_dientesSierraBot = new Node3D { Position = new Vector3(0.0f, -0.076f, 0.0f) };
			_extEspadaSierra.AddChild(_dientesSierraTop);
			_extEspadaSierra.AddChild(_dientesSierraBot);
			var dienteMesh = new BoxMesh { Size = new Vector3(0.034f, 0.032f, 0.052f) };
			for (int d = 0; d < 8; d++)
			{
				float zD = -0.08f - d * 0.12f;
				_dientesSierraTop.AddChild(new MeshInstance3D { Mesh = dienteMesh, Position = new Vector3(0.0f, 0.0f, zD), MaterialOverride = _matGlowSierra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
				_dientesSierraBot.AddChild(new MeshInstance3D { Mesh = dienteMesh, Position = new Vector3(0.0f, 0.0f, zD - 0.05f), MaterialOverride = _matGlowSierra, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
			}

			_puntaSierraColision = new Marker3D { Name = "PuntaSierraColision", Position = BasePuntaSierra + new Vector3(0.0f, 0.0f, -0.08f) };
			_propsArma[6].AddChild(_puntaSierraColision);
		}

		// 3. Boquilla plasma evolutiva del Lanzallamas (cambia a colores dementes cian/magenta/arcoíris!)
		if (_propsArma[5] != null && GodotObject.IsInstanceValid(_propsArma[5]))
		{
			_matGlowLlamas = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.45f, 0.10f),
			};
			_extBoquillaLlamas = new Node3D { Name = "ColisionExtBoquillaLlamas", Position = BaseMuzzleFlamer, Visible = false };
			_propsArma[5].AddChild(_extBoquillaLlamas);

			_extBoquillaLlamas.AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.044f, BottomRadius = 0.058f, Height = 0.85f, RadialSegments = 8 },
				Position = new Vector3(0.0f, 0.0f, -0.42f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = matAceroOsc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			_extBoquillaLlamas.AddChild(new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.046f, OuterRadius = 0.072f, Rings = 10, RingSegments = 6 },
				Position = new Vector3(0.0f, 0.0f, -0.85f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = _matGlowLlamas,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
	}

	public Vector3 ObtenerPuntaSierraColision()
	{
		if (_puntaSierraColision != null && GodotObject.IsInstanceValid(_puntaSierraColision) && _puntaSierraColision.IsInsideTree())
		{
			return _puntaSierraColision.GlobalPosition;
		}
		if (_propsArma[6] != null && GodotObject.IsInstanceValid(_propsArma[6]) && _propsArma[6].IsInsideTree())
		{
			return _propsArma[6].ToGlobal(BasePuntaSierra);
		}
		return ObtenerPosicionManoDerecha();
	}

	public void ActualizarEvolucionColisionAr(bool activo, int nivelArma, float factorDemencia, float potencia, float dt)
	{
		if (!activo)
		{
			_colisionDemenciaVisual = 0.0f;
			if (_extCanonM16 != null && GodotObject.IsInstanceValid(_extCanonM16)) _extCanonM16.Visible = false;
			if (_extEspadaSierra != null && GodotObject.IsInstanceValid(_extEspadaSierra)) _extEspadaSierra.Visible = false;
			if (_extBoquillaLlamas != null && GodotObject.IsInstanceValid(_extBoquillaLlamas)) _extBoquillaLlamas.Visible = false;
			if (_muzzles[0] != null && GodotObject.IsInstanceValid(_muzzles[0])) _muzzles[0].Position = BaseMuzzleM16;
			if (_muzzles[5] != null && GodotObject.IsInstanceValid(_muzzles[5])) _muzzles[5].Position = BaseMuzzleFlamer;
			if (_puntaSierraColision != null && GodotObject.IsInstanceValid(_puntaSierraColision)) _puntaSierraColision.Position = BasePuntaSierra;
			return;
		}

		AsegurarNodosEvolucionColisionAr();
		_colisionAnimTiempo += dt;
		float objetivo = Mathf.Clamp(factorDemencia * Mathf.Clamp(potencia, 0.25f, 1.0f), 0.0f, 1.0f);
		_colisionDemenciaVisual = Mathf.Lerp(_colisionDemenciaVisual, objetivo, Mathf.Clamp(dt * 6.5f, 0.0f, 1.0f));
		float g = _colisionDemenciaVisual;

		Color colTier = nivelArma switch
		{
			4 => Color.FromHsv((_colisionAnimTiempo * 1.45f) % 1.0f, 0.92f, 1.0f),
			3 => new Color(0.98f, 0.18f, 1.00f),
			2 => new Color(0.18f, 0.96f, 1.00f),
			_ => new Color(1.00f, 0.56f, 0.12f),
		};

		// 1. Rifle M16A2: cañón crece hasta +1.15m y brilla con calor/plasma (y se encoge al bajar la racha!)
		if (_extCanonM16 != null && GodotObject.IsInstanceValid(_extCanonM16))
		{
			bool vis = g > 0.03f;
			_extCanonM16.Visible = vis;
			float lenM16 = g * 1.15f;
			if (vis)
			{
				_extCanonM16.Scale = new Vector3(1.0f + g * 0.42f, 1.0f + g * 0.42f, Mathf.Max(0.05f, lenM16));
				if (_matGlowM16 != null) _matGlowM16.AlbedoColor = colTier;
			}
			if (_muzzles[0] != null && GodotObject.IsInstanceValid(_muzzles[0]))
			{
				_muzzles[0].Position = BaseMuzzleM16 + new Vector3(0.0f, 0.0f, -lenM16);
			}
		}

		// 2. Motosierra: espada crece hasta +1.45m de largo con dientes incandescentes girando a lo loco!
		if (_extEspadaSierra != null && GodotObject.IsInstanceValid(_extEspadaSierra))
		{
			bool visS = g > 0.03f;
			_extEspadaSierra.Visible = visS;
			float lenSierra = g * 1.45f;
			if (visS)
			{
				_extEspadaSierra.Scale = new Vector3(1.0f + g * 0.20f, 1.0f + g * 0.34f, Mathf.Max(0.05f, lenSierra));
				if (_matGlowSierra != null) _matGlowSierra.AlbedoColor = nivelArma >= 4 ? colTier : new Color(1.0f, Mathf.Lerp(0.55f, 0.96f, g), Mathf.Lerp(0.08f, 0.42f, g));
				float zig = Mathf.Sin(_colisionAnimTiempo * (42.0f + g * 35.0f)) * 0.025f;
				if (_dientesSierraTop != null) _dientesSierraTop.Position = new Vector3(0.0f, 0.076f, zig);
				if (_dientesSierraBot != null) _dientesSierraBot.Position = new Vector3(0.0f, -0.076f, -zig);
			}
			if (_puntaSierraColision != null && GodotObject.IsInstanceValid(_puntaSierraColision))
			{
				_puntaSierraColision.Position = BasePuntaSierra + new Vector3(0.0f, 0.0f, -0.06f - lenSierra);
			}
		}

		// 3. Lanzallamas: boquilla plasma crece + cambia a colores dementes!
		if (_extBoquillaLlamas != null && GodotObject.IsInstanceValid(_extBoquillaLlamas))
		{
			bool visF = g > 0.03f;
			_extBoquillaLlamas.Visible = visF;
			float lenFl = g * 0.62f;
			if (visF)
			{
				_extBoquillaLlamas.Scale = new Vector3(1.0f + g * 0.50f, 1.0f + g * 0.50f, Mathf.Max(0.05f, lenFl));
				if (_matGlowLlamas != null) _matGlowLlamas.AlbedoColor = colTier;
			}
			if (_muzzles[5] != null && GodotObject.IsInstanceValid(_muzzles[5]))
			{
				_muzzles[5].Position = BaseMuzzleFlamer + new Vector3(0.0f, 0.0f, -lenFl);
			}
		}
	}

	private static void ConfigurarSombrasRecursivo(Node n, GeometryInstance3D.ShadowCastingSetting modo)
	{
		if (n is GeometryInstance3D gi) gi.CastShadow = modo;
		foreach (Node c in n.GetChildren()) ConfigurarSombrasRecursivo(c, modo);
	}

	// =========================================================================
	// PERSONALIZACIÓN 3D REAL POR ZONAS + CABELLOS + EQUIPO EN LOS 7 AVATARES
	// =========================================================================
	private BoneAttachment3D _headSocket;
	private BoneAttachment3D _chestSocket;
	private BoneAttachment3D _shoulderLSocket;
	private BoneAttachment3D _shoulderRSocket;
	private BoneAttachment3D _kneeLSocket;
	private BoneAttachment3D _kneeRSocket;
	private sealed class MallaZonaBaseData
	{
		public ArrayMesh MeshBase;
		public List<Godot.Collections.Array> SurfaceArrays;
		public List<Material> SurfaceMaterials;
		public float RefSkin, RefTop, RefBot, RefShoe;
	}

	private readonly List<Node3D> _gearAttachNodes = new();
	private readonly List<ShaderMaterial> _zoneMaterials = new();
	private readonly List<(MeshInstance3D Mi, string NameLower, MallaZonaBaseData BaseData, List<(int SurfIdx, ShaderMaterial Mat)> Mats)> _mallasZonaBindings = new();
	private string _ultimaFirmaMorfologia = "";

	private static Shader _shaderZonasCache;
	private static readonly Dictionary<string, MallaZonaBaseData> _cacheMallasZonas = new();

	private static readonly string[] NombresMallasHairExtra =
	{
		"Hair_LargoSuelto",
		"Hair_ColaLarga",
		"Hair_TrenzaLarga",
		"Hair_MediaMelena",
		"Hair_Urbano",
		"Hair_CortoClasico",
		"Hair_Moderno",
		"Hair_CrestaCyber",
	};

	private static readonly string[] NombresMallasHat =
	{
		"Gear_Hat_Gorra",
		"Gear_Hat_Beanie",
		"Gear_Hat_Sombrero",
		"Gear_Hat_CascoScifi",
		"Gear_Hat_CascoTactico",
		"Gear_Hat_Yelmo",
	};

	private static readonly string[] NombresMallasGlasses =
	{
		"Gear_Glasses_Clasicos",
		"Gear_Glasses_Oscuras",
	};

	private static bool EsColorPiel(Color c)
	{
		// Detecta tonos piel humanos (clara, trigueña, canela, morena, oscura) sin confundir gris neutro ni amarillo pantalón
		float maxC = Mathf.Max(c.R, Mathf.Max(c.G, c.B));
		float minC = Mathf.Min(c.R, Mathf.Min(c.G, c.B));
		if (maxC < 0.16f || maxC > 0.96f) return false;
		if (c.R < c.G * 1.06f || c.G < c.B * 0.96f) return false;
		// Excluir el amarillo vivo del pantalón de Operador Alfa (R alto + G alto cercano a R + B muy bajo)
		if (c.R > 0.68f && c.G > 0.62f && (c.R - c.G) < 0.18f && c.B < 0.42f) return false;
		// Excluir rojo muy saturado de audífonos/trajes rojos (R muy por encima de G)
		if (c.R > 0.45f && (c.R - c.G) > 0.34f && c.G < 0.24f) return false;
		return (c.R - minC) > 0.065f;
	}

	private static bool EsMallaOjosOPestanas(string nameLower) =>
		nameLower.Contains("eyelash") || nameLower.Contains("_eye");

	private void AsegurarMallasConZonas()
	{
		if (_zoneMaterials.Count > 0) return;
		if (_shaderZonasCache == null && ResourceLoader.Exists(AvatarCatalog.RutaShaderZonasAvatar))
		{
			_shaderZonasCache = ResourceLoader.Load<Shader>(AvatarCatalog.RutaShaderZonasAvatar);
		}
		if (_shaderZonasCache == null) return;

		_mallasZonaBindings.Clear();
		_ultimaFirmaMorfologia = "";

		foreach (var mi in _mallasAvatar)
		{
			if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Mesh == null) continue;
			string nl = mi.Name.ToString().ToLowerInvariant();
			if (EsMallaOjosOPestanas(nl)) continue;

			string cacheKey = $"{AvatarId}_{mi.Name}";
			if (!_cacheMallasZonas.TryGetValue(cacheKey, out var entry))
			{
				entry = ConstruirMallaConZonas(mi.Mesh, AvatarId, nl);
				if (entry != null) _cacheMallasZonas[cacheKey] = entry;
			}
			if (entry == null || entry.MeshBase == null) continue;

			mi.Mesh = entry.MeshBase;
			var matsMalla = new List<(int SurfIdx, ShaderMaterial Mat)>();
			int sc = entry.MeshBase.GetSurfaceCount();
			for (int s = 0; s < sc; s++)
			{
				if (AvatarId == 5 && nl == "ch48" && s == 2) continue; // pestañas de avatar_06 intactas
				var origMat = entry.MeshBase.SurfaceGetMaterial(s) as StandardMaterial3D;
				if (origMat == null) continue;

				var sm = new ShaderMaterial { Shader = _shaderZonasCache };
				if (origMat.AlbedoTexture != null) sm.SetShaderParameter("albedo_tex", origMat.AlbedoTexture);
				if (origMat.NormalTexture != null)
				{
					sm.SetShaderParameter("normal_tex", origMat.NormalTexture);
					sm.SetShaderParameter("use_normal_map", true);
				}
				else
				{
					sm.SetShaderParameter("use_normal_map", false);
				}
				sm.SetShaderParameter("base_roughness", origMat.Roughness);
				sm.SetShaderParameter("base_metallic", origMat.Metallic);
				sm.SetShaderParameter("avatar_id", AvatarId);
				sm.SetShaderParameter("hand_x_min", AvatarId == 0 ? 0.50f : (AvatarId == 4 || AvatarId == 5 ? 0.57f : 0.61f));
				sm.SetShaderParameter("ref_lum_skin", entry.RefSkin);
				sm.SetShaderParameter("ref_lum_top", entry.RefTop);
				sm.SetShaderParameter("ref_lum_bottom", entry.RefBot);
				sm.SetShaderParameter("ref_lum_shoes", entry.RefShoe);

				mi.SetSurfaceOverrideMaterial(s, sm);
				_zoneMaterials.Add(sm);
				matsMalla.Add((s, sm));
			}
			_mallasZonaBindings.Add((mi, nl, entry, matsMalla));
		}
	}

	private static int UfFind(int[] parent, int i)
	{
		while (parent[i] != i)
		{
			parent[i] = parent[parent[i]];
			i = parent[i];
		}
		return i;
	}

	private static void UfUnion(int[] parent, int a, int b)
	{
		int ra = UfFind(parent, a);
		int rb = UfFind(parent, b);
		if (ra != rb) parent[ra] = rb;
	}

	private static float[] ClasificarIslasAvatarAlfa(Vector3[] verts, int[] indices)
	{
		int n = verts.Length;
		var mask = new float[n];
		if (n == 0 || indices == null || indices.Length < 3) return mask;

		var parent = new int[n];
		for (int i = 0; i < n; i++) parent[i] = i;

		// Unir vértices que comparten posición (costuras UV dentro de una misma isla geométrica)
		var posMap = new Dictionary<Vector3I, int>(n);
		for (int i = 0; i < n; i++)
		{
			Vector3 v = verts[i];
			var key = new Vector3I(Mathf.RoundToInt(v.X * 2000.0f), Mathf.RoundToInt(v.Y * 2000.0f), Mathf.RoundToInt(v.Z * 2000.0f));
			if (posMap.TryGetValue(key, out int prev)) UfUnion(parent, i, prev);
			else posMap[key] = i;
		}
		for (int t = 0; t + 2 < indices.Length; t += 3)
		{
			UfUnion(parent, indices[t], indices[t + 1]);
			UfUnion(parent, indices[t + 1], indices[t + 2]);
		}

		// Calcular AABB y cantidad de vértices por isla conectada
		var stats = new Dictionary<int, (int Cnt, Vector3 Min, Vector3 Max)>();
		for (int i = 0; i < n; i++)
		{
			int r = UfFind(parent, i);
			Vector3 v = verts[i];
			if (!stats.TryGetValue(r, out var st)) stats[r] = (1, v, v);
			else stats[r] = (st.Cnt + 1, st.Min.Min(v), st.Max.Max(v));
		}

		// Etiquetar cada isla con precisión geométrica 100% exacta:
		// 0.33 = Lentes nativos (patillas, aros/lentes, puente nasal; excluye cejas en Y>=1.479!)
		// 0.66 = Cabello + moños nativos (isla separada #1, Y_max > 1.62, |X_max| > 0.20)
		// 0.95 = Audífonos rojos nativos (isla separada #6, >1500 verts, Y in [1.38..1.62], |X_max| <= 0.16)
		var rootTag = new Dictionary<int, float>(stats.Count);
		foreach (var kv in stats)
		{
			int cnt = kv.Value.Cnt;
			Vector3 mn = kv.Value.Min;
			Vector3 mx = kv.Value.Max;
			float absXMax = Mathf.Max(Mathf.Abs(mn.X), Mathf.Abs(mx.X));

			if (cnt > 1200 && mn.Y >= 1.28f && mx.Y > 1.62f && absXMax > 0.20f)
			{
				rootTag[kv.Key] = 0.66f; // Cabello / moños nativos
			}
			else if (cnt > 1500 && mn.Y >= 1.38f && mx.Y <= 1.62f && absXMax <= 0.165f)
			{
				rootTag[kv.Key] = 0.95f; // Audífonos nativos
			}
			else if (cnt >= 10 && cnt < 600 && mn.Y >= 1.405f && mn.Y < 1.470f && mx.Y <= 1.498f && mx.Z >= 0.075f)
			{
				rootTag[kv.Key] = 0.33f; // Lentes nativos (marcos, patillas y puente)
			}
			else if (cnt >= 100 && cnt < 600 && mn.Y >= 1.470f && mx.Y <= 1.525f)
			{
				rootTag[kv.Key] = 0.12f; // Cejas (islas #7 y #8)
			}
			else
			{
				rootTag[kv.Key] = 0.0f;  // Cuerpo, rostro, ropa, zapatos
			}
		}

		for (int i = 0; i < n; i++)
		{
			mask[i] = rootTag[UfFind(parent, i)];
		}
		return mask;
	}

	private static MallaZonaBaseData ConstruirMallaConZonas(Mesh orig, int avatarId, string nameLower)
	{
		var nuevo = new ArrayMesh();
		var surfaceArrays = new List<Godot.Collections.Array>();
		var surfaceMats = new List<Material>();
		float sumSkin = 0, sumTop = 0, sumBot = 0, sumShoe = 0;
		int cntSkin = 0, cntTop = 0, cntBot = 0, cntShoe = 0;

		float fixedZoneAlpha = 0.0f; // 0 = clasificación pixel-por-pixel en fragment shader
		bool esMeshHair = nameLower.Contains("hair");
		if (nameLower.Contains("face") || nameLower == "ch23_body") fixedZoneAlpha = 0.20f;
		else if (esMeshHair) fixedZoneAlpha = 0.40f;
		else if (nameLower.Contains("shirt") || nameLower.Contains("suit")) fixedZoneAlpha = 0.60f;
		else if (nameLower.Contains("pant")) fixedZoneAlpha = 0.76f;
		else if (nameLower.Contains("shoe")) fixedZoneAlpha = 0.90f;
		else if (nameLower.Contains("belt")) fixedZoneAlpha = 0.98f;

		for (int s = 0; s < orig.GetSurfaceCount(); s++)
		{
			var arrOrig = orig.SurfaceGetArrays(s);
			var verts = arrOrig[(int)Mesh.ArrayType.Vertex].AsVector3Array();
			if (verts == null || verts.Length == 0) continue;
			var uvs = arrOrig[(int)Mesh.ArrayType.TexUV].AsVector2Array();
			var indices = arrOrig[(int)Mesh.ArrayType.Index].AsInt32Array();

			// En Operador Alfa (avatar_01), separar exactamente las islas geométricas (lentes, moños y audífonos)
			float[] islasAlfa = (avatarId == 0 && !esMeshHair) ? ClasificarIslasAvatarAlfa(verts, indices) : null;

			Image img = null;
			if (orig.SurfaceGetMaterial(s) is StandardMaterial3D stMat && stMat.AlbedoTexture != null)
			{
				img = stMat.AlbedoTexture.GetImage();
				if (img != null && img.IsCompressed()) img.Decompress();
			}
			int imgW = img?.GetWidth() ?? 0;
			int imgH = img?.GetHeight() ?? 0;

			var colors = new Color[verts.Length];
			for (int i = 0; i < verts.Length; i++)
			{
				Vector3 v = verts[i];
				Color px = Colors.White;
				if (img != null && uvs != null && i < uvs.Length && imgW > 1 && imgH > 1)
				{
					Vector2 uv = uvs[i];
					int ix = Mathf.Clamp(Mathf.FloorToInt(Mathf.PosMod(uv.X, 1.0f) * (imgW - 1)), 0, imgW - 1);
					int iy = Mathf.Clamp(Mathf.FloorToInt(Mathf.PosMod(uv.Y, 1.0f) * (imgH - 1)), 0, imgH - 1);
					px = img.GetPixel(ix, iy);
				}
				float lum = px.R * 0.299f + px.G * 0.587f + px.B * 0.114f;

				float islaMask = 0.0f;
				if (esMeshHair)
				{
					islaMask = 0.66f;
				}
				else if (avatarId == 0)
				{
					islaMask = islasAlfa != null ? islasAlfa[i] : 0.0f;
					// Acumular luminancias medias reales de Operador Alfa (excluyendo islas de lentes/audífonos/moños)
					if (islaMask < 0.1f)
					{
						if (v.Y < 0.138f) { sumShoe += lum; cntShoe++; }
						else if (v.Y < 1.00f && !EsColorPiel(px)) { sumBot += lum; cntBot++; }
						else if (EsColorPiel(px)) { sumSkin += lum; cntSkin++; }
						else if (v.Y >= 1.10f && v.Y < 1.32f && Mathf.Abs(v.X) < 0.19f) { sumTop += lum; cntTop++; }
					}
				}
				else
				{
					if (v.Y < 0.145f) { sumShoe += lum; cntShoe++; }
					else if (v.Y < 0.96f) { sumBot += lum; cntBot++; }
					else if (EsColorPiel(px)) { sumSkin += lum; cntSkin++; }
					else if (v.Y < 1.46f) { sumTop += lum; cntTop++; }
				}

				// COLOR.r = T-pose Y / 2.0, COLOR.g = abs(X), COLOR.b = máscara isla (0=cuerpo, 0.33=lentes, 0.66=pelo, 0.95=audífonos), COLOR.a = fixedZone
				colors[i] = new Color(Mathf.Clamp(v.Y * 0.5f, 0.0f, 1.0f), Mathf.Clamp(Mathf.Abs(v.X), 0.0f, 1.0f), islaMask, fixedZoneAlpha);
			}

			var clean = new Godot.Collections.Array();
			clean.Resize((int)Mesh.ArrayType.Max);
			int[] copiar =
			{
				(int)Mesh.ArrayType.Vertex,
				(int)Mesh.ArrayType.Normal,
				(int)Mesh.ArrayType.Tangent,
				(int)Mesh.ArrayType.TexUV,
				(int)Mesh.ArrayType.TexUV2,
				(int)Mesh.ArrayType.Bones,
				(int)Mesh.ArrayType.Weights,
				(int)Mesh.ArrayType.Index
			};
			foreach (int idx in copiar)
			{
				if (idx < arrOrig.Count && arrOrig[idx].VariantType != Variant.Type.Nil)
				{
					clean[idx] = arrOrig[idx];
				}
			}
			clean[(int)Mesh.ArrayType.Color] = colors;

			nuevo.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, clean);
			var mat = orig.SurfaceGetMaterial(s);
			if (mat != null && nuevo.GetSurfaceCount() > s) nuevo.SurfaceSetMaterial(s, mat);
			surfaceArrays.Add(clean);
			surfaceMats.Add(mat);
		}

		if (nuevo.GetSurfaceCount() == 0) return null;
		float rSkin = cntSkin > 10 ? Mathf.Clamp(sumSkin / cntSkin, 0.20f, 0.72f) : 0.42f;
		float rTop = cntTop > 10 ? Mathf.Clamp(sumTop / cntTop, 0.16f, 0.75f) : 0.36f;
		float rBot = cntBot > 10 ? Mathf.Clamp(sumBot / cntBot, 0.16f, 0.78f) : 0.44f;
		float rShoe = cntShoe > 10 ? Mathf.Clamp(sumShoe / cntShoe, 0.16f, 0.72f) : 0.35f;
		return new MallaZonaBaseData
		{
			MeshBase = nuevo,
			SurfaceArrays = surfaceArrays,
			SurfaceMaterials = surfaceMats,
			RefSkin = rSkin,
			RefTop = rTop,
			RefBot = rBot,
			RefShoe = rShoe,
		};
	}

	private static float SmoothStep01(float edge0, float edge1, float x)
	{
		float t = Mathf.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
		return t * t * (3.0f - 2.0f * t);
	}

	/// <summary>
	/// Deforma proporcionalmente los vértices en pose base (T-pose) del avatar respetando la anatomía real
	/// de cada esqueleto (Pecho/Senos, Cintura/Estómago, Caderas, Trasero/Glúteos, Muslos y Hombros/Brazos),
	/// recalculando normales suaves sin costuras y manteniendo intactas las 120+ animaciones del Skeleton3D.
	/// </summary>
	private void AplicarDeformacionCorporal(AvatarCatalog.AvatarCustomConfig cfg)
	{
		if (_skeleton == null || _mallasZonaBindings.Count == 0) return;

		float cChest = Mathf.Clamp(cfg.BodyChest, -1.0f, 1.0f);
		float cWaist = Mathf.Clamp(cfg.BodyWaist, -1.0f, 1.0f);
		float cHips = Mathf.Clamp(cfg.BodyHips, -1.0f, 1.0f);
		float cGlutes = Mathf.Clamp(cfg.BodyGlutes, -1.0f, 1.0f);
		float cThighs = Mathf.Clamp(cfg.BodyThighs, -1.0f, 1.0f);
		float cShoulders = Mathf.Clamp(cfg.BodyShoulders, -1.0f, 1.0f);

		string firma = $"{cChest:F2}|{cWaist:F2}|{cHips:F2}|{cGlutes:F2}|{cThighs:F2}|{cShoulders:F2}";
		if (firma == _ultimaFirmaMorfologia) return;
		_ultimaFirmaMorfologia = firma;

		bool esNeutro = Mathf.Abs(cChest) < 0.005f && Mathf.Abs(cWaist) < 0.005f && Mathf.Abs(cHips) < 0.005f
			&& Mathf.Abs(cGlutes) < 0.005f && Mathf.Abs(cThighs) < 0.005f && Mathf.Abs(cShoulders) < 0.005f;

		if (esNeutro)
		{
			foreach (var b in _mallasZonaBindings)
			{
				if (b.Mi == null || !GodotObject.IsInstanceValid(b.Mi)) continue;
				b.Mi.Mesh = b.BaseData.MeshBase;
				foreach (var sm in b.Mats) b.Mi.SetSurfaceOverrideMaterial(sm.SurfIdx, sm.Mat);
			}
			return;
		}

		// Referencias anatómicas exactas del esqueleto en reposo (T-pose Mixamo: +Z frente, -Z espalda, ±X lados)
		float hipsY = _boneHipsIdx >= 0 ? _skeleton.GetBoneGlobalRest(_boneHipsIdx).Origin.Y : 0.96f;
		float spineY = _boneSpineIdx >= 0 ? _skeleton.GetBoneGlobalRest(_boneSpineIdx).Origin.Y : hipsY + 0.11f;
		float chestY = _boneChestIdx >= 0 ? _skeleton.GetBoneGlobalRest(_boneChestIdx).Origin.Y : hipsY + 0.22f;
		float shoulderY = _shoulderHeight > 1.0f ? _shoulderHeight : hipsY + 0.38f;
		float neckY = _boneNeckIdx >= 0 ? _skeleton.GetBoneGlobalRest(_boneNeckIdx).Origin.Y : shoulderY + 0.06f;
		float armStartX = _boneLeftUpperArmIdx >= 0 ? Mathf.Abs(_skeleton.GetBoneGlobalRest(_boneLeftUpperArmIdx).Origin.X) : 0.155f;
		float elbowX = _boneLeftLowerArmIdx >= 0 ? Mathf.Abs(_skeleton.GetBoneGlobalRest(_boneLeftLowerArmIdx).Origin.X) : armStartX + 0.24f;
		float hipLegX = _boneLeftUpperLegIdx >= 0 ? Mathf.Abs(_skeleton.GetBoneGlobalRest(_boneLeftUpperLegIdx).Origin.X) : 0.095f;
		float kneeY = _boneLeftLowerLegIdx >= 0 ? _skeleton.GetBoneGlobalRest(_boneLeftLowerLegIdx).Origin.Y : hipsY * 0.52f;

		float torsoH = Mathf.Clamp(shoulderY - hipsY, 0.28f, 0.52f);
		bool esFem = AvatarCatalog.EsAvatarFemenino(AvatarId);
		float yBust = Mathf.Lerp(chestY, shoulderY, esFem ? 0.36f : 0.48f);
		float yWaist = Mathf.Lerp(hipsY, chestY, 0.44f);
		float yHip = hipsY - torsoH * 0.12f;
		float yGlute = hipsY - torsoH * 0.17f;
		float yThigh = Mathf.Lerp(kneeY, hipsY, 0.56f);
		float thighSpan = Mathf.Max(0.10f, (hipsY - kneeY) * 0.48f);

		foreach (var b in _mallasZonaBindings)
		{
			if (b.Mi == null || !GodotObject.IsInstanceValid(b.Mi)) continue;
			if (b.NameLower.Contains("hair") || b.NameLower.Contains("face") || b.NameLower.Contains("shoe"))
			{
				b.Mi.Mesh = b.BaseData.MeshBase;
				foreach (var sm in b.Mats) b.Mi.SetSurfaceOverrideMaterial(sm.SurfIdx, sm.Mat);
				continue;
			}

			var defMesh = new ArrayMesh();
			for (int s = 0; s < b.BaseData.SurfaceArrays.Count; s++)
			{
				var srcArr = b.BaseData.SurfaceArrays[s];
				var origVerts = srcArr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				var origNorms = srcArr[(int)Mesh.ArrayType.Normal].AsVector3Array();
				var colors = srcArr[(int)Mesh.ArrayType.Color].AsColorArray();
				var indices = srcArr[(int)Mesh.ArrayType.Index].AsInt32Array();
				if (origVerts == null || origVerts.Length == 0) continue;

				int n = origVerts.Length;
				var newVerts = new Vector3[n];
				bool algunCambio = false;

				for (int i = 0; i < n; i++)
				{
					Vector3 v = origVerts[i];
					// No deformar cabeza, zapatos ni islas de lentes/cabello/audífonos
					if (v.Y > neckY + 0.02f || v.Y < kneeY - 0.12f || (colors != null && i < colors.Length && colors[i].B > 0.20f))
					{
						newVerts[i] = v;
						continue;
					}

					float x = v.X;
					float y = v.Y;
					float z = v.Z;
					float ax = Mathf.Abs(x);
					float sgnX = x >= 0.0f ? 1.0f : -1.0f;
					float dx = 0.0f, dy = 0.0f, dz = 0.0f;

					// Máscara de torso que excluye los brazos abiertos en T-pose (|X| > armStartX)
					float torsoMask = (y > hipsY + torsoH * 0.22f)
						? (1.0f - SmoothStep01(armStartX - 0.015f, armStartX + 0.045f, ax))
						: 1.0f;

					// 1. Pecho / Senos (+Z frente)
					if (Mathf.Abs(cChest) > 0.005f && torsoMask > 0.001f)
					{
						float dyB = (y - yBust) / (torsoH * 0.24f);
						float wy = Mathf.Exp(-dyB * dyB);
						float wzFront = SmoothStep01(-0.015f, 0.045f, z);
						if (wy * wzFront > 0.002f)
						{
							if (esFem)
							{
								float bx = armStartX * 0.43f;
								float dxB = (ax - bx) / (armStartX * 0.45f);
								float wxLobe = Mathf.Exp(-dxB * dxB);
								float w = wy * wzFront * wxLobe * torsoMask;
								float ampZ = cChest >= 0.0f ? cChest * torsoH * 0.155f : cChest * torsoH * 0.095f;
								dz += ampZ * w;
								dx += sgnX * cChest * torsoH * 0.036f * w;
								if (cChest > 0.0f)
								{
									dy -= cChest * torsoH * 0.018f * w * SmoothStep01(yBust + 0.015f, yBust - 0.065f, y);
								}
							}
							else
							{
								float dxP = (ax - armStartX * 0.48f) / (armStartX * 0.60f);
								float wxPec = Mathf.Exp(-dxP * dxP);
								float w = wy * wzFront * wxPec * torsoMask;
								dz += cChest * torsoH * 0.105f * w;
								dx += sgnX * cChest * torsoH * 0.042f * wy * SmoothStep01(0.02f, armStartX * 0.72f, ax) * torsoMask;
							}
						}
					}

					// 2. Cintura / Estómago
					if (Mathf.Abs(cWaist) > 0.005f && torsoMask > 0.001f)
					{
						float dyW = (y - yWaist) / (torsoH * 0.28f);
						float wy = Mathf.Exp(-dyW * dyW) * torsoMask;
						if (wy > 0.002f)
						{
							dx += x * (cWaist * 0.28f) * wy;
							float wxCenter = Mathf.Exp(-(ax / (armStartX * 0.95f)) * (ax / (armStartX * 0.95f)));
							float wzFront = SmoothStep01(-0.02f, 0.045f, z);
							float ampBelly = cWaist >= 0.0f ? cWaist * torsoH * 0.150f : cWaist * torsoH * 0.072f;
							dz += ampBelly * wy * wzFront * wxCenter;
							float wzBack = SmoothStep01(0.01f, -0.045f, z);
							dz -= (cWaist >= 0.0f ? cWaist * 0.018f : cWaist * 0.026f) * wy * wzBack;
						}
					}

					// 3. Caderas (curva lateral proporcional continua cintura -> pelvis -> parte alta muslo)
					if (Mathf.Abs(cHips) > 0.005f && y < hipsY + torsoH * 0.42f)
					{
						float dyH = (y - yHip) / (torsoH * 0.35f);
						float wy = Mathf.Exp(-dyH * dyH);
						if (wy > 0.002f)
						{
							dx += x * (cHips * 0.34f) * wy;
							dz += z * (cHips * 0.10f) * wy;
						}
					}

					// 4. Trasero / Glúteos (-Z espalda)
					if (Mathf.Abs(cGlutes) > 0.005f && y < hipsY + torsoH * 0.30f)
					{
						float dyG = (y - yGlute) / (torsoH * 0.27f);
						float wy = Mathf.Exp(-dyG * dyG);
						float wzBack = SmoothStep01(0.025f, -0.045f, z);
						if (wy * wzBack > 0.002f)
						{
							float dxG = (ax - hipLegX * 0.85f) / (hipLegX * 0.95f);
							float wx = 0.65f + 0.35f * Mathf.Exp(-dxG * dxG);
							float w = wy * wzBack * wx;
							float ampG = cGlutes >= 0.0f ? cGlutes * torsoH * 0.185f : cGlutes * torsoH * 0.105f;
							dz -= ampG * w; // -Z empuja hacia atrás
							dx += x * (cGlutes * 0.14f) * wy * wzBack;
							dy += cGlutes * torsoH * 0.018f * wy * wzBack;
						}
					}

					// 5. Muslos / Piernas (radial alrededor del eje de cada pierna, protegiendo entrepierna)
					if (Mathf.Abs(cThighs) > 0.005f && y >= kneeY - 0.06f && y <= hipsY + 0.05f)
					{
						float dyT = (y - yThigh) / thighSpan;
						float wy = Mathf.Exp(-dyT * dyT) * SmoothStep01(kneeY - 0.05f, kneeY + 0.06f, y) * SmoothStep01(hipsY + 0.04f, hipsY - 0.05f, y);
						if (wy > 0.002f)
						{
							float legCx = sgnX * hipLegX;
							float rx = x - legCx;
							float innerGuard = (cThighs > 0.0f && ax < hipLegX * 0.55f)
								? SmoothStep01(0.008f, hipLegX * 0.58f, ax)
								: 1.0f;
							dx += rx * (cThighs * 0.30f) * wy * innerGuard;
							dz += z * (cThighs * 0.28f) * wy;
						}
					}

					// 6. Hombros / Brazos (deltoides y bíceps en T-pose)
					if (Mathf.Abs(cShoulders) > 0.005f && ax > armStartX * 0.50f && ax < elbowX + 0.12f)
					{
						float wx = SmoothStep01(armStartX * 0.52f, armStartX * 0.92f, ax) * SmoothStep01(elbowX + 0.12f, elbowX - 0.04f, ax);
						float dyS = (y - shoulderY) / (torsoH * 0.30f);
						float wy = Mathf.Exp(-dyS * dyS);
						float w = wx * wy;
						if (w > 0.002f)
						{
							dx += sgnX * (cShoulders * torsoH * 0.075f) * w;
							dy += (y - shoulderY) * (cShoulders * 0.24f) * w + Mathf.Max(0.0f, cShoulders) * torsoH * 0.022f * w;
							dz += z * (cShoulders * 0.24f) * w;
						}
					}

					if (dx != 0.0f || dy != 0.0f || dz != 0.0f) algunCambio = true;
					newVerts[i] = new Vector3(x + dx, y + dy, z + dz);
				}

				var modArr = new Godot.Collections.Array();
				modArr.Resize((int)Mesh.ArrayType.Max);
				for (int k = 0; k < srcArr.Count && k < modArr.Count; k++)
				{
					modArr[k] = srcArr[k];
				}
				modArr[(int)Mesh.ArrayType.Vertex] = newVerts;

				// Recalcular normales suaves cosiendo costuras UV para que la luz envuelva las nuevas curvas sin facetas
				if (algunCambio && origNorms != null && origNorms.Length == n && indices != null && indices.Length >= 3)
				{
					var weldNorm = new Dictionary<Vector3I, Vector3>(n);
					var vKeys = new Vector3I[n];
					for (int i = 0; i < n; i++)
					{
						Vector3 ov = origVerts[i];
						vKeys[i] = new Vector3I(Mathf.RoundToInt(ov.X * 2000.0f), Mathf.RoundToInt(ov.Y * 2000.0f), Mathf.RoundToInt(ov.Z * 2000.0f));
					}
					for (int t = 0; t + 2 < indices.Length; t += 3)
					{
						int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
						Vector3 e1 = newVerts[i1] - newVerts[i0];
						Vector3 e2 = newVerts[i2] - newVerts[i0];
						// Godot usa winding CW para frente -> e2 x e1 apunta hacia afuera
						Vector3 fn = e2.Cross(e1);
						if (fn.LengthSquared() < 1e-12f) continue;
						weldNorm[vKeys[i0]] = weldNorm.TryGetValue(vKeys[i0], out var a0) ? a0 + fn : fn;
						weldNorm[vKeys[i1]] = weldNorm.TryGetValue(vKeys[i1], out var a1) ? a1 + fn : fn;
						weldNorm[vKeys[i2]] = weldNorm.TryGetValue(vKeys[i2], out var a2) ? a2 + fn : fn;
					}
					var newNorms = new Vector3[n];
					for (int i = 0; i < n; i++)
					{
						if (weldNorm.TryGetValue(vKeys[i], out var acc) && acc.LengthSquared() > 1e-10f)
						{
							Vector3 sn = acc.Normalized();
							if (sn.Dot(origNorms[i]) < 0.0f) sn = -sn;
							newNorms[i] = origNorms[i].Lerp(sn, 0.78f).Normalized();
						}
						else
						{
							newNorms[i] = origNorms[i];
						}
					}
					modArr[(int)Mesh.ArrayType.Normal] = newNorms;
				}

				defMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, modArr);
				if (s < b.BaseData.SurfaceMaterials.Count && b.BaseData.SurfaceMaterials[s] != null)
				{
					defMesh.SurfaceSetMaterial(defMesh.GetSurfaceCount() - 1, b.BaseData.SurfaceMaterials[s]);
				}
			}

			if (defMesh.GetSurfaceCount() > 0)
			{
				b.Mi.Mesh = defMesh;
				foreach (var sm in b.Mats) b.Mi.SetSurfaceOverrideMaterial(sm.SurfIdx, sm.Mat);
			}
		}
	}

	private void AsegurarSocketsPersonalizacion()
	{
		if (_skeleton == null) return;
		if (_headSocket == null || !GodotObject.IsInstanceValid(_headSocket))
		{
			_headSocket = new BoneAttachment3D { Name = "SocketCabezaCustom", BoneName = "Head" };
			_skeleton.AddChild(_headSocket);
		}
		if (_chestSocket == null || !GodotObject.IsInstanceValid(_chestSocket))
		{
			string bChest = _skeleton.FindBone("UpperChest") >= 0 ? "UpperChest" : "Chest";
			_chestSocket = new BoneAttachment3D { Name = "SocketPechoCustom", BoneName = bChest };
			_skeleton.AddChild(_chestSocket);
		}
		if (_shoulderLSocket == null || !GodotObject.IsInstanceValid(_shoulderLSocket))
		{
			string bShL = _skeleton.FindBone("LeftShoulder") >= 0 ? "LeftShoulder" : "LeftUpperArm";
			_shoulderLSocket = new BoneAttachment3D { Name = "SocketHombroIzq", BoneName = bShL };
			_skeleton.AddChild(_shoulderLSocket);
		}
		if (_shoulderRSocket == null || !GodotObject.IsInstanceValid(_shoulderRSocket))
		{
			string bShR = _skeleton.FindBone("RightShoulder") >= 0 ? "RightShoulder" : "RightUpperArm";
			_shoulderRSocket = new BoneAttachment3D { Name = "SocketHombroDer", BoneName = bShR };
			_skeleton.AddChild(_shoulderRSocket);
		}
		if (_kneeLSocket == null || !GodotObject.IsInstanceValid(_kneeLSocket))
		{
			_kneeLSocket = new BoneAttachment3D { Name = "SocketRodillaIzq", BoneName = "LeftLowerLeg" };
			_skeleton.AddChild(_kneeLSocket);
		}
		if (_kneeRSocket == null || !GodotObject.IsInstanceValid(_kneeRSocket))
		{
			_kneeRSocket = new BoneAttachment3D { Name = "SocketRodillaDer", BoneName = "RightLowerLeg" };
			_skeleton.AddChild(_kneeRSocket);
		}
	}

	public void AplicarPersonalizacionDesdeIndices(
		int hairIdx, int hairCol, int skinCol, int topCol, int botCol, int shoeCol,
		int hatIdx, int glassIdx, int gearIdx, int kneeIdx, int accIdx, int glvIdx, int accCol,
		float bChest = 0.0f, float bWaist = 0.0f, float bHips = 0.0f, float bGlutes = 0.0f, float bThighs = 0.0f, float bShoulders = 0.0f)
	{
		AplicarPersonalizacionAvatar(new AvatarCatalog.AvatarCustomConfig
		{
			HairIdx = hairIdx,
			HairColorIdx = hairCol,
			SkinColorIdx = skinCol,
			TopColorIdx = topCol,
			BottomColorIdx = botCol,
			ShoesColorIdx = shoeCol,
			HatIdx = hatIdx,
			GlassesIdx = glassIdx,
			TopIdx = gearIdx,
			BottomIdx = kneeIdx,
			AccIdx = accIdx,
			GlovesIdx = glvIdx,
			AccColorIdx = accCol,
			BodyChest = bChest,
			BodyWaist = bWaist,
			BodyHips = bHips,
			BodyGlutes = bGlutes,
			BodyThighs = bThighs,
			BodyShoulders = bShoulders,
		});
	}

	public void AplicarPersonalizacionAvatar(AvatarCatalog.AvatarCustomConfig cfg)
	{
		if (_skeleton == null || !GodotObject.IsInstanceValid(_skeleton)) return;
		cfg ??= new AvatarCatalog.AvatarCustomConfig();

		AsegurarMallasConZonas();
		AsegurarSocketsPersonalizacion();

		// Limpiar accesorios 3D montados previamente
		for (int i = 0; i < _gearAttachNodes.Count; i++)
		{
			if (_gearAttachNodes[i] != null && GodotObject.IsInstanceValid(_gearAttachNodes[i]))
			{
				_gearAttachNodes[i].QueueFree();
			}
		}
		_gearAttachNodes.Clear();

		Color? colSkin = ObtenerColorPaleta(AvatarCatalog.PaletaPiel, cfg.SkinColorIdx);
		Color? colHair = ObtenerColorPaleta(AvatarCatalog.PaletaCabello, cfg.HairColorIdx);
		Color? colTop = ObtenerColorPaleta(AvatarCatalog.PaletaRopa, cfg.TopColorIdx);
		Color? colBottom = ObtenerColorPaleta(AvatarCatalog.PaletaRopa, cfg.BottomColorIdx);
		Color? colShoes = ObtenerColorPaleta(AvatarCatalog.PaletaRopa, cfg.ShoesColorIdx);
		Color? colAcc = ObtenerColorPaleta(AvatarCatalog.PaletaRopa, cfg.AccColorIdx);

		int hairIdx = Mathf.Clamp(cfg.HairIdx, 0, AvatarCatalog.NombresCabello.Length - 1);
		int hatIdx = Mathf.Clamp(cfg.HatIdx, 0, AvatarCatalog.NombresGorro.Length - 1);
		int glassIdx = Mathf.Clamp(cfg.GlassesIdx, 0, AvatarCatalog.NombresLentes.Length - 1);
		int accIdx = Mathf.Clamp(cfg.AccIdx, 0, AvatarCatalog.NombresAccesorio.Length - 1);
		int gearIdx = Mathf.Clamp(cfg.TopIdx, 0, AvatarCatalog.NombresEquipamiento.Length - 1);
		int kneeIdx = Mathf.Clamp(cfg.BottomIdx, 0, AvatarCatalog.NombresRodilleras.Length - 1);
		int glvIdx = Mathf.Clamp(cfg.GlovesIdx, 0, AvatarCatalog.NombresGuantes.Length - 1);

		bool ocultarPeloNativo = hairIdx > 0 || hatIdx >= 4; // Ocultar pelo/moños nativos al equipar cabello nuevo o casco cerrado!
		bool ocultarLentesNativos = glassIdx > 0; // "Sin Lentes" (1) o cualquier lente/visor 3D (2..5) REEMPLAZA los lentes nativos de Alfa!
		bool ocultarAudifonosNativos = accIdx == 1 || hatIdx >= 1 || hairIdx >= 1; // Evitar que la diadema roja nativa atraviese cabellos/gorros/audífonos DJ!

		// Ocultar mallas separadas de cabello nativo (avatar_03, avatar_05, avatar_06) cuando se equipa cabello nuevo o casco
		foreach (var mi in _mallasAvatar)
		{
			if (mi == null || !GodotObject.IsInstanceValid(mi)) continue;
			string nl = mi.Name.ToString().ToLowerInvariant();
			if (nl.Contains("hair") && !nl.Contains("eyelash"))
			{
				mi.Visible = !ocultarPeloNativo;
			}
		}

		// Actualizar parámetros del shader de zonas independientes (Piel, Cabello, Camisa, Pantalón, Zapatos, Guantes + islas nativas!)
		Color gloveColor = colAcc ?? new Color(0.14f, 0.15f, 0.18f);
		Color gloveNeon = colAcc ?? new Color(0.16f, 0.90f, 1.00f);
		static Color ToParam(Color? c) => c.HasValue ? new Color(c.Value.R, c.Value.G, c.Value.B, 1.0f) : new Color(1, 1, 1, 0);

		for (int i = 0; i < _zoneMaterials.Count; i++)
		{
			var sm = _zoneMaterials[i];
			if (sm == null || !GodotObject.IsInstanceValid(sm)) continue;
			sm.SetShaderParameter("col_skin", ToParam(colSkin));
			sm.SetShaderParameter("col_hair", ToParam(colHair));
			sm.SetShaderParameter("col_top", ToParam(colTop));
			sm.SetShaderParameter("col_bottom", ToParam(colBottom));
			sm.SetShaderParameter("col_shoes", ToParam(colShoes));
			sm.SetShaderParameter("col_acc", ToParam(colAcc));
			sm.SetShaderParameter("gloves_mode", glvIdx);
			sm.SetShaderParameter("col_gloves", new Vector3(gloveColor.R, gloveColor.G, gloveColor.B));
			sm.SetShaderParameter("col_gloves_neon", new Vector3(gloveNeon.R, gloveNeon.G, gloveNeon.B));
			sm.SetShaderParameter("hide_native_hair", ocultarPeloNativo ? 1.0f : 0.0f);
			sm.SetShaderParameter("hide_native_glasses", ocultarLentesNativos ? 1.0f : 0.0f);
			sm.SetShaderParameter("hide_native_headphones", ocultarAudifonosNativos ? 1.0f : 0.0f);
		}

		// Aplicar deformación corporal proporcional (pecho/senos, cintura/estómago, caderas, trasero, muslos, hombros)
		AplicarDeformacionCorporal(cfg);

		_headSocket.Visible = !EnPrimeraPersona;

		// Calibración exacta por avatar medida directamente contra vértices reales de cráneo, ojos, oídos y hombros
		bool esAlfa = AvatarId == 0;
		float headScale = esAlfa ? 0.96f : 0.87f;

		// 1. Cabello 3D Synty (8 estilos calibrados 1 a 1 sobre la coronilla real — cero cabello flotando ni frente pelada!)
		if (hairIdx >= 1 && hairIdx - 1 < NombresMallasHairExtra.Length)
		{
			Color cHair = colHair ?? new Color(0.16f, 0.10f, 0.07f);
			var matHair = new StandardMaterial3D { AlbedoColor = cHair, Roughness = 0.68f, Metallic = 0.04f };

			// En Operador Alfa, al ocultar su cabello nativo (que en Ch03 forma toda la parte posterior del cráneo)
			// sellamos el hueco trasero con 2 piezas anatómicas sin acercarse jamás a los ojos (Z_world_ojos = +0.098):
			// 1) Casco capilar superior/posterior (color cabello) cubriendo coronilla y occipucio hasta Z_local <= +0.060.
			// 2) Puente occipital/nuca (color piel real del avatar) conectando detrás de las orejas hasta el cuello -> CERO hueco negro en los 8 peinados!
			if (esAlfa)
			{
				Color cSkinAlfa = colSkin ?? new Color(0.84f, 0.65f, 0.53f);
				var matNape = new StandardMaterial3D { AlbedoColor = cSkinAlfa, Roughness = 0.72f, Metallic = 0.02f };

				var scalp = new MeshInstance3D
				{
					Name = "Custom_ScalpCapAlfa",
					Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 18, Rings = 12 },
					MaterialOverride = matHair,
					Position = new Vector3(0.0f, 0.106f, -0.022f),
					Scale = new Vector3(0.090f, 0.096f, 0.086f),
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				};
				_headSocket.AddChild(scalp);
				_gearAttachNodes.Add(scalp);

				var nape = new MeshInstance3D
				{
					Name = "Custom_NapeCapAlfa",
					Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 18, Rings = 12 },
					MaterialOverride = matNape,
					Position = new Vector3(0.0f, 0.044f, -0.022f),
					Scale = new Vector3(0.068f, 0.054f, 0.062f),
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				};
				_headSocket.AddChild(nape);
				_gearAttachNodes.Add(nape);
			}

			// Offset y escala exacta por estilo (verificados visualmente en Godot sobre Alfa, Bravo y Charlie)
			(Vector3 offAlfa, float scAlfa, Vector3 offOtro, float scOtro)[] hairCalib =
			{
				// 0: Hair_LargoSuelto
				(new Vector3(0.0f,  0.008f,  0.014f), 0.94f, new Vector3(0.0f,  0.018f,  0.008f), 0.97f),
				// 1: Hair_ColaLarga
				(new Vector3(0.0f,  0.008f,  0.002f), 0.96f, new Vector3(0.0f,  0.016f,  0.002f), 0.98f),
				// 2: Hair_TrenzaLarga (cierra completamente la frente superior)
				(new Vector3(0.0f, -0.026f,  0.018f), 1.02f, new Vector3(0.0f, -0.012f,  0.012f), 1.00f),
				// 3: Hair_MediaMelena
				(new Vector3(0.0f,  0.006f,  0.008f), 0.95f, new Vector3(0.0f,  0.018f,  0.006f), 0.98f),
				// 4: Hair_Urbano (ojos despejados, flequillo sobre las cejas)
				(new Vector3(0.0f,  0.024f, -0.002f), 0.95f, new Vector3(0.0f,  0.022f,  0.000f), 0.97f),
				// 5: Hair_CortoClasico (cubre coronilla completa en todos los avatares sin tapar ojos)
				(new Vector3(0.0f, -0.006f, -0.018f), 0.92f, new Vector3(0.0f,  0.004f, -0.012f), 0.98f),
				// 6: Hair_Moderno
				(new Vector3(0.0f, -0.004f, -0.006f), 0.94f, new Vector3(0.0f,  0.008f, -0.004f), 0.98f),
				// 7: Hair_CrestaCyber (asentada firme sobre coronilla desde frente hasta nuca)
				(new Vector3(0.0f, -0.048f, -0.008f), 0.91f, new Vector3(0.0f, -0.024f, -0.006f), 0.94f),
			};
			var hc = hairCalib[hairIdx - 1];
			MontarPiezaDePack(
				AvatarCatalog.ObtenerEscenaCabellosModulares(),
				NombresMallasHairExtra[hairIdx - 1],
				_headSocket,
				esAlfa ? hc.offAlfa : hc.offOtro,
				Vector3.One * (esAlfa ? hc.scAlfa : hc.scOtro),
				matHair);
		}

		var packGear = AvatarCatalog.ObtenerEscenaGearPack();
		Color cGear = colAcc ?? new Color(0.20f, 0.24f, 0.30f);
		var matGear = new StandardMaterial3D { AlbedoColor = cGear, Roughness = 0.44f, Metallic = 0.28f };

		// 2. Gorro / Casco 3D (6 estilos reales!)
		if (hatIdx >= 1 && hatIdx - 1 < NombresMallasHat.Length)
		{
			(Vector3 offA, float scA, Vector3 offO, float scO)[] hatCalib =
			{
				(new Vector3(0.0f,  0.042f,  0.016f), 0.72f, new Vector3(0.0f,  0.022f,  0.008f), 0.66f), // Gorra
				(new Vector3(0.0f,  0.022f,  0.010f), 0.74f, new Vector3(0.0f,  0.006f,  0.006f), 0.68f), // Beanie
				(new Vector3(0.0f,  0.024f,  0.006f), 0.74f, new Vector3(0.0f,  0.008f,  0.004f), 0.68f), // Sombrero
				(new Vector3(0.0f,  0.032f,  0.004f), 0.90f, new Vector3(0.0f,  0.018f,  0.000f), 0.82f), // Casco Sci-Fi
				(new Vector3(0.0f,  0.072f,  0.006f), 0.92f, new Vector3(0.0f,  0.052f,  0.002f), 0.84f), // Casco Táctico
				(new Vector3(0.0f,  0.028f,  0.008f), 0.88f, new Vector3(0.0f,  0.014f,  0.004f), 0.80f), // Yelmo
			};
			var htc = hatCalib[hatIdx - 1];
			MontarPiezaDePack(packGear, NombresMallasHat[hatIdx - 1], _headSocket, esAlfa ? htc.offA : htc.offO, Vector3.One * (esAlfa ? htc.scA : htc.scO), matGear);
		}

		// 3. Lentes 3D (idx 0 = Original, idx 1 = Sin Lentes, idx 2 = Lentes Clásicos, idx 3 = Gafas Oscuras; Visor Cyber y Máscara Táctica eliminados)
		if (glassIdx >= 2 && glassIdx - 2 < NombresMallasGlasses.Length)
		{
			int glMeshIdx = glassIdx - 2;
			Vector3 posGl = esAlfa ? new Vector3(0.0f, -0.020f, 0.016f) : new Vector3(0.0f, 0.002f, 0.016f);
			Vector3 scGl = Vector3.One * (esAlfa ? 0.74f : 0.72f);
			MontarPiezaDePack(packGear, NombresMallasGlasses[glMeshIdx], _headSocket, posGl, scGl, matGear, alinearRestHueso: false);
		}

		// 4. Accesorio Facial 3D (SOLO Audífonos DJ colocados exactamente en los oídos reales; Bigote eliminado!)
		if (accIdx == 1)
		{
			// Gear_Acc_Audifonos: X=[-0.136,+0.136], Y=[+0.070,+0.124], Z=[+0.022,+0.055].
			// Orejas reales de Alfa: X=±0.098, Y=+0.074, Z=+0.004; otros avatares: X=±0.088, Y=+0.068, Z=+0.004.
			Vector3 posAud = esAlfa ? new Vector3(0.0f, -0.002f, -0.025f) : new Vector3(0.0f, 0.000f, -0.024f);
			Vector3 scAud = Vector3.One * (esAlfa ? 0.78f : 0.72f);
			MontarPiezaDePack(packGear, "Gear_Acc_Audifonos", _headSocket, posAud, scAud, matGear);
		}

		// 5. Equipamiento / Espalda / Hombreras 3D
		// Usamos el vector 3D exacto deltoides-clavícula (LeftUpperArm - LeftShoulder) para sentar cada hombrera
		// directo sobre la articulación real del deltoides en los 7 avatares (compensando el dY=-3.5cm de Bravo..Eco!).
		Vector3 vArmL = new Vector3(0.072f, 0.0f, 0.0f);
		Vector3 vArmR = new Vector3(-0.072f, 0.0f, 0.0f);
		if (_boneLeftShoulderIdx >= 0 && _boneLeftUpperArmIdx >= 0)
		{
			vArmL = _skeleton.GetBoneGlobalRest(_boneLeftUpperArmIdx).Origin - _skeleton.GetBoneGlobalRest(_boneLeftShoulderIdx).Origin;
		}
		if (_boneRightShoulderIdx >= 0 && _boneRightUpperArmIdx >= 0)
		{
			vArmR = _skeleton.GetBoneGlobalRest(_boneRightUpperArmIdx).Origin - _skeleton.GetBoneGlobalRest(_boneRightShoulderIdx).Origin;
		}

		if (gearIdx == 1)
		{
			MontarPiezaDePack(packGear, "Gear_Back_MochilaCyber", _chestSocket, new Vector3(0.0f, -0.18f, 0.05f), Vector3.One * (esAlfa ? 0.46f : 0.54f), matGear);
		}
		else if (gearIdx == 2)
		{
			MontarPiezaDePack(packGear, "Gear_Back_CapaEscudo", _chestSocket, new Vector3(0.0f, -0.16f, 0.06f), Vector3.One * (esAlfa ? 0.44f : 0.52f), matGear);
		}
		else if (gearIdx == 3)
		{
			// Hombreras Cyber: asentadas directo sobre la copa del deltoides (0 flotación, 0 corte en cuello)
			float scSh = esAlfa ? 0.48f : 0.58f;
			float insetX = esAlfa ? 0.004f : 0.004f;
			float liftY = esAlfa ? 0.026f : 0.030f;
			Vector3 posL = new Vector3(vArmL.X - 0.070f * scSh - insetX, vArmL.Y + liftY - 0.086f * scSh, vArmL.Z - 0.008f * scSh);
			Vector3 posR = new Vector3(vArmR.X + 0.070f * scSh + insetX, vArmR.Y + liftY - 0.086f * scSh, vArmR.Z - 0.008f * scSh);
			MontarPiezaDePack(packGear, "Gear_ShoulderL_Cyber", _shoulderLSocket, posL, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: new Vector3(0.0f, 0.0f, 22.0f));
			MontarPiezaDePack(packGear, "Gear_ShoulderR_Cyber", _shoulderRSocket, posR, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: new Vector3(0.0f, 0.0f, -22.0f));
		}
		else if (gearIdx == 4)
		{
			// Hombreras Tácticas: en el .glb el rostro del zorro apunta a +Z y las colas/cristales a -Z.
			// Las rotamos ±90° en Y para que apunten HACIA LOS LADOS EXTERIORES (±X) sobre el deltoides sin clavarse en la espalda!
			float scSh = esAlfa ? 0.30f : 0.36f;
			Vector3 rotL = new Vector3(0.0f, 90.0f, -8.0f);
			Vector3 rotR = new Vector3(0.0f, -90.0f, 8.0f);
			Basis bL = Basis.FromEuler(new Vector3(Mathf.DegToRad(rotL.X), Mathf.DegToRad(rotL.Y), Mathf.DegToRad(rotL.Z)));
			Basis bR = Basis.FromEuler(new Vector3(Mathf.DegToRad(rotR.X), Mathf.DegToRad(rotR.Y), Mathf.DegToRad(rotR.Z)));
			Vector3 ctrL = new Vector3(0.065f, 0.186f, -0.078f) * scSh;
			Vector3 ctrR = new Vector3(-0.060f, 0.237f, -0.101f) * scSh;
			float outX = esAlfa ? 0.018f : 0.022f;
			float liftY = esAlfa ? 0.044f : 0.048f;
			float fwdZ = esAlfa ? 0.012f : 0.012f;
			Vector3 posL = new Vector3(vArmL.X + outX, vArmL.Y + liftY, vArmL.Z + fwdZ) - (bL * ctrL);
			Vector3 posR = new Vector3(vArmR.X - outX, vArmR.Y + liftY, vArmR.Z + fwdZ) - (bR * ctrR);
			MontarPiezaDePack(packGear, "Gear_ShoulderL_Tact", _shoulderLSocket, posL, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: rotL);
			MontarPiezaDePack(packGear, "Gear_ShoulderR_Tact", _shoulderRSocket, posR, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: rotR);
		}
		else if (gearIdx == 5)
		{
			// Armadura Caballero: copa L ctr=(+0.061,+0.082,+0.027), copa R ctr=(-0.061,+0.097,+0.028)
			float scSh = esAlfa ? 0.46f : 0.56f;
			float insetX = esAlfa ? 0.004f : 0.004f;
			float liftY = esAlfa ? 0.024f : 0.028f;
			Vector3 posL = new Vector3(vArmL.X - 0.061f * scSh - insetX, vArmL.Y + liftY - 0.082f * scSh, vArmL.Z - 0.027f * scSh);
			Vector3 posR = new Vector3(vArmR.X + 0.061f * scSh + insetX, vArmR.Y + liftY - 0.097f * scSh, vArmR.Z - 0.028f * scSh);
			MontarPiezaDePack(packGear, "Gear_Back_CapaEscudo", _chestSocket, new Vector3(0.0f, -0.16f, 0.06f), Vector3.One * (esAlfa ? 0.44f : 0.50f), matGear);
			MontarPiezaDePack(packGear, "Gear_ShoulderL_Kngt", _shoulderLSocket, posL, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: new Vector3(0.0f, 0.0f, 16.0f));
			MontarPiezaDePack(packGear, "Gear_ShoulderR_Kngt", _shoulderRSocket, posR, Vector3.One * scSh, matGear, alinearRestHueso: true, rotExtraDeg: new Vector3(0.0f, 0.0f, -16.0f));
		}

		// 6. Rodilleras 3D (compensando la inversión 180° de LeftLowerLeg / RightLowerLeg para quedar AL FRENTE de la rodilla!)
		if (kneeIdx == 1)
		{
			MontarPiezaDePack(packGear, "Gear_KneeL_Cyber", _kneeLSocket, new Vector3(0.0f, -0.02f, 0.05f), Vector3.One * 0.86f, matGear, alinearRestHueso: true);
			MontarPiezaDePack(packGear, "Gear_KneeR_Cyber", _kneeRSocket, new Vector3(0.0f, -0.02f, 0.05f), Vector3.One * 0.86f, matGear, alinearRestHueso: true);
		}
		else if (kneeIdx == 2)
		{
			MontarPiezaDePack(packGear, "Gear_KneeL_Kngt", _kneeLSocket, new Vector3(0.0f, -0.02f, 0.05f), Vector3.One * 0.84f, matGear, alinearRestHueso: true);
			MontarPiezaDePack(packGear, "Gear_KneeR_Kngt", _kneeRSocket, new Vector3(0.0f, -0.02f, 0.05f), Vector3.One * 0.84f, matGear, alinearRestHueso: true);
		}
	}

	private void MontarPiezaDePack(PackedScene pack, string meshName, Node3D parentSocket, Vector3 localPos, Vector3 localScale, Material matOverride, bool alinearRestHueso = false, Vector3? rotExtraDeg = null)
	{
		if (pack == null || parentSocket == null || !GodotObject.IsInstanceValid(parentSocket)) return;
		var inst = pack.Instantiate<Node3D>();
		var src = inst.FindChild(meshName, true, false) as MeshInstance3D;
		if (src != null && src.Mesh != null)
		{
			Basis rotBase = Basis.Identity;
			if (alinearRestHueso && parentSocket is BoneAttachment3D ba && _skeleton != null)
			{
				int bi = _skeleton.FindBone(ba.BoneName);
				if (bi >= 0) rotBase = _skeleton.GetBoneGlobalRest(bi).Basis.Inverse();
			}
			Basis rotFinal = rotExtraDeg.HasValue
				? rotBase * Basis.FromEuler(new Vector3(Mathf.DegToRad(rotExtraDeg.Value.X), Mathf.DegToRad(rotExtraDeg.Value.Y), Mathf.DegToRad(rotExtraDeg.Value.Z)))
				: rotBase;
			var mi = new MeshInstance3D
			{
				Name = $"Custom_{meshName}",
				Mesh = src.Mesh,
				MaterialOverride = matOverride,
				Transform = new Transform3D(rotFinal.Scaled(localScale), rotBase * localPos),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			parentSocket.AddChild(mi);
			_gearAttachNodes.Add(mi);
		}
		inst.QueueFree();
	}

	private static Color? ObtenerColorPaleta((string Nombre, Color? Color)[] paleta, int idx)
	{
		if (paleta == null || idx <= 0 || idx >= paleta.Length) return null;
		return paleta[idx].Color;
	}

	/// <summary>
	/// Aplica en tiempo real los accesorios (Silenciador, Cargador Ext., Mira+Láser, Compensador) y Skins
	/// comprados/equipados en Sector5SaveManager sobre todas las armas montadas en el avatar.
	/// </summary>
	public void AplicarAccesoriosArmasGuardados()
	{
		for (int i = 0; i < _propsArma.Length; i++)
		{
			if (_propsArma[i] != null && GodotObject.IsInstanceValid(_propsArma[i]))
			{
				AplicarCustomAInstanciaArma(_propsArma[i], i, i < _muzzles.Length ? _muzzles[i] : null);
			}
		}
		if (_propDualDeagleIzq != null && GodotObject.IsInstanceValid(_propDualDeagleIzq))
		{
			AplicarCustomAInstanciaArma(_propDualDeagleIzq, 1, _muzzleDeagleIzq);
		}
		if (_propDualSmgIzq != null && GodotObject.IsInstanceValid(_propDualSmgIzq))
		{
			AplicarCustomAInstanciaArma(_propDualSmgIzq, 2, _muzzleSmgIzq);
		}
		if (_propKatanaMano != null && GodotObject.IsInstanceValid(_propKatanaMano))
		{
			AplicarCustomAInstanciaArma(_propKatanaMano, 19, null);
		}
		if (_katanaSlashMat != null)
		{
			Color est = Sector5SaveManager.ObtenerColorEstelaKatana();
			_katanaSlashMat.AlbedoColor = new Color(est.R, est.G, est.B, 0.84f);
			_katanaSlashMat.Emission = est;
		}
	}

	public static void AplicarCustomAInstanciaArma(Node3D armaRoot, int armaIdx, Node3D muzzleRef = null)
	{
		if (armaRoot == null || !GodotObject.IsInstanceValid(armaRoot)) return;
		var cfg = Sector5SaveManager.ObtenerConfigArma(armaIdx);

		// 1. Limpiar accesorios 3D anteriores
		var oldAcc = armaRoot.FindChild("ArmeriaAccesoriosRoot", false, false);
		if (oldAcc != null && GodotObject.IsInstanceValid(oldAcc)) oldAcc.QueueFree();

		// 2. Aplicar Skin (color + acabado metálico) a todas las mallas base del arma
		int sIdx = Mathf.Clamp(cfg.SkinIdx, 0, Sector5SaveManager.SkinsArma.Length - 1);
		var skin = Sector5SaveManager.SkinsArma[sIdx];
		AplicarSkinRecursivo(armaRoot, skin.Tinte, skin.Metallic, skin.Roughness);

		// 3. Crear contenedor de accesorios 3D
		bool sil = Sector5SaveManager.TieneSilenciadorActivo(armaIdx);
		bool mag = Sector5SaveManager.TieneCargadorExtActivo(armaIdx);
		bool opt = Sector5SaveManager.TieneMiraLaserActiva(armaIdx);
		bool cmp = Sector5SaveManager.TieneCompensadorActivo(armaIdx);
		if (!sil && !mag && !opt && !cmp && armaIdx != 19) return;

		var accRoot = new Node3D { Name = "ArmeriaAccesoriosRoot" };
		armaRoot.AddChild(accRoot);

		// Calcular posición de boca y dirección hacia adelante en el espacio local del arma
		Vector3 posBoca = muzzleRef != null && GodotObject.IsInstanceValid(muzzleRef)
			? muzzleRef.Position
			: EstimarBocaLocalArma(armaIdx);
		Vector3 dirFwd = (armaIdx == 3) ? Vector3.Back : Vector3.Forward; // Sniper .50 tiene cañón hacia +Z en local

		var matNegroMate = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.11f, 0.13f), Metallic = 0.65f, Roughness = 0.34f };
		var matOroAcc = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.78f, 0.22f), Metallic = 0.85f, Roughness = 0.25f };
		var matLente = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.18f, 0.92f, 1.0f, 0.85f),
			EmissionEnabled = true,
			Emission = new Color(0.18f, 0.92f, 1.0f),
			EmissionEnergyMultiplier = 2.2f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};
		var matLaser = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.16f, 0.20f, 0.58f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.14f, 0.18f),
			EmissionEnergyMultiplier = 2.8f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};

		float escAcc = armaIdx == 3 ? 1.45f : (armaIdx == 1 || armaIdx == 16 ? 0.82f : 1.0f);

		if (sil)
		{
			float lenSil = 0.17f * escAcc;
			var silCyl = new MeshInstance3D
			{
				Name = "Acc_Silenciador",
				Mesh = new CylinderMesh { TopRadius = 0.019f * escAcc, BottomRadius = 0.021f * escAcc, Height = lenSil, RadialSegments = 12 },
				Position = posBoca + dirFwd * (lenSil * 0.45f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = matNegroMate,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			accRoot.AddChild(silCyl);
			var anillo = new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.0215f * escAcc, BottomRadius = 0.0215f * escAcc, Height = 0.016f * escAcc, RadialSegments = 12 },
				Position = posBoca + dirFwd * (lenSil * 0.82f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = matOroAcc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			accRoot.AddChild(anillo);
		}

		if (cmp)
		{
			float offCmp = sil ? 0.18f * escAcc : 0.035f * escAcc;
			var compBox = new MeshInstance3D
			{
				Name = "Acc_Compensador",
				Mesh = new BoxMesh { Size = new Vector3(0.038f * escAcc, 0.032f * escAcc, 0.062f * escAcc) },
				Position = posBoca + dirFwd * offCmp,
				MaterialOverride = matOroAcc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			accRoot.AddChild(compBox);
		}

		if (opt)
		{
			Vector3 posMira = new Vector3(posBoca.X, posBoca.Y + 0.052f * escAcc, posBoca.Z * 0.30f);
			var cuerpoMira = new MeshInstance3D
			{
				Name = "Acc_MiraHolo",
				Mesh = new BoxMesh { Size = new Vector3(0.038f * escAcc, 0.042f * escAcc, 0.088f * escAcc) },
				Position = posMira,
				MaterialOverride = matNegroMate,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			accRoot.AddChild(cuerpoMira);
			var lente = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.030f * escAcc, 0.028f * escAcc, 0.008f * escAcc) },
				Position = posMira + dirFwd * (0.044f * escAcc),
				MaterialOverride = matLente,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			accRoot.AddChild(lente);

			// Módulo láser + haz visible corto
			Vector3 posLaserMod = posBoca + new Vector3(0.026f * escAcc, -0.012f * escAcc, -dirFwd.Z * 0.10f * escAcc);
			accRoot.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.022f * escAcc, 0.020f * escAcc, 0.058f * escAcc) },
				Position = posLaserMod,
				MaterialOverride = matNegroMate,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			float hazLen = 0.85f;
			accRoot.AddChild(new MeshInstance3D
			{
				Name = "Acc_HazLaser",
				Mesh = new CylinderMesh { TopRadius = 0.0022f, BottomRadius = 0.0022f, Height = hazLen, RadialSegments = 6 },
				Position = posLaserMod + dirFwd * (hazLen * 0.5f + 0.03f),
				RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
				MaterialOverride = matLaser,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		if (mag)
		{
			Vector3 posMag = new Vector3(posBoca.X, posBoca.Y - 0.105f * escAcc, posBoca.Z * 0.34f);
			accRoot.AddChild(new MeshInstance3D
			{
				Name = "Acc_CargadorExt",
				Mesh = new BoxMesh { Size = new Vector3(0.032f * escAcc, 0.135f * escAcc, 0.054f * escAcc) },
				Position = posMag,
				RotationDegrees = new Vector3(12.0f * -dirFwd.Z, 0.0f, 0.0f),
				MaterialOverride = matNegroMate,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			accRoot.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.038f * escAcc, 0.024f * escAcc, 0.062f * escAcc) },
				Position = posMag + new Vector3(0.0f, -0.068f * escAcc, 0.0f),
				MaterialOverride = matOroAcc,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}

		if (armaIdx == 19)
		{
			// Filo brillante de Katana con el color de estela elegido!
			Color est = Sector5SaveManager.ObtenerColorEstelaKatana();
			var matFilo = new StandardMaterial3D
			{
				AlbedoColor = new Color(est.R, est.G, est.B, 0.72f),
				EmissionEnabled = true,
				Emission = est,
				EmissionEnergyMultiplier = 2.6f,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				BlendMode = BaseMaterial3D.BlendModeEnum.Add,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			};
			accRoot.AddChild(new MeshInstance3D
			{
				Name = "Acc_FiloKatanaGlow",
				Mesh = new BoxMesh { Size = new Vector3(0.008f, 0.72f, 0.032f) },
				Position = new Vector3(0.0f, 0.44f, -0.015f),
				MaterialOverride = matFilo,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
	}

	private static void AplicarSkinRecursivo(Node n, Color? tinte, float metallic, float roughness)
	{
		if (n.Name == "ArmeriaAccesoriosRoot" || n.Name == "KatanaSlashArcVfx") return;
		if (n is MeshInstance3D mi && mi.Mesh != null)
		{
			int sc = mi.Mesh.GetSurfaceCount();
			if (!tinte.HasValue)
			{
				for (int s = 0; s < sc; s++) mi.SetSurfaceOverrideMaterial(s, null);
			}
			else
			{
				for (int s = 0; s < sc; s++)
				{
					var baseMat = mi.Mesh.SurfaceGetMaterial(s) as StandardMaterial3D;
					var dup = baseMat != null ? (StandardMaterial3D)baseMat.Duplicate() : new StandardMaterial3D();
					dup.AlbedoColor = tinte.Value;
					if (metallic >= 0.0f) dup.Metallic = metallic;
					if (roughness >= 0.0f) dup.Roughness = roughness;
					mi.SetSurfaceOverrideMaterial(s, dup);
				}
			}
		}
		foreach (Node c in n.GetChildren()) AplicarSkinRecursivo(c, tinte, metallic, roughness);
	}

	private static Vector3 EstimarBocaLocalArma(int armaIdx) => armaIdx switch
	{
		0 => new Vector3(-0.0044f, 0.0729f, -0.5984f),
		1 => new Vector3(0.0052f, 0.0874f, -0.201f),
		2 => new Vector3(0.0006f, 0.1538f, -0.260f),
		3 => new Vector3(0.0f, 0.045f, 0.628f),
		4 => new Vector3(0.001f, -0.0935f, -0.684f),
		5 => new Vector3(0.0368f, 0.0564f, -0.6912f),
		7 => new Vector3(0.0f, 0.085f, -0.827f),
		8 => new Vector3(0.0f, 0.04f, -0.26f),
		9 => new Vector3(0.0f, 0.04f, -0.72f),
		10 => new Vector3(0.0f, 0.03f, -0.68f),
		16 => new Vector3(0.0f, 0.0727f, -0.263f),
		_ => new Vector3(0.0f, 0.04f, -0.25f),
	};

	/// <summary>
	/// Construye una vista previa 3D centrada y auto-escalada de cualquier arma (0..19) con sus accesorios y skin reales
	/// para la pestaña ARMERÍA del Menú de Inicio.
	/// </summary>
	public static Node3D ConstruirPreviewArma3D(int armaIdx)
	{
		var piv = new Node3D { Name = $"PreviewArma_{armaIdx}" };
		Node3D mod = null;
		string ruta = armaIdx switch
		{
			0 => AvatarCatalog.RutaRifleM16,
			1 => AvatarCatalog.RutaDesertEagle,
			2 => AvatarCatalog.RutaSmg,
			3 => AvatarCatalog.RutaSniper50Cal,
			4 => AvatarCatalog.RutaMinigun,
			5 => AvatarCatalog.RutaFlamethrower,
			6 => AvatarCatalog.RutaChainsaw,
			7 => AvatarCatalog.RutaTwinDshk,
			8 => AvatarCatalog.RutaGrappleGun,
			16 => AvatarCatalog.RutaRevolver,
			17 => AvatarCatalog.RutaCuchillo,
			18 => AvatarCatalog.RutaPalanca,
			19 => AvatarCatalog.RutaKatana,
			_ => ""
		};

		if (!string.IsNullOrEmpty(ruta))
		{
			var ps = AvatarCatalog.ObtenerEscenaArma(ruta);
			if (ps != null) mod = ps.Instantiate<Node3D>();
			if (mod != null && armaIdx == 3) AlargarCanonSniper50(mod);
			if (mod != null && armaIdx == 7)
			{
				FiltrarMallasRecursivo(mod, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Object_28", "Object_26", "Object_24", "Object_4", "Object_10" });
			}
		}
		else
		{
			var box = new BoxMesh { Size = Vector3.One };
			var matMetal = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.22f, 0.25f), Roughness = 0.42f, Metallic = 0.58f };
			var matRpgTubo = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.32f, 0.20f), Roughness = 0.62f };
			var matC4 = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.23f), Roughness = 0.72f };
			var matLed = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.16f, 0.12f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
			var matMadera = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.27f, 0.14f), Roughness = 0.78f };

			mod = armaIdx switch
			{
				9 => CrearPreviewRpg(box, matRpgTubo, matMetal, matMadera),
				10 => CrearPreviewAtgm(box, matRpgTubo, matMetal),
				11 => CrearModeloC4(box, matC4, matLed),
				12 => CrearModeloM67(box, matRpgTubo, matMetal, matLed),
				13 => CrearModeloRkg3(box),
				14 => CrearPreviewSatelite(box, matMetal),
				_ => CrearModeloHumoM18(),
			};
		}

		if (mod == null) mod = new Node3D();
		AplicarCustomAInstanciaArma(mod, armaIdx, null);
		ConfigurarSombrasRecursivo(mod, GeometryInstance3D.ShadowCastingSetting.Off);

		// Auto-encuadrar midiendo AABB combinada de todas las mallas
		bool hasAabb = false;
		Aabb bounds = new();
		CalcularAabbLocalRecursivo(mod, Transform3D.Identity, ref bounds, ref hasAabb);
		if (hasAabb)
		{
			float maxDim = Mathf.Max(0.12f, Mathf.Max(bounds.Size.X, Mathf.Max(bounds.Size.Y, bounds.Size.Z)));
			float esc = 1.45f / maxDim;
			Vector3 centro = bounds.GetCenter();
			mod.Scale = Vector3.One * esc;
			mod.Position = -centro * esc;
			if (armaIdx == 17 || armaIdx == 18 || armaIdx == 19)
			{
				// Inclinar armas blancas diagonalmente para que luzcan épicas en la vitrina 3D!
				piv.RotationDegrees = new Vector3(0.0f, 0.0f, -38.0f);
			}
			else
			{
				piv.RotationDegrees = new Vector3(0.0f, 90.0f, 0.0f);
			}
		}
		piv.AddChild(mod);
		return piv;
	}

	private static Node3D CrearPreviewRpg(BoxMesh box, StandardMaterial3D matTubo, StandardMaterial3D matMetal, StandardMaterial3D matMadera)
	{
		var n = new Node3D();
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.095f, 0.095f, 0.92f), Position = new Vector3(0.0f, 0.04f, -0.05f), MaterialOverride = matTubo });
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.145f, 0.145f, 0.24f), Position = new Vector3(0.0f, 0.04f, -0.58f), MaterialOverride = matMetal });
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.055f, 0.13f, 0.06f), Position = new Vector3(0.0f, -0.06f, -0.15f), MaterialOverride = matMadera });
		return n;
	}

	private static Node3D CrearPreviewAtgm(BoxMesh box, StandardMaterial3D matTubo, StandardMaterial3D matMetal)
	{
		var n = new Node3D();
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.13f, 0.13f, 0.92f), Position = new Vector3(0.0f, 0.03f, -0.06f), MaterialOverride = matTubo });
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.17f, 0.17f, 0.21f), Position = new Vector3(0.0f, 0.03f, -0.55f), MaterialOverride = matMetal });
		return n;
	}

	private static Node3D CrearPreviewSatelite(BoxMesh box, StandardMaterial3D matMetal)
	{
		var n = new Node3D();
		var matPant = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.85f, 1.0f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.22f, 0.14f, 0.028f), MaterialOverride = matMetal });
		n.AddChild(new MeshInstance3D { Mesh = box, Scale = new Vector3(0.18f, 0.10f, 0.01f), Position = new Vector3(0.0f, 0.0f, 0.016f), MaterialOverride = matPant });
		return n;
	}

	private void CachearPiezasMecanicasAkimbo()
	{
		if (_propsArma[1] != null)
		{
			_deSlideR = _propsArma[1].FindChild("Barrel_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deHammerR = _propsArma[1].FindChild("Back_Hammer_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deMagR = _propsArma[1].FindChild("Magazine_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deBulletR = _propsArma[1].FindChild("DesertEagle44Bullet_Lowpoly_DesertEagle_0", true, false) as Node3D;
			if (_deSlideR != null) _deSlideRRest = _deSlideR.Position;
			if (_deHammerR != null) _deHammerRRest = _deHammerR.Basis;
			if (_deMagR != null) _deMagRRest = _deMagR.Position;
			if (_deBulletR != null) _deBulletRRest = _deBulletR.Position;
		}
		if (_propDualDeagleIzq != null)
		{
			_deSlideL = _propDualDeagleIzq.FindChild("Barrel_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deHammerL = _propDualDeagleIzq.FindChild("Back_Hammer_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deMagL = _propDualDeagleIzq.FindChild("Magazine_Lowpoly_DesertEagle_0", true, false) as Node3D;
			_deBulletL = _propDualDeagleIzq.FindChild("DesertEagle44Bullet_Lowpoly_DesertEagle_0", true, false) as Node3D;
			if (_deSlideL != null) _deSlideLRest = _deSlideL.Position;
			if (_deHammerL != null) _deHammerLRest = _deHammerL.Basis;
			if (_deMagL != null) _deMagLRest = _deMagL.Position;
			if (_deBulletL != null) _deBulletLRest = _deBulletL.Position;
		}
		if (_propsArma[2] != null)
		{
			_smgBoltR = _propsArma[2].FindChild("bolt_smg2_0", true, false) as Node3D;
			_smgMagR = _propsArma[2].FindChild("mag_smg2_0", true, false) as Node3D;
			_smgBulletR = _propsArma[2].FindChild("bullet_smg2_0", true, false) as Node3D;
			if (_smgBoltR != null) _smgBoltRRest = _smgBoltR.Position;
			if (_smgMagR != null) _smgMagRRest = _smgMagR.Position;
			if (_smgBulletR != null) _smgBulletRRest = _smgBulletR.Position;
		}
		if (_propDualSmgIzq != null)
		{
			_smgBoltL = _propDualSmgIzq.FindChild("bolt_smg2_0", true, false) as Node3D;
			_smgMagL = _propDualSmgIzq.FindChild("mag_smg2_0", true, false) as Node3D;
			_smgBulletL = _propDualSmgIzq.FindChild("bullet_smg2_0", true, false) as Node3D;
			if (_smgBoltL != null) _smgBoltLRest = _smgBoltL.Position;
			if (_smgMagL != null) _smgMagLRest = _smgMagL.Position;
			if (_smgBulletL != null) _smgBulletLRest = _smgBulletL.Position;
		}
	}

	private static void AsegurarRecursosFxAkimbo()
	{
		if (_akimboDroppedMagMesh != null) return;
		_akimboDroppedMagMesh = new BoxMesh { Size = new Vector3(0.022f, 0.135f, 0.046f) };
		_akimboDroppedMagMat = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.11f, 0.12f, 0.14f, 1.0f),
			Metallic = 0.72f,
			Roughness = 0.34f,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};
		_akimboCasingMesh = new CylinderMesh { TopRadius = 0.0065f, BottomRadius = 0.0065f, Height = 0.033f };
		_akimboCasingMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.96f, 0.78f, 0.26f, 0.96f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha
		};
	}

	private void AplicarTransformAkimboEstiloOss(WeaponRigDef def, Vector3 off1p, Vector3 extraLocalOffset)
	{
		bool esDeagle = _armaActual == 1;
		Node3D gunR = esDeagle ? _propsArma[1] : _propsArma[2];
		Node3D gunL = esDeagle ? _propDualDeagleIzq : _propDualSmgIzq;
		if (gunR == null && gunL == null) return;

		bool en1P = EnPrimeraPersona && !_modoPreview;
		bool recargando = _akimboReloadTimer > 0.0f && !_modoPreview;
		float reloadP = recargando ? (1.0f - Mathf.Clamp(_akimboReloadTimer / Mathf.Max(0.01f, _akimboReloadDur), 0.0f, 1.0f)) : 0.0f;
		float adsW = recargando ? 0.0f : _akimboAdsBlend;
		float breathY = Mathf.Sin(_akimboIdleTime) * (en1P ? 0.0020f : 0.0055f) * (1.0f - adsW * 0.65f);

		// Convergencia ADS estilo o_s_s: ambas armas se acercan suavemente hacia el centro, suben ligeramente e inclinan ±5° (1P) / ±7° (3P)
		float inX = (en1P ? 0.028f : 0.044f) * adsW;
		float upY = (en1P ? 0.020f : 0.046f) * adsW + breathY;
		float fwdZ = (en1P ? -0.045f : -0.036f) * adsW;
		float cantExtraDeg = (en1P ? 5.0f : 7.0f) * adsW;

		// Retroceso alternado independiente estilo o_s_s (curva pow(r, 0.65): patada atrás + subida + elevación de boca 13.5° en 1P / 19° en 3P)
		float kr = Mathf.Pow(_akimboRecoilR, en1P ? 0.65f : 0.62f);
		float kl = Mathf.Pow(_akimboRecoilL, en1P ? 0.65f : 0.62f);
		float kickUp = en1P ? 0.012f : 0.046f;
		float kickBack = en1P ? 0.031f : 0.068f;
		float kickPitchDeg = en1P ? 13.5f : 19.0f;
		if (!esDeagle)
		{
			// Dual SMGs 9mm: mismo feeling Akimbo o_s_s con golpe ágil para ráfagas rápidas
			kickUp *= 0.62f;
			kickBack *= 0.66f;
			kickPitchDeg *= 0.58f;
		}

		Vector3 posR = def.Pos + off1p + extraLocalOffset + new Vector3(-inX, upY + kickUp * kr, fwdZ + kickBack * kr);
		Vector3 posL = new Vector3(-def.Pos.X + inX, def.Pos.Y + off1p.Y + upY + kickUp * kl, def.Pos.Z + off1p.Z + extraLocalOffset.Z + fwdZ + kickBack * kl);
		Vector3 rotR = new Vector3(def.RotDeg.X + kickPitchDeg * kr, def.RotDeg.Y, def.RotDeg.Z - cantExtraDeg);
		Vector3 rotL = new Vector3(def.RotDeg.X + kickPitchDeg * kl, -def.RotDeg.Y, -def.RotDeg.Z + cantExtraDeg);

		// Coreografía de recarga Akimbo en 3 fases exacta de o_s_s (0..0.30 inclinar y expulsar, 0.30..0.68 bajar al cinturón y encajar, 0.68..1.0 subir y montar corredera/cerrojo)
		if (recargando)
		{
			Vector3 offEjectR = new Vector3(-0.032f, 0.065f, 0.045f);
			Vector3 offEjectL = new Vector3(0.032f, 0.065f, 0.045f);
			Vector3 rotEjectR = new Vector3(36.0f, -12.0f, -26.0f);
			Vector3 rotEjectL = new Vector3(36.0f, 12.0f, 26.0f);

			Vector3 offBeltR = new Vector3(-0.020f, -0.25f, 0.12f);
			Vector3 offBeltL = new Vector3(0.020f, -0.25f, 0.12f);
			Vector3 rotBeltR = new Vector3(14.0f, -8.0f, -18.0f);
			Vector3 rotBeltL = new Vector3(14.0f, 8.0f, 18.0f);

			Vector3 offRackR = new Vector3(-0.015f, 0.032f, 0.025f);
			Vector3 offRackL = new Vector3(0.015f, 0.032f, 0.025f);
			Vector3 rotRackR = new Vector3(12.0f, 0.0f, -10.0f);
			Vector3 rotRackL = new Vector3(12.0f, 0.0f, 10.0f);

			if (reloadP < 0.30f)
			{
				float t1 = SmoothStep01(0.0f, 0.24f, reloadP);
				posR += Vector3.Zero.Lerp(offEjectR, t1);
				posL += Vector3.Zero.Lerp(offEjectL, t1);
				rotR = rotR.Lerp(rotEjectR, t1);
				rotL = rotL.Lerp(rotEjectL, t1);
				if (reloadP >= 0.12f && !_akimboMagDropped)
				{
					_akimboMagDropped = true;
					SpawnearCargadoresAkimbo(gunR, gunL);
				}
			}
			else if (reloadP < 0.68f)
			{
				float t2 = SmoothStep01(0.30f, 0.48f, reloadP);
				float slam = Mathf.Sin(Mathf.Clamp((reloadP - 0.46f) / 0.14f, 0.0f, 1.0f) * Mathf.Pi) * 0.028f;
				posR += offEjectR.Lerp(offBeltR + new Vector3(0.0f, -slam, 0.0f), t2);
				posL += offEjectL.Lerp(offBeltL + new Vector3(0.0f, -slam, 0.0f), t2);
				rotR = rotEjectR.Lerp(rotBeltR, t2);
				rotL = rotEjectL.Lerp(rotBeltL, t2);
			}
			else
			{
				float t3a = SmoothStep01(0.68f, 0.82f, reloadP);
				float t3b = SmoothStep01(0.82f, 0.98f, reloadP);
				posR += offBeltR.Lerp(offRackR, t3a).Lerp(Vector3.Zero, t3b);
				posL += offBeltL.Lerp(offRackL, t3a).Lerp(Vector3.Zero, t3b);
				rotR = rotBeltR.Lerp(rotRackR, t3a).Lerp(rotR, t3b);
				rotL = rotBeltL.Lerp(rotRackL, t3a).Lerp(rotL, t3b);
			}
		}

		if (gunR != null)
		{
			gunR.Position = posR;
			gunR.RotationDegrees = rotR;
		}
		if (gunL != null)
		{
			gunL.Position = posL;
			gunL.RotationDegrees = rotL;
		}
	}

	private void ActualizarPiezasMecanicasAkimbo()
	{
		bool recargando = _akimboReloadTimer > 0.0f && !_modoPreview;
		float reloadP = recargando ? (1.0f - Mathf.Clamp(_akimboReloadTimer / Mathf.Max(0.01f, _akimboReloadDur), 0.0f, 1.0f)) : 0.0f;

		if (_armaActual == 1 || _akimboRecoilR > 0.001f || _akimboRecoilL > 0.001f)
		{
			float blowR = recargando ? EvaluarSlideRecarga(reloadP) : Mathf.Clamp(_akimboRecoilR * 1.35f, 0.0f, 1.0f);
			float blowL = recargando ? EvaluarSlideRecarga(reloadP) : Mathf.Clamp(_akimboRecoilL * 1.35f, 0.0f, 1.0f);
			if (_deSlideR != null && GodotObject.IsInstanceValid(_deSlideR))
				_deSlideR.Position = _deSlideRRest + new Vector3(0.0f, 0.0f, -0.18f * blowR);
			if (_deSlideL != null && GodotObject.IsInstanceValid(_deSlideL))
				_deSlideL.Position = _deSlideLRest + new Vector3(0.0f, 0.0f, -0.18f * blowL);
			if (_deHammerR != null && GodotObject.IsInstanceValid(_deHammerR))
				_deHammerR.Basis = _deHammerRRest * Basis.FromEuler(new Vector3(Mathf.DegToRad(38.0f) * Mathf.Pow(_akimboRecoilR, 0.65f), 0.0f, 0.0f));
			if (_deHammerL != null && GodotObject.IsInstanceValid(_deHammerL))
				_deHammerL.Basis = _deHammerLRest * Basis.FromEuler(new Vector3(Mathf.DegToRad(38.0f) * Mathf.Pow(_akimboRecoilL, 0.65f), 0.0f, 0.0f));

			EvaluarMagRecarga(recargando, reloadP, out bool magVis, out float magDropT);
			Vector3 deMagOff = new Vector3(0.0f, -0.52f * magDropT, -0.08f * magDropT);
			if (_deMagR != null && GodotObject.IsInstanceValid(_deMagR)) { _deMagR.Visible = magVis; _deMagR.Position = _deMagRRest + deMagOff; }
			if (_deMagL != null && GodotObject.IsInstanceValid(_deMagL)) { _deMagL.Visible = magVis; _deMagL.Position = _deMagLRest + deMagOff; }
			if (_deBulletR != null && GodotObject.IsInstanceValid(_deBulletR)) { _deBulletR.Visible = magVis; _deBulletR.Position = _deBulletRRest + deMagOff; }
			if (_deBulletL != null && GodotObject.IsInstanceValid(_deBulletL)) { _deBulletL.Visible = magVis; _deBulletL.Position = _deBulletLRest + deMagOff; }
		}

		if (_armaActual == 2 || _akimboRecoilR > 0.001f || _akimboRecoilL > 0.001f)
		{
			float boltR = recargando ? EvaluarSlideRecarga(reloadP) : Mathf.Clamp(_akimboRecoilR * 1.35f, 0.0f, 1.0f);
			float boltL = recargando ? EvaluarSlideRecarga(reloadP) : Mathf.Clamp(_akimboRecoilL * 1.35f, 0.0f, 1.0f);
			if (_smgBoltR != null && GodotObject.IsInstanceValid(_smgBoltR))
				_smgBoltR.Position = _smgBoltRRest + new Vector3(0.0f, 0.0f, -4.4f * boltR);
			if (_smgBoltL != null && GodotObject.IsInstanceValid(_smgBoltL))
				_smgBoltL.Position = _smgBoltLRest + new Vector3(0.0f, 0.0f, -4.4f * boltL);

			EvaluarMagRecarga(recargando, reloadP, out bool magVisS, out float magDropS);
			Vector3 smgMagOff = new Vector3(0.0f, -11.5f * magDropS, -0.8f * magDropS);
			if (_smgMagR != null && GodotObject.IsInstanceValid(_smgMagR)) { _smgMagR.Visible = magVisS; _smgMagR.Position = _smgMagRRest + smgMagOff; }
			if (_smgMagL != null && GodotObject.IsInstanceValid(_smgMagL)) { _smgMagL.Visible = magVisS; _smgMagL.Position = _smgMagLRest + smgMagOff; }
			if (_smgBulletR != null && GodotObject.IsInstanceValid(_smgBulletR)) { _smgBulletR.Visible = magVisS; _smgBulletR.Position = _smgBulletRRest + smgMagOff; }
			if (_smgBulletL != null && GodotObject.IsInstanceValid(_smgBulletL)) { _smgBulletL.Visible = magVisS; _smgBulletL.Position = _smgBulletLRest + smgMagOff; }
		}
	}

	private static float EvaluarSlideRecarga(float reloadP)
	{
		if (reloadP >= 0.12f && reloadP < 0.84f) return SmoothStep01(0.12f, 0.22f, reloadP) * 0.85f;
		if (reloadP >= 0.84f && reloadP < 0.94f) return (1.0f - SmoothStep01(0.84f, 0.93f, reloadP)) * 1.0f;
		return 0.0f;
	}

	private static void EvaluarMagRecarga(bool recargando, float reloadP, out bool visible, out float dropT)
	{
		visible = true;
		dropT = 0.0f;
		if (!recargando) return;
		if (reloadP >= 0.05f && reloadP < 0.14f)
		{
			dropT = (reloadP - 0.05f) / 0.09f;
		}
		else if (reloadP >= 0.14f && reloadP < 0.50f)
		{
			visible = false;
			dropT = 1.0f;
		}
		else if (reloadP >= 0.50f && reloadP < 0.64f)
		{
			dropT = 1.0f - SmoothStep01(0.50f, 0.64f, reloadP);
		}
	}

	private void SpawnearCasquilloAkimbo(bool fueDer)
	{
		if (_modoPreview || !IsInsideTree()) return;
		Node root = GetTree()?.CurrentScene;
		if (root == null) return;
		Node3D srcGun = _armaActual == 1
			? (fueDer ? _propsArma[1] : _propDualDeagleIzq)
			: (fueDer ? _propsArma[2] : _propDualSmgIzq);
		if (srcGun == null || !GodotObject.IsInstanceValid(srcGun)) return;

		AsegurarRecursosFxAkimbo();
		var casing = new MeshInstance3D
		{
			Mesh = _akimboCasingMesh,
			MaterialOverride = _akimboCasingMat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			TopLevel = true
		};
		root.AddChild(casing);

		Vector3 ejectPos = srcGun.GlobalTransform * new Vector3(fueDer ? 0.018f : -0.018f, 0.068f, -0.04f);
		casing.GlobalPosition = ejectPos;
		float sideSign = fueDer ? 1.0f : -1.0f;
		Vector3 vel = GlobalTransform.Basis.X * (sideSign * (float)GD.RandRange(1.7, 2.5))
			+ Vector3.Up * (float)GD.RandRange(1.4, 2.1)
			+ GlobalTransform.Basis.Z * (float)GD.RandRange(0.1, 0.45);
		Vector3 spin = new Vector3((float)GD.RandRange(14.0, 22.0), (float)GD.RandRange(8.0, 16.0), sideSign * 18.0f);

		var tw = casing.CreateTween();
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!GodotObject.IsInstanceValid(casing)) return;
			casing.GlobalPosition = ejectPos + vel * t + new Vector3(0.0f, -4.9f * t * t, 0.0f);
			casing.GlobalRotation = spin * t;
		}), 0.0f, 0.40f, 0.40f);
		tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(casing)) casing.QueueFree(); }));
	}

	private void SpawnearCargadoresAkimbo(Node3D gunR, Node3D gunL)
	{
		if (_modoPreview || !IsInsideTree()) return;
		Node root = GetTree()?.CurrentScene;
		if (root == null) return;
		AsegurarRecursosFxAkimbo();
		float floorY = GlobalPosition.Y + 0.025f;

		for (int s = 0; s < 2; s++)
		{
			Node3D srcGun = s == 0 ? gunR : gunL;
			if (srcGun == null || !GodotObject.IsInstanceValid(srcGun)) continue;
			var matCopy = (StandardMaterial3D)_akimboDroppedMagMat.Duplicate();
			var magDrop = new MeshInstance3D
			{
				Mesh = _akimboDroppedMagMesh,
				MaterialOverride = matCopy,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				TopLevel = true
			};
			root.AddChild(magDrop);

			Vector3 startPos = srcGun.GlobalTransform * new Vector3(0.0f, -0.055f, 0.01f);
			magDrop.GlobalPosition = startPos;
			magDrop.GlobalBasis = srcGun.GlobalTransform.Basis.Orthonormalized();
			float sideSign = s == 0 ? 1.0f : -1.0f;
			Vector3 initVel = GlobalTransform.Basis.X * (sideSign * (float)GD.RandRange(0.45, 0.72))
				- GlobalTransform.Basis.Z * (float)GD.RandRange(0.15, 0.35)
				+ Vector3.Down * 0.55f;
			Vector3 spin = new Vector3((float)GD.RandRange(6.5, 9.5), (float)GD.RandRange(-4.0, 4.0), sideSign * (float)GD.RandRange(4.5, 7.5));
			Vector3 baseEuler = magDrop.GlobalRotation;

			var tw = magDrop.CreateTween();
			tw.TweenMethod(Callable.From<float>(t =>
			{
				if (!GodotObject.IsInstanceValid(magDrop)) return;
				Vector3 pos = startPos + initVel * t + new Vector3(0.0f, -4.9f * t * t, 0.0f);
				if (pos.Y < floorY)
				{
					float overT = Mathf.Max(t - 0.42f, 0.0f);
					float bounce = Mathf.Abs(Mathf.Sin(overT * 9.5f)) * Mathf.Exp(-overT * 5.5f) * 0.09f;
					pos.Y = floorY + bounce;
					magDrop.GlobalRotation = new Vector3(Mathf.DegToRad(88.0f), baseEuler.Y + spin.Y * 0.5f, sideSign * Mathf.DegToRad(15.0f));
				}
				else
				{
					magDrop.GlobalRotation = baseEuler + spin * t;
				}
				magDrop.GlobalPosition = pos;
				if (t > 0.95f)
				{
					Color c = matCopy.AlbedoColor;
					c.A = Mathf.Clamp((1.35f - t) / 0.40f, 0.0f, 1.0f);
					matCopy.AlbedoColor = c;
				}
			}), 0.0f, 1.35f, 1.35f);
			tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(magDrop)) magDrop.QueueFree(); }));
		}
	}

	private static void CalcularAabbLocalRecursivo(Node n, Transform3D xform, ref Aabb acc, ref bool hasAny)
	{
		Transform3D cur = xform;
		if (n is Node3D n3) cur = xform * n3.Transform;
		if (n is MeshInstance3D mi && mi.Visible && mi.Mesh != null)
		{
			Aabb local = mi.Mesh.GetAabb();
			for (int i = 0; i < 8; i++)
			{
				Vector3 p = cur * local.GetEndpoint(i);
				if (!hasAny) { acc = new Aabb(p, Vector3.Zero); hasAny = true; }
				else acc = acc.Expand(p);
			}
		}
		foreach (Node c in n.GetChildren()) CalcularAabbLocalRecursivo(c, cur, ref acc, ref hasAny);
	}
}

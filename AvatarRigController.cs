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
		// [1] Dual Desert Eagle (Akimbo simétrico estilo o_s_s: armas metidas hacia adentro de las palmas y dedos alineados con el armazón)
		new()
		{
			Pos = new Vector3(0.172f, -0.125f, -0.37f), Offset1P = new Vector3(0.0f, 0.06f, -0.02f),
			RotDeg = new Vector3(0.0f, 0.0f, -5.0f), Escala = 1.0f, EsDual = true,
			GripR = new Vector3(0.022f, 0.016f, 0.014f), FingerDirR = new Vector3(-0.04f, -0.02f, -0.999f), PalmDirR = new Vector3(-0.996f, 0.087f, 0.0f), CurlDer = 82.0f,
			GripL = new Vector3(-0.022f, 0.016f, 0.014f), FingerDirL = new Vector3(0.04f, -0.02f, -0.999f), PalmDirL = new Vector3(0.996f, 0.087f, 0.0f), CurlIzq = 82.0f
		},
		// [2] Dual SMGs (agarre real de empuñadura en smg_clean.glb: armas más hacia adentro de las manos y más abajo hacia el gatillo)
		new()
		{
			Pos = new Vector3(0.172f, -0.180f, -0.37f), Offset1P = new Vector3(0.0f, 0.06f, -0.02f),
			RotDeg = new Vector3(0.0f, 0.0f, -5.0f), Escala = 0.95f, EsDual = true,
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
		LimpiarActual();

		var info = AvatarCatalog.Obtener(AvatarId);
		var scene = ResourceLoader.Load<PackedScene>(info.RutaGlb);
		if (scene == null)
		{
			GD.PushError($"[AVATAR_RIG] No se pudo cargar {info.RutaGlb}");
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
			GD.PushError($"[AVATAR_RIG] {info.Codigo} no tiene Skeleton3D.");
			return false;
		}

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
			HipsRestY = Mathf.Clamp(_skeleton.GetBoneGlobalRest(_boneHipsIdx).Origin.Y, 0.80f, 1.25f);
			// Normalizar MotionScale de Skeleton3D a la altura real de cadera de cada avatar (avatar_01..07):
			// evita que avatares más bajos (avatar_02, 06, 07: Hips ~0.93m) floten +5..7 cm en el aire
			// o que los más altos (avatar_01, 05: Hips ~1.026m) hundan las botas -3 cm en el asfalto.
			_skeleton.MotionScale = Mathf.Clamp(HipsRestY / 0.992f, 0.85f, 1.15f);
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
		_aimPivot = null;
		_propDualDeagleIzq = null;
		_propDualSmgIzq = null;
		_muzzleDeagleIzq = null;
		_muzzleSmgIzq = null;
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
		rootTree.AddNode("kf_idle", new AnimationNodeAnimation { Animation = ClipKf("kf_idle", "idle") });
		rootTree.AddNode("kf_jab", new AnimationNodeAnimation { Animation = ClipKf("kf_jab", "melee_attack") });
		rootTree.AddNode("kf_cross", new AnimationNodeAnimation { Animation = ClipKf("kf_cross", "melee_attack") });
		rootTree.AddNode("kf_hook", new AnimationNodeAnimation { Animation = ClipKf("kf_hook", "melee_attack") });
		rootTree.AddNode("kf_boxing", new AnimationNodeAnimation { Animation = ClipKf("kf_boxing", "melee_attack") });
		rootTree.AddNode("kf_kick", new AnimationNodeAnimation { Animation = ClipKf("kf_kick", "melee_attack") });
		rootTree.AddNode("kf_block", new AnimationNodeAnimation { Animation = ClipKf("kf_block", "idle") });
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

	public void ReproducirLevantarseDelSuelo()
	{
		if (_animTree == null || _muerto || _enVehiculo) return;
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
		return ModoKungFu && ModoKatanaFight && _timerClimb1m <= 0.0f;
	}

	private void ActualizarVisibilidadArmas()
	{
		bool enAccionMano = EnAccionAnimadaMano();
		bool sinArmaVisual = ModoCasual || ModoKungFu || EnAccionKungFu || BloqueandoKungFu || _timerClimb1m > 0.0f;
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

		// Katana Sci-Fi + Vaina en modo FIGHT (en mano cuando desenfundada, en cadera izquierda siempre que FIGHT esté activo)
		bool enDrawSheath = _kfAccionActual == "kf_katana_sheath" || _kfAccionActual == "kf_katana_sheath_2" ||
			_kfAccionActual == "kf_katana_draw" || _kfAccionActual == "kf_katana_draw_2";
		bool mostrarVaina = (ModoKungFu || enDrawSheath)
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
			bool permitirCorte = _kfAccionActual != "loco_lay_to_idle" || (_timerKfAccion < _durKfAccion * 0.55f);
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
			if (_dualNextRight) _recoilDualDerZ = Mathf.Min(0.09f, _recoilDualDerZ + 0.06f);
			else _recoilDualIzqZ = Mathf.Min(0.09f, _recoilDualIzqZ + 0.06f);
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

	public void ReproducirRecarga()
	{
		if (_armaActual == 16) _revolverReloadTimer = 1.35f;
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
		if (_armaActual == 1 && _propDualDeagleIzq != null)
		{
			if (_propsArma[1] != null) _propsArma[1].Position = def.Pos + off1p + extraLocalOffset + new Vector3(0.0f, 0.0f, _recoilDualDerZ);
			_propDualDeagleIzq.Position = new Vector3(-def.Pos.X, def.Pos.Y + off1p.Y, def.Pos.Z + off1p.Z + extraLocalOffset.Z + _recoilDualIzqZ);
		}
		else if (_armaActual == 2 && _propDualSmgIzq != null)
		{
			if (_propsArma[2] != null) _propsArma[2].Position = def.Pos + off1p + extraLocalOffset + new Vector3(0.0f, 0.0f, _recoilDualDerZ);
			_propDualSmgIzq.Position = new Vector3(-def.Pos.X, def.Pos.Y + off1p.Y, def.Pos.Z + off1p.Z + extraLocalOffset.Z + _recoilDualIzqZ);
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
		if (!_modoPreview && !enAccion && Mathf.Abs(_aimPitchRad) >= 0.008f)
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

		// En Modo Casual, ClimbUp 1m, transición Crawl Enter/Exit o Kung Fu el avatar actúa sin IK de rifle (en Katana cerramos firme el puño derecho sobre la empuñadura)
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
			Vector3 targetIzqW = xfIzq * gripLLocal;
			Vector3 fingerIzqW = (rigBasis * def.FingerDirL).Normalized();
			Vector3 palmIzqW = (rigBasis * def.PalmDirL).Normalized();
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

	private static void ConfigurarSombrasRecursivo(Node n, GeometryInstance3D.ShadowCastingSetting modo)
	{
		if (n is GeometryInstance3D gi) gi.CastShadow = modo;
		foreach (Node c in n.GetChildren()) ConfigurarSombrasRecursivo(c, modo);
	}
}

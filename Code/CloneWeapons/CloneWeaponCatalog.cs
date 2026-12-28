namespace Roleplay;

public enum CloneWeapon
{
	None, DC15A, DC15S, DC15X, DC17, DualDC17, WestarM5, DC17m, Z6, RPS6,
	PlasmaCutter, Multitool, Defibrillator, BactaInjector, BactaBandage, BactaGrenade, BactaSpray
}

public enum CloneHold
{
	None, Pistol, DualPistol, Rifle, HeavyHip, Launcher, Throw, Tool,
	Bf2Rifle, Bf2Heavy, Bf2Pistol, Bf2DualPistol, Bf2Z6
}

public static class CloneWeaponCatalog
{
	public readonly record struct Entry( CloneWeapon Id, string Title, string Asset, CloneHold Hold,
		bool Legacy = false, bool Support = false, float SightHeight = 2.5f )
	{
		public string Path => $"models/weapons/{Asset}/{Asset}.vmdl";
		public string HoldType => Types[(int)Hold];
		public string Bf2HoldType => Id switch
		{
			CloneWeapon.DC15A => "bf2_heavy",
			CloneWeapon.DC15S or CloneWeapon.DC15X or CloneWeapon.WestarM5 or CloneWeapon.DC17m => "bf2_rifle",
			CloneWeapon.DC17 => "bf2_pistol",
			CloneWeapon.DualDC17 => "bf2_dual_pistol",
			CloneWeapon.Z6 => "bf2_z6",
			_ => HoldType
		};
		public bool HasBf2HoldType => Bf2HoldType != HoldType;
		public string HoldTypeFor( bool bf2 ) => bf2 ? Bf2HoldType : HoldType;
		public string ReleaseTag => Hold switch
		{
			CloneHold.Rifle => "action_rifle_reload",
			CloneHold.Launcher => "action_launcher_reload",
			CloneHold.HeavyHip => "action_heavy_hip_reload",
			CloneHold.Bf2Rifle => "action_bf2_rifle_reload",
			CloneHold.Bf2Heavy => "action_bf2_heavy_reload",
			CloneHold.Bf2Z6 => "action_bf2_z6_reload",
			_ => "action_tool_use"
		};
		public string Bf2ReleaseTag => Bf2HoldType switch
		{
			"bf2_rifle" => "action_bf2_rifle_reload",
			"bf2_heavy" => "action_bf2_heavy_reload",
			"bf2_z6" => "action_bf2_z6_reload",
			_ => ReleaseTag
		};
		public bool Dual => Hold is CloneHold.DualPistol or CloneHold.Bf2DualPistol;
		// Bore-relative wrist angles used in build_clone_combat_anims.py.
		public Rotation Wrist( bool left ) => Id switch
		{
			CloneWeapon.BactaBandage => Rotation.From( 0, -90, 180 ),
			CloneWeapon.BactaSpray => Rotation.From( 0, -89, 90 ),
			CloneWeapon.BactaInjector => Rotation.From( -2, 77.4f, 171.2f ),
			_ => Hold switch
			{
				CloneHold.Rifle or CloneHold.Bf2Rifle or CloneHold.Bf2Heavy => Rotation.From( 3, 10, 90 ),
				CloneHold.Launcher => Rotation.From( -22, 19, 87 ),
				CloneHold.HeavyHip or CloneHold.Bf2Z6 => Rotation.From( 16, 13, 87 ),
				CloneHold.Pistol or CloneHold.DualPistol or CloneHold.Bf2Pistol or CloneHold.Bf2DualPistol => Rotation.From( 0, left ? -9 : 9, 90 ),
				CloneHold.Throw => Rotation.From( -7, 20, 87 ),
				_ => Rotation.From( -10, 18, 87 )
			}
		};

		// In hand space X runs down the metacarpals and -Z points into the right palm.
		public Vector3 PalmCenter( bool left ) => Id switch
		{
			CloneWeapon.BactaInjector => new( 4.01f, 0, -1.94f ),
			CloneWeapon.BactaBandage => new( 4.25f, 0, -1.45f ),
			CloneWeapon.BactaSpray => new( 4.87f, 0, -1.61f ),
			CloneWeapon.Z6 => new( 3.65f, -.43f, -1.54f ),
			CloneWeapon.RPS6 => new( 5.25f, 0, -1.38f ),
			_ => new( 3.65f, 0, left ? 1.47f : -1.47f )
		};

		// Measured from the imported attachment to the middle of the gripping surface
		// in bore space (inches). Several legacy grips are actually trigger pivots.
		Vector3 ContactOffset( bool support ) => (Id, support) switch
		{
			(CloneWeapon.BactaBandage, false) => new( -.7f, 0, 0 ),
			(CloneWeapon.BactaBandage, true) => new( 3.5f, .6f, .4f ),
			(CloneWeapon.BactaSpray, false) => new( .1575f, .19f, -.19f ),
			(CloneWeapon.DC15A, false) => new( -1.46f, .20f, -2.12f ),
			(CloneWeapon.DC15A, true) => new( -5.5f, .20f, -.75f ),
			(CloneWeapon.DC15S, false) => new( -1, 0, -.87f ),
			(CloneWeapon.DC15S, true) => new( .35f, 0, 1.68f ),
			(CloneWeapon.DC17 or CloneWeapon.DualDC17, false) => new( -1.48f, 0, -1.96f ),
			(CloneWeapon.DC15X or CloneWeapon.DC17m, false) => new( -1.55f, 0, -.42f ),
			(CloneWeapon.DC15X, true) => new( -4.5f, 0, 1.58f ),
			(CloneWeapon.DC17m, true) => new( 1.65f, 0, -1.05f ),
			(CloneWeapon.WestarM5, true) => new( -2.95f, 0, -1.1f ),
			(CloneWeapon.Z6, false) => new( -.44f, 0, -.28f ),
			(CloneWeapon.RPS6, true) => new( 0, 0, .94f ),
			_ => Vector3.Zero
		};

		public Rotation ModelRotation => Legacy ? Rotation.FromYaw( -90 ) : Rotation.Identity;

		// Earlier imports have +Y mesh forward but +X sockets authored in inches.
		// ModelDoc converted these sockets from metres a second time.
		public Transform Socket( Model model, string name )
		{
			var value = model.Attachments.GetTransform( name );
			if ( !value.HasValue && name == "grip" ) value = model.Attachments.GetTransform( "grip_R" );
			var socket = value ?? Transform.Zero;
			var offset = name is "grip" or "grip_R" or "grip_L" ? ContactOffset( name == "grip_L" ) : Vector3.Zero;
			return new Transform( socket.Position * (Legacy ? 0.0254f : 1f) + offset, socket.Rotation );
		}

		public Transform Mount( Model model, Transform anchor )
		{
			var socket = Socket( model, "grip" );
			var rotation = anchor.Rotation * socket.Rotation.Inverse;
			return new Transform( anchor.Position - rotation * (socket.Position * anchor.Scale),
				rotation * ModelRotation, anchor.Scale );
		}

		public Vector3 SocketWorld( Model model, Transform mount, string name ) =>
			mount.PointToWorld( ModelRotation.Inverse * Socket( model, name ).Position );
	}

	static readonly string[] Types =
	[
		"none", "pistol", "dual_pistol", "rifle", "heavy_hip", "launcher", "throw", "tool",
		"bf2_rifle", "bf2_heavy", "bf2_pistol", "bf2_dual_pistol", "bf2_z6"
	];

	public static readonly string[] Bf2HoldTypes = [ "bf2_rifle", "bf2_heavy", "bf2_pistol", "bf2_dual_pistol", "bf2_z6" ];

	public static IReadOnlyList<Entry> All => Loadout;
	static readonly Entry[] Loadout =
	[
		new( CloneWeapon.None, "None", "", CloneHold.None ),
		new( CloneWeapon.DC15A, "DC-15A", "dc15a_blaster", CloneHold.Rifle, true, true, 6.65f ),
		new( CloneWeapon.DC15S, "DC-15S", "dc15a_carbine", CloneHold.Rifle, true, true, 6.46f ),
		new( CloneWeapon.DC15X, "DC-15X", "dc15x_sniper", CloneHold.Rifle, true, true, 5.2f ),
		new( CloneWeapon.DC17, "DC-17", "dc17_blaster", CloneHold.Pistol, true, false, 4.56f ),
		new( CloneWeapon.DualDC17, "Dual DC-17", "dc17_blaster", CloneHold.DualPistol, true, false, 4.56f ),
		new( CloneWeapon.WestarM5, "WESTAR-M5", "westar_m5", CloneHold.Rifle, false, true, 6 ),
		new( CloneWeapon.DC17m, "DC-17m", "dc17m_blaster", CloneHold.Rifle, true, true, 6.5f ),
		new( CloneWeapon.Z6, "Z-6", "z6_rotary_blaster", CloneHold.HeavyHip, true, true, 8 ),
		new( CloneWeapon.RPS6, "RPS-6", "rps6_launcher", CloneHold.Launcher, true, true, 7 ),
		new( CloneWeapon.PlasmaCutter, "Plasma Cutter", "plasma_cutter", CloneHold.Tool ),
		new( CloneWeapon.Multitool, "Multitool", "multitool", CloneHold.Tool ),
		new( CloneWeapon.Defibrillator, "Defibrillator", "defibrillator", CloneHold.Tool, false, true ),
		new( CloneWeapon.BactaInjector, "Bacta Injector", "bacta_injector", CloneHold.Tool ),
		new( CloneWeapon.BactaBandage, "Bacta Bandage", "bacta_bandage", CloneHold.Tool, Support: true ),
		new( CloneWeapon.BactaGrenade, "Bacta Grenade", "bacta_grenade", CloneHold.Throw ),
		new( CloneWeapon.BactaSpray, "Bacta Spray", "bacta_spray", CloneHold.Tool )
	];

	public static Entry Get( CloneWeapon id ) => (uint)id < All.Count ? All[(int)id] : All[0];
}

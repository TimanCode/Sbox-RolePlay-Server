namespace Roleplay;

public enum CloneWeapon
{
	None, DC15A, DC15S, DC15X, DC17, DualDC17, WestarM5, DC17m, Z6, RPS6,
	PlasmaCutter, Multitool, Defibrillator, BactaInjector, BactaBandage, BactaGrenade, BactaSpray
}

public enum CloneHold { None, Pistol, DualPistol, Rifle, HeavyHip, Launcher, Throw, Tool }

public static class CloneWeaponCatalog
{
	public readonly record struct Entry( CloneWeapon Id, string Title, string Asset, CloneHold Hold,
		bool Legacy = false, bool Support = false, float GripHeight = 0, float SightHeight = 2.5f, float GripForward = 0 )
	{
		public string Path => $"models/weapons/{Asset}/{Asset}.vmdl";
		public string HoldType => Types[(int)Hold];
		public string ReleaseTag => Hold switch
		{
			CloneHold.Rifle => "action_rifle_reload",
			CloneHold.Launcher => "action_launcher_reload",
			CloneHold.HeavyHip => "action_heavy_hip_reload",
			_ => "action_tool_use"
		};
		public bool Dual => Hold == CloneHold.DualPistol;
		// Bore-relative wrist angles used in build_clone_combat_anims.py.
		public Rotation Wrist( bool left ) => Hold switch
		{
			CloneHold.Rifle => Rotation.From( -21, 21, 87 ),
			CloneHold.Launcher => Rotation.From( -22, 19, 87 ),
			CloneHold.HeavyHip => Rotation.From( 16, 13, 87 ),
			CloneHold.Pistol => Rotation.From( -15, 22, 87 ),
			CloneHold.DualPistol => Rotation.From( -15, left ? -18 : 18, left ? 93 : 87 ),
			CloneHold.Throw => Rotation.From( -7, 20, 87 ),
			_ => Rotation.From( -10, 18, 87 )
		};

		public Rotation ModelRotation => Legacy ? Rotation.FromYaw( -90 ) : Rotation.Identity;

		// Earlier imports have +Y mesh forward but +X sockets authored in inches.
		// ModelDoc converted these sockets from metres a second time.
		public Transform Socket( Model model, string name )
		{
			var value = model.Attachments.GetTransform( name );
			if ( !value.HasValue && name == "grip" ) value = model.Attachments.GetTransform( "grip_R" );
			var socket = value ?? Transform.Zero;
			return new Transform( socket.Position * (Legacy ? 0.0254f : 1f), socket.Rotation );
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

	static readonly string[] Types = [ "none", "pistol", "dual_pistol", "rifle", "heavy_hip", "launcher", "throw", "tool" ];

	public static IReadOnlyList<Entry> All => Entries;
	static readonly Entry[] Entries =
	[
		new( CloneWeapon.None, "None", "", CloneHold.None ),
		new( CloneWeapon.DC15A, "DC-15A", "dc15a_blaster", CloneHold.Rifle, true, true, 2.1f, 4.5f, 2.2f ),
		new( CloneWeapon.DC15S, "DC-15S", "dc15s_blaster", CloneHold.Rifle, true, true, 1.95f, 3.8f, 2.2f ),
		new( CloneWeapon.DC15X, "DC-15X", "dc15x_sniper", CloneHold.Rifle, true, true, .3f, 4.7f, 2.0f ),
		new( CloneWeapon.DC17, "DC-17", "dc17_blaster", CloneHold.Pistol, true, false, 1.94f, 2.5f, 2.12f ),
		new( CloneWeapon.DualDC17, "Dual DC-17", "dc17_blaster", CloneHold.DualPistol, true, false, 1.94f, 2.5f, 2.12f ),
		new( CloneWeapon.WestarM5, "WESTAR-M5", "westar_m5", CloneHold.Rifle, false, true, 0, 6 ),
		new( CloneWeapon.DC17m, "DC-17m", "dc17m_blaster", CloneHold.Rifle, true, true, .3f, 6, 2.0f ),
		new( CloneWeapon.Z6, "Z-6", "z6_rotary_blaster", CloneHold.HeavyHip, true, true, 0, 8 ),
		new( CloneWeapon.RPS6, "RPS-6", "rps6_launcher", CloneHold.Launcher, true, true, 0, 7, 1.5f ),
		new( CloneWeapon.PlasmaCutter, "Plasma Cutter", "plasma_cutter", CloneHold.Tool ),
		new( CloneWeapon.Multitool, "Multitool", "multitool", CloneHold.Tool ),
		new( CloneWeapon.Defibrillator, "Defibrillator", "defibrillator", CloneHold.Tool, false, true ),
		new( CloneWeapon.BactaInjector, "Bacta Injector", "bacta_injector", CloneHold.Tool ),
		new( CloneWeapon.BactaBandage, "Bacta Bandage", "bacta_bandage", CloneHold.Tool ),
		new( CloneWeapon.BactaGrenade, "Bacta Grenade", "bacta_grenade", CloneHold.Throw ),
		new( CloneWeapon.BactaSpray, "Bacta Spray", "bacta_spray", CloneHold.Tool )
	];

	public static Entry Get( CloneWeapon id ) => (uint)id < All.Count ? All[(int)id] : All[0];
}

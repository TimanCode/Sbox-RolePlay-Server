using System;

namespace CloneWars.Weapons;

/// <summary>
/// Canon interchangeable configurations of the Republic Commando DC-17m IWS
/// (BlasTech Industries / Merr-Sonn Munitions) based on Star Wars lore:
///   1. Blaster Rifle (60-rd side mag, full-auto ion-pulse + close-range stun)
///   2. Sniper Rifle (5-rd mag, 10x/20x electromagnetic wall-penetrating optic)
///   3. Anti-Armor Launcher (1-rd impact explosive charge, 4m blast radius)
///   4. PEP Laser / ИЭС-лазер (20-rd deuterium-fluoride non-lethal flash-stun shockwave)
///   5. Merr-Sonn Breaching Launcher (detachable rail for door/airlock breaching grenades)
/// </summary>
public enum DC17mConfiguration
{
	BareCore,
	BlasterRifle,
	SniperAttachment,
	AntiArmorLauncher,
	PepLaserStun,
	BreachingLauncher,
}

public readonly record struct DC17mModeStats(
	string DisplayName,
	int MagazineCapacity,
	int StandardReserveMags,
	float FireIntervalSeconds,
	float OptimalRangeMeters,
	float MaxRangeMeters,
	float BaseDamage,
	float BlastRadiusMeters,
	float Zoom1xFov,
	float Zoom2xFov,
	bool HasXRayElectromagneticScope,
	bool IsFullAuto,
	bool IsNonLethalStun,
	bool SupportsCloseRangeStun,
	bool IsDoorBreacher,
	float StunDurationSeconds,
	Color BoltColor
);

public static class DC17mCatalog
{
	public const string CoreModelPath = "models/weapons/republic/dc17m_modules/dc17m_core/dc17m_core.vmdl";

	public static string GetModuleModel( DC17mConfiguration config ) => config switch
	{
		DC17mConfiguration.BlasterRifle => "models/weapons/republic/dc17m_modules/dc17m_mod_blaster/dc17m_mod_blaster.vmdl",
		DC17mConfiguration.SniperAttachment => "models/weapons/republic/dc17m_modules/dc17m_mod_sniper/dc17m_mod_sniper.vmdl",
		DC17mConfiguration.AntiArmorLauncher => "models/weapons/republic/dc17m_modules/dc17m_mod_antiarmor/dc17m_mod_antiarmor.vmdl",
		DC17mConfiguration.PepLaserStun => "models/weapons/republic/dc17m_modules/dc17m_mod_pep/dc17m_mod_pep.vmdl",
		DC17mConfiguration.BreachingLauncher => "models/weapons/republic/dc17m_modules/dc17m_mod_breaching/dc17m_mod_breaching.vmdl",
		_ => null,
	};

	public static DC17mModeStats GetStats( DC17mConfiguration config, bool blasterCloseStunActive = false ) => config switch
	{
		DC17mConfiguration.BlasterRifle => new DC17mModeStats(
			DisplayName: blasterCloseStunActive ? "DC-17m Blaster (Close-Range Stun)" : "DC-17m Blaster Rifle",
			MagazineCapacity: 60,
			StandardReserveMags: 5,
			FireIntervalSeconds: blasterCloseStunActive ? 0.35f : 0.095f,
			OptimalRangeMeters: blasterCloseStunActive ? 15f : 45f,
			MaxRangeMeters: blasterCloseStunActive ? 25f : 450f,
			BaseDamage: blasterCloseStunActive ? 0f : 34f,
			BlastRadiusMeters: 0f,
			Zoom1xFov: 60f,
			Zoom2xFov: 60f,
			HasXRayElectromagneticScope: false,
			IsFullAuto: !blasterCloseStunActive,
			IsNonLethalStun: blasterCloseStunActive,
			SupportsCloseRangeStun: true,
			IsDoorBreacher: false,
			StunDurationSeconds: blasterCloseStunActive ? 5.0f : 0f,
			BoltColor: blasterCloseStunActive ? new Color( 0.20f, 0.90f, 1.0f, 1.0f ) : new Color( 0.16f, 0.56f, 1.0f, 1.0f )
		),
		DC17mConfiguration.SniperAttachment => new DC17mModeStats(
			DisplayName: "DC-17m Sniper Attachment (10x/20x EM)",
			MagazineCapacity: 5,
			StandardReserveMags: 4,
			FireIntervalSeconds: 0.95f,
			OptimalRangeMeters: 250f,
			MaxRangeMeters: 600f,
			BaseDamage: 145f,
			BlastRadiusMeters: 0f,
			Zoom1xFov: 12f,
			Zoom2xFov: 6f,
			HasXRayElectromagneticScope: true,
			IsFullAuto: false,
			IsNonLethalStun: false,
			SupportsCloseRangeStun: false,
			IsDoorBreacher: false,
			StunDurationSeconds: 0f,
			BoltColor: new Color( 0.25f, 0.85f, 1.0f, 1.0f )
		),
		DC17mConfiguration.AntiArmorLauncher => new DC17mModeStats(
			DisplayName: "DC-17m Anti-Armor Grenade Launcher",
			MagazineCapacity: 1,
			StandardReserveMags: 4,
			FireIntervalSeconds: 2.2f,
			OptimalRangeMeters: 60f,
			MaxRangeMeters: 180f,
			BaseDamage: 260f,
			BlastRadiusMeters: 4.0f,
			Zoom1xFov: 65f,
			Zoom2xFov: 65f,
			HasXRayElectromagneticScope: false,
			IsFullAuto: false,
			IsNonLethalStun: false,
			SupportsCloseRangeStun: false,
			IsDoorBreacher: false,
			StunDurationSeconds: 0f,
			BoltColor: new Color( 1.0f, 0.58f, 0.16f, 1.0f )
		),
		DC17mConfiguration.PepLaserStun => new DC17mModeStats(
			DisplayName: "DC-17m PEP Laser (Non-Lethal Flash-Stun)",
			MagazineCapacity: 20,
			StandardReserveMags: 3,
			FireIntervalSeconds: 0.42f,
			OptimalRangeMeters: 30f,
			MaxRangeMeters: 65f,
			BaseDamage: 0f,
			BlastRadiusMeters: 1.8f,
			Zoom1xFov: 62f,
			Zoom2xFov: 62f,
			HasXRayElectromagneticScope: false,
			IsFullAuto: false,
			IsNonLethalStun: true,
			SupportsCloseRangeStun: true,
			IsDoorBreacher: false,
			StunDurationSeconds: 8.5f,
			BoltColor: new Color( 0.55f, 0.96f, 1.0f, 1.0f )
		),
		DC17mConfiguration.BreachingLauncher => new DC17mModeStats(
			DisplayName: "DC-17m Merr-Sonn Breaching Rail",
			MagazineCapacity: 1,
			StandardReserveMags: 4,
			FireIntervalSeconds: 2.4f,
			OptimalRangeMeters: 12f,
			MaxRangeMeters: 35f,
			BaseDamage: 180f,
			BlastRadiusMeters: 2.5f,
			Zoom1xFov: 65f,
			Zoom2xFov: 65f,
			HasXRayElectromagneticScope: false,
			IsFullAuto: false,
			IsNonLethalStun: false,
			SupportsCloseRangeStun: false,
			IsDoorBreacher: true,
			StunDurationSeconds: 0f,
			BoltColor: new Color( 0.95f, 0.72f, 0.25f, 1.0f )
		),
		_ => new DC17mModeStats(
			DisplayName: "DC-17m Bare Core Chassis",
			MagazineCapacity: 0,
			StandardReserveMags: 0,
			FireIntervalSeconds: 0f,
			OptimalRangeMeters: 0f,
			MaxRangeMeters: 0f,
			BaseDamage: 0f,
			BlastRadiusMeters: 0f,
			Zoom1xFov: 70f,
			Zoom2xFov: 70f,
			HasXRayElectromagneticScope: false,
			IsFullAuto: false,
			IsNonLethalStun: false,
			SupportsCloseRangeStun: false,
			IsDoorBreacher: false,
			StunDurationSeconds: 0f,
			BoltColor: Color.White
		),
	};
}

/// <summary>
/// Live Interchangeable Weapon System controller for the Republic Commando DC-17m.
/// Attaches any of the 5 canon modules (Blaster, Sniper, Anti-Armor, PEP Stun Laser,
/// Merr-Sonn Breaching Rail) onto dc17m_core.vmdl in both Editor and Play mode.
/// </summary>
[Title( "DC-17m IWS Modular Controller" )]
[Category( "CloneWars/Weapons" )]
[Icon( "military_tech" )]
public sealed class DC17mModularController : Component, Component.ExecuteInEditor
{
	[Property]
	public DC17mConfiguration ActiveConfiguration { get; set; } = DC17mConfiguration.BlasterRifle;

	/// <summary>
	/// Enables close-range non-lethal stun pulses when in BlasterRifle configuration.
	/// (PepLaserStun configuration is always non-lethal concussive flash-stun.)
	/// </summary>
	[Property]
	public bool BlasterCloseRangeStun { get; set; } = false;

	/// <summary>
	/// Current sniper magnification stage (1 = 10x, 2 = 20x) when SniperAttachment is active.
	/// </summary>
	[Property, Range( 1, 2 )]
	public int SniperZoomStage { get; set; } = 1;

	public DC17mModeStats CurrentStats =>
		DC17mCatalog.GetStats( ActiveConfiguration, BlasterCloseRangeStun && ActiveConfiguration == DC17mConfiguration.BlasterRifle );

	public float ActiveZoomFov =>
		ActiveConfiguration == DC17mConfiguration.SniperAttachment && SniperZoomStage >= 2
			? CurrentStats.Zoom2xFov
			: CurrentStats.Zoom1xFov;

	private int _lastHash;

	protected override void OnEnabled()
	{
		_lastHash = 0;
		SyncConfiguration();
	}

	protected override void OnUpdate()
	{
		SyncConfiguration();
	}

	[Button( "Cycle Next DC-17m Module" )]
	public void CycleNextModule()
	{
		int next = ((int)ActiveConfiguration + 1) % Enum.GetValues<DC17mConfiguration>().Length;
		ActiveConfiguration = (DC17mConfiguration)next;
		_lastHash = 0;
		SyncConfiguration();
	}

	[Button( "Toggle Blaster Close-Range Stun" )]
	public bool ToggleBlasterStun()
	{
		if ( ActiveConfiguration != DC17mConfiguration.BlasterRifle )
			return ActiveConfiguration == DC17mConfiguration.PepLaserStun;

		BlasterCloseRangeStun = !BlasterCloseRangeStun;
		_lastHash = 0;
		SyncConfiguration();
		return BlasterCloseRangeStun;
	}

	[Button( "Sync DC-17m Module Mesh" )]
	public void SyncConfiguration()
	{
		int hash = HashCode.Combine( ActiveConfiguration, BlasterCloseRangeStun, SniperZoomStage );
		if ( hash == _lastHash )
			return;
		_lastHash = hash;

		// Ensure parent renders the shared DC-17m modular base chassis
		var baseMr = GameObject.Components.GetOrCreate<ModelRenderer>();
		if ( baseMr.Model == null || !string.Equals( baseMr.Model.ResourcePath, DC17mCatalog.CoreModelPath, StringComparison.OrdinalIgnoreCase ) )
		{
			baseMr.Model = Model.Load( DC17mCatalog.CoreModelPath );
		}

		GameObject modChild = null;
		foreach ( var ch in GameObject.Children )
		{
			if ( ch.IsValid() && string.Equals( ch.Name, "DC17m_ActiveModule", StringComparison.Ordinal ) )
			{
				modChild = ch;
				break;
			}
		}

		string modModel = DC17mCatalog.GetModuleModel( ActiveConfiguration );
		if ( string.IsNullOrEmpty( modModel ) )
		{
			if ( modChild.IsValid() )
				modChild.Destroy();
			return;
		}

		if ( !modChild.IsValid() )
		{
			modChild = new GameObject( true, "DC17m_ActiveModule" );
			modChild.SetParent( GameObject, false );
		}

		// Every DC-17m swap module shares the exact dc17m_core origin & orientation!
		modChild.LocalPosition = Vector3.Zero;
		modChild.LocalRotation = Rotation.Identity;
		modChild.LocalScale = Vector3.One;

		var modMr = modChild.Components.GetOrCreate<ModelRenderer>();
		modMr.Model = Model.Load( modModel );
		modMr.Tint = Color.White;
	}
}

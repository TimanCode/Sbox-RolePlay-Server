using System;

namespace CloneWars.Weapons;

/// <summary>
/// Attaches modular Clone Wars plasma weapon optics, plasma barrel modifiers,
/// underbarrel grenade launchers/foregrips, and Tibanna energy cells directly onto
/// a weapon base GameObject — live in both the s&amp;box Editor and Play mode.
/// Also manages non-lethal Stun Ring mode for DC-15A and DC-15S blasters.
/// </summary>
[Title( "Clone Modular Weapon Controller" )]
[Category( "CloneWars/Weapons" )]
[Icon( "build" )]
public sealed class ModularWeaponController : Component, Component.ExecuteInEditor
{
	[Property]
	public CloneWeaponId WeaponId { get; set; } = CloneWeaponId.DC15A_Rifle;

	[Property]
	public WeaponOpticType Optic { get; set; } = WeaponOpticType.None;

	[Property]
	public PlasmaBarrelModType BarrelMod { get; set; } = PlasmaBarrelModType.None;

	[Property]
	public UnderbarrelModType Underbarrel { get; set; } = UnderbarrelModType.None;

	[Property]
	public EnergyCellMagType Magazine { get; set; } = EnergyCellMagType.None;

	/// <summary>
	/// Active firing mode. StunRing is supported on DC-15A Rifle, DC-15S Carbine, and DC-15S Compact Pistol.
	/// </summary>
	[Property]
	public BlasterFireMode FireMode { get; set; } = BlasterFireMode.LethalPlasma;

	/// <summary>
	/// Computed effective stats combining base weapon + all installed plasma modules + fire mode.
	/// </summary>
	public WeaponEffectiveStats Stats =>
		WeaponAttachmentCatalog.ComputeStats( WeaponId, Optic, BarrelMod, Underbarrel, Magazine, FireMode );

	/// <summary>
	/// Bolt color for projectile/VFX spawning (Republic blue plasma vs bright cyan-white stun ring).
	/// </summary>
	public Color ActiveBoltColor =>
		Stats.ActiveFireMode == BlasterFireMode.StunRing
			? new Color( 0.22f, 0.88f, 1.0f, 1.0f )
			: new Color( 0.16f, 0.56f, 1.0f, 1.0f );

	private int _lastHash;

	protected override void OnEnabled()
	{
		_lastHash = 0;
		RebuildAttachments();
	}

	protected override void OnUpdate()
	{
		RebuildAttachments();
	}

	[Button( "Toggle Stun Mode (DC-15A / DC-15S)" )]
	public bool ToggleStunMode()
	{
		var layout = WeaponAttachmentCatalog.GetLayout( WeaponId );
		if ( !layout.SupportsStunMode )
		{
			FireMode = BlasterFireMode.LethalPlasma;
			return false;
		}

		FireMode = FireMode == BlasterFireMode.StunRing
			? BlasterFireMode.LethalPlasma
			: BlasterFireMode.StunRing;
		_lastHash = 0;
		RebuildAttachments();
		return FireMode == BlasterFireMode.StunRing;
	}

	[Button( "Rebuild Modular Attachments" )]
	public void RebuildAttachments()
	{
		var layout = WeaponAttachmentCatalog.GetLayout( WeaponId );

		// Enforce weapon compatibility rules cleanly
		var effectiveOptic = Optic;
		if ( !layout.SupportsLongScopes && (effectiveOptic == WeaponOpticType.Tactical4x || effectiveOptic == WeaponOpticType.Sniper8x) )
			effectiveOptic = WeaponOpticType.Reflex1_5x;

		var effectiveUb = Underbarrel;
		if ( !WeaponAttachmentCatalog.IsUnderbarrelCompatible( WeaponId, effectiveUb ) )
			effectiveUb = UnderbarrelModType.None;

		var effectiveMode = layout.SupportsStunMode ? FireMode : BlasterFireMode.LethalPlasma;

		int hash = HashCode.Combine( WeaponId, effectiveOptic, BarrelMod, effectiveUb, Magazine, effectiveMode );
		if ( hash == _lastHash )
			return;
		_lastHash = hash;

		float s = layout.AttachmentScale;
		var (ubPos, ubScale) = WeaponAttachmentCatalog.GetUnderbarrelMount( WeaponId, effectiveUb );
		SyncSlot( "Mod_Optic", WeaponAttachmentCatalog.GetOpticModel( effectiveOptic ), layout.OpticLocalPos, s );
		SyncSlot( "Mod_Barrel", WeaponAttachmentCatalog.GetBarrelModel( BarrelMod ), layout.BarrelLocalPos, s );
		SyncSlot( "Mod_Underbarrel", WeaponAttachmentCatalog.GetUnderbarrelModel( effectiveUb ), ubPos, ubScale );
		SyncSlot( "Mod_Magazine", WeaponAttachmentCatalog.GetMagazineModel( Magazine ), layout.MagazineLocalPos, s );
	}

	private void SyncSlot( string slotName, string modelPath, Vector3 localPos, float scale )
	{
		GameObject existing = null;
		foreach ( var ch in GameObject.Children )
		{
			if ( ch.IsValid() && string.Equals( ch.Name, slotName, StringComparison.Ordinal ) )
			{
				existing = ch;
				break;
			}
		}

		if ( string.IsNullOrEmpty( modelPath ) )
		{
			if ( existing.IsValid() )
				existing.Destroy();
			return;
		}

		if ( !existing.IsValid() )
		{
			existing = new GameObject( true, slotName );
			existing.SetParent( GameObject, false );
		}

		existing.LocalPosition = localPos;
		existing.LocalRotation = Rotation.Identity;
		existing.LocalScale = new Vector3( scale, scale, scale );

		var mr = existing.Components.GetOrCreate<ModelRenderer>();
		mr.Model = Model.Load( modelPath );
		mr.Tint = Color.White;
	}
}

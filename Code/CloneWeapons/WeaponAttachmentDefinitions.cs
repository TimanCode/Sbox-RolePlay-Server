using System;
using System.Collections.Generic;

namespace CloneWars.Weapons;

public enum CloneWeaponId
{
	DC15A_Rifle,
	DC15S_Carbine,
	DC15X_Sniper,
	WESTAR_M5,
}

public enum WeaponOpticType
{
	None,
	Holo1x,
	Reflex1_5x,
	Tactical4x,
	Sniper8x,
}

/// <summary>
/// Star Wars plasma-authentic barrel modifiers (NO gunpowder flash hiders or firearm muzzle brakes).
/// </summary>
public enum PlasmaBarrelModType
{
	None,
	CryoCoolingShroud,
	PlasmaFocuser,
	IonStabilizer,
}

public enum UnderbarrelModType
{
	None,
	/// <summary>Exclusive to DC-15S Carbine: iconic folding underbarrel stock/foregrip. Replaced by any other underbarrel module.</summary>
	DC15S_FoldedStock,
	GrenadeLauncher,
	VerticalGrip,
	AngledGrip,
	BipodFolded,
}

public enum EnergyCellMagType
{
	None,
	StandardCell,
	ExtendedCell,
	DrumCell,
}

public enum BlasterFireMode
{
	/// <summary>Standard Republic ionized blue plasma bolt.</summary>
	LethalPlasma,

	/// <summary>Non-lethal expanding cyan stun ring (available on DC-15A and DC-15S).</summary>
	StunRing,
}

public readonly record struct WeaponEffectiveStats(
	float ZoomFov,
	float SpreadMultiplier,
	float HeatPerShotMultiplier,
	float VelocityMultiplier,
	float DroidIonDamageMultiplier,
	float RecoilControlMultiplier,
	int BonusCellCapacity,
	bool HasUnderbarrelLauncher,
	bool SupportsStunMode,
	BlasterFireMode ActiveFireMode,
	float StunDurationSeconds
);

public readonly record struct WeaponSocketLayout(
	Vector3 OpticLocalPos,
	Vector3 BarrelLocalPos,
	Vector3 UnderbarrelLocalPos,
	Vector3 MagazineLocalPos,
	float AttachmentScale,
	bool SupportsStunMode,
	bool SupportsUnderbarrelLauncher,
	bool SupportsLongScopes
);

/// <summary>
/// Central catalog of modular Star Wars weapon attachments, per-weapon socket positions
/// (in s&amp;box inches matching Source 2 .obj import: sbox_x = obj_z, sbox_y = -obj_x, sbox_z = obj_y),
/// compatibility rules, and plasma/stun gameplay modifiers.
/// </summary>
public static class WeaponAttachmentCatalog
{
	private const float CmToIn = 0.3937f;

	private static Vector3 ObjCm( float forwardX, float upY, float rightZ )
		=> new Vector3( rightZ * CmToIn, forwardX * CmToIn, upY * CmToIn );

	public static string GetOpticModel( WeaponOpticType optic ) => optic switch
	{
		WeaponOpticType.Holo1x => "models/weapons/attachments/optic_holo_1x/optic_holo_1x.vmdl",
		WeaponOpticType.Reflex1_5x => "models/weapons/attachments/optic_reflex_1_5x/optic_reflex_1_5x.vmdl",
		WeaponOpticType.Tactical4x => "models/weapons/attachments/optic_acog_4x/optic_acog_4x.vmdl",
		WeaponOpticType.Sniper8x => "models/weapons/attachments/optic_sniper_8x/optic_sniper_8x.vmdl",
		_ => null,
	};

	public static string GetBarrelModel( PlasmaBarrelModType mod ) => mod switch
	{
		PlasmaBarrelModType.CryoCoolingShroud => "models/weapons/attachments/barrel_cooling_shroud/barrel_cooling_shroud.vmdl",
		PlasmaBarrelModType.PlasmaFocuser => "models/weapons/attachments/barrel_plasma_focuser/barrel_plasma_focuser.vmdl",
		PlasmaBarrelModType.IonStabilizer => "models/weapons/attachments/barrel_ion_stabilizer/barrel_ion_stabilizer.vmdl",
		_ => null,
	};

	public static string GetUnderbarrelModel( UnderbarrelModType mod ) => mod switch
	{
		UnderbarrelModType.DC15S_FoldedStock => "models/weapons/attachments/grip_dc15s_folded_stock/grip_dc15s_folded_stock.vmdl",
		UnderbarrelModType.GrenadeLauncher => "models/weapons/attachments/ub_grenade_launcher/ub_grenade_launcher.vmdl",
		UnderbarrelModType.VerticalGrip => "models/weapons/attachments/grip_vertical/grip_vertical.vmdl",
		UnderbarrelModType.AngledGrip => "models/weapons/attachments/grip_angled/grip_angled.vmdl",
		UnderbarrelModType.BipodFolded => "models/weapons/attachments/grip_bipod_folded/grip_bipod_folded.vmdl",
		_ => null,
	};

	public static bool IsUnderbarrelCompatible( CloneWeaponId weapon, UnderbarrelModType mod )
	{
		var layout = GetLayout( weapon );
		if ( mod == UnderbarrelModType.DC15S_FoldedStock )
			return weapon == CloneWeaponId.DC15S_Carbine;
		if ( mod == UnderbarrelModType.GrenadeLauncher )
			return layout.SupportsUnderbarrelLauncher;
		return true;
	}

	public static (Vector3 LocalPos, float Scale) GetUnderbarrelMount( CloneWeaponId weapon, UnderbarrelModType mod )
	{
		if ( weapon == CloneWeaponId.DC15S_Carbine && mod == UnderbarrelModType.DC15S_FoldedStock )
			return (ObjCm( 24.0f, -1.50f, 0.0f ), 1.0f);

		var layout = GetLayout( weapon );
		return (layout.UnderbarrelLocalPos, layout.AttachmentScale);
	}

	public static string GetMagazineModel( EnergyCellMagType mag ) => mag switch
	{
		EnergyCellMagType.StandardCell => "models/weapons/attachments/mag_standard_cell/mag_standard_cell.vmdl",
		EnergyCellMagType.ExtendedCell => "models/weapons/attachments/mag_extended_cell/mag_extended_cell.vmdl",
		EnergyCellMagType.DrumCell => "models/weapons/attachments/mag_drum_cell/mag_drum_cell.vmdl",
		_ => null,
	};

	public static string GetBaseWeaponModel( CloneWeaponId weapon ) => weapon switch
	{
		CloneWeaponId.DC15A_Rifle => "models/weapons/republic/dc15a_blaster/dc15a_blaster.vmdl",
		CloneWeaponId.DC15S_Carbine => "models/weapons/republic/dc15a_carbine/dc15a_carbine.vmdl",
		CloneWeaponId.DC15X_Sniper => "models/weapons/republic/dc15x_sniper/dc15x_sniper.vmdl",
		CloneWeaponId.WESTAR_M5 => "models/weapons/republic/westar_m5/westar_m5.vmdl",
		_ => "models/weapons/republic/dc15a_carbine/dc15a_carbine.vmdl",
	};

	public static WeaponSocketLayout GetLayout( CloneWeaponId weapon ) => weapon switch
	{
		// DC-15A Blaster Rifle (126 cm): Stun Mode + Underbarrel Launcher + All Optics
		// Note: imported DC-15A mesh centerline sits at Z_right = -0.52 cm.
		CloneWeaponId.DC15A_Rifle => new WeaponSocketLayout(
			OpticLocalPos: ObjCm( 7.0f, 6.05f, -0.52f ),
			BarrelLocalPos: ObjCm( 91.4f, 3.95f, -0.52f ),
			UnderbarrelLocalPos: ObjCm( 63.0f, 1.25f, -0.52f ),
			MagazineLocalPos: ObjCm( 7.0f, 3.85f, -2.95f ),
			AttachmentScale: 1.0f,
			SupportsStunMode: true,
			SupportsUnderbarrelLauncher: true,
			SupportsLongScopes: true
		),
		// DC-15S / DC-15A Blaster Carbine (64 cm): Stun Mode + Underbarrel Launcher (replaces exclusive FoldedStock) + All Optics
		CloneWeaponId.DC15S_Carbine => new WeaponSocketLayout(
			OpticLocalPos: ObjCm( -2.0f, 7.00f, 0.0f ),
			BarrelLocalPos: ObjCm( 45.6f, 4.00f, 0.0f ),
			UnderbarrelLocalPos: ObjCm( 24.0f, 0.85f, 0.0f ),
			MagazineLocalPos: ObjCm( -5.5f, 2.50f, -2.45f ),
			AttachmentScale: 0.95f,
			SupportsStunMode: true,
			SupportsUnderbarrelLauncher: true,
			SupportsLongScopes: true
		),
		// DC-15X Sniper Rifle (137 cm clean modular base): Long Scopes + Plasma Barrel + Bipod/Grips + Side Cell Dock
		CloneWeaponId.DC15X_Sniper => new WeaponSocketLayout(
			OpticLocalPos: ObjCm( 9.0f, 7.15f, 0.0f ),
			BarrelLocalPos: ObjCm( 98.2f, 2.50f, 0.0f ),
			UnderbarrelLocalPos: ObjCm( 40.0f, -4.95f, 0.0f ),
			MagazineLocalPos: ObjCm( 12.0f, 2.30f, -3.28f ),
			AttachmentScale: 1.0f,
			SupportsStunMode: false,
			SupportsUnderbarrelLauncher: false,
			SupportsLongScopes: true
		),
		// WESTAR-M5 ARC Rifle (74 cm clean modular base): All Optics + Underbarrel + Plasma Barrel + Side Cell
		CloneWeaponId.WESTAR_M5 => new WeaponSocketLayout(
			OpticLocalPos: ObjCm( 6.0f, 8.55f, 0.0f ),
			BarrelLocalPos: ObjCm( 49.4f, 5.00f, 0.0f ),
			UnderbarrelLocalPos: ObjCm( 29.0f, 2.48f, 0.0f ),
			MagazineLocalPos: ObjCm( 1.0f, 4.40f, -2.48f ),
			AttachmentScale: 1.0f,
			SupportsStunMode: false,
			SupportsUnderbarrelLauncher: true,
			SupportsLongScopes: true
		),
		_ => new WeaponSocketLayout( Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 1.0f, false, false, true ),
	};

	public static WeaponEffectiveStats ComputeStats(
		CloneWeaponId weapon,
		WeaponOpticType optic,
		PlasmaBarrelModType barrel,
		UnderbarrelModType underbarrel,
		EnergyCellMagType mag,
		BlasterFireMode fireMode )
	{
		var layout = GetLayout( weapon );
		var effectiveMode = layout.SupportsStunMode ? fireMode : BlasterFireMode.LethalPlasma;

		float fov = optic switch
		{
			WeaponOpticType.Holo1x => 62f,
			WeaponOpticType.Reflex1_5x => 52f,
			WeaponOpticType.Tactical4x => 24f,
			WeaponOpticType.Sniper8x => 11f,
			_ => 70f,
		};

		float spread = 1.0f;
		float heat = 1.0f;
		float velocity = 1.0f;
		float ionMult = 1.0f;
		float recoil = 1.0f;

		switch ( barrel )
		{
			case PlasmaBarrelModType.CryoCoolingShroud:
				heat *= 0.72f;
				spread *= 0.94f;
				break;
			case PlasmaBarrelModType.PlasmaFocuser:
				spread *= 0.74f;
				velocity *= 1.32f;
				heat *= 1.12f;
				break;
			case PlasmaBarrelModType.IonStabilizer:
				ionMult *= 1.65f;
				spread *= 0.88f;
				break;
		}

		bool hasLauncher = false;
		switch ( underbarrel )
		{
			case UnderbarrelModType.DC15S_FoldedStock when weapon == CloneWeaponId.DC15S_Carbine:
				recoil *= 0.78f;
				spread *= 0.88f;
				break;
			case UnderbarrelModType.GrenadeLauncher when layout.SupportsUnderbarrelLauncher:
				hasLauncher = true;
				break;
			case UnderbarrelModType.VerticalGrip:
				recoil *= 0.76f;
				break;
			case UnderbarrelModType.AngledGrip:
				recoil *= 0.86f;
				spread *= 0.90f;
				break;
			case UnderbarrelModType.BipodFolded:
				recoil *= 0.65f;
				spread *= 0.80f;
				break;
		}

		int bonusCells = mag switch
		{
			EnergyCellMagType.ExtendedCell => 25,
			EnergyCellMagType.DrumCell => 60,
			_ => 0,
		};

		float stunSec = effectiveMode == BlasterFireMode.StunRing ? 6.5f : 0f;
		if ( effectiveMode == BlasterFireMode.StunRing )
		{
			velocity *= 0.65f;
			heat *= 1.35f;
		}

		return new WeaponEffectiveStats(
			ZoomFov: fov,
			SpreadMultiplier: spread,
			HeatPerShotMultiplier: heat,
			VelocityMultiplier: velocity,
			DroidIonDamageMultiplier: ionMult,
			RecoilControlMultiplier: recoil,
			BonusCellCapacity: bonusCells,
			HasUnderbarrelLauncher: hasLauncher,
			SupportsStunMode: layout.SupportsStunMode,
			ActiveFireMode: effectiveMode,
			StunDurationSeconds: stunSec
		);
	}
}

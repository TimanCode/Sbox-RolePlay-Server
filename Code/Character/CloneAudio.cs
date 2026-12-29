using System;

namespace Roleplay;

/// <summary>
/// Official Star Wars Battlefront II (2017) Clone Trooper audio driver.
/// Wires the 212 imported .sound events under Assets/sounds/bf2/ to:
/// - All Clone weapons (fire, Z-6 rotary spin-up/loop/spin-down, reload/cooling, equip/holster, safety toggle, ADS zoom, pass-by)
/// - Surface-aware footsteps (metal, dirt/sand, rock/stone, water, snow) + Clone plastoid armor foley
/// - Jump, landing, crouch transitions, ragdoll fall, datapad &amp; medical/tool equipment cues
/// </summary>
internal sealed class CloneAudio
{
	const string S = "sounds/bf2/";

	CloneWeapon lastWeapon = CloneWeapon.None;
	bool lastSafe = true;
	bool lastAim;
	bool lastDuck;
	bool lastDatapad;
	bool lastReloading;
	bool z6Spinning;
	Locomotion lastMode = Locomotion.Grounded;
	float stepDistance;
	float lastEmptyTime = -10f;
	SoundHandle z6LoopHandle;

	static SoundHandle Play( string relPath, Vector3 pos, float volume = 1f, float pitch = 1f )
	{
		if ( Application.IsDedicatedServer || string.IsNullOrEmpty( relPath ) ) return null;
		var h = Sound.Play( S + relPath, pos );
		if ( h.IsValid() )
		{
			if ( volume != 1f ) h.Volume *= volume;
			if ( pitch != 1f ) h.Pitch *= pitch;
		}
		return h;
	}

	internal static void PlayFire( CloneWeapon weapon, Vector3 muzzlePos )
	{
		if ( Application.IsDedicatedServer ) return;
		switch ( weapon )
		{
			case CloneWeapon.DC15S:
				Play( "weapons/dc15s/dc15s_fire_close.sound", muzzlePos, 0.95f );
				Play( "weapons/shared/blaster_layer_corebass_close_mechanical.sound", muzzlePos, 0.42f );
				break;
			case CloneWeapon.DC15A:
				Play( "weapons/dc15a/dc15a_fire_close.sound", muzzlePos, 1.0f );
				Play( "weapons/shared/blaster_layer_corebass_close_mechanical.sound", muzzlePos, 0.48f );
				break;
			case CloneWeapon.DC15X:
				Play( "weapons/dc15x/dc15x_fire_close.sound", muzzlePos, 1.0f );
				Play( "weapons/dc15x/dc15x_corebass_close.sound", muzzlePos, 0.72f );
				break;
			case CloneWeapon.DC17:
			case CloneWeapon.DualDC17:
				Play( "weapons/dc17/dc17_fire_close.sound", muzzlePos, 0.90f );
				break;
			case CloneWeapon.DC17m:
				Play( "weapons/dc17m/dc17m_fire_close.sound", muzzlePos, 0.95f );
				break;
			case CloneWeapon.WestarM5:
				Play( "weapons/westar_m5/westar_m5_fire_close.sound", muzzlePos, 0.95f );
				break;
			case CloneWeapon.Z6:
				Play( "weapons/z6/z6_fire_close.sound", muzzlePos, 0.92f );
				Play( "weapons/shared/blaster_layer_hifi.sound", muzzlePos, 0.35f );
				break;
			case CloneWeapon.RPS6:
				Play( "weapons/rps6/rps6_rocket_corebass_close.sound", muzzlePos, 1.0f );
				Play( "weapons/rps6/rps6_rocket_sfx_close.sound", muzzlePos, 0.95f );
				break;
			default:
				Play( "weapons/dc15s/dc15s_fire_close.sound", muzzlePos, 0.9f );
				break;
		}
	}

	internal static void PlayPassby( Vector3 pos, bool heavy )
	{
		Play( heavy
			? "weapons/shared/projectile_heavy_blaster_passby.sound"
			: "weapons/shared/projectile_blaster_rifle_passby.sound", pos, 0.75f );
	}

	internal static void PlayReloadStart( CloneWeapon weapon, Vector3 pos )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( weapon == CloneWeapon.Z6 )
		{
			Play( "weapons/shared/overheat_manual_cooling.sound", pos, 0.85f );
			Play( "weapons/shared/overheat_air_pressure.sound", pos, 0.65f );
		}
		else
		{
			Play( "weapons/dc17m/dc17m_reload_foley.sound", pos, 0.85f );
		}
	}

	internal static void PlayReloadFinish( CloneWeapon weapon, Vector3 pos )
	{
		if ( Application.IsDedicatedServer ) return;
		Play( weapon == CloneWeapon.Z6
			? "weapons/shared/overheat_active_cooling_success.sound"
			: "weapons/dc17m/dc17m_reload_bolt_ready.sound", pos, 0.80f );
	}

	internal void PlayDryFire( Vector3 pos )
	{
		if ( Time.Now - lastEmptyTime < 0.28f ) return;
		lastEmptyTime = Time.Now;
		Play( "weapons/shared/overheat_warning.sound", pos, 0.55f );
	}

	internal void Update( Scene scene, GameObject owner, CharacterMovement pawn, CloneWeapon weapon,
		bool weaponSafe, bool shooting, Vector3 muzzlePos, float dt )
	{
		if ( Application.IsDedicatedServer || !pawn.IsValid() || dt <= 0 ) return;
		var pos = owner.WorldPosition;
		var chestPos = pos + Vector3.Up * (pawn.Duck ? 34f : 52f);

		// 1. Equip / Holster foley
		if ( weapon != lastWeapon )
		{
			if ( lastWeapon != CloneWeapon.None )
				PlaySheathe( lastWeapon, chestPos );
			if ( weapon != CloneWeapon.None )
				PlayDraw( weapon, chestPos );
			StopZ6Spin( chestPos, playStopSound: false );
			lastWeapon = weapon;
			lastSafe = weaponSafe;
		}

		// 2. E+R Weapon Safety / Combat Ready toggle click
		if ( weapon != CloneWeapon.None && weaponSafe != lastSafe )
		{
			Play( "weapons/shared/overheat_tinkle.sound", chestPos, 0.42f, weaponSafe ? 0.92f : 1.08f );
			lastSafe = weaponSafe;
		}

		// 3. ADS Zoom in/out foley (subtle, local player only)
		bool aiming = pawn.Combat == Combat.Aiming && weapon != CloneWeapon.None && !pawn.DatapadOpen;
		if ( aiming != lastAim )
		{
			if ( pawn.Local )
				Play( aiming ? "weapons/shared/gunfoley_zoom_in_rifle.sound" : "weapons/shared/gunfoley_zoom_out_rifle.sound",
					chestPos, 0.42f );
			lastAim = aiming;
		}

		// 4. Reload completion click
		if ( lastReloading && !pawn.Reloading && weapon != CloneWeapon.None )
			PlayReloadFinish( weapon, chestPos );
		lastReloading = pawn.Reloading;

		// 5. Z-6 Rotary Barrel Motor Spin-Up / Loop / Spin-Down
		bool wantSpin = weapon == CloneWeapon.Z6 && !pawn.Reloading && !pawn.DatapadOpen
			&& pawn.Life == Life.Alive && (shooting || pawn.SpinningHeavy);
		if ( wantSpin && !z6Spinning )
		{
			z6Spinning = true;
			Play( "weapons/z6/z6_spin_start_short.sound", muzzlePos, 0.72f );
			z6LoopHandle = Play( "weapons/z6/z6_spin_loop.sound", muzzlePos, 0.58f );
		}
		else if ( !wantSpin && z6Spinning )
		{
			StopZ6Spin( muzzlePos, playStopSound: true );
		}
		else if ( z6Spinning && z6LoopHandle.IsValid() )
		{
			z6LoopHandle.Position = muzzlePos;
		}

		// 6. Datapad open/close UI telemetry tones
		if ( pawn.DatapadOpen != lastDatapad )
		{
			Play( pawn.DatapadOpen
				? "equipment/engineering_comms/equipment_console_tones.sound"
				: "equipment/engineering_comms/equipment_ux_beep.sound", chestPos, 0.48f );
			lastDatapad = pawn.DatapadOpen;
		}

		// 7. Crouch transitions (armor foley)
		if ( pawn.Duck != lastDuck && pawn.Mode == Locomotion.Grounded && pawn.Life == Life.Alive )
		{
			Play( pawn.Duck
				? "movement/armor_foley/armor_foley_clothes_crouch_down.sound"
				: "movement/armor_foley/armor_foley_clothes_crouch_up.sound", pos + Vector3.Up * 28f, 0.52f );
		}
		lastDuck = pawn.Duck;

		// 8. Jump / Landing / Ragdoll Body Fall
		if ( pawn.Mode != lastMode )
		{
			if ( lastMode == Locomotion.Grounded && pawn.Mode == Locomotion.Airborne && pawn.Velocity.z > 80f )
			{
				Play( "movement/armor_foley/armor_foley_clothes_jump.sound", pos + Vector3.Up * 20f, 0.62f );
				var surf = DetectSurface( scene, owner, pos );
				if ( surf == SurfaceKind.Metal )
					Play( "movement/footsteps_metal/footstep_metal_solid_jump.sound", pos, 0.58f );
			}
			else if ( lastMode == Locomotion.Airborne && pawn.Mode == Locomotion.Grounded )
			{
				var surf = DetectSurface( scene, owner, pos );
				PlayLand( surf, pos );
				Play( "movement/armor_foley/armor_foley_clothes_land.sound", pos + Vector3.Up * 24f, 0.62f );
				stepDistance = 0f;
			}
			else if ( pawn.Mode == Locomotion.Ragdoll )
			{
				Play( "movement/armor_foley/armor_foley_body_fall.sound", pos + Vector3.Up * 16f, 0.85f );
				StopZ6Spin( chestPos, playStopSound: false );
			}
			lastMode = pawn.Mode;
		}

		// 9. Surface-Aware Footsteps + Clone Armor Foley synced to stride distance
		if ( pawn.Mode == Locomotion.Grounded && pawn.Life == Life.Alive && !pawn.Invisible )
		{
			float flatSpeed = pawn.Velocity.WithZ( 0 ).Length;
			if ( flatSpeed > 22f )
			{
				stepDistance += flatSpeed * dt;
				float stride = pawn.Duck ? 46f : flatSpeed >= 135f ? 76f : flatSpeed >= 85f ? 58f : 44f;
				if ( stepDistance >= stride )
				{
					stepDistance -= stride;
					var surf = DetectSurface( scene, owner, pos );
					PlayStep( surf, pos, flatSpeed, pawn.Duck );
				}
			}
			else
			{
				stepDistance = Math.Min( stepDistance, 22f );
			}
		}
	}

	internal void Dispose()
	{
		if ( z6LoopHandle.IsValid() )
		{
			z6LoopHandle.Stop( 0.12f );
			z6LoopHandle = null;
		}
		z6Spinning = false;
	}

	void StopZ6Spin( Vector3 pos, bool playStopSound )
	{
		if ( z6LoopHandle.IsValid() )
		{
			z6LoopHandle.Stop( 0.15f );
			z6LoopHandle = null;
		}
		if ( z6Spinning && playStopSound )
			Play( "weapons/z6/z6_spin_stop.sound", pos, 0.68f );
		z6Spinning = false;
	}

	static void PlayDraw( CloneWeapon w, Vector3 pos )
	{
		string p = w switch
		{
			CloneWeapon.DC17 or CloneWeapon.DualDC17 => "weapons/shared/gunfoley_pistol_draw.sound",
			CloneWeapon.RPS6 => "weapons/rps6/rps6_launcher_draw.sound",
			CloneWeapon.BactaBandage or CloneWeapon.BactaSpray or CloneWeapon.BactaInjector => "equipment/medical/medical_bacta_smoke.sound",
			CloneWeapon.PlasmaCutter or CloneWeapon.Multitool => "equipment/engineering_comms/equipment_defuser_start.sound",
			_ => "weapons/shared/gunfoley_blaster_draw.sound"
		};
		Play( p, pos, 0.72f );
	}

	static void PlaySheathe( CloneWeapon w, Vector3 pos )
	{
		string p = w switch
		{
			CloneWeapon.DC17 or CloneWeapon.DualDC17 => "weapons/shared/gunfoley_pistol_sheathe.sound",
			CloneWeapon.RPS6 => "weapons/rps6/rps6_launcher_sheathe.sound",
			_ => "weapons/shared/gunfoley_blaster_sheathe.sound"
		};
		Play( p, pos, 0.62f );
	}

	enum SurfaceKind { Metal, Dirt, Stone, Water, Snow }

	static SurfaceKind DetectSurface( Scene scene, GameObject owner, Vector3 pos )
	{
		if ( !scene.IsValid() ) return SurfaceKind.Metal;
		var tr = scene.Trace.Ray( pos + Vector3.Up * 14f, pos + Vector3.Down * 26f )
			.IgnoreGameObjectHierarchy( owner )
			.Run();
		if ( !tr.Hit ) return SurfaceKind.Metal;
		string name = (tr.Surface?.ResourceName ?? "").ToLowerInvariant();
		if ( name.Contains( "water" ) || name.Contains( "mud" ) || name.Contains( "slosh" ) ) return SurfaceKind.Water;
		if ( name.Contains( "snow" ) || name.Contains( "ice" ) ) return SurfaceKind.Snow;
		if ( name.Contains( "sand" ) || name.Contains( "dirt" ) || name.Contains( "grass" ) || name.Contains( "gravel" ) ) return SurfaceKind.Dirt;
		if ( name.Contains( "rock" ) || name.Contains( "stone" ) || name.Contains( "concrete" ) || name.Contains( "brick" ) || name.Contains( "plaster" ) ) return SurfaceKind.Stone;
		return SurfaceKind.Metal;
	}

	static void PlayStep( SurfaceKind surf, Vector3 pos, float speed, bool duck )
	{
		bool sprint = !duck && speed >= 135f;
		bool jog = !duck && speed >= 80f && !sprint;
		float vol = duck ? 0.42f : sprint ? 0.85f : jog ? 0.72f : 0.56f;

		string foot = surf switch
		{
			SurfaceKind.Dirt => sprint ? "movement/footsteps_dirt/footstep_dirt_sprint.sound"
				: jog ? "movement/footsteps_dirt/footstep_dirt_jog.sound"
				: "movement/footsteps_dirt/footstep_dirt_walk.sound",
			SurfaceKind.Stone => sprint ? "movement/footsteps_stone/footstep_rock_sprint.sound"
				: jog ? "movement/footsteps_stone/footstep_rock_jog.sound"
				: "movement/footsteps_stone/footstep_rock_walk.sound",
			SurfaceKind.Water => sprint ? "movement/footsteps_water/footstep_water_sprint.sound"
				: jog ? "movement/footsteps_water/footstep_water_jog.sound"
				: "movement/footsteps_water/footstep_water_walk.sound",
			SurfaceKind.Snow => sprint ? "movement/footsteps_snow/footstep_snow_sprint.sound"
				: jog ? "movement/footsteps_snow/footstep_snow_jog.sound"
				: "movement/footsteps_snow/footstep_snow_walk.sound",
			_ => sprint ? "movement/footsteps_metal/footstep_metal_solid_sprint.sound"
				: jog ? "movement/footsteps_metal/footstep_metal_solid_jog.sound"
				: "movement/footsteps_metal/footstep_metal_solid_walk.sound",
		};
		Play( foot, pos, vol );

		// Authentic Clone plastoid armor foley layered lightly over jog/sprint steps
		if ( sprint )
			Play( "movement/armor_foley/armor_foley_clothes_sprint.sound", pos + Vector3.Up * 34f, 0.36f );
		else if ( jog )
			Play( "movement/armor_foley/armor_foley_clothes_jog.sound", pos + Vector3.Up * 34f, 0.28f );
	}

	static void PlayLand( SurfaceKind surf, Vector3 pos )
	{
		string land = surf switch
		{
			SurfaceKind.Dirt => "movement/footsteps_dirt/footstep_dirt_land.sound",
			SurfaceKind.Stone => "movement/footsteps_stone/footstep_rock_land.sound",
			SurfaceKind.Water => "movement/footsteps_water/footstep_water_land.sound",
			SurfaceKind.Snow => "movement/footsteps_snow/footstep_snow_land.sound",
			_ => "movement/footsteps_metal/footstep_metal_solid_land.sound",
		};
		Play( land, pos, 0.85f );
	}
}

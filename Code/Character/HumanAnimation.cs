using System;
using Sandbox.Animation;

namespace Roleplay;

internal static class HumanAnimation
{
	internal const string CombatGraph = "models/animations/clone_combat/human_clone_combat.ag";

	internal static void HoldType( GraphParameters p, string holdtype ) =>
		p.Set( "holdtype", string.IsNullOrEmpty( holdtype ) ? "none" : holdtype );

	internal static void Weapon( GraphParameters p, CloneWeapon weapon, bool aim, bool fire, bool reload, bool pad, float lookWeight = 0, bool safe = false )
	{
		p.Set( "holdtype", CloneWeaponCatalog.Get( weapon ).HoldType );
		p.Set( "b_aim", aim );
		p.Set( "b_safe", safe && !aim && !fire && !reload && !pad );
		p.Set( "b_bandage", weapon == CloneWeapon.BactaBandage );
		p.Set( "b_spray", weapon == CloneWeapon.BactaSpray );
		p.Set( "b_injector", weapon == CloneWeapon.BactaInjector );
		p.Set( "combat_look", weapon != CloneWeapon.None && !pad ? lookWeight : 0f );
		p.Set( "b_fire", fire && !pad );
		p.Set( "b_reload", reload && !pad );
		p.Set( "datapad_open", pad );
	}

	internal static void Air( GraphParameters p, bool grounded, bool jump, float vertical, bool landing, string direction )
	{
		p.Set( "b_grounded", grounded );
		p.Set( "b_jump", jump );
		p.Set( "airborne_vel_z", vertical );
		p.Set( "land_type", direction );
		p.Set( "b_landing", landing );
	}

	internal struct StrafeState
	{
		public CloneWeapon Weapon;
		public float Yaw, Weight, Previous, PlantedYaw, PlantBlend;
	}

	// Call after Motion, Air and Weapon so the gate matches the hold layer's planted condition.
	internal static void StrafeAim( SkinnedModelRenderer body, CloneWeapon weapon, float dt, ref StrafeState state )
	{
		var anim = body.Animation;
		var p = anim.Parameters;
		if ( weapon != state.Weapon ) state = default;
		// GunAction is a one-update pulse. Keep time since the last round on the
		// graph so switching between hip fire and ADS cannot reset a burst.
		float age = Math.Min( 1f, p.GetFloat( "burst_age" ) + dt );
		if ( weapon != CloneWeapon.Z6 || p.GetBool( "b_reload" ) || p.GetBool( "b_safe" ) || p.GetBool( "datapad_open" ) )
			age = 1f;
		else if ( p.GetBool( "b_fire" ) )
			age = 0f;
		p.Set( "burst_age", age );

		// Tools and thrown items only have use/toss poses, even if aim is held.
		if ( !p.GetBool( "b_aim" ) || p.GetBool( "datapad_open" ) || p.GetBool( "b_reload" )
			|| CloneWeaponCatalog.Get( weapon ).Hold is CloneHold.None or CloneHold.Tool or CloneHold.Throw
			|| anim.IsTagActive( "weapon_reloading" ) || body.SceneModel == null )
		{
			state = default;
		}
		// A reversal can queue a return to aim_upper while the graph is still
		// entering the planted pose. Follow the sampled state, not just speed.
		else if ( anim.IsTagActive( "aim_planted" )
			|| (state.PlantedYaw == 0 && p.GetBool( "b_grounded" ) && !p.GetBool( "b_landing" )
				&& p.GetFloat( "duck" ) < .25f && p.GetFloat( "move_groundspeed" ) < 12f
				&& p.GetFloat( "combat_intent_speed" ) < 12f) )
		{
			state = new StrafeState { PlantBlend = 1 };
		}
		else
		{
			// Human's pelvis faces local +Y. Read only the parent of the corrected chain.
			var pelvis = body.SceneModel.GetBoneWorldTransform( "pelvis" );
			var forward = (body.WorldRotation.Inverse * pelvis.Rotation).Left;
			float target = Math.Clamp( -MathF.Atan2( forward.y, forward.x ).RadianToDegree(), -55f, 55f );
			// The planted clip already cancels its own hip angle. Remove that share
			// while the graph crossfades to aim_upper (0.22 s, InOutCubic).
			bool planting = anim.IsTagActive( "aim_planting" );
			bool blending = planting || state.PlantBlend > 0;
			if ( blending )
			{
				if ( state.Weight == 0 ) state.PlantedYaw = target;
				float t = state.PlantBlend;
				float u = Math.Min( t, 1 - t );
				float cubic = 4 * u * u * u;
				target -= state.PlantedYaw * (t < .5f ? cubic : 1 - cubic);
				state.PlantBlend = Math.Clamp( t + (planting ? dt : -dt) / .22f, 0, 1 );
			}
			// The sampled pose is one evaluation old. Lead the stride by 50 ms, bounded
			// so a change of gait or a planted-to-upper transition cannot cause a snap.
			float limit = blending ? 35f : 6f;
			float lead = state.Weight > 0 ? Math.Clamp( (target - state.Previous) * (.05f + dt * .5f) / Math.Max( dt, .001f ), -limit, limit ) : 0;
			state.Previous = target;
			state.Yaw += (Math.Clamp( target + lead, -55f, 55f ) - state.Yaw) * (1 - MathF.Exp( -20 * dt ));
			state.Weight += (1 - state.Weight) * (1 - MathF.Exp( -18 * dt ));
		}
		state.Weapon = weapon;
		p.Set( "strafe_aim_yaw", state.Yaw );
		p.Set( "strafe_aim_weight", state.Weight );
	}

	internal static void Bind( SkinnedModelRenderer body, string path = "models/citizen_human/animgraphs/human.ag" )
	{
		var graph = Graph.Load( path );
		if ( graph?.IsValid != true )
		{
			Log.Error( $"Could not load the Human animation graph ({path})" );
			return;
		}
		if ( body.Animation.Graph != graph ) body.Animation.Graph = graph;
		body.UseAnimGraph = true;
	}

	internal static void Motion( GraphParameters parameters, Rotation basis, Vector3 velocity, Vector3 wish )
	{
		parameters.Set( "move_groundspeed", velocity.WithZ( 0 ).Length );
		parameters.Set( "move_x", basis.Forward.Dot( velocity ) );
		parameters.Set( "move_y", basis.Right.Dot( velocity ) );
		parameters.Set( "move_z", velocity.z );
		parameters.Set( "wish_x", basis.Forward.Dot( wish ) );
		parameters.Set( "wish_y", basis.Right.Dot( wish ) );
		parameters.Set( "wish_z", wish.z );
		parameters.Set( "wish_groundspeed", wish.WithZ( 0 ).Length );
	}

	internal static void Look( GraphParameters parameters, float yaw, float pitch, float bodyWeight, float headWeight )
	{
		parameters.Set( "aim_body_yaw", yaw );
		parameters.Set( "aim_body_pitch", pitch );
		parameters.Set( "aim_body_weight", bodyWeight );
		parameters.Set( "aim_head_yaw", yaw );
		parameters.Set( "aim_head_pitch", pitch );
		parameters.Set( "aim_head_weight", headWeight );
	}
}

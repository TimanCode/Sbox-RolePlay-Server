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
		p.Set( "b_carbine", weapon == CloneWeapon.DC15S );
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
		public float Yaw, Weight, Previous, PlantedYaw, PlantBlend, Impulse, ArmYaw;
	}

	// Call after Motion, Air and Weapon so the gate matches the hold layer's planted condition.
	internal static void StrafeAim( SkinnedModelRenderer body, CloneWeapon weapon, float dt, ref StrafeState state )
	{
		var anim = body.Animation;
		var p = anim.Parameters;
		bool changed = weapon != state.Weapon;
		if ( changed ) state = default;
		// GunAction is a one-update pulse. Keep time since the last round on the
		// graph so switching between hip fire and ADS cannot reset a burst.
		bool braced = weapon is CloneWeapon.DC15S or CloneWeapon.Z6;
		bool blocked = p.GetBool( "b_reload" ) || p.GetBool( "b_safe" ) || p.GetBool( "datapad_open" );
		float age = changed ? 1f : Math.Min( 1f, p.GetFloat( "burst_age" ) + dt );
		if ( !braced || blocked )
			age = 1f;
		else if ( p.GetBool( "b_fire" ) )
			age = 0f;
		p.Set( "burst_age", age );
		// The rifle additive is a single back-and-up displacement. A new pulse
		// loads the shoulder from its current deflection, without restarting a clip.
		float impulse = weapon == CloneWeapon.DC15S && age < .035f ? 1 : 0;
		state.Impulse += (impulse - state.Impulse) * (1 - MathF.Exp( -(impulse > 0 ? 48 : 25) * dt ));
		p.Set( "shot_impulse", state.Impulse );

		if ( braced )
		{
			// For dc15s_run (running + firing in local Overlay space, e.g. Shift+A+W+Fire):
			// Split pelvis counter-rotation naturally the way a real human aims on a diagonal run:
			//  - Spine twists only a gentle, realistic +-18 deg via strafe_stabilize (zero torso
			//    warping, zero chestplate stretching, zero waist hinge!)
			//  - Head + Arms + DC-15S smoothly pivot the remaining +-24 deg via run_arm_yaw Blend1D!
			bool runFire = weapon == CloneWeapon.DC15S && !blocked
				&& anim.IsTagActive( "carry_dc15s_run" ) && body.SceneModel != null;
			if ( runFire )
			{
				var pelvis = body.SceneModel.GetBoneWorldTransform( "pelvis" );
				var forward = (body.WorldRotation.Inverse * pelvis.Rotation).Left;
				float pelvisYaw = MathF.Atan2( forward.y, forward.x ).RadianToDegree();
				// strafe_stabilize (LookAtNode, ReferenceBone=root_IK) sets spine_2's ABSOLUTE yaw!
				// Keep spine_2 halfway toward pelvis (+-24 deg max) so the torso only twists gently
				// (~6-9 deg per vertebra, ZERO chestplate warping!), while HEAD + ARMS + DC-15S
				// smoothly pivot -targetSpine (+-24 deg) via run_arm_yaw Blend1D to aim dead straight!
				float targetSpine = Math.Clamp( pelvisYaw * 0.50f, -24f, 24f );
				float targetArms = -targetSpine;
				float k = 1f - MathF.Exp( -18f * dt );
				state.Yaw += (targetSpine - state.Yaw) * k;
				state.ArmYaw += (targetArms - state.ArmYaw) * k;
				state.Weight += (1f - state.Weight) * k;
			}
			else
			{
				float k = 1f - MathF.Exp( -18f * dt );
				state.Yaw += (0f - state.Yaw) * k;
				state.ArmYaw += (0f - state.ArmYaw) * k;
				state.Weight += (0f - state.Weight) * k;
				state.Previous = 0f;
			}
		}

		// Tools and thrown items only have use/toss poses, even if aim is held.
		else if ( !p.GetBool( "b_aim" ) || p.GetBool( "datapad_open" ) || p.GetBool( "b_reload" )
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
		p.Set( "run_arm_yaw", state.ArmYaw );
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

	internal struct MotionState
	{
		public float Yaw, TurnRate, Speed, Hold, Duck, StartHold;
		public bool Initialized, Moving;
	}

	internal static void GroundMotion( GraphParameters p, Rotation basis, Vector3 velocity, Vector3 wish,
		float dt, ref MotionState state )
	{
		// Filter heading in character space. Passing a near-zero signed vector to
		// the eight-way blend would still flip the feet in one evaluation.
		var local = basis.Inverse * velocity.WithZ( 0 );
		var intent = basis.Inverse * wish.WithZ( 0 );
		float speed = local.Length;
		// Prevent brief W-taps in combat idle from kicking hips up/down ("twerking") between
		// BF2's planted leg stance and Citizen's walk cycle: require either a real step
		// (>= 28 in/s) or sustained movement intent (> 0.09s) before breaking planted idle!
		if ( !state.Moving )
		{
			state.StartHold = intent.Length >= 15 || speed >= 15 ? state.StartHold + dt : 0f;
			if ( speed >= 28f || (state.StartHold >= 0.09f && speed >= 14f) )
				state.Moving = true;
			else
				speed = 0f;
		}
		else if ( speed < 8f && intent.Length < 10f )
		{
			state.Moving = false;
			state.StartHold = 0f;
		}

		state.Hold = state.Moving && speed >= 24 ? .16f : Math.Max( 0, state.Hold - dt );
		if ( state.Moving && state.Hold > 0 && speed < 24 )
		{
			// Short taps share a step. No sustained walking against a wall.
			if ( intent.Length >= 12 ) speed = Math.Min( intent.Length, Math.Max( 24, state.Speed ) );
			else if ( state.Hold > .06f ) speed = Math.Min( 40, state.Speed );
		}
		var target = intent.Length >= 12 ? intent : local;
		if ( state.Moving && target.Length > 10 )
		{
			float facing = target.EulerAngles.yaw;
			if ( state.Speed < 10 ) state.Yaw = facing;
			float delta = new Angles( 0, facing - state.Yaw, 0 ).Normal.yaw;
			// Resolve the ambiguous half-turn consistently even with input noise.
			if ( Math.Abs( delta ) > 165 )
				delta = (Math.Abs( state.TurnRate ) > 100 ? MathF.Sign( state.TurnRate ) : 1) * Math.Abs( delta );
			float rate = Math.Clamp( delta * 16, -440, 440 );
			state.TurnRate += (rate - state.TurnRate) * (1 - MathF.Exp( -34 * dt ));
			state.Yaw = new Angles( 0, state.Yaw + state.TurnRate * Math.Min( dt, .06f ), 0 ).Normal.yaw;
		}
		else state.TurnRate = 0;
		float accelRate = speed < 48f ? 11f : 19f;
		state.Speed += (speed - state.Speed) * (1 - MathF.Exp( -accelRate * dt ));
		var planar = basis * Rotation.FromYaw( state.Yaw ).Forward * state.Speed;
		Motion( p, basis, planar.WithZ( velocity.z ), planar );
		p.Set( "combat_intent_speed", state.Speed );

		float duck = p.GetFloat( "duck" );
		state.Duck = state.Initialized ? state.Duck + (duck - state.Duck) * (1 - MathF.Exp( -12 * dt )) : duck;
		state.Initialized = true;
		p.Set( "duck", state.Duck );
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

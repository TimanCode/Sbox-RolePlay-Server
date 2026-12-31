using System;
using static Roleplay.CharacterMovement;

namespace Roleplay;

public sealed partial class LaatSpace
{
	Vector3 velocity, hoverCenter;
	float hoverTime;
	float yawRate, rollRate, cooldown, warning;
	bool left;
	// Editor and server failure inputs. Only the authority integrates the resulting forces.
	[Property] public bool LeftEngineFailed { get; set; }
	[Property] public bool RightEngineFailed { get; set; }
	[Property] public bool FrontLiftFailed { get; set; }
	[Property] public bool RearLiftFailed { get; set; }
	[Property] public bool LeftLiftFailed { get; set; }
	[Property] public bool RightLiftFailed { get; set; }
	[Property] public bool StabilizersFailed { get; set; }
	[Property] public bool PowerFailed { get; set; }

	const float Metre = 1 / .0254f;
	internal bool LowHover => !Landed && Surface && Clearance <= 48 && Speed < 12 &&
		Math.Abs( yawRate ) < 3 && Math.Abs( rollRate ) < 3 && WorldRotation.Up.z > .998f && !Obstructed;

	internal void ToggleRamp() => RampOpening = !RampOpening;

	internal void ToggleDoors()
	{
		Opening = !Opening;
	}

	// Swept volumes cover the belly, nose, engines and both outboard wing pods.
	// Offsets are measured in ship space, independently of the visual mesh axes.
	static readonly (Vector3 Center, Vector3 Size)[] hulls =
	{
		(new( 12, 0, 68 ), new( 560, 154, 136 )),
		(new( 316, 0, 67 ), new( 76, 94, 122 )),
		(new( 378, 0, 32 ), new( 80, 84, 18 )),
		(new( -110, 0, 201 ), new( 434, 192, 154 )),
		(new( 176, 0, 163 ), new( 186, 72, 90 )),
		(new( -125, 0, 245 ), new( 380, 206, 114 )),
		(new( -98, 0, 167 ), new( 183, 637, 108 )),
		(new( -90, 361, 102 ), new( 118, 154, 168 )),
		(new( -90, -361, 102 ), new( 118, 154, 168 ))
	};

	bool Sweep( Vector3 motion, Rotation next, out Vector3 normal )
	{
		normal = default;
		float fraction = 1;
		foreach ( var box in hulls )
		{
			var from = Point( box.Center );
			var to = WorldPosition + motion + next * box.Center;
			var trace = Scene.Trace.Box( box.Size, from, to ).Rotated( next ).IgnoreGameObjectHierarchy( GameObject ).Run();
			if ( trace.StartedSolid )
			{
				normal = default;
				return false;
			}
			if ( !trace.Hit || trace.Fraction >= fraction ) continue;
			fraction = trace.Fraction;
			normal = trace.Normal;
		}
		if ( fraction >= 1 ) return true;
		WorldPosition += motion * Math.Max( 0, fraction - .01f );
		return false;
	}

	static float Approach( float from, float to, float step ) => from + Math.Clamp( to - from, -step, step );

	// Check support under the fuselage and clearance under both wing pods.
	bool Ground( out float nearest )
	{
		var floor = Scene.Trace.Ray( WorldPosition + Vector3.Up * 4, WorldPosition + Vector3.Down * 10000 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		Surface = floor.Hit;
		Clearance = Surface ? Math.Max( 0, floor.Distance - 4 ) : 10000;
		nearest = Clearance;
		bool supported = Surface && floor.Normal.z >= .8f;
		if ( Clearance > 1500 ) return false;
		var level = Rotation.FromYaw( WorldRotation.Angles().yaw );
		foreach ( var offset in probes )
		{
			var at = WorldPosition + level * offset;
			var hit = Scene.Trace.Ray( at + Vector3.Up * 24, at + Vector3.Down * 1600 )
				.IgnoreGameObjectHierarchy( GameObject ).Run();
			if ( hit.Hit ) nearest = Math.Min( nearest, Math.Max( 0, hit.Distance - 24 ) );
			if ( offset.y == 0 && (!hit.Hit || hit.Normal.z < .8f || Math.Abs( hit.Distance - 24 - Clearance ) > 12) )
				supported = false;
		}
		return supported;
	}

	static readonly Vector3[] probes = { new( 260, 0, 0 ), new( -240, 0, 0 ), new( -90, 361, 0 ), new( -90, -361, 0 ) };

	void Fly( CharacterMovement driver, float dt )
	{
		bool supported = Ground( out float nearest );
		bool controlled = driver.IsValid() && !PowerFailed;
		var move = controlled ? driver.FlightStick : default;
		int failures = (FrontLiftFailed ? 1 : 0) + (RearLiftFailed ? 1 : 0) + (LeftLiftFailed ? 1 : 0) + (RightLiftFailed ? 1 : 0);
		bool up = controlled && failures == 0 && driver.Held( Ascend );
		bool down = controlled && driver.Held( Crouch );
		if ( up && Landed ) Opening = RampOpening = false;
		if ( Landed && (!up || Doors > 0 || Ramp > 0) )
		{
			hoverTime = 0;
			velocity = default;
			Speed = yawRate = rollRate = 0;
			return;
		}

		// Momentum stays in world space. A heading change only rotates the thrust axes.
		var angles = WorldRotation.Angles();
		var level = Rotation.FromYaw( angles.yaw );
		float rate = 58;
		float cruise = Math.Clamp( (velocity.Dot( level.Forward ) * .09144f - 60) / 120, 0, 1 );
		cruise *= cruise * (3 - 2 * cruise);
		float load = 1 / (1 + TroopCount * .015f);
		float engines = PowerFailed ? 0 : (LeftEngineFailed ? 0 : .5f) + (RightEngineFailed ? 0 : .5f);
		float limit = controlled && driver.Held( Run ) ? 620 : 320;
		float thrust = move.x * (move.x < 0 ? 45 : limit) / .09144f * engines;
		float strafe = move.y * 70 / .09144f * (1 - .8f * cruise);
		// Bank redirects existing momentum. Repulsors damp sideslip mainly in hover.
		float slip = MathF.Atan2( velocity.Dot( level.Left ), velocity.Dot( level.Forward ) ) * (180 / MathF.PI);
		float bend = cruise * Math.Clamp( .65f * yawRate - .35f * angles.roll - 2 * slip, -rate, rate );
		velocity = Rotation.FromYaw( bend * dt ) * velocity;
		float forward = velocity.Dot( level.Forward );
		float lateral = velocity.Dot( level.Left );
		bool reverse = move.x < 0 && forward > 0;
		float drag = controlled && move.x == 0 ? 12 - 9 * cruise : 12;
		float acceleration = reverse ? 34 : Math.Abs( thrust ) < Math.Abs( forward ) ? drag : 14 * engines;
		float turn = controlled ? new Angles( 0, driver.Aim.yaw - angles.yaw, 0 ).Normal.yaw : 0;
		float steering = Math.Clamp( turn * 3.5f, -rate, rate );
		float bias = ((LeftEngineFailed ? 1 : 0) - (RightEngineFailed ? 1 : 0)) * move.x * 14;
		yawRate = Approach( yawRate, Math.Clamp( steering + bias, -rate, rate ),
			(StabilizersFailed ? 32 : 220) * load * dt );
		float pitch = controlled ? driver.Aim.pitch : 0;
		float roll = -yawRate / rate * (10 + 45 * cruise) - move.y * 8;
		pitch += (FrontLiftFailed ? 18 : 0) - (RearLiftFailed ? 18 : 0);
		roll += (RightLiftFailed ? 18 : 0) - (LeftLiftFailed ? 18 : 0);

		// Hold a fixed point while the repulsors make small, out-of-phase corrections.
		float heave = 0;
		if ( controlled && !StabilizersFailed && failures == 0 && !up && !down &&
			move.x == 0 && move.y == 0 && Math.Abs( turn ) < 2 && Math.Abs( yawRate ) < 3 &&
			Speed < 12 && nearest > 12 && !Obstructed )
		{
			if ( hoverTime == 0 || WorldPosition.Distance( hoverCenter ) > 12 ) hoverCenter = WorldPosition;
			hoverTime += dt;
			float t = Math.Max( 0, hoverTime - .75f );
			float blend = Math.Min( 1, t ) * Math.Clamp( (nearest - 12) / 18, 0, 1 );
			float sway = MathF.Sin( t * 1.12f ) + .25f * MathF.Sin( t * 1.83f );
			var offset = WorldPosition - hoverCenter;
			strafe = Math.Clamp( (blend * 6 * sway - offset.Dot( level.Left )) * 2, -9, 9 );
			// Keep the bob on the same side of the troop boarding threshold.
			float amplitude = Math.Clamp( Math.Abs( Clearance - offset.z - 48 ) - .1f, 0, 2.4f );
			heave = Math.Clamp( (blend * amplitude * MathF.Sin( t * 1.58f ) - offset.z) * 2, -4, 4 );
			roll += blend * .95f * sway;
		}
		else hoverTime = 0;

		// Limit tilt by the projected drop of the nose and wing pods near the ground.
		// Reserve time to level out before a fast descent reaches the terrain.
		float response = StabilizersFailed ? .35f : 1;
		float descent = Math.Max( 0, -velocity.z );
		float room = Math.Max( 0, nearest - 5 - descent * 1.1f / response );
		float pitchLimit = MathF.Asin( Math.Min( 1, room / 418 ) ) * (180 / MathF.PI);
		float rollLimit = MathF.Asin( Math.Min( 1, room / 438 ) ) * (180 / MathF.PI);
		pitch = Math.Clamp( Math.Clamp( pitch, -45, 55 ), -pitchLimit, pitchLimit );
		roll = Math.Clamp( roll, -rollLimit, rollLimit );
		float rollError = roll - angles.roll;
		rollRate = Approach( rollRate, Math.Clamp( rollError * 6, -120, 120 ), 480 * load * response * dt );
		float rollStep = rollRate * dt;
		if ( Math.Abs( rollStep ) > Math.Abs( rollError ) && rollStep * rollError > 0 )
		{
			rollStep = rollError;
			rollRate = 0;
		}
		var next = new Angles( Approach( angles.pitch, pitch, 60 * response * dt ),
			angles.yaw + yawRate * dt, angles.roll + rollStep ).ToRotation();

		// Forward drive follows the hull. Braking and reverse stay horizontal.
		float horizontal = next.Forward.WithZ( 0 ).Length;
		float target = thrust > 0 ? thrust * horizontal : thrust;
		float push = Approach( forward, target, acceleration * Metre * load * dt ) - forward;
		float slide = Approach( lateral, strafe, (10 - 5 * cruise) * Metre * load * dt ) - lateral;
		velocity += level.Forward * push + level.Left * slide;
		float drive = thrust > 0 ? Math.Clamp( (forward + push) / horizontal, 0, thrust ) : 0;
		float vertical = drive * next.Forward.z + heave;
		// Opposing lift arrests a dive or climb without forcing a change of pitch.
		if ( up ) vertical = Math.Max( 0, vertical + 25 * Metre );
		else if ( down ) vertical = Math.Min( 0, vertical - 45 * Metre );
		if ( !controlled ) vertical = Surface ? -150 : 0;
		float brake = 48 * Metre * load;
		if ( vertical < 0 && Surface )
			vertical = Math.Max( vertical, -Math.Max( 35, Math.Min( MathF.Sqrt( 1.6f * brake * nearest ), Clearance * 1.8f ) ) );
		if ( failures == 4 ) velocity.z -= 9.81f * Metre * dt;
		else
		{
			if ( failures > 0 ) vertical = Math.Min( vertical, -failures * 55 );
			bool braking = vertical * velocity.z < 0 || Math.Abs( vertical ) < Math.Abs( velocity.z );
			velocity.z = Approach( velocity.z, vertical, (braking ? brake : (vertical < 0 ? 32 : 16) * Metre * load) * dt );
		}
		var motion = velocity * dt;
		if ( Sweep( motion, next, out var normal ) )
		{
			WorldPosition += motion;
			WorldRotation = next;
		}
		else
		{
			if ( Clearance > 5 || normal.z < .8f ) warning = .8f;
			// A blocked bank must not prevent backing away from a wall.
			if ( normal.IsNearlyZero() && Sweep( motion, WorldRotation, out normal ) )
				WorldPosition += motion;
			else if ( normal.IsNearlyZero() ) velocity = default;
			else velocity -= normal * Math.Min( 0, velocity.Dot( normal ) );
		}
		Speed = velocity.Length;
		bool touch = supported && Clearance < 5 && !up && Speed < 5;
		if ( !supported && Clearance < 5 ) warning = .8f;
		if ( !Landed && touch ) Opening = RampOpening = true;
		Landed = touch;
	}

	protected override void OnFixedUpdate()
	{
		if ( ramp.IsValid() ) ramp.LocalRotation = Rotation.FromPitch( 30 * (1 - Ramp) );
		foreach ( var gate in gates )
			if ( gate.IsValid() ) gate.Enabled = Doors < .95f;
		if ( CharacterLab.Authority ) Simulate( Time.Delta );
	}

	void Simulate( float dt )
	{
		for ( int i = 1; i <= Capacity; i++ )
			if ( !Free( i ) && !crew[i].IsValid() ) Release( i );
		Doors = Approach( Doors, Opening ? 1 : 0, dt / .55f );
		Ramp = Approach( Ramp, RampOpening ? 1 : 0, dt / .55f );
		var pilot = crew[Pilot].IsValid() ? crew[Pilot] : crew[Copilot];
		var gunner = crew[Copilot].IsValid() ? crew[Copilot] : crew[Pilot];
		Power = pilot.IsValid() || !Landed;
		if ( Power ) Fly( pilot, dt );
		warning = Math.Max( 0, warning - dt );
		Obstructed = warning > 0 && !Landed;
		for ( int i = 1; i <= Capacity; i++ )
			if ( crew[i].IsValid() ) crew[i].FollowAircraft();
		AimCannons( gunner, dt );
	}

	[Sync( SyncFlags.FromHost )] public Angles Traverse { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool OnTarget { get; private set; }

	// The source front_turret clips reach 16.6 degrees left/right and 14.3 degrees vertically.
	static Vector3 Pivot( bool port ) => new( 310.8f, port ? 37.34f : -37.55f, 30.09f );
	static Vector3 Barrel( bool port ) => new( 108, port ? -3.11f : 3.11f, 3.35f );
	internal Vector3 GunPivot => Point( new Vector3( 310.8f, 0, 30.09f ) );
	internal Rotation GunRotation => WorldRotation * Traverse.ToRotation();
	internal Vector3 SightOrigin => GunPivot + GunRotation * new Vector3( 108, 0, 3.35f );
	internal Vector3 SightTarget => Point( Vector3.Up * 160 ) + GunRotation.Forward * 6000;

	void AimCannons( CharacterMovement gunner, float dt )
	{
		var requested = gunner.IsValid() ? (WorldRotation.Inverse * gunner.Aim.ToRotation()).Angles().Normal : Angles.Zero;
		float pitch = Math.Clamp( requested.pitch, -14, 14 );
		float yaw = Math.Clamp( requested.yaw, -16, 16 );
		Traverse = new Angles( Approach( Traverse.pitch, pitch, 95 * dt ), Approach( Traverse.yaw, yaw, 95 * dt ), 0 );
		OnTarget = gunner.IsValid() && Math.Abs( requested.yaw - Traverse.yaw ) < 1 && Math.Abs( requested.pitch - Traverse.pitch ) < 1;
		cooldown = Math.Max( 0, cooldown - dt );
		if ( !OnTarget || !gunner.Held( Trigger ) || cooldown > 0 ) return;
		cooldown = .16f;
		left = !left;
		var pivot = Point( Pivot( left ) );
		var muzzle = pivot + WorldRotation * Traverse.ToRotation() * Barrel( left );
		var obstruction = Scene.Trace.Ray( pivot, muzzle ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( obstruction.Hit || obstruction.StartedSolid ) return;
		var target = gunner.CannonTarget();
		gunner.Cannon( muzzle, (target - muzzle).Normal );
	}
}

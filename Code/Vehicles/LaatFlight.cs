using System;
using static Roleplay.CharacterMovement;

namespace Roleplay;

public sealed partial class LaatSpace
{
	Vector3 velocity;
	float yawRate, cooldown, warning;
	bool left;
	internal void ToggleDoors()
	{
		if ( Parked ) Opening = !Opening;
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

	void Fly( CharacterMovement driver, float dt )
	{
		var floor = Scene.Trace.Ray( WorldPosition + Vector3.Up * 4, WorldPosition + Vector3.Down * 10000 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		Surface = floor.Hit;
		Clearance = Math.Max( 0, floor.Distance - 4 );
		bool controlled = driver.IsValid();
		var move = controlled ? driver.FlightStick : default;
		bool up = controlled && driver.Held( Ascend );
		bool down = !controlled || driver.Held( Crouch );
		if ( up ) Opening = false;
		if ( Landed && !up && Speed < 5 )
		{
			velocity = default;
			Speed = yawRate = 0;
			return;
		}
		if ( Doors > 0 ) return;
		// Level the long nose and wing tips before touchdown, even with a steep mouse angle.
		var angles = WorldRotation.Angles();
		float turn = controlled ? new Angles( 0, driver.Aim.yaw - angles.yaw, 0 ).Normal.yaw : 0;
		yawRate = Approach( yawRate, Math.Clamp( turn * 2.8f, -62, 62 ), 140 * dt );
		float bank = Math.Clamp( (Clearance - 30) / 650, 0, 1 );
		float pitch = controlled && !(down && Clearance < 550) ? Math.Clamp( driver.Aim.pitch, -75, 75 ) * bank : 0;
		float roll = (-yawRate * .28f - move.y * 10) * bank;
		var next = new Angles( Approach( angles.pitch, pitch, 42 * dt ), angles.yaw + yawRate * dt,
			Approach( angles.roll, roll, 52 * dt ) ).ToRotation();
		var target = next.Forward * move.x * (move.x < 0 ? 380 : controlled && driver.Held( Run ) ? 1900 : 1040)
			+ Rotation.FromYaw( angles.yaw ).Left * move.y * 460
			+ Vector3.Up * ((up ? 540 : 0) - (down ? 360 : 0));
		if ( !controlled ) target = floor.Hit ? Vector3.Down * 150 : Vector3.Zero;
		// Reserve braking distance for a dive. The last few metres use the landing thrusters.
		if ( target.z < 0 && floor.Hit )
		{
			float descent = Math.Min( MathF.Sqrt( 2 * 680 * Clearance ), Clearance * 1.8f );
			target.z = Math.Max( target.z, -Math.Max( 35, descent ) );
		}
		float accel = target.Dot( velocity ) < velocity.LengthSquared ? 1100 : 680;
		var delta = target - velocity;
		velocity += delta.Normal * Math.Min( delta.Length, accel * dt );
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
		bool touch = Clearance < 5 && !up && Speed < 5;
		if ( !Landed && touch ) Opening = true;
		Landed = touch;
	}

	protected override void OnFixedUpdate()
	{
		if ( ramp.IsValid() ) ramp.LocalRotation = Rotation.FromPitch( 30 * (1 - Doors) );
		foreach ( var gate in gates )
			if ( gate.IsValid() ) gate.Enabled = Doors < .95f;
		if ( CharacterLab.Authority ) Simulate( Time.Delta );
	}

	void Simulate( float dt )
	{
		for ( int i = 1; i <= Capacity; i++ )
			if ( !Free( i ) && !crew[i].IsValid() ) Release( i );
		Doors = Approach( Doors, Opening ? 1 : 0, dt * 15 / 43 );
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

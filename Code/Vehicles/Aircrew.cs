using System;

namespace Roleplay;

public sealed partial class CharacterMovement
{
	[Sync( SyncFlags.FromHost )] public LaatSpace Aircraft { get; private set; }
	[Sync( SyncFlags.FromHost )] public int StationId { get; private set; }
	internal Vector3 FlightStick => age > .25f ? default : axes;
	internal bool Held( int flag ) => age <= .25f && (buttons & flag) != 0;
	internal bool HasControls => Aircraft.IsValid() && Aircraft.Driving( StationId );
	float nextInteraction;

	internal LaatSpace NearbyAircraft() => Scene.GetAllComponents<LaatSpace>().FirstOrDefault( ship => ship.Near( this ) );

	internal Vector3 EyePosition => WorldPosition + Vector3.Up * (Duck ? 42 : 64);

	internal LaatSpace AircraftFromView( Vector3 eye, Rotation rotation, Vector2 offset )
	{
		var target = eye - rotation.Forward * offset.x + rotation.Right * offset.y;
		var trace = Scene.Trace.Sphere( 5, eye, target ).IgnoreGameObjectHierarchy( GameObject ).Run();
		return AimedAircraft( trace.StartedSolid ? eye : trace.EndPosition, rotation.Forward );
	}

	// G on foot must pick the LAAT under the player's crosshair, including from a third-person camera.
	internal LaatSpace AimedAircraft( Vector3 viewOrigin, Vector3 viewDirection )
	{
		if ( viewDirection.LengthSquared < .0001f ) return null;
		var forward = viewDirection.Normal;
		LaatSpace best = null;
		float bestScore = 0, bestDistance = float.MaxValue;
		foreach ( var ship in Scene.GetAllComponents<LaatSpace>() )
		{
			if ( !ship.Entrance( this, out var door, out _, out _ ) ) continue;
			float score = GazeScore( ship, viewOrigin, forward, door, out float distance );
			var hull = ship.Point( new Vector3( 12, 0, 78 ) );
			float hullScore = GazeScore( ship, viewOrigin, forward, hull, out _ );
			if ( hullScore > score ) score = hullScore;
			if ( score < .5f ) continue;
			if ( best == null || score > bestScore + .0001f || Math.Abs( score - bestScore ) <= .0001f && distance < bestDistance )
			{
				best = ship;
				bestScore = score;
				bestDistance = distance;
			}
		}
		return best;
	}

	float GazeScore( LaatSpace ship, Vector3 origin, Vector3 forward, Vector3 point, out float distance )
	{
		var to = point - origin;
		distance = to.Length;
		if ( distance < .01f ) return 1;
		float facing = forward.Dot( to / distance );
		if ( facing < .5f ) return 0;
		var trace = Scene.Trace.Ray( origin, point )
			.IgnoreGameObjectHierarchy( ship.GameObject )
			.IgnoreGameObjectHierarchy( GameObject )
			.Run();
		return trace.Hit || trace.StartedSolid ? 0 : facing;
	}

	internal void UseAircraft( int place )
	{
		AircraftAction? action = place switch
		{
			-3 => AircraftAction.CycleCabin,
			-2 => AircraftAction.ToggleRamp,
			-1 => AircraftAction.ToggleDoors,
			0 => AircraftAction.Exit,
			LaatSpace.Pilot => AircraftAction.BoardPilot,
			LaatSpace.Copilot => AircraftAction.BoardCopilot,
			LaatSpace.Trooper => AircraftAction.BoardTrooper,
			_ => null
		};
		if ( action is { } requested ) UseAircraftAction( requested );
	}

	internal void UseAircraftAction( AircraftAction action, LaatSpace target = null )
	{
		Guid targetId = target.IsValid() ? target.GameObject.Id : Guid.Empty;
		if ( CharacterLab.Authority ) HandleAircraft( Connection.Local, action, targetId );
		else RequestAircraftAction( (int)action, targetId );
	}

	[Rpc.Host]
	void RequestAircraftAction( int action, Guid targetId ) => HandleAircraft( Rpc.Caller, (AircraftAction)action, targetId );

	LaatSpace ResolveAircraft( Guid targetId ) => targetId == Guid.Empty
		? NearbyAircraft()
		: Scene.GetAllComponents<LaatSpace>().FirstOrDefault( ship => ship.GameObject.Id == targetId );

	void HandleAircraft( Connection caller, AircraftAction action, Guid targetId = default )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer || Time.Now < nextInteraction ||
			Life != Life.Alive || Unconscious || locks.Count > 0 || recovery > 0 || JailSeconds > 0 ) return;
		nextInteraction = Time.Now + .3f;
		if ( Aircraft.IsValid() )
		{
			var ship = Aircraft;
			switch ( action )
			{
				case AircraftAction.CycleCabin:
					ship.CycleCabin( StationId );
					return;
				case AircraftAction.CabinWhite:
					ship.SetCabin( LaatSpace.CabinMode.White, StationId );
					return;
				case AircraftAction.CabinRed:
					ship.SetCabin( LaatSpace.CabinMode.Red, StationId );
					return;
				case AircraftAction.CabinGreen:
					ship.SetCabin( LaatSpace.CabinMode.Green, StationId );
					return;
				case AircraftAction.CabinOff:
					ship.SetCabin( LaatSpace.CabinMode.Off, StationId );
					return;
				case AircraftAction.ToggleDoors:
					if ( ship.CanToggleDoors( StationId ) ) ship.ToggleDoors();
					return;
				case AircraftAction.ToggleRamp:
					if ( ship.CanToggleRamp( StationId ) ) ship.ToggleRamp();
					return;
				case AircraftAction.Exit:
					if ( ship.ExitPoint( this, out var pos ) )
					{
						LeaveAircraft();
						WorldPosition = pos;
					}
					else UnloadNotice( "Нужны открытые двери и свободный выход. Десант может выйти при низком зависании, пилоты — после посадки" );
					return;
				default:
					return;
			}
		}
		if ( Seat != Occupancy.OnFoot || flying || Carrying || DatapadOpen || Invisible ) return;
		var nearby = ResolveAircraft( targetId );
		if ( !nearby.IsValid() ) return;
		if ( targetId != Guid.Empty )
		{
			var aimed = AircraftFromView( EyePosition, Aim.ToRotation(), cameraOffset );
			if ( !aimed.IsValid() || aimed.GameObject.Id != nearby.GameObject.Id ) return;
		}
		ApplyOnFootAircraftAction( nearby, action );
	}

	bool ApplyOnFootAircraftAction( LaatSpace ship, AircraftAction action )
	{
		if ( Seat != Occupancy.OnFoot || flying || Carrying || DatapadOpen || Invisible ) return false;
		if ( !ship.IsValid() || !ship.Entrance( this, out _, out _, out _ ) ) return false;
		switch ( action )
		{
			case AircraftAction.ToggleRamp:
				if ( !ship.Parked ) return false;
				ship.ToggleRamp();
				return true;
			case AircraftAction.ToggleDoors:
				if ( !ship.Parked ) return false;
				ship.ToggleDoors();
				return true;
			case AircraftAction.BoardPilot:
			case AircraftAction.BoardCopilot:
			case AircraftAction.BoardTrooper:
				int place = action switch
				{
					AircraftAction.BoardPilot => LaatSpace.Pilot,
					AircraftAction.BoardCopilot => LaatSpace.Copilot,
					_ => LaatSpace.Trooper
				};
				int id = ship.Reserve( this, place );
				if ( id == 0 ) { UnloadNotice( "Место занято или двери закрыты" ); return false; }
				BoardAircraft( ship, id );
				return true;
			default:
				return false;
		}
	}

	void BoardAircraft( LaatSpace ship, int id )
	{
		Aircraft = ship;
		StationId = id;
		DeckOffset = default;
		SetState( Life, Occupancy.Seated );
		Gait = Gait.Idle;
		Combat = Combat.Unarmed;
		Mode = Locomotion.Grounded;
		Duck = climbing = inJump = false;
		Velocity = Wish = Vector3.Zero;
		if ( motor.IsValid() )
		{
			motor.Velocity = Velocity;
			motor.Enabled = false;
		}
		UpdateGun( false, 0 );
		Aim = ship.RiderRotation( id ).Angles().WithRoll( 0 );
		FollowAircraft();
	}

	// Match the interpolated ship transform when the camera follows a moving passenger.
	[Sync( SyncFlags.FromHost | SyncFlags.Interpolate )] public Vector3 DeckOffset { get; private set; }
	internal bool InBay => Aircraft.IsValid() && StationId >= LaatSpace.Trooper;
	internal bool FreeInBay => InBay && Aircraft.Speed * .09144f <= 30f;
	internal bool CanUseWeapon => CanReadDatapad || FreeInBay && !Carrying && Life == Life.Alive && !Unconscious && !Invisible;
	internal Vector3 DeckPosition => LaatSpace.Station( StationId ) + DeckOffset;

	void MoveInBay( float dt )
	{
		bool active = FreeInBay && CanUseWeapon;
		if ( age > .25f ) ClearInput();
		jump = false;
		Duck = active && Held( Crouch );
		Combat = active && Held( AimButton ) ? Combat.Aiming : Combat.Unarmed;
		var local = Aircraft.WorldRotation.Inverse * Rotation.FromYaw( Aim.yaw );
		var step = active ? (local * axes).WithZ( 0 ) * (Duck ? 48 : 92) * dt : Vector3.Zero;
		var from = DeckPosition;
		// Keep the capsule inside the deck even when both exits are open.
		var to = new Vector3( Math.Clamp( from.x + step.x, -76, 96 ), Math.Clamp( from.y + step.y, -40, 40 ), 14 );
		DeckOffset = to - LaatSpace.Station( StationId );
		Velocity = Wish = Aircraft.WorldRotation * (to - from) / Math.Max( dt, .001f );
		Gait = Velocity.IsNearlyZero() ? Gait.Idle : Duck ? Gait.Crouch : Gait.Walk;
		FollowAircraft();
	}

	internal void FollowAircraft()
	{
		WorldPosition = Aircraft.Point( DeckPosition );
		WorldRotation = InBay ? Rotation.FromYaw( Aim.yaw ) : Aircraft.RiderRotation( StationId );
	}

	void LeaveAircraft()
	{
		if ( StationId == 0 ) return;
		if ( Aircraft.IsValid() ) Aircraft.Release( StationId );
		if ( InBay )
		{
			Duck = false;
			Velocity = Wish = Vector3.Zero;
			Gait = Gait.Idle;
		}
		DeckOffset = default;
		StationId = 0;
		Aircraft = null;
		WorldRotation = Rotation.FromYaw( Aim.yaw );
		motor.Enabled = true;
		SetState( Life, Occupancy.OnFoot );
	}

	// Both barrels converge on the first visible surface under the sight.
	// The separate muzzle trace still stops a shot if cover blocks one side.
	internal Vector3 CannonTarget()
	{
		var center = Aircraft.SightOrigin;
		var direction = (Aircraft.SightTarget - center).Normal;
		var target = ShotEnd( center, direction, out _, out _, out _ );
		return center.Distance( target ) < 120 ? center + direction * 120 : target;
	}

	internal void Cannon( Vector3 start, Vector3 direction )
	{
		var end = ShotEnd( start, direction, out var target, out var hit, out var normal );
		if ( target.IsValid() )
			target.simulation?.Confirm( Guid.NewGuid(), LabAction.Hit, Zone.Chest, 80 );
		Aircraft.Bolt( start, end, hit, normal, target.IsValid() );
	}
}

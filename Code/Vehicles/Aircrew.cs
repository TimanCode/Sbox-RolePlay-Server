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

	internal void UseAircraft( int place )
	{
		if ( CharacterLab.Authority ) HandleAircraft( Connection.Local, place );
		else RequestAircraft( place );
	}

	[Rpc.Host]
	void RequestAircraft( int place ) => HandleAircraft( Rpc.Caller, place );

	void HandleAircraft( Connection caller, int place )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer || Time.Now < nextInteraction ||
			Life != Life.Alive || Unconscious || locks.Count > 0 || recovery > 0 || JailSeconds > 0 ) return;
		nextInteraction = Time.Now + .3f;
		if ( Aircraft.IsValid() )
		{
			if ( place == -1 && (StationId <= LaatSpace.Copilot || !Aircraft.Opening) ) Aircraft.ToggleDoors();
			if ( place != 0 ) return;
			if ( Aircraft.ExitPoint( this, out var pos ) )
			{
				LeaveAircraft();
				WorldPosition = pos;
			}
			else UnloadNotice( "Для выхода нужна посадка, открытые двери и свободное место" );
			return;
		}
		if ( Seat != Occupancy.OnFoot || flying || Carrying || DatapadOpen || Invisible ) return;
		var ship = NearbyAircraft();
		if ( !ship.IsValid() ) return;
		if ( place == -1 && ship.Parked ) { ship.ToggleDoors(); return; }
		int id = ship.Reserve( this, place );
		if ( id == 0 ) { UnloadNotice( "Место занято или двери закрыты" ); return; }
		Aircraft = ship;
		StationId = id;
		SetState( Life, Occupancy.Seated );
		Gait = Gait.Idle;
		Combat = Combat.Unarmed;
		Mode = Locomotion.Grounded;
		Duck = climbing = inJump = false;
		motor.Velocity = Velocity = Wish = Vector3.Zero;
		motor.Enabled = false;
		UpdateGun( false, 0 );
		FollowAircraft();
		Aim = WorldRotation.Angles().WithRoll( 0 );
	}

	internal void FollowAircraft()
	{
		WorldPosition = Aircraft.Point( LaatSpace.Station( StationId ) );
		WorldRotation = Aircraft.RiderRotation( StationId );
	}

	void LeaveAircraft()
	{
		if ( StationId == 0 ) return;
		if ( Aircraft.IsValid() ) Aircraft.Release( StationId );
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

using System;

namespace Roleplay;

public sealed partial class CharacterMovement
{
	[Sync( SyncFlags.FromHost )] public bool Carrying { get; internal set; }
	ProductionPoint loader;
	internal string CargoMessage { get; private set; }
	internal double CargoMessageUntil { get; private set; }

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	internal void UnloadNotice( string text )
	{
		CargoMessage = text;
		CargoMessageUntil = RealTime.NowDouble + 3;
	}

	internal void Board( ProductionPoint point )
	{
		if ( !point.Available || flying || Carrying || Seat != Occupancy.OnFoot || JailSeconds > 0 ) throw new Units.UnitError( "Busy" );
		loader = point;
		point.Operator = this;
		SetState( Life, Occupancy.Seated );
		Gait = Gait.Idle;
		Velocity = Wish = Vector3.Zero;
		DriveLoader( default, 0 );
	}

	[Rpc.Host]
	internal void ExitLoader()
	{
		if ( Rpc.Caller == peer && loader.IsValid() ) LeaveLoader();
	}

	void LeaveLoader()
	{
		if ( loader.IsValid() )
		{
			foreach ( var side in new[] { loader.WorldRotation.Right, loader.WorldRotation.Left } )
			{
				var pos = loader.WorldPosition + side * 62;
				if ( Scene.Trace.Sphere( 16, pos + Vector3.Up * 17, pos + Vector3.Up * 57 )
					.IgnoreGameObjectHierarchy( GameObject ).Run().Hit ) continue;
				WorldPosition = pos;
				break;
			}
			loader.Operator = null;
		}
		loader = null;
		SetState( Life, Occupancy.OnFoot );
	}

	void DriveLoader( Vector3 move, float dt )
	{
		var rot = loader.WorldRotation * Rotation.FromYaw( move.y * 85 * dt );
		var next = loader.WorldPosition + rot.Forward * (move.x * 225 * dt);
		var hit = Scene.Trace.Box( new Vector3( 160, 76, 46 ), loader.WorldPosition + Vector3.Up * 25, next + Vector3.Up * 25 )
			.Rotated( rot ).IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( loader.GameObject ).Run();
		if ( !hit.Hit && !hit.StartedSolid )
		{
			loader.WorldRotation = rot;
			loader.WorldPosition = next;
		}
		WorldPosition = loader.WorldPosition + Vector3.Up * 48;
		WorldRotation = loader.WorldRotation;
	}
}

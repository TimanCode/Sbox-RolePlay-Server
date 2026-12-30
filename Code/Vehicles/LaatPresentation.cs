using System;

namespace Roleplay;

public sealed partial class LaatSpace
{
	SoundHandle engine;
	bool previousOpening, wasLanded;
	const string Audio = "sounds/bf2/ambience/";

	void PoseDoors()
	{
		float time = Opening ? Doors : 1 - Doors;
		Pose( skin, Opening ? "Door_Open_Both" : "Door_Closed_Both", time );
		Pose( hatch, Opening ? "Rear_Hatch_Open" : "Rear_Hatch_Closed", time );
	}

	static void Pose( SkinnedModelRenderer renderer, string sequence, float time )
	{
		if ( renderer.Sequence.Name != sequence )
		{
			renderer.Sequence.Name = sequence;
			renderer.Sequence.Looping = false;
			renderer.Sequence.PlaybackRate = 0;
		}
		renderer.Sequence.TimeNormalized = time;
	}

	protected override void OnUpdate()
	{
		if ( !skin.IsValid() ) return;
		PoseDoors();
		if ( Opening != previousOpening )
		{
			previousOpening = Opening;
			Sound.Play( Audio + (Opening ? "doors/door_kamino_metal_large_open.sound" : "doors/door_kamino_metal_large_close.sound"), Point( Vector3.Up * 80 ) );
		}
		if ( wasLanded != Landed )
		{
			wasLanded = Landed;
			Sound.Play( Audio + "republic_vehicles/laat_downwash.sound", Point( Vector3.Up * 36 ) );
		}
		if ( !Power )
		{
			StopEngine();
			return;
		}
		var source = Point( new( -140, 0, 204 ) );
		if ( !engine.IsValid() || engine.Finished )
			engine = Sound.Play( Audio + "republic_vehicles/laat_engine_loop_close.sound", source );
		if ( engine.IsValid() )
		{
			engine.Position = source;
			engine.Pitch = .79f + Math.Clamp( Speed / 3200, 0, .56f );
			engine.Volume = Landed ? .32f : .76f;
		}
	}

	protected override void OnPreRender()
	{
		if ( !skin.IsValid() ) return;
		// This sequence renderer applies the override in model space (verified against the live muzzle bones).
		var toModel = Rotation.FromYaw( 90 );
		var rotation = toModel * Traverse.ToRotation();
		var bone = rotation * Rotation.FromYaw( 90 );
		for ( int i = 0; i < 2; i++ )
		{
			bool port = i == 0;
			var pivot = toModel * Pivot( port );
			skin.SetBoneTransform( port ? "L_Cannon_Base" : "R_Cannon_Base", new Transform( pivot, bone ) );
			skin.SetBoneTransform( port ? "L_Cannon_End" : "R_Cannon_End", new Transform( pivot + rotation * Barrel( port ), bone ) );
		}
	}

	void StopEngine()
	{
		if ( engine.IsValid() ) engine.Stop( .45f );
		engine = null;
	}

	protected override void OnDestroy() => StopEngine();

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	internal void Bolt( Vector3 start, Vector3 end, bool hit, Vector3 normal, bool character )
	{
		if ( Application.IsDedicatedServer ) return;
		PlasmaBolt.Fire( start, end, hit, normal, CloneWeapon.DC15X, character );
		CloneAudio.PlayFire( CloneWeapon.DC15X, start );
	}

	internal void View( CameraComponent camera, int place, Angles aim, int mode )
	{
		var look = aim.ToRotation();
		var focus = Point( Vector3.Up * 160 );
		if ( Gunner( place ) && Input.Down( "Attack2" ) )
		{
			camera.WorldPosition = Scene.Trace.Sphere( 3, GunPivot, SightOrigin ).IgnoreGameObjectHierarchy( GameObject ).Run().EndPosition;
			camera.WorldRotation = Rotation.LookAt( SightTarget - camera.WorldPosition, WorldRotation.Up );
			return;
		}
		if ( mode == 2 || place >= Trooper && mode == 0 )
		{
			var eye = place switch
			{
				Pilot => new Vector3( 286, 0, 157 ),
				Copilot => new Vector3( 190, -10, 195 ),
				_ => Station( place ) + Vector3.Up * 64
			};
			camera.WorldPosition = Point( eye );
			camera.WorldRotation = look;
			return;
		}
		var desired = focus - look.Forward * (mode == 0 ? 1390 : 1810) + look.Up * 220;
		var trace = Scene.Trace.Sphere( 12, focus, desired ).IgnoreGameObjectHierarchy( GameObject ).Run();
		camera.WorldPosition = trace.EndPosition;
		camera.WorldRotation = Rotation.LookAt( focus + look.Forward * 6000 - camera.WorldPosition, Vector3.Up );
	}
}

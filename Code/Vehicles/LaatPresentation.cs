using System;

namespace Roleplay;

public sealed partial class LaatSpace
{
	SoundHandle idle, drone, engine;
	float airborne, throttle;
	CharacterMovement listener;
	bool previousOpening, previousRampOpening;
	const string Audio = "sounds/bf2/ambience/";
	readonly PointLight[] cabinLights = new PointLight[2];
	CabinMode? displayedCabin;

	void CreateCabinLights()
	{
		for ( int i = 0; i < cabinLights.Length; i++ )
		{
			var lamp = new GameObject( GameObject, true, "LAAT cabin light" ) { NetworkMode = NetworkMode.Never };
			lamp.LocalPosition = new Vector3( i == 0 ? 62 : -52, 0, 110 );
			var light = lamp.Components.Create<PointLight>();
			light.Radius = 172;
			light.Shadows = true;
			cabinLights[i] = light;
		}
		ApplyCabinLights();
	}

	void ApplyCabinLights()
	{
		var color = Cabin switch
		{
			CabinMode.Red => new Color( 1, .035f, .015f ),
			CabinMode.Green => new Color( .02f, 1, .12f ),
			_ => new Color( .8f, .91f, 1 )
		};
		foreach ( var light in cabinLights )
		{
			light.Enabled = Enabled && Cabin != CabinMode.Off;
			light.LightColor = color;
			light.Intensity = Cabin == CabinMode.White ? 1.4f : 2.4f;
		}
		displayedCabin = Cabin;
	}

	void PoseDoors()
	{
		float time = Opening ? Doors : 1 - Doors;
		Pose( skin, Opening ? "Door_Open_Both" : "Door_Closed_Both", time );
		Pose( hatch, RampOpening ? "Rear_Hatch_Open" : "Rear_Hatch_Closed", RampOpening ? Ramp : 1 - Ramp );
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
		if ( Application.IsDedicatedServer ) return;
		if ( displayedCabin != Cabin ) ApplyCabinLights();
		if ( Occupied != 0 && (!listener.IsValid() || !listener.Local) )
			listener = Scene.GetAllComponents<CharacterMovement>().FirstOrDefault( pawn => pawn.Local );
		bool aboard = listener.IsValid() && listener.Local && listener.Aircraft == this;
		if ( Opening != previousOpening || RampOpening != previousRampOpening )
		{
			bool opening = Opening != previousOpening ? Opening : RampOpening;
			previousOpening = Opening;
			previousRampOpening = RampOpening;
			var door = Sound.Play( Audio + (opening ? "doors/door_kamino_metal_large_open.sound" : "doors/door_kamino_metal_large_close.sound"), Point( Vector3.Up * 80 ) );
			Mix( door, aboard, 1.5f, .8f );
		}
		if ( !Power )
		{
			StopEngine();
			return;
		}
		airborne = Approach( airborne, Landed ? 0 : 1, Time.Delta * 1.5f );
		throttle = Approach( throttle, Math.Clamp( Speed * .09144f / 320, 0, 1 ), Time.Delta * 2 );
		var source = Point( new( -140, 0, 204 ) );
		PlayLayer( ref idle, "laat_hum_idle", 6.096f, source, aboard, 1, (.36f - .12f * airborne) * (1 - throttle) );
		PlayLayer( ref drone, "laat_engine_drone_loop_close", 28.656f, source, aboard, .92f + .12f * throttle,
			airborne * (.78f - .2f * throttle) );
		PlayLayer( ref engine, "laat_engine_loop_close", 28.587f, source, aboard, .79f + .56f * throttle,
			.24f + .56f * airborne + .72f * throttle );
	}

	static void PlayLayer( ref SoundHandle layer, string name, float duration, Vector3 source, bool aboard, float pitch, float gain )
	{
		if ( gain <= 0 )
		{
			if ( layer.IsValid() ) layer.Stop( .1f );
			layer = null;
			return;
		}

		// Overlap the WAV tails with the next pass to avoid a gap at the loop point.
		const float fade = .18f;
		if ( layer.IsValid() && !layer.Finished && layer.Time >= duration - fade * pitch )
		{
			layer.Stop( fade );
			layer = null;
		}
		if ( !layer.IsValid() || layer.Finished )
			layer = Sound.Play( Audio + "republic_vehicles/" + name + ".sound", source );
		if ( !layer.IsValid() ) return;
		layer.Position = source;
		layer.Pitch = pitch;
		gain *= Math.Clamp( layer.Time / (fade * pitch), 0, 1 );
		Mix( layer, aboard, gain, gain * .52f );
	}

	// Chase cameras can be farther from the engines than a nearby observer.
	static void Mix( SoundHandle sound, bool aboard, float outside, float inside )
	{
		if ( !sound.IsValid() ) return;
		sound.DistanceAttenuation = !aboard;
		sound.OcclusionEnabled = !aboard;
		sound.Volume = aboard ? inside : outside;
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
		if ( idle.IsValid() ) idle.Stop( .45f );
		if ( drone.IsValid() ) drone.Stop( .45f );
		engine = idle = drone = null;
		airborne = throttle = 0;
	}

	protected override void OnDisabled() => StopEngine();

	protected override void OnDestroy() => StopEngine();

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	internal void Bolt( Vector3 start, Vector3 end, bool hit, Vector3 normal, bool character )
	{
		if ( Application.IsDedicatedServer ) return;
		PlasmaBolt.Fire( start, end, hit, normal, CloneWeapon.DC15X, character );
		CloneAudio.PlayFire( CloneWeapon.DC15X, start );
	}

	internal void View( CameraComponent camera, int place, Angles aim, int mode, bool freeLook ) =>
		ViewWithInput( camera, place, aim, mode, freeLook, true );

	internal void ViewWithInput( CameraComponent camera, int place, Angles aim, int mode, bool freeLook, bool allowAimInput )
	{
		var look = aim.ToRotation();
		var focus = Point( Vector3.Up * 160 );
		if ( allowAimInput && !freeLook && Gunner( place ) && Input.Down( "Attack2" ) )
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

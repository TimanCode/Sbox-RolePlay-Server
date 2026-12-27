using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay;

/// <summary>
/// Interactive mannequin for testing the modular CloneWardrobe + CloneOutfit system
/// directly in Play mode (and previewing clone_undersuit in the Editor).
/// </summary>
public sealed class CloneWardrobeTester : Component, Component.ExecuteInEditor
{
	public static readonly string[] PoseNames = [ "Idle", "Walk", "Run", "Crouch", "Rifle", "Pistol", "Bind" ];

	public CloneWardrobe Wardrobe { get; private set; }
	public string ActivePose { get; private set; } = "Idle";
	public bool AutoRotate { get; set; }
	public float ModelYaw { get; set; } = -90f;

	SkinnedModelRenderer body;
	CloneOutfit outfit;
	string applied = "\0";
	GameObject visual;

	protected override void OnEnabled()
	{
		Wardrobe = GetComponent<CloneWardrobe>() ?? Components.Create<CloneWardrobe>();
		EnsureRig();
		applied = "\0";
		RefreshOutfit();
	}

	protected override void OnDisabled()
	{
		if ( visual.IsValid() ) visual.Destroy();
		visual = null;
		body = null;
		outfit = null;
	}

	void EnsureRig()
	{
		if ( visual.IsValid() && body.IsValid() && outfit != null ) return;

		// Clean up any stale preview child from hot-reload
		foreach ( var old in GameObject.Children.Where( c => c.Name == "MannequinRig" ).ToList() )
			old.Destroy();

		visual = new GameObject( GameObject, true, "MannequinRig" );
		visual.NetworkMode = NetworkMode.Never;
		visual.LocalPosition = Vector3.Zero;
		visual.LocalRotation = Rotation.Identity;

		body = visual.Components.Create<SkinnedModelRenderer>();
		body.PlayAnimationsInEditorScene = true;
		outfit = new CloneOutfit( body );
		HumanAnimation.Bind( body );
	}

	protected override void OnUpdate()
	{
		if ( !Wardrobe.IsValid() ) Wardrobe = GetComponent<CloneWardrobe>();
		EnsureRig();

		if ( AutoRotate && (!Game.IsEditor || Game.IsPlaying) )
			ModelYaw = (ModelYaw + 28f * Time.Delta) % 360f;

		WorldRotation = Rotation.FromYaw( ModelYaw );

		if ( applied != (Wardrobe?.Outfit ?? "") )
			RefreshOutfit();

		UpdatePose();
	}

	public void RefreshOutfit()
	{
		if ( outfit == null || !body.IsValid() ) return;
		applied = Wardrobe?.Outfit ?? "";
		outfit.Dress( Wardrobe?.GetEquipped() ?? [] );
		foreach ( var skin in visual.GetComponentsInChildren<SkinnedModelRenderer>( true ) )
			skin.PlayAnimationsInEditorScene = true;
	}

	public void SetPose( string pose )
	{
		ActivePose = PoseNames.Contains( pose ) ? pose : "Idle";
		UpdatePose();
	}

	void UpdatePose()
	{
		if ( !body.IsValid() ) return;

		if ( ActivePose == "Bind" )
		{
			body.UseAnimGraph = false;
			return;
		}

		if ( !body.UseAnimGraph )
			HumanAnimation.Bind( body );

		if ( !body.Animation.IsValid ) return;
		var p = body.Animation.Parameters;

		float speed = ActivePose switch
		{
			"Walk" => 95f,
			"Run" => 220f,
			_ => 0f,
		};
		float duck = ActivePose == "Crouch" ? 1f : 0f;
		string hold = ActivePose switch
		{
			"Rifle" => "rifle",
			"Pistol" => "pistol",
			_ => "none",
		};
		int handed = ActivePose == "Pistol" ? 1 : 0;

		p.TrySet( "b_grounded", true );
		p.TrySet( "duck", duck );
		p.TrySet( "holdtype", hold );
		p.TrySet( "holdtype_handedness", handed );
		p.TrySet( "move_x", speed );
		p.TrySet( "wish_x", speed );
		p.TrySet( "move_groundspeed", speed );
		p.TrySet( "wish_groundspeed", speed );
		p.TrySet( "aim_body", new Vector3( 100f, 0f, 0f ) );
		p.TrySet( "aim_head", new Vector3( 100f, 0f, 0f ) );
		p.TrySet( "aim_eyes", new Vector3( 100f, 0f, 0f ) );
		p.TrySet( "aim_body_pitch", 0f );
	}

	public void EquipRandomMix()
	{
		if ( !Wardrobe.IsValid() ) return;
		var rng = System.Random.Shared;
		var all = CloneWardrobe.Catalog.ToList();
		var picks = new List<string>();

		void PickSlot( string slot, double chance = 1.0 )
		{
			if ( rng.NextDouble() > chance ) return;
			var pool = all.Where( c => CloneWardrobe.Slot( c ) == slot ).ToList();
			if ( pool.Count > 0 )
				picks.Add( pool[rng.Next( pool.Count )].ResourcePath );
		}

		if ( rng.NextDouble() < 0.18 )
		{
			PickSlot( "uniform", 1.0 );
			PickSlot( "cap", 0.7 );
			PickSlot( "pauldron", 0.7 );
			PickSlot( "rank_plaque", 0.9 );
			PickSlot( "belt", 0.6 );
			PickSlot( "kama", 0.5 );
		}
		else
		{
			PickSlot( "helmet", 1.0 );
			PickSlot( "chest", 1.0 );
			PickSlot( "legs", 1.0 );
			PickSlot( "pauldron", 0.65 );
			PickSlot( "kama", 0.55 );
			PickSlot( "backpack", 0.75 );
			PickSlot( "belt", 0.85 );
			PickSlot( "holster", 0.45 );
			PickSlot( "chest_rig", 0.40 );
			PickSlot( "visor", 0.45 );
			PickSlot( "antenna", 0.35 );
		}

		Wardrobe.LoadPreset( picks );
	}
}

/// <summary>
/// Orbit + zoom studio inspection camera for clone_wardrobe_test.scene.
/// Drag LMB/RMB or press A/D to orbit 360°, MouseWheel or W/S to zoom, Q/E to move up/down, R to reset.
/// </summary>
public sealed class CloneWardrobeCamera : Component
{
	public float OrbitYaw { get; set; } = -90f;
	public float OrbitPitch { get; set; } = 6f;
	public float Distance { get; set; } = 112f;
	public float TargetZ { get; set; } = 39f;

	CameraComponent cam;

	protected override void OnStart()
	{
		cam = GetComponent<CameraComponent>();
		Mouse.Visibility = MouseVisibility.Visible;
		ApplyTransform();
	}

	public void FocusPreset( string name )
	{
		switch ( name )
		{
			case "full":
				OrbitYaw = -90f; OrbitPitch = 5f; Distance = 112f; TargetZ = 39f; break;
			case "head":
				OrbitYaw = -82f; OrbitPitch = 4f; Distance = 38f; TargetZ = 62f; break;
			case "chest":
				OrbitYaw = -78f; OrbitPitch = 4f; Distance = 54f; TargetZ = 48f; break;
			case "waist":
				OrbitYaw = -75f; OrbitPitch = 6f; Distance = 58f; TargetZ = 33f; break;
			case "back":
				OrbitYaw = 90f; OrbitPitch = 6f; Distance = 96f; TargetZ = 44f; break;
		}
		ApplyTransform();
	}

	protected override void OnUpdate()
	{
		Mouse.Visibility = MouseVisibility.Visible;

		float yawSpeed = (Input.Keyboard.Down( "D" ) ? 1f : 0f) - (Input.Keyboard.Down( "A" ) ? 1f : 0f);
		float zoomSpeed = (Input.Keyboard.Down( "S" ) ? 1f : 0f) - (Input.Keyboard.Down( "W" ) ? 1f : 0f);
		float panZ = (Input.Keyboard.Down( "E" ) ? 1f : 0f) - (Input.Keyboard.Down( "Q" ) ? 1f : 0f);

		OrbitYaw += yawSpeed * 95f * Time.Delta;
		Distance = Math.Clamp( Distance + zoomSpeed * 75f * Time.Delta, 28f, 190f );
		TargetZ = Math.Clamp( TargetZ + panZ * 42f * Time.Delta, 14f, 68f );

		if ( Input.Down( "attack2" ) )
		{
			OrbitYaw -= Mouse.Delta.x * 0.42f;
			OrbitPitch = Math.Clamp( OrbitPitch + Mouse.Delta.y * 0.30f, -25f, 45f );
		}

		if ( MathF.Abs( Input.MouseWheel.y ) > 0.01f )
			Distance = Math.Clamp( Distance - Input.MouseWheel.y * 8f, 28f, 190f );

		if ( Input.Keyboard.Pressed( "R" ) )
			FocusPreset( "full" );

		ApplyTransform();
	}

	void ApplyTransform()
	{
		float yawRad = OrbitYaw * (MathF.PI / 180f);
		float pitchRad = OrbitPitch * (MathF.PI / 180f);
		float horiz = MathF.Cos( pitchRad ) * Distance;
		var target = new Vector3( 0f, 0f, TargetZ );
		var eye = new Vector3(
			MathF.Cos( yawRad ) * horiz,
			MathF.Sin( yawRad ) * horiz,
			TargetZ + MathF.Sin( pitchRad ) * Distance
		);

		WorldPosition = eye;
		WorldRotation = Rotation.LookAt( target - eye, Vector3.Up );
		if ( cam.IsValid() ) cam.FieldOfView = 45f;
	}
}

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

	const string Bf2Model = "models/bf2_anim_test/clone_501st/wardrobe_bf2.vmdl";
	public static readonly string[] Bf2Sequences =
	[
		"bf2_idle", "bf2_walk_fwd", "bf2_walk_bwd", "bf2_run_fwd",
		"bf2_run_left", "bf2_run_right", "bf2_sprint_fwd", "bf2_sprint_charge",
		"bf2_crouch_idle", "bf2_crouch_run", "bf2_jump_sprint", "bf2_melee_strike",
		"bf2_grenade_throw", "bf2_death_blaster", "bf2_death_electrocute", "bf2_getup",
	];
	public bool InBf2 => ActivePose.StartsWith( "bf2_", StringComparison.Ordinal );
	Model human, bf2Preview;

	public CloneWardrobe Wardrobe { get; private set; }
	public string ActivePose { get; private set; } = "Idle";
	public bool AutoRotate { get; set; }
	public float ModelYaw { get; set; } = -90f;

	SkinnedModelRenderer body;
	CloneOutfit outfit;
	string applied = "\0";
	GameObject visual, tablet;
	public CloneWeapon Weapon { get; private set; }
	public CloneWeaponRig Rig { get; private set; }
	public float JumpHeight => !InBf2 && visual.IsValid() ? visual.LocalPosition.z : 0;
	public bool Aiming { get; set; }
	public bool Datapad { get; set; }
	public bool UseBf2HoldTypes { get; set; }
	bool fire, reload;
	float jumpTime = 2;
	const float Flight = .72f;

	public void Equip( CloneWeapon id )
	{
		Weapon = id;
		if ( ActivePose is "Bind" or "Rifle" or "Pistol" ) ActivePose = "Idle";
		fire = reload = false;
	}

	public void SelectBf2HoldType( string holdtype )
	{
		UseBf2HoldTypes = true;
		Weapon = holdtype switch
		{
			"bf2_rifle" => CloneWeapon.DC15S,
			"bf2_heavy" => CloneWeapon.DC15A,
			"bf2_pistol" => CloneWeapon.DC17,
			"bf2_dual_pistol" => CloneWeapon.DualDC17,
			"bf2_z6" => CloneWeapon.Z6,
			_ => Weapon
		};
		if ( InBf2 || ActivePose is "Bind" or "Rifle" or "Pistol" ) SetPose( "Idle" );
		fire = reload = false;
	}

	bool GroundReload => Weapon == CloneWeapon.Z6 && body.IsValid() && body.Animation.IsValid &&
		body.Animation.IsTagActive( "action_heavy_hip_reload" );

	public void Fire() => fire = !Datapad && !GroundReload;
	public void Reload() => reload = !Datapad && !GroundReload;
	public void Jump()
	{
		if ( ActivePose == "Bind" ) ActivePose = "Idle";
		if ( jumpTime >= Flight ) jumpTime = 0;
	}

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
		Rig = null;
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
		human = body.Model;
		if ( InBf2 ) ActivePose = "Idle";
		Rig = new CloneWeaponRig( body );
		HumanAnimation.Bind( body, HumanAnimation.CombatGraph );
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

		AdvancePreview( Time.Delta );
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
		bool bf2 = Bf2Sequences.Contains( pose );
		if ( bf2 || InBf2 )
		{
			var model = bf2 ? (bf2Preview ??= Model.Load( Bf2Model )) : human;
			if ( model == null || model.IsError || (bf2 && !model.AnimationNames.Contains( pose )) )
			{
				Log.Warning( $"Cannot preview {pose}" );
				return;
			}
			Rig.Reset();
			jumpTime = 2;
			fire = reload = Datapad = false;
			if ( tablet.IsValid() ) tablet.Destroy();
			visual.LocalPosition = Vector3.Zero;
			body.UseAnimGraph = false;
			if ( body.Model != model )
			{
				if ( bf2 ) body.Animation.Graph = null;
				body.Model = model;
				body.BodyGroups = 0;
				// BoneMergeTarget still points at this renderer. Keep the equipped pieces.
			}
			body.Sequence.Blending = false;
			if ( bf2 )
			{
				body.Sequence.Name = pose;
				body.Sequence.Looping = true;
				body.Sequence.PlaybackRate = 1;
				body.Sequence.TimeNormalized = 0;
			}
		}
		ActivePose = bf2 || PoseNames.Contains( pose ) ? pose : "Idle";
		if ( ActivePose == "Rifle" ) Weapon = CloneWeapon.DC15A;
		if ( ActivePose == "Pistol" ) Weapon = CloneWeapon.DC17;
		AdvancePreview( 0 );
	}

	protected override void OnPreRender() => FinishPose( Time.Delta );

	public void FinishPose( float dt )
	{
		if ( InBf2 )
		{
			if ( body.SceneModel == null ) return;
			Rig?.PreviewSequence( ActivePose is "bf2_walk_fwd" or "bf2_walk_bwd" or "bf2_run_fwd"
				or "bf2_run_left" or "bf2_run_right" or "bf2_crouch_idle" or "bf2_crouch_run" );
			return;
		}
		Rig?.Update( dt, Datapad );
		if ( Rig?.HasFinalPose == true ) outfit.MergeFinalPose();
	}

	public void AdvancePreview( float dt )
	{
		if ( !body.IsValid() ) return;
		Rig.Equip( Weapon );
		if ( InBf2 )
		{
			// ModelDoc handles scale. Move the entire rig once, leaving bone
			// evaluation and clothing merges to the renderer.
			if ( ActivePose != "bf2_jump_sprint" && body.SceneModel != null )
			{
				float Contact( string name, float clearance ) =>
					body.TryGetBoneTransformAnimation( name, out var raw )
						? raw.Position.z - body.WorldPosition.z - clearance : float.MaxValue;
				float floor = Math.Min( Math.Min( Contact( "ankle_L", 3.6f ), Contact( "ankle_R", 3.6f ) ),
					Math.Min( Contact( "ball_L", 1.5f ), Contact( "ball_R", 1.5f ) ) );
				floor = Math.Min( floor, Math.Min( Contact( "pelvis", 5 ), Contact( "spine_2", 5 ) ) );
				if ( floor is > -40 and < 40 ) visual.LocalPosition = Vector3.Down * floor;
			}
			return;
		}
		if ( ActivePose == "Bind" )
		{
			visual.LocalPosition = Vector3.Zero;
			Rig.Reset();
			body.UseAnimGraph = false;
			return;
		}
		if ( !body.UseAnimGraph ) HumanAnimation.Bind( body, HumanAnimation.CombatGraph );
		if ( !body.Animation.IsValid ) return;
		if ( Datapad && !tablet.IsValid() )
		{
			tablet = GameObject.Clone( "models/items/datapad/datapad.prefab" );
			tablet.NetworkMode = NetworkMode.Never;
			tablet.SetParent( visual, false );
		}
		float speed = ActivePose switch { "Walk" => 95, "Run" => 220, _ => 0 };
		bool ground = jumpTime >= Flight;
		float vz = ground ? 0 : 400 * (Flight - 2 * jumpTime);
		visual.LocalPosition = Vector3.Up * (ground ? 0 : 400 * jumpTime * (Flight - jumpTime));
		var p = body.Animation.Parameters;
		var velocity = WorldRotation.Forward * speed + Vector3.Up * vz;
		HumanAnimation.Motion( p, WorldRotation, velocity, velocity.WithZ( 0 ) );
		HumanAnimation.Air( p, ground, jumpTime < .09f, vz, ground && jumpTime < Flight + (speed > 0 ? .16f : .33f),
			speed > 0 ? "n" : "standing" );
		p.Set( "duck", ActivePose == "Crouch" ? 1f : 0f );
		HumanAnimation.Weapon( p, Weapon, Aiming, fire, reload, Datapad, bf2HoldType: UseBf2HoldTypes );
		fire = reload = false;
		jumpTime = Math.Min( 2, jumpTime + dt );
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
	const float FullDistance = 154f;
	public float Distance { get; set; } = FullDistance;
	public float TargetZ { get; set; } = 39f;

	CameraComponent cam;
	CloneWardrobeTester subject;

	protected override void OnStart()
	{
		cam = GetComponent<CameraComponent>();
		// Avoid multisampled render targets in the equipment preview only.
		if ( cam.IsValid() ) cam.DisableAntiAliasing = true;
		Mouse.Visibility = MouseVisibility.Visible;
		ApplyTransform();
	}

	public void FocusPreset( string name )
	{
		switch ( name )
		{
			case "full":
				OrbitYaw = -90f; OrbitPitch = 5f; Distance = FullDistance; TargetZ = 39f; break;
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
		if ( !subject.IsValid() ) subject = Scene.GetAllComponents<CloneWardrobeTester>().FirstOrDefault();
		float focus = TargetZ + (subject?.JumpHeight ?? 0);
		var target = new Vector3( 0f, 0f, focus );
		var eye = new Vector3(
			MathF.Cos( yawRad ) * horiz,
			MathF.Sin( yawRad ) * horiz,
			focus + MathF.Sin( pitchRad ) * Distance
		);

		WorldPosition = eye;
		WorldRotation = Rotation.LookAt( target - eye, Vector3.Up );
		if ( cam.IsValid() ) cam.FieldOfView = 45f;
	}
}

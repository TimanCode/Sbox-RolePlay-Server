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
	static bool IsRifleCompatible( CloneWeapon id ) =>
		CloneWeaponCatalog.Get( id ).Hold is CloneHold.Rifle or CloneHold.HeavyRifle or CloneHold.None;
	static bool IsBf2Locomotion( string pose ) => pose is
		"bf2_idle" or "bf2_walk_fwd" or "bf2_walk_bwd" or "bf2_run_fwd" or
		"bf2_run_left" or "bf2_run_right" or "bf2_sprint_fwd" or "bf2_sprint_charge" or
		"bf2_crouch_idle" or "bf2_crouch_run" or "bf2_jump_sprint";
	bool inBf2;
	public bool InBf2 => inBf2;
	Model human, bf2Preview;
	Sandbox.Animation.Clip heavyCarry;
	Transform?[] carryPose;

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
	public bool Safe { get; set; }
	public bool Datapad { get; set; }
	bool fire, reload;
	float jumpTime = 2;
	const float Flight = .72f;

	public void Equip( CloneWeapon id )
	{
		Weapon = id;
		if ( inBf2 && !IsRifleCompatible( id ) && IsBf2Locomotion( ActivePose ) )
		{
			SetPose( ActivePose );
		}
		else if ( ActivePose is "Bind" or "Rifle" or "Pistol" )
		{
			ActivePose = "Idle";
		}
		fire = reload = false;
	}

	public void ToggleAim()
	{
		Aiming = !Aiming;
		if ( Aiming ) Safe = false;
	}

	public void ToggleSafe()
	{
		Safe = !Safe;
		if ( Safe ) Aiming = false;
	}

	public void Fire() => fire = !Datapad;
	public void Reload() => reload = !Datapad;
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
		if ( inBf2 ) { inBf2 = false; ActivePose = "Idle"; }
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
		bool isBf2Clip = Bf2Sequences.Contains( pose );
		// Non-rifle weapons (Z-6, DC-17, Dual DC-17, RPS-6, tools) drive directional locomotion &
		// crouch/jump through human_clone_combat.ag instead of the rifle-only wardrobe_bf2 sequence.
		bool useBf2Model = isBf2Clip && (IsRifleCompatible( Weapon ) || !IsBf2Locomotion( pose ));
		if ( useBf2Model || inBf2 )
		{
			var model = useBf2Model ? (bf2Preview ??= Model.Load( Bf2Model )) : human;
			if ( model == null || model.IsError || (useBf2Model && !model.AnimationNames.Contains( pose )) )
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
				if ( useBf2Model ) body.Animation.Graph = null;
				body.Model = model;
				body.BodyGroups = 0;
				// BoneMergeTarget still points at this renderer. Keep the equipped pieces.
			}
			body.Sequence.Blending = false;
			if ( useBf2Model )
			{
				body.Sequence.Name = pose;
				body.Sequence.Looping = true;
				body.Sequence.PlaybackRate = 1;
				body.Sequence.TimeNormalized = 0;
			}
			inBf2 = useBf2Model;
		}
		ActivePose = isBf2Clip || PoseNames.Contains( pose ) ? pose : "Idle";
		if ( ActivePose == "Rifle" ) Weapon = CloneWeapon.DC15A;
		if ( ActivePose == "Pistol" ) Weapon = CloneWeapon.DC17;
		if ( !inBf2 && ActivePose == "bf2_jump_sprint" ) Jump();
		AdvancePreview( 0 );
	}

	protected override void OnPreRender() => FinishPose( Time.Delta );

	// Keep the recorded gait and torso motion. The BF2 rifle clips shoulder a
	// short stock, so layer the DC-15A's two-handed carry from the clavicles out.
	// Use the full-weight carry here. The graph walk/run arms expect Citizen's
	// weapon_move mask and would overcorrect without its underlying arm swing.
	void PreviewHeavyCarry( bool sprint )
	{
		heavyCarry ??= Sandbox.Animation.Clip.Load( "models/animations/clone_combat/heavy_rifle_idle.anim" );
		if ( heavyCarry.IsError ) return;
		var model = body.SceneModel;
		var bones = heavyCarry.Skeleton.Bones;
		// The preview skeleton omits metacarpals. Evaluate the full arm hierarchy
		// in clip order before copying each available joint to the preview model.
		if ( carryPose?.Length != heavyCarry.Skeleton.BoneCount )
			carryPose = new Transform?[heavyCarry.Skeleton.BoneCount];
		var phase = body.Sequence.TimeNormalized;
		var spine = model.GetBoneWorldTransform( "spine_2" );
		// Pivot around the clavicle sockets to clear the belt and raised knees
		// as the recorded torso leans forward. Local Z runs between the sockets.
		var lift = Rotation.FromYaw( sprint ? -24f : -8f );
		foreach ( var bone in bones )
		{
			if ( bone.ParentIndex < 0 ) continue;
			bool shoulder = bone.Name is "clavicle_L" or "clavicle_R";
			var parent = shoulder ? spine : carryPose[bone.ParentIndex];
			if ( !parent.HasValue ) continue;
			var local = heavyCarry.GetLocalTransform( phase, bone.Index );
			if ( shoulder ) local.Rotation = lift * local.Rotation;
			var world = parent.Value.ToWorld( local );
			carryPose[bone.Index] = world;
			var target = body.Model.Bones.GetBone( bone.Name );
			if ( target != null ) model.SetBoneWorldTransform( target.Index, world );
		}
		outfit.MergeFinalPose();
	}

	public void FinishPose( float dt )
	{
		if ( inBf2 )
		{
			if ( body.SceneModel == null ) return;
			if ( !IsRifleCompatible( Weapon ) ) { Rig?.Reset(); return; }
			bool sprint = ActivePose is "bf2_sprint_fwd" or "bf2_sprint_charge";
			bool carry = Weapon == CloneWeapon.DC15A && (sprint || ActivePose is "bf2_walk_fwd" or "bf2_run_fwd");
			if ( carry ) PreviewHeavyCarry( sprint );
			Rig?.PreviewSequence( carry || ActivePose is "bf2_walk_fwd" or "bf2_walk_bwd" or "bf2_run_fwd"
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
		var horizontal = ActivePose switch
		{
			"Walk" or "bf2_walk_fwd" or "bf2_crouch_run" => WorldRotation.Forward * 95f,
			"bf2_walk_bwd" => WorldRotation.Backward * 95f,
			"Run" or "bf2_run_fwd" or "bf2_sprint_fwd" or "bf2_sprint_charge" or "bf2_jump_sprint" => WorldRotation.Forward * 220f,
			"bf2_run_left" => WorldRotation.Left * 200f,
			"bf2_run_right" => WorldRotation.Right * 200f,
			_ => Vector3.Zero
		};
		bool ground = jumpTime >= Flight;
		float vz = ground ? 0 : 400 * (Flight - 2 * jumpTime);
		visual.LocalPosition = Vector3.Up * (ground ? 0 : 400 * jumpTime * (Flight - jumpTime));
		var p = body.Animation.Parameters;
		var velocity = horizontal + Vector3.Up * vz;
		HumanAnimation.Motion( p, WorldRotation, velocity, horizontal );
		HumanAnimation.Air( p, ground, jumpTime < .09f, vz, ground && jumpTime < Flight + (horizontal.Length > 0 ? .16f : .33f),
			horizontal.Length > 0 ? "n" : "standing" );
		p.Set( "duck", ActivePose is "Crouch" or "bf2_crouch_idle" or "bf2_crouch_run" ? 1f : 0f );
		HumanAnimation.Weapon( p, Weapon, Aiming, fire, reload, Datapad, safe: Safe );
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

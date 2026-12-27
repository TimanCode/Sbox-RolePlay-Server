using System;

namespace Roleplay;

public sealed class CharacterPresentation : Component
{
	[Sync( SyncFlags.FromHost )] public string Outfit { get; private set; } = "";
	CharacterMovement pawn;
	CharacterCamera camera;
	SkinnedModelRenderer body, clothing;
	DatapadGrip pad;
	internal bool DatapadReady => body.IsValid() && body.UseAnimGraph && body.Animation.IsValid
		&& body.Animation.IsTagActive( "pad_idle" );
	SkinnedModelRenderer[] uniform;
	ModelPhysics ragdoll;
	string applied;
	float lastYaw, turnSpeed, lookYaw, lookPitch, aimWeight, crouch, lastVertical;
	float impact, landing, landingTime;
	bool forwardJump;
	float recoveryDuration = 0.5f;
	Transform[] landingPose, graphPose, blendedPose;
	float blendProgress;
	Locomotion previousMode;
	public float Stance => Math.Max( crouch, landing );

	public void Wear( string model )
	{
		if ( CharacterLab.Authority ) Outfit = model ?? "";
	}

	static void DressHuman( SkinnedModelRenderer skin )
	{
		skin.Model = Model.Load( "models/citizen_human/human.vmdl" );
		var armor = new[] { "helmet", "chest", "legs" }
			.Select( part => Model.Load( $"models/legion501/l501_{part}.vmdl" ) ).ToArray();
		if ( armor.Any( model => model is null || model.IsError ) ) return;

		// Keep Human as the animation and physics skeleton under the full suit.
		skin.RenderType = ModelRenderer.ShadowRenderType.Off;
		skin.Tint = Color.Transparent;
		foreach ( var model in armor )
		{
			var piece = new GameObject( skin.GameObject, true, model.Name );
			piece.NetworkMode = NetworkMode.Never;
			piece.LocalPosition = Vector3.Zero;
			piece.LocalRotation = Rotation.Identity;
			var renderer = piece.Components.Create<SkinnedModelRenderer>();
			renderer.Model = model;
			renderer.BoneMergeTarget = skin;
		}
	}

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer ) return;
		pawn = GetComponent<CharacterMovement>();
		lastYaw = WorldRotation.Angles().yaw;
		previousMode = pawn.Mode;
		crouch = pawn.Duck ? 1 : 0;
		camera = GetComponent<CharacterCamera>();
		var visual = new GameObject( GameObject, true, "Human" );
		visual.NetworkMode = NetworkMode.Never;
		visual.LocalPosition = Vector3.Zero;
		visual.LocalRotation = Rotation.Identity;
		body = visual.Components.Create<SkinnedModelRenderer>();
		DressHuman( body );
		uniform = visual.GetComponentsInChildren<SkinnedModelRenderer>().ToArray();
		HumanAnimation.Bind( body, "models/items/datapad/animations/human_datapad.ag" );
		var slot = new GameObject( visual, true, "Outfit" );
		slot.NetworkMode = NetworkMode.Never;
		slot.LocalPosition = Vector3.Zero;
		clothing = slot.Components.Create<SkinnedModelRenderer>();
		clothing.BoneMergeTarget = body;
	}

	protected override void OnUpdate()
	{
		if ( !body.IsValid() ) return;
		if ( applied != Outfit )
		{
			applied = Outfit;
			var model = string.IsNullOrEmpty( Outfit ) ? null : Model.Load( Outfit );
			clothing.Model = model is { IsError: false } ? model : null;
		}
		if ( pawn.Mode == Locomotion.Ragdoll && !ragdoll.IsValid() )
		{
			var visual = new GameObject( true, "Local ragdoll" );
			visual.NetworkMode = NetworkMode.Never;
			visual.WorldTransform = WorldTransform;
			var skin = visual.Components.Create<SkinnedModelRenderer>();
			DressHuman( skin );
			ragdoll = visual.Components.Create<ModelPhysics>();
			ragdoll.Renderer = skin;
			ragdoll.Model = body.Model;
			ragdoll.CopyBonesFrom( body, true );
		}
		if ( pawn.Mode != Locomotion.Ragdoll && ragdoll.IsValid() ) ragdoll.GameObject.Destroy();
		body.Enabled = !pawn.Invisible && pawn.Mode != Locomotion.Ragdoll && (!pawn.Local || !camera.HideBody);
		foreach ( var part in uniform ) part.Enabled = body.Enabled;
		clothing.Enabled = body.Enabled && clothing.Model != null;
		AnimateMovement();
		if ( pawn.DatapadOpen && !pad.IsValid() )
		{
			var tablet = GameObject.Clone( "models/items/datapad/datapad.prefab" );
			tablet.NetworkMode = NetworkMode.Never;
			tablet.SetParent( body.GameObject, false );
			pad = tablet.GetComponent<DatapadGrip>();
		}
		if ( pad.IsValid() )
		{
			pad.GameObject.Enabled = pawn.CanReadDatapad && body.UseAnimGraph;
		}
		// Sequence playback and the locomotion graph share the renderer's clock.
		if ( body.UseAnimGraph && body.PlaybackRate != 1 ) body.PlaybackRate = 1;
		BlendFromLanding();
	}

	void BlendFromLanding()
	{
		if ( landingPose == null ) return;
		if ( !body.Enabled || !body.UseAnimGraph || pawn.Mode != Locomotion.Grounded || blendProgress >= 1 )
		{
			body.SceneModel?.ClearBoneOverrides();
			landingPose = null;
			return;
		}

		float t = blendProgress;
		float weight = t * t * (3 - 2 * t);
		blendProgress += Time.Delta / (prone > 0 ? 0.5f : pawn.Gait == Gait.Idle ? 0.22f : 0.16f);
		var root = body.WorldTransform;
		// Blend relative to each parent so the limbs keep their length as the pawn moves.
		foreach ( var bone in body.Model.Bones.AllBones )
		{
			int index = bone.Index;
			int parent = bone.Parent?.Index ?? -1;
			var sourceParent = parent < 0 ? root : graphPose[parent];
			if ( !body.TryGetBoneTransformAnimation( bone, out var raw ) )
				raw = sourceParent.ToWorld( landingPose[index] );
			graphPose[index] = raw;
			var local = sourceParent.ToLocal( raw );
			var pose = global::Transform.Lerp( landingPose[index], local, weight, true );
			blendedPose[index] = parent < 0 ? pose : blendedPose[parent].ToWorld( pose );
			body.SceneModel.SetBoneOverride( index, blendedPose[index] );
		}
	}

	void PlayClip( string name, float start = 0, bool loop = false, float rate = 1 )
	{
		if ( !body.UseAnimGraph && body.Sequence.Name == name ) return;
		body.UseAnimGraph = false;
		body.Sequence.Blending = true;
		body.Sequence.Name = name;
		body.Sequence.Looping = loop;
		body.Sequence.PlaybackRate = rate;
		body.Sequence.TimeNormalized = start;
	}

	void StartLanding()
	{
		var flat = pawn.Velocity.WithZ( 0 );
		if ( pawn.Gait == Gait.Idle || flat.Length < 30 )
		{
			PlayClip( "Land_Standing", 0.05f, rate: 0.82f );
			landingTime = recoveryDuration;
			return;
		}

		float forward = flat.Dot( WorldRotation.Forward );
		float right = flat.Dot( WorldRotation.Right );
		var clip = Math.Abs( forward ) >= Math.Abs( right )
			? (forward >= 0 ? "Land_Standing_Movement_N" : "Land_Standing_Movement_S")
			: (right >= 0 ? "Land_Standing_Movement_E" : "Land_Standing_Movement_W");
		PlayClip( clip );
		landingTime = 0.16f;
	}

	void AnimateJump( float dt, bool grounded )
	{
		float z = pawn.Velocity.z;
		if ( pawn.Mode == Locomotion.Airborne )
		{
			// Choose once at takeoff, so releasing movement midair doesn't change the pose.
			if ( previousMode != Locomotion.Airborne )
			{
				var flat = pawn.Velocity.WithZ( 0 );
				// Resume the paused locomotion graph at a matching knee bend.
				recoveryDuration = flat.Length > pawn.WalkSpeed + 1 ? 0.18f : flat.Length > 10 ? 0.3f : 0.5f;
				forwardJump = previousMode == Locomotion.Grounded && z > 0 &&
					flat.Length > 10 && flat.Dot( WorldRotation.Forward ) > flat.Length * 0.7f;
			}
			// Start extending the legs while the capsule is still descending.
			if ( z < -105 && !pawn.Duck )
			{
				const float lead = 0.18f;
				var end = WorldPosition + pawn.Velocity * lead - Vector3.Up * (400 * lead * lead);
				var floor = Scene.Trace.Ray( WorldPosition, end ).IgnoreGameObjectHierarchy( GameObject ).Run();
				if ( floor.Hit && floor.Normal.z > 0.65f )
				{
					if ( landingTime <= 0 ) StartLanding();
					return;
				}
			}
			landingTime = 0;
			// Ignore small drops from steps. A real fall skips the takeoff.
			if ( forwardJump && z > -pawn.JumpSpeed )
				PlayClip( "Jump_Standing", 0.32f, rate: 0.38f );
			else if ( z > pawn.JumpSpeed * 0.48f ) PlayClip( "Airborne_Up" );
			else if ( z > -90 && lastVertical > 0 ) PlayClip( "Airborne_C", 0.38f );
			else if ( z <= -90 )
			{
				float phase = body.Sequence.Name == "Airborne_C" ? body.Sequence.TimeNormalized : 0.45f;
				PlayClip( "Falling", phase, true );
			}
			return;
		}

		if ( grounded && previousMode == Locomotion.Airborne && lastVertical < -105 && !pawn.Duck && landingTime <= 0 )
			StartLanding();
		// Count recovery from ground contact, not from the predictive trace.
		if ( grounded && landingTime > 0 && pawn.Gait == Gait.Idle && body.Sequence.Name != "Land_Standing" )
		{
			PlayClip( "Land_Standing", 0.28f, rate: 0.82f );
			landingTime = recoveryDuration;
		}
		landingTime -= dt;
		if ( !grounded || pawn.Duck || landingTime <= 0 ||
			(pawn.Gait != Gait.Idle && body.Sequence.Name == "Land_Standing") )
		{
			landingTime = 0;
			if ( !body.UseAnimGraph )
			{
				if ( grounded && body.Enabled )
				{
					landingPose = body.GetBoneTransforms( false );
					graphPose ??= new Transform[landingPose.Length];
					blendedPose ??= new Transform[landingPose.Length];
					blendProgress = 0;
				}
				body.UseAnimGraph = true;
			}
		}
	}

	float prone;
	void AnimateMovement()
	{
		float dt = Time.Delta;
		if ( dt <= 0 ) return;
		bool down = pawn.Life == Life.Incapacitated;
		if ( down || prone > 0 )
		{
			prone = Math.Clamp( prone + dt * (down ? 3 : -2), 0, 1 );
			body.GameObject.LocalRotation = Rotation.FromPitch( -8 * prone );
			body.GameObject.LocalPosition = new Vector3( -4, 0, -23 ) * prone;
			if ( down )
			{
				PlayClip( "Swim_N", 0.2f, true, 0.45f );
				body.Sequence.PlaybackRate = pawn.Velocity.WithZ( 0 ).Length > 1 ? 0.45f : 0;
				previousMode = pawn.Mode;
				landingTime = 0;
				return;
			}
		}
		bool grounded = pawn.Mode == Locomotion.Grounded;
		if ( pawn.Mode == Locomotion.Ladder )
		{
			string clip = pawn.Velocity.z > 1 ? "Climb_Up" : pawn.Velocity.z < -1 ? "Climb_Down" : "Climb_Idle";
			PlayClip( clip, loop: true );
			landingTime = 0;
			lastVertical = 0;
			previousMode = pawn.Mode;
			lastYaw = WorldRotation.Angles().yaw;
			turnSpeed = 0;
			return;
		}
		if ( previousMode == Locomotion.Ladder ) body.UseAnimGraph = true;
		bool aiming = pawn.Combat == Combat.Aiming;
		float blend = 1 - MathF.Exp( -22 * dt );
		float yaw = WorldRotation.Angles().yaw;
		float delta = new Angles( 0, lastYaw - yaw, 0 ).Normal.yaw;
		lastYaw = yaw;
		bool stationary = grounded && pawn.Gait == Gait.Idle && pawn.Velocity.WithZ( 0 ).Length < 5;
		turnSpeed = stationary ? turnSpeed + (delta / dt - turnSpeed) * blend : 0;

		AnimateJump( dt, grounded );
		if ( grounded && previousMode == Locomotion.Airborne )
			impact = Math.Clamp( -lastVertical / 850, 0, 0.4f );
		previousMode = pawn.Mode;
		lastVertical = pawn.Velocity.z;
		landing += (impact - landing) * (1 - MathF.Exp( -24 * dt ));
		impact *= MathF.Exp( -10 * dt );
		crouch += Math.Clamp( (pawn.Duck ? 1 : 0) - crouch, -4 * dt, 5 * dt );
		// Relax the neck when the camera moves behind the character.
		float relative = new Angles( 0, pawn.Aim.yaw - yaw, 0 ).Normal.yaw;
		float follow = aiming ? 1 : Math.Clamp( (135 - Math.Abs( relative )) / 60, 0, 1 );
		float limit = aiming ? 45 : stationary ? 40 : 20;
		lookYaw += (Math.Clamp( relative, -limit, limit ) * follow - lookYaw) * blend;
		lookPitch += (Math.Clamp( pawn.Aim.pitch, -50, 50 ) * follow - lookPitch) * blend;
		aimWeight += ((aiming ? 0.65f : 0) - aimWeight) * blend;
		if ( !body.UseAnimGraph || !body.Animation.IsValid ) return;

		var parameters = body.Animation.Parameters;
		parameters.Set( "move_rotationspeed", Math.Clamp( turnSpeed * 0.4f, -120, 120 ) );
		parameters.Set( "duck", Stance );
		parameters.Set( "b_grounded", grounded );
		// During a pivot the desired direction can reverse before the feet stop.
		var wish = grounded ? pawn.Velocity.WithZ( 0 ) : pawn.Wish;
		HumanAnimation.Motion( parameters, WorldRotation, pawn.Velocity, wish );
		HumanAnimation.Look( parameters, lookYaw, lookPitch, aimWeight, 0.8f );
		parameters.Set( "datapad_open", pawn.DatapadOpen && pawn.CanReadDatapad );
	}

	protected override void OnDestroy()
	{
		if ( ragdoll.IsValid() ) ragdoll.GameObject.Destroy();
	}
}

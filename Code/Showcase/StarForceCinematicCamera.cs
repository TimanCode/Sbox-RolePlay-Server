using System;

namespace CloneWars.Showcase;

/// <summary>Four independent ten-second Bézier shots. C detaches, R resets, Space holds the cut.</summary>
public sealed class StarForceCinematicCamera : Component
{
	readonly record struct Rail( Vector3 Start, Vector3 A, Vector3 B, Vector3 End )
	{
		public Vector3 At( float t )
		{
			float u = 1 - t;
			return Start * (u*u*u) + A * (3*u*u*t) + B * (3*u*t*t) + End * (t*t*t);
		}
	}

	readonly record struct Shot( Rail Eye, Rail Focus, float Lens, float EndLens );

	readonly Shot[] shots =
	[
		new( new( new(-83,-287,44), new(-37,-290,81), new(51,-278,78), new(143,-216,61) ),
			new( new(-51,-389,57), new(-10,-367,50), new(2,-368,50), new(42,-404,50) ), 53, 61 ),
		new( new( new(525,-343,89), new(135,-236,118), new(-603,-167,235), new(-1090,-260,414) ),
			new( new(313,-612,48), new(0,-801,70), new(-696,-983,179), new(-415,-1180,308) ), 69, 74 ),
		new( new( new(-375,215,74), new(15,159,54), new(570,80,209), new(1100,150,417) ),
			new( new(-211,435,49), new(148,477,47), new(701,912,114), new(130,1520,260) ), 63, 74 ),
		new( new( new(-1290,-795,786), new(-1650,-112,1320), new(-1980,440,1820), new(-2130,955,2060) ),
			new( new(84,-140,72), new(120,20,90), new(10,95,115), new(0,200,87) ), 78, 82 )
	];

	CameraComponent camera;
	float clock;
	bool paused, detached;
	Angles look;

	protected override void OnStart()
	{
		camera = GetComponent<CameraComponent>();
		Frame();
	}

	protected override void OnUpdate()
	{
		if ( Input.Keyboard.Pressed( "R" ) )
		{
			clock = 0;
			paused = detached = false;
			Frame();
			return;
		}

		if ( Input.Keyboard.Pressed( "C" ) )
		{
			detached = !detached;
			look = WorldRotation.Angles();
		}
		if ( detached )
		{
			look = (look + Input.AnalogLook).Normal;
			look.pitch = Math.Clamp( look.pitch, -89, 89 );
			look.roll = 0;
			WorldRotation = look.ToRotation();
			float lift = (Input.Keyboard.Down( "E" ) ? 1 : 0) - (Input.Keyboard.Down( "Q" ) ? 1 : 0);
			var motion = WorldRotation * Input.AnalogMove.WithZ( 0 ) + Vector3.Up * lift;
			WorldPosition += motion.ClampLength( 1 ) * (Input.Down( "Run" ) ? 1050 : 275) * Time.Delta;
			return;
		}

		if ( Input.Keyboard.Pressed( "Space" ) ) paused = !paused;
		if ( !paused ) clock = (clock + Time.Delta) % (shots.Length * 10);
		Frame();
	}

	void Frame()
	{
		var shot = shots[(int)(clock / 10)];
		float t = clock % 10 / 10;
		WorldPosition = shot.Eye.At( t );
		WorldRotation = Rotation.LookAt( shot.Focus.At( t ) - WorldPosition, Vector3.Up );
		camera.FieldOfView = shot.Lens + (shot.EndLens - shot.Lens) * t;
	}
}

/// <summary>Keep the equipment on the animated skeleton in play and in editor previews.</summary>
public sealed class StarForceCombatPose : Component, Component.ExecuteInEditor
{
	[Property] public string Stance { get; set; }
	[Property] public Vector3 Grip { get; set; }
	[Property] public float Phase { get; set; }
	[Property] public bool Sideways { get; set; }

	SkinnedModelRenderer body;
	GameObject right, left;
	float elapsed;
	BoneCollection.Bone[] rightArm, leftArm;

	protected override void OnEnabled()
	{
		body = GetComponent<SkinnedModelRenderer>();
		right = GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_R" );
		left = GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_L" );
		if ( !body.IsValid() ) return;
		foreach ( var skin in GameObject.GetComponentsInChildren<SkinnedModelRenderer>() )
			skin.PlayAnimationsInEditorScene = true;
		body.PlayAnimationsInEditorScene = true;
		if ( Stance is not ("B1" or "B2") )
			body.Animation.Graph = Sandbox.Animation.Graph.Load( "models/citizen_human/animgraphs/human.ag" );
		if ( Stance == "B2" )
		{
			rightArm = CannonBones( "Right" );
			leftArm = CannonBones( "Left" );
		}
		if ( Stance == "B1" )
		{
			body.Sequence.TimeNormalized = Phase;
			body.Sequence.PlaybackRate = 0.72f + Phase * 0.3f;
		}
	}

	protected override void OnUpdate()
	{
		if ( !body.IsValid() || Stance is "B1" or "B2" ) return;
		elapsed += Time.Delta;
		float wave = MathF.Sin( Phase * 6.28f + elapsed * 1.2f );
		float speed = Stance == "Advance" ? 92 : 0;
		bool dual = Stance == "Dual";
		var parameters = body.Animation.Parameters;
		parameters.TrySet( "b_grounded", true );
		parameters.TrySet( "holdtype", dual ? "pistol" : "rifle" );
		parameters.TrySet( "holdtype_handedness", dual ? 1 : 0 );
		parameters.TrySet( "duck", Stance == "Crouch" ? 1f : 0f );
		parameters.TrySet( "move_x", speed );
		parameters.TrySet( "wish_x", speed );
		parameters.TrySet( "move_groundspeed", speed );
		parameters.TrySet( "wish_groundspeed", speed );
		var aim = new Vector3( 100, wave * 6, 2 + wave * 2 );
		parameters.TrySet( "aim_body", aim );
		parameters.TrySet( "aim_head", aim );
		parameters.TrySet( "aim_eyes", aim );
		parameters.TrySet( "aim_body_pitch", wave * 2 );
	}

	protected override void OnPreRender()
	{
		if ( !body.IsValid() ) return;
		if ( Stance == "B2" )
		{
			// This rig has no attack clip. Rotate each wrist cannon around its elbow.
			Brace( rightArm, "RightForeArm", -89 );
			Brace( leftArm, "LeftForeArm", -63 + Phase * 18 );
			return;
		}
		if ( Stance == "Advance" || (Stance == "B1" && body.Sequence.Name == "bf2_walk_fwd") )
			PlantFeet();
		if ( !right.IsValid() ) return;
		if ( Stance == "B1" )
		{
			if ( body.TryGetBoneTransform( "RightHandMiddle1", out var palm ) &&
				body.TryGetBoneTransform( "LeftHandMiddle1", out var support ) )
			{
				var direction = (support.Position - palm.Position).WithZ( 0 );
				if ( direction.Length > 1 )
					Place( right, palm.Position, Rotation.LookAt( direction, Vector3.Up ) );
			}
			return;
		}
		if ( body.TryGetBoneTransform( "hold_R", out var main ) )
			Place( right, main.Position, main.Rotation );
		if ( left.IsValid() && body.TryGetBoneTransform( "hold_L", out var off ) )
			Place( left, off.Position, off.Rotation );
	}

	// The marching clips have vertical root drift. Sample the boot soles at
	// the heel and toe in bind space. Both formation aprons are at local Z = 0.
	void PlantFeet()
	{
		bool droid = Stance == "B1";
		float width = droid ? 4.1f : 9f;
		float toe = droid ? 3.5f : 6f;
		float floor = MathF.Min(
			MathF.Min( Sole( droid ? "LeftFoot" : "ankle_L", -3.8f, width ),
				Sole( droid ? "RightFoot" : "ankle_R", -3.8f, -width ) ),
			MathF.Min( Sole( droid ? "LeftToeBase" : "ball_L", toe, width ),
				Sole( droid ? "RightToeBase" : "ball_R", toe, -width ) ) );
		if ( MathF.Abs( floor ) < 4 )
			LocalPosition = LocalPosition.WithZ( LocalPosition.z - floor );
	}

	float Sole( string joint, float x, float y )
	{
		if ( !body.TryGetBoneTransform( joint, out var current ) ) return float.MaxValue;
		var rest = body.Model.GetBoneTransform( joint );
		var sample = rest.PointToLocal( new Vector3( x, y, Stance == "B1" ? -0.085f : 0 ) );
		return current.PointToWorld( sample ).z - WorldPosition.z + LocalPosition.z;
	}

	void Place( GameObject weapon, Vector3 position, Rotation aim )
	{
		weapon.WorldPosition = position - aim * Grip;
		weapon.WorldRotation = Sideways ? aim * Rotation.FromYaw( -90 ) : aim;
	}

	BoneCollection.Bone[] CannonBones( string side ) => body.Model.Bones.AllBones
		.Where( bone => bone.Name.StartsWith( side + "ForeArm" ) || bone.Name.StartsWith( side + "Hand" ) )
		.ToArray();

	void Brace( BoneCollection.Bone[] bones, string joint, float pitch )
	{
		var elbow = body.Model.GetBoneTransform( joint ).Position;
		var raise = Rotation.FromPitch( pitch );
		foreach ( var bone in bones )
		{
			var rest = body.Model.GetBoneTransform( bone.Name );
			rest.Position = elbow + raise * (rest.Position - elbow);
			rest.Rotation = raise * rest.Rotation;
			body.SetBoneTransform( bone, WorldTransform.ToWorld( rest ) );
		}
	}
}

